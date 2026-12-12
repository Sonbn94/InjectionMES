using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// Ghép mã hàng KHSX theo ca (dbo.PlanShift) với khuôn (dbo.Mold) trong dbo.PlanItemMold.
    /// </summary>
    internal static class PlanMatch
    {
        static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "ASSY", "INJECT", "OUT"
        };

        static readonly object _autoLk = new object();

        internal static void Register(WebServer w)
        {
            w.Map("GET", "/api/plan/shift", Role.Viewer, Shift);
            w.Map("GET", "/api/plan/match", Role.Viewer, List);
            w.Map("POST", "/api/plan/match", Role.Supervisor, SaveMatch);
        }

        // ---- Chuẩn hóa & chấm điểm gợi ý khuôn

        static string N(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (char.IsLetterOrDigit(ch))
                    sb.Append(char.ToUpperInvariant(ch));
            }
            return sb.ToString();
        }

        static HashSet<string> Tokens(string s)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(s)) return set;
            string u = s.ToUpperInvariant();
            var sb = new StringBuilder();
            for (int i = 0; i < u.Length; i++)
            {
                char ch = u[i];
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(ch);
                }
                else if (sb.Length > 0)
                {
                    string tok = sb.ToString();
                    if (!StopWords.Contains(tok)) set.Add(tok);
                    sb.Clear();
                }
            }
            if (sb.Length > 0)
            {
                string tok = sb.ToString();
                if (!StopWords.Contains(tok)) set.Add(tok);
            }
            return set;
        }

        static bool AllDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
                if (!char.IsDigit(s[i])) return false;
            return true;
        }

        static HashSet<string> ModelVariants(string planModel)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(planModel)) return set;

            string[] parts = planModel.Split('/');
            string p0 = parts[0].Trim();
            string np0 = N(p0);
            if (np0 != "") set.Add(np0);

            int cut = p0.Length;
            while (cut > 0 && char.IsDigit(p0[cut - 1])) cut--;
            bool hasTrailingDigits = cut < p0.Length;

            for (int i = 1; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (part == "") continue;

                string candidate;
                if (AllDigits(part) && hasTrailingDigits)
                    candidate = p0.Substring(0, cut) + part;
                else
                    candidate = part;

                string nc = N(candidate);
                if (nc != "") set.Add(nc);
            }
            return set;
        }

        class MoldInfo
        {
            public int MoldId;
            public string Code;
            public string Model;
            public string Item;
            public string ProductName;
            public string NormCode;
            public string NormModel;
            public string NormProductName;
        }

        static List<MoldInfo> LoadActiveMolds()
        {
            var dt = Sql.Query("SELECT MoldId, Code, Model, Item, ProductName FROM dbo.Mold WHERE ISNULL(Active, 1) = 1");
            var list = new List<MoldInfo>(dt.Rows.Count);
            foreach (DataRow dr in dt.Rows)
            {
                string code = dr["Code"] is DBNull ? "" : Convert.ToString(dr["Code"]).Trim();
                string model = dr["Model"] is DBNull ? "" : Convert.ToString(dr["Model"]).Trim();
                string item = dr["Item"] is DBNull ? "" : Convert.ToString(dr["Item"]).Trim();
                string prod = dr["ProductName"] is DBNull ? "" : Convert.ToString(dr["ProductName"]).Trim();
                list.Add(new MoldInfo
                {
                    MoldId = Convert.ToInt32(dr["MoldId"]),
                    Code = code,
                    Model = model,
                    Item = item,
                    ProductName = prod,
                    NormCode = N(code),
                    NormModel = N(model),
                    NormProductName = N(prod)
                });
            }
            return list;
        }

        static bool ModelOk(HashSet<string> variants, MoldInfo mold)
        {
            if (variants.Count == 0) return false;
            string mm = mold.NormModel;
            string mc = mold.NormCode;
            foreach (string v in variants)
            {
                if (mm == v) return true;
                if (mc.StartsWith(v, StringComparison.Ordinal)) return true;
                if (v.Length >= 5 && mm.Length >= 5 &&
                    (mm.StartsWith(v, StringComparison.Ordinal) || v.StartsWith(mm, StringComparison.Ordinal)))
                    return true;
            }
            return false;
        }

        static double ItemScore(string planItem, string moldItem)
        {
            string na = N(planItem);
            string nb = N(moldItem);
            if (na == "" || nb == "") return 0.0;
            if (na == nb) return 1.0;

            var ta = Tokens(planItem);
            var tb = Tokens(moldItem);
            if (ta.Count == 0 || tb.Count == 0) return 0.0;

            string ja = string.Concat(ta.OrderBy(x => x, StringComparer.Ordinal));
            string jb = string.Concat(tb.OrderBy(x => x, StringComparer.Ordinal));
            if (ja == jb) return 1.0;

            int inter = 0;
            foreach (string t in ta)
                if (tb.Contains(t)) inter++;
            int union = ta.Count + tb.Count - inter;
            return union == 0 ? 0.0 : (double)inter / union;
        }

        static bool VendorOk(string planVendor, string normProductName)
        {
            if (normProductName == "") return false;
            string a = N(planVendor);
            if (a == "") return false;
            return a.StartsWith(normProductName, StringComparison.Ordinal) ||
                   normProductName.StartsWith(a, StringComparison.Ordinal);
        }

        static DataTable LoadPlanItems()
        {
            return Sql.Query(
                "SELECT ItemCode, MAX(Vendor) Vendor, MAX(Model) Model, MAX(Item) Item, MAX(Color) Color " +
                "FROM dbo.PlanShift " +
                "WHERE ShiftDate >= DATEADD(day, -45, CAST(GETDATE() AS date)) " +
                "GROUP BY ItemCode");
        }

        static string Str(DataRow dr, string col)
        {
            return dr[col] is DBNull ? "" : Convert.ToString(dr[col]).Trim();
        }

        // ---- Tự động ghép khuôn sau khi nhập Lệnh SX

        internal static int AutoMatch()
        {
            lock (_autoLk)
            {
                var itemsDt = LoadPlanItems();
                if (itemsDt.Rows.Count == 0) return 0;

                var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (DataRow dr in Sql.Query("SELECT DISTINCT ItemCode FROM dbo.PlanItemMold").Rows)
                {
                    string ic = Str(dr, "ItemCode");
                    if (ic != "") existing.Add(ic);
                }

                var molds = LoadActiveMolds();
                if (molds.Count == 0) return 0;

                int matchedItems = 0;
                foreach (DataRow dr in itemsDt.Rows)
                {
                    string itemCode = Str(dr, "ItemCode");
                    if (itemCode == "" || existing.Contains(itemCode)) continue;

                    string vendor = Str(dr, "Vendor");
                    string model = Str(dr, "Model");
                    string item = Str(dr, "Item");
                    var variants = ModelVariants(model);
                    if (variants.Count == 0) continue;

                    bool anyMatched = false;
                    foreach (var mold in molds)
                    {
                        if (!ModelOk(variants, mold)) continue;
                        double isc = ItemScore(item, mold.Item);
                        if (isc < 0.999) continue;

                        double score = 1.0 + isc + (VendorOk(vendor, mold.NormProductName) ? 0.05 : 0.0);
                        Sql.Exec(
                            "INSERT INTO dbo.PlanItemMold (ItemCode, MoldId, Source, Score, UpdatedBy) " +
                            "VALUES (@c, @m, 'auto', @s, N'Tự ghép')",
                            "@c", itemCode,
                            "@m", mold.MoldId,
                            "@s", Math.Round((decimal)score, 2));
                        anyMatched = true;
                    }
                    if (anyMatched)
                    {
                        existing.Add(itemCode);
                        matchedItems++;
                    }
                }

                if (matchedItems > 0)
                    Program.Log("KHSX: tự ghép " + matchedItems + " mã hàng với khuôn");

                // 01/12/2026: khuôn mới chưa ghép nhưng cùng Model + Item với khuôn đã ghép (khác số #) → nhận cùng mã hàng
                // (vd BRACKET_FRONT #9 lắp A-01 bị sót khi ghép tay #2, #3, #4, #8, #10, #11). Bỏ qua mã đã đánh dấu "Không phải hàng đúc".
                int sib = Sql.Exec(
                    "INSERT INTO dbo.PlanItemMold (ItemCode, MoldId, Source, Score, UpdatedBy) " +
                    "SELECT DISTINCT p.ItemCode, m.MoldId, 'auto', 1.00, N'Tự ghép (cùng Model + Item)' " +
                    "FROM dbo.Mold m " +
                    "JOIN dbo.Mold s ON s.MoldId <> m.MoldId AND s.Model = m.Model " +
                    " AND UPPER(REPLACE(REPLACE(REPLACE(s.Item, N' ', N''), N'_', N''), N'-', N'')) = UPPER(REPLACE(REPLACE(REPLACE(m.Item, N' ', N''), N'_', N''), N'-', N'')) " +
                    "JOIN dbo.PlanItemMold p ON p.MoldId = s.MoldId " +
                    "WHERE m.Active = 1 AND ISNULL(m.Model, N'') <> N'' AND ISNULL(m.Item, N'') <> N'' " +
                    " AND NOT EXISTS (SELECT 1 FROM dbo.PlanItemMold x WHERE x.MoldId = m.MoldId) " +
                    " AND NOT EXISTS (SELECT 1 FROM dbo.PlanItemMold x WHERE x.ItemCode = p.ItemCode AND x.MoldId IS NULL)");
                if (sib > 0) Program.Log("KHSX: tự ghép " + sib + " cặp mã hàng ↔ khuôn cùng Model + Item với khuôn đã ghép");
                return matchedItems + sib;
            }
        }

        // ---- API endpoints

        class MatchRow
        {
            public int? MoldId;
            public string Source;
            public string Code;
        }

        class MountedMachineInfo
        {
            public string Machine;
            public string RunItemCode;
        }

        static object List(Ctx c)
        {
            string q = (c.Q("q") ?? "").Trim();
            var itemsDt = LoadPlanItems();
            var molds = LoadActiveMolds();

            // Lấy toàn bộ các dòng đã ghép bằng 1 truy vấn
            var matchMap = new Dictionary<string, List<MatchRow>>(StringComparer.OrdinalIgnoreCase);
            var matchDt = Sql.Query(
                "SELECT pim.ItemCode, pim.MoldId, pim.Source, m.Code " +
                "FROM dbo.PlanItemMold pim " +
                "LEFT JOIN dbo.Mold m ON m.MoldId = pim.MoldId");
            foreach (DataRow dr in matchDt.Rows)
            {
                string ic = Str(dr, "ItemCode");
                if (ic == "") continue;
                List<MatchRow> list;
                if (!matchMap.TryGetValue(ic, out list))
                {
                    list = new List<MatchRow>();
                    matchMap[ic] = list;
                }
                list.Add(new MatchRow
                {
                    MoldId = dr["MoldId"] is DBNull ? (int?)null : Convert.ToInt32(dr["MoldId"]),
                    Source = Str(dr, "Source"),
                    Code = Str(dr, "Code")
                });
            }

            // Máy đang lắp từng khuôn + mã đang chạy hiện tại + KHSX ca hiện tại
            DateTime now = DateTime.Now;
            DateTime shiftDate;
            int shiftId;
            WorkCalendar.ShiftOf(now, out shiftDate, out shiftId);

            var moldMachineMap = new Dictionary<int, List<MountedMachineInfo>>();
            var mountedDt = Sql.Query(
                "SELECT m.Code AS Machine, cur.MoldId, lr.ItemCode AS RunItemCode " +
                "FROM dbo.Machine m " +
                "CROSS APPLY ( " +
                "    SELECT TOP 1 mc.MoldId, mc.StartTime " +
                "    FROM dbo.MoldChange mc " +
                "    WHERE mc.MachineId = m.MachineId AND mc.StartTime <= @now " +
                "    ORDER BY mc.StartTime DESC, mc.Id DESC " +
                ") cur " +
                "OUTER APPLY ( " +
                "    SELECT TOP 1 r.ItemCode " +
                "    FROM dbo.MachineItemRun r " +
                "    WHERE r.MachineId = m.MachineId AND r.StartTime >= cur.StartTime AND r.StartTime <= @now " +
                "    ORDER BY r.StartTime DESC, r.Id DESC " +
                ") lr " +
                "WHERE cur.MoldId IS NOT NULL " +
                "ORDER BY m.Code",
                "@now", now);
            foreach (DataRow dr in mountedDt.Rows)
            {
                int mid = Convert.ToInt32(dr["MoldId"]);
                List<MountedMachineInfo> mlist;
                if (!moldMachineMap.TryGetValue(mid, out mlist))
                {
                    mlist = new List<MountedMachineInfo>();
                    moldMachineMap[mid] = mlist;
                }
                mlist.Add(new MountedMachineInfo
                {
                    Machine = Str(dr, "Machine"),
                    RunItemCode = Str(dr, "RunItemCode")
                });
            }

            var shiftPlanMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var spDt = Sql.Query(
                "SELECT ItemCode, PlanQty FROM dbo.PlanShift WHERE ShiftDate = @sd AND ShiftId = @sid AND ISNULL(PlanQty, 0) > 0",
                "@sd", shiftDate, "@sid", shiftId);
            foreach (DataRow dr in spDt.Rows)
            {
                string ic = Str(dr, "ItemCode");
                if (ic != "") shiftPlanMap[ic] = Convert.ToInt32(dr["PlanQty"]);
            }

            var result = new List<Dictionary<string, object>>(itemsDt.Rows.Count);
            foreach (DataRow dr in itemsDt.Rows)
            {
                string itemCode = Str(dr, "ItemCode");
                if (itemCode == "") continue;
                string vendor = Str(dr, "Vendor");
                string model = Str(dr, "Model");
                string item = Str(dr, "Item");
                string color = Str(dr, "Color");

                if (q != "" &&
                    itemCode.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    model.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    item.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var moldIds = new List<int>();
                var moldCodes = new List<string>();
                string state = "todo";

                List<MatchRow> rows;
                if (matchMap.TryGetValue(itemCode, out rows) && rows.Count > 0)
                {
                    bool hasManual = false;
                    bool hasNull = false;
                    var seenIds = new HashSet<int>();
                    foreach (var mr in rows)
                    {
                        if (string.Equals(mr.Source, "manual", StringComparison.OrdinalIgnoreCase))
                            hasManual = true;
                        if (!mr.MoldId.HasValue)
                        {
                            hasNull = true;
                        }
                        else if (seenIds.Add(mr.MoldId.Value))
                        {
                            moldIds.Add(mr.MoldId.Value);
                            if (mr.Code != "") moldCodes.Add(mr.Code);
                        }
                    }

                    // Ưu tiên "none" nếu xác nhận không có khuôn (MoldId NULL), dù Source là 'manual'
                    if (hasNull) state = "none";
                    else if (hasManual) state = "manual";
                    else state = "auto";
                }

                var suggest = new List<Dictionary<string, object>>();
                if (state == "todo")
                {
                    var variants = ModelVariants(model);
                    var candidates = new List<KeyValuePair<double, MoldInfo>>();
                    foreach (var mold in molds)
                    {
                        bool mok = ModelOk(variants, mold);
                        double isc = ItemScore(item, mold.Item);
                        bool vok = VendorOk(vendor, mold.NormProductName);
                        double sc = (mok ? 1.0 : 0.0) + isc + (vok ? 0.05 : 0.0);
                        if (isc > 0 && sc >= 0.3)   // tên item phải trùng ít nhất 1 từ – chỉ trùng model thì không gợi ý (30/11/2026)
                            candidates.Add(new KeyValuePair<double, MoldInfo>(sc, mold));
                    }
                    candidates.Sort((a, b) =>
                    {
                        int cmp = b.Key.CompareTo(a.Key);
                        return cmp != 0 ? cmp : string.Compare(a.Value.Code, b.Value.Code, StringComparison.OrdinalIgnoreCase);
                    });
                    int take = candidates.Count < 6 ? candidates.Count : 6;
                    for (int i = 0; i < take; i++)
                    {
                        var m = candidates[i].Value;
                        suggest.Add(new Dictionary<string, object>
                        {
                            ["MoldId"] = m.MoldId,
                            ["Code"] = m.Code,
                            ["Model"] = m.Model,
                            ["Item"] = m.Item,
                            ["Score"] = Math.Round(candidates[i].Key, 2)
                        });
                    }
                }

                int shiftPlanQty;
                shiftPlanMap.TryGetValue(itemCode, out shiftPlanQty);
                var mountedLabels = new List<string>();
                var seenMachines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (int mid in moldIds)
                {
                    List<MountedMachineInfo> mlist;
                    if (!moldMachineMap.TryGetValue(mid, out mlist)) continue;
                    foreach (var mi in mlist)
                    {
                        if (mi.Machine == "" || !seenMachines.Add(mi.Machine)) continue;
                        bool runningThis = string.Equals(mi.RunItemCode, itemCode, StringComparison.OrdinalIgnoreCase);
                        mountedLabels.Add(runningThis ? mi.Machine + " (đang chạy)" : mi.Machine);
                    }
                }

                result.Add(new Dictionary<string, object>
                {
                    ["ItemCode"] = itemCode,
                    ["Vendor"] = vendor,
                    ["Model"] = model,
                    ["Item"] = item,
                    ["Color"] = color,
                    ["State"] = state,
                    ["Molds"] = string.Join(", ", moldCodes),
                    ["MoldIds"] = moldIds,
                    ["ShiftPlanQty"] = shiftPlanQty,
                    ["MountedMachines"] = string.Join(", ", mountedLabels),
                    ["MountedMachineCount"] = seenMachines.Count,
                    ["Suggest"] = suggest
                });
            }

            result.Sort((a, b) =>
            {
                int sa = (string)a["State"] == "todo" ? 0 : 1;
                int sb = (string)b["State"] == "todo" ? 0 : 1;
                int cmp = sa.CompareTo(sb);
                return cmp != 0 ? cmp : string.Compare((string)a["ItemCode"], (string)b["ItemCode"], StringComparison.OrdinalIgnoreCase);
            });

            return result;
        }

        static object SaveMatch(Ctx c)
        {
            string itemCode = (c.S("itemCode") ?? "").Trim();
            if (itemCode == "") throw new ApiException(400, "Thiếu thông tin: mã hàng.");
            if (itemCode.Length > 60) itemCode = itemCode.Substring(0, 60);

            bool none = false;
            object noneObj;
            if (c.Body.TryGetValue("none", out noneObj) && noneObj != null)
            {
                if (noneObj is bool) none = (bool)noneObj;
                else
                {
                    string ns = Convert.ToString(noneObj, CultureInfo.InvariantCulture).Trim();
                    none = string.Equals(ns, "true", StringComparison.OrdinalIgnoreCase) || ns == "1";
                }
            }

            var moldIds = new List<int>();
            object rawIds;
            if (c.Body.TryGetValue("moldIds", out rawIds) && rawIds is List<object>)
            {
                var seen = new HashSet<int>();
                foreach (object o in (List<object>)rawIds)
                {
                    if (o == null) continue;
                    int id;
                    if (o is double) id = (int)Math.Round((double)o);
                    else if (o is int) id = (int)o;
                    else if (!int.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                        throw new ApiException(400, "Mã khuôn không hợp lệ.");
                    if (id <= 0) throw new ApiException(400, "Mã khuôn không hợp lệ.");
                    if (seen.Add(id)) moldIds.Add(id);
                }
            }

            var moldCodes = new List<string>();
            if (!none)
            {
                foreach (int mid in moldIds)
                {
                    var dt = Sql.Query("SELECT Code FROM dbo.Mold WHERE MoldId = @id", "@id", mid);
                    if (dt.Rows.Count == 0)
                        throw new ApiException(400, "Không tìm thấy khuôn #" + mid);
                    moldCodes.Add(Str(dt.Rows[0], "Code"));
                }
            }

            string user = c.Session == null ? null : c.Session.UserName;
            var sql = new StringBuilder();
            var args = new List<object>();
            sql.Append("SET XACT_ABORT ON; BEGIN TRAN; ");
            sql.Append("DELETE dbo.PlanItemMold WHERE ItemCode = @c; ");
            args.Add("@c");
            args.Add(itemCode);

            if (none)
            {
                sql.Append("INSERT INTO dbo.PlanItemMold (ItemCode, MoldId, Source, Score, UpdatedBy) VALUES (@c, NULL, 'manual', NULL, @u); ");
                args.Add("@u");
                args.Add((object)user ?? DBNull.Value);
            }
            else if (moldIds.Count > 0)
            {
                args.Add("@u");
                args.Add((object)user ?? DBNull.Value);
                for (int i = 0; i < moldIds.Count; i++)
                {
                    string p = "@m" + i;
                    sql.Append("INSERT INTO dbo.PlanItemMold (ItemCode, MoldId, Source, Score, UpdatedBy) VALUES (@c, ");
                    sql.Append(p);
                    sql.Append(", 'manual', NULL, @u); ");
                    args.Add(p);
                    args.Add(moldIds[i]);
                }
            }
            sql.Append("COMMIT;");
            Sql.Exec(sql.ToString(), args.ToArray());

            string summary = none ? "không có khuôn" : (moldCodes.Count > 0 ? string.Join(", ", moldCodes) : "chưa ghép");
            Sql.Audit(user, c.Client, "KHSX ghép khuôn", itemCode + " → " + summary);
            try { PlanRun.AutoSyncShiftItems(true); } catch (Exception ex) { Program.Log("KHSX: tự ghép mã chạy lỗi – " + ex.Message); }
            return Json.Obj("ok", true);
        }

        static object Shift(Ctx c)
        {
            DateTime d = c.QDate("date", DateTime.Today).Date;
            return PlanWeek.Days(d, d)[d];
        }
    }
}

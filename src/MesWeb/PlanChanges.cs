using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;

namespace MesWeb
{
    /// <summary>
    /// API thống kê lịch sử thay đổi file KHSX (SQL 79_LichSuThayDoiKhsx.sql):
    /// đánh giá độ ổn định Kế hoạch (báo trước / đổi gấp / đổi trong ca) và phản ứng Sản xuất.
    /// </summary>
    internal static class PlanChanges
    {
        static bool? _hasTables;

        internal static bool HasTables()
        {
            if (_hasTables == true) return true;
            try
            {
                object o = Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.PlanRevision', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.PlanShiftChange', N'U') IS NOT NULL THEN 1 ELSE 0 END");
                _hasTables = o != null && o != DBNull.Value && Convert.ToInt32(o) == 1;
                return _hasTables == true;
            }
            catch { return false; }
        }

        internal static void Register(WebServer w)
        {
            w.Map("GET", "/api/plan/changes", Role.Viewer, GetChanges);
        }

        static object GetChanges(Ctx c)
        {
            if (!HasTables())
            {
                return Json.Obj(
                    "installed", false,
                    "kpi", Json.Obj(),
                    "revisions", new object[0],
                    "topItems", new object[0],
                    "changes", new object[0]);
            }

            DateTime from = c.QDate("from", DateTime.Today.AddDays(-6)).Date;
            DateTime to = c.QDate("to", DateTime.Today).Date;
            if (to < from) { var t = from; from = to; to = t; }
            if ((to - from).TotalDays > 93) throw new ApiException(400, "Khoảng ngày tối đa 93 ngày.");

            string type = (c.Q("type") ?? "").Trim().ToUpperInvariant();
            if (type != "" && type != "ADD" && type != "REMOVE" && type != "INCREASE" && type != "DECREASE" && type != "PO_CHANGE")
                type = "";
            string q = (c.Q("q") ?? "").Trim();
            long revFilter = 0;
            long.TryParse((c.Q("rev") ?? "").Trim(), out revFilter);

            DateTime toEnd = to.AddDays(1);

            // 1. Danh sách đợt đổi trong khoảng ngày (theo ngày phát hiện hoặc ngày ca bị đổi)
            DataTable revDt = Sql.Query(
                "SELECT TOP (60) r.RevisionId, r.DetectedAt, r.SourceName, r.MinDate, r.MaxDate, " +
                "  r.AddedCount, r.RemovedCount, r.IncreasedCount, r.DecreasedCount, r.PoChangedCount, r.NetDeltaQty " +
                "FROM dbo.PlanRevision r " +
                "WHERE (r.DetectedAt >= @a AND r.DetectedAt < @b) " +
                "   OR EXISTS (SELECT 1 FROM dbo.PlanShiftChange sc WHERE sc.RevisionId = r.RevisionId AND sc.ShiftDate BETWEEN @d1 AND @d2) " +
                "ORDER BY r.DetectedAt DESC, r.RevisionId DESC",
                "@a", from, "@b", toEnd, "@d1", from, "@d2", to);

            // 2. Chi tiết các dòng thay đổi (tối đa 400 dòng mới nhất khớp bộ lọc)
            string where = "WHERE ((c.ChangedAt >= @a AND c.ChangedAt < @b) OR (c.ShiftDate BETWEEN @d1 AND @d2))";
            var args = new List<object> { "@a", from, "@b", toEnd, "@d1", from, "@d2", to };
            if (type != "") { where += " AND c.ChangeType = @tp"; args.Add("@tp"); args.Add(type); }
            if (revFilter > 0) { where += " AND c.RevisionId = @rv"; args.Add("@rv"); args.Add(revFilter); }
            if (q != "")
            {
                where += " AND (c.ItemCode LIKE @q OR ISNULL(c.Model,'') LIKE @q OR ISNULL(c.Item,'') LIKE @q OR ISNULL(c.Vendor,'') LIKE @q)";
                args.Add("@q"); args.Add("%" + q + "%");
            }

            DataTable chDt = Sql.Query(
                "SELECT TOP (400) c.ChangeId, c.RevisionId, c.ChangedAt, c.ShiftDate, c.ShiftId, " +
                "  ISNULL(s.Name, CASE WHEN c.ShiftId = 0 THEN N'PO tuần' ELSE CAST(c.ShiftId AS nvarchar(10)) END) AS ShiftName, " +
                "  c.ItemCode, c.Vendor, c.Model, c.Item, c.Color, c.ChangeType, c.OldQty, c.NewQty, c.DeltaQty, " +
                "  c.LeadTimeHours, c.ProducedAtChange " +
                "FROM dbo.PlanShiftChange c " +
                "LEFT JOIN dbo.Shift s ON s.ShiftId = c.ShiftId " +
                where + " ORDER BY c.ChangedAt DESC, c.ShiftDate DESC, c.ChangeId DESC",
                args.ToArray());

            // 3. Lấy sản lượng thực tế hiện tại/cuối ca cho các ngày có trong chDt (<= Today) và khung giờ ca
            var shiftBounds = new Dictionary<int, Tuple<TimeSpan, TimeSpan>>();
            try
            {
                DataTable sdt = Sql.Query("SELECT ShiftId, StartTime, EndTime FROM dbo.Shift");
                foreach (DataRow sr in sdt.Rows)
                {
                    if (sr["StartTime"] is DBNull || sr["EndTime"] is DBNull) continue;
                    shiftBounds[Convert.ToInt32(sr["ShiftId"])] = Tuple.Create((TimeSpan)sr["StartTime"], (TimeSpan)sr["EndTime"]);
                }
            }
            catch (Exception ex) { Program.Log("PlanChanges Shift: " + ex.Message); }

            var prodFinal = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var prodDates = new HashSet<DateTime>();
            DateTime now = DateTime.Now;
            DateTime today = now.Date;
            foreach (DataRow r in chDt.Rows)
            {
                if (Convert.ToString(r["ChangeType"]) == "PO_CHANGE") continue;
                DateTime sd = ((DateTime)r["ShiftDate"]).Date;
                if (sd <= today && sd >= today.AddDays(-45)) prodDates.Add(sd);
            }
            foreach (DateTime d in prodDates)
            {
                try
                {
                    DataTable pdt = Sql.Query("SELECT ShiftId, ItemCode, Produced FROM dbo.fn_PlanShiftProgress(@d)", "@d", d);
                    foreach (DataRow pr in pdt.Rows)
                    {
                        string k = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" + Convert.ToInt32(pr["ShiftId"]) + "|" + Convert.ToString(pr["ItemCode"]);
                        long pv = pr["Produced"] is DBNull ? 0L : Convert.ToInt64(pr["Produced"]);
                        prodFinal[k] = pv;
                    }
                }
                catch (Exception ex) { Program.Log("PlanChanges fn_PlanShiftProgress (" + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "): " + ex.Message); }
            }

            // 4. Tổng hợp KPI + Top mã đổi nhiều + gán nhãn phản ứng Sản xuất
            int addCnt = 0, remCnt = 0, incCnt = 0, decCnt = 0, poCnt = 0;
            int inShiftCnt = 0, urgentCnt = 0, aheadCnt = 0;
            int metCnt = 0, missCnt = 0, overCnt = 0, stopOkCnt = 0;
            long netDelta = 0;

            var byItem = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            var rowsOut = new List<object>(chDt.Rows.Count);

            foreach (DataRow r in chDt.Rows)
            {
                string ct = Convert.ToString(r["ChangeType"]);
                DateTime sd = ((DateTime)r["ShiftDate"]).Date;
                int sid = Convert.ToInt32(r["ShiftId"]);
                string ic = Convert.ToString(r["ItemCode"]);
                int oldQ = Convert.ToInt32(r["OldQty"]);
                int newQ = Convert.ToInt32(r["NewQty"]);
                int dQ = Convert.ToInt32(r["DeltaQty"]);
                double? leadH = r["LeadTimeHours"] is DBNull ? (double?)null : Convert.ToDouble(r["LeadTimeHours"], CultureInfo.InvariantCulture);
                long? prodAt = r["ProducedAtChange"] is DBNull ? (long?)null : Convert.ToInt64(r["ProducedAtChange"]);

                if (ct == "ADD") addCnt++;
                else if (ct == "REMOVE") remCnt++;
                else if (ct == "INCREASE") incCnt++;
                else if (ct == "DECREASE") decCnt++;
                else if (ct == "PO_CHANGE") poCnt++;
                if (ct != "PO_CHANGE") netDelta += dQ;

                string planTiming = "";
                if (leadH.HasValue)
                {
                    if (leadH.Value < 0) { inShiftCnt++; planTiming = "Trong ca / hồi tố"; }
                    else if (leadH.Value < 12) { urgentCnt++; planTiming = "Đổi gấp (<12h)"; }
                    else { aheadCnt++; planTiming = "Báo trước"; }
                }

                long? prodEnd = null;
                if (ct != "PO_CHANGE" && sd <= today)
                {
                    string pk = sd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" + sid + "|" + ic;
                    long pv;
                    prodEnd = prodFinal.TryGetValue(pk, out pv) ? pv : 0L;
                }

                double? newPct = (prodEnd.HasValue && newQ > 0) ? Math.Round(prodEnd.Value * 100.0 / newQ, 1) : (double?)null;
                double? oldPct = (prodEnd.HasValue && oldQ > 0) ? Math.Round(prodEnd.Value * 100.0 / oldQ, 1) : (double?)null;

                string reactionCode = "WAIT", reactionLabel = "Chưa tới ca";
                if (ct == "PO_CHANGE")
                {
                    reactionCode = "PO"; reactionLabel = "PO tuần";
                }
                else if (leadH.HasValue && leadH.Value < 0)
                {
                    reactionCode = "RETRO"; reactionLabel = "Hồi tố";
                }
                else
                {
                    Tuple<TimeSpan, TimeSpan> sb;
                    bool hasSb = shiftBounds.TryGetValue(sid, out sb);
                    DateTime shiftStart = hasSb ? sd.Add(sb.Item1) : sd;
                    DateTime shiftEnd = hasSb ? (sb.Item2 <= sb.Item1 ? sd.AddDays(1).Add(sb.Item2) : sd.Add(sb.Item2)) : sd.AddDays(1);
                    bool shiftStarted = hasSb ? now >= shiftStart : sd <= today;
                    bool shiftEnded = hasSb ? now >= shiftEnd : sd < today;

                    if (!shiftStarted)
                    {
                        reactionCode = "WAIT"; reactionLabel = "Chưa tới ca";
                    }
                    else if (!shiftEnded)
                    {
                        reactionCode = "WAIT"; reactionLabel = "Đang chạy";
                    }
                    else if (sd <= today && prodEnd.HasValue)
                    {
                        if (ct == "ADD" || ct == "INCREASE")
                        {
                            if (newQ > 0 && prodEnd.Value >= newQ * 0.9)
                            { reactionCode = "MET"; reactionLabel = "Đáp ứng kịp"; metCnt++; }
                            else
                            { reactionCode = "MISS"; reactionLabel = "Chưa đạt KH mới"; missCnt++; }
                        }
                        else if (ct == "REMOVE" || ct == "DECREASE")
                        {
                            if (prodAt.HasValue && prodAt.Value > newQ)
                            { reactionCode = "OVER"; reactionLabel = "Đã chạy lố trước khi giảm"; overCnt++; }
                            else if (prodEnd.Value <= newQ * 1.05)
                            { reactionCode = "STOP_OK"; reactionLabel = "Dừng kịp"; stopOkCnt++; }
                            else
                            { reactionCode = "OVER"; reactionLabel = "Chạy vượt KH mới"; overCnt++; }
                        }
                    }
                }

                // Gom top mã đổi nhiều
                Dictionary<string, object> agg;
                if (!byItem.TryGetValue(ic, out agg))
                {
                    agg = new Dictionary<string, object>
                    {
                        { "ItemCode", ic },
                        { "Model", r["Model"] is DBNull ? "" : Convert.ToString(r["Model"]) },
                        { "Item", r["Item"] is DBNull ? "" : Convert.ToString(r["Item"]) },
                        { "ChangeCount", 0 },
                        { "NetDelta", 0L },
                        { "UrgentCount", 0 }
                    };
                    byItem[ic] = agg;
                }
                agg["ChangeCount"] = (int)agg["ChangeCount"] + 1;
                if (ct != "PO_CHANGE") agg["NetDelta"] = (long)agg["NetDelta"] + dQ;
                if (leadH.HasValue && leadH.Value < 12) agg["UrgentCount"] = (int)agg["UrgentCount"] + 1;

                rowsOut.Add(Json.Obj(
                    "ChangeId", r["ChangeId"],
                    "RevisionId", r["RevisionId"],
                    "ChangedAt", r["ChangedAt"],
                    "ShiftDate", sd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    "ShiftId", sid,
                    "ShiftName", r["ShiftName"],
                    "ItemCode", ic,
                    "Vendor", r["Vendor"] is DBNull ? "" : r["Vendor"],
                    "Model", r["Model"] is DBNull ? "" : r["Model"],
                    "Item", r["Item"] is DBNull ? "" : r["Item"],
                    "Color", r["Color"] is DBNull ? "" : r["Color"],
                    "ChangeType", ct,
                    "OldQty", oldQ,
                    "NewQty", newQ,
                    "DeltaQty", dQ,
                    "LeadTimeHours", leadH,
                    "PlanTiming", planTiming,
                    "ProducedAtChange", prodAt,
                    "ProducedFinal", prodEnd,
                    "OldPct", oldPct,
                    "NewPct", newPct,
                    "ReactionCode", reactionCode,
                    "ReactionLabel", reactionLabel));
            }

            var topItems = byItem.Values
                .OrderByDescending(x => (int)x["ChangeCount"])
                .ThenByDescending(x => Math.Abs((long)x["NetDelta"]))
                .Take(15)
                .Cast<object>()
                .ToList();

            return Json.Obj(
                "installed", true,
                "kpi", Json.Obj(
                    "revisions", revDt.Rows.Count,
                    "totalChanges", chDt.Rows.Count,
                    "added", addCnt,
                    "removed", remCnt,
                    "increased", incCnt,
                    "decreased", decCnt,
                    "poChanged", poCnt,
                    "netDelta", netDelta,
                    "inShiftCount", inShiftCnt,
                    "urgentCount", urgentCnt,
                    "plannedAheadCount", aheadCnt,
                    "metCount", metCnt,
                    "missCount", missCnt,
                    "overCount", overCnt,
                    "stopOkCount", stopOkCnt),
                "revisions", revDt,
                "topItems", topItems,
                "changes", rowsOut);
        }
    }
}

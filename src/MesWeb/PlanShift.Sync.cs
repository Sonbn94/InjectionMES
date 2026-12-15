using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Xml;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>Đồng bộ dbo.PlanShift và tiện ích đọc XML/ZIP của PlanShiftImport.</summary>
    internal static partial class PlanShiftImport
    {
        sealed class ChangeRec
        {
            public DateTime ShiftDate;
            public int ShiftId;
            public string ItemCode, Vendor, Model, Item, Color, ChangeType;
            public int OldQty, NewQty, DeltaQty;
            public decimal? LeadTimeHours;
            public long? ProducedAtChange;
        }

        static void SyncToDatabase(DataTable dt, DateTime minDate, DateTime maxDate, IEnumerable<PoRow> poRows, bool hasPoCol, bool hasPoProdCol, string sourceName)
        {
            DateTime now = DateTime.Now;
            DateTime today = DateTime.Today;
            DateTime ws = today.AddDays(-(((int)today.DayOfWeek + 1) % 7));
            var changes = new List<ChangeRec>();
            int cntAdd = 0, cntRem = 0, cntInc = 0, cntDec = 0, cntPo = 0;
            long netDelta = 0;
            long revId = 0;

            using (var conn = new SqlConnection(Sql.ConnectionString))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    // 1. Kiem tra co bang lich su PlanRevision / PlanShiftChange khong
                    bool hasHistTables;
                    using (var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'dbo.PlanRevision', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.PlanShiftChange', N'U') IS NOT NULL THEN 1 ELSE 0 END", conn, tx))
                    {
                        cmd.CommandTimeout = 60;
                        hasHistTables = Convert.ToInt32(cmd.ExecuteScalar()) == 1;
                    }

                    // 2. Doc ban cu trong khoang minDate..maxDate truoc khi xoa de so sanh diff
                    var oldPlan = new Dictionary<PlanKey, OldPlanSnap>();
                    var shiftStarts = new Dictionary<int, TimeSpan>();
                    var prodSnap = new Dictionary<PlanKey, long>();
                    if (hasHistTables)
                    {
                        using (var cmd = new SqlCommand("SELECT ShiftDate, ShiftId, ItemCode, Vendor, Model, Item, Color, PlanQty FROM dbo.PlanShift WHERE ShiftDate BETWEEN @a AND @b", conn, tx))
                        {
                            cmd.CommandTimeout = 60;
                            cmd.Parameters.Add("@a", SqlDbType.Date).Value = minDate;
                            cmd.Parameters.Add("@b", SqlDbType.Date).Value = maxDate;
                            using (var rd = cmd.ExecuteReader())
                            {
                                while (rd.Read())
                                {
                                    var key = new PlanKey(rd.GetDateTime(0).Date, rd.GetInt32(1), rd.GetString(2));
                                    oldPlan[key] = new OldPlanSnap
                                    {
                                        Vendor = rd.IsDBNull(3) ? "" : rd.GetString(3),
                                        Model = rd.IsDBNull(4) ? "" : rd.GetString(4),
                                        Item = rd.IsDBNull(5) ? "" : rd.GetString(5),
                                        Color = rd.IsDBNull(6) ? "" : rd.GetString(6),
                                        Qty = rd.IsDBNull(7) ? 0 : rd.GetInt32(7)
                                    };
                                }
                            }
                        }

                        using (var cmd = new SqlCommand("SELECT ShiftId, StartTime FROM dbo.Shift", conn, tx))
                        {
                            cmd.CommandTimeout = 30;
                            using (var rd = cmd.ExecuteReader())
                            {
                                while (rd.Read())
                                    if (!rd.IsDBNull(1)) shiftStarts[rd.GetInt32(0)] = (TimeSpan)rd.GetValue(1);
                            }
                        }

                        // Chi ghi lich su neu truoc do da co du lieu PlanShift (tranh coi lan nap dau tien la hang nghin dong ADD)
                        if (oldPlan.Count > 0)
                        {
                            var newPlan = new Dictionary<PlanKey, DataRow>();
                            foreach (DataRow r in dt.Rows)
                            {
                                var k = new PlanKey(((DateTime)r["ShiftDate"]).Date, Convert.ToInt32(r["ShiftId"]), Convert.ToString(r["ItemCode"]));
                                newPlan[k] = r;
                            }

                            var allKeys = new HashSet<PlanKey>(oldPlan.Keys);
                            foreach (var k in newPlan.Keys) allKeys.Add(k);

                            foreach (var k in allKeys)
                            {
                                OldPlanSnap o;
                                bool hasOld = oldPlan.TryGetValue(k, out o);
                                DataRow nr;
                                bool hasNew = newPlan.TryGetValue(k, out nr);
                                int oldQ = hasOld ? o.Qty : 0;
                                int newQ = hasNew ? Convert.ToInt32(nr["PlanQty"]) : 0;
                                if (oldQ == newQ) continue;

                                string ctype;
                                if (oldQ == 0 && newQ > 0) { ctype = "ADD"; cntAdd++; }
                                else if (oldQ > 0 && newQ == 0) { ctype = "REMOVE"; cntRem++; }
                                else if (newQ > oldQ) { ctype = "INCREASE"; cntInc++; }
                                else { ctype = "DECREASE"; cntDec++; }

                                TimeSpan st;
                                decimal? leadH = null;
                                if (shiftStarts.TryGetValue(k.ShiftId, out st))
                                {
                                    DateTime shiftStart = k.ShiftDate.Add(st);
                                    leadH = Math.Round((decimal)(shiftStart - now).TotalHours, 1);
                                }

                                int delta = newQ - oldQ;
                                netDelta += delta;
                                changes.Add(new ChangeRec
                                {
                                    ShiftDate = k.ShiftDate,
                                    ShiftId = k.ShiftId,
                                    ItemCode = k.ItemCode,
                                    Vendor = hasNew ? Convert.ToString(nr["Vendor"]) : o.Vendor,
                                    Model = hasNew ? Convert.ToString(nr["Model"]) : o.Model,
                                    Item = hasNew ? Convert.ToString(nr["Item"]) : o.Item,
                                    Color = hasNew ? Convert.ToString(nr["Color"]) : o.Color,
                                    ChangeType = ctype,
                                    OldQty = oldQ,
                                    NewQty = newQ,
                                    DeltaQty = delta,
                                    LeadTimeHours = leadH
                                });
                            }

                            // Chup san luong thuc te TRUO C khi DELETE PlanShift (07/12/2026: tranh REMOVE/chia lai lam sai ProducedAtChange)
                            if (changes.Count > 0)
                            {
                                var snapDates = new HashSet<DateTime>();
                                foreach (var ch in changes)
                                    if (ch.ShiftDate >= today.AddDays(-7) && ch.ShiftDate <= today)
                                        snapDates.Add(ch.ShiftDate);

                                foreach (var d in snapDates)
                                {
                                    try
                                    {
                                        using (var cmd = new SqlCommand("SELECT ShiftId, ItemCode, Produced FROM dbo.fn_PlanShiftProgress(@d)", conn, tx))
                                        {
                                            cmd.CommandTimeout = 30;
                                            cmd.Parameters.Add("@d", SqlDbType.Date).Value = d;
                                            using (var rd = cmd.ExecuteReader())
                                            {
                                                while (rd.Read())
                                                {
                                                    var pk = new PlanKey(d, rd.GetInt32(0), rd.GetString(1));
                                                    long pv = rd.IsDBNull(2) ? 0L : Convert.ToInt64(rd.GetValue(2));
                                                    prodSnap[pk] = pv;
                                                }
                                            }
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        Program.Log("KHSX chụp sản lượng (" + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "): " + ex.Message);
                                    }
                                }
                            }
                        }
                    }

                    // 3. Ghi de dbo.PlanShift nhu cu
                    using (var cmd = new SqlCommand("DELETE FROM dbo.PlanShift WHERE ShiftDate BETWEEN @a AND @b", conn, tx))
                    {
                        cmd.CommandTimeout = 60;
                        cmd.Parameters.Add("@a", SqlDbType.Date).Value = minDate;
                        cmd.Parameters.Add("@b", SqlDbType.Date).Value = maxDate;
                        cmd.ExecuteNonQuery();
                    }

                    if (dt.Rows.Count > 0)
                    {
                        using (var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.Default, tx))
                        {
                            bulk.DestinationTableName = "dbo.PlanShift";
                            bulk.BulkCopyTimeout = 60;
                            foreach (DataColumn col in dt.Columns)
                                bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
                            bulk.WriteToServer(dt);
                        }
                    }

                    // 4. Dong bo PO tuan + ghi diff PO_CHANGE neu thay doi
                    if (hasPoCol)   // thieu cot PO WEEK SHORT -> khong dung PO (tranh xoa PO cu + PO_CHANGE gia)
                    {
                        bool hasPoTable, hasPoProdColDb;
                        using (var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'dbo.PlanWeekPo', N'U') IS NOT NULL THEN 1 ELSE 0 END, CASE WHEN COL_LENGTH(N'dbo.PlanWeekPo', N'PoProdQty') IS NOT NULL THEN 1 ELSE 0 END", conn, tx))
                        {
                            cmd.CommandTimeout = 60;
                            using (var rd = cmd.ExecuteReader())
                            {
                                rd.Read();
                                hasPoTable = rd.GetInt32(0) == 1;
                                hasPoProdColDb = rd.GetInt32(1) == 1;
                            }
                        }
                        if (hasPoTable)
                        {
                            var oldPo = new Dictionary<string, OldPlanSnap>(StringComparer.OrdinalIgnoreCase);
                            if (hasHistTables)
                            {
                                using (var cmd = new SqlCommand("SELECT ItemCode, Vendor, Model, Item, Color, PoQty FROM dbo.PlanWeekPo WHERE WeekStart = @ws", conn, tx))
                                {
                                    cmd.CommandTimeout = 60;
                                    cmd.Parameters.Add("@ws", SqlDbType.Date).Value = ws;
                                    using (var rd = cmd.ExecuteReader())
                                    {
                                        while (rd.Read())
                                        {
                                            oldPo[rd.GetString(0)] = new OldPlanSnap
                                            {
                                                Vendor = rd.IsDBNull(1) ? "" : rd.GetString(1),
                                                Model = rd.IsDBNull(2) ? "" : rd.GetString(2),
                                                Item = rd.IsDBNull(3) ? "" : rd.GetString(3),
                                                Color = rd.IsDBNull(4) ? "" : rd.GetString(4),
                                                Qty = rd.IsDBNull(5) ? 0 : rd.GetInt32(5)
                                            };
                                        }
                                    }
                                }
                            }

                            using (var cmd = new SqlCommand("DELETE FROM dbo.PlanWeekPo WHERE WeekStart = @ws", conn, tx))
                            {
                                cmd.CommandTimeout = 60;
                                cmd.Parameters.Add("@ws", SqlDbType.Date).Value = ws;
                                cmd.ExecuteNonQuery();
                            }
                            DataTable poDt = BuildPoTable(poRows, ws, sourceName);
                            if (!hasPoProdColDb && poDt.Columns.Contains("PoProdQty"))
                                poDt.Columns.Remove("PoProdQty");
                            if (poDt.Rows.Count > 0)
                            {
                                using (var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.Default, tx))
                                {
                                    bulk.DestinationTableName = "dbo.PlanWeekPo";
                                    bulk.BulkCopyTimeout = 60;
                                    foreach (DataColumn col in poDt.Columns)
                                        bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
                                    bulk.WriteToServer(poDt);
                                }
                            }

                            if (hasHistTables && oldPo.Count > 0)
                            {
                                var newPo = new Dictionary<string, PoRow>(StringComparer.OrdinalIgnoreCase);
                                foreach (var pr in poRows) newPo[pr.ItemCode] = pr;
                                var allPo = new HashSet<string>(oldPo.Keys, StringComparer.OrdinalIgnoreCase);
                                foreach (var k in newPo.Keys) allPo.Add(k);
                                foreach (var ic in allPo)
                                {
                                    OldPlanSnap op; bool ho = oldPo.TryGetValue(ic, out op);
                                    PoRow np; bool hn = newPo.TryGetValue(ic, out np);
                                    int oq = ho ? op.Qty : 0;
                                    int nq = hn ? np.PoQty : 0;
                                    if (oq == nq) continue;
                                    cntPo++;
                                    changes.Add(new ChangeRec
                                    {
                                        ShiftDate = ws,
                                        ShiftId = 0,
                                        ItemCode = ic,
                                        Vendor = hn ? np.Vendor : op.Vendor,
                                        Model = hn ? np.Model : op.Model,
                                        Item = hn ? np.Item : op.Item,
                                        Color = hn ? np.Color : op.Color,
                                        ChangeType = "PO_CHANGE",
                                        OldQty = oq,
                                        NewQty = nq,
                                        DeltaQty = nq - oq,
                                        LeadTimeHours = null
                                    });
                                }
                            }
                        }
                    }

                    // 5. Neu co thay doi that -> gan ProducedAtChange da chup truoc DELETE va luu PlanRevision + PlanShiftChange
                    if (hasHistTables && changes.Count > 0)
                    {
                        foreach (var ch in changes)
                        {
                            if (ch.ChangeType == "PO_CHANGE") continue;
                            long pv;
                            if (prodSnap.TryGetValue(new PlanKey(ch.ShiftDate, ch.ShiftId, ch.ItemCode), out pv))
                                ch.ProducedAtChange = pv;
                            else if (ch.ShiftDate <= today)
                                ch.ProducedAtChange = 0;
                        }

                        using (var cmd = new SqlCommand(
                            "INSERT INTO dbo.PlanRevision (DetectedAt, SourceName, MinDate, MaxDate, AddedCount, RemovedCount, IncreasedCount, DecreasedCount, PoChangedCount, NetDeltaQty) " +
                            "OUTPUT INSERTED.RevisionId VALUES (@at, @src, @a, @b, @add, @rem, @inc, @dec, @po, @net)", conn, tx))
                        {
                            cmd.CommandTimeout = 30;
                            cmd.Parameters.Add("@at", SqlDbType.DateTime2).Value = now;
                            cmd.Parameters.Add("@src", SqlDbType.NVarChar, 260).Value = Trunc(sourceName ?? "", 260);
                            cmd.Parameters.Add("@a", SqlDbType.Date).Value = minDate;
                            cmd.Parameters.Add("@b", SqlDbType.Date).Value = maxDate;
                            cmd.Parameters.Add("@add", SqlDbType.Int).Value = cntAdd;
                            cmd.Parameters.Add("@rem", SqlDbType.Int).Value = cntRem;
                            cmd.Parameters.Add("@inc", SqlDbType.Int).Value = cntInc;
                            cmd.Parameters.Add("@dec", SqlDbType.Int).Value = cntDec;
                            cmd.Parameters.Add("@po", SqlDbType.Int).Value = cntPo;
                            cmd.Parameters.Add("@net", SqlDbType.BigInt).Value = netDelta;
                            revId = Convert.ToInt64(cmd.ExecuteScalar());
                        }

                        var chDt = new DataTable();
                        chDt.Columns.Add("RevisionId", typeof(long));
                        chDt.Columns.Add("ChangedAt", typeof(DateTime));
                        chDt.Columns.Add("ShiftDate", typeof(DateTime));
                        chDt.Columns.Add("ShiftId", typeof(int));
                        chDt.Columns.Add("ItemCode", typeof(string));
                        chDt.Columns.Add("Vendor", typeof(string));
                        chDt.Columns.Add("Model", typeof(string));
                        chDt.Columns.Add("Item", typeof(string));
                        chDt.Columns.Add("Color", typeof(string));
                        chDt.Columns.Add("ChangeType", typeof(string));
                        chDt.Columns.Add("OldQty", typeof(int));
                        chDt.Columns.Add("NewQty", typeof(int));
                        chDt.Columns.Add("DeltaQty", typeof(int));
                        chDt.Columns.Add("LeadTimeHours", typeof(decimal)).AllowDBNull = true;
                        chDt.Columns.Add("ProducedAtChange", typeof(long)).AllowDBNull = true;

                        foreach (var ch in changes)
                        {
                            chDt.Rows.Add(
                                revId, now, ch.ShiftDate, ch.ShiftId, Trunc(ch.ItemCode, 60),
                                Trunc(ch.Vendor, 80), Trunc(ch.Model, 100), Trunc(ch.Item, 160), Trunc(ch.Color, 60),
                                ch.ChangeType, ch.OldQty, ch.NewQty, ch.DeltaQty,
                                ch.LeadTimeHours.HasValue ? (object)ch.LeadTimeHours.Value : DBNull.Value,
                                ch.ProducedAtChange.HasValue ? (object)ch.ProducedAtChange.Value : DBNull.Value);
                        }

                        // CheckConstraints: bang co CK_PlanShiftChange_Type -> tranh doi quyen ALTER cho mes_app
                        using (var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.CheckConstraints, tx))
                        {
                            bulk.DestinationTableName = "dbo.PlanShiftChange";
                            bulk.BulkCopyTimeout = 60;
                            foreach (DataColumn col in chDt.Columns)
                                bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
                            bulk.WriteToServer(chDt);
                        }
                    }

                    tx.Commit();
                }
            }

            // 6. Neu co thay doi KHSX: cap nhat ngay snapshot tien do & tinh lai OEE cac ngay bi anh huong
            if (changes.Count > 0)
            {
                Program.Log("KHSX thay đổi (Rev #" + revId + "): +" + cntAdd + " thêm, -" + cntRem + " hủy, ↑" + cntInc + " tăng, ↓" + cntDec + " giảm" + (cntPo > 0 ? ", PO " + cntPo : "") + ", Δ=" + netDelta);
                PlanSnapJob.TriggerNow();

                DateTime rMin = DateTime.MaxValue, rMax = DateTime.MinValue;
                DateTime floorDay = today.AddDays(-14);
                foreach (var ch in changes)
                {
                    if (ch.ChangeType == "PO_CHANGE") continue;
                    if (ch.ShiftDate < floorDay || ch.ShiftDate > today) continue;
                    if (ch.ShiftDate < rMin) rMin = ch.ShiftDate;
                    if (ch.ShiftDate > rMax) rMax = ch.ShiftDate;
                }
                if (rMin <= rMax)
                {
                    DateTime a = rMin, b = rMax;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { AnalysisApi.RecalcOee(a, b); }
                        catch (Exception ex) { Program.Log("KHSX RecalcOee: " + ex.Message); }
                    });
                }
            }
        }

        static string FindSheetPartPath(ZipArchive zip, string targetFold)
        {
            var wbEntry = GetZipEntry(zip, "xl/workbook.xml");
            if (wbEntry == null) return null;

            string rid = null;
            using (var s = wbEntry.Open())
            using (var xr = XmlReader.Create(s, CreateXmlSettings()))
            {
                while (xr.Read())
                {
                    if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "sheet" && (xr.NamespaceURI == NsMain || string.IsNullOrEmpty(xr.NamespaceURI)))
                    {
                        string name = xr.GetAttribute("name");
                        if (!string.IsNullOrEmpty(name) && Fold(name) == targetFold)
                        {
                            rid = xr.GetAttribute("id", NsRels);
                            if (string.IsNullOrEmpty(rid)) rid = xr.GetAttribute("r:id");
                            break;
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(rid)) return null;

            var relsEntry = GetZipEntry(zip, "xl/_rels/workbook.xml.rels");
            if (relsEntry == null) return null;

            using (var s = relsEntry.Open())
            using (var xr = XmlReader.Create(s, CreateXmlSettings()))
            {
                while (xr.Read())
                {
                    if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "Relationship")
                    {
                        if (xr.GetAttribute("Id") == rid)
                        {
                            string target = xr.GetAttribute("Target");
                            if (string.IsNullOrEmpty(target)) return null;
                            target = target.Replace('\\', '/');
                            if (target.StartsWith("/"))
                                return target.Substring(1);
                            if (target.StartsWith("./"))
                                target = target.Substring(2);
                            return target.StartsWith("xl/", StringComparison.OrdinalIgnoreCase) ? target : ("xl/" + target);
                        }
                    }
                }
            }
            return null;
        }

        static List<string> ReadSharedStrings(ZipArchive zip)
        {
            var sst = new List<string>();
            var sstEntry = GetZipEntry(zip, "xl/sharedStrings.xml");
            if (sstEntry == null) return sst;

            using (var s = sstEntry.Open())
            using (var xr = XmlReader.Create(s, CreateXmlSettings()))
            {
                var sb = new StringBuilder();
                bool inSi = false, inT = false, inRph = false;
                while (xr.Read())
                {
                    if (xr.NodeType == XmlNodeType.Element)
                    {
                        string ln = xr.LocalName;
                        if (ln == "si")
                        {
                            sb.Clear();
                            if (xr.IsEmptyElement) sst.Add("");
                            else inSi = true;
                        }
                        else if (inSi && ln == "rPh")
                        {
                            if (!xr.IsEmptyElement) inRph = true;
                        }
                        else if (inSi && !inRph && ln == "t")
                        {
                            if (!xr.IsEmptyElement) inT = true;
                        }
                    }
                    else if (xr.NodeType == XmlNodeType.Text || xr.NodeType == XmlNodeType.SignificantWhitespace || xr.NodeType == XmlNodeType.Whitespace || xr.NodeType == XmlNodeType.CDATA)
                    {
                        if (inT) sb.Append(xr.Value);
                    }
                    else if (xr.NodeType == XmlNodeType.EndElement)
                    {
                        string ln = xr.LocalName;
                        if (ln == "t") inT = false;
                        else if (ln == "rPh") inRph = false;
                        else if (ln == "si")
                        {
                            sst.Add(sb.ToString());
                            inSi = false;
                            inT = false;
                            inRph = false;
                        }
                    }
                }
            }
            return sst;
        }

        static ZipArchiveEntry GetZipEntry(ZipArchive zip, string path)
        {
            string norm = path.Replace('\\', '/').TrimStart('/');
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                if (string.Equals(e.FullName.Replace('\\', '/').TrimStart('/'), norm, StringComparison.OrdinalIgnoreCase))
                    return e;
            }
            return null;
        }

        static XmlReaderSettings CreateXmlSettings()
        {
            return new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                IgnoreWhitespace = false
            };
        }

        static int ParseCol(string cellRef)
        {
            int col = 0;
            for (int i = 0; i < cellRef.Length; i++)
            {
                char ch = cellRef[i];
                if (ch >= 'A' && ch <= 'Z')
                    col = col * 26 + (ch - 'A' + 1);
                else if (ch >= 'a' && ch <= 'z')
                    col = col * 26 + (ch - 'a' + 1);
                else
                    break;
            }
            return col;
        }

        static string Text(Dictionary<int, CellVal> row, int col)
        {
            CellVal c;
            if (row == null || col <= 0 || !row.TryGetValue(col, out c)) return "";
            return c.Raw ?? "";
        }

        static double? Num(Dictionary<int, CellVal> row, int col)
        {
            CellVal c;
            if (row == null || col <= 0 || !row.TryGetValue(col, out c)) return null;
            if (c.IsStr || string.IsNullOrWhiteSpace(c.Raw)) return null;
            double v;
            if (!double.TryParse(c.Raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return null;
            if (double.IsNaN(v) || double.IsInfinity(v)) return null;
            return v;
        }

        static void AddErr(List<string> errs, string msg)
        {
            if (errs != null && errs.Count < MaxErrs)
                errs.Add(msg);
        }

        static string Trunc(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= maxLen ? s : s.Substring(0, maxLen);
        }

        static string Fold(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string n = s.Replace('đ', 'd').Replace('Đ', 'd').Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(n.Length);
            foreach (char ch in n)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                char lo = char.ToLowerInvariant(ch);
                if (char.IsLetterOrDigit(lo)) sb.Append(lo);
            }
            return sb.ToString();
        }
    }
}

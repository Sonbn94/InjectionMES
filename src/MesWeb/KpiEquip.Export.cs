using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MesWeb
{
    internal static partial class KpiEquipApi
    {
        static readonly XNamespace NsMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        static readonly DateTime ExcelEpoch = new DateTime(1899, 12, 30);

        static object ExportExcel(Ctx c)
        {
            if (!Installed()) throw new ApiException(400, "Chưa cài đặt bảng KPI Thiết bị (SQL 104).");
            string weekRaw = (c.Q("week", "") ?? "").Trim();
            if (!string.IsNullOrEmpty(weekRaw))
            {
                DateTime weekDate;
                if (!DateTime.TryParseExact(weekRaw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out weekDate))
                {
                    weekDate = c.QDate("week", DateTime.MinValue);
                    if (weekDate == DateTime.MinValue)
                        throw new ApiException(400, "Ngày tuần không hợp lệ (định dạng YYYY-MM-DD).");
                }
                return ExportWeeklyExcel(weekDate);
            }

            string ym = ParseMonth(c.Q("month", ""));
            EnsureMonthData(ym);

            DateTime mStart, mEnd, clipEnd;
            bool isClosed;
            string cutoffLabel;
            MonthWindow(ym, out mStart, out mEnd, out clipEnd, out isClosed, out cutoffLabel);

            var tMap = LoadTargetsMap(mStart.Year);
            var dtMach = Sql.Query(
                "SELECT m.MachineId, m.Code, m.Model, m.Area, m.DriveType, m.ClampTon, m.ManufactureDate, m.ManufactureYear, m.EquipStatus, m.Enabled, " +
                "       ISNULL(k.PlannedSec, 0) AS PlannedSec, ISNULL(k.RunSec, 0) AS RunSec, " +
                "       ISNULL(k.MinorStopSec, 0) AS MinorStopSec, ISNULL(k.MinorStopCount, 0) AS MinorStopCount, " +
                "       ISNULL(k.PmSec, 0) AS PmSec, k.MesOnlinePct " +
                "FROM dbo.Machine m " +
                "LEFT JOIN dbo.EquipKpiMonthly k ON k.MachineId = m.MachineId AND k.YearMonth = @ym " +
                "WHERE m.Enabled = 1 " +
                "ORDER BY m.SortOrder, m.Code",
                "@ym", ym);
            var dtBd = QueryBreakdowns(mStart, clipEnd);
            double? oee = QueryPeriodOee(mStart.Date, clipEnd.Date);

            byte[] data = BuildKpiWorkbook(dtMach, dtBd, tMap, mStart, clipEnd,
                "Kỳ báo cáo: Tháng " + mStart.ToString("MM/yyyy") + " (" + cutoffLabel + ")", oee);

            return new RawResult
            {
                ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                FileName = "KPI_Thiet_bi_" + ym + ".xlsx",
                Data = data
            };
        }

        static RawResult ExportWeeklyExcel(DateTime weekDate)
        {
            DateTime wStart, wEnd, clipEnd;
            string label;
            WeekWindow(weekDate, out wStart, out wEnd, out clipEnd, out label);

            string ym1 = wStart.ToString("yyyy-MM");
            EnsureMonthData(ym1);
            string ym2 = clipEnd.AddSeconds(-1).ToString("yyyy-MM");
            if (ym2 != ym1) EnsureMonthData(ym2);

            var tMap = LoadTargetsMap(wStart.Year);
            DateTime sd = wStart.Date;
            DateTime ed = clipEnd.Date;

            var dtMach = Sql.Query(
                ";WITH SeRaw AS (" +
                "  SELECT Id, MachineId, StartTime, LEAD(StartTime) OVER (PARTITION BY MachineId ORDER BY StartTime) AS NextTime, Status, ReasonCode " +
                "  FROM dbo.StatusEvent WHERE StartTime >= DATEADD(day, -7, @ms) AND StartTime < @ce" +
                "), SeClip AS (" +
                "  SELECT r.MachineId, r.ReasonCode, " +
                "         CASE WHEN r.StartTime < @ms THEN @ms ELSE r.StartTime END AS CStart, " +
                "         CASE WHEN ISNULL(r.NextTime, @ce) > @ce THEN @ce ELSE ISNULL(r.NextTime, @ce) END AS CEnd " +
                "  FROM SeRaw r WHERE ISNULL(r.NextTime, @ce) > @ms AND r.StartTime < @ce AND r.Status IN (2, 3)" +
                "), SeDur AS (" +
                "  SELECT c.MachineId, c.ReasonCode, DATEDIFF(second, c.CStart, c.CEnd) AS DurSec " +
                "  FROM SeClip c WHERE c.CEnd > c.CStart" +
                "), SeAgg AS (" +
                "  SELECT MachineId, " +
                "         SUM(CASE WHEN ReasonCode = 'DUNGNGAN' OR (ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec <= 3600) THEN 1 ELSE 0 END) AS MinorStopCount, " +
                "         SUM(CASE WHEN ReasonCode = 'DUNGNGAN' OR (ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec <= 3600) THEN CAST(DurSec AS bigint) ELSE 0 END) AS MinorStopSec, " +
                "         SUM(CASE WHEN ReasonCode = 'BAOTRI' THEN CAST(DurSec AS bigint) ELSE 0 END) AS PmSec " +
                "  FROM SeDur GROUP BY MachineId" +
                "), OeeAgg AS (" +
                "  SELECT MachineId, SUM(CAST(ISNULL(PlannedSec, 0) AS bigint)) AS PlannedSec, SUM(CAST(ISNULL(RunSec, 0) AS bigint)) AS RunSec " +
                "  FROM dbo.OeeShift WHERE ShiftDate >= @sd AND ShiftDate < @ed GROUP BY MachineId" +
                ") " +
                "SELECT m.MachineId, m.Code, m.Model, m.Area, m.DriveType, m.ClampTon, m.ManufactureDate, m.ManufactureYear, m.EquipStatus, m.Enabled, " +
                "       ISNULL(o.PlannedSec, 0) AS PlannedSec, ISNULL(o.RunSec, 0) AS RunSec, " +
                "       ISNULL(s.MinorStopSec, 0) AS MinorStopSec, ISNULL(s.MinorStopCount, 0) AS MinorStopCount, " +
                "       ISNULL(s.PmSec, 0) AS PmSec, CAST(NULL AS float) AS MesOnlinePct " +
                "FROM dbo.Machine m " +
                "LEFT JOIN OeeAgg o ON o.MachineId = m.MachineId " +
                "LEFT JOIN SeAgg s ON s.MachineId = m.MachineId " +
                "WHERE m.Enabled = 1 " +
                "ORDER BY m.SortOrder, m.Code",
                "@ms", wStart, "@ce", clipEnd, "@sd", sd, "@ed", ed);

            var dtBd = QueryBreakdowns(wStart, clipEnd);
            double? oee = QueryPeriodOee(sd, ed);

            byte[] data = BuildKpiWorkbook(dtMach, dtBd, tMap, wStart, clipEnd, "Kỳ báo cáo: " + label, oee);

            return new RawResult
            {
                ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                FileName = "KPI_Thiet_bi_Tuan_" + wStart.ToString("yyyy-MM-dd") + "_" + wEnd.AddDays(-1).ToString("yyyy-MM-dd") + ".xlsx",
                Data = data
            };
        }

        static Dictionary<string, double> LoadTargetsMap(int year)
        {
            var dtTargets = Sql.Query("SELECT KpiCode, TargetValue FROM dbo.EquipKpiTarget WHERE YearNo = @y", "@y", year);
            var tMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow r in dtTargets.Rows)
                tMap[Convert.ToString(r["KpiCode"])] = Convert.ToDouble(r["TargetValue"]);
            return tMap;
        }

        static DataTable QueryBreakdowns(DateTime mStart, DateTime clipEnd)
        {
            return clipEnd > mStart
                ? Sql.Query(
                    "SELECT b.Code, b.StartTime, m.Code AS MachineCode, b.CauseGroup, b.Description, b.PartName, b.PartSource, " +
                    "       b.WaitPartsStart, b.WaitPartsEnd, b.FixedAt, b.RepairHoursOverride, b.WaitHoursOverride, b.PartsCostVnd, b.Status " +
                    "FROM dbo.EquipBreakdownLog b " +
                    "INNER JOIN dbo.Machine m ON m.MachineId = b.MachineId " +
                    "WHERE b.StartTime < @ce AND ISNULL(b.FixedAt, @ce) > @ms " +
                    "ORDER BY b.StartTime DESC, b.BreakdownId DESC",
                    "@ms", mStart, "@ce", clipEnd)
                : new DataTable();
        }

        static double? QueryPeriodOee(DateTime sd, DateTime ed)
        {
            if (ed <= sd) return null;
            var dt = Sql.Query(
                "SELECT ISNULL(o.PlannedSec, 0) AS PlannedSec, ISNULL(o.RunSec, 0) AS RunSec, " +
                "       ISNULL(o.Shots, 0) AS Shots, ISNULL(o.TotalParts, 0) AS TotalParts, " +
                "       ISNULL(o.RejectParts, 0) AS RejectParts, o.Performance " +
                "FROM dbo.OeeShift o " +
                "INNER JOIN dbo.Machine m ON m.MachineId = o.MachineId " +
                "WHERE o.ShiftDate >= @sd AND o.ShiftDate < @ed",
                "@sd", sd, "@ed", ed);
            return AggOeeRows(dt.Rows.Cast<DataRow>()).Oee;
        }

        static byte[] BuildKpiWorkbook(DataTable dtMach, DataTable dtBd, Dictionary<string, double> tMap,
            DateTime winStart, DateTime clipEnd, string periodText, double? periodOee)
        {
            var asm = typeof(KpiEquipApi).Assembly;
            string resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("KPI_Thiet_bi_Mau.xlsx", StringComparison.OrdinalIgnoreCase));
            if (resName == null) throw new ApiException(500, "Không tìm thấy file mẫu KPI_Thiet_bi_Mau.xlsx trong MesWeb.");

            using (var ms = new MemoryStream())
            {
                using (var rs = asm.GetManifestResourceStream(resName)) rs.CopyTo(ms);
                ms.Position = 0;

                int bdCount = dtBd.Rows.Count;
                int lastBdRow = Math.Max(2, bdCount + 1); // dong 2..lastBdRow (it nhat 1 dong de cong thuc khong loi)

                using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, true))
                {
                    // Sheet 4: Nhat ky Hong hoc & Linh kien
                    UpdateEntryXml(zip, "xl/worksheets/sheet4.xml", doc => FillSheet4Breakdowns(doc, dtBd, winStart, clipEnd, lastBdRow));

                    // Sheet 2: Danh sach 37 May
                    UpdateEntryXml(zip, "xl/worksheets/sheet2.xml", doc => FillSheet2Machines(doc, dtMach));

                    // Sheet 3: Theo doi KPI 37 May
                    UpdateEntryXml(zip, "xl/worksheets/sheet3.xml", doc => FillSheet3Kpi(doc, dtMach, lastBdRow));

                    // Sheet 1: Tong quan KPI
                    UpdateEntryXml(zip, "xl/worksheets/sheet1.xml", doc => FillSheet1Overview(doc, periodText, tMap, lastBdRow, periodOee));

                    // Xoa xl/calcChain.xml + tham chieu trong [Content_Types].xml va workbook.xml.rels
                    RemoveCalcChain(zip);

                    // Workbook: bat fullCalcOnLoad="1" de Excel tu tinh lai toan bo cong thuc & ve lai 2 bieu do
                    UpdateEntryXml(zip, "xl/workbook.xml", doc =>
                    {
                        var calcPr = doc.Root.Element(NsMain + "calcPr");
                        if (calcPr == null) { calcPr = new XElement(NsMain + "calcPr"); doc.Root.Add(calcPr); }
                        calcPr.SetAttributeValue("fullCalcOnLoad", "1");
                    });
                }

                return ms.ToArray();
            }
        }

        static void RemoveCalcChain(ZipArchive zip)
        {
            var cc = zip.GetEntry("xl/calcChain.xml");
            if (cc != null) cc.Delete();

            UpdateEntryXml(zip, "[Content_Types].xml", doc =>
            {
                var toDel = doc.Root.Elements()
                    .Where(e => string.Equals((string)e.Attribute("PartName"), "/xl/calcChain.xml", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                foreach (var e in toDel) e.Remove();
            });

            UpdateEntryXml(zip, "xl/_rels/workbook.xml.rels", doc =>
            {
                var toDel = doc.Root.Elements()
                    .Where(e => ((string)e.Attribute("Target") ?? "").IndexOf("calcChain.xml", StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();
                foreach (var e in toDel) e.Remove();
            });
        }

        static void UpdateEntryXml(ZipArchive zip, string entryPath, Action<XDocument> edit)
        {
            var entry = zip.GetEntry(entryPath);
            if (entry == null) return;
            XDocument doc;
            using (var s = entry.Open()) doc = XDocument.Load(s);
            edit(doc);
            entry.Delete();
            var newEntry = zip.CreateEntry(entryPath, CompressionLevel.Optimal);
            using (var s = newEntry.Open())
            using (var w = new StreamWriter(s, new UTF8Encoding(false)))
                doc.Save(w, SaveOptions.DisableFormatting);
        }

        static void FillSheet1Overview(XDocument doc, string periodText, Dictionary<string, double> tMap, int lastBdRow, double? periodOee)
        {
            var sd = doc.Root.Element(NsMain + "sheetData");
            if (sd == null) return;

            SetCellText(sd, "A2", periodText);

            // Cap nhat muc tieu (Target) cot F theo bang dbo.EquipKpiTarget
            SetTarget(sd, "F5", tMap, "MACH-CNT", 1.0);
            SetTarget(sd, "F9", tMap, "BD-RATE", 0.01);
            SetTarget(sd, "F10", tMap, "UNPLAN-DT", 0.01);
            SetTarget(sd, "F11", tMap, "AVAIL", 0.01);
            SetTarget(sd, "F12", tMap, "MTBF", 1.0);
            SetTarget(sd, "F13", tMap, "MTBI", 1.0);
            SetTarget(sd, "F14", tMap, "MTTR", 1.0);
            SetTarget(sd, "F15", tMap, "BD-CNT", 1.0);
            SetTarget(sd, "F16", tMap, "MICRO-CNT", 1.0);
            SetTarget(sd, "F17", tMap, "MES-CONN", 0.01);
            SetTarget(sd, "F18", tMap, "SP-WAIT", 0.01);
            SetTarget(sd, "F19", tMap, "SP-SHARE", 0.01);
            SetTarget(sd, "F20", tMap, "MWT", 1.0);

            // Dong 21 (STT 17): Hieu suat thiet bi tong the - OEE (copy style tu dong 11)
            string[] cols21 = { "A", "B", "C", "D", "E", "F", "G", "H" };
            var row11 = sd.Elements(NsMain + "row").FirstOrDefault(x => (string)x.Attribute("r") == "11");
            bool row21Existed = sd.Elements(NsMain + "row").Any(x => (string)x.Attribute("r") == "21");
            foreach (string col in cols21)
            {
                var src = FindCell(sd, col + "11");
                var dst = GetOrCreateCell(sd, col + "21");
                if (src != null)
                {
                    var sa = src.Attribute("s");
                    if (sa != null) dst.SetAttributeValue("s", sa.Value);
                }
            }
            if (!row21Existed && row11 != null)
            {
                var row21 = sd.Elements(NsMain + "row").FirstOrDefault(x => (string)x.Attribute("r") == "21");
                string ht11 = (string)row11.Attribute("ht");
                if (row21 != null && !string.IsNullOrEmpty(ht11))
                {
                    row21.SetAttributeValue("ht", ht11);
                    row21.SetAttributeValue("customHeight", "1");
                }
            }
            SetCellNum(sd, "A21", 17);
            SetCellText(sd, "B21", "Hiệu suất thiết bị");
            SetCellText(sd, "C21", "Hiệu suất thiết bị tổng thể - OEE");
            SetCellText(sd, "D21", "%");
            if (periodOee.HasValue)
            {
                SetCellNum(sd, "E21", periodOee.Value);
            }
            else
            {
                var e21 = GetOrCreateCell(sd, "E21");
                var ta = e21.Attribute("t");
                if (ta != null) ta.Remove();
                e21.Elements(NsMain + "v").Remove();
                e21.Elements(NsMain + "f").Remove();
                e21.Elements(NsMain + "is").Remove();
            }
            double oeeTargetRaw;
            double oeeTarget = tMap.TryGetValue("OEE", out oeeTargetRaw) ? oeeTargetRaw * 0.01 : 0.85;
            SetCellNum(sd, "F21", oeeTarget);
            SetCellFormula(sd, "G21", "IF(E21=\"\",\"\",E21-F21)");
            SetCellFormula(sd, "H21", "IF(E21=\"\",\"\",IF(E21>=F21,\"Đạt\",IF(E21>=F21*0.95,\"Cảnh báo\",\"Chưa đạt\")))");

            // Cap nhat dai Sheet 4 trong cong thuc & xoa cached <v> cua moi o cong thuc
            UpdateSheet4RangeAndClearCache(sd, lastBdRow);

            // Dua dong OEE (dong 21) len dau bang (dong 5), lui 5..20 xuong 6..21
            MoveOeeRowToTop(sd);

            // Mo rong conditionalFormatting & dam bao dimension bao duoc dong 21
            foreach (var cf in doc.Root.Elements(NsMain + "conditionalFormatting"))
            {
                string sq = (string)cf.Attribute("sqref");
                if (!string.IsNullOrEmpty(sq) && sq.IndexOf("H5:H20", StringComparison.OrdinalIgnoreCase) >= 0)
                    cf.SetAttributeValue("sqref", Regex.Replace(sq, @"\bH5:H20\b", "H5:H21", RegexOptions.IgnoreCase));
            }
            var dim = doc.Root.Element(NsMain + "dimension");
            if (dim != null)
            {
                string rf = (string)dim.Attribute("ref");
                var m = !string.IsNullOrEmpty(rf) ? Regex.Match(rf, @"^([A-Z]+)(\d+):([A-Z]+)(\d+)$") : null;
                if (m != null && m.Success)
                {
                    string endCol = m.Groups[3].Value;
                    int endRow = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
                    if (ColIndex(endCol) < ColIndex("H") || endRow < 21)
                    {
                        string newCol = ColIndex(endCol) < ColIndex("H") ? "H" : endCol;
                        int newRow = Math.Max(21, endRow);
                        dim.SetAttributeValue("ref", m.Groups[1].Value + m.Groups[2].Value + ":" + newCol + newRow.ToString(CultureInfo.InvariantCulture));
                    }
                }
            }
        }

        static readonly Regex SameSheetCellRefRx = new Regex(
            @"""(?:""""|[^""])*""|(?:'(?:''|[^'])*'|[\p{L}0-9_.]+)!\$?[A-Za-z]{1,3}\$?\d+(?::\$?[A-Za-z]{1,3}\$?\d+)?|(?<![\p{L}0-9_!])(\$?[A-Za-z]{1,3}\$?)(\d+)(?![A-Za-z0-9_(])",
            RegexOptions.Compiled);

        static void MoveOeeRowToTop(XElement sd)
        {
            var rowsToMove = new List<KeyValuePair<int, XElement>>();
            foreach (var row in sd.Elements(NsMain + "row"))
            {
                int oldRow;
                if (int.TryParse((string)row.Attribute("r"), NumberStyles.Integer, CultureInfo.InvariantCulture, out oldRow)
                    && oldRow >= 5 && oldRow <= 21)
                {
                    rowsToMove.Add(new KeyValuePair<int, XElement>(oldRow, row));
                }
            }
            if (rowsToMove.Count == 0) return;

            foreach (var item in rowsToMove)
            {
                int oldRow = item.Key;
                int newRow = oldRow == 21 ? 5 : oldRow + 1;
                string newRowStr = newRow.ToString(CultureInfo.InvariantCulture);
                var row = item.Value;
                row.SetAttributeValue("r", newRowStr);

                foreach (var c in row.Elements(NsMain + "c"))
                {
                    string col = ColLetters((string)c.Attribute("r"));
                    if (!string.IsNullOrEmpty(col))
                        c.SetAttributeValue("r", col + newRowStr);

                    var f = c.Element(NsMain + "f");
                    if (f != null)
                    {
                        if (!string.IsNullOrEmpty(f.Value))
                        {
                            f.Value = SameSheetCellRefRx.Replace(f.Value, m =>
                            {
                                if (!m.Groups[2].Success) return m.Value;
                                int refRow;
                                if (int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out refRow)
                                    && refRow == oldRow)
                                    return m.Groups[1].Value + newRowStr;
                                return m.Value;
                            });
                        }
                        var refAttr = f.Attribute("ref");   // shared formula: dời vùng ref theo dòng (G5:G16 -> G6:G17), sai thì Excel không mở được
                        if (refAttr != null && (string)f.Attribute("t") == "shared")
                            refAttr.Value = Regex.Replace(refAttr.Value, @"([A-Z]+)(\d+)", m => { int rr = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); return m.Groups[1].Value + (rr >= 5 && rr <= 20 ? rr + 1 : rr).ToString(CultureInfo.InvariantCulture); });
                        c.Elements(NsMain + "v").Remove();
                        if ((string)c.Attribute("t") == "str") c.Attribute("t").Remove();
                    }
                }

                var sortedCells = row.Elements(NsMain + "c")
                    .OrderBy(c => ColIndex(ColLetters((string)c.Attribute("r"))))
                    .ToList();
                foreach (var c in sortedCells) c.Remove();
                foreach (var c in sortedCells) row.Add(c);
            }

            var sortedRows = sd.Elements(NsMain + "row")
                .OrderBy(x =>
                {
                    int rn;
                    return int.TryParse((string)x.Attribute("r"), NumberStyles.Integer, CultureInfo.InvariantCulture, out rn) ? rn : int.MaxValue;
                })
                .ToList();
            foreach (var r in sortedRows) r.Remove();
            foreach (var r in sortedRows) sd.Add(r);

            for (int r = 5; r <= 21; r++)
                SetCellNum(sd, "A" + r.ToString(CultureInfo.InvariantCulture), r - 4);
        }

        static void SetTarget(XElement sd, string cellRef, Dictionary<string, double> tMap, string code, double scale)
        {
            double v;
            if (tMap.TryGetValue(code, out v)) SetCellNum(sd, cellRef, v * scale);
        }

        static void FillSheet2Machines(XDocument sdDoc, DataTable dtMach)
        {
            var sd = sdDoc.Root.Element(NsMain + "sheetData");
            if (sd == null) return;
            int maxRows = Math.Min(37, dtMach.Rows.Count);
            for (int i = 0; i < maxRows; i++)
            {
                DataRow r = dtMach.Rows[i];
                int rowNum = i + 2;
                string code = Convert.ToString(r["Code"]);
                string model = r["Model"] is DBNull ? "" : Convert.ToString(r["Model"]);
                string area = r["Area"] is DBNull ? "" : Convert.ToString(r["Area"]);
                string drive = r["DriveType"] is DBNull ? "" : Convert.ToString(r["DriveType"]);
                string mDate = r["ManufactureDate"] is DBNull || string.IsNullOrWhiteSpace(Convert.ToString(r["ManufactureDate"]))
                    ? (r["ManufactureYear"] is DBNull ? "" : Convert.ToString(r["ManufactureYear"]))
                    : Convert.ToString(r["ManufactureDate"]).Trim();
                string eqSt = r["EquipStatus"] is DBNull ? "Đang chạy" : Convert.ToString(r["EquipStatus"]);
                bool hasMes = !(r["MesOnlinePct"] is DBNull) && Convert.ToDouble(r["MesOnlinePct"]) > 0;

                SetCellText(sd, "A" + rowNum, code);
                if (!string.IsNullOrEmpty(model)) SetCellText(sd, "B" + rowNum, model);
                if (!string.IsNullOrEmpty(area)) SetCellText(sd, "C" + rowNum, area);
                if (!string.IsNullOrEmpty(drive)) SetCellText(sd, "D" + rowNum, drive);
                if (!(r["ClampTon"] is DBNull)) SetCellNum(sd, "E" + rowNum, Convert.ToDouble(r["ClampTon"]));
                if (!string.IsNullOrEmpty(mDate)) SetCellText(sd, "F" + rowNum, mDate);
                // Cot G, H, I giu nguyen cua template (tu dong hoa quan ly tay)
                SetCellText(sd, "J" + rowNum, hasMes ? "Đã kết nối" : "Chưa kết nối");
                SetCellText(sd, "K" + rowNum, eqSt);
            }
            UpdateSheet4RangeAndClearCache(sd, 4);
        }

        static void FillSheet3Kpi(XDocument doc, DataTable dtMach, int lastBdRow)
        {
            var sd = doc.Root.Element(NsMain + "sheetData");
            if (sd == null) return;
            int maxRows = Math.Min(37, dtMach.Rows.Count);
            for (int i = 0; i < maxRows; i++)
            {
                DataRow r = dtMach.Rows[i];
                int rowNum = i + 2;
                double planH = Math.Round(Lng(r, "PlannedSec") / 3600.0, 1);
                double minorH = Math.Round(Lng(r, "MinorStopSec") / 3600.0, 1);
                double pmH = Math.Round(Lng(r, "PmSec") / 3600.0, 1);
                long microCnt = LngI(r, "MinorStopCount");

                SetCellNum(sd, "C" + rowNum, planH);
                SetCellFormula(sd, "E" + rowNum, "IF(OR(B" + rowNum + "=\"Tự động\",B" + rowNum + "=\"Bán tự động\"),D" + rowNum + ",0)");
                SetCellNum(sd, "J" + rowNum, minorH);
                SetCellNum(sd, "K" + rowNum, pmH);
                SetCellNum(sd, "T" + rowNum, microCnt);
            }
            for (int rowNum = maxRows + 2; rowNum <= 38; rowNum++)
            {
                var ec = FindCell(sd, "E" + rowNum);
                if (ec != null && ec.Element(NsMain + "f") == null)
                    SetCellNum(sd, "E" + rowNum, 0);
            }
            UpdateSheet4RangeAndClearCache(sd, lastBdRow);
        }

        static void FillSheet4Breakdowns(XDocument doc, DataTable dtBd, DateTime mStart, DateTime clipEnd, int lastBdRow)
        {
            var sd = doc.Root.Element(NsMain + "sheetData");
            if (sd == null) return;

            var row2Template = sd.Elements(NsMain + "row").FirstOrDefault(x => (string)x.Attribute("r") == "2");
            var rowTotalTemplate = sd.Elements(NsMain + "row").FirstOrDefault(x => (string)x.Attribute("r") == "5");
            if (row2Template == null || rowTotalTemplate == null) return;

            // Luu style s="..." cua tung cot A..L tu dong 2 va dong 5
            var colStyles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in row2Template.Elements(NsMain + "c"))
                colStyles[ColLetters((string)c.Attribute("r"))] = (string)c.Attribute("s");
            string row2Ht = (string)row2Template.Attribute("ht");

            var totStyles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in rowTotalTemplate.Elements(NsMain + "c"))
                totStyles[ColLetters((string)c.Attribute("r"))] = (string)c.Attribute("s");
            string totHt = (string)rowTotalTemplate.Attribute("ht");

            // Xoa tat ca dong >= 2 de dung lai sach se theo dung so luong su co thuc te
            var toRemove = sd.Elements(NsMain + "row").Where(x => int.Parse((string)x.Attribute("r")) >= 2).ToList();
            foreach (var x in toRemove) x.Remove();

            if (dtBd.Rows.Count == 0)
            {
                // Chen 1 dong trong mau o dong 2 de cong thuc SUM/COUNTIF khong bao loi
                var emptyRow = new XElement(NsMain + "row", new XAttribute("r", "2"));
                if (!string.IsNullOrEmpty(row2Ht)) { emptyRow.Add(new XAttribute("ht", row2Ht), new XAttribute("customHeight", "1")); }
                foreach (var col in new[] { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L" })
                {
                    var ce = new XElement(NsMain + "c", new XAttribute("r", col + "2"));
                    string st; if (colStyles.TryGetValue(col, out st) && !string.IsNullOrEmpty(st)) ce.Add(new XAttribute("s", st));
                    if (col == "J") ce.Add(new XElement(NsMain + "f", "H2+I2"));
                    emptyRow.Add(ce);
                }
                sd.Add(emptyRow);
            }
            else
            {
                int rNum = 2;
                foreach (DataRow br in dtBd.Rows)
                {
                    DateTime st = (DateTime)br["StartTime"];
                    bool inM = st >= mStart && st < clipEnd;
                    double wH = Math.Round(CalcOverlapHours(br, "WaitHoursOverride", "WaitPartsStart", "WaitPartsEnd", "FixedAt", mStart, clipEnd, inM), 1);
                    double totH = OverlapHours(st, br["FixedAt"] is DBNull ? clipEnd : (DateTime)br["FixedAt"], mStart, clipEnd);
                    double rH = Math.Round(!(br["RepairHoursOverride"] is DBNull)
                        ? (inM ? Convert.ToDouble(br["RepairHoursOverride"]) : 0.0)
                        : Math.Max(0.0, totH - wH), 1);

                    string cg = Convert.ToString(br["CauseGroup"]);
                    if (string.Equals(cg, "Lỗi Robot / Ngoại vi", StringComparison.OrdinalIgnoreCase))
                        cg = "Lỗi Robot / Tự động hóa"; // khop 100% E31 cua Sheet 1

                    var rowEl = new XElement(NsMain + "row", new XAttribute("r", rNum.ToString()));
                    if (!string.IsNullOrEmpty(row2Ht)) { rowEl.Add(new XAttribute("ht", row2Ht), new XAttribute("customHeight", "1")); }

                    rowEl.Add(MakeTextCell("A" + rNum, colStyles, Convert.ToString(br["Code"])));
                    rowEl.Add(MakeNumCell("B" + rNum, colStyles, Math.Floor((st.Date - ExcelEpoch).TotalDays)));
                    rowEl.Add(MakeTextCell("C" + rNum, colStyles, Convert.ToString(br["MachineCode"])));
                    rowEl.Add(MakeTextCell("D" + rNum, colStyles, cg));
                    rowEl.Add(MakeTextCell("E" + rNum, colStyles, br["Description"] is DBNull ? "" : Convert.ToString(br["Description"])));
                    rowEl.Add(MakeTextCell("F" + rNum, colStyles, br["PartName"] is DBNull ? "" : Convert.ToString(br["PartName"])));
                    rowEl.Add(MakeTextCell("G" + rNum, colStyles, br["PartSource"] is DBNull ? "" : Convert.ToString(br["PartSource"])));
                    rowEl.Add(MakeNumCell("H" + rNum, colStyles, rH));
                    rowEl.Add(MakeNumCell("I" + rNum, colStyles, wH));
                    rowEl.Add(MakeFormulaCell("J" + rNum, colStyles, "H" + rNum + "+I" + rNum));
                    rowEl.Add(MakeNumCell("K" + rNum, colStyles, Lng(br, "PartsCostVnd")));
                    rowEl.Add(MakeTextCell("L" + rNum, colStyles, br["Status"] is DBNull ? "" : Convert.ToString(br["Status"])));
                    sd.Add(rowEl);
                    rNum++;
                }
            }

            // Dong TONG CONG o lastBdRow + 1
            int totRow = lastBdRow + 1;
            var totEl = new XElement(NsMain + "row", new XAttribute("r", totRow.ToString()));
            if (!string.IsNullOrEmpty(totHt)) { totEl.Add(new XAttribute("ht", totHt), new XAttribute("customHeight", "1")); }
            totEl.Add(MakeTextCell("A" + totRow, totStyles, "TỔNG CỘNG"));
            totEl.Add(MakeFormulaCell("B" + totRow, totStyles, "COUNTA(A2:A" + lastBdRow + ")&\" sự cố\""));
            foreach (var col in new[] { "C", "D", "E", "F", "G" })
                totEl.Add(MakeTextCell(col + totRow, totStyles, ""));
            totEl.Add(MakeFormulaCell("H" + totRow, totStyles, "SUM(H2:H" + lastBdRow + ")"));
            totEl.Add(MakeFormulaCell("I" + totRow, totStyles, "SUM(I2:I" + lastBdRow + ")"));
            totEl.Add(MakeFormulaCell("J" + totRow, totStyles, "SUM(J2:J" + lastBdRow + ")"));
            totEl.Add(MakeFormulaCell("K" + totRow, totStyles, "SUM(K2:K" + lastBdRow + ")"));
            totEl.Add(MakeFormulaCell("L" + totRow, totStyles,
                "COUNTIF(L2:L" + lastBdRow + ",\"Đã khắc phục\")&\" Đã xong / \"&COUNTIF(L2:L" + lastBdRow + ",\"Đang chờ linh kiện\")&\" Chờ LK\""));
            sd.Add(totEl);

            // Cap nhat conditionalFormatting & dimension
            int cfEnd = Math.Max(13, lastBdRow);
            foreach (var cf in doc.Root.Elements(NsMain + "conditionalFormatting"))
            {
                string sq = (string)cf.Attribute("sqref");
                if (!string.IsNullOrEmpty(sq))
                    cf.SetAttributeValue("sqref", Regex.Replace(sq, @":([A-Z]+)\d+\b", ":$1" + cfEnd));
            }
            var dim = doc.Root.Element(NsMain + "dimension");
            if (dim != null) dim.SetAttributeValue("ref", "A1:L" + totRow);
        }

        static void UpdateSheet4RangeAndClearCache(XElement sd, int lastBdRow)
        {
            foreach (var f in sd.Descendants(NsMain + "f"))
            {
                if (!string.IsNullOrEmpty(f.Value) && lastBdRow != 4)
                {
                    f.Value = f.Value
                        .Replace("$C$2:$C$4", "$C$2:$C$" + lastBdRow)
                        .Replace("$D$2:$D$4", "$D$2:$D$" + lastBdRow)
                        .Replace("$H$2:$H$4", "$H$2:$H$" + lastBdRow)
                        .Replace("$I$2:$I$4", "$I$2:$I$" + lastBdRow);
                }
                var cell = f.Parent;
                if (cell != null)
                {
                    var v = cell.Element(NsMain + "v");
                    if (v != null) v.Remove();
                    // Xoa t="str" de Excel tu danh gia lai kieu tra ve cua cong thuc
                    if ((string)cell.Attribute("t") == "str") cell.Attribute("t").Remove();
                }
            }
        }

        static XElement FindCell(XElement sd, string cellRef)
        {
            return sd.Descendants(NsMain + "c").FirstOrDefault(x => string.Equals((string)x.Attribute("r"), cellRef, StringComparison.OrdinalIgnoreCase));
        }

        static void SetCellText(XElement sd, string cellRef, string text)
        {
            var c = GetOrCreateCell(sd, cellRef);
            c.SetAttributeValue("t", "inlineStr");
            c.Elements(NsMain + "v").Remove();
            c.Elements(NsMain + "f").Remove();
            c.Elements(NsMain + "is").Remove();
            c.Add(new XElement(NsMain + "is", new XElement(NsMain + "t", text ?? "")));
        }

        static void SetCellNum(XElement sd, string cellRef, double val)
        {
            var c = GetOrCreateCell(sd, cellRef);
            var ta = c.Attribute("t");
            if (ta != null) ta.Remove();
            c.Elements(NsMain + "f").Remove();
            c.Elements(NsMain + "is").Remove();
            var v = c.Element(NsMain + "v");
            if (v == null) { v = new XElement(NsMain + "v"); c.Add(v); }
            v.Value = val.ToString(CultureInfo.InvariantCulture);
        }

        static void SetCellFormula(XElement sd, string cellRef, string formula)
        {
            var c = GetOrCreateCell(sd, cellRef);
            var ta = c.Attribute("t");
            if (ta != null) ta.Remove();
            c.Elements(NsMain + "v").Remove();
            c.Elements(NsMain + "is").Remove();
            var f = c.Element(NsMain + "f");
            if (f == null) { f = new XElement(NsMain + "f"); c.Add(f); }
            f.Value = formula ?? "";
        }

        static XElement GetOrCreateCell(XElement sd, string cellRef)
        {
            var c = FindCell(sd, cellRef);
            if (c != null) return c;

            string col = ColLetters(cellRef);
            string rowStr = cellRef.Substring(col.Length);
            int rowNum = int.Parse(rowStr, CultureInfo.InvariantCulture);
            var row = sd.Elements(NsMain + "row").FirstOrDefault(x => (string)x.Attribute("r") == rowStr);
            if (row == null)
            {
                row = new XElement(NsMain + "row", new XAttribute("r", rowStr));
                var nextRow = sd.Elements(NsMain + "row").FirstOrDefault(x => int.Parse((string)x.Attribute("r"), CultureInfo.InvariantCulture) > rowNum);
                if (nextRow != null) nextRow.AddBeforeSelf(row);
                else sd.Add(row);
            }

            c = new XElement(NsMain + "c", new XAttribute("r", cellRef));
            int targetColIdx = ColIndex(col);
            var nextCell = row.Elements(NsMain + "c").FirstOrDefault(x => ColIndex(ColLetters((string)x.Attribute("r"))) > targetColIdx);
            if (nextCell != null) nextCell.AddBeforeSelf(c);
            else row.Add(c);
            return c;
        }

        static int ColIndex(string col)
        {
            int idx = 0;
            for (int i = 0; i < col.Length; i++)
                idx = idx * 26 + (char.ToUpperInvariant(col[i]) - 'A' + 1);
            return idx;
        }

        struct OeeWeekAgg
        {
            public long PlanSec, RunSec, StopSec, Shots, Parts, Rej;
            public double? A, P, Q, Oee, StopRatio;
        }

        static OeeWeekAgg AggOeeRows(IEnumerable<DataRow> rows)
        {
            long plan = 0, run = 0, shots = 0, parts = 0, rej = 0, pd = 0;
            double pn = 0;
            foreach (DataRow r in rows)
            {
                long ps = LngI(r, "PlannedSec");
                long rs = LngI(r, "RunSec");
                plan += ps;
                run += rs;
                shots += LngI(r, "Shots");
                parts += LngI(r, "TotalParts");
                rej += LngI(r, "RejectParts");
                if (!(r["Performance"] is DBNull) && rs > 0)
                {
                    pn += Convert.ToDouble(r["Performance"]) * rs;
                    pd += rs;
                }
            }
            double? a = plan > 0 ? Math.Min(1.0, (double)run / plan) : (double?)null;
            double? p = pd > 0 ? pn / pd : (a.HasValue ? 1.0 : (double?)null);
            double? q = parts > 0 ? Math.Min(1.0, (double)(parts - Math.Min(rej, parts)) / parts) : (a.HasValue ? 1.0 : (double?)null);
            double? oee = !a.HasValue ? (double?)null : (run == 0 ? 0.0 : a.Value * p.Value * q.Value);
            long stop = Math.Max(0L, plan - run);
            double? stopRatio = plan > 0 ? (double)stop / plan : (double?)null;
            return new OeeWeekAgg
            {
                PlanSec = plan, RunSec = run, StopSec = stop,
                Shots = shots, Parts = parts, Rej = rej,
                A = a, P = p, Q = q, Oee = oee, StopRatio = stopRatio
            };
        }

        static XElement MakeTextCell(string cellRef, Dictionary<string, string> styles, string text)
        {
            var c = new XElement(NsMain + "c", new XAttribute("r", cellRef), new XAttribute("t", "inlineStr"));
            string st; if (styles.TryGetValue(ColLetters(cellRef), out st) && !string.IsNullOrEmpty(st)) c.Add(new XAttribute("s", st));
            c.Add(new XElement(NsMain + "is", new XElement(NsMain + "t", text ?? "")));
            return c;
        }

        static XElement MakeNumCell(string cellRef, Dictionary<string, string> styles, double val)
        {
            var c = new XElement(NsMain + "c", new XAttribute("r", cellRef));
            string st; if (styles.TryGetValue(ColLetters(cellRef), out st) && !string.IsNullOrEmpty(st)) c.Add(new XAttribute("s", st));
            c.Add(new XElement(NsMain + "v", val.ToString(CultureInfo.InvariantCulture)));
            return c;
        }

        static XElement MakeFormulaCell(string cellRef, Dictionary<string, string> styles, string formula)
        {
            var c = new XElement(NsMain + "c", new XAttribute("r", cellRef));
            string st; if (styles.TryGetValue(ColLetters(cellRef), out st) && !string.IsNullOrEmpty(st)) c.Add(new XAttribute("s", st));
            c.Add(new XElement(NsMain + "f", formula));
            return c;
        }

        static string ColLetters(string cellRef)
        {
            if (string.IsNullOrEmpty(cellRef)) return "";
            int i = 0;
            while (i < cellRef.Length && char.IsLetter(cellRef[i])) i++;
            return cellRef.Substring(0, i);
        }
    }
}

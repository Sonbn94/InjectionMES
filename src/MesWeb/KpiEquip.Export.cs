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

            byte[] data = BuildKpiWorkbook(dtMach, dtBd, tMap, mStart, clipEnd,
                "Kỳ báo cáo: Tháng " + mStart.ToString("MM/yyyy") + " (" + cutoffLabel + ")", null);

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

            var dtOeeWeek = Sql.Query(
                "SELECT o.MachineId, m.Code AS MachineCode, o.ShiftDate, o.ShiftId, " +
                "       ISNULL(o.PlannedSec, 0) AS PlannedSec, ISNULL(o.RunSec, 0) AS RunSec, " +
                "       ISNULL(o.Shots, 0) AS Shots, ISNULL(o.TotalParts, 0) AS TotalParts, " +
                "       ISNULL(o.RejectParts, 0) AS RejectParts, o.Performance " +
                "FROM dbo.OeeShift o " +
                "INNER JOIN dbo.Machine m ON m.MachineId = o.MachineId " +
                "WHERE o.ShiftDate >= @sd AND o.ShiftDate < @ed " +
                "ORDER BY o.ShiftDate, o.ShiftId, m.SortOrder, m.Code",
                "@sd", sd, "@ed", ed);

            var dtMachPlanMold = Sql.Query(
                ";WITH Shifts AS (" +
                "  SELECT MachineId, ShiftDate, ShiftId, ShiftStart, ShiftEnd " +
                "  FROM dbo.vw_OeeShift WHERE ShiftDate >= @sd AND ShiftDate < @ed" +
                "), ShMold AS (" +
                "  SELECT sh.MachineId, o.ShiftDate, o.ShiftId, sh.MoldId, SUM(sh.Shots) AS Shots, " +
                "         ROW_NUMBER() OVER (PARTITION BY sh.MachineId, o.ShiftDate, o.ShiftId ORDER BY SUM(sh.Shots) DESC, MAX(sh.HourStart) DESC) AS rn " +
                "  FROM Shifts o " +
                "  JOIN dbo.ShotHour sh ON sh.MachineId = o.MachineId AND sh.HourStart >= o.ShiftStart AND sh.HourStart < o.ShiftEnd AND sh.MoldId IS NOT NULL " +
                "  GROUP BY sh.MachineId, o.ShiftDate, o.ShiftId, sh.MoldId" +
                "), Pick AS (" +
                "  SELECT o.MachineId, o.ShiftDate, o.ShiftId, " +
                "         COALESCE(s.MoldId, (SELECT TOP 1 mc.MoldId FROM dbo.MoldChange mc WHERE mc.MachineId = o.MachineId AND mc.StartTime < o.ShiftEnd ORDER BY mc.StartTime DESC, mc.Id DESC)) AS MoldId " +
                "  FROM Shifts o " +
                "  LEFT JOIN ShMold s ON s.MachineId = o.MachineId AND s.ShiftDate = o.ShiftDate AND s.ShiftId = o.ShiftId AND s.rn = 1" +
                "), PlanByMold AS (" +
                "  SELECT ps.ShiftDate, ps.ShiftId, pim.MoldId, " +
                "         CAST(ROUND(SUM(CASE WHEN ISNULL(ps.Machines, 1) > 1 THEN 1.0 * ps.PlanQty / ps.Machines ELSE ps.PlanQty END), 0) AS INT) AS PlanQty " +
                "  FROM dbo.PlanShift ps " +
                "  JOIN dbo.PlanItemMold pim ON pim.ItemCode = ps.ItemCode " +
                "  WHERE ps.ShiftDate >= @sd AND ps.ShiftDate < @ed AND ps.PlanQty > 0 " +
                "  GROUP BY ps.ShiftDate, ps.ShiftId, pim.MoldId" +
                "), PlanMach AS (" +
                "  SELECT p.MachineId, SUM(pm.PlanQty) AS PlanQty " +
                "  FROM Pick p " +
                "  JOIN PlanByMold pm ON pm.ShiftDate = p.ShiftDate AND pm.ShiftId = p.ShiftId AND pm.MoldId = p.MoldId " +
                "  GROUP BY p.MachineId" +
                "), RanMolds AS (" +
                "  SELECT sh.MachineId, m.Code AS MoldCode, SUM(sh.Shots) AS Shots " +
                "  FROM dbo.ShotHour sh " +
                "  JOIN dbo.Mold m ON m.MoldId = sh.MoldId " +
                "  WHERE sh.HourStart >= @ws AND sh.HourStart < @ce AND sh.Shots > 0 AND sh.MoldId IS NOT NULL " +
                "  GROUP BY sh.MachineId, m.Code" +
                ") " +
                "SELECT m.MachineId, ISNULL(pm.PlanQty, 0) AS PlanQty, " +
                "       STUFF((SELECT N', ' + r.MoldCode FROM RanMolds r WHERE r.MachineId = m.MachineId ORDER BY r.Shots DESC, r.MoldCode FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, N'') AS MoldCodes " +
                "FROM dbo.Machine m " +
                "LEFT JOIN PlanMach pm ON pm.MachineId = m.MachineId " +
                "WHERE m.Enabled = 1",
                "@sd", sd, "@ed", ed, "@ws", wStart, "@ce", clipEnd);

            byte[] data = BuildKpiWorkbook(dtMach, dtBd, tMap, wStart, clipEnd, "Kỳ báo cáo: " + label,
                (zip, hdrS, numS, txtS) => AddWeeklySheets(zip, label, dtMach, dtOeeWeek, dtMachPlanMold, hdrS, numS, txtS));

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

        static byte[] BuildKpiWorkbook(DataTable dtMach, DataTable dtBd, Dictionary<string, double> tMap,
            DateTime winStart, DateTime clipEnd, string periodText, Action<ZipArchive, string, string, string> extraSheets)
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
                string hdrStyle = null, numStyle = null, txtStyle = null;

                using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, true))
                {
                    // Sheet 4: Nhat ky Hong hoc & Linh kien
                    UpdateEntryXml(zip, "xl/worksheets/sheet4.xml", doc => FillSheet4Breakdowns(doc, dtBd, winStart, clipEnd, lastBdRow));

                    // Sheet 2: Danh sach 37 May
                    UpdateEntryXml(zip, "xl/worksheets/sheet2.xml", doc => FillSheet2Machines(doc, dtMach));

                    // Sheet 3: Theo doi KPI 37 May (dong thoi doc style mau A1, C2, A2)
                    UpdateEntryXml(zip, "xl/worksheets/sheet3.xml", doc =>
                    {
                        var sd3 = doc.Root.Element(NsMain + "sheetData");
                        if (sd3 != null)
                        {
                            var a1 = FindCell(sd3, "A1"); if (a1 != null) hdrStyle = (string)a1.Attribute("s");
                            var c2 = FindCell(sd3, "C2"); if (c2 != null) numStyle = (string)c2.Attribute("s");
                            var a2 = FindCell(sd3, "A2"); if (a2 != null) txtStyle = (string)a2.Attribute("s");
                        }
                        FillSheet3Kpi(doc, dtMach, lastBdRow);
                    });

                    // Sheet 1: Tong quan KPI
                    UpdateEntryXml(zip, "xl/worksheets/sheet1.xml", doc => FillSheet1Overview(doc, periodText, tMap, lastBdRow));

                    // Cac sheet bo sung (neu co, VD: xuat theo tuan)
                    if (extraSheets != null) extraSheets(zip, hdrStyle, numStyle, txtStyle);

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

        static void FillSheet1Overview(XDocument doc, string periodText, Dictionary<string, double> tMap, int lastBdRow)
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

            // Cap nhat dai Sheet 4 trong cong thuc & xoa cached <v> cua moi o cong thuc
            UpdateSheet4RangeAndClearCache(sd, lastBdRow);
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
            var c = FindCell(sd, cellRef);
            if (c == null) return;
            c.SetAttributeValue("t", "inlineStr");
            c.Elements(NsMain + "v").Remove();
            c.Elements(NsMain + "f").Remove();
            c.Elements(NsMain + "is").Remove();
            c.Add(new XElement(NsMain + "is", new XElement(NsMain + "t", text ?? "")));
        }

        static void SetCellNum(XElement sd, string cellRef, double val)
        {
            var c = FindCell(sd, cellRef);
            if (c == null) return;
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

        static string ColLetter(int colIndex1Based)
        {
            string s = "";
            int n = colIndex1Based;
            while (n > 0)
            {
                n--;
                s = (char)('A' + (n % 26)) + s;
                n /= 26;
            }
            return s;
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

        static void AddWeeklySheets(ZipArchive zip, string label, DataTable dtMach, DataTable dtOeeWeek, DataTable dtMachPlanMold,
            string hdrStyle, string numStyle, string txtStyle)
        {
            var doc6 = BuildSheet6WeeklyOee(label, dtMach, dtOeeWeek, hdrStyle, numStyle, txtStyle);
            AddExtraWorksheet(zip, "sheet6.xml", "OEE tổng hợp tuần", doc6, "rIdKpiW6");

            var doc7 = BuildSheet7WeeklyOverview(label, dtMach, dtOeeWeek, dtMachPlanMold, hdrStyle, numStyle, txtStyle);
            AddExtraWorksheet(zip, "sheet7.xml", "Tổng quan tuần", doc7, "rIdKpiW7");
        }

        static void AddExtraWorksheet(ZipArchive zip, string sheetFileName, string sheetName, XDocument sheetDoc, string rId)
        {
            string entryPath = "xl/worksheets/" + sheetFileName;
            var existing = zip.GetEntry(entryPath);
            if (existing != null) existing.Delete();
            var entry = zip.CreateEntry(entryPath, CompressionLevel.Optimal);
            using (var s = entry.Open())
            using (var w = new StreamWriter(s, new UTF8Encoding(false)))
                sheetDoc.Save(w, SaveOptions.DisableFormatting);

            UpdateEntryXml(zip, "xl/workbook.xml", doc =>
            {
                var sheets = doc.Root.Element(NsMain + "sheets");
                if (sheets == null) return;
                int nextId = sheets.Elements(NsMain + "sheet").Select(x => (int?)x.Attribute("sheetId") ?? 0).DefaultIfEmpty(0).Max() + 1;
                XNamespace nsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                sheets.Add(new XElement(NsMain + "sheet",
                    new XAttribute("name", sheetName),
                    new XAttribute("sheetId", nextId),
                    new XAttribute(nsR + "id", rId)));
            });

            UpdateEntryXml(zip, "xl/_rels/workbook.xml.rels", doc =>
            {
                XNamespace nsRel = doc.Root.Name.Namespace;
                doc.Root.Add(new XElement(nsRel + "Relationship",
                    new XAttribute("Id", rId),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                    new XAttribute("Target", "worksheets/" + sheetFileName)));
            });

            UpdateEntryXml(zip, "[Content_Types].xml", doc =>
            {
                XNamespace nsCt = doc.Root.Name.Namespace;
                doc.Root.Add(new XElement(nsCt + "Override",
                    new XAttribute("PartName", "/xl/worksheets/" + sheetFileName),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
            });
        }

        static XDocument BuildSheet6WeeklyOee(string label, DataTable dtMach, DataTable dtOeeWeek,
            string hdrStyle, string numStyle, string txtStyle)
        {
            var sd = new XElement(NsMain + "sheetData");
            int rowNum = 1;
            sd.Add(MakeSheetRow(rowNum++, new[] { InlineStrCell("A1", hdrStyle, "OEE TỔNG HỢP TUẦN — " + label) }));
            rowNum++; // dong trong

            var allRows = dtOeeWeek.Rows.Cast<DataRow>().ToList();
            string[] colsTail = {
                "Giờ KH (h)", "Giờ chạy (h)", "Tổng dừng (h)", "Tỉ lệ dừng (%)",
                "HS thời gian A (%)", "HS tính năng P (%)", "Chất lượng Q (%)", "OEE (%)",
                "Shot", "Sản phẩm", "SP lỗi"
            };

            // Khoi 1: TONG TUAN
            AddOeeBlockHeader(sd, ref rowNum, "Kỳ", colsTail, hdrStyle);
            AddOeeAggRow(sd, rowNum++, "TỔNG TUẦN", AggOeeRows(allRows), txtStyle, numStyle);
            rowNum++; // dong trong

            // Khoi 2: Theo ngay
            sd.Add(MakeSheetRow(rowNum, new[] { InlineStrCell("A" + rowNum, hdrStyle, "Theo ngày") }));
            rowNum++;
            AddOeeBlockHeader(sd, ref rowNum, "Ngày", colsTail, hdrStyle);
            foreach (var grp in allRows.GroupBy(r => ((DateTime)r["ShiftDate"]).Date).OrderBy(g => g.Key))
                AddOeeAggRow(sd, rowNum++, grp.Key.ToString("dd/MM/yyyy"), AggOeeRows(grp), txtStyle, numStyle);
            rowNum++; // dong trong

            // Khoi 3: Theo may (sap theo SortOrder, Code)
            sd.Add(MakeSheetRow(rowNum, new[] { InlineStrCell("A" + rowNum, hdrStyle, "Theo máy") }));
            rowNum++;
            AddOeeBlockHeader(sd, ref rowNum, "Mã máy", colsTail, hdrStyle);
            var byMid = allRows.GroupBy(r => Convert.ToInt32(r["MachineId"])).ToDictionary(g => g.Key, g => g.ToList());
            var emitted = new HashSet<int>();
            foreach (DataRow mr in dtMach.Rows)
            {
                int mid = Convert.ToInt32(mr["MachineId"]);
                List<DataRow> list;
                if (!byMid.TryGetValue(mid, out list)) continue;
                emitted.Add(mid);
                AddOeeAggRow(sd, rowNum++, Convert.ToString(mr["Code"]), AggOeeRows(list), txtStyle, numStyle);
            }
            foreach (var kv in byMid)
            {
                if (emitted.Contains(kv.Key)) continue;
                AddOeeAggRow(sd, rowNum++, Convert.ToString(kv.Value[0]["MachineCode"]), AggOeeRows(kv.Value), txtStyle, numStyle);
            }

            return WrapWorksheet(sd, 12);
        }

        static XDocument BuildSheet7WeeklyOverview(string label, DataTable dtMach, DataTable dtOeeWeek, DataTable dtMachPlanMold,
            string hdrStyle, string numStyle, string txtStyle)
        {
            var sd = new XElement(NsMain + "sheetData");
            int rowNum = 1;
            sd.Add(MakeSheetRow(rowNum++, new[] { InlineStrCell("A1", hdrStyle, "TỔNG QUAN TUẦN — " + label) }));
            rowNum++; // dong trong

            string[] headers = {
                "Mã máy", "Khuôn đã chạy", "Shot", "Sản phẩm", "SP lỗi",
                "KH sản lượng (sp)", "Đạt KH (%)", "Giờ KH (h)", "Giờ chạy (h)",
                "Giờ dừng (h)", "A (%)", "OEE (%)"
            };
            var hdrCells = new List<XElement>(headers.Length);
            for (int i = 0; i < headers.Length; i++)
                hdrCells.Add(InlineStrCell(ColLetter(i + 1) + rowNum, hdrStyle, headers[i]));
            sd.Add(MakeSheetRow(rowNum++, hdrCells));

            var allOee = dtOeeWeek.Rows.Cast<DataRow>().ToList();
            var byMid = allOee.GroupBy(r => Convert.ToInt32(r["MachineId"])).ToDictionary(g => g.Key, g => g.ToList());
            var planMap = new Dictionary<int, long>();
            var moldMap = new Dictionary<int, string>();
            foreach (DataRow r in dtMachPlanMold.Rows)
            {
                int mid = Convert.ToInt32(r["MachineId"]);
                planMap[mid] = LngI(r, "PlanQty");
                moldMap[mid] = r["MoldCodes"] is DBNull ? "" : Convert.ToString(r["MoldCodes"]);
            }

            long sumPlanQty = 0;
            foreach (DataRow mr in dtMach.Rows)
            {
                int mid = Convert.ToInt32(mr["MachineId"]);
                string code = Convert.ToString(mr["Code"]);
                string molds; if (!moldMap.TryGetValue(mid, out molds)) molds = "";
                long planQty; planMap.TryGetValue(mid, out planQty);
                sumPlanQty += planQty;

                List<DataRow> list;
                bool hasOee = byMid.TryGetValue(mid, out list) && list.Count > 0;
                OeeWeekAgg agg = hasOee ? AggOeeRows(list) : default(OeeWeekAgg);

                var cells = new List<XElement>(12)
                {
                    InlineStrCell("A" + rowNum, txtStyle, code),
                    InlineStrCell("B" + rowNum, txtStyle, molds),
                    hasOee ? NumCell("C" + rowNum, numStyle, agg.Shots) : BlankCell("C" + rowNum, numStyle),
                    hasOee ? NumCell("D" + rowNum, numStyle, agg.Parts) : BlankCell("D" + rowNum, numStyle),
                    hasOee ? NumCell("E" + rowNum, numStyle, agg.Rej) : BlankCell("E" + rowNum, numStyle),
                    planQty > 0 ? NumCell("F" + rowNum, numStyle, planQty) : BlankCell("F" + rowNum, numStyle),
                    (hasOee && planQty > 0) ? NumCell("G" + rowNum, numStyle, Math.Round(agg.Parts * 100.0 / planQty, 1, MidpointRounding.AwayFromZero)) : BlankCell("G" + rowNum, numStyle),
                    hasOee ? NumCell("H" + rowNum, numStyle, RoundHours(agg.PlanSec)) : BlankCell("H" + rowNum, numStyle),
                    hasOee ? NumCell("I" + rowNum, numStyle, RoundHours(agg.RunSec)) : BlankCell("I" + rowNum, numStyle),
                    hasOee ? NumCell("J" + rowNum, numStyle, RoundHours(agg.StopSec)) : BlankCell("J" + rowNum, numStyle),
                    (hasOee && agg.A.HasValue) ? NumCell("K" + rowNum, numStyle, RoundPct(agg.A.Value)) : BlankCell("K" + rowNum, numStyle),
                    (hasOee && agg.Oee.HasValue) ? NumCell("L" + rowNum, numStyle, RoundPct(agg.Oee.Value)) : BlankCell("L" + rowNum, numStyle)
                };
                sd.Add(MakeSheetRow(rowNum++, cells));
            }

            // Dong cuoi: TONG XUONG
            OeeWeekAgg tot = AggOeeRows(allOee);
            var totCells = new List<XElement>(12)
            {
                InlineStrCell("A" + rowNum, hdrStyle, "TỔNG XƯỞNG"),
                InlineStrCell("B" + rowNum, txtStyle, ""),
                NumCell("C" + rowNum, numStyle, tot.Shots),
                NumCell("D" + rowNum, numStyle, tot.Parts),
                NumCell("E" + rowNum, numStyle, tot.Rej),
                sumPlanQty > 0 ? NumCell("F" + rowNum, numStyle, sumPlanQty) : BlankCell("F" + rowNum, numStyle),
                sumPlanQty > 0 ? NumCell("G" + rowNum, numStyle, Math.Round(tot.Parts * 100.0 / sumPlanQty, 1, MidpointRounding.AwayFromZero)) : BlankCell("G" + rowNum, numStyle),
                NumCell("H" + rowNum, numStyle, RoundHours(tot.PlanSec)),
                NumCell("I" + rowNum, numStyle, RoundHours(tot.RunSec)),
                NumCell("J" + rowNum, numStyle, RoundHours(tot.StopSec)),
                tot.A.HasValue ? NumCell("K" + rowNum, numStyle, RoundPct(tot.A.Value)) : BlankCell("K" + rowNum, numStyle),
                tot.Oee.HasValue ? NumCell("L" + rowNum, numStyle, RoundPct(tot.Oee.Value)) : BlankCell("L" + rowNum, numStyle)
            };
            sd.Add(MakeSheetRow(rowNum, totCells));

            return WrapWorksheet(sd, 12);
        }

        static void AddOeeBlockHeader(XElement sd, ref int rowNum, string firstCol, string[] tailCols, string hdrStyle)
        {
            var cells = new List<XElement>(1 + tailCols.Length)
            {
                InlineStrCell("A" + rowNum, hdrStyle, firstCol)
            };
            for (int i = 0; i < tailCols.Length; i++)
                cells.Add(InlineStrCell(ColLetter(i + 2) + rowNum, hdrStyle, tailCols[i]));
            sd.Add(MakeSheetRow(rowNum++, cells));
        }

        static void AddOeeAggRow(XElement sd, int rowNum, string firstVal, OeeWeekAgg agg, string txtStyle, string numStyle)
        {
            var cells = new List<XElement>(12)
            {
                InlineStrCell("A" + rowNum, txtStyle, firstVal),
                NumCell("B" + rowNum, numStyle, RoundHours(agg.PlanSec)),
                NumCell("C" + rowNum, numStyle, RoundHours(agg.RunSec)),
                NumCell("D" + rowNum, numStyle, RoundHours(agg.StopSec)),
                agg.StopRatio.HasValue ? NumCell("E" + rowNum, numStyle, RoundPct(agg.StopRatio.Value)) : BlankCell("E" + rowNum, numStyle),
                agg.A.HasValue ? NumCell("F" + rowNum, numStyle, RoundPct(agg.A.Value)) : BlankCell("F" + rowNum, numStyle),
                agg.P.HasValue ? NumCell("G" + rowNum, numStyle, RoundPct(agg.P.Value)) : BlankCell("G" + rowNum, numStyle),
                agg.Q.HasValue ? NumCell("H" + rowNum, numStyle, RoundPct(agg.Q.Value)) : BlankCell("H" + rowNum, numStyle),
                agg.Oee.HasValue ? NumCell("I" + rowNum, numStyle, RoundPct(agg.Oee.Value)) : BlankCell("I" + rowNum, numStyle),
                NumCell("J" + rowNum, numStyle, agg.Shots),
                NumCell("K" + rowNum, numStyle, agg.Parts),
                NumCell("L" + rowNum, numStyle, agg.Rej)
            };
            sd.Add(MakeSheetRow(rowNum, cells));
        }

        static XDocument WrapWorksheet(XElement sd, int colCount)
        {
            var cols = new XElement(NsMain + "cols",
                new XElement(NsMain + "col", new XAttribute("min", 1), new XAttribute("max", 1), new XAttribute("width", 16), new XAttribute("customWidth", 1)),
                new XElement(NsMain + "col", new XAttribute("min", 2), new XAttribute("max", colCount), new XAttribute("width", 13), new XAttribute("customWidth", 1)));
            return new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(NsMain + "worksheet", cols, sd));
        }

        static double RoundHours(long sec) { return Math.Round(sec / 3600.0, 1, MidpointRounding.AwayFromZero); }
        static double RoundPct(double ratio) { return Math.Round(ratio * 100.0, 1, MidpointRounding.AwayFromZero); }

        static XElement MakeSheetRow(int rowNum, IEnumerable<XElement> cells)
        {
            var row = new XElement(NsMain + "row", new XAttribute("r", rowNum.ToString(CultureInfo.InvariantCulture)));
            foreach (var c in cells) row.Add(c);
            return row;
        }

        static XElement InlineStrCell(string cellRef, string style, string text)
        {
            var c = new XElement(NsMain + "c", new XAttribute("r", cellRef), new XAttribute("t", "inlineStr"));
            if (!string.IsNullOrEmpty(style)) c.Add(new XAttribute("s", style));
            c.Add(new XElement(NsMain + "is", new XElement(NsMain + "t", text ?? "")));
            return c;
        }

        static XElement NumCell(string cellRef, string style, double val)
        {
            var c = new XElement(NsMain + "c", new XAttribute("r", cellRef));
            if (!string.IsNullOrEmpty(style)) c.Add(new XAttribute("s", style));
            c.Add(new XElement(NsMain + "v", val.ToString(CultureInfo.InvariantCulture)));
            return c;
        }

        static XElement BlankCell(string cellRef, string style)
        {
            var c = new XElement(NsMain + "c", new XAttribute("r", cellRef));
            if (!string.IsNullOrEmpty(style)) c.Add(new XAttribute("s", style));
            return c;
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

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
            string ym = ParseMonth(c.Q("month", ""));
            EnsureMonthData(ym);

            DateTime mStart, mEnd, clipEnd;
            bool isClosed;
            string cutoffLabel;
            MonthWindow(ym, out mStart, out mEnd, out clipEnd, out isClosed, out cutoffLabel);
            int year = mStart.Year;

            // 1. Tai du lieu tu DB
            var dtTargets = Sql.Query("SELECT KpiCode, TargetValue FROM dbo.EquipKpiTarget WHERE YearNo = @y", "@y", year);
            var tMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow r in dtTargets.Rows)
                tMap[Convert.ToString(r["KpiCode"])] = Convert.ToDouble(r["TargetValue"]);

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

            var dtBd = clipEnd > mStart
                ? Sql.Query(
                    "SELECT b.Code, b.StartTime, m.Code AS MachineCode, b.CauseGroup, b.Description, b.PartName, b.PartSource, " +
                    "       b.WaitPartsStart, b.WaitPartsEnd, b.FixedAt, b.RepairHoursOverride, b.WaitHoursOverride, b.PartsCostVnd, b.Status " +
                    "FROM dbo.EquipBreakdownLog b " +
                    "INNER JOIN dbo.Machine m ON m.MachineId = b.MachineId " +
                    "WHERE b.StartTime < @ce AND ISNULL(b.FixedAt, @ce) > @ms " +
                    "ORDER BY b.StartTime DESC, b.BreakdownId DESC",
                    "@ms", mStart, "@ce", clipEnd)
                : new DataTable();

            // 2. Nap template tu EmbeddedResource vao MemoryStream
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
                    UpdateEntryXml(zip, "xl/worksheets/sheet4.xml", doc => FillSheet4Breakdowns(doc, dtBd, mStart, clipEnd, lastBdRow));

                    // Sheet 2: Danh sach 37 May
                    UpdateEntryXml(zip, "xl/worksheets/sheet2.xml", doc => FillSheet2Machines(doc, dtMach));

                    // Sheet 3: Theo doi KPI 37 May
                    UpdateEntryXml(zip, "xl/worksheets/sheet3.xml", doc => FillSheet3Kpi(doc, dtMach, lastBdRow));

                    // Sheet 1: Tong quan KPI
                    UpdateEntryXml(zip, "xl/worksheets/sheet1.xml", doc => FillSheet1Overview(doc, mStart, cutoffLabel, tMap, lastBdRow));

                    // Xoa xl/calcChain.xml + tham chieu trong [Content_Types].xml va workbook.xml.rels
                    // (tranh Excel bao "We found a problem with some content" khi Sheet 4 doi so dong cong thuc)
                    RemoveCalcChain(zip);

                    // Workbook: bat fullCalcOnLoad="1" de Excel tu tinh lai toan bo cong thuc & ve lai 2 bieu do
                    UpdateEntryXml(zip, "xl/workbook.xml", doc =>
                    {
                        var calcPr = doc.Root.Element(NsMain + "calcPr");
                        if (calcPr == null) { calcPr = new XElement(NsMain + "calcPr"); doc.Root.Add(calcPr); }
                        calcPr.SetAttributeValue("fullCalcOnLoad", "1");
                    });
                }

                return new RawResult
                {
                    ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    FileName = "KPI_Thiet_bi_" + ym + ".xlsx",
                    Data = ms.ToArray()
                };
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

        static void FillSheet1Overview(XDocument doc, DateTime mStart, string cutoffLabel, Dictionary<string, double> tMap, int lastBdRow)
        {
            var sd = doc.Root.Element(NsMain + "sheetData");
            if (sd == null) return;

            SetCellText(sd, "A2", "Kỳ báo cáo: Tháng " + mStart.ToString("MM/yyyy") + " (" + cutoffLabel + ")");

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
                SetCellNum(sd, "J" + rowNum, minorH);
                SetCellNum(sd, "K" + rowNum, pmH);
                SetCellNum(sd, "T" + rowNum, microCnt);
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

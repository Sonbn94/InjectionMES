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
    /// <summary>Đọc sheet "Lệnh SX" (ma trận ngày × ca) trong file KHSX và đồng bộ vào dbo.PlanShift.</summary>
    internal static partial class PlanShiftImport
    {
        const string NsMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string NsRels = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const int MaxErrs = 20;

        struct CellVal
        {
            public readonly string Raw;
            public readonly bool IsStr;

            public CellVal(string raw, bool isStr)
            {
                Raw = raw;
                IsStr = isStr;
            }
        }

        struct ShiftCol
        {
            public int Col;
            public DateTime Date;
            public int ShiftId;
        }

        struct PlanKey : IEquatable<PlanKey>
        {
            public readonly DateTime ShiftDate;
            public readonly int ShiftId;
            public readonly string ItemCode;

            public PlanKey(DateTime shiftDate, int shiftId, string itemCode)
            {
                ShiftDate = shiftDate;
                ShiftId = shiftId;
                ItemCode = itemCode;
            }

            public bool Equals(PlanKey other)
            {
                return ShiftDate == other.ShiftDate
                    && ShiftId == other.ShiftId
                    && string.Equals(ItemCode, other.ItemCode, StringComparison.OrdinalIgnoreCase);
            }

            public override bool Equals(object obj)
            {
                return obj is PlanKey && Equals((PlanKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = ShiftDate.GetHashCode();
                    h = (h * 397) ^ ShiftId;
                    h = (h * 397) ^ (ItemCode != null ? StringComparer.OrdinalIgnoreCase.GetHashCode(ItemCode) : 0);
                    return h;
                }
            }
        }

        sealed class PlanRow
        {
            public DateTime ShiftDate;
            public int ShiftId;
            public string ItemCode;
            public string Vendor;
            public string Model;
            public string Item;
            public string Color;
            public int? Cavity;
            public decimal? CycleSec;
            public int DayCapacity;
            public decimal Machines;
            public int PlanQty;
        }

        sealed class PoRow
        {
            public string ItemCode;
            public string Vendor;
            public string Model;
            public string Item;
            public string Color;
            public int? Cavity;
            public int DayCapacity;
            public int PoQty;
            public int PoProdQty;
        }

        /// <summary>Trả false nếu workbook KHÔNG có sheet dạng Lệnh SX (để Plan.cs đọc theo kiểu cũ); true = đã xử lý (kể cả có lỗi dòng).</summary>
        internal static bool TryImport(string xlsxPath, string sourceName, string sheetSetting, List<string> errs, out string msg, out int rows)
        {
            msg = "";
            rows = 0;

            string targetName = !string.IsNullOrWhiteSpace(sheetSetting) ? sheetSetting : "Lệnh SX";
            string targetFold = Fold(targetName);

            using (var fs = new FileStream(xlsxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                string sheetPath = FindSheetPartPath(zip, targetFold);
                if (sheetPath == null) return false;

                var sheetEntry = GetZipEntry(zip, sheetPath);
                if (sheetEntry == null) return false;

                List<string> sst = ReadSharedStrings(zip);

                var headerRows = new Dictionary<int, Dictionary<int, CellVal>>();
                var streamRow = new Dictionary<int, CellVal>();
                bool headerResolved = false;
                bool aborted = false;

                int rowH = 0, rowS = 0;
                int colVendor = 0, colStage = 0, colModel = 0, colItem = 0, colColor = 0;
                int colCode = 0, colCavity = 0, colCycle = 0, colDayCap = 0, colPo = 0, colPoProd = 0;
                var shiftCols = new List<ShiftCol>();
                var neededCols = new HashSet<int>();
                DateTime minDate = DateTime.MaxValue, maxDate = DateTime.MinValue;

                var planDict = new Dictionary<PlanKey, PlanRow>();
                var planList = new List<PlanRow>();
                var poDict = new Dictionary<string, PoRow>(StringComparer.OrdinalIgnoreCase);
                var skippedStage = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                using (var s = sheetEntry.Open())
                using (var xr = XmlReader.Create(s, CreateXmlSettings()))
                {
                    int curRow = 0, curCol = 0;
                    bool inRow = false, inC = false, skipCell = false;
                    bool inV = false, inIs = false, inT = false, inRph = false;
                    string cellType = "";
                    var valSb = new StringBuilder();
                    Dictionary<int, CellVal> curDict = null;

                    while (xr.Read())
                    {
                        if (xr.NodeType == XmlNodeType.Element)
                        {
                            string ln = xr.LocalName;
                            if (ln == "row")
                            {
                                string rAttr = xr.GetAttribute("r");
                                int rParsed;
                                if (!string.IsNullOrEmpty(rAttr) && int.TryParse(rAttr, NumberStyles.Integer, CultureInfo.InvariantCulture, out rParsed))
                                    curRow = rParsed;
                                else
                                    curRow++;

                                // 15 dòng đầu + tối đa H+3 (<= 18) giữ đủ để tìm dòng tiêu đề H và dòng ca S
                                if (!headerResolved && curRow > 18)
                                {
                                    if (!ResolveHeaderAndBufferedRows(
                                        headerRows, errs, out msg,
                                        out rowH, out rowS,
                                        out colVendor, out colStage, out colModel, out colItem, out colColor,
                                        out colCode, out colCavity, out colCycle, out colDayCap, out colPo, out colPoProd,
                                        shiftCols, neededCols, out minDate, out maxDate,
                                        planDict, planList, poDict, skippedStage))
                                    {
                                        aborted = true;
                                        break;
                                    }
                                    headerResolved = true;
                                }

                                curCol = 0;
                                if (!xr.IsEmptyElement)
                                {
                                    inRow = true;
                                    if (!headerResolved)
                                        curDict = new Dictionary<int, CellVal>();
                                    else
                                    {
                                        streamRow.Clear();
                                        curDict = streamRow;
                                    }
                                }
                            }
                            else if (inRow && ln == "c")
                            {
                                string rAttr = xr.GetAttribute("r");
                                int col = !string.IsNullOrEmpty(rAttr) ? ParseCol(rAttr) : (curCol + 1);
                                if (col > 0) curCol = col;

                                if (xr.IsEmptyElement) continue;

                                if (headerResolved && !neededCols.Contains(curCol))
                                {
                                    inC = true;
                                    skipCell = true;
                                }
                                else
                                {
                                    inC = true;
                                    skipCell = false;
                                    cellType = xr.GetAttribute("t") ?? "";
                                    valSb.Clear();
                                    inV = false;
                                    inIs = false;
                                    inT = false;
                                    inRph = false;
                                }
                            }
                            else if (inC && !skipCell)
                            {
                                if (ln == "v") { if (!xr.IsEmptyElement) inV = true; }
                                else if (ln == "is") { if (!xr.IsEmptyElement) inIs = true; }
                                else if (inIs && ln == "rPh") { if (!xr.IsEmptyElement) inRph = true; }
                                else if (inIs && !inRph && ln == "t") { if (!xr.IsEmptyElement) inT = true; }
                            }
                        }
                        else if (xr.NodeType == XmlNodeType.Text || xr.NodeType == XmlNodeType.SignificantWhitespace || xr.NodeType == XmlNodeType.Whitespace || xr.NodeType == XmlNodeType.CDATA)
                        {
                            if (inV || inT) valSb.Append(xr.Value);
                        }
                        else if (xr.NodeType == XmlNodeType.EndElement)
                        {
                            string ln = xr.LocalName;
                            if (inC)
                            {
                                if (ln == "v") inV = false;
                                else if (ln == "t") inT = false;
                                else if (ln == "rPh") inRph = false;
                                else if (ln == "is") inIs = false;
                                else if (ln == "c")
                                {
                                    if (!skipCell && curCol > 0)
                                    {
                                        string raw = null;
                                        bool isStr = false;
                                        if (cellType == "s")
                                        {
                                            int si;
                                            if (int.TryParse(valSb.ToString().Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out si) && si >= 0 && si < sst.Count)
                                            {
                                                raw = sst[si];
                                                isStr = true;
                                            }
                                        }
                                        else if (cellType == "inlineStr" || cellType == "str" || cellType == "b" || cellType == "e")
                                        {
                                            raw = valSb.ToString();
                                            isStr = true;
                                        }
                                        else
                                        {
                                            raw = valSb.ToString();
                                            isStr = false;
                                        }

                                        if (!string.IsNullOrEmpty(raw))
                                            curDict[curCol] = new CellVal(raw, isStr);
                                    }
                                    inC = false;
                                    skipCell = false;
                                    inV = false;
                                    inIs = false;
                                    inT = false;
                                    inRph = false;
                                }
                            }
                            else if (inRow && ln == "row")
                            {
                                inRow = false;
                                if (!headerResolved)
                                {
                                    if (curDict.Count > 0)
                                        headerRows[curRow] = curDict;
                                }
                                else if (curRow > rowS && curDict.Count > 0)
                                {
                                    ProcessDataRow(
                                        curRow, curDict,
                                        colVendor, colStage, colModel, colItem, colColor,
                                        colCode, colCavity, colCycle, colDayCap, colPo, colPoProd,
                                        shiftCols, planDict, planList, poDict, skippedStage, errs);
                                }
                            }
                        }
                    }
                }

                if (aborted) return true;

                // Trường hợp sheet chỉ có <= 18 dòng
                if (!headerResolved)
                {
                    if (!ResolveHeaderAndBufferedRows(
                        headerRows, errs, out msg,
                        out rowH, out rowS,
                        out colVendor, out colStage, out colModel, out colItem, out colColor,
                        out colCode, out colCavity, out colCycle, out colDayCap, out colPo, out colPoProd,
                        shiftCols, neededCols, out minDate, out maxDate,
                        planDict, planList, poDict, skippedStage))
                    {
                        return true;
                    }
                }

                int poSxSmall = 0, poSxKeep = 0;
                double minPct = SysSettings.Num("poSxMinShiftPct");
                if (colPoProd > 0 && minPct > 0)
                {
                    DateTime ws = PlanWeek.WeekStart(DateTime.Today);
                    DateTime we = ws.AddDays(6);
                    var plannedWeek = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (PlanRow r in planList)
                        if (r.PlanQty > 0 && r.ShiftDate >= ws && r.ShiftDate <= we)
                            plannedWeek.Add(r.ItemCode);

                    foreach (PoRow pr in poDict.Values)
                    {
                        if (pr.PoProdQty > 0 && pr.DayCapacity > 0 && pr.PoProdQty < minPct / 100.0 * pr.DayCapacity / 2.0)
                        {
                            if (plannedWeek.Contains(pr.ItemCode)) poSxKeep++;
                            else { pr.PoProdQty = 0; poSxSmall++; }
                        }
                    }
                }

                DataTable dt = BuildPlanTable(planList, sourceName);
                SyncToDatabase(dt, minDate, maxDate, poDict.Values, colPo > 0, colPoProd > 0, sourceName);

                var distinctCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (PlanRow pr in planList)
                    distinctCodes.Add(pr.ItemCode);

                int poCnt = 0, poProdCnt = 0;
                foreach (PoRow pr in poDict.Values)
                {
                    if (pr.PoQty > 0) poCnt++;
                    if (pr.PoProdQty > 0) poProdCnt++;
                }

                rows = dt.Rows.Count;
                msg = "Lệnh SX: " + rows + " dòng KH ca, " + distinctCodes.Count + " mã, ngày " + minDate.ToString("dd/MM") + "–" + maxDate.ToString("dd/MM")
                    + (colPo > 0 ? ", PO tuần " + poCnt + " mã" : "")
                    + (colPoProd > 0 ? ", PO SX " + poProdCnt + " mã" : "")
                    + (poSxSmall > 0 ? " (bỏ " + poSxSmall + " mã PO SX < " + minPct + "% ca)" : "")
                    + (poSxKeep > 0 ? ", giữ " + poSxKeep + " mã PO SX < " + minPct + "% ca có xếp máy" : "")
                    + (skippedStage.Count > 0 ? ", bỏ " + skippedStage.Count + " mã không Injection" : "");
                return true;
            }
        }

        static bool ResolveHeaderAndBufferedRows(
            Dictionary<int, Dictionary<int, CellVal>> headerRows,
            List<string> errs,
            out string msg,
            out int rowH,
            out int rowS,
            out int colVendor,
            out int colStage,
            out int colModel,
            out int colItem,
            out int colColor,
            out int colCode,
            out int colCavity,
            out int colCycle,
            out int colDayCap,
            out int colPo,
            out int colPoProd,
            List<ShiftCol> shiftCols,
            HashSet<int> neededCols,
            out DateTime minDate,
            out DateTime maxDate,
            Dictionary<PlanKey, PlanRow> planDict,
            List<PlanRow> planList,
            Dictionary<string, PoRow> poDict,
            HashSet<string> skippedStage)
        {
            msg = "";
            rowH = 0;
            rowS = 0;
            colVendor = 0;
            colStage = 0;
            colModel = 0;
            colItem = 0;
            colColor = 0;
            colCode = 0;
            colCavity = 0;
            colCycle = 0;
            colDayCap = 0;
            colPo = 0;
            colPoProd = 0;
            minDate = DateTime.MaxValue;
            maxDate = DateTime.MinValue;

            // 4. Tìm dòng tiêu đề H trong 15 dòng đầu
            for (int r = 1; r <= 15; r++)
            {
                Dictionary<int, CellVal> row;
                if (!headerRows.TryGetValue(r, out row)) continue;

                bool hasCode = false, has1Day = false;
                foreach (var kv in row)
                {
                    string f = Fold(kv.Value.Raw);
                    if (f == "code") hasCode = true;
                    else if (f == "1dayworking") has1Day = true;
                }
                if (hasCode && has1Day)
                {
                    rowH = r;
                    break;
                }
            }

            if (rowH == 0)
            {
                AddErr(errs, "Lệnh SX: không tìm thấy dòng tiêu đề có cột Code và 1 day working trong 15 dòng đầu.");
                msg = "Lệnh SX: thiếu cột Code hoặc 1 day working.";
                return false;
            }

            Dictionary<int, CellVal> hRow = headerRows[rowH];
            var hCols = new List<int>(hRow.Keys);
            hCols.Sort();
            foreach (int c in hCols)
            {
                string f = Fold(hRow[c].Raw);
                if (f == "vendor" && colVendor == 0) colVendor = c;
                else if (f == "congdoan" && colStage == 0) colStage = c;
                else if (f == "model" && colModel == 0) colModel = c;
                else if (f == "item" && colItem == 0) colItem = c;
                else if (f == "color" && colColor == 0) colColor = c;
                else if (f == "code" && colCode == 0) colCode = c;
                else if (f == "cavity" && colCavity == 0) colCavity = c;
                else if (f == "cycletime" && colCycle == 0) colCycle = c;
                else if (f == "1dayworking" && colDayCap == 0) colDayCap = c;
                else if (f == "poweekshort" && colPo == 0) colPo = c;
                else if (f == "sanxuat" && colPoProd == 0) colPoProd = c;
            }

            if (colCode == 0 || colDayCap == 0)
            {
                AddErr(errs, "Lệnh SX: thiếu cột Code hoặc 1 day working.");
                msg = "Lệnh SX: thiếu cột Code hoặc 1 day working.";
                return false;
            }

            // 5. Tìm dòng ca S trong H+1..H+3
            for (int r = rowH + 1; r <= rowH + 3; r++)
            {
                Dictionary<int, CellVal> row;
                if (!headerRows.TryGetValue(r, out row)) continue;

                int cnt = 0;
                foreach (var kv in row)
                {
                    string f = Fold(kv.Value.Raw);
                    if (f == "ngay" || f == "dem") cnt++;
                }
                if (cnt >= 2)
                {
                    rowS = r;
                    break;
                }
            }

            if (rowS == 0)
            {
                AddErr(errs, "Lệnh SX: không tìm thấy dòng ca (Ngày/Đêm) dưới dòng tiêu đề.");
                msg = "Lệnh SX: không tìm thấy dòng ca (Ngày/Đêm).";
                return false;
            }

            // 6. Tra mã ca từ dbo.Shift
            int dayShiftId = 0, nightShiftId = 0;
            DataTable dtShift = Sql.Query("SELECT ShiftId, Name FROM dbo.Shift WHERE Active = 1");
            foreach (DataRow dr in dtShift.Rows)
            {
                int sid = Convert.ToInt32(dr["ShiftId"]);
                string f = Fold(Convert.ToString(dr["Name"]));
                if (dayShiftId == 0 && f.Contains("ngay")) dayShiftId = sid;
                if (nightShiftId == 0 && f.Contains("dem")) nightShiftId = sid;
            }

            if (dayShiftId == 0 || nightShiftId == 0)
            {
                AddErr(errs, "Lệnh SX: thiếu ca Ngày hoặc ca Đêm đang hoạt động trong dbo.Shift.");
                msg = "Lệnh SX: thiếu cấu hình ca Ngày/Đêm trong dbo.Shift.";
                return false;
            }

            Dictionary<int, CellVal> rowAboveH = null;
            if (rowH > 1) headerRows.TryGetValue(rowH - 1, out rowAboveH);
            Dictionary<int, CellVal> sRow = headerRows[rowS];

            DateTime today = DateTime.Today;
            DateTime winMin = today.AddDays(-45);
            DateTime winMax = today.AddDays(45);

            var sCols = new List<int>(sRow.Keys);
            sCols.Sort();
            foreach (int c in sCols)
            {
                string label = Fold(sRow[c].Raw);
                if (label == "poweekshort" && colPo == 0)
                {
                    colPo = c;
                    continue;
                }
                if (label == "sanxuat" && colPoProd == 0)
                {
                    colPoProd = c;
                    continue;
                }
                if (label != "ngay" && label != "dem") continue;

                double? oa = Num(rowAboveH, c);
                if (!oa.HasValue) oa = Num(hRow, c);
                if (!oa.HasValue && c > 1) oa = Num(hRow, c - 1);
                if (!oa.HasValue || oa.Value < 1 || oa.Value >= 2958466.0) continue;

                DateTime dt = DateTime.FromOADate(oa.Value).Date;
                if (dt < winMin || dt > winMax) continue;

                int shiftId = label == "ngay" ? dayShiftId : nightShiftId;
                shiftCols.Add(new ShiftCol { Col = c, Date = dt, ShiftId = shiftId });
                if (dt < minDate) minDate = dt;
                if (dt > maxDate) maxDate = dt;
            }

            if (shiftCols.Count == 0)
            {
                AddErr(errs, "Lệnh SX: không có cột ca nào có ngày hợp lệ trong khoảng ±45 ngày.");
                msg = "Lệnh SX: không có ngày hợp lệ trong khoảng ±45 ngày.";
                return false;
            }

            // Tập cột cần giữ khi đọc các dòng dữ liệu tiếp theo
            neededCols.Add(colCode);
            neededCols.Add(colDayCap);
            if (colVendor > 0) neededCols.Add(colVendor);
            if (colStage > 0) neededCols.Add(colStage);
            if (colModel > 0) neededCols.Add(colModel);
            if (colItem > 0) neededCols.Add(colItem);
            if (colColor > 0) neededCols.Add(colColor);
            if (colCavity > 0) neededCols.Add(colCavity);
            if (colCycle > 0) neededCols.Add(colCycle);
            if (colPo > 0) neededCols.Add(colPo);
            if (colPoProd > 0) neededCols.Add(colPoProd);
            foreach (ShiftCol sc in shiftCols)
                neededCols.Add(sc.Col);

            // Xử lý các dòng dữ liệu nằm trong buffer (S+1..18)
            var bufferedDataRows = new List<int>();
            foreach (int r in headerRows.Keys)
            {
                if (r > rowS) bufferedDataRows.Add(r);
            }
            bufferedDataRows.Sort();
            foreach (int r in bufferedDataRows)
            {
                ProcessDataRow(
                    r, headerRows[r],
                    colVendor, colStage, colModel, colItem, colColor,
                    colCode, colCavity, colCycle, colDayCap, colPo, colPoProd,
                    shiftCols, planDict, planList, poDict, skippedStage, errs);
            }
            headerRows.Clear();
            return true;
        }

        static void ProcessDataRow(
            int rowNum,
            Dictionary<int, CellVal> row,
            int colVendor,
            int colStage,
            int colModel,
            int colItem,
            int colColor,
            int colCode,
            int colCavity,
            int colCycle,
            int colDayCap,
            int colPo,
            int colPoProd,
            List<ShiftCol> shiftCols,
            Dictionary<PlanKey, PlanRow> planDict,
            List<PlanRow> planList,
            Dictionary<string, PoRow> poDict,
            HashSet<string> skippedStage,
            List<string> errs)
        {
            string code = Text(row, colCode).Trim();
            if (code.Length == 0) return;
            code = Trunc(code, 60);

            if (colStage > 0)
            {
                string stage = Text(row, colStage).Trim();
                if (stage.Length > 0 && !Fold(stage).Contains("injection"))
                {
                    skippedStage.Add(code);
                    return;
                }
            }

            double dayCapVal = Num(row, colDayCap) ?? 0;
            int dayCap = dayCapVal > 0 ? (int)Math.Round(dayCapVal) : 0;
            string vendor = Trunc(Text(row, colVendor).Trim(), 100);
            string model = Trunc(Text(row, colModel).Trim(), 100);
            string item = Trunc(Text(row, colItem).Trim(), 200);
            string color = Trunc(Text(row, colColor).Trim(), 50);

            double? cavNum = Num(row, colCavity);
            int? cavity = cavNum.HasValue ? (int?)(int)Math.Round(cavNum.Value) : null;

            int poQty = 0, poProdQty = 0;
            if (colPo > 0)
            {
                double? po = Num(row, colPo);
                if (po.HasValue && po.Value > 0 && po.Value < 100000000)
                    poQty = (int)Math.Round(po.Value);
            }
            if (colPoProd > 0)
            {
                double? poProd = Num(row, colPoProd);
                if (poProd.HasValue && poProd.Value > 0 && poProd.Value < 100000000)
                    poProdQty = (int)Math.Round(poProd.Value, MidpointRounding.AwayFromZero);
            }
            if (poQty > 0 || poProdQty > 0)
            {
                PoRow existingPo;
                if (poDict.TryGetValue(code, out existingPo))
                {
                    if (poQty > existingPo.PoQty) existingPo.PoQty = poQty;
                    if (poProdQty > existingPo.PoProdQty) existingPo.PoProdQty = poProdQty;
                    if (existingPo.DayCapacity <= 0 && dayCap > 0) existingPo.DayCapacity = dayCap;
                }
                else
                {
                    poDict[code] = new PoRow
                    {
                        ItemCode = code,
                        Vendor = vendor,
                        Model = model,
                        Item = item,
                        Color = color,
                        Cavity = cavity,
                        DayCapacity = dayCap,
                        PoQty = poQty,
                        PoProdQty = poProdQty
                    };
                }
            }

            if (dayCapVal <= 0) return;

            double? cycNum = Num(row, colCycle);
            decimal? cycleSec = (cycNum.HasValue && cycNum.Value >= 0 && cycNum.Value <= 9999999)
                ? (decimal?)Math.Round((decimal)cycNum.Value, 2, MidpointRounding.AwayFromZero)
                : null;

            bool warnedDup = false;
            foreach (ShiftCol sc in shiftCols)
            {
                double? mOpt = Num(row, sc.Col);
                if (!mOpt.HasValue) continue;
                double m = mOpt.Value;
                // Giá trị > 50 thường là cột "Thực tế sản xuất" bị lẫn
                if (m <= 0 || m > 50) continue;

                decimal machines = Math.Round((decimal)m, 2, MidpointRounding.AwayFromZero);
                int planQty = (int)Math.Round(dayCapVal / 2.0 * m);

                var key = new PlanKey(sc.Date, sc.ShiftId, code);
                PlanRow existing;
                if (planDict.TryGetValue(key, out existing))
                {
                    existing.Machines += machines;
                    existing.PlanQty += planQty;
                    if (!warnedDup)
                    {
                        AddErr(errs, "Mã " + code + " lặp ở dòng " + rowNum + " – đã cộng dồn");
                        warnedDup = true;
                    }
                }
                else
                {
                    var pr = new PlanRow
                    {
                        ShiftDate = sc.Date,
                        ShiftId = sc.ShiftId,
                        ItemCode = code,
                        Vendor = vendor,
                        Model = model,
                        Item = item,
                        Color = color,
                        Cavity = cavity,
                        CycleSec = cycleSec,
                        DayCapacity = dayCap,
                        Machines = machines,
                        PlanQty = planQty
                    };
                    planDict[key] = pr;
                    planList.Add(pr);
                }
            }
        }

        static DataTable BuildPlanTable(List<PlanRow> planList, string sourceName)
        {
            var dt = new DataTable();
            dt.Columns.Add("ShiftDate", typeof(DateTime));
            dt.Columns.Add("ShiftId", typeof(int));
            dt.Columns.Add("ItemCode", typeof(string));
            dt.Columns.Add("Vendor", typeof(string));
            dt.Columns.Add("Model", typeof(string));
            dt.Columns.Add("Item", typeof(string));
            dt.Columns.Add("Color", typeof(string));
            dt.Columns.Add("Cavity", typeof(int)).AllowDBNull = true;
            dt.Columns.Add("CycleSec", typeof(decimal)).AllowDBNull = true;
            dt.Columns.Add("DayCapacity", typeof(int));
            dt.Columns.Add("Machines", typeof(decimal));
            dt.Columns.Add("PlanQty", typeof(int));
            dt.Columns.Add("SourceFile", typeof(string));

            string src = Trunc(sourceName ?? "", 260);
            foreach (PlanRow pr in planList)
            {
                dt.Rows.Add(
                    pr.ShiftDate,
                    pr.ShiftId,
                    pr.ItemCode,
                    pr.Vendor,
                    pr.Model,
                    pr.Item,
                    pr.Color,
                    pr.Cavity.HasValue ? (object)pr.Cavity.Value : DBNull.Value,
                    pr.CycleSec.HasValue ? (object)pr.CycleSec.Value : DBNull.Value,
                    pr.DayCapacity,
                    pr.Machines,
                    pr.PlanQty,
                    src);
            }
            return dt;
        }

        static DataTable BuildPoTable(IEnumerable<PoRow> poRows, DateTime weekStart, string sourceName)
        {
            var dt = new DataTable();
            dt.Columns.Add("WeekStart", typeof(DateTime));
            dt.Columns.Add("ItemCode", typeof(string));
            dt.Columns.Add("PoQty", typeof(int));
            dt.Columns.Add("PoProdQty", typeof(int));
            dt.Columns.Add("Vendor", typeof(string));
            dt.Columns.Add("Model", typeof(string));
            dt.Columns.Add("Item", typeof(string));
            dt.Columns.Add("Color", typeof(string));
            dt.Columns.Add("Cavity", typeof(int)).AllowDBNull = true;
            dt.Columns.Add("DayCapacity", typeof(int));
            dt.Columns.Add("SourceFile", typeof(string));

            string src = Trunc(sourceName ?? "", 260);
            foreach (PoRow pr in poRows)
            {
                dt.Rows.Add(
                    weekStart,
                    pr.ItemCode,
                    pr.PoQty,
                    pr.PoProdQty,
                    pr.Vendor,
                    pr.Model,
                    pr.Item,
                    pr.Color,
                    pr.Cavity.HasValue ? (object)pr.Cavity.Value : DBNull.Value,
                    pr.DayCapacity,
                    src);
            }
            return dt;
        }

        sealed class OldPlanSnap
        {
            public string Vendor, Model, Item, Color;
            public int Qty;
        }
    }
}

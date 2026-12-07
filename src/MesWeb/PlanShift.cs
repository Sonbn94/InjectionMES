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
    internal static class PlanShiftImport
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
                int colCode = 0, colCavity = 0, colCycle = 0, colDayCap = 0, colPo = 0;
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
                                        out colCode, out colCavity, out colCycle, out colDayCap, out colPo,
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
                                        colCode, colCavity, colCycle, colDayCap, colPo,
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
                        out colCode, out colCavity, out colCycle, out colDayCap, out colPo,
                        shiftCols, neededCols, out minDate, out maxDate,
                        planDict, planList, poDict, skippedStage))
                    {
                        return true;
                    }
                }

                DataTable dt = BuildPlanTable(planList, sourceName);
                SyncToDatabase(dt, minDate, maxDate, poDict.Values, colPo > 0, sourceName);

                var distinctCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (PlanRow pr in planList)
                    distinctCodes.Add(pr.ItemCode);

                rows = dt.Rows.Count;
                msg = "Lệnh SX: " + rows + " dòng KH ca, " + distinctCodes.Count + " mã, ngày " + minDate.ToString("dd/MM") + "–" + maxDate.ToString("dd/MM")
                    + (colPo > 0 ? ", PO tuần " + poDict.Count + " mã" : "")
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
                    colCode, colCavity, colCycle, colDayCap, colPo,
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

            if (colPo > 0)
            {
                double? po = Num(row, colPo);
                if (po.HasValue && po.Value > 0 && po.Value < 100000000)
                {
                    int qty = (int)Math.Round(po.Value);
                    PoRow existingPo;
                    if (poDict.TryGetValue(code, out existingPo))
                    {
                        if (qty > existingPo.PoQty) existingPo.PoQty = qty;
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
                            PoQty = qty
                        };
                    }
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

        sealed class ChangeRec
        {
            public DateTime ShiftDate;
            public int ShiftId;
            public string ItemCode, Vendor, Model, Item, Color, ChangeType;
            public int OldQty, NewQty, DeltaQty;
            public decimal? LeadTimeHours;
            public long? ProducedAtChange;
        }

        static void SyncToDatabase(DataTable dt, DateTime minDate, DateTime maxDate, IEnumerable<PoRow> poRows, bool hasPoCol, string sourceName)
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
                    if (hasPoCol)
                    {
                        bool hasPoTable;
                        using (var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'dbo.PlanWeekPo', N'U') IS NOT NULL THEN 1 ELSE 0 END", conn, tx))
                        {
                            cmd.CommandTimeout = 60;
                            hasPoTable = Convert.ToInt32(cmd.ExecuteScalar()) == 1;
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

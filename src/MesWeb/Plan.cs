using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>
    /// API Tiến độ sản xuất và tự đọc file Excel KHSX mỗi 10 giây (30/11/2026).
    /// Đồng bộ bảng dbo.ProductionPlan và truy vấn tiến độ từ dbo.vw_PlanProgress.
    /// </summary>
    internal static class PlanApi
    {
        internal static void Register(WebServer w)
        {
            w.Map("GET", "/api/plan/progress", Role.Viewer, Progress);
            w.Map("GET", "/api/plan/import", Role.Viewer, ImportStatus);
            w.Map("POST", "/api/plan/save", Role.Supervisor, Save);
            w.Map("POST", "/api/plan/delete", Role.Supervisor, Delete);
            w.Map("POST", "/api/plan/reload", Role.Supervisor, Reload);
            PlanMatch.Register(w);   // KHSX theo ca (Lệnh SX) + ghép mã hàng ↔ khuôn (30/11/2026)
            PlanRun.Register(w);     // khai báo máy đang chạy mã nào – 1 khuôn nhiều mã / nhiều màu (01/12/2026)
            PlanWeek.Register(w);    // PO tuần + lũy kế tuần + KH/TT theo ca cho trang OEE (01/12/2026)
            PlanNow.Register(w);     // KH ca theo máy cho Tổng quan + Tiến độ ca (01/12/2026)
            PlanChanges.Register(w); // Lịch sử thay đổi file KHSX & phản ứng SX/KH (07/12/2026)
        }

        static object Progress(Ctx c)
        {
            bool all = c.Q("all", "0") == "1";
            return Sql.Query(
                "SELECT p.*, DATEDIFF(day, p.StartDate, CAST(GETDATE() AS date)) AS DaysIn " +
                "FROM dbo.vw_PlanProgress p " +
                "WHERE (@all = 1 OR p.Status IN ('Active','Hold') OR (p.Status = 'Done' AND p.UpdatedAt >= DATEADD(day, -7, SYSDATETIME()))) " +
                "ORDER BY CASE p.Status WHEN 'Active' THEN 0 WHEN 'Hold' THEN 1 ELSE 2 END, ISNULL(p.SortOrder, 999999), p.DueDate, p.PlanCode",
                "@all", all ? 1 : 0);
        }

        static int BodyInt(Ctx c, string key, int def = 0)
        {
            object v;
            if (!c.Body.TryGetValue(key, out v) || v == null) return def;
            if (v is double) return (int)Math.Round((double)v);
            string s = Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
            if (s == "") return def;
            int n;
            double d;
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return (int)Math.Round(d);
            throw new ApiException(400, "Giá trị không hợp lệ: " + key);
        }

        static string TrimNull(string s, int maxLen)
        {
            if (s == null) return null;
            s = s.Trim();
            if (s == "") return null;
            return s.Length > maxLen ? s.Substring(0, maxLen) : s;
        }

        static string NormalizeStatus(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s == "" || string.Equals(s, "Active", StringComparison.OrdinalIgnoreCase)) return "Active";
            if (string.Equals(s, "Done", StringComparison.OrdinalIgnoreCase)) return "Done";
            if (string.Equals(s, "Hold", StringComparison.OrdinalIgnoreCase)) return "Hold";
            throw new ApiException(400, "Trạng thái không hợp lệ (chỉ nhận Active, Done, Hold).");
        }

        static DateTime ParseIsoDate(string s, string fieldName)
        {
            DateTime d;
            if (!DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                throw new ApiException(400, fieldName + " không hợp lệ (định dạng yyyy-MM-dd).");
            return d.Date;
        }

        static object Save(Ctx c)
        {
            int planId = BodyInt(c, "planId", 0);
            if (planId < 0) throw new ApiException(400, "planId không hợp lệ.");

            string status = NormalizeStatus(c.S("status"));
            string user = c.Session == null ? null : c.Session.UserName;

            DataRow existing = null;
            if (planId > 0)
            {
                Access.RequireEdit("progress", c, "Tài khoản chỉ có quyền Nhập mới, không được sửa KHSX đã có.");
                var dt = Sql.Query(
                    "SELECT p.PlanId, p.PlanCode, p.ItemCode, p.ItemName, p.MachineId, m.Code AS MachineCode, p.PlanQty, p.StartDate, p.DueDate, p.Customer, p.Note, p.Status, p.Source " +
                    "FROM dbo.ProductionPlan p LEFT JOIN dbo.Machine m ON m.MachineId = p.MachineId WHERE p.PlanId = @id",
                    "@id", planId);
                if (dt.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy KHSX.");
                existing = dt.Rows[0];

                // Cho phép đổi riêng trạng thái (Active/Done/Hold) ngay cả khi Source = 'excel'
                bool statusOnly = c.S("planCode") == null && c.S("itemCode") == null && c.S("planQty") == null && c.S("startDate") == null && c.S("status") != null;
                if (statusOnly)
                {
                    string exCode = Convert.ToString(existing["PlanCode"]);
                    Sql.Exec("UPDATE dbo.ProductionPlan SET Status = @st, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE PlanId = @id",
                        "@st", status, "@u", user, "@id", planId);
                    c.Audit("KHSX", "lưu " + exCode);
                    return null;
                }
            }

            string planCode = (c.S("planCode") ?? "").Trim();
            if (planCode == "") throw new ApiException(400, "Thiếu thông tin: mã lệnh.");
            if (planCode.Length > 80) throw new ApiException(400, "Mã lệnh tối đa 80 ký tự.");

            string itemCode = (c.S("itemCode") ?? "").Trim();
            if (itemCode == "") throw new ApiException(400, "Thiếu thông tin: mã hàng.");
            if (itemCode.Length > 100) throw new ApiException(400, "Mã hàng tối đa 100 ký tự.");

            string itemName = TrimNull(c.S("itemName"), 200);
            string machine = (c.S("machine") ?? "").Trim();
            int? machineId = null;
            if (machine != "")
            {
                object mid = Sql.Scalar("SELECT MachineId FROM dbo.Machine WHERE UPPER(LTRIM(RTRIM(Code))) = UPPER(@c)", "@c", machine);
                if (mid == null || mid is DBNull) throw new ApiException(400, "Không có máy " + machine);
                machineId = Convert.ToInt32(mid);
            }

            int planQty = BodyInt(c, "planQty", 0);
            if (planQty <= 0) throw new ApiException(400, "Số lượng kế hoạch phải lớn hơn 0.");

            string startStr = (c.S("startDate") ?? "").Trim();
            if (startStr == "") throw new ApiException(400, "Thiếu thông tin: ngày bắt đầu.");
            DateTime startDate = ParseIsoDate(startStr, "Ngày bắt đầu");

            string dueStr = (c.S("dueDate") ?? "").Trim();
            DateTime? dueDate = dueStr == "" ? (DateTime?)null : ParseIsoDate(dueStr, "Hạn giao");

            string customer = TrimNull(c.S("customer"), 100);
            string note = TrimNull(c.S("note"), 400);

            if (existing != null)
            {
                string source = Convert.ToString(existing["Source"]);
                if (!string.Equals(source, "web", StringComparison.OrdinalIgnoreCase))
                {
                    int? exMid = existing["MachineId"] is DBNull ? (int?)null : Convert.ToInt32(existing["MachineId"]);
                    DateTime exStart = ((DateTime)existing["StartDate"]).Date;
                    DateTime? exDue = existing["DueDate"] is DBNull ? (DateTime?)null : ((DateTime)existing["DueDate"]).Date;
                    bool sameOther =
                        string.Equals(planCode, Convert.ToString(existing["PlanCode"]), StringComparison.Ordinal) &&
                        string.Equals(itemCode, Convert.ToString(existing["ItemCode"]), StringComparison.Ordinal) &&
                        string.Equals(itemName, existing["ItemName"] is DBNull ? null : Convert.ToString(existing["ItemName"]), StringComparison.Ordinal) &&
                        machineId == exMid &&
                        planQty == Convert.ToInt32(existing["PlanQty"]) &&
                        startDate == exStart &&
                        dueDate == exDue &&
                        string.Equals(customer, existing["Customer"] is DBNull ? null : Convert.ToString(existing["Customer"]), StringComparison.Ordinal) &&
                        string.Equals(note, existing["Note"] is DBNull ? null : Convert.ToString(existing["Note"]), StringComparison.Ordinal);
                    if (!sameOther)
                        throw new ApiException(400, "KHSX này lấy từ file Excel – sửa trong file Excel.");

                    Sql.Exec("UPDATE dbo.ProductionPlan SET Status = @st, UpdatedAt = SYSDATETIME(), UpdatedBy = @u WHERE PlanId = @id",
                        "@st", status, "@u", user, "@id", planId);
                    c.Audit("KHSX", "lưu " + planCode);
                    return null;
                }

                try
                {
                    Sql.Exec(
                        "UPDATE dbo.ProductionPlan SET PlanCode = @pc, ItemCode = @ic, ItemName = @in, MachineId = @mid, PlanQty = @qty, " +
                        "StartDate = @sd, DueDate = @dd, Customer = @cu, Note = @no, Status = @st, UpdatedAt = SYSDATETIME(), UpdatedBy = @u " +
                        "WHERE PlanId = @id AND Source = 'web'",
                        "@pc", planCode, "@ic", itemCode, "@in", (object)itemName ?? DBNull.Value,
                        "@mid", (object)machineId ?? DBNull.Value, "@qty", planQty,
                        "@sd", startDate, "@dd", (object)dueDate ?? DBNull.Value,
                        "@cu", (object)customer ?? DBNull.Value, "@no", (object)note ?? DBNull.Value,
                        "@st", status, "@u", (object)user ?? DBNull.Value, "@id", planId);
                }
                catch (SqlException ex)
                {
                    if (ex.Number == 2601 || ex.Number == 2627) throw new ApiException(400, "Mã lệnh đã có");
                    throw;
                }
            }
            else
            {
                try
                {
                    Sql.Exec(
                        "INSERT INTO dbo.ProductionPlan (PlanCode, ItemCode, ItemName, MachineId, PlanQty, StartDate, DueDate, Customer, Note, Status, Source, UpdatedAt, UpdatedBy) " +
                        "VALUES (@pc, @ic, @in, @mid, @qty, @sd, @dd, @cu, @no, @st, 'web', SYSDATETIME(), @u)",
                        "@pc", planCode, "@ic", itemCode, "@in", (object)itemName ?? DBNull.Value,
                        "@mid", (object)machineId ?? DBNull.Value, "@qty", planQty,
                        "@sd", startDate, "@dd", (object)dueDate ?? DBNull.Value,
                        "@cu", (object)customer ?? DBNull.Value, "@no", (object)note ?? DBNull.Value,
                        "@st", status, "@u", (object)user ?? DBNull.Value);
                }
                catch (SqlException ex)
                {
                    if (ex.Number == 2601 || ex.Number == 2627) throw new ApiException(400, "Mã lệnh đã có");
                    throw;
                }
            }

            c.Audit("KHSX", "lưu " + planCode);
            return null;
        }

        static object Delete(Ctx c)
        {
            Access.RequireEdit("progress", c, "Tài khoản chỉ có quyền Nhập mới, không được xóa KHSX đã có.");
            int planId = BodyInt(c, "planId", 0);
            if (planId <= 0) throw new ApiException(400, "Thiếu thông tin: planId");
            var dt = Sql.Query("SELECT PlanCode, Source FROM dbo.ProductionPlan WHERE PlanId = @id", "@id", planId);
            if (dt.Rows.Count == 0) throw new ApiException(404, "Không tìm thấy KHSX.");
            string planCode = Convert.ToString(dt.Rows[0]["PlanCode"]);
            string source = Convert.ToString(dt.Rows[0]["Source"]);
            if (!string.Equals(source, "web", StringComparison.OrdinalIgnoreCase))
                throw new ApiException(400, "KHSX này lấy từ file Excel – sửa trong file Excel.");
            Sql.Exec("DELETE FROM dbo.ProductionPlan WHERE PlanId = @id AND Source = 'web'", "@id", planId);
            c.Audit("KHSX", "xóa " + planCode);
            return null;
        }

        static object ImportStatus(Ctx c)
        {
            lock (_statLk)
            {
                return Json.Obj(
                    "file", string.IsNullOrEmpty(_file) ? _file : Path.GetFileName(_file),
                    "sheet", _sheet,
                    "lastCheck", _lastCheck,
                    "lastImport", _lastImport,
                    "rows", _rows,
                    "added", _added,
                    "updated", _updated,
                    "removed", _removed,
                    "errors", new List<string>(_errors),
                    "message", _msg);
            }
        }

        static object Reload(Ctx c)
        {
            ImportNow(true);
            return ImportStatus(c);
        }

        // ---- Tự đọc file Excel KHSX
        static System.Threading.Timer _timer;
        /// <summary>03/12/2026 (D4.6): dừng timer nền khi tắt dịch vụ.</summary>
        internal static void StopTimer() { var t = _timer; _timer = null; if (t != null) t.Dispose(); }
        static readonly object _lk = new object();
        static readonly object _statLk = new object();
        static DateTime _fileTime = DateTime.MinValue;
        static long _fileLen = -1;
        static string _fileKey = "";
        static string _file = "", _sheet = "", _msg = "Chưa cấu hình file (Hệ thống → Cài đặt hệ thống → Kế hoạch sản xuất)";
        static DateTime? _lastCheck, _lastImport;
        static int _rows, _added, _updated, _removed;
        static List<string> _errors = new List<string>();

        static int _tickBusy;      // 03/12/2026 (D4.3): timer không chồng lượt (như các timer khác) – đọc file chậm không làm đứng cả ThreadPool trên lock _lk
        internal static void Start()
        {
            _timer = new System.Threading.Timer(_ =>
            {
                if (System.Threading.Interlocked.Exchange(ref _tickBusy, 1) == 1) return;
                try
                {
                    int every = SysSettings.Int("khsxReloadMin");   // đọc lại định kỳ kể cả file không đổi (01/12/2026)
                    DateTime? last; lock (_statLk) last = _lastImport;
                    ImportNow(every > 0 && last.HasValue && (DateTime.Now - last.Value).TotalMinutes >= every);
                }
                catch (Exception ex) { Program.Log("KHSX: lỗi đọc file – " + ex.Message); }
                finally { System.Threading.Interlocked.Exchange(ref _tickBusy, 0); }
            }, null, 5000, 10000);
        }

        internal static void ImportNow(bool force)
        {
            lock (_lk)
            {
                string path = (SysSettings.Text("khsxFile") ?? "").Trim();
                string sheet = (SysSettings.Text("khsxSheet") ?? "").Trim();
                lock (_statLk)
                {
                    _lastCheck = DateTime.Now;
                    _file = path;
                    _sheet = sheet;
                }
                if (path == "")
                {
                    _fileKey = "";
                    lock (_statLk) _msg = "Chưa cấu hình file (Hệ thống → Cài đặt hệ thống → Kế hoạch sản xuất)";
                    return;
                }
                if (Directory.Exists(path))   // 30/11/2026: khai báo thư mục (share KHSX) → đọc file Excel sửa gần nhất, bỏ file tạm ~$ của Excel
                {
                    var newest = new DirectoryInfo(path).GetFiles("*.xls?").Where(f => !f.Name.StartsWith("~$") && (f.Extension.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".xlsm", StringComparison.OrdinalIgnoreCase)))
                                                       .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                    if (newest == null) { _fileKey = ""; lock (_statLk) _msg = "Thư mục chưa có file Excel: " + path; return; }
                    path = newest.FullName;
                    lock (_statLk) _file = path;
                }
                var fi = new FileInfo(path);
                if (!fi.Exists)
                {
                    _fileKey = "";
                    lock (_statLk) _msg = "Không thấy file: " + path;
                    return;
                }
                string key = path + "|" + sheet;
                if (!force && key == _fileKey && fi.LastWriteTimeUtc == _fileTime && fi.Length == _fileLen)
                    return;   // không đổi → bỏ qua

                // Chép sang file tạm (file đang mở trong Excel vẫn đọc được)
                string tmp = Path.Combine(Path.GetTempPath(), "mes_khsx_" + Guid.NewGuid().ToString("N") + ".xlsx");
                try
                {
                    using (var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var dst = File.Create(tmp))
                        src.CopyTo(dst);
                    var shErrs = new List<string>(); string shMsg; int shRows;
                    if (PlanShiftImport.TryImport(tmp, fi.Name, sheet, shErrs, out shMsg, out shRows))   // sheet "Lệnh SX" (ma trận ngày × ca) – 30/11/2026
                    {
                        string prevMsg;
                        lock (_statLk) { prevMsg = _msg; _errors = shErrs; _rows = shRows; _added = 0; _updated = 0; _removed = 0; _msg = shMsg; }
                        if (shMsg != prevMsg || key != _fileKey) Program.Log("KHSX: " + fi.Name + " – " + shMsg);   // đọc lại định kỳ không đổi gì → không ghi log
                        try { PlanMatch.AutoMatch(); } catch (Exception ex) { Program.Log("KHSX: tự ghép khuôn lỗi – " + ex.Message); }
                        try { PlanRun.AutoSyncShiftItems(true); } catch (Exception ex) { Program.Log("KHSX: tự ghép mã chạy lỗi – " + ex.Message); }
                    }
                    else ParseAndSync(tmp, sheet);
                    _fileKey = key;
                    _fileTime = fi.LastWriteTimeUtc;
                    _fileLen = fi.Length;
                    lock (_statLk) _lastImport = DateTime.Now;
                }
                catch (Exception ex)
                {
                    string errMsg = "Lỗi đọc file: " + ex.Message;
                    lock (_statLk) _msg = errMsg;
                    Program.Log("KHSX: " + errMsg);
                }
                finally
                {
                    try { File.Delete(tmp); } catch { }
                }
            }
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

        static string NormKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (char.IsWhiteSpace(ch) || ch == '-' || ch == '_' || ch == '–') continue;
                sb.Append(char.ToUpperInvariant(ch));
            }
            return sb.ToString();
        }

        static HashSet<string> AliasSet(params string[] names)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var n in names) set.Add(Fold(n));
            return set;
        }

        static readonly HashSet<string> ColPlanCode = AliasSet("Mã lệnh", "Lệnh SX", "Số lệnh", "Mã đơn", "Số đơn", "PO", "Plan code", "Order");
        static readonly HashSet<string> ColItemCode = AliasSet("Mã hàng", "Mã SP", "Mã sản phẩm", "Item", "Part No", "Part Number", "Mã linh kiện");
        static readonly HashSet<string> ColItemName = AliasSet("Tên hàng", "Tên SP", "Tên sản phẩm", "Product name", "Description");
        static readonly HashSet<string> ColMachine  = AliasSet("Máy", "Mã máy", "Machine");
        static readonly HashSet<string> ColMold     = AliasSet("Khuôn", "Mã khuôn", "Mold");
        static readonly HashSet<string> ColQty      = AliasSet("Số lượng", "SL", "SL kế hoạch", "Số lượng kế hoạch", "Kế hoạch", "Qty", "Quantity", "Plan Qty");
        static readonly HashSet<string> ColStart    = AliasSet("Ngày bắt đầu", "Bắt đầu", "Từ ngày", "Ngày SX", "Start", "Start date");
        static readonly HashSet<string> ColDue      = AliasSet("Hạn giao", "Ngày giao", "Đến ngày", "Hạn", "Due", "Due date", "Delivery");
        static readonly HashSet<string> ColCustomer = AliasSet("Khách hàng", "KH", "Customer");
        static readonly HashSet<string> ColNote     = AliasSet("Ghi chú", "Note", "Remark");
        static readonly HashSet<string> ColStatus   = AliasSet("Trạng thái", "Status");

        static readonly string[] ExcelDateFormats = { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy", "dd.MM.yyyy" };

        static DateTime? ReadExcelDate(XElement cell, List<string> sst, out bool badText)
        {
            badText = false;
            if (cell == null) return null;
            double? n = Cells.Num(cell);
            if (n.HasValue)
            {
                if (n.Value > 0 && n.Value < 2958466) return DateTime.FromOADate(n.Value).Date;
                badText = true;
                return null;
            }
            string s = (Cells.Text(cell, sst) ?? "").Trim();
            if (s == "") return null;
            DateTime d;
            if (DateTime.TryParseExact(s, ExcelDateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                return d.Date;
            badText = true;
            return null;
        }

        class ParsedPlan
        {
            public string PlanCode, ItemCode, ItemName, Customer, Note, Status;
            public int? MachineId, MoldId;
            public int PlanQty, SortOrder;
            public DateTime StartDate;
            public DateTime? DueDate;
        }

        static void AddErr(List<string> errs, string msg)
        {
            if (errs.Count < 20) errs.Add(msg);
        }

        static void ParseAndSync(string file, string sheet)
        {
            var errs = new List<string>();
            int added = 0, updated = 0, removed = 0;

            var pkg = XlsxPkg.Load(file);
            var wb = pkg.Doc("xl/workbook.xml");
            var sheets = pkg.Sheets(wb);
            if (sheets.Count == 0)
            {
                lock (_statLk) { _errors = errs; _rows = 0; _added = 0; _updated = 0; _removed = 0; _msg = "File Excel không có sheet nào."; }
                return;
            }

            XlsxPkg.SheetRef target = sheets[0];
            if (!string.IsNullOrEmpty(sheet))
            {
                string fSheet = Fold(sheet);
                var matched = sheets.FirstOrDefault(s => string.Equals(s.Name, sheet, StringComparison.OrdinalIgnoreCase))
                           ?? sheets.FirstOrDefault(s => Fold(s.Name) == fSheet);
                if (matched != null) target = matched;
                else AddErr(errs, "Không có sheet \"" + sheet + "\", đang đọc sheet \"" + target.Name + "\".");
            }
            if (target.Part == null || !pkg.Has(target.Part))
            {
                lock (_statLk) { _errors = errs; _rows = 0; _added = 0; _updated = 0; _removed = 0; _msg = "Không đọc được dữ liệu sheet " + target.Name; }
                return;
            }

            var sheetDoc = pkg.Doc(target.Part);
            var sst = pkg.SharedStrings;
            var rows = Cells.Rows(sheetDoc);

            int headerRow = 0;
            int cPlan = 0, cItem = 0, cName = 0, cMach = 0, cMold = 0, cQty = 0, cStart = 0, cDue = 0, cCust = 0, cNote = 0, cStat = 0;
            foreach (var kv in rows.OrderBy(k => k.Key))
            {
                if (kv.Key > 30) break;
                int pPlan = 0, pItem = 0, pName = 0, pMach = 0, pMold = 0, pQty = 0, pStart = 0, pDue = 0, pCust = 0, pNote = 0, pStat = 0;
                foreach (var cell in kv.Value.Elements(XlsxPkg.M + "c"))
                {
                    string rAttr = (string)cell.Attribute("r") ?? "";
                    int col = Cells.ColNum(Cells.ColOf(rAttr));
                    if (col <= 0) continue;
                    string f = Fold(Cells.Text(cell, sst));
                    if (f == "") continue;
                    if (pPlan == 0 && ColPlanCode.Contains(f)) pPlan = col;
                    else if (pItem == 0 && ColItemCode.Contains(f)) pItem = col;
                    else if (pName == 0 && ColItemName.Contains(f)) pName = col;
                    else if (pMach == 0 && ColMachine.Contains(f)) pMach = col;
                    else if (pMold == 0 && ColMold.Contains(f)) pMold = col;
                    else if (pQty  == 0 && ColQty.Contains(f)) pQty = col;
                    else if (pStart == 0 && ColStart.Contains(f)) pStart = col;
                    else if (pDue  == 0 && ColDue.Contains(f)) pDue = col;
                    else if (pCust == 0 && ColCustomer.Contains(f)) pCust = col;
                    else if (pNote == 0 && ColNote.Contains(f)) pNote = col;
                    else if (pStat == 0 && ColStatus.Contains(f)) pStat = col;
                }
                if (pItem > 0 && pQty > 0)
                {
                    headerRow = kv.Key;
                    cPlan = pPlan; cItem = pItem; cName = pName; cMach = pMach; cMold = pMold;
                    cQty = pQty; cStart = pStart; cDue = pDue; cCust = pCust; cNote = pNote; cStat = pStat;
                    break;
                }
            }

            if (headerRow == 0)
            {
                lock (_statLk) { _errors = errs; _rows = 0; _added = 0; _updated = 0; _removed = 0; _msg = "Không tìm thấy dòng tiêu đề (cần cột Mã hàng và Số lượng)"; }
                return;
            }

            var machMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow dr in Sql.Query("SELECT MachineId, Code FROM dbo.Machine").Rows)
            {
                string k = NormKey(Convert.ToString(dr["Code"]));
                if (k != "" && !machMap.ContainsKey(k)) machMap[k] = Convert.ToInt32(dr["MachineId"]);
            }

            var moldMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow dr in Sql.Query("SELECT MoldId, Code FROM dbo.Mold").Rows)
            {
                string k = NormKey(Convert.ToString(dr["Code"]));
                if (k != "" && !moldMap.ContainsKey(k)) moldMap[k] = Convert.ToInt32(dr["MoldId"]);
            }

            var plans = new Dictionary<string, ParsedPlan>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            int seq = 0;

            foreach (var kv in rows.OrderBy(k => k.Key))
            {
                int rowNum = kv.Key;
                if (rowNum <= headerRow) continue;
                var rowEl = kv.Value;

                string item = (Cells.Text(Cells.Get(rowEl, cItem), sst) ?? "").Trim();
                if (item == "") continue;
                if (item.Length > 100) item = item.Substring(0, 100);

                int qty = 0;
                var qCell = Cells.Get(rowEl, cQty);
                double? qNum = Cells.Num(qCell);
                if (qNum.HasValue) qty = (int)Math.Round(qNum.Value);
                else
                {
                    string qs = (Cells.Text(qCell, sst) ?? "").Trim().Replace(".", "").Replace(",", "").Replace(" ", "");
                    int.TryParse(qs, NumberStyles.Integer, CultureInfo.InvariantCulture, out qty);
                }
                if (qty <= 0)
                {
                    AddErr(errs, "Dòng " + rowNum + ": số lượng không hợp lệ");
                    continue;
                }

                bool badStart = false, badDue = false;
                DateTime? stParsed = cStart > 0 ? ReadExcelDate(Cells.Get(rowEl, cStart), sst, out badStart) : null;
                if (badStart) AddErr(errs, "Dòng " + rowNum + ": ngày bắt đầu không hợp lệ");
                DateTime startDate = stParsed ?? DateTime.Today;

                DateTime? dueDate = cDue > 0 ? ReadExcelDate(Cells.Get(rowEl, cDue), sst, out badDue) : null;
                if (badDue) AddErr(errs, "Dòng " + rowNum + ": hạn giao không hợp lệ");

                string machCode = cMach > 0 ? (Cells.Text(Cells.Get(rowEl, cMach), sst) ?? "").Trim() : "";
                int? machId = null;
                if (machCode != "")
                {
                    int id;
                    if (machMap.TryGetValue(NormKey(machCode), out id)) machId = id;
                    else AddErr(errs, "Dòng " + rowNum + ": không có máy " + machCode);
                }

                string moldCode = cMold > 0 ? (Cells.Text(Cells.Get(rowEl, cMold), sst) ?? "").Trim() : "";
                int? moldId = null;
                if (moldCode != "")
                {
                    int id;
                    if (moldMap.TryGetValue(NormKey(moldCode), out id)) moldId = id;
                    else AddErr(errs, "Dòng " + rowNum + ": không có khuôn " + moldCode);
                }

                string planCode = cPlan > 0 ? (Cells.Text(Cells.Get(rowEl, cPlan), sst) ?? "").Trim() : "";
                if (planCode == "") planCode = "XL:" + item + "|" + machCode + "|" + startDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                if (planCode.Length > 80) planCode = planCode.Substring(0, 80);

                string status = "Active";
                if (cStat > 0)
                {
                    string fs = Fold(Cells.Text(Cells.Get(rowEl, cStat), sst));
                    if (fs.Contains("xong") || fs.Contains("done") || fs.Contains("hoanthanh")) status = "Done";
                    else if (fs.Contains("tam") || fs.Contains("hold") || fs.Contains("dung")) status = "Hold";
                }

                var p = new ParsedPlan
                {
                    PlanCode = planCode,
                    ItemCode = item,
                    ItemName = cName > 0 ? TrimNull(Cells.Text(Cells.Get(rowEl, cName), sst), 200) : null,
                    MachineId = machId,
                    MoldId = moldId,
                    PlanQty = qty,
                    StartDate = startDate,
                    DueDate = dueDate,
                    Customer = cCust > 0 ? TrimNull(Cells.Text(Cells.Get(rowEl, cCust), sst), 100) : null,
                    Note = cNote > 0 ? TrimNull(Cells.Text(Cells.Get(rowEl, cNote), sst), 400) : null,
                    Status = status,
                    SortOrder = ++seq
                };

                if (plans.ContainsKey(planCode))
                {
                    AddErr(errs, "Mã lệnh " + planCode + " lặp ở dòng " + rowNum);
                    plans[planCode] = p;
                }
                else
                {
                    plans[planCode] = p;
                    order.Add(planCode);
                }
            }

            bool hasStatCol = cStat > 0;
            Sql.Tx(tx =>
            {
                tx.AppLock("plan:sync", 15000, "Đang đồng bộ KHSX – thử lại sau vài giây.");
                var existingMap = new Dictionary<string, DataRow>(StringComparer.OrdinalIgnoreCase);
                foreach (DataRow dr in tx.Query(
                    "SELECT PlanId, PlanCode, ItemCode, ItemName, MachineId, MoldId, PlanQty, StartDate, DueDate, Customer, Note, Status, Source, SortOrder FROM dbo.ProductionPlan").Rows)
                {
                    string pc = Convert.ToString(dr["PlanCode"]);
                    if (!existingMap.ContainsKey(pc)) existingMap[pc] = dr;
                }

                foreach (string code in order)
                {
                    var p = plans[code];
                    DataRow ex;
                    if (existingMap.TryGetValue(code, out ex))
                    {
                        int exId = Convert.ToInt32(ex["PlanId"]);
                        string exItem = Convert.ToString(ex["ItemCode"]);
                        string exName = ex["ItemName"] is DBNull ? null : Convert.ToString(ex["ItemName"]);
                        int? exMach = ex["MachineId"] is DBNull ? (int?)null : Convert.ToInt32(ex["MachineId"]);
                        int? exMold = ex["MoldId"] is DBNull ? (int?)null : Convert.ToInt32(ex["MoldId"]);
                        int exQty = Convert.ToInt32(ex["PlanQty"]);
                        DateTime exStart = ((DateTime)ex["StartDate"]).Date;
                        DateTime? exDue = ex["DueDate"] is DBNull ? (DateTime?)null : ((DateTime)ex["DueDate"]).Date;
                        string exCust = ex["Customer"] is DBNull ? null : Convert.ToString(ex["Customer"]);
                        string exNote = ex["Note"] is DBNull ? null : Convert.ToString(ex["Note"]);
                        string exStat = Convert.ToString(ex["Status"]);
                        string exSrc = Convert.ToString(ex["Source"]);
                        int? exSort = ex["SortOrder"] is DBNull ? (int?)null : Convert.ToInt32(ex["SortOrder"]);

                        string targetStat = hasStatCol ? p.Status : (string.Equals(exStat, "Removed", StringComparison.OrdinalIgnoreCase) ? "Active" : exStat);
                        bool changed =
                            !string.Equals(p.ItemCode, exItem, StringComparison.Ordinal) ||
                            !string.Equals(p.ItemName, exName, StringComparison.Ordinal) ||
                            p.MachineId != exMach ||
                            p.MoldId != exMold ||
                            p.PlanQty != exQty ||
                            p.StartDate != exStart ||
                            p.DueDate != exDue ||
                            !string.Equals(p.Customer, exCust, StringComparison.Ordinal) ||
                            !string.Equals(p.Note, exNote, StringComparison.Ordinal) ||
                            !string.Equals(targetStat, exStat, StringComparison.Ordinal) ||
                            !string.Equals(exSrc, "excel", StringComparison.OrdinalIgnoreCase) ||
                            exSort != p.SortOrder;

                        if (changed)
                        {
                            tx.Exec(
                                "UPDATE dbo.ProductionPlan SET ItemCode = @ic, ItemName = @in, MachineId = @mid, MoldId = @moid, " +
                                "PlanQty = @qty, StartDate = @sd, DueDate = @dd, Customer = @cu, Note = @no, Status = @st, " +
                                "Source = 'excel', SortOrder = @so, UpdatedAt = SYSDATETIME(), UpdatedBy = N'Excel' WHERE PlanId = @id",
                                "@ic", p.ItemCode, "@in", (object)p.ItemName ?? DBNull.Value,
                                "@mid", (object)p.MachineId ?? DBNull.Value, "@moid", (object)p.MoldId ?? DBNull.Value,
                                "@qty", p.PlanQty, "@sd", p.StartDate, "@dd", (object)p.DueDate ?? DBNull.Value,
                                "@cu", (object)p.Customer ?? DBNull.Value, "@no", (object)p.Note ?? DBNull.Value,
                                "@st", targetStat, "@so", p.SortOrder, "@id", exId);
                            updated++;
                        }
                    }
                    else
                    {
                        tx.Exec(
                            "INSERT INTO dbo.ProductionPlan (PlanCode, ItemCode, ItemName, MachineId, MoldId, PlanQty, StartDate, DueDate, Customer, Note, Status, Source, SortOrder, UpdatedAt, UpdatedBy) " +
                            "VALUES (@pc, @ic, @in, @mid, @moid, @qty, @sd, @dd, @cu, @no, @st, 'excel', @so, SYSDATETIME(), N'Excel')",
                            "@pc", p.PlanCode, "@ic", p.ItemCode, "@in", (object)p.ItemName ?? DBNull.Value,
                            "@mid", (object)p.MachineId ?? DBNull.Value, "@moid", (object)p.MoldId ?? DBNull.Value,
                            "@qty", p.PlanQty, "@sd", p.StartDate, "@dd", (object)p.DueDate ?? DBNull.Value,
                            "@cu", (object)p.Customer ?? DBNull.Value, "@no", (object)p.Note ?? DBNull.Value,
                            "@st", p.Status, "@so", p.SortOrder);
                        added++;
                    }
                }

                foreach (var kv in existingMap)
                {
                    if (plans.ContainsKey(kv.Key)) continue;
                    var ex = kv.Value;
                    string exSrc = Convert.ToString(ex["Source"]);
                    string exStat = Convert.ToString(ex["Status"]);
                    if (string.Equals(exSrc, "excel", StringComparison.OrdinalIgnoreCase) &&
                        (string.Equals(exStat, "Active", StringComparison.OrdinalIgnoreCase) || string.Equals(exStat, "Hold", StringComparison.OrdinalIgnoreCase)))
                    {
                        tx.Exec("UPDATE dbo.ProductionPlan SET Status = 'Removed', UpdatedAt = SYSDATETIME(), UpdatedBy = N'Excel' WHERE PlanId = @id",
                            "@id", Convert.ToInt32(ex["PlanId"]));
                        removed++;
                    }
                }
            });

            string msg = "Đã đọc " + plans.Count + " dòng lúc " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            lock (_statLk)
            {
                _rows = plans.Count;
                _added = added;
                _updated = updated;
                _removed = removed;
                _errors = errs;
                _msg = msg;
            }
            if (added > 0 || updated > 0 || removed > 0)
                Program.Log("KHSX: " + msg + " (+" + added + ", ~" + updated + ", -" + removed + ")");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text;
using InjectionCollector.Core;

namespace MesWeb
{
    /// <summary>API danh mục (Catalog CRUD, Import, Tổ/Ca Crew).</summary>
    internal static partial class Api
    {
        // ================================================================== danh mục
        class Col { public string Name, Type, Label, Hint; public string[] Options, Old; public bool Required;
            /// <summary>Danh sách chọn lấy từ DB lúc dùng (vd. mẫu cấu hình máy) – thay Options cố định.</summary>
            public Func<string[]> OptFn;
            public string[] Opts { get { return OptFn != null ? OptFn() : Options; } }
            public Col From(Func<string[]> f) { OptFn = f; return this; }
            /// <summary>Ghi chú cách nhập (chỉ hiện ở file mẫu Excel + gợi ý trong ô nhập, KHÔNG ghi vào tên cột trên web – 25/11/2026); Old = tên cột cũ (file Excel cũ vẫn nhập được).</summary>
            public Col H(string hint, params string[] old) { Hint = hint; Old = old; return this; } }
        class Table { public string Name, Title, Key; public bool Identity; public Col[] Cols; public string OrderBy; public string[] Unique; public bool Audit; }

        static Col C(string name, string type, string label, bool required = false, params string[] options)
        {
            return new Col { Name = name, Type = type, Label = label, Required = required, Options = options };
        }

        /// <summary>Danh sách bảng và cột được phép sửa – tên bảng/cột trong câu SQL chỉ lấy từ đây.</summary>
        static readonly Dictionary<string, Table> Tables = new Dictionary<string, Table>(StringComparer.OrdinalIgnoreCase)
        {
            { "machine", new Table { Name = "Machine", Title = "Máy", Key = "MachineId", Identity = true, OrderBy = "SortOrder, Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã máy", true), C("Name", "text", "Tên"), C("Brand", "text", "Hãng", true), C("Model", "text", "Model"), C("Area", "text", "Khu vực"),
                C("IpAddress", "text", "Địa chỉ IP"), C("Enabled", "bool", "Bật thu thập"), C("SortOrder", "int", "Thứ tự", true),
                // giao thức, chu kỳ đọc, tag… lấy theo mẫu; máy chỉ giữ đường kính trục vít riêng (SQL 37, gọn lại ở SQL 39 – 26/11/2026)
                C("TemplateCode", "select", "Mẫu cấu hình").H("mã mẫu ở tab Mẫu cấu hình máy (giao thức + tag), để trống = máy không đọc dữ liệu").From(TemplateCodes),
                C("ScrewDiameter", "num", "Đường kính trục vít").H("mm, vd. 32 – máy FANUC, để trống = theo mẫu (36)"),
                C("ClampTon", "int", "Lực kẹp (T)").H("Tấn, vd. 100 / 180 / 250 – dùng tính định mức SMED theo cỡ máy"),
                C("DriveType", "select", "Truyền động", false, "Điện hoàn toàn", "Thủy lực", "Hybrid").H("Điện hoàn toàn / Thủy lực / Hybrid"),
                C("ManufactureDate", "text", "Tháng/Năm SX").H("định dạng tháng/năm, vd. 05/2018"),
                C("EquipStatus", "select", "Trạng thái TB", false, "Đang chạy", "Chờ linh kiện", "Bảo trì", "Ngừng dùng").H("trạng thái kỹ thuật thiết bị") } } },
            { "machinetemplate", new Table { Name = "MachineTemplate", Title = "Mẫu cấu hình máy", Key = "Code", Identity = false, OrderBy = "Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã mẫu", true).H("chữ / số không dấu, vd. ROBOSHOT-S2000I"), C("Name", "text", "Tên", true), C("Protocol", "select", "Giao thức", true, "Focas", "SumitomoIII", "Euromap63", "ModbusIO"),
                C("ConfigJson", "json", "Cấu hình", true).H("JSON: Port, PollIntervalMs (chu kỳ đọc, mặc định 1000 ms), danh sách Tags… – bấm Bảng tag để sửa dạng bảng"),
                C("Note", "text", "Ghi chú") } } },
            { "mold", new Table { Name = "Mold", Title = "Khuôn", Audit = true, Key = "MoldId", Identity = true, OrderBy = "Model, Item, MoldNo, Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Model", "text", "Model", true), C("Item", "text", "Item", true), C("MoldNo", "text", "Số # khuôn", true),
                C("Code", "text", "Mã khuôn").H("để trống = tự tạo Model-Item#Số", "Mã khuôn (trống = tự tạo Model-Item#Số)"), C("ProductName", "text", "Khách hàng").H("tên khách hàng, vd. SAMKWANG", "Sản phẩm", "Customer"), C("Cavity", "int", "Số cavity", true),
                C("StdCycleSec", "num", "Chu kỳ chuẩn", true).H("giây / shot", "Chu kỳ chuẩn (s)"), C("Active", "bool", "Đang dùng"),
                C("NoCounter", "bool", "Không có bộ đếm shot").H("1 = khuôn không gắn bộ đếm, 0 = có"), C("MaintIntervalShots", "int", "Chu kỳ PM").H("số shot, để trống = theo Cài đặt hệ thống (mặc định 50 000)", "Chu kỳ PM (shot, trống = mặc định)"),
                C("AssetCode", "text", "Mã tài sản").H("số trên tem QR của khuôn, để trống = dùng mã khuôn", "Mã tài sản (tem QR trên khuôn, trống = chưa có)"),
                // SQL 54–55 (30/11/2026): thuộc tính cần thiết theo tem/tag khuôn
                C("MadeDate", "text", "Ngày chế tạo (Y/M)").H("năm/tháng trên tem, vd. 2026/11"),
                C("WeightKg", "num", "Trọng lượng (kg)").H("số kg trên tem, vd. 936.0"),
                C("SizeMm", "text", "Kích thước (mm)").H("vd. 400.0 x 550.0 x 575.2"),
                C("PartCode", "text", "Code No.").H("mã linh kiện trên tem, vd. GH61-22733A016") } } },
            { "shift", new Table { Name = "Shift", Title = "Ca", Key = "ShiftId", Identity = true, OrderBy = "StartTime", Unique = new[] { "Name" }, Cols = new[] {
                C("Name", "text", "Tên ca", true), C("StartTime", "time", "Bắt đầu", true).H("giờ:phút, vd. 08:00"), C("EndTime", "time", "Kết thúc", true).H("giờ:phút, vd. 20:00"), C("Active", "bool", "Đang dùng") } } },
            { "shiftbreak", new Table { Name = "ShiftBreak", Title = "Giờ nghỉ", Key = "Id", Identity = true, OrderBy = "ShiftId, StartTime", Unique = new[] { "ShiftId", "StartTime" }, Cols = new[] {
                C("ShiftId", "int", "Mã ca", true).H("số ID của ca – xem cột ID ở tab Ca", "Mã ca (ShiftId)"), C("Name", "text", "Tên"), C("StartTime", "time", "Bắt đầu", true), C("EndTime", "time", "Kết thúc", true) } } },
            // SQL 53 (29/11/2026): lịch ngoại lệ ngày nghỉ / đi làm Chủ nhật, nghỉ Lễ
            { "workcalendar", new Table { Name = "WorkCalendar", Title = "Lịch sản xuất", Key = "Id", Identity = true, OrderBy = "WorkDate DESC, ShiftId", Unique = new[] { "WorkDate", "ShiftId" }, Cols = new[] {
                C("WorkDate", "date", "Ngày", true).H("dd/MM/yyyy hoặc yyyy-MM-dd, vd. 2026-12-06"),
                C("ShiftId", "int", "Mã ca").H("để trống = cả ngày; hoặc ID ca ở tab Ca (vd. 1 = Ca ngày, 2 = Ca đêm)"),
                C("IsWorking", "bool", "Có KHSX").H("1 = có KHSX (đi làm, vd. Chủ nhật tăng ca), 0 = nghỉ xưởng (vd. ngày Lễ)"),
                C("Note", "text", "Ghi chú").H("vd. Tăng ca Chủ nhật / Nghỉ Lễ 30/4") } } },
            // SQL 87 (08/12/2026): tổ / kíp, nhân viên và lịch chuyển ca
            { "crew", new Table { Name = "Crew", Title = "Tổ / kíp", Key = "Code", Identity = false, OrderBy = "SortOrder, Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã tổ", true).H("chữ/số không dấu ≤ 10 ký tự, vd. TOA"),
                C("Name", "text", "Tên tổ", true).H("vd. Tổ A"),
                C("SortOrder", "int", "Thứ tự", true),
                C("Active", "bool", "Đang dùng"),
                C("Note", "text", "Ghi chú") } } },
            { "employee", new Table { Name = "Employee", Title = "Nhân viên", Key = "EmpCode", Identity = false, OrderBy = "CrewCode, IsLeader DESC, EmpCode", Unique = new[] { "EmpCode" }, Cols = new[] {
                C("EmpCode", "text", "Mã NV", true).H("vd. PR12345"),
                C("FullName", "text", "Họ tên", true),
                C("CrewCode", "select", "Tổ").From(CrewCodes),
                C("IsLeader", "bool", "Trưởng ca"),
                C("UserName", "text", "Tài khoản MES").H("vd. nva.inj, để trống nếu chưa có"),
                C("Active", "bool", "Đang dùng"),
                C("Note", "text", "Ghi chú") } } },
            { "crewroster", new Table { Name = "CrewRoster", Title = "Lịch chuyển ca", Key = "Id", Identity = true, OrderBy = "FromDate DESC", Unique = new[] { "FromDate" }, Cols = new[] {
                C("FromDate", "date", "Từ ngày", true),
                C("DayCrew", "select", "Tổ ca ngày", true).From(CrewCodes),
                C("NightCrew", "select", "Tổ ca đêm", true).From(CrewCodes),
                C("Note", "text", "Ghi chú") } } },
            // Icon = tên icon Tabler (tabler.io/icons), chọn trong bảng icon trên web; Đang dùng bỏ tích = ẩn khỏi bảng chọn, lịch sử vẫn giữ (26/11/2026 – SQL 36)
            { "stopreason", new Table { Name = "StopReason", Title = "Lý do dừng", Key = "Code", Identity = false, OrderBy = "SortOrder, Category, Code", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã", true).H("chữ / số không dấu, tối đa 10 ký tự, vd. MAYHONG"), C("Name", "text", "Tên lý do", true), C("Category", "text", "Nhóm"), C("Area", "select", "Khu vực", false, "Kỹ thuật", "Vận hành").H("khu vực hiện trên bảng chọn lý do dừng; lý do có kế hoạch luôn vào cụm Có kế hoạch"), C("Icon", "icon", "Icon").H("tên icon Tabler, vd. tool"),
                C("IsPlanned", "bool", "Có kế hoạch").H("1 = dừng có kế hoạch, không tính vào OEE", "Có kế hoạch (không tính vào OEE)"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            // SQL 80 (07/12/2026): danh mục lý do dừng cấp 2 (chi tiết hiện thành chip khi chọn lý do cấp 1)
            { "stopreasonl2", new Table { Name = "StopReasonL2", Title = "Lý do dừng cấp 2", Key = "Id", Identity = true, OrderBy = "ReasonCode, SortOrder, Name", Unique = new[] { "ReasonCode", "Name" }, Cols = new[] {
                C("ReasonCode", "select", "Lý do cấp 1", true).H("mã nhóm lý do dừng ở tab Lý do dừng, vd. MAYHONG, KHUON").From(StopReasonCodes),
                C("Name", "text", "Chi tiết cấp 2", true).H("tối đa 80 ký tự – hiện thành chip chọn khi nhập lý do dừng"),
                C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            { "defecttype", new Table { Name = "DefectType", Title = "Loại lỗi đúc", Key = "Code", Identity = false, OrderBy = "SortOrder, Name", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã", true), C("Name", "text", "Tên lỗi", true), C("Category", "text", "Nhóm"), C("Icon", "icon", "Icon").H("tên icon Tabler, vd. droplet"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            { "shotreason", new Table { Name = "ShotDiffReason", Title = "Lý do lệch số đếm", Key = "Code", Identity = false, OrderBy = "SortOrder, Name", Unique = new[] { "Code" }, Cols = new[] {
                C("Code", "text", "Mã", true).H("chữ / số không dấu, tối đa 20 ký tự"), C("Name", "text", "Tên lý do", true), C("Icon", "icon", "Icon").H("tên icon Tabler"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            { "dtnote", new Table { Name = "DowntimeNote", Title = "Ghi chú nhanh (dừng máy)", Key = "Id", Identity = true, OrderBy = "SortOrder, Text", Unique = new[] { "Text" }, Cols = new[] {
                C("Text", "text", "Ghi chú", true).H("hiện thành nút bấm khi gán lý do dừng"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
            // SQL 42 (26/11/2026): trước nằm cứng trong app.js – thêm tag mới ở Mẫu cấu hình máy thì đặt tên tiếng Việt ở đây
            { "paramgroup", new Table { Name = "ParamGroup", Title = "Nhóm thông số", Key = "Name", Identity = false, OrderBy = "SortOrder, Name", Unique = new[] { "Name" }, Cols = new[] {
                C("Name", "text", "Tên nhóm", true).H("vd. Phun, Giữ áp, Nhiệt độ"), C("SortOrder", "int", "Thứ tự", true) } } },
            { "paramlabel", new Table { Name = "ParamLabel", Title = "Tên thông số", Key = "ParamName", Identity = false, OrderBy = "SortOrder, ParamName", Unique = new[] { "ParamName" }, Cols = new[] {
                C("ParamName", "text", "Tên tag", true).H("đúng tên tag trong Mẫu cấu hình máy, vd. InjSpeed1"), C("Label", "text", "Tên tiếng Việt", true),
                C("GroupName", "select", "Nhóm", true).H("nhóm ở tab Nhóm thông số").From(ParamGroups), C("SortOrder", "int", "Thứ tự", true) } } },
            { "rejectkind", new Table { Name = "RejectKind", Title = "Loại phế", Key = "Kind", Identity = false, OrderBy = "SortOrder, Kind", Unique = new[] { "Kind" }, Cols = new[] {
                C("Kind", "int", "Mã số", true).H("0 – 255, không đổi sau khi đã dùng"), C("Name", "text", "Tên loại", true).H("hiện thành nút khi nhập SP lỗi"),
                C("IsStartup", "bool", "Phế khởi động / chỉnh máy").H("1 = tách riêng cột Phế khởi động ở Phân tích, 0 = tính là Lỗi"), C("SortOrder", "int", "Thứ tự", true), C("Active", "bool", "Đang dùng") } } },
        };

        static Table TableOf(Ctx c)
        {
            Table t;
            if (!Tables.TryGetValue(c.Route["table"], out t)) throw new ApiException(404, "Không có danh mục này.");
            return t;
        }

        static object CatalogGet(Ctx c)
        {
            var t = TableOf(c);
            if (t.Name == "WorkCalendar" && !WorkCalendar.Installed())
                throw new ApiException(400, "Chưa cài Database\\53_LichSanXuat_OeeChuNhat.sql.");
            if (IsCrewTable(t.Name) && !CrewInstalled())
                throw new ApiException(400, "Chưa cài Database\\87_ToKip.sql.");
            var activeCols = ActiveCols(t);
            var cols = activeCols.Select(x => (object)Json.Obj("name", x.Name, "type", x.Type, "label", x.Label, "hint", x.Hint, "aliases", x.Old, "required", x.Required, "options", x.Opts)).ToList();
            string list = string.Join(", ", new[] { t.Key }.Concat(activeCols.Where(x => x.Name != t.Key).Select(x => x.Name)));
            if (t.Name == "Mold" && HasMoldTagCols())
            {
                list += ", TagPhoto";
                cols.Add(Json.Obj("name", "TagPhoto", "type", "photo", "label", "Ảnh tag", "readonly", true));
            }
            if (HasAudit(t))                                               // cột chỉ đọc: người thêm, ngày thêm, người sửa + lần sửa gần nhất (28/11/2026)
            {
                list += ", CreatedBy, CreatedAt, UpdatedBy, UpdatedAt";
                cols.Add(Json.Obj("name", "CreatedBy", "type", "text", "label", "Người thêm", "readonly", true));
                cols.Add(Json.Obj("name", "CreatedAt", "type", "datetime", "label", "Ngày thêm", "readonly", true));
                cols.Add(Json.Obj("name", "UpdatedBy", "type", "text", "label", "Người sửa gần nhất", "readonly", true));
                cols.Add(Json.Obj("name", "UpdatedAt", "type", "datetime", "label", "Sửa gần nhất", "readonly", true));
            }
            else if (t.Name == "WorkCalendar" || t.Name == "CrewRoster")
            {
                list += ", UpdatedBy, UpdatedAt";
                cols.Add(Json.Obj("name", "UpdatedBy", "type", "text", "label", "Người sửa", "readonly", true));
                cols.Add(Json.Obj("name", "UpdatedAt", "type", "datetime", "label", "Cập nhật lúc", "readonly", true));
            }
            return Json.Obj("title", t.Title, "key", t.Key, "identity", t.Identity, "columns", cols, "unique", t.Unique,
                            "rows", Sql.Query("SELECT " + list + " FROM dbo." + t.Name + " ORDER BY " + t.OrderBy));
        }

        static bool? _moldAudit, _moldTagCols;
        static readonly HashSet<string> MoldTagColNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "MadeDate", "WeightKg", "SizeMm", "PartCode" };
        /// <summary>Đã cài 51_KhuonNguoiThemMaTaiSan.sql (Mold có CreatedBy / CreatedAt / UpdatedBy / UpdatedAt)? Nhớ kết quả "có"; chưa có thì hỏi lại.</summary>
        internal static bool HasMoldAudit()
        {
            if (_moldAudit == true) return true;
            try { _moldAudit = Sql.Scalar("SELECT COL_LENGTH(N'dbo.Mold', N'UpdatedAt')") is short; } catch { _moldAudit = false; }
            return _moldAudit == true;
        }
        /// <summary>Đã cài 54_KhuonTagOcr.sql (Mold có đủ 9 cột thuộc tính tag khuôn)? Nhớ kết quả "có"; chưa có thì hỏi lại.</summary>
        internal static bool HasMoldTagCols()
        {
            if (_moldTagCols == true) return true;
            try { _moldTagCols = Sql.Scalar("SELECT COL_LENGTH(N'dbo.Mold', N'TagPhoto')") is short; } catch { _moldTagCols = false; }
            return _moldTagCols == true;
        }
        static Col[] ActiveCols(Table t)
        {
            if (t.Name == "Mold" && !HasMoldTagCols()) return t.Cols.Where(c => !MoldTagColNames.Contains(c.Name)).ToArray();
            return t.Cols;
        }
        static bool HasAudit(Table t) { return t.Audit && HasMoldAudit(); }

        static object Convert1(Col col, object v)
        {
            string s = v == null ? "" : (v is bool ? ((bool)v ? "true" : "false") : Convert.ToString(v, CultureInfo.InvariantCulture)).Trim();
            if (col.Type == "bool") return s == "true" || s == "1";
            if (s == "")
            {
                if (col.Required) throw new ApiException(400, "Chưa nhập: " + col.Label);
                return null;
            }
            try
            {
                switch (col.Type)
                {
                    case "int": return (int)double.Parse(s, CultureInfo.InvariantCulture);
                    case "num": return double.Parse(s.Replace(',', '.'), CultureInfo.InvariantCulture);
                    case "time": return TimeSpan.Parse(s, CultureInfo.InvariantCulture);
                    case "date":
                        DateTime dt;
                        if (DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "yyyy/MM/dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                            return dt.Date;
                        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                            return dt.Date;
                        throw new FormatException();
                    case "select":
                        if (!col.Opts.Contains(s)) throw new FormatException();
                        return s;
                    case "json":
                        MiniJson.Parse(s);              // kiểm tra cú pháp trước khi lưu
                        return s;
                    case "icon":                        // tên icon Tabler: chữ thường, số, gạch nối
                        s = s.ToLowerInvariant();
                        if (s.Length > 40 || !System.Text.RegularExpressions.Regex.IsMatch(s, "^[a-z0-9]+(-[a-z0-9]+)*$")) throw new FormatException();
                        return s;
                    default: return s;
                }
            }
            catch (ApiException) { throw; }
            catch (Exception ex) { throw new ApiException(400, col.Label + ": giá trị không hợp lệ" + (col.Type == "json" ? " – " + ex.Message : ".")); }
        }

        static string Friendly(SqlException ex)
        {
            switch (ex.Number)
            {
                case 547: return "Không thực hiện được vì dòng này đang được dữ liệu khác sử dụng (hoặc giá trị ngoài phạm vi cho phép). Muốn ẩn khỏi bảng chọn: sửa dòng, bỏ tích \"Đang dùng\".";
                case 2627: case 2601: return "Mã đã tồn tại – không được trùng.";
                default: return null;
            }
        }

        /// <summary>Tên nhóm thông số (danh sách chọn ở tab Tên thông số). DB chưa cài SQL 42 => rỗng.</summary>
        static string[] ParamGroups()
        {
            try { return Sql.Query("SELECT Name FROM dbo.ParamGroup ORDER BY SortOrder, Name").Rows.Cast<DataRow>().Select(r => Convert.ToString(r[0])).ToArray(); }
            catch (SqlException) { return new string[0]; }
        }

        /// <summary>Mã các mẫu cấu hình máy (danh sách chọn ở tab Máy). DB chưa cài SQL 37 => rỗng.</summary>
        static string[] TemplateCodes()
        {
            try { return Sql.Query("SELECT Code FROM dbo.MachineTemplate ORDER BY Code").Rows.Cast<DataRow>().Select(r => Convert.ToString(r[0])).ToArray(); }
            catch (SqlException) { return new string[0]; }
        }

        static bool? _crewInst, _crewShiftFnInst;
        static bool IsCrewTable(string name) { return name == "Crew" || name == "Employee" || name == "CrewRoster"; }
        static bool CrewInstalled()
        {
            if (_crewInst == true) return true;
            try { _crewInst = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.Crew', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Employee', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.CrewRoster', N'U') IS NOT NULL THEN 1 ELSE 0 END")) == 1; }
            catch { _crewInst = false; }
            return _crewInst == true;
        }
        /// <summary>Đã cài 88_ToTheoOnline.sql phần hàm dbo.fn_ShiftOfTime (kèm fn_CrewOfShift / Crew) chưa.</summary>
        internal static bool CrewShiftFnInstalled()
        {
            if (_crewShiftFnInst == true) return true;
            try { _crewShiftFnInst = Convert.ToInt32(Sql.Scalar("SELECT CASE WHEN OBJECT_ID(N'dbo.fn_ShiftOfTime') IS NOT NULL AND OBJECT_ID(N'dbo.fn_CrewOfShift') IS NOT NULL AND OBJECT_ID(N'dbo.Crew', N'U') IS NOT NULL THEN 1 ELSE 0 END")) == 1; }
            catch { _crewShiftFnInst = false; }
            return _crewShiftFnInst == true;
        }
        internal static string CrewParam(Ctx c)
        {
            string v = c.Q("crew");
            return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        }
        static string[] CrewCodes()
        {
            try { return Sql.Query("SELECT Code FROM dbo.Crew WHERE Active = 1 ORDER BY SortOrder, Code").Rows.Cast<DataRow>().Select(r => Convert.ToString(r[0])).ToArray(); }
            catch (SqlException) { return new string[0]; }
        }
        static object CrewCurrent(Ctx c)
        {
            DateTime shiftDate;
            int shiftId;
            WorkCalendar.ShiftOf(DateTime.Now, out shiftDate, out shiftId);
            string shiftName = shiftId > 0 ? Convert.ToString(Sql.Scalar("SELECT Name FROM dbo.Shift WHERE ShiftId = @s", "@s", shiftId) ?? "") : "";
            if (!CrewInstalled())
                return Json.Obj("shiftDate", shiftDate.ToString("yyyy-MM-dd"), "shiftId", shiftId, "shiftName", shiftName,
                    "crewCode", null, "crewName", null, "crewSource", null, "leader", null, "online", new object[0], "nextSwitch", null);

            bool hasOnlineTbl = CrewOnlineJob.Installed();
            string crewCode = null, crewName = null, crewSource = null;
            if (shiftId > 0)
            {
                string qCrew = hasOnlineTbl
                    ? "SELECT fn.CrewCode, c.Name AS CrewName, fn.CrewSource FROM dbo.fn_CrewOfShift(@d, @s) fn LEFT JOIN dbo.Crew c ON c.Code = fn.CrewCode"
                    : "SELECT fn.CrewCode, c.Name AS CrewName FROM dbo.fn_CrewOfShift(@d, @s) fn LEFT JOIN dbo.Crew c ON c.Code = fn.CrewCode";
                var dt = Sql.Query(qCrew, "@d", shiftDate, "@s", shiftId);
                if (dt.Rows.Count > 0)
                {
                    crewCode = dt.Rows[0]["CrewCode"] == DBNull.Value ? null : Convert.ToString(dt.Rows[0]["CrewCode"]);
                    crewName = dt.Rows[0]["CrewName"] == DBNull.Value ? null : Convert.ToString(dt.Rows[0]["CrewName"]);
                    if (hasOnlineTbl)
                        crewSource = dt.Rows[0]["CrewSource"] == DBNull.Value ? null : Convert.ToString(dt.Rows[0]["CrewSource"]);
                }
            }

            string leader = null;
            if (!string.IsNullOrEmpty(crewCode))
            {
                var dtL = Sql.Query("SELECT FullName FROM dbo.Employee WHERE Active = 1 AND IsLeader = 1 AND CrewCode = @c ORDER BY EmpCode", "@c", crewCode);
                if (dtL.Rows.Count > 0)
                {
                    var names = new List<string>();
                    foreach (DataRow r in dtL.Rows)
                    {
                        string nm = r["FullName"] == DBNull.Value ? "" : Convert.ToString(r["FullName"]).Trim();
                        if (nm.Length > 0) names.Add(nm);
                    }
                    if (names.Count > 0) leader = string.Join(" / ", names.ToArray());
                }
            }

            var onlineList = new List<object>();
            if (hasOnlineTbl)
            {
                int mins = SysSettings.Int("crewOnlineMinutes");
                if (mins <= 0) mins = 15;
                var nowMap = CrewOnlineJob.CountOnlineByCrew(DateTime.Now.AddMinutes(-mins));
                var statMap = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
                if (shiftId > 0)
                {
                    var dtS = Sql.Query("SELECT CrewCode, PeakUsers, Samples FROM dbo.ShiftCrewOnline WHERE ShiftDate = @d AND ShiftId = @s",
                        "@d", shiftDate.Date, "@s", shiftId);
                    foreach (DataRow r in dtS.Rows)
                    {
                        string cc = Convert.ToString(r["CrewCode"]);
                        int pk = r["PeakUsers"] == DBNull.Value ? 0 : Convert.ToInt32(r["PeakUsers"]);
                        int sp = r["Samples"] == DBNull.Value ? 0 : Convert.ToInt32(r["Samples"]);
                        statMap[cc] = new[] { pk, sp };
                    }
                }
                var dtC = Sql.Query("SELECT Code, Name FROM dbo.Crew WHERE Active = 1 ORDER BY SortOrder, Code");
                foreach (DataRow r in dtC.Rows)
                {
                    string cc = Convert.ToString(r["Code"]);
                    string cn = r["Name"] == DBNull.Value ? cc : Convert.ToString(r["Name"]);
                    int nowCnt = nowMap.ContainsKey(cc) ? nowMap[cc] : 0;
                    int[] st = statMap.ContainsKey(cc) ? statMap[cc] : null;
                    onlineList.Add(Json.Obj("crewCode", cc, "crewName", cn, "now", nowCnt,
                        "peak", st != null ? st[0] : 0, "samples", st != null ? st[1] : 0));
                }
            }

            string nextSwitch = null;
            object nextFuture = Sql.Scalar("SELECT TOP (1) FromDate FROM dbo.CrewRoster WHERE FromDate > @d ORDER BY FromDate ASC", "@d", shiftDate);
            if (nextFuture is DateTime)
            {
                nextSwitch = ((DateTime)nextFuture).ToString("yyyy-MM-dd");
            }
            else
            {
                object lastFromObj = Sql.Scalar("SELECT TOP (1) FromDate FROM dbo.CrewRoster WHERE FromDate <= @d ORDER BY FromDate DESC", "@d", shiftDate);
                int n = SysSettings.Int("crewRotateDays");
                if (lastFromObj is DateTime && n > 0)
                {
                    DateTime lastFrom = ((DateTime)lastFromObj).Date;
                    int flips = (int)(shiftDate.Date - lastFrom).TotalDays / n;
                    nextSwitch = lastFrom.AddDays(n * (flips + 1)).ToString("yyyy-MM-dd");
                }
            }

            return Json.Obj("shiftDate", shiftDate.ToString("yyyy-MM-dd"), "shiftId", shiftId, "shiftName", shiftName,
                "crewCode", crewCode, "crewName", crewName, "crewSource", crewSource, "leader", leader,
                "online", onlineList.ToArray(), "nextSwitch", nextSwitch);
        }

        /// <summary>Kiểm tra Tags trong cấu hình: tên không trống / không trùng, địa chỉ PMC không trùng (cùng vùng, địa chỉ, bit).</summary>
        static void CheckTags(string json)
        {
            var cfg = MiniJson.Parse(json) as Dictionary<string, object>;
            if (cfg == null) throw new ApiException(400, "Cấu hình phải là một đối tượng JSON { … }.");
            object to; if (!cfg.TryGetValue("Tags", out to) || to == null) return;
            var tags = to as List<object>;
            if (tags == null) throw new ApiException(400, "Tags phải là danh sách [ … ].");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var addr = new Dictionary<string, string>();
            var errs = new List<string>();
            for (int i = 0; i < tags.Count; i++)
            {
                var t = tags[i] as Dictionary<string, object>;
                if (t == null) { errs.Add("tag thứ " + (i + 1) + " không hợp lệ"); continue; }
                Func<string, string> s = k => { object o; return t.TryGetValue(k, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture).Trim() : ""; };
                string name = s("Name");
                if (name == "") { errs.Add("tag thứ " + (i + 1) + " chưa có tên"); continue; }
                if (!names.Add(name)) errs.Add("trùng tên " + name);
                if (s("Code") != "")                                   // Sumitomo: ánh xạ theo mã cột (C300, T300…)
                {
                    string k = "mã " + s("Code").ToUpperInvariant();
                    string other; if (addr.TryGetValue(k, out other)) errs.Add(name + " trùng " + k + " với " + other); else addr[k] = name;
                }
                else if (s("Address") != "" && (s("Source") == "" || s("Source").Equals("Pmc", StringComparison.OrdinalIgnoreCase)))
                {
                    string k = (s("Area") == "" ? "D" : s("Area").ToUpperInvariant()) + s("Address") + (s("Bit") == "" || s("Bit") == "-1" ? "" : "." + s("Bit"));
                    string other; if (addr.TryGetValue(k, out other)) errs.Add(name + " trùng địa chỉ " + k + " với " + other); else addr[k] = name;
                }
            }
            if (errs.Count > 0) throw new ApiException(400, "Tags: " + string.Join("; ", errs.Take(6)) + (errs.Count > 6 ? " … (" + errs.Count + " lỗi)" : "") + ".");
        }

        // ================================================================== kiểm tra logic danh mục
        /// <summary>Kiểm tra logic từng danh mục (sau khi đã đổi kiểu). key = null khi thêm mới.</summary>
        static void Validate(Table t, Dictionary<string, object> v, string key)
        {
            int? id = string.IsNullOrEmpty(key) || !t.Identity ? (int?)null : Ctx.ParseInt(key, t.Key);
            Func<string, object> g = n => { object o; return v.TryGetValue(n, out o) ? o : null; };
            switch (t.Name)
            {
                case "Machine":
                {
                    string ip = Convert.ToString(g("IpAddress") ?? "").Trim(), tc = Convert.ToString(g("TemplateCode") ?? "");
                    bool en = g("Enabled") is bool && (bool)g("Enabled");
                    string proto = tc == "" ? "" : Convert.ToString(Sql.Scalar("SELECT Protocol FROM dbo.MachineTemplate WHERE Code = @c", "@c", tc) ?? "");
                    if (en && tc == "") throw new ApiException(400, "Chọn Mẫu cấu hình trước khi bật thu thập (máy không có mẫu = không đọc dữ liệu).");
                    if (ip != "")
                    {
                        System.Net.IPAddress a;
                        var p = ip.Split('.');
                        if (p.Length != 4 || !System.Net.IPAddress.TryParse(ip, out a)) throw new ApiException(400, "Địa chỉ IP không hợp lệ: " + ip + " (dạng 192.168.10.11).");
                    }
                    if (en && (proto == "Focas" || proto == "ModbusIO" || proto == "SumitomoIII") && ip == "") throw new ApiException(400, "Mẫu " + tc + " dùng giao thức " + proto + " – máy phải có địa chỉ IP trước khi bật thu thập.");
                    if (en && ip != "")
                    {
                        object o = Sql.Scalar("SELECT TOP (1) Code FROM dbo.Machine WHERE Enabled = 1 AND LTRIM(RTRIM(IpAddress)) = @ip AND (@id IS NULL OR MachineId <> @id)", "@ip", ip, "@id", (object)id);
                        if (o != null && !(o is DBNull)) throw new ApiException(409, "IP " + ip + " đang dùng cho máy " + o + " (đang bật thu thập) – 2 máy không thể cùng 1 IP.");
                    }
                    if (id.HasValue && !en)
                    { /* tắt thu thập: cho phép, khuôn vẫn giữ trạng thái lắp */ }
                    object sd = g("ScrewDiameter");
                    if (sd != null && (Convert.ToDouble(sd) < 10 || Convert.ToDouble(sd) > 200)) throw new ApiException(400, "Đường kính trục vít phải từ 10 đến 200 mm.");
                    break;
                }
                case "MachineTemplate":
                {
                    string code = Convert.ToString(g("Code") ?? "").Trim();
                    if (code != "" && !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9_.-]{1,30}$")) throw new ApiException(400, "Mã mẫu chỉ gồm chữ / số không dấu, gạch nối, tối đa 30 ký tự.");
                    var cfg = MiniJson.Parse(Convert.ToString(g("ConfigJson"))) as Dictionary<string, object>;
                    if (cfg == null) throw new ApiException(400, "Cấu hình phải là một đối tượng JSON { … }.");
                    if (cfg.ContainsKey("ScrewDiameter")) throw new ApiException(400, "Không ghi ScrewDiameter trong mẫu – nhập ở cột Đường kính trục vít của từng máy.");
                    CheckTags(Convert.ToString(g("ConfigJson")));
                    break;
                }
                case "Mold":
                {
                    bool active = g("Active") is bool && (bool)g("Active");
                    if (id.HasValue && !active)
                    {
                        object o = Sql.Scalar("SELECT TOP (1) m.Code FROM dbo.vw_MoldInterval i JOIN dbo.Machine m ON m.MachineId = i.MachineId " +
                                              "WHERE i.MoldId = @k AND i.EndTime IS NULL AND i.StartTime <= SYSDATETIME()", "@k", id.Value);
                        if (o != null && !(o is DBNull)) throw new ApiException(409, "Khuôn đang lắp trên máy " + o + " – ghi \"Tháo khuôn\" (trang Thay khuôn) trước khi ngừng sử dụng.");
                    }
                    break;
                }
                case "Shift":
                {
                    TimeSpan st = (TimeSpan)g("StartTime"), en = (TimeSpan)g("EndTime");
                    if (st == en) throw new ApiException(400, "Giờ bắt đầu và kết thúc ca không được trùng nhau.");
                    bool[] me = Mask(st, en);
                    bool active = g("Active") is bool && (bool)g("Active");
                    if (active)
                        foreach (DataRow r in Sql.Query("SELECT Name, StartTime, EndTime FROM dbo.Shift WHERE Active = 1 AND (@id IS NULL OR ShiftId <> @id)", "@id", (object)id).Rows)
                            if (Overlap(me, Mask((TimeSpan)r[1], (TimeSpan)r[2])))
                                throw new ApiException(409, "Trùng giờ với " + r[0] + " (" + Hm((TimeSpan)r[1]) + "–" + Hm((TimeSpan)r[2]) + "). Các ca đang dùng không được chồng giờ nhau.");
                    if (id.HasValue)
                        foreach (DataRow r in Sql.Query("SELECT ISNULL(Name, N'Giờ nghỉ'), StartTime, EndTime FROM dbo.ShiftBreak WHERE ShiftId = @id", "@id", id.Value).Rows)
                            if (!Inside(Mask((TimeSpan)r[1], (TimeSpan)r[2]), me))
                                throw new ApiException(409, r[0] + " (" + Hm((TimeSpan)r[1]) + "–" + Hm((TimeSpan)r[2]) + ") sẽ nằm ngoài giờ ca mới – sửa giờ nghỉ trước.");
                    break;
                }
                case "ShiftBreak":
                {
                    int sid = Convert.ToInt32(g("ShiftId"));
                    TimeSpan st = (TimeSpan)g("StartTime"), en = (TimeSpan)g("EndTime");
                    if (st == en) throw new ApiException(400, "Giờ bắt đầu và kết thúc giờ nghỉ không được trùng nhau.");
                    var s = Sql.Query("SELECT Name, StartTime, EndTime FROM dbo.Shift WHERE ShiftId = @s", "@s", sid);
                    if (s.Rows.Count == 0) throw new ApiException(400, "Không có ca với mã " + sid + " (xem cột ID ở tab Ca).");
                    bool[] mb = Mask(st, en);
                    if (!Inside(mb, Mask((TimeSpan)s.Rows[0][1], (TimeSpan)s.Rows[0][2])))
                        throw new ApiException(400, "Giờ nghỉ phải nằm trong giờ của " + s.Rows[0][0] + " (" + Hm((TimeSpan)s.Rows[0][1]) + "–" + Hm((TimeSpan)s.Rows[0][2]) + ").");
                    foreach (DataRow r in Sql.Query("SELECT ISNULL(Name, N'giờ nghỉ khác'), StartTime, EndTime FROM dbo.ShiftBreak WHERE ShiftId = @s AND (@id IS NULL OR Id <> @id)", "@s", sid, "@id", (object)id).Rows)
                        if (Overlap(mb, Mask((TimeSpan)r[1], (TimeSpan)r[2])))
                            throw new ApiException(409, "Trùng với " + r[0] + " (" + Hm((TimeSpan)r[1]) + "–" + Hm((TimeSpan)r[2]) + ") của cùng ca.");
                    break;
                }
                case "WorkCalendar":
                {
                    DateTime wd = ((DateTime)g("WorkDate")).Date;
                    if (wd.Year < 2020 || wd.Year > 2100) throw new ApiException(400, "Ngày phải trong khoảng 2020 – 2100.");
                    object so = g("ShiftId");
                    int? sid = so == null ? (int?)null : Convert.ToInt32(so);
                    if (sid.HasValue && Sql.Scalar("SELECT 1 FROM dbo.Shift WHERE ShiftId = @s", "@s", sid.Value) == null)
                        throw new ApiException(400, "Không có ca với mã " + sid.Value + " (xem cột ID ở tab Ca, hoặc để trống = cả ngày).");
                    object dup = Sql.Scalar(
                        "SELECT TOP (1) Id FROM dbo.WorkCalendar WHERE WorkDate = @d AND ((@s IS NULL AND ShiftId IS NULL) OR ShiftId = @s) AND (@id IS NULL OR Id <> @id)",
                        "@d", wd, "@s", (object)sid, "@id", (object)id);
                    if (dup != null && !(dup is DBNull))
                        throw new DupException("Đã có lịch cho ngày " + wd.ToString("dd/MM/yyyy") + (sid.HasValue ? " ca " + sid.Value : " (cả ngày)") + ".");
                    break;
                }
                case "Crew":
                {
                    string code = Convert.ToString(g("Code") ?? "").Trim();
                    if (code != "" && !System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9_.-]{1,10}$"))
                        throw new ApiException(400, "Mã tổ chỉ gồm chữ / số không dấu, tối đa 10 ký tự.");
                    break;
                }
                case "Employee":
                {
                    string emp = Convert.ToString(g("EmpCode") ?? "").Trim();
                    if (emp.Length > 20) throw new ApiException(400, "Mã NV tối đa 20 ký tự.");
                    string un = Convert.ToString(g("UserName") ?? "").Trim();
                    if (un != "")
                    {
                        string k = key ?? emp;
                        object dup = Sql.Scalar("SELECT TOP (1) EmpCode FROM dbo.Employee WHERE UserName = @u AND EmpCode <> @k", "@u", un, "@k", k);
                        if (dup != null && !(dup is DBNull))
                            throw new ApiException(409, "Tài khoản MES " + un + " đã gán cho nhân viên " + dup + ".");
                    }
                    break;
                }
                case "CrewRoster":
                {
                    DateTime fd = ((DateTime)g("FromDate")).Date;
                    if (fd.Year < 2020 || fd.Year > 2100) throw new ApiException(400, "Từ ngày phải trong khoảng 2020 – 2100.");
                    string dc = Convert.ToString(g("DayCrew") ?? "").Trim();
                    string nc = Convert.ToString(g("NightCrew") ?? "").Trim();
                    if (dc == nc) throw new ApiException(400, "Tổ ca ngày và Tổ ca đêm phải khác nhau.");
                    object dup = Sql.Scalar("SELECT TOP (1) Id FROM dbo.CrewRoster WHERE FromDate = @d AND (@id IS NULL OR Id <> @id)", "@d", fd, "@id", (object)id);
                    if (dup != null && !(dup is DBNull))
                        throw new DupException("Đã có lịch chuyển ca từ ngày " + fd.ToString("dd/MM/yyyy") + ".");
                    break;
                }
            }
        }
        static string Hm(TimeSpan t) { return t.Hours.ToString("00") + ":" + t.Minutes.ToString("00"); }
        /// <summary>Các phút trong ngày [st, en) thuộc khoảng (qua nửa đêm nếu en &lt;= st).</summary>
        static bool[] Mask(TimeSpan st, TimeSpan en)
        {
            var m = new bool[1440];
            int a = (int)st.TotalMinutes % 1440, b = (int)en.TotalMinutes % 1440;
            for (int i = a; i != b; i = (i + 1) % 1440) m[i] = true;
            return m;
        }
        static bool Overlap(bool[] x, bool[] y) { for (int i = 0; i < 1440; i++) if (x[i] && y[i]) return true; return false; }
        static bool Inside(bool[] x, bool[] y) { for (int i = 0; i < 1440; i++) if (x[i] && !y[i]) return false; return true; }

        /// <summary>
        /// Khuôn quản lý theo Model + Item + Số #: cùng Model + Item = cùng mặt hàng, số # phân biệt khuôn.
        /// Mã khuôn để trống thì tự tạo "Model-Item#Số"; không cho trùng bộ (Model, Item, Số #).
        /// </summary>
        static void PrepareMold(Dictionary<string, object> vals, string key)
        {
            Func<string, string> get = n => { object v; return vals.TryGetValue(n, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : ""; };
            string model = get("Model"), item = get("Item"), no = get("MoldNo").TrimStart('#').Trim();
            vals["MoldNo"] = no;
            if (model == "" || item == "" || no == "") return;                 // Convert1 báo thiếu
            if (get("Code") == "") vals["Code"] = model + "-" + item + "#" + no;
            if (get("Code").Length > 100) throw new ApiException(400, "Mã khuôn tối đa 100 ký tự.");
            {                                                                  // mã tài sản (tem QR): viết HOA, không trùng khuôn khác; để trống = dùng mã khuôn (28/11/2026)
                string asset = get("AssetCode") == "" ? get("Code").ToUpperInvariant() : QrApi.NormalizeAsset(get("AssetCode"));
                vals["AssetCode"] = asset;
                if (asset != "")
                {
                    object used = Sql.Scalar("SELECT TOP (1) Code FROM dbo.Mold WHERE AssetCode = @a AND (@k IS NULL OR MoldId <> @k)",
                                             "@a", asset, "@k", string.IsNullOrEmpty(key) ? null : (object)Ctx.ParseInt(key, "MoldId"));
                    if (used != null && !(used is DBNull)) throw new ApiException(409, "Mã tài sản " + asset + " đã gán cho khuôn " + used + ".");
                }
            }
            string nm = System.Text.RegularExpressions.Regex.Replace(model.ToUpperInvariant(), @"[\s_\-]+", "");
            string ni = System.Text.RegularExpressions.Regex.Replace(item.ToUpperInvariant(), @"[\s_\-]+", "");
            object dup = Sql.Scalar(
                "SELECT TOP (1) Code FROM dbo.Mold " +
                "WHERE REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Model,N'')))),N'_',N''),N'-',N''),N' ',N'') = @a " +
                "  AND REPLACE(REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(Item,N'')))),N'_',N''),N'-',N''),N' ',N'') = @b " +
                "  AND UPPER(LTRIM(RTRIM(REPLACE(ISNULL(MoldNo,N''),N'#',N'')))) = UPPER(@c) AND (@k IS NULL OR MoldId <> @k)",
                "@a", nm, "@b", ni, "@c", no, "@k", string.IsNullOrEmpty(key) ? null : (object)Ctx.ParseInt(key, "MoldId"));
            if (dup != null && !(dup is DBNull))
                throw new DupException("Đã có khuôn " + model + " / " + item + " #" + no + " (mã " + dup + ").");
        }

        class DupException : ApiException { public DupException(string m) : base(409, m) { } }

        /// <summary>
        /// Thêm nhiều dòng (từ file Excel/CSV hoặc dán từ Excel). Chỉ THÊM MỚI:
        /// dòng trùng mã với dòng đã có (hoặc trùng dòng trước đó trong file) bị bỏ qua – không thêm, không sửa.
        /// Mỗi dòng xử lý riêng; dòng lỗi không làm hỏng các dòng khác.
        /// </summary>
        static object CatalogImport(Ctx c)
        {
            var t = TableOf(c);
            if (IsCrewTable(t.Name) && !CrewInstalled())
                throw new ApiException(400, "Chưa cài Database\\87_ToKip.sql.");
            object rowsObj;
            var rows = c.Body.TryGetValue("rows", out rowsObj) ? rowsObj as List<object> : null;
            if (rows == null || rows.Count == 0) throw new ApiException(400, "Không có dòng dữ liệu nào.");
            if (rows.Count > 2000) throw new ApiException(400, "Tối đa 2.000 dòng mỗi lần.");
            var cols = ActiveCols(t).Where(x => !(t.Identity && x.Name == t.Key)).ToList();
            var added = new List<object>(); var skipped = new List<object>(); var errors = new List<object>();
            for (int i = 0; i < rows.Count; i++)
            {
                var src = rows[i] as Dictionary<string, object>;
                int line = i + 1;
                object lineObj; if (src != null && src.TryGetValue("__line", out lineObj)) int.TryParse(Convert.ToString(lineObj), out line);
                string label = "";
                try
                {
                    if (src == null) throw new ApiException(400, "Dòng không hợp lệ.");
                    label = string.Join(" / ", (t.Unique ?? new[] { cols[0].Name }).Select(u => { object o; return src.TryGetValue(u, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; }));
                    if (t.Name == "Mold" && label.Trim() == "") { object mo, it, no; src.TryGetValue("Model", out mo); src.TryGetValue("Item", out it); src.TryGetValue("MoldNo", out no); label = mo + " / " + it + " #" + no; }
                    var vals = new Dictionary<string, object>(src, StringComparer.OrdinalIgnoreCase);
                    if (t.Name == "Mold") PrepareMold(vals, null);
                    var args = new List<object>(); var conv = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    foreach (var col in cols)
                    {
                        object v; vals.TryGetValue(col.Name, out v);
                        object cv = Convert1(col, v);
                        conv[col.Name] = cv; args.Add("@" + col.Name); args.Add(cv);
                    }
                    label = string.Join(" / ", (t.Unique ?? new[] { cols[0].Name }).Select(u => Convert.ToString(conv.ContainsKey(u) ? conv[u] : "", CultureInfo.InvariantCulture)));
                    bool dupFound = false;
                    if (t.Unique != null && t.Unique.All(u => conv.ContainsKey(u) && conv[u] != null))
                    {
                        var ua = new List<object>();
                        for (int k = 0; k < t.Unique.Length; k++) { ua.Add("@u" + k); ua.Add(conv[t.Unique[k]]); }
                        object n = Sql.Scalar("SELECT COUNT(*) FROM dbo." + t.Name + " WHERE " +
                                              string.Join(" AND ", t.Unique.Select((u, k) => u + " = @u" + k)), ua.ToArray());
                        if (Convert.ToInt32(n) > 0) throw new DupException("Đã có " + label + " – bỏ qua.");
                    }
                    if (!dupFound) Validate(t, conv, null);
                    try
                    {
                        bool aud = HasAudit(t);
                        bool updOnly = !aud && (t.Name == "WorkCalendar" || t.Name == "CrewRoster");
                        if (aud || updOnly) { args.Add("@__who"); args.Add(c.Session.UserName); }
                        Sql.Exec("INSERT dbo." + t.Name + " (" + string.Join(", ", cols.Select(x => x.Name)) + (aud ? ", CreatedBy, CreatedAt" : updOnly ? ", UpdatedBy, UpdatedAt" : "") + ") VALUES (" + string.Join(", ", cols.Select(x => "@" + x.Name)) + (aud || updOnly ? ", @__who, SYSDATETIME()" : "") + ")", args.ToArray());
                    }
                    catch (SqlException ex)
                    {
                        if (ex.Number == 2627 || ex.Number == 2601) throw new DupException("Trùng mã đã có – bỏ qua.");
                        string f = Friendly(ex);
                        throw new ApiException(400, f ?? ex.Message);
                    }
                    added.Add(Json.Obj("line", line, "label", label));
                }
                catch (DupException ex) { skipped.Add(Json.Obj("line", line, "label", label, "message", ex.Message)); }
                catch (ApiException ex) { errors.Add(Json.Obj("line", line, "label", label, "message", ex.Message)); }
                catch (Exception ex) { errors.Add(Json.Obj("line", line, "label", label, "message", ex.Message)); }
            }
            if (added.Count > 0 && (t.Name == "WorkCalendar" || t.Name == "Shift" || t.Name == "ShiftBreak"))
            {
                WorkCalendar.Invalidate();
                if (t.Name == "WorkCalendar")
                    AnalysisApi.RecalcOee(DateTime.Today.AddDays(-(SysSettings.Int("holidayRecalcDays") - 1)), DateTime.Today);
            }
            c.Audit("Nhập danh mục từ file", t.Title + ": thêm " + added.Count + ", bỏ qua trùng " + skipped.Count + ", lỗi " + errors.Count);
            return Json.Obj("added", added, "skipped", skipped, "errors", errors);
        }

        static object CatalogSave(Ctx c)
        {
            var t = TableOf(c);
            if (t.Name == "WorkCalendar" && !WorkCalendar.Installed())
                throw new ApiException(400, "Chưa cài Database\\53_LichSanXuat_OeeChuNhat.sql.");
            if (IsCrewTable(t.Name) && !CrewInstalled())
                throw new ApiException(400, "Chưa cài Database\\87_ToKip.sql.");
            object valsObj;
            var vals = c.Body.TryGetValue("values", out valsObj) ? valsObj as Dictionary<string, object> : null;
            if (vals == null) throw new ApiException(400, "Thiếu dữ liệu.");
            string key = c.S("key");                   // null/"" = thêm mới
            bool isNew = string.IsNullOrEmpty(key);
            if (!isNew) Access.RequireEdit("catalog", c, "Tài khoản chỉ có quyền Nhập mới, không được sửa mục đã có trong Danh mục.");

            if (t.Name == "Mold") PrepareMold(vals, key);
            var cols = ActiveCols(t).Where(x => t.Identity || isNew || x.Name != t.Key).ToList();     // không đổi mã của dòng đã có
            var args = new List<object>(); var conv = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var col in cols)
            {
                object v; vals.TryGetValue(col.Name, out v);
                object cv = Convert1(col, v);
                conv[col.Name] = cv; args.Add("@" + col.Name); args.Add(cv);
            }
            Validate(t, conv, isNew ? null : key);
            bool? oldStopPlanned = null;
            DateTime? oldWorkDate = null;
            object oldCav = null, oldStd = null;
            if (!isNew && t.Name == "Mold")       // 03/12/2026 (D3.3): đổi Cavity / StdCycleSec → tính lại OEE + Shot theo giờ (nền)
            {
                var om = Sql.Query("SELECT Cavity, StdCycleSec FROM dbo.Mold WHERE MoldId = @k", "@k", Ctx.ParseInt(key, "MoldId"));
                if (om.Rows.Count == 1) { oldCav = om.Rows[0][0]; oldStd = om.Rows[0][1]; }
            }
            if (!isNew && t.Name == "StopReason")
            {
                object op = Sql.Scalar("SELECT IsPlanned FROM dbo.StopReason WHERE Code = @k", "@k", key);
                if (op != null && !(op is DBNull)) oldStopPlanned = Convert.ToBoolean(op);
            }
            if (!isNew && t.Name == "WorkCalendar")
            {
                object ow = Sql.Scalar("SELECT WorkDate FROM dbo.WorkCalendar WHERE Id = @k", "@k", Ctx.ParseInt(key, "Id"));
                if (ow is DateTime) oldWorkDate = ((DateTime)ow).Date;
            }
            try
            {
                bool aud = HasAudit(t);
                bool updOnly = !aud && (t.Name == "WorkCalendar" || t.Name == "CrewRoster");
                if (aud || updOnly) { args.Add("@__who"); args.Add(c.Session.UserName); }
                if (isNew)
                    Sql.Exec("INSERT dbo." + t.Name + " (" + string.Join(", ", cols.Select(x => x.Name)) + (aud ? ", CreatedBy, CreatedAt" : updOnly ? ", UpdatedBy, UpdatedAt" : "") + ") VALUES (" + string.Join(", ", cols.Select(x => "@" + x.Name)) + (aud || updOnly ? ", @__who, SYSDATETIME()" : "") + ")", args.ToArray());
                else
                {
                    args.Add("@__key"); args.Add(t.Identity ? (object)Ctx.ParseInt(key, t.Key) : key);
                    int n = Sql.Exec("UPDATE dbo." + t.Name + " SET " + string.Join(", ", cols.Select(x => x.Name + " = @" + x.Name)) + (aud || updOnly ? ", UpdatedBy = @__who, UpdatedAt = SYSDATETIME()" : "") + " WHERE " + t.Key + " = @__key", args.ToArray());
                    if (n == 0) throw new ApiException(404, "Không tìm thấy dòng cần sửa.");
                }
            }
            catch (SqlException ex)
            {
                string f = Friendly(ex);
                if (f != null) throw new ApiException(409, f);
                throw;
            }
            if (oldCav != null)
            {
                decimal nc = conv.ContainsKey("Cavity") && conv["Cavity"] != null && !(conv["Cavity"] is DBNull) ? Convert.ToDecimal(conv["Cavity"]) : -1m;
                decimal ns = conv.ContainsKey("StdCycleSec") && conv["StdCycleSec"] != null && !(conv["StdCycleSec"] is DBNull) ? Convert.ToDecimal(conv["StdCycleSec"]) : -1m;
                // 19/12/2026: đổi chu kỳ chuẩn chỉ hiệu lực từ lúc đổi (trigger ghi MoldStdCycleHist), không tính lại ngày cũ
                if (nc >= 0 && nc != Convert.ToDecimal(oldCav)) AnalysisApi.RecalcAfterMoldSpec(Ctx.ParseInt(key, "MoldId"));
                if (ns >= 0 && ns != Convert.ToDecimal(oldStd)) { AnalysisApi.InvalidateCyclesCache(); AnalysisApi.RecalcOee(DateTime.Today.AddDays(-1), DateTime.Today); }
            }
            if (oldStopPlanned.HasValue && conv.ContainsKey("IsPlanned") && conv["IsPlanned"] is bool && (bool)conv["IsPlanned"] != oldStopPlanned.Value)
            {
                var sp = Sql.Query(
                    "SELECT MIN(x.StartTime) AS MinStart, MAX(x.EndTime) AS MaxEnd " +
                    "FROM (SELECT e.ReasonCode, e.StartTime, ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime " +
                    "  FROM dbo.StatusEvent e WHERE e.StartTime >= DATEADD(day, -93, SYSDATETIME())) x " +
                    "WHERE x.ReasonCode = @k", "@k", key);
                if (sp.Rows.Count == 1 && sp.Rows[0]["MinStart"] is DateTime)
                    AnalysisApi.RecalcOee(((DateTime)sp.Rows[0]["MinStart"]).AddDays(-1), sp.Rows[0]["MaxEnd"] is DateTime ? (DateTime)sp.Rows[0]["MaxEnd"] : DateTime.Now);
            }
            if (t.Name == "Shift" || t.Name == "ShiftBreak") WorkCalendar.Invalidate();
            if (t.Name == "WorkCalendar")
            {
                WorkCalendar.Invalidate();
                DateTime nd = ((DateTime)conv["WorkDate"]).Date;
                DateTime f = oldWorkDate.HasValue && oldWorkDate.Value < nd ? oldWorkDate.Value : nd;
                DateTime e = oldWorkDate.HasValue && oldWorkDate.Value > nd ? oldWorkDate.Value : nd;
                if (f <= DateTime.Today) AnalysisApi.RecalcOee(f.AddDays(-1), e.AddDays(1));
            }
            object label; vals.TryGetValue(t.Cols[0].Name, out label);
            c.Audit("Sửa danh mục", t.Title + (isNew ? " + " : " ~ ") + Convert.ToString(label));
            return null;
        }

        static object CatalogDelete(Ctx c)
        {
            var t = TableOf(c);
            if (IsCrewTable(t.Name) && !CrewInstalled())
                throw new ApiException(400, "Chưa cài Database\\87_ToKip.sql.");
            string key = c.Route["key"];
            DateTime? delWorkDate = null;
            if (t.Name == "WorkCalendar")
            {
                object ow = Sql.Scalar("SELECT WorkDate FROM dbo.WorkCalendar WHERE Id = @k", "@k", Ctx.ParseInt(key, "Id"));
                if (ow is DateTime) delWorkDate = ((DateTime)ow).Date;
            }
            try
            {
                int n = Sql.Exec("DELETE FROM dbo." + t.Name + " WHERE " + t.Key + " = @k", "@k", t.Identity ? (object)Ctx.ParseInt(key, t.Key) : key);
                if (n == 0) throw new ApiException(404, "Không tìm thấy dòng cần xóa.");
            }
            catch (SqlException ex)
            {
                string f = Friendly(ex);
                if (f != null) throw new ApiException(409, f + (t.Name == "Machine" ? " Muốn ngừng một máy, hãy bỏ dấu 'Bật thu thập'." : ""));
                throw;
            }
            if (t.Name == "Shift" || t.Name == "ShiftBreak") WorkCalendar.Invalidate();
            if (t.Name == "WorkCalendar")
            {
                WorkCalendar.Invalidate();
                if (delWorkDate.HasValue && delWorkDate.Value <= DateTime.Today)
                    AnalysisApi.RecalcOee(delWorkDate.Value.AddDays(-1), delWorkDate.Value.AddDays(1));
            }
            c.Audit("Sửa danh mục", t.Title + " − " + key);
            return null;
        }
    }
}

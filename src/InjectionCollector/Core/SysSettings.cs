using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace InjectionCollector.Core
{
    /// <summary>Một tuỳ chọn cài đặt hệ thống (hiện trên trang Hệ thống → Cài đặt hệ thống).</summary>
    public class SettingDef
    {
        public string Key, Group, Label, Unit, Hint, Type = "num";   // num / int / bool / text
        public double Def, Min, Max;
        public string DefText;
        public bool Ui;            // trình duyệt cần (ngưỡng màu, IP server…) – gửi cho mọi người đã đăng nhập
        public string Applies;     // nơi dùng: "Collector" / "Web" / "SQL" (để ghi chú thời gian có hiệu lực)
    }

    /// <summary>
    /// Cài đặt hệ thống (26/11/2026 – anh Sơn: mọi tuỳ chọn để Quản trị cài trên giao diện, không sửa code).
    /// Lưu: dbo.WebSetting dòng 'System' = JSON {khoá: giá trị}; khoá chưa lưu = giá trị mặc định ở Defs.
    /// THÊM TUỲ CHỌN MỚI: thêm 1 dòng vào Defs rồi đọc bằng SysSettings.Num/Int/Bool/Text("khoá") – trang web tự hiện ô nhập.
    /// File này dùng chung cho MesWeb và InjectionCollector (MesWeb.csproj liên kết tới đây). Đọc lại DB tối đa mỗi 60 giây.
    /// </summary>
    public static class SysSettings
    {
        static SettingDef N(string g, string key, string label, double def, double min, double max, string unit, string hint = null, bool ui = false, string applies = "Web")
        { return new SettingDef { Group = g, Key = key, Label = label, Def = def, Min = min, Max = max, Unit = unit, Hint = hint, Ui = ui, Applies = applies, Type = "num" }; }
        static SettingDef I(string g, string key, string label, int def, int min, int max, string unit, string hint = null, bool ui = false, string applies = "Web")
        { var d = N(g, key, label, def, min, max, unit, hint, ui, applies); d.Type = "int"; return d; }
        static SettingDef B(string g, string key, string label, bool def, string hint = null, bool ui = false, string applies = "Web")
        { return new SettingDef { Group = g, Key = key, Label = label, Def = def ? 1 : 0, Min = 0, Max = 1, Hint = hint, Ui = ui, Applies = applies, Type = "bool" }; }
        static SettingDef T(string g, string key, string label, string def, string hint = null, bool ui = false, string applies = "Web")
        { return new SettingDef { Group = g, Key = key, Label = label, DefText = def, Hint = hint, Ui = ui, Applies = applies, Type = "text" }; }

        const string GCol = "Thu thập dữ liệu máy", GKeep = "Lưu trữ dữ liệu", GThr = "Ngưỡng & chỉ tiêu sản xuất",
                     GComm = "Ngưỡng màu – Giám sát truyền thông & máy chủ", GSec = "Đăng nhập & bảo mật", GGen = "Chung";

        public static readonly SettingDef[] Defs =
        {
            // ---- Collector (MachineRunner / CollectorHost) – có hiệu lực trong ~1 phút
            N(GCol, "runWindowFactor", "Cửa sổ Chạy = hệ số × chu kỳ chuẩn", 2, 1, 10, "× chu kỳ", "Không ra shot quá khoảng này → Dừng.", false, "Collector"),
            I(GCol, "runWindowMinSec", "Cửa sổ Chạy tối thiểu", 30, 5, 600, "giây", null, false, "Collector"),
            I(GCol, "runWindowNoStdSec", "Cửa sổ Chạy khi khuôn chưa có chu kỳ chuẩn", 120, 10, 1800, "giây", null, false, "Collector"),
            N(GCol, "doorMaxCycles", "Mở cửa lấy hàng tối đa vẫn tính Chạy (khuôn có chu kỳ chuẩn)", 1, 0.5, 10, "× chu kỳ", "Mở lâu hơn → cả lần mở cửa tính Dừng \"MỞ CỬA\".", false, "Collector"),
            I(GCol, "doorNoStdSec", "Mở cửa lấy hàng tối đa (khuôn chưa có chu kỳ chuẩn)", 60, 10, 1800, "giây", null, false, "Collector"),
            I(GCol, "doorLikeCount", "Tự nhận máy mở cửa lấy hàng: số lần EMERGENCY rồi ra shot", 5, 1, 200, "lần", null, false, "Collector"),
            N(GCol, "doorLikeHours", "… trong khoảng", 2, 0.5, 24, "giờ", null, false, "Collector"),
            I(GCol, "maxShotJump", "Bộ đếm nhảy quá số này coi là đặt lại (trừ khi bù được)", 500, 10, 100000, "shot", null, false, "Collector"),
            I(GCol, "recoverMaxShots", "Bù shot sau mất kết nối tối đa", 20000, 0, 1000000, "shot", "0 = không bù.", false, "Collector"),
            N(GCol, "recoverMinCycleFactor", "Chu kỳ ngắn nhất khi bù shot = hệ số × chu kỳ chuẩn", 0.8, 0.1, 1, "× chu kỳ", null, false, "Collector"),
            I(GCol, "offlineOnStopSec", "Dịch vụ ngừng quá thời gian này → ghi khoảng đó là Mất kết nối", 120, 30, 3600, "giây", null, false, "Collector"),
            I(GCol, "oeeIntervalMin", "Chu kỳ tính OEE", 5, 1, 60, "phút", null, false, "Collector"),

            // ---- Lưu trữ (usp_PurgeOldData chạy 02:00; ảnh / giám sát / log do MesWeb – Collector tự dọn)
            I(GKeep, "keepShotDays", "Giữ dữ liệu shot", 730, 30, 3650, "ngày", null, false, "SQL"),
            I(GKeep, "keepSampleDays", "Giữ mẫu thông số mỗi phút", 180, 7, 3650, "ngày", null, false, "SQL"),
            I(GKeep, "keepEventDays", "Giữ trạng thái máy, cảnh báo, nhật ký thao tác", 730, 30, 3650, "ngày", null, false, "SQL"),
            I(GKeep, "keepNotifyDays", "Giữ thông báo đã hết sự cố", 90, 7, 3650, "ngày", null, false, "SQL"),
            I(GKeep, "keepCollectorLogDays", "Giữ nhật ký Collector trong DB", 90, 7, 3650, "ngày", null, false, "SQL"),
            N(GKeep, "photoKeepYears", "Giữ ảnh (bộ đếm, check sheet, lỗi đúc)", 3, 0.5, 20, "năm", "Ảnh vùng số _so.jpg giữ mãi.", false, "Web"),
            I(GKeep, "commKeepDays", "Giữ số liệu giám sát truyền thông / máy chủ", 45, 7, 730, "ngày", null, false, "Web"),
            I(GKeep, "logFileDays", "Giữ file nhật ký (web, Collector)", 30, 3, 365, "ngày", null, false, "Web"),
            I(GKeep, "shotReportKeepDays", "Giữ file báo cáo shot khách hàng", 90, 7, 3650, "ngày", "Luôn giữ bản mới nhất.", false, "Web"),

            // ---- Ngưỡng sản xuất (màu trên web, số đếm khuôn)
            I(GThr, "oeeGoodPct", "OEE đạt (xanh) từ", 85, 0, 100, "%", null, true),
            I(GThr, "oeeWarnPct", "OEE cảnh báo (vàng) từ – thấp hơn là đỏ", 60, 0, 100, "%", null, true),
            B(GThr, "dtIncludeOffline", "Lý do dừng: tính cả thời gian Tắt máy / Mất kết nối", true, "Bật = cho phép gán lý do (VD: Không có KHSX) khi máy tắt nguồn để không tính OEE 0%; máy tắt nguồn đã có lý do kế hoạch sẽ không báo cảnh báo Mất kết nối.", false, "SQL"),
            I(GThr, "dtInheritMaxDays", "Tự nối lý do dừng kéo dài tối đa", 30, 2, 93, "ngày", "Lần dừng (VD: Không có KHSX) kéo dài nhiều ngày vẫn tự nối lý do cho sự kiện mới phát sinh.", false, "SQL"),
            B(GThr, "sundayDayOff", "Chủ nhật mặc định không có KHSX – ca trong ngày", true, "Bật = ca ban ngày Chủ nhật (VD 08:00–20:00) mặc định nghỉ, trừ khi khai báo đi làm ở Danh mục → Lịch sản xuất.", false, "SQL"),
            B(GThr, "sundayNightOff", "Chủ nhật mặc định không có KHSX – ca qua đêm", true, "Bật = ca đêm Chủ nhật (20:00 CN → 08:00 T2) mặc định nghỉ; không ảnh hưởng Ca đêm Thứ 7 (20:00 T7 → 08:00 CN).", false, "SQL"),
            B(GThr, "holidayAutoOvertime", "Ngày nghỉ: tự nhận diện máy chạy tăng ca lẻ để tính OEE", true, "Bật = dù chưa khai báo KHSX ở Lịch sản xuất, máy chạy đạt ngưỡng biên bên dưới vẫn được tính OEE riêng; các máy nghỉ để OEE trống.", false, "SQL"),
            I(GThr, "holidayOtMinMin", "Ngày nghỉ: thời gian chạy tối thiểu để tính tăng ca lẻ", 15, 0, 720, "phút", "Chống chạy lố vài phút sau hết ca đêm Thứ 7 hoặc xả liệu bị tính OEE 0%; 0 = chỉ xét theo số shot.", false, "SQL"),
            I(GThr, "holidayOtMinShots", "Ngày nghỉ: số shot tối thiểu để tính tăng ca lẻ", 20, 0, 100000, "shot", "Nếu cả 2 ngưỡng phút và shot đều > 0 thì phải đạt cả 2 mới tính tăng ca lẻ; 0 = chỉ xét theo phút chạy.", false, "SQL"),
            I(GThr, "holidayOtHourMinMin", "Shot theo giờ ngày nghỉ: chạy tối thiểu trong giờ để tính A×P", 10, 0, 60, "phút", "Giờ trong ngày nghỉ chạy dưới ngưỡng này không bị tô đỏ OEE 0%; 0 = cứ có chạy là tính.", false, "SQL"),
            B(GThr, "holidaySkipNotify", "Ngày nghỉ: bỏ qua cảnh báo dừng lâu, mất kết nối, thiếu shot ca đêm & check sheet trễ", true, "Áp dụng cho ca không có KHSX (Chủ nhật nghỉ mặc định / ngày Lễ ở Lịch sản xuất); cảnh báo Lỗi máy (ALARM) vẫn giữ.", false, "Web"),
            I(GThr, "holidayRecalcDays", "Tự tính lại OEE & Shot theo giờ khi đổi cài đặt ngày nghỉ", 14, 1, 93, "ngày", "Số ngày gần nhất tự tính lại ngay sau khi Lưu cài đặt liên quan đến OEE / lịch nghỉ.", false, "Web"),
            I(GThr, "moldChangeWarnMin", "Thời gian thay khuôn vàng từ", 60, 1, 1440, "phút", null, true),
            I(GThr, "moldChangeBadMin", "Thời gian thay khuôn đỏ từ", 120, 1, 1440, "phút", null, true),
            N(GThr, "cycleSlowPct", "Chu kỳ thực chậm hơn chuẩn (tô vàng) từ", 5, 0, 100, "%", null, true),
            I(GThr, "moldDevShots", "Số đọc bộ đếm khuôn lệch shot máy: từ", 50, 0, 100000, "shot", "Lệch vượt CẢ 2 ngưỡng → Chờ xác nhận.", false),
            N(GThr, "moldDevPct", "… và từ", 2, 0, 100, "%", null, false),
            I(GThr, "moldDefaultMaint", "Chu kỳ bảo dưỡng khi khuôn chưa khai", 50000, 100, 10000000, "shot", "Ngưỡng Sắp hạn / Quá hạn: Hệ thống → Thông báo (Khuôn sắp đến hạn / quá hạn).", false, "SQL"),
            I(GThr, "moldNightFromHour", "Ca đêm bắt đầu lúc (giờ)", 20, 0, 23, "giờ", "Cùng với giờ chốt, quyết định khoảng thời gian cần có số đọc shot khuôn.", false),
            I(GThr, "moldNightDeadlineHour", "Chốt cập nhật shot khuôn ca đêm trước (giờ)", 8, 1, 12, "giờ", "Đến giờ này mà khuôn đang lắp trên máy chưa có số đọc nhập trong ca đêm → cảnh báo (Hệ thống → Thông báo: Khuôn chưa cập nhật shot ca đêm).", false),
            B(GThr, "moldNightMissing", "Quá giờ chốt: tự tạo dòng \"Thiếu số\" cho khuôn chưa cập nhật", true, "Dòng Thiếu số tự đóng khi nhập số đọc sau đó.", false),
            I(GThr, "condStableShots", "Điều kiện đúc: số shot chạy ổn định mới lưu phiên bản", 20, 1, 1000, "shot", "Đổi thông số rồi giữ nguyên chạy đủ số shot này mới lưu điều kiện mới; đổi liên tiếp khi chưa đủ shot (chạy thử) thì không lưu.", false, "SQL"),
            N(GThr, "backupLateHours", "Báo sao lưu quá hạn sau", 26, 2, 240, "giờ", null, true),
            I(GThr, "overviewRefreshSec", "Tổng quan tự làm mới mỗi", 10, 3, 300, "giây", null, true),

            // ---- Ngưỡng màu Giám sát truyền thông / máy chủ (chỉ hiển thị)
            N(GComm, "commUpWarn", "Kết nối 24 giờ – vàng dưới", 99, 0, 100, "%", null, true),
            N(GComm, "commUpBad", "Kết nối 24 giờ – đỏ dưới", 95, 0, 100, "%", null, true),
            N(GComm, "commLossWarn", "Mất gói ping – vàng trên", 2, 0, 100, "%", null, true),
            N(GComm, "commLossBad", "Mất gói ping – đỏ trên", 10, 0, 100, "%", null, true),
            I(GComm, "commReadWarnMs", "Độ trễ đọc TB – vàng trên", 300, 1, 60000, "ms", null, true),
            I(GComm, "commReadBadMs", "Độ trễ đọc p95 – đỏ trên", 1000, 1, 60000, "ms", null, true),
            N(GComm, "commFailWarnPct", "Lỗi đọc – vàng trên", 1, 0, 100, "%", null, true),
            N(GComm, "commFailBadPct", "Lỗi đọc – đỏ trên", 5, 0, 100, "%", null, true),
            I(GComm, "commOutWarn", "Mất kết nối trong 24 giờ – vàng từ", 3, 1, 1000, "lần", null, true),
            I(GComm, "commDataOldSec", "Dữ liệu máy cũ (đỏ) sau", 120, 10, 86400, "giây", null, true),
            I(GComm, "srvCpuWarn", "CPU – vàng trên", 70, 1, 100, "%", null, true),
            I(GComm, "srvCpuBad", "CPU – đỏ trên", 90, 1, 100, "%", null, true),
            I(GComm, "srvRamWarn", "RAM – vàng trên", 80, 1, 100, "%", null, true),
            I(GComm, "srvRamBad", "RAM – đỏ trên", 90, 1, 100, "%", null, true),
            I(GComm, "srvDiskCWarnGB", "Ổ C còn trống – vàng dưới", 50, 1, 100000, "GB", null, true),
            I(GComm, "srvDiskCBadGB", "Ổ C còn trống – đỏ dưới", 20, 1, 100000, "GB", null, true),
            I(GComm, "srvDiskDataWarnGB", "Ổ dữ liệu còn trống – vàng dưới", 100, 1, 100000, "GB", null, true),
            I(GComm, "srvDiskDataBadGB", "Ổ dữ liệu còn trống – đỏ dưới", 20, 1, 100000, "GB", null, true),
            I(GComm, "srvSqlWarnMs", "SQL trả lời – vàng trên", 50, 1, 60000, "ms", null, true),
            I(GComm, "srvSqlBadMs", "SQL trả lời – đỏ trên", 200, 1, 60000, "ms", null, true),
            I(GComm, "srvWebWarnMs", "Web trả lời – vàng trên", 300, 1, 60000, "ms", null, true),
            I(GComm, "srvWebBadMs", "Web trả lời – đỏ trên", 1000, 1, 60000, "ms", null, true),
            I(GComm, "srvCollectorWarnSec", "Collector ghi dữ liệu cách đây – vàng trên", 120, 1, 86400, "giây", null, true),
            I(GComm, "srvCollectorBadSec", "Collector ghi dữ liệu cách đây – đỏ trên", 300, 1, 86400, "giây", null, true),

            // ---- Đăng nhập & bảo mật
            I(GSec, "sessionHours", "Không thao tác quá số giờ này phải đăng nhập lại", 12, 1, 720, "giờ", "Máy có \"Ghi nhớ đăng nhập\" tự vào lại.", false),
            I(GSec, "rememberDays", "Ghi nhớ đăng nhập trên thiết bị", 30, 0, 365, "ngày", "0 = tắt ghi nhớ đăng nhập.", true),
            I(GSec, "loginMaxFails", "Khoá đăng nhập sau số lần sai mật khẩu", 5, 3, 50, "lần", null, false),
            I(GSec, "loginWindowMin", "… trong khoảng", 15, 1, 1440, "phút", null, false),
            I(GSec, "loginLockMin", "Thời gian khoá", 5, 1, 1440, "phút", null, false),
            I(GSec, "pwMinLen", "Mật khẩu tối thiểu", 8, 6, 64, "ký tự", null, true),
            B(GSec, "pwNeedMix", "Mật khẩu phải có cả chữ và số", true, null, true),
            B(GSec, "vpnRestrict", "Truy cập từ ngoài mạng công ty (VPN / 4G) chỉ cho tài khoản được tick \"Cho dùng VPN\"", true, "Tắt = ai cũng đăng nhập được từ ngoài nếu vào được mạng. Người dùng → tick từng tài khoản.", false),
            T(GSec, "lanExtra", "Dải mạng nội bộ thêm (ngoài 192.168.x, 10.x, 172.16-31.x)", "", "Dạng 100.64.0.0/10, cách nhau dấu phẩy. Để trống nếu không cần.", false),

            // ---- Chung
            T(GGen, "serverIp", "Địa chỉ IP của server trong Wi-Fi công ty", "192.168.70.250", "Dùng ở trang Cài app lên điện thoại.", true),
            T(GGen, "vpnIp", "Địa chỉ VPN của server (Tailscale – dùng khi ở ngoài, 4G)", "100.111.198.54", "Xem ở Hệ thống → VPN. Hiện ở trang Cài app lên điện thoại.", true),
        };

        static readonly Dictionary<string, SettingDef> ByKey = Defs.ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);

        /// <summary>Hàm đọc JSON 'System' từ DB (MesWeb / Collector gán lúc khởi động). null = chưa có / lỗi.</summary>
        public static Func<string> Loader;

        static readonly object _lock = new object();
        static Dictionary<string, object> _vals = new Dictionary<string, object>();
        static DateTime _loaded = DateTime.MinValue;

        public static void Invalidate() { lock (_lock) _loaded = DateTime.MinValue; }

        static Dictionary<string, object> Vals()
        {
            lock (_lock)
            {
                if ((DateTime.Now - _loaded).TotalSeconds < 60) return _vals;
                _loaded = DateTime.Now;
                try
                {
                    var s = Loader == null ? null : Loader();
                    var j = string.IsNullOrEmpty(s) ? null : MiniJson.Parse(s) as Dictionary<string, object>;
                    _vals = j ?? new Dictionary<string, object>();
                }
                catch { /* lỗi đọc: giữ giá trị cũ */ }
                return _vals;
            }
        }

        public static SettingDef Def(string key)
        {
            SettingDef d; if (!ByKey.TryGetValue(key, out d)) throw new ArgumentException("Tuỳ chọn chưa khai báo: " + key); return d;
        }

        /// <summary>Giá trị số (đã kẹp trong Min..Max của khai báo).</summary>
        public static double Num(string key)
        {
            var d = Def(key); object v;
            if (!Vals().TryGetValue(key, out v) || v == null) return d.Def;
            double x;
            if (v is double) x = (double)v;
            else if (v is bool) x = (bool)v ? 1 : 0;
            else if (!double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return d.Def;
            if (double.IsNaN(x)) return d.Def;
            return Math.Max(d.Min, Math.Min(d.Max, x));
        }
        public static int Int(string key) { return (int)Math.Round(Num(key)); }
        public static bool Bool(string key) { return Num(key) >= 0.5; }
        public static string Text(string key)
        {
            var d = Def(key); object v;
            return Vals().TryGetValue(key, out v) && v is string && ((string)v).Trim() != "" ? ((string)v).Trim() : d.DefText;
        }

        /// <summary>Giá trị hiện hành của mọi tuỳ chọn (hoặc chỉ tuỳ chọn trình duyệt cần).</summary>
        public static Dictionary<string, object> Current(bool uiOnly)
        {
            var r = new Dictionary<string, object>();
            foreach (var d in Defs)
            {
                if (uiOnly && !d.Ui) continue;
                if (d.Type == "text") r[d.Key] = Text(d.Key);
                else if (d.Type == "bool") r[d.Key] = Bool(d.Key);
                else r[d.Key] = d.Type == "int" ? (object)Int(d.Key) : Num(d.Key);
            }
            return r;
        }
    }
}

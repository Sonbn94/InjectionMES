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

        const string GGen = "Chung & hiển thị", GCol = "Thu thập dữ liệu máy", GOee = "OEE & hiệu suất", GCal = "Lịch sản xuất & ngày nghỉ",
                     GDt = "Lý do dừng", GMold = "Khuôn & điều kiện đúc", GKeep = "Lưu trữ dữ liệu",
                     GComm = "Ngưỡng màu – Truyền thông máy đúc", GSrv = "Ngưỡng màu – Máy chủ", GSec = "Đăng nhập & bảo mật",
                     GPlan = "Kế hoạch sản xuất", GAgent = "Trợ lý AI (MES Agent)", GCs = "Check sheet thiết bị";

        public static readonly SettingDef[] Defs =
        {
            // ---- Chung & hiển thị
            T(GGen, "serverIp", "Địa chỉ IP của server trong Wi-Fi công ty", "192.168.70.250", "Hiện ở trang Cài app lên điện thoại để truy cập MES qua Wi-Fi nội bộ xưởng.", true),
            T(GGen, "vpnIp", "Địa chỉ VPN của server (Tailscale – dùng khi ở ngoài, 4G)", "100.111.198.54", "Xem ở Hệ thống → VPN. Hiện ở trang Cài app khi truy cập từ ngoài công ty qua 4G/VPN.", true),
            I(GGen, "overviewRefreshSec", "Tổng quan tự làm mới mỗi", 10, 3, 300, "giây", "Chu kỳ trang Tổng quan xưởng tự tải lại trạng thái máy và OEE (3–300 giây).", true),
            N(GGen, "backupLateHours", "Báo sao lưu quá hạn sau", 26, 2, 240, "giờ", "Quá số giờ này chưa có bản sao lưu mới → tô đỏ ở Giám sát máy chủ và gửi thông báo sự cố.", true),
            T(GGen, "uploadDir", "Thư mục lưu file tải từ điện thoại lên server", "", "Để trống = tự chọn ổ dữ liệu (VD: D:\\MES_NhanFile). Chỉ Quản trị dùng trang Tải file lên server.", false, "Web"),
            I(GGen, "uploadMaxMB", "Dung lượng tối đa mỗi file tải lên server", 200, 1, 1024, "MB", "Giới hạn kích thước cho mỗi file gửi từ điện thoại / trình duyệt lên server (1–1024 MB).", false, "Web"),
            T(GGen, "uploadAllowedExt", "Đuôi file cho phép tải lên server", "", "Ví dụ: .jpg,.png,.zip,.pdf (cách nhau dấu phẩy). Để trống = cho phép mọi file trừ file chạy (.exe, .bat, .ps1…).", false, "Web"),
            T(GGen, "kakaoUploadKey", "Khóa tải log KakaoTalk QC lên server", "", "Chuỗi bí mật ≥ 24 ký tự dán vào file khóa trên laptop xuất chat KakaoTalk. Để trống = tắt chức năng nhận log.", false, "Web"),
            T(GGen, "kakaoInboxDir", "Thư mục nhận log KakaoTalk QC", "", "Để trống = D:\\MES_KakaoQC\\inbox (MES Agent đọc thư mục này để tạo báo cáo QC theo ngày).", false, "Web"),

            // ---- Thu thập dữ liệu máy (MachineRunner / CollectorHost) – có hiệu lực trong ~1 phút
            N(GCol, "runWindowFactor", "Cửa sổ Chạy = hệ số × chu kỳ chuẩn", 2, 1, 10, "× chu kỳ", "Thời gian chờ tối đa giữa 2 shot. Không ra shot quá khoảng này → chuyển sang Dừng (lùi mốc về sau shot cuối 1 chu kỳ).", false, "Collector"),
            I(GCol, "runWindowMinSec", "Cửa sổ Chạy tối thiểu", 30, 5, 600, "giây", "Áp dụng cho khuôn chu kỳ rất nhanh (VD 5 giây): cửa sổ chờ không thấp hơn số giây này để tránh nhấp nháy Chạy/Dừng.", false, "Collector"),
            I(GCol, "runWindowNoStdSec", "Cửa sổ Chạy khi khuôn chưa có chu kỳ chuẩn", 120, 10, 1800, "giây", "Nếu khuôn chưa khai báo chu kỳ chuẩn, không ra shot quá số giây này → chuyển sang Dừng.", false, "Collector"),
            N(GCol, "doorMaxCycles", "Mở cửa lấy hàng tối đa vẫn tính Chạy (khuôn có chu kỳ chuẩn)", 1, 0.5, 10, "× chu kỳ", "Máy bán tự động mở cửa lấy hàng: mở ≤ ngưỡng này vẫn tính Chạy; mở lâu hơn → cả lần mở cửa tính Dừng \"MỞ CỬA\".", false, "Collector"),
            I(GCol, "doorNoStdSec", "Mở cửa lấy hàng tối đa (khuôn chưa có chu kỳ chuẩn)", 60, 10, 1800, "giây", "Ngưỡng mở cửa tối đa (giây) cho máy bán tự động khi khuôn đang chạy chưa có chu kỳ chuẩn.", false, "Collector"),
            I(GCol, "doorLikeCount", "Tự nhận máy mở cửa lấy hàng: số lần EMERGENCY rồi ra shot", 5, 1, 200, "lần", "Nếu đạt đủ số lần EMERGENCY rồi ra shot trong khoảng giờ bên dưới → hệ thống tự nhận là máy mở cửa lấy hàng bằng tay.", false, "Collector"),
            N(GCol, "doorLikeHours", "Tự nhận máy mở cửa lấy hàng: xét trong khoảng", 2, 0.5, 24, "giờ", "Khung thời gian (giờ) để đếm số lần EMERGENCY rồi ra shot cho quy tắc tự nhận mở cửa ở trên.", false, "Collector"),
            I(GCol, "maxShotJump", "Bộ đếm nhảy quá số này coi là đặt lại (trừ khi bù được)", 500, 10, 100000, "shot", "Nếu bộ đếm giữa 2 lần đọc nhảy vượt mức này (và không đủ điều kiện bù shot) → coi là reset bộ đếm, không cộng sản lượng.", false, "Collector"),
            B(GCol, "mold24Enabled", "Bật nhận dữ liệu FANUC MOLD 24i", false, "Chỉ máy có \"Mold24\".Enabled=true trong cấu hình mới nhận. Máy MOLD 24i tự kết nối tới máy chủ này (Host = IP máy chủ, cổng bên dưới); Collector chỉ trả lời bắt tay, hỏi dữ liệu và ACK. Đổi cần khởi động lại Collector.", false, "Collector"),
            B(GCol, "focasAllPaths", "Đọc cảnh báo FANUC đủ các path (FOCAS)", true, "Bật = đọc đủ các path của bộ điều khiển (trục phun, trục khuôn Y, trục đẩy A). Tắt = chỉ đọc path 1 như cũ.", false, "Collector"),
            B(GCol, "mold24AlarmLog", "Ghi lịch sử lỗi màn hình FANUC (MOLD 24i)", true, "Bật = phân tích gói 0x0002 từ MOLD 24i và ghi lỗi ROBOSHOT vào lịch sử cảnh báo (không ảnh hưởng trạng thái máy / OEE).", false, "Collector"),
            I(GCol, "mold24Port", "Cổng TCP MOLD 24i", 9100, 1, 65535, "", "Cổng máy chủ lắng nghe cho máy FANUC MOLD 24i. Đổi cổng cần khởi động lại Collector.", false, "Collector"),
            I(GCol, "mold24PollMs", "Chu kỳ hỏi dữ liệu MOLD 24i", 1000, 200, 10000, "ms", "Khoảng cách giữa 2 lần hỏi dữ liệu (lệnh 0x0020) gửi tới máy MOLD 24i.", false, "Collector"),
            B(GCol, "mold24PcDateSync", "Đồng bộ giờ máy MOLD 24i theo máy chủ", false, "Khi bật, bắt tay báo ServerVer 2.13.0.10 và trả giờ máy chủ cho máy FANUC xin giờ (-PCDATE-, lệnh 0x0400 sub 71) để máy tự đặt đồng hồ CNC. Có thể làm đổi thang nhiệt độ ở lệnh 0x0020 – bật xong phải kiểm nhiệt độ. Đổi cần khởi động lại Collector.", false, "Collector"),
            I(GCol, "mold24AliveSec", "Coi MOLD 24i mất kết nối sau", 60, 10, 600, "s", "Quá số giây này không nhận được gói nào từ máy MOLD 24i → không dùng nhiệt độ / giá trị MOLD 24i, không giữ bộ đếm shot.", false, "Collector"),
            I(GCol, "mold24WaitMs", "Chờ dữ liệu shot MOLD 24i tối đa", 15000, 0, 30000, "ms", "Khi bộ đếm shot tăng mà dữ liệu chu kỳ (Promoni) từ MOLD 24i chưa tới: giữ bộ đếm cũ tối đa thời gian này; quá hạn thì ghi shot không có giá trị MOLD 24i. Giờ shot vẫn lấy lúc bộ đếm tăng. A-03 đo: Promoni tới sau bộ đếm ~8,5 s.", false, "Collector"),
            I(GCol, "recoverMaxShots", "Bù shot sau mất kết nối tối đa", 20000, 0, 1000000, "shot", "Khi nối lại sau mất kết nối, nếu số shot tăng ≤ mức này và hợp lý theo chu kỳ → tự bù shot (0 = tắt bù shot).", false, "Collector"),
            N(GCol, "recoverMinCycleFactor", "Chu kỳ ngắn nhất khi bù shot = hệ số × chu kỳ chuẩn", 0.8, 0.1, 1, "× chu kỳ", "Giới hạn an toàn khi bù shot: số shot bù tối đa = thời gian mất kết nối ÷ (hệ số × chu kỳ chuẩn).", false, "Collector"),
            I(GCol, "offlineOnStopSec", "Dịch vụ ngừng quá thời gian này → ghi khoảng đó là Mất kết nối", 120, 30, 3600, "giây", "Khi khởi động lại Collector sau gián đoạn vượt ngưỡng này → ghi khoảng trống là Mất kết nối thay vì tính nhầm thành Chạy.", false, "Collector"),
            B(GCol, "modbusShotAutoOnly", "Moxa / Modbus: chỉ tính shot khi máy đang Auto", true, "Bật = bỏ qua xung bộ đếm Moxa khi tín hiệu Auto tắt (chạy tay / chỉnh khuôn), chỉ tính shot khi máy ở chế độ Auto (áp dụng cho máy có khai AutoInput; có thể ghi đè riêng từng mẫu bằng ShotOnlyInAuto trong ConfigJson).", false, "Collector"),

            // ---- OEE & hiệu suất
            I(GOee, "oeeIntervalMin", "Chu kỳ tính OEE", 5, 1, 60, "phút", "Collector tự chạy tính lại OEE ca hôm nay và hôm qua theo chu kỳ này (web vẫn tính tức thì khi gán lý do / nhập lỗi / đổi lịch).", false, "Collector"),
            I(GOee, "oeeGoodPct", "OEE đạt (xanh) từ", 85, 0, 100, "%", "OEE ca và A×P (Shot theo giờ) từ mức này trở lên tô màu xanh đạt chỉ tiêu.", true),
            I(GOee, "oeeWarnPct", "OEE cảnh báo (vàng) từ – thấp hơn là đỏ", 60, 0, 100, "%", "Từ mức này đến dưới OEE đạt tô màu vàng; thấp hơn mức này tô màu đỏ.", true),
            N(GOee, "cycleSlowPct", "Chu kỳ thực chậm hơn chuẩn (tô vàng) từ", 5, 0, 100, "%", "Ở Phân tích → Theo khuôn: chu kỳ thực tế chậm hơn chu kỳ chuẩn từ tỉ lệ % này trở lên sẽ tô vàng.", true),
            N(GOee, "cycOutLo", "Lọc shot nhanh bất thường: dưới × trung vị", 0.5, 0.1, 0.95, "× trung vị", "Ở Phân tích → Chu kỳ thực tế: bỏ các shot có chu kỳ nhỏ hơn hệ số này × trung vị thô.", true),
            N(GOee, "cycOutHi", "Lọc shot chậm bất thường: trên × trung vị", 1.5, 1.05, 5, "× trung vị", "Ở Phân tích → Chu kỳ thực tế: bỏ các shot có chu kỳ lớn hơn hệ số này × trung vị thô.", true),
            I(GOee, "cycMinShots", "Số shot tối thiểu để hiện cặp khuôn × máy", 50, 1, 100000, "shot", "Ở Phân tích → Chu kỳ thực tế: cặp khuôn × máy có ít hơn số shot hợp lệ này sẽ không hiện.", true),
            N(GOee, "cycDevPct", "Chu kỳ thực tế lệch chuẩn (tô màu) từ", 10, 0, 100, "%", "Ở Phân tích → Chu kỳ thực tế: chênh lệch so với chu kỳ chuẩn từ mức % này trở lên sẽ tô màu.", true),
            B(GOee, "cycAutoEnabled", "Tự động áp dụng chu kỳ chuẩn khi thực tế nhanh hơn", true, "Bật = định kỳ kiểm tra khuôn có trung vị chu kỳ thực tế nhỏ hơn chuẩn hiện hành sau đủ số shot hợp lệ kể từ lần đổi chuẩn gần nhất → tự cập nhật chuẩn mới (hiệu lực từ lúc đổi, không tính lại OEE ngày cũ).", true, "Web"),
            I(GOee, "cycAutoMinShots", "Tự động áp chuẩn: số shot hợp lệ tối thiểu", 1000, 100, 1000000, "shot", "Số shot hợp lệ (đã lọc ngoại lai) của khuôn tính từ sau lần đổi chuẩn gần nhất phải đạt từ mức này trở lên mới tự áp dụng chuẩn mới.", true, "Web"),
            N(GOee, "cycAutoMinDropPct", "Tự động áp chuẩn: nhỏ hơn chuẩn ít nhất", 2, 0, 50, "%", "Trung vị chu kỳ thực tế phải nhỏ hơn chuẩn hiện hành ít nhất tỉ lệ % này mới tự áp dụng (tránh đổi lặt vặt khi dao động nhẹ).", true, "Web"),
            N(GOee, "cycAutoMaxDropPct", "Tự động áp chuẩn: chặn giảm quá mức (chống nhiễu)", 50, 5, 90, "%", "Khóa an toàn: nếu trung vị thực tế thấp hơn chuẩn quá tỉ lệ % này (nghi lỗi cảm biến / đếm đôi shot) thì KHÔNG tự áp dụng để Quản trị kiểm tra tay.", true, "Web"),
            I(GOee, "cycAutoWindowDays", "Tự động áp chuẩn: xét dữ liệu tối đa", 30, 1, 92, "ngày", "Chỉ xét các shot trong tối đa số ngày gần nhất này (và luôn tính từ sau thời điểm hiệu lực của lần đổi chuẩn gần nhất).", true, "Web"),

            // ---- Lịch sản xuất & ngày nghỉ (SQL 53)
            B(GCal, "sundayDayOff", "Chủ nhật mặc định không có KHSX – ca trong ngày", true, "Bật = ca ban ngày Chủ nhật (VD 08:00–20:00) mặc định nghỉ, trừ khi khai báo đi làm ở Danh mục → Lịch sản xuất.", false, "SQL"),
            B(GCal, "sundayNightOff", "Chủ nhật mặc định không có KHSX – ca qua đêm", true, "Bật = ca đêm Chủ nhật (20:00 CN → 08:00 T2) mặc định nghỉ; không ảnh hưởng Ca đêm Thứ 7 (20:00 T7 → 08:00 CN).", false, "SQL"),
            B(GCal, "holidayAutoOvertime", "Ngày nghỉ: tự nhận diện máy chạy tăng ca lẻ để tính OEE", true, "Bật = dù chưa khai báo KHSX ở Lịch sản xuất, máy chạy đạt ngưỡng biên bên dưới vẫn được tính OEE riêng; các máy nghỉ để OEE trống.", false, "SQL"),
            B(GCal, "oeeSkipNoPlan", "OEE: bỏ máy không có KHSX trong ca và không chạy", true, "Bật = máy không có KHSX trong ca và không chạy (không shot) để OEE trống như ca nghỉ, không kéo tụt OEE chung; tắt = tính OEE 0% như trước.", false, "SQL"),
            I(GCal, "oeeNoPlanMinShots", "OEE: máy không KHSX – số shot tối thiểu để tính OEE", 100, 0, 100000, "shot", "Máy không có KHSX trong ca mà chạy ít hơn số shot này thì coi là chạy thử (thử khuôn, R&D): OEE ca để trống, shot / sản lượng vẫn ghi. Áp dụng khi bật \"bỏ máy không có KHSX\". 0 = bỏ qua ngưỡng này.", false, "SQL"),
            I(GCal, "oeeNoPlanMinMin", "OEE: máy không KHSX – số phút chạy tối thiểu để tính OEE", 30, 0, 720, "phút", "Máy không có KHSX trong ca mà tổng thời gian chạy ít hơn số phút này thì coi là chạy thử: OEE ca để trống. Phải đủ cả 2 ngưỡng (shot và phút) mới tính OEE. 0 = bỏ qua ngưỡng này.", false, "SQL"),
            B(GCal, "oeeSkipPoDone", "OEE: bỏ thời gian máy đứng sau khi xong PO SX", true, "Bật = khi tất cả mã của khuôn đang lắp đã đủ PO SX (mã không có PO SX so với tổng KHSX tuần), thời gian máy đứng sau lúc đủ là dừng kế hoạch, không trừ OEE; xong trước đầu ca và không chạy cả ca thì OEE trống; tắt = tính như cũ.", false, "SQL"),
            I(GCal, "holidayOtMinMin", "Ngày nghỉ: thời gian chạy tối thiểu để tính tăng ca lẻ", 15, 0, 720, "phút", "Chống chạy lố vài phút sau hết ca đêm Thứ 7 hoặc xả liệu bị tính OEE 0%; 0 = chỉ xét theo số shot.", false, "SQL"),
            I(GCal, "holidayOtMinShots", "Ngày nghỉ: số shot tối thiểu để tính tăng ca lẻ", 20, 0, 100000, "shot", "Nếu cả 2 ngưỡng phút và shot đều > 0 thì phải đạt cả 2 mới tính tăng ca lẻ; 0 = chỉ xét theo phút chạy.", false, "SQL"),
            I(GCal, "crewRotateDays", "Tổ/kíp: số ngày mỗi lượt ca", 14, 0, 60, "ngày", "Sau ngày chuyển ca cuối cùng trong Lịch chuyển ca, 2 tổ tự đổi ca ngày/đêm sau mỗi số ngày này. 0 = không tự đổi.", false, "SQL"),
            B(GCal, "crewOnlineAuto", "Tổ/kíp: tự nhận tổ đang làm ca theo nhân viên online MES", true, "Bật = mỗi 5 phút đếm nhân viên của từng tổ đang đăng nhập web MES; tổ có nhiều lượt online nhất trong ca được ghi cho ca đó thay cho Lịch chuyển ca (báo cáo OEE, dừng máy, TV). Tắt = chỉ theo Lịch chuyển ca.", false, "SQL"),
            I(GCal, "crewOnlineMinutes", "Tổ/kíp: coi là online nếu có thao tác trong", 15, 5, 120, "phút", "Nhân viên có thao tác trên web MES trong số phút này được tính là đang online.", false, "SQL"),
            I(GCal, "crewOnlineMinUsers", "Tổ/kíp: số nhân viên online tối thiểu để nhận tổ", 2, 1, 50, "người", "Tổ phải có ít nhất số người này online cùng lúc trong ca mới được ghi là tổ đang làm; chưa đạt thì theo Lịch chuyển ca.", false, "SQL"),
            I(GCal, "holidayOtHourMinMin", "Shot theo giờ ngày nghỉ: chạy tối thiểu trong giờ để tính A×P", 10, 0, 60, "phút", "Giờ trong ngày nghỉ chạy dưới ngưỡng này (hoặc 0 shot) không bị tô đỏ OEE 0%; 0 = cứ có shot là tính.", false, "SQL"),
            I(GCal, "holidayWarmupHours", "Bật máy sớm trước ca sáng sau đêm nghỉ (gộp SP sang ca ngày)", 3, 0, 6, "giờ", "Sau ca đêm nghỉ (VD đêm Chủ nhật), máy chỉ chạy trong N giờ cuối trước giờ vào ca sáng (VD 05:00–08:00 Thứ 2) sẽ không tính OEE đêm nghỉ và cộng sản lượng (shot, SP) sang ca ngày kế tiếp (OEE ca ngày chỉ tính trong khung ca ngày). 0 = tắt.", false, "SQL"),
            B(GCal, "holidaySkipNotify", "Ngày nghỉ: bỏ qua cảnh báo dừng lâu, mất kết nối, thiếu shot ca đêm & check sheet trễ", true, "Áp dụng cho ca không có KHSX (Chủ nhật nghỉ mặc định / ngày Lễ ở Lịch sản xuất); cảnh báo Lỗi máy (ALARM) vẫn giữ.", false, "Web"),
            I(GCal, "holidayRecalcDays", "Tự tính lại OEE & Shot theo giờ khi đổi cài đặt ngày nghỉ", 14, 1, 93, "ngày", "Số ngày gần nhất tự tính lại ngay sau khi Lưu cài đặt liên quan đến OEE / lịch nghỉ.", false, "Web"),

            // ---- Lý do dừng
            B(GDt, "dtIncludeOffline", "Lý do dừng: tính cả thời gian Tắt máy / Mất kết nối", true, "Bật = cho phép gán lý do (VD: Không có KHSX) khi máy tắt nguồn để không tính OEE 0%; máy tắt nguồn đã có lý do kế hoạch sẽ không báo cảnh báo Mất kết nối.", false, "SQL"),
            I(GDt, "dtInheritMaxDays", "Tự nối lý do dừng kéo dài tối đa", 30, 2, 93, "ngày", "Lần dừng (VD: Không có KHSX) kéo dài nhiều ngày vẫn tự nối lý do cho sự kiện mới phát sinh.", false, "SQL"),
            I(GDt, "inheritMinGapSec", "Tự nối lý do dừng: giãn cách tối thiểu giữa 2 lần chạy", 30, 0, 600, "giây", "Thủ tục tự nối lý do dừng chạy nhiều nơi (Web, tính OEE, shot theo giờ); lần gọi cách lần trước dưới N giây sẽ bỏ qua để giảm tải SQL. 0 = tắt.", false, "SQL"),
            B(GDt, "dtStopInheritOnShiftEnd", "Dừng nối lý do khi hết ca nếu ca mới có KHSX", true, "Bật = khi sang ca mới, máy vẫn có KHSX sẽ tự tách đoạn dừng ở đầu ca mới và không nối lý do từ ca trước (ca mới phải nhập lý do riêng). Máy không có KHSX vẫn nối bình thường.", false, "SQL"),
            B(GDt, "dtAutoCalendar", "Tự gán 'Không có KHSX' khi dừng trọn trong ngày/ca nghỉ", true, "Lần dừng nằm hoàn toàn trong thời gian không có KHSX theo Lịch sản xuất (Chủ nhật nghỉ mặc định, ngày Lễ…) được tự gán lý do Không có KHSX, không hỏi.", false, "Web"),
            I(GDt, "dtAutoPreHolidayMin", "Tự gán 'Không có KHSX' khi dừng xả nhựa trước giờ nghỉ tối đa", 60, 0, 180, "phút", "Lần dừng bắt đầu trước mốc nghỉ (Chủ nhật / ngày Lễ theo Lịch sản xuất) không quá số phút này và kéo dài sang ngày nghỉ từ 30 phút trở lên sẽ tự gán Không có KHSX. 0 = tắt.", false, "Web"),
            I(GDt, "dtAutoNoShotHours", "Tự gán 'Không có KHSX' khi máy không có shot trước và sau lần dừng", 12, 0, 72, "giờ", "Không có shot nào trong N giờ trước và N giờ sau lần dừng → tự gán Không có KHSX. 0 = tắt.", false, "Web"),
            I(GDt, "dtAutoLongHours", "Tự gán 'Không có KHSX' khi dừng liên tục quá lâu", 24, 0, 168, "giờ", "Lần dừng liên tục từ N giờ (tính cả lúc đang dừng) tự gán Không có KHSX (máy hỏng nhiều ngày cũng bị gán – sửa lại tay nếu sai). 0 = tắt.", false, "Web"),
            B(GDt, "dtPendingShiftOnly", "Chỉ nhắc lý do dừng của ca hiện tại", true, "Lần dừng chưa có lý do của ca trước không hiện cho ca sau (không đếm số đỏ, không có trong danh sách chưa có lý do); xem lại ở Báo cáo chưa gán lý do theo ca.", false, "Web"),
            T(GDt, "dtStickyReasons", "Lý do kéo dài tới khi máy chạy lại có shot", "KHONGKH,BAOTRI,KHUONKH,THUKHUON", "Mã lý do (cách nhau dấu phẩy). Khi lần dừng trước của máy có lý do này, các lần dừng sau tự nhận cùng lý do cho tới khi máy ra shot thật.", false, "Web"),
            I(GDt, "dtStickyMinShots", "Số shot để coi là máy đã chạy lại", 3, 1, 1000, "shot", "Giữa 2 lần dừng có ít hơn số shot này thì vẫn coi là cùng thời gian không sản xuất (lý do kéo dài vẫn áp dụng).", false, "Web"),
            T(GDt, "dtShortReason", "Mã lý do tự gán cho lần dừng ngắn dưới ngưỡng hỏi", "DUNGNGAN", "Lần dừng ngắn hơn ngưỡng hỏi lý do (Lý do dừng → Cài đặt, mặc định 15 phút) tự gán mã này; vẫn tính vào OEE là dừng ngoài kế hoạch. Để trống = không gán.", false, "Web"),
            I(GDt, "dtShortMinSec", "Dừng ngắn: chỉ tự gán khi dừng từ số giây này", 0, 0, 600, "giây", "Lần dừng ngắn hơn ngưỡng hỏi lý do và dài từ số giây này trở lên tự gán mã Dừng ngắn ở trên. 0 = gán cả các lần dừng chớp nhoáng (trước 08/12/2026 cố định 60 giây).", false, "Web"),
            I(GDt, "dtDetailMinMinutes", "Dừng sự cố từ số phút này bắt buộc nhập chi tiết cấp 2 hoặc ghi chú", 30, 5, 240, "phút", "Dừng ngoài kế hoạch kéo dài từ ngưỡng này trở lên (hoặc chọn Lý do khác) yêu cầu chọn ít nhất 1 chip cấp 2 hoặc nhập ghi chú từ 5 ký tự.", true, "Web"),
            T(GDt, "dtOtherSuggest", "Gợi ý chuyển mã khi chọn Lý do khác", "KHUON:Vệ sinh khuôn,KHUON:Đứt gate / Tắc nhựa,VATLIEU:Hết SUS / Insert,VATLIEU:Hết nhựa,MAYHONG:Robot lấy SP,THUKHUON:Test máy / Hiệu chuẩn,KHUON:Chỉnh thông số ép", "Khi chọn Lý do khác, hiện sẵn các mục này để bấm chuyển sang đúng mã. Định dạng MÃ:Tên cấp 2, cách nhau dấu phẩy. Để trống = tắt.", true, "Web"),
            T(GDt, "dtOtherKeywords", "Từ khóa nhận ra lý do từ ghi chú", "MAYHONG:Jig=jig|jic|dap get|dap gate|cat gate|cat get|khoan get|khoan gate;MAYHONG:Robot lấy SP=robot;MAYHONG:Gia nhiệt / Đầu phun=hong nhiet|gia nhiet;MAYHONG:Máy phụ trợ=may nuoc|bom mo|bang tai;THUKHUON:Test máy / Hiệu chuẩn=test may|tet may;THUKHUON:Test mẫu R&D=rd|r&d;THUKHUON:Thử khuôn mới=test khuon|tet khuon|thu khuon;KHONGKH=het kh|het ke hoach|du ke hoach|du kh|khong co ke hoach|ko co ke hoach|kg co ke hoach|khong kh|ko kh|stop 5h|nghi ca;NHANSU:Không có người thay máy=nguoi thay may|thay may;NHANSU:Dừng giải lao=giai lao|an com|gio an|di an;VATLIEU:Hết SUS / Insert=het sus|het insert|sus;VATLIEU:Hết nhựa=het nhua;KHUON:Vệ sinh khuôn=ve sinh khuon;KHUON:Đứt gate / Tắc nhựa=gate|get|gete|tac nhua|ket nhua;KHUON:Kẹt pin / Chốt đẩy / Slide=ket pin|ket bin|chot day|slide;CHATLUONG:Tẩy nòng / Làm sạch trục vít=tay nong|lam sach truc vit|cham den|long mau;KHUON:Đổi màu / Vệ sinh nòng=doi mau|phoi nhua;KHUON:Chỉnh thông số ép=chinh cam|chinh thong so;CHATLUONG:Chờ QC duyệt mẫu=qc", "Khi gõ ghi chú lúc chọn Lý do khác, ghi chú chứa từ khóa sẽ gợi ý chuyển sang đúng mã. Định dạng MÃ[:Tên cấp 2]=từ1|từ2; cách nhau dấu chấm phẩy. Từ khóa viết không dấu, khớp theo nguyên từ. Để trống = tắt.", true, "Web"),

            // ---- Trợ lý AI (Always-on MES Agent) – đồng bộ tự động sang MesAgent\config.json (~12 giây có hiệu lực)
            B(GAgent, "agentInboxEnabled", "Đẩy sự kiện dừng máy / ghi chú ca sang MES Agent", true, "Bật = khi lưu lý do dừng hoặc ghi chú ca, MesWeb ghi sự kiện vào dbo.AgentEventInbox để Trợ lý AI xử lý nền.", false, "Web"),
            I(GAgent, "hmiRepeatCount", "Báo tắc vòi phun (519) / bảo vệ khuôn (063) khi lặp từ", 3, 2, 100, "lần", "Trợ lý AI chỉ báo lỗi màn hình FANUC 519 và 063 khi cùng máy gặp đủ số lần này trong khoảng phút bên dưới.", false, "SQL"),
            I(GAgent, "hmiRepeatMinutes", "Tắc vòi phun (519) / bảo vệ khuôn (063): xét trong khoảng", 60, 5, 1440, "phút", "Khung thời gian đếm số lần lặp của lỗi 519 và 063 trên cùng máy.", false, "SQL"),
            I(GAgent, "agentDailyTokenBudget", "Trần hạn mức token mỗi ngày (cả Worker + Dreaming)", 1200000, 0, 50000000, "token/ngày", "Tổng token đầu vào + đầu ra tối đa trong ngày (0 = không giới hạn). Riêng Dreaming 02:30 dùng khoảng 250.000 token; khuyến nghị 1.200.000–2.000.000 token/ngày.", false, "Agent"),
            T(GAgent, "agentChatMinRole", "Quyền tối thiểu được hỏi Trợ lý AI", "Supervisor", "Chọn một trong: Viewer (Xem), Office (Văn phòng), Supervisor (Tổ trưởng), Engineer (Kỹ thuật), Admin (Quản trị). Giá trị khác coi như Supervisor.", true, "Web"),
            I(GAgent, "agentChatDailyTokens", "Trần token hỏi đáp mỗi ngày", 300000, 0, 5000000, "token/ngày", "Giới hạn tổng token riêng cho tính năng Hỏi đáp Trợ lý AI mỗi ngày (0 = tắt hỏi đáp). Tách khỏi ngân sách cảnh báo / giao ca.", true, "Agent"),
            I(GAgent, "agentChatPerUserDaily", "Số câu hỏi tối đa mỗi người mỗi ngày", 30, 1, 500, "câu/ngày", "Giới hạn số câu hỏi mỗi tài khoản được gửi trong ngày (1–500 câu/ngày).", false, "Web"),
            T(GAgent, "agentProvider", "Nhà cung cấp AI cho MES Agent", "anthropic", "Chọn anthropic (Claude API – mặc định), gemini (Google Gemini API) hoặc mock (giả lập không tốn token).", false, "Agent"),
            T(GAgent, "agentModelLive", "Model xử lý sự kiện trực tiếp (Live)", "claude-haiku-5-5", "Model dùng khi phân tích dừng máy, lỗi PLC, leo thang (VD: claude-haiku-5-5 hoặc gemini-2.5-flash).", false, "Agent"),
            T(GAgent, "agentModelHandover", "Model viết biên bản bàn giao ca", "claude-haiku-5-5", "Model dùng khi tổng hợp biên bản giao ca 07:50 / 19:50 (VD: claude-haiku-5-5 hoặc claude-sonnet-5-5).", false, "Agent"),
            T(GAgent, "agentModelDreaming", "Model tổng hợp trí nhớ đêm (Dreaming 02:30)", "claude-opus-5-5", "Model chạy 1 lần/đêm lúc 02:30 để đúc kết kinh nghiệm sửa máy vào bộ nhớ Agent (VD: claude-opus-5-5 hoặc claude-sonnet-5-5).", false, "Agent"),
            T(GAgent, "agentDreamingEffort", "Mức suy nghĩ của Dreaming", "high", "Mức suy nghĩ (effort) của model Dreaming 02:30: low, medium, high hoặc xhigh. Cao hơn = đúc kết kỹ hơn nhưng tốn token hơn.", false, "Agent"),
            T(GAgent, "agentDreamingPhase2", "Dreaming tự điều tra bằng truy vấn SQL (giai đoạn 2)", "auto", "auto = tự bật khi đã có từ 7 ngày bản tóm tắt số liệu; on = luôn bật; off = tắt. Khi bật, Dreaming được tra các truy vấn chỉ-đọc định sẵn để kiểm chứng trước khi ghi nhớ và có phiên Dreaming sâu hằng tuần.", false, "Agent"),
            I(GAgent, "agentDeepDreamingWeekday", "Ngày chạy Dreaming sâu hằng tuần", 7, 0, 7, "thứ", "0 = tắt, 1 = Thứ Hai ... 7 = Chủ nhật. Chỉ có tác dụng khi giai đoạn 2 đang bật.", false, "Agent"),
            I(GAgent, "agentSummaryDriftPct", "Ngưỡng ▲/▼ trong bản tóm tắt ngày của Dreaming", 15, 5, 100, "%", "Chỉ số của máy lệch từ ngưỡng này so với trung bình 7 hoặc 30 ngày trước thì bản tóm tắt gắn dấu ▲/▼.", false, "Agent"),
            T(GAgent, "agentHandoverTimes", "Giờ tự động tạo biên bản bàn giao ca", "07:50,19:50", "Danh sách giờ định dạng HH:mm cách nhau dấu phẩy (VD: 07:50,19:50).", false, "Agent"),
            I(GAgent, "agentPollSec", "Chu kỳ quét hàng đợi sự kiện (Worker)", 12, 5, 300, "giây", "Khoảng thời gian giữa 2 lần Worker kiểm tra bảng dbo.AgentEventInbox (5–300 giây).", false, "Agent"),
            I(GAgent, "agentDebounceSec", "Thời gian gom sự kiện dừng máy liên tiếp", 45, 0, 600, "giây", "Chờ đủ số giây này sau lần lưu lý do dừng cuối cùng của cùng 1 máy để gom chung 1 lượt xử lý, tiết kiệm token.", false, "Agent"),
            I(GAgent, "agentWatcherSec", "Chu kỳ quét bất thường nền (Watcher)", 900, 60, 7200, "giây", "Chu kỳ kiểm tra dừng vụn, mất tín hiệu IO, lỗi PLC nghiêm trọng và leo thang dừng lâu (mặc định 900 giây = 15 phút).", false, "Agent"),
            I(GAgent, "agentOutboxCooldownMin", "Giãn cách gửi lại cảnh báo trùng", 60, 5, 1440, "phút", "Trong khoảng phút này không gửi lặp lại cùng một cảnh báo cho cùng máy.", false, "Agent"),
            I(GAgent, "agentMicroStopThreshold", "Ngưỡng cảnh báo dừng vụn (micro-stop)", 5, 2, 50, "lần/2h", "Số lần dừng ngắn bất thường của 1 máy trong 2 giờ gần nhất để Agent tự mở cảnh báo.", false, "Agent"),
            I(GAgent, "agentParamChurnThreshold", "Ngưỡng tra cứu tổng lần đổi thông số (AI tham khảo)", 25, 5, 500, "lần/2h", "Chỉ dùng khi AI tra cứu tổng số lần đổi thông số 2 giờ. Cảnh báo tự động dùng số đợt chỉnh khi đang chạy (bên dưới).", false, "Agent"),
            I(GAgent, "agentParamBurstGapMin", "Đổi thông số: khoảng cách tách đợt chỉnh", 5, 1, 60, "phút", "Các lần đổi thông số cách nhau ít hơn số phút này tính là 1 đợt chỉnh.", false, "Agent"),
            I(GAgent, "agentParamBurstThreshold", "Đổi thông số: số đợt chỉnh khi đang chạy để cảnh báo", 4, 2, 50, "đợt/2h", "Máy đang ra shot mà bị chỉnh từ số đợt này trở lên trong 2 giờ thì Trợ lý AI cảnh báo. Chỉnh lúc máy dừng/lỗi chỉ ghi vào bản giao ca.", false, "Agent"),
            I(GAgent, "agentParamRunShots15", "Đổi thông số: số shot 15 phút trước để coi là đang chạy", 3, 1, 50, "shot", "Lúc đổi thông số, máy có từ số shot này trong 15 phút trước thì coi là đang chạy.", false, "Agent"),
            I(GAgent, "alert_alarm_stale_min", "Bỏ qua alarm PLC đã kết thúc quá", 120, 10, 1440, "phút", "Lỗi PLC đã hết quá số phút này trước lúc quét sẽ không gửi cảnh báo lặp.", false, "Agent"),
            I(GAgent, "alert_resolve_stop_min", "Tự đóng cảnh báo dừng máy khi chạy lại liên tục", 15, 5, 240, "phút", "Cảnh báo dừng máy tự đóng (RESOLVED) khi máy đã chạy liên tục đủ số phút này.", false, "Agent"),
            I(GAgent, "alert_resolve_alarm_min", "Tự đóng cảnh báo lỗi PLC khi hết lỗi và chạy liên tục", 30, 5, 480, "phút", "Cảnh báo lỗi PLC (trừ pin yếu) tự đóng khi hết alarm và máy chạy liên tục đủ số phút này.", false, "Agent"),
            I(GAgent, "alert_resolve_battery_hours", "Tự đóng cảnh báo pin PLC yếu khi không tái diễn", 48, 1, 720, "giờ", "Cảnh báo pin PLC yếu tự đóng nếu không tái diễn alarm pin trong số giờ này (hoặc bấm Đã xử lý).", false, "Agent"),
            I(GAgent, "alert_resolve_stable_min", "Tự đóng cảnh báo thông số / dừng ngắn khi chạy ổn định", 60, 10, 480, "phút", "Cảnh báo dừng vụn, chỉnh thông số nhiều đợt hoặc chạy lại khác thông số chuẩn tự đóng khi chạy ổn định đủ số phút này.", false, "Agent"),
            T(GAgent, "agentDataDir", "Thư mục dữ liệu & log của MES Agent trên server", "C:\\InjectionMES\\MesAgent", "Thư mục chứa config.json và thư mục con logs\\ của MES Agent để đồng bộ cài đặt và đọc thống kê log lên web.", false, "Web"),
            B(GAgent, "agentSelfAuditEnabled", "Agent tự kiểm lỗi của chính nó", true, "Định kỳ quét cảnh báo trùng, lỗi lặp trong log, sự kiện kẹt; ghi thành Báo lỗi nguồn Agent để Quản trị xem.", false, "Agent"),
            I(GAgent, "agentSelfAuditIntervalMin", "Chu kỳ tự kiểm", 30, 10, 240, "phút", null, false, "Agent"),
            I(GAgent, "agentSelfAuditLogRepeat", "Số lần một lỗi lặp trong log để tạo hồ sơ", 5, 2, 100, "lần/giờ", null, false, "Agent"),
            T(GAgent, "agentSelfAuditLogIgnore", "Bỏ qua lỗi chứa (thiết bị/mạng)", "EW_SOCKET,lỗi socket,Kết nối thất bại,connection attempt failed,transport connection,Modbus exception,khung có dữ liệu,nonexistent network connection,network name is no longer available,semaphore timeout", "Tự kiểm đọc log Agent, Collector, Web; dòng lỗi chứa một trong các cụm này (cách nhau dấu phẩy) không tạo hồ sơ lỗi code.", false, "Agent"),
            B(GAgent, "agentSelfAuditAutoDismiss", "Tự đóng cảnh báo trùng", false, "Bật = Agent tự đóng (DISMISSED) các bản trùng, giữ bản đầu.", false, "Agent"),
            B(GAgent, "agentDriftEnabled", "Cảnh báo sớm thông số quá trình đang trôi", true, "Mỗi lượt quét so trung bình 30 phút cuối với khoảng trước đó (cửa sổ 2 giờ) khi máy đang chạy; vượt ngưỡng thì Agent đánh giá và cảnh báo.", false, "Agent"),
            I(GAgent, "agentDriftPct", "Ngưỡng trôi thông số", 10, 3, 100, "%", null, false, "Agent"),
            T(GAgent, "agentDriftParams", "Thông số theo dõi trôi (mẫu, cách nhau dấu phẩy)", "Temp*,Cushion_mm,InjPressPeak,HoldPressPeak,ChargeTime_s,InjTime_s,VpTime_s", "Tên thông số như trong dữ liệu máy; * = mọi ký tự.", false, "Agent"),
            I(GAgent, "agentDriftClusterMin", "Số máy cùng trôi để gộp thành cảnh báo chung", 3, 2, 20, "máy", null, false, "Agent"),

            // ---- Kế hoạch sản xuất (30/11/2026)
            T(GPlan, "khsxFile", "File / thư mục KHSX trên server (tự đọc ngay khi file thay đổi)", "", "Đường dẫn đầy đủ trên máy chủ, VD: D:\\KHSX\\KHSX.xlsx hoặc \\\\NAS\\KHSX\\KHSX.xlsx. Để trống = chỉ nhập trên web. File đang mở trong Excel vẫn đọc được.", false, "Web"),
            T(GPlan, "khsxSheet", "Tên sheet KHSX", "", "Để trống = sheet đầu tiên.", false, "Web"),
            I(GPlan, "khsxReloadMin", "Đọc lại file KHSX định kỳ", 5, 0, 1440, "phút", "Ngoài việc tự đọc ngay khi file thay đổi, cứ N phút đọc lại toàn bộ file (kể cả không đổi) và tự ghép lại khuôn. 0 = tắt.", false, "Web"),
            I(GPlan, "poSxMinShiftPct", "PO SX tối thiểu để chạy mã", 50, 0, 100, "% sản lượng 1 ca", "Khi nhập KHSX: mã có tổng PO Sản xuất cả tuần nhỏ hơn % này của sản lượng 1 ca (1 day working ÷ 2) thì chỉ bỏ mã khi KHSX không xếp máy ca nào trong tuần (PO SX = 0, không tự chia KH, không vào tiến độ / luật OEE); có xếp máy thì vẫn hiện tiến độ, gắn nhãn \"PO < ½ ca\". 0 = tắt.", false, "Web"),

            // ---- Khuôn & điều kiện đúc
            I(GMold, "moldChangeWarnMin", "Thời gian thay khuôn vàng từ", 60, 1, 1440, "phút", "Ở Phân tích → Thay khuôn (SMED): ngưỡng dự phòng tô vàng khi chưa dùng định mức theo cỡ máy.", true),
            I(GMold, "moldChangeBadMin", "Thời gian thay khuôn đỏ từ", 120, 1, 1440, "phút", "Ngưỡng dự phòng tô đỏ khi chưa dùng định mức theo cỡ máy.", true),
            I(GMold, "smedWindowBeforeMin", "SMED: cửa sổ tìm dừng trước lúc ghi lắp khuôn", 180, 30, 720, "phút", "Vì KTV thường thay xong mới bấm Lắp khuôn nên hệ thống tìm lần dừng thay khuôn lùi về trước tối đa số phút này.", false, "Web"),
            I(GMold, "smedWindowAfterMin", "SMED: cửa sổ tìm dừng sau lúc ghi lắp khuôn", 60, 15, 360, "phút", "Cửa sổ tìm lần dừng sau thời điểm ghi Lắp khuôn (phòng khi bấm trước khi máy chạy).", false, "Web"),
            I(GMold, "smedStableShots", "SMED: số shot liên tiếp để tính chạy ổn định", 10, 3, 50, "shot", "Số shot liền nhau đạt ngưỡng chu kỳ ổn định để chốt mốc StableShot.", false, "Web"),
            N(GMold, "smedCycleFactor", "SMED: hệ số chu kỳ ổn định so với chuẩn", 1.2, 1.05, 2.5, "lần", "Ngưỡng chu kỳ ổn định = max(hệ số này × chu kỳ chuẩn, 1,1 × trung vị chu kỳ thực).", false, "Web"),
            I(GMold, "smedStableHoldMin", "SMED: thời gian duy trì sau mốc ổn định", 5, 0, 60, "phút", "Sau shot đầu của chuỗi ổn định, máy phải chạy mà không có khoảng dừng > 3 phút trong khoảng thời gian này (tránh chốt sớm lúc bắn mẫu rồi dừng chờ QC). 0 = tắt.", false, "Web"),
            I(GMold, "smedLateLogMin", "SMED: ngưỡng gắn cờ ghi lắp khuôn trễ", 30, 5, 360, "phút", "Nếu giờ bấm Lắp khuôn trễ hơn Shot đầu vượt quá số phút này → gắn cờ Ghi trễ.", false, "Web"),
            I(GMold, "smedMaxPureStopMin", "SMED: trần dừng thay khuôn thuần (chống dính chờ KH)", 240, 60, 1440, "phút", "Khoảng trống shot dài hơn mức này mà không tách được lý do chờ ngoài khuôn → gắn cờ Dính chờ KH để không làm méo trung bình SMED.", false, "Web"),
            I(GMold, "smedTier1MaxTon", "SMED: mốc lực kẹp tối đa của Máy nhỏ", 100, 10, 1000, "Tấn", "Máy có ClampTon ≤ mức này áp dụng định mức SMED Máy nhỏ.", true, "Web"),
            I(GMold, "smedTier2MaxTon", "SMED: mốc lực kẹp tối đa của Máy trung", 220, 20, 2000, "Tấn", "Máy có ClampTon từ trên Máy nhỏ đến mức này áp dụng định mức Máy trung (máy chưa nhập lực kẹp cũng dùng mức này); lớn hơn là Máy lớn.", true, "Web"),
            I(GMold, "smedT1StopMin", "SMED Máy nhỏ: mục tiêu Dừng thay khuôn", 30, 5, 480, "phút", "Thời gian mục tiêu từ shot cuối khuôn cũ đến shot đầu khuôn mới cho máy nhỏ.", true, "Web"),
            I(GMold, "smedT1AdjMin", "SMED Máy nhỏ: mục tiêu Chỉnh máy", 15, 1, 240, "phút", "Thời gian mục tiêu từ shot đầu đến khi chạy ổn định cho máy nhỏ.", true, "Web"),
            I(GMold, "smedT2StopMin", "SMED Máy trung: mục tiêu Dừng thay khuôn", 45, 5, 480, "phút", "Thời gian mục tiêu dừng thay khuôn cho máy trung (và máy chưa khai lực kẹp).", true, "Web"),
            I(GMold, "smedT2AdjMin", "SMED Máy trung: mục tiêu Chỉnh máy", 20, 1, 240, "phút", "Thời gian mục tiêu chỉnh máy cho máy trung.", true, "Web"),
            I(GMold, "smedT3StopMin", "SMED Máy lớn: mục tiêu Dừng thay khuôn", 60, 5, 480, "phút", "Thời gian mục tiêu dừng thay khuôn cho máy lớn.", true, "Web"),
            I(GMold, "smedT3AdjMin", "SMED Máy lớn: mục tiêu Chỉnh máy", 30, 1, 240, "phút", "Thời gian mục tiêu chỉnh máy cho máy lớn.", true, "Web"),
            N(GMold, "smedBadFactor", "SMED: hệ số vượt mục tiêu tính màu đỏ", 1.25, 1.0, 3.0, "lần", "Tổng SMED > mục tiêu = vàng; > mục tiêu × hệ số này = đỏ (cần giải trình nguyên nhân).", true, "Web"),
            B(GMold, "smedAutoAssignReason", "Thay khuôn: tự động gán lý do dừng KHUONKH / KHUON", true, "Bật = khi ghi Lắp khuôn, tự gán KHUONKH (theo KH) hoặc KHUON (đột xuất) cho đoạn dừng chưa có lý do gần nhất; tuyệt đối không ghi đè lý do đã có.", false, "Web"),
            I(GMold, "smedAutoReasonMaxBackMin", "Thay khuôn: lùi tối đa khi tự gán lý do dừng", 60, 10, 360, "phút", "Chỉ tự gán cho lần dừng đang diễn ra hoặc kết thúc trong vòng số phút này trước giờ ghi Lắp khuôn.", false, "Web"),
            I(GMold, "smedAutoReasonMaxDurMin", "Thay khuôn: trần thời lượng lần dừng được tự gán", 240, 30, 720, "phút", "Khóa an toàn: nếu đoạn dừng chưa có lý do dài hơn mức này thì KHÔNG tự gán (tránh gộp thời gian đứng chờ không KH vào thay khuôn).", false, "Web"),
            I(GMold, "smedMaxBackdateMin", "Thay khuôn: ngưỡng ghi lùi giờ cần lý do", 120, 15, 1440, "phút", "Khi chọn giờ lắp/tháo lùi quá số phút này so với hiện tại → bắt buộc nhập lý do ghi lùi.", true, "Web"),
            B(GMold, "smedBlockBackdateSupervisor", "Thay khuôn: chặn Tổ trưởng/KTV ghi lùi quá ngưỡng", false, "Bật = chỉ Kỹ sư / Quản trị mới được ghi lùi quá smedMaxBackdateMin; Tắt = cho phép ghi khi nhập đủ lý do.", false, "Web"),
            I(GMold, "smedRunningGuardSec", "Thay khuôn: kiểm tra máy đang chạy trong N giây gần nhất", 120, 0, 600, "giây", "Nếu máy vừa có shot trong số giây này khi bấm thay khuôn theo giờ hiện tại → cảnh báo / chặn. 0 = tắt.", false, "Web"),
            B(GMold, "smedBlockWhenRunning", "Thay khuôn: chặn cứng khi máy đang chạy", false, "Bật = chặn không cho ghi khi máy vừa nổ shot; Tắt = hiện cảnh báo yêu cầu xác nhận.", false, "Web"),
            I(GMold, "moldDevShots", "Số đọc bộ đếm khuôn lệch shot máy: từ (shot)", 50, 0, 100000, "shot", "Số đọc bộ đếm khuôn lệch so với shot máy từ lần đọc trước: chỉ đưa vào Chờ xác nhận khi vượt CẢ ngưỡng shot này lẫn ngưỡng % bên dưới.", false),
            N(GMold, "moldDevPct", "Số đọc bộ đếm khuôn lệch shot máy: và từ (%)", 2, 0, 100, "%", "Ngưỡng tỉ lệ % đi kèm ngưỡng shot ở trên để phát hiện sai lệch bộ đếm khuôn.", false),
            I(GMold, "moldDevPlusShots", "Bộ đếm khuôn CAO hơn shot máy: cho phép đến (shot)", 500, 0, 100000, "shot", "Bộ đếm khuôn tăng cả khi đóng mở khuôn bằng tay nên thường cao hơn shot máy: lệch dương chỉ đưa vào Chờ xác nhận khi vượt CẢ ngưỡng shot này lẫn ngưỡng % bên dưới. Lệch âm dùng 2 ô phía trên.", false),
            N(GMold, "moldDevPlusPct", "Bộ đếm khuôn CAO hơn shot máy: và đến (%)", 20, 0, 1000, "%", "Ngưỡng % (so với shot máy) đi kèm ngưỡng shot ở trên cho lệch dương.", false),
            I(GMold, "moldDefaultMaint", "Chu kỳ PM khi khuôn chưa khai", 50000, 100, 10000000, "shot", "Áp dụng cho khuôn chưa nhập chu kỳ PM riêng. Ngưỡng báo Sắp hạn / Quá hạn chỉnh ở Hệ thống → Thông báo.", false, "SQL"),
            I(GMold, "moldCounterMinCycleSec", "PM: chu kỳ tối thiểu để kiểm số bộ đếm", 10, 1, 120, "giây", "Giữa 2 lần đọc bộ đếm khuôn, nếu số tăng nhiều hơn (số giây giữa 2 lần đọc ÷ giá trị này) thì coi là đọc sai và dùng shot máy cho đoạn đó khi tính % PM.", false, "SQL"),
            I(GMold, "moldNightFromHour", "Ca đêm bắt đầu lúc (giờ)", 20, 0, 23, "giờ", "Giờ bắt đầu tính ca đêm để kiểm tra cập nhật shot khuôn (kết hợp cùng giờ chốt sáng hôm sau).", false),
            I(GMold, "moldNightDeadlineHour", "Chốt cập nhật shot khuôn ca đêm trước (giờ)", 5, 1, 12, "giờ", "Đến giờ này mà khuôn đang lắp đã chạy từ ngưỡng shot tối thiểu trở lên kể từ lần chụp gần nhất nhưng chưa chụp lại → cảnh báo MOLD_NIGHT (tự bỏ qua ở ca đêm ngày nghỉ).", false),
            I(GMold, "moldNightMinShots", "Ca đêm: số shot tối thiểu từ lần chụp gần nhất để bắt chụp lại", 100, 1, 100000, "shot", "Từ lần đọc có ảnh gần nhất (hoặc Khuôn tháo shot / Shot hỏng) máy chạy từ số shot này trở lên thì trước giờ chốt ca đêm phải chụp lại bộ đếm; chạy ít hơn thì không yêu cầu.", false),
            B(GMold, "moldNightMissing", "Quá giờ chốt: tự tạo dòng \"Thiếu số\" cho khuôn chưa cập nhật", true, "Quá giờ chốt sáng hôm sau mà khuôn đã chạy đạt ngưỡng shot tối thiểu nhưng chưa chụp lại → tạo dòng \"Thiếu số\"; dòng tự đóng khi nhập số đọc sau đó.", false),
            I(GMold, "moldReadLimitShots", "Giới hạn shot giữa 2 lần chụp bộ đếm khuôn", 4000, 100, 1000000, "shot", "Tổng shot máy đếm từ lần chụp bộ đếm gần nhất đạt % ngưỡng ở Trang Thông báo (mặc định 90% = 3.600 shot) → cảnh báo chụp bộ đếm.", false),
            I(GMold, "condStableShots", "Điều kiện đúc: số shot chạy ổn định mới lưu phiên bản", 20, 1, 1000, "shot", "Đổi thông số rồi giữ nguyên chạy đủ số shot này mới lưu điều kiện mới; đổi liên tiếp khi chưa đủ shot (chạy thử) thì không lưu.", false, "SQL"),
            T(GMold, "moldOcrEngine", "Bộ đọc ảnh tag / bộ đếm khuôn (OCR)", "gemini", "Chọn bộ đọc: gemini (Gemini Vision API – mặc định), claude (Claude Vision API – Anthropic), openai_compat (Ollama / LM Studio / vLLM chạy offline trên server), local_cmd (lệnh/script OCR offline nội bộ), winocr (Windows OCR tích hợp sẵn).", false, "Web"),
            T(GMold, "moldOcrModel", "Model đọc ảnh tag / bộ đếm khuôn", "gemini-3.1-flash-lite-preview", "Tên model AI Vision (VD: gemini-3.1-flash-lite-preview cho Gemini; claude-sonnet-5-5 hoặc claude-haiku-5-5 cho Claude; qwen2.5vl:7b cho Ollama offline). Bỏ qua nếu dùng winocr/local_cmd.", false, "Web"),
            T(GMold, "moldOcrEndpoint", "Địa chỉ API / lệnh bộ OCR nội bộ", "", "Để trống = địa chỉ mặc định của Gemini / Claude. Khi chạy offline: nhập URL chuẩn OpenAI (VD http://127.0.0.1:11434/v1/chat/completions) hoặc lệnh local_cmd (dùng {file} thay đường dẫn ảnh).", false, "Web"),
            I(GMold, "moldOcrTimeoutSec", "Thời gian chờ đọc ảnh tag khuôn", 30, 5, 120, "giây", "Thời gian tối đa chờ bộ OCR trả kết quả cho mỗi ảnh chụp tag khuôn (5–120 giây).", false, "Web"),
            T(GMold, "moldOcrMediaRes", "Độ phân giải ảnh gửi AI (giảm chi phí)", "medium", "low ≈ 280 token/ảnh · medium ≈ 560 · high ≈ 1120 (mặc định Gemini 3). Thấp hơn = rẻ hơn nhưng có thể đọc kém số nhỏ. Để trống = mặc định của model.", false, "Web"),
            T(GMold, "moldOcrFallbackModels", "Model OCR dự phòng khi hết hạn mức", "gemini-3-flash-preview,gemini-3.1-flash-lite-preview,gemini-3.8-flash", "Danh sách model Gemini (cách nhau dấu phẩy) tự thử lần lượt khi model chính báo hết hạn mức (HTTP 429). Mỗi model có hạn mức miễn phí riêng. Để trống = không dùng dự phòng.", false, "Web"),
            I(GMold, "moldOcrDailyLimit", "Hạn mức mỗi API key × model mỗi ngày", 20, 0, 100000, "lượt", "Gói miễn phí Gemini: 20 lượt/ngày cho mỗi model (tính lại lúc 0h giờ Pacific ≈ 14–15h VN). MES tự đếm và chuyển sang model / key tiếp theo trước khi hết. 0 = không đếm.", false, "Web"),
            I(GMold, "moldOcrReserve", "Chuyển key/model khi còn lại", 2, 0, 100, "lượt", "Còn ≤ số lượt này thì chuyển sang cặp key × model kế tiếp (chừa phòng lượt dùng ngoài MES); hết mọi cặp mới dùng nốt phần chừa.", false, "Web"),
            I(GMold, "moldOcrRpm", "Số lượt tối đa mỗi phút mỗi key × model", 5, 0, 1000, "lượt/phút", "Gói miễn phí ~5 lượt/phút: đạt ngưỡng thì tạm dùng cặp khác trong phút đó. 0 = không giới hạn.", false, "Web"),
            N(GMold, "moldOcrBudgetUsd", "Trần chi phí AI OCR mỗi tháng (key trả phí)", 5, 0, 100000, "USD", "Tổng chi phí ước tính của các API key đã bật thanh toán trong tháng đạt mức này → tạm ngừng dùng key trả phí, quay về key miễn phí tới đầu tháng sau. 0 = không giới hạn.", false, "Web"),
            N(GMold, "moldOcrPriceIn", "Giá token đầu vào (ước tính chi phí)", 0.5, 0, 1000, "USD / 1 triệu token", "Giá Gemini cho token đầu vào (ảnh + prompt). Xem bảng giá ai.google.dev/pricing.", false, "Web"),
            N(GMold, "moldOcrPriceOut", "Giá token đầu ra (ước tính chi phí)", 3, 0, 1000, "USD / 1 triệu token", "Giá Gemini cho token đầu ra (kể cả token suy luận).", false, "Web"),
            I(GMold, "moldOcrDigits","Số chữ số màn bộ đếm khuôn", 7, 0, 12, "chữ số", "AI đọc được ít chữ số hơn số này → cảnh báo nghi thiếu số, không tự điền. 0 = tắt kiểm tra.", false, "Web"),
            I(GMold, "moldBigDevShots", "Hỏi lại khi số đếm khuôn lệch ước tính từ", 100000, 0, 100000000, "shot", "Số đếm nhập lệch ước tính từ mức này (thường do đọc / gõ thừa, thiếu chữ số) → hiện hộp hỏi xác nhận trước khi lưu. 0 = tắt.", false, "Web"),
            T(GMold, "qrMoldSuffix", "Số tem sau mã tài sản trên QR khuôn", "01,02,03,04,05,06,07,08,09", "Tem QR = mã tài sản + số tem (VD J40997 → J4099701, J4099702). Quét không khớp nguyên mã thì bỏ số tem ở cuối rồi tìm lại. Cách nhau dấu phẩy; ghi 0 = tắt.", false, "Web"),

            // ---- Lưu trữ dữ liệu (usp_PurgeOldData chạy 02:00; ảnh / giám sát / log do MesWeb – Collector tự dọn)
            I(GKeep, "keepShotDays", "Giữ dữ liệu shot", 730, 30, 3650, "ngày", "Dọn dữ liệu chi tiết từng shot cũ hơn số ngày này lúc 02:00 (dữ liệu tổng hợp OeeShift và ShotHour vẫn giữ).", false, "SQL"),
            I(GKeep, "keepShotParamsDays", "Giữ đủ thông số đo từng shot", 90, 7, 3650, "ngày", "Shot cũ hơn số ngày này chỉ giữ thông số đo (áp suất, đệm, nhiệt độ…) của 1 shot trong mỗi nhóm shot (xem mục dưới); dòng shot, bộ đếm khuôn, OEE vẫn giữ đủ. Dọn lúc 02:00.", false, "SQL"),
            I(GKeep, "shotParamsEvery", "Thông số shot cũ: giữ 1 shot trong mỗi", 30, 1, 1000, "shot", "Sau thời hạn trên, mỗi nhóm N shot liên tiếp của 1 máy chỉ giữ thông số của shot đầu nhóm. 1 = giữ đủ mọi shot (không tỉa).", false, "SQL"),
            I(GKeep, "keepSampleDays", "Giữ mẫu thông số mỗi phút", 90, 7, 3650, "ngày", "Dọn mẫu thông số đọc định kỳ mỗi phút cũ hơn số ngày này lúc 02:00 để tiết kiệm dung lượng DB.", false, "SQL"),
            I(GKeep, "keepEventDays", "Giữ trạng thái máy, cảnh báo, nhật ký thao tác", 730, 30, 3650, "ngày", "Dọn lịch sử StatusEvent, AlarmLog và AuditLog cũ hơn số ngày này lúc 02:00.", false, "SQL"),
            I(GKeep, "keepNotifyDays", "Giữ thông báo đã hết sự cố", 90, 7, 3650, "ngày", "Dọn các thông báo đẩy đã kết thúc sự cố cũ hơn số ngày này lúc 02:00.", false, "SQL"),
            I(GKeep, "keepCollectorLogDays", "Giữ nhật ký Collector trong DB", 90, 7, 3650, "ngày", "Dọn log hoạt động nội bộ của dịch vụ Collector trong DB cũ hơn số ngày này lúc 02:00.", false, "SQL"),
            N(GKeep, "photoKeepYears", "Giữ ảnh (bộ đếm, check sheet, lỗi đúc)", 3, 0.5, 20, "năm", "Ảnh chụp cũ hơn số năm này sẽ tự xóa định kỳ; riêng ảnh vùng số phục vụ OCR (_so.jpg) luôn giữ vĩnh viễn.", false, "Web"),
            I(GKeep, "commKeepDays", "Giữ số liệu giám sát truyền thông / máy chủ", 45, 7, 730, "ngày", "Dọn dữ liệu thống kê truyền thông máy đúc (CommStat) và sức khỏe máy chủ (SysStat) cũ hơn số ngày này.", false, "Web"),
            I(GKeep, "backupKeepBak", "Giữ bản sao lưu gốc (.bak)", 2, 1, 30, "bản", "Số bản .bak (chưa nén) mới nhất giữ trên server; bản .bak cũ hơn sẽ bị xóa khi đã có bản .7z cùng tên kiểm tra đạt. Bản .7z vẫn giữ theo số ngày ở trang Sao lưu.", false, "Web"),
            I(GKeep, "logFileDays", "Giữ file nhật ký (web, Collector)", 30, 3, 365, "ngày", "Xóa file log văn bản trong thư mục logs của Web và Collector cũ hơn số ngày này.", false, "Web"),
            I(GKeep, "shotReportKeepDays", "Giữ file báo cáo shot khách hàng", 90, 7, 3650, "ngày", "Xóa file Excel báo cáo shot khách hàng cũ hơn số ngày này; luôn giữ lại bản mới nhất của mỗi khách.", false, "Web"),

            // ---- Ngưỡng màu – Truyền thông máy đúc (chỉ hiển thị ở Giám sát truyền thông)
            N(GComm, "commUpWarn", "Kết nối 24 giờ – vàng dưới", 99, 0, 100, "%", "Tỉ lệ thời gian máy kết nối ổn định 24 giờ qua dưới mức này sẽ tô vàng.", true),
            N(GComm, "commUpBad", "Kết nối 24 giờ – đỏ dưới", 95, 0, 100, "%", "Tỉ lệ thời gian kết nối 24 giờ qua dưới mức này sẽ tô đỏ và đánh giá Kém.", true),
            N(GComm, "commLossWarn", "Mất gói ping – vàng trên", 2, 0, 100, "%", "Tỉ lệ mất gói ping mạng tới máy đúc vượt mức này sẽ tô vàng.", true),
            N(GComm, "commLossBad", "Mất gói ping – đỏ trên", 10, 0, 100, "%", "Tỉ lệ mất gói ping mạng tới máy đúc vượt mức này sẽ tô đỏ.", true),
            I(GComm, "commReadWarnMs", "Độ trễ đọc TB – vàng trên", 300, 1, 60000, "ms", "Thời gian đọc trung bình từ máy đúc vượt ngưỡng này (ms) sẽ tô vàng.", true),
            I(GComm, "commReadBadMs", "Độ trễ đọc p95 – đỏ trên", 1000, 1, 60000, "ms", "Độ trễ đọc mức p95 (95% số lần đọc) vượt ngưỡng này (ms) sẽ tô đỏ.", true),
            N(GComm, "commFailWarnPct", "Lỗi đọc – vàng trên", 1, 0, 100, "%", "Tỉ lệ lần đọc PLC thất bại trong 24 giờ vượt mức này sẽ tô vàng.", true),
            N(GComm, "commFailBadPct", "Lỗi đọc – đỏ trên", 5, 0, 100, "%", "Tỉ lệ lần đọc PLC thất bại trong 24 giờ vượt mức này sẽ tô đỏ.", true),
            I(GComm, "commOutWarn", "Mất kết nối trong 24 giờ – vàng từ", 3, 1, 1000, "lần", "Số lần đứt kết nối với máy đúc trong 24 giờ từ mức này trở lên sẽ tô vàng.", true),
            I(GComm, "commDataOldSec", "Dữ liệu máy cũ (đỏ) sau", 120, 10, 86400, "giây", "Thời gian kể từ lần máy cập nhật dữ liệu gần nhất vượt quá số giây này sẽ báo đỏ Dữ liệu cũ.", true),

            // ---- Ngưỡng màu – Máy chủ (chỉ hiển thị ở Giám sát → Máy chủ)
            I(GSrv, "srvCpuWarn", "CPU – vàng trên", 70, 1, 100, "%", "Mức sử dụng CPU máy chủ vượt tỉ lệ % này sẽ tô vàng.", true),
            I(GSrv, "srvCpuBad", "CPU – đỏ trên", 90, 1, 100, "%", "Mức sử dụng CPU máy chủ vượt tỉ lệ % này sẽ tô đỏ.", true),
            I(GSrv, "srvRamWarn", "RAM – vàng trên", 80, 1, 100, "%", "Mức sử dụng RAM máy chủ vượt tỉ lệ % này sẽ tô vàng.", true),
            I(GSrv, "srvRamBad", "RAM – đỏ trên", 90, 1, 100, "%", "Mức sử dụng RAM máy chủ vượt tỉ lệ % này sẽ tô đỏ.", true),
            I(GSrv, "srvDiskCWarnGB", "Ổ C còn trống – vàng dưới", 50, 1, 100000, "GB", "Dung lượng trống ổ C (hệ điều hành & SQL) dưới mức này (GB) sẽ tô vàng.", true),
            I(GSrv, "srvDiskCBadGB", "Ổ C còn trống – đỏ dưới", 20, 1, 100000, "GB", "Dung lượng trống ổ C dưới mức này (GB) sẽ tô đỏ và kích hoạt cảnh báo đầy ổ đĩa.", true),
            I(GSrv, "srvDiskDataWarnGB", "Ổ dữ liệu còn trống – vàng dưới", 100, 1, 100000, "GB", "Dung lượng trống ổ lưu sao lưu & ảnh (D:/E:) dưới mức này (GB) sẽ tô vàng.", true),
            I(GSrv, "srvDiskDataBadGB", "Ổ dữ liệu còn trống – đỏ dưới", 20, 1, 100000, "GB", "Dung lượng trống ổ lưu sao lưu & ảnh dưới mức này (GB) sẽ tô đỏ.", true),
            I(GSrv, "srvSqlWarnMs", "SQL trả lời – vàng trên", 50, 1, 60000, "ms", "Thời gian phản hồi truy vấn kiểm tra SQL Server vượt mức này (ms) sẽ tô vàng.", true),
            I(GSrv, "srvSqlBadMs", "SQL trả lời – đỏ trên", 200, 1, 60000, "ms", "Thời gian phản hồi SQL Server vượt mức này (ms) sẽ tô đỏ.", true),
            I(GSrv, "srvWebWarnMs", "Web trả lời – vàng trên", 300, 1, 60000, "ms", "Thời gian phản hồi máy chủ MesWeb vượt mức này (ms) sẽ tô vàng.", true),
            I(GSrv, "srvWebBadMs", "Web trả lời – đỏ trên", 1000, 1, 60000, "ms", "Thời gian phản hồi máy chủ MesWeb vượt mức này (ms) sẽ tô đỏ.", true),
            I(GSrv, "srvCollectorWarnSec", "Collector ghi dữ liệu cách đây – vàng trên", 120, 1, 86400, "giây", "Khoảng thời gian kể từ lần Collector ghi dữ liệu gần nhất vượt mức này (giây) sẽ tô vàng.", true),
            I(GSrv, "srvCollectorBadSec", "Collector ghi dữ liệu cách đây – đỏ trên", 300, 1, 86400, "giây", "Khoảng thời gian kể từ lần Collector ghi dữ liệu gần nhất vượt mức này (giây) sẽ tô đỏ.", true),

            // ---- Đăng nhập & bảo mật
            I(GSec, "sessionHours", "Không thao tác quá số giờ này phải đăng nhập lại", 12, 1, 720, "giờ", "Phiên làm việc tự hết hạn nếu không thao tác quá số giờ này; thiết bị có \"Ghi nhớ đăng nhập\" sẽ tự vào lại.", false),
            I(GSec, "rememberDays", "Ghi nhớ đăng nhập trên thiết bị", 30, 0, 365, "ngày", "Số ngày giữ trạng thái tự động đăng nhập trên trình duyệt/app (0 = tắt ghi nhớ đăng nhập).", true),
            I(GSec, "loginMaxFails", "Khoá đăng nhập sau số lần sai mật khẩu", 5, 3, 50, "lần", "Số lần nhập sai mật khẩu liên tiếp tối đa trong khoảng phút bên dưới trước khi tạm khoá đăng nhập.", false),
            I(GSec, "loginWindowMin", "Khoá đăng nhập: đếm số lần sai trong khoảng", 15, 1, 1440, "phút", "Khung thời gian (phút) tính dồn các lần nhập sai mật khẩu của quy tắc khoá ở trên.", false),
            I(GSec, "loginLockMin", "Thời gian khoá đăng nhập khi sai quá ngưỡng", 5, 1, 1440, "phút", "Số phút tạm chặn đăng nhập sau khi nhập sai mật khẩu vượt số lần cho phép.", false),
            I(GSec, "pwMinLen", "Mật khẩu tối thiểu", 8, 6, 64, "ký tự", "Độ dài ký tự tối thiểu bắt buộc khi Quản trị tạo tài khoản hoặc người dùng đổi mật khẩu.", true),
            B(GSec, "pwNeedMix", "Mật khẩu phải có cả chữ và số", true, "Bật = mật khẩu bắt buộc chứa ít nhất 1 chữ cái và 1 chữ số để tăng an toàn.", true),
            B(GSec, "pwBlockWeak", "Chặn mật khẩu dễ đoán", true, "Bật = không cho đặt mật khẩu chứa tên đăng nhập, toàn 1 ký tự lặp lại, dãy số / phím liên tiếp hoặc nằm trong danh sách mật khẩu phổ biến (12345678, password, abc12345, admin123…).", true),
            B(GSec, "vpnRestrict", "Truy cập từ ngoài mạng công ty (VPN / 4G) chỉ cho tài khoản được tick \"Cho dùng VPN\"", true, "Tắt = ai cũng đăng nhập được từ ngoài nếu vào được mạng. Bật = chỉ tài khoản được tick ở Quản trị → Người dùng.", false),
            B(GSec, "loginHttpsOutside", "Từ ngoài mạng công ty chỉ được đăng nhập qua HTTPS", true, "Bật = máy ở ngoài (VPN / 4G / Internet) vào bằng http:// sẽ bị từ chối, phải dùng https://…:8443 để mật khẩu không đi trên mạng dạng chữ thường.", false),
            B(GSec, "loginAlert", "Báo Quản trị khi có dấu hiệu dò mật khẩu hoặc đăng nhập từ ngoài lần đầu", true, "Gửi thông báo (chuông + đẩy nếu đã bật) tới mọi tài khoản Quản trị khi một tài khoản / địa chỉ bị khóa do sai mật khẩu nhiều lần, hoặc khi một tài khoản đăng nhập từ địa chỉ ngoài mạng công ty chưa từng dùng trong 90 ngày.", false),
            T(GSec, "lanExtra", "Dải mạng nội bộ thêm (ngoài 192.168.x, 10.x, 172.16-31.x)", "", "Dạng CIDR như 100.64.0.0/10, cách nhau dấu phẩy (chỉ nhập nếu có dải LAN riêng; để trống nếu không cần).", false),

            // ---- Check sheet thiết bị
            I(GCs, "csFix5sHours", "Hạn khắc phục lỗi 5S (Check sheet thiết bị)", 24, 1, 720, "giờ", "Số giờ tối đa cho phép xử lý xong việc 5S_TECH từ lúc phát hiện NG trước khi báo quá hạn.", false, "Web"),
            I(GCs, "csFastSec", "Đánh dấu điền nhanh giữa 2 đối tượng", 20, 1, 600, "giây", "Hai phiếu liên tiếp của cùng người trong nhóm Check sheet thiết bị có giờ thiết bị cách nhau dưới số giây này sẽ gắn cờ IsFast.", false, "Web"),
            B(GCs, "csSkipStopped", "Không bắt buộc kiểm máy dừng", true, "Check sheet thiết bị: máy không ra shot trong ca thì không tính vào số điểm phải kiểm và không báo trễ.", false, "Web"),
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

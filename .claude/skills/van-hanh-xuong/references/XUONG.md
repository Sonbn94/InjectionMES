# Hiện trạng xưởng & cấu hình vận hành InjectionMES

Nguồn đối chiếu: `Database/*.sql`, `src/InjectionCollector/Core/SysSettings.cs`, `TaiLieu/TINH_NANG.md`, `TaiLieu/HUONG_DAN_TV.md`, `TaiLieu/TIEP_TUC.md`.

## 1. Ca làm việc & lịch sản xuất

- **Dữ liệu seed mặc định** (`Database/03_SeedData.sql`, bảng `dbo.Shift` và `dbo.ShiftBreak`):

| Tên ca | Giờ bắt đầu | Giờ kết thúc | Giờ nghỉ trong ca (`ShiftBreak`) | Ghi chú |
| --- | :---: | :---: | --- | --- |
| Ca ngày | `08:00` | `20:00` | `Nghỉ trưa`: `12:00` – `13:00` | Ca trong ngày |
| Ca đêm | `20:00` | `08:00` | `Nghỉ đêm`: `00:00` – `01:00` | Ca qua đêm (`EndTime <= StartTime`) |

- **Tổ / kíp (08/12/2026, nguồn: anh Sơn):** 2 tổ, mỗi tổ ~9 người do 1 trưởng ca phụ trách. 2 tổ **luân phiên 2 tuần ca ngày – 2 tuần ca đêm**; thỉnh thoảng kéo dài hoặc hoãn chuyển ca (không cố định lịch). Danh sách người theo tổ: `RiengTuNHAN_SU.md`. MES chưa lưu tổ (đang lên phương án).
- **Số liệu ca thực tế hiện hành**: đo bằng `CongCu/VanHanh/DoHienTrang.sql` (khối `Ca làm việc & giờ nghỉ`), vì dữ liệu thực tế có thể đã sửa từ `#catalog` (trước đây từng ghi nhận `ShiftBreak` để trống).
- **Lịch nghỉ mặc định** (`SysSettings.cs` & `53_LichSanXuat_OeeChuNhat.sql`):
  - Mặc định nghỉ Chủ nhật: `sundayDayOff = true` (ca ngày CN) và `sundayNightOff = true` (ca đêm CN: `20:00 CN → 08:00 T2`); **không ảnh hưởng** Ca đêm Thứ 7 (`20:00 T7 → 08:00 CN`).
  - Ngoại lệ (Chủ nhật đi làm cả ngày/từng ca hoặc ngày Lễ nghỉ) lưu tại `dbo.WorkCalendar` (sửa ở `#catalog` → *Lịch sản xuất*).
  - Tăng ca lẻ trong ngày nghỉ (`holidayAutoOvertime = true`): máy chạy đạt tối thiểu `holidayOtMinMin = 15 phút` và `holidayOtMinShots = 20 shot` (theo giờ: `holidayOtHourMinMin = 10 phút`) vẫn được tính OEE riêng.

## 2. Phân loại máy & cấu trúc thu thập

Cấu trúc lưu tại `dbo.Machine` liên kết `dbo.MachineTemplate` qua `TemplateCode` (từ SQL 39, cột `Protocol`, `PollIntervalMs`, `ConfigJson` trên `dbo.Machine` đã bỏ và chuyển sang `dbo.MachineTemplate`):

| Trường / Bảng | Ý nghĩa phân loại | Nơi tra cứu |
| --- | --- | --- |
| `Machine.Brand` | Hãng máy đúc (`FANUC`, `SUMITOMO`, …) | `#catalog` → *Máy*, hoặc `DoHienTrang.sql` |
| `Machine.Area` | Dãy / khu vực xưởng (tạo tab khu vực `.zonetabs` ở `#overview`) | `#catalog` → *Máy*, hoặc `DoHienTrang.sql` |
| `Machine.ScrewDiameter` | Đường kính trục vít (mm, chuẩn `D36`; dùng bù áp suất FOCAS) | `#catalog` → *Máy* |
| `Machine.Enabled` | `1` = đang bật thu thập, `0` = tắt | `#catalog` → *Máy*, hoặc `DoHienTrang.sql` |
| `MachineTemplate.Protocol` | Giao thức thu thập: `Focas` (FANUC ROBOSHOT cổng 8193), `SumitomoIII` (Sumitomo iii-System pIjCom v3.40), `Euromap63` (chia sẻ thư mục/FTP), `ModbusIO` (I/O Modbus TCP cổng 502), `None` / `NULL` (chưa thu thập) | `#catalog` → *Mẫu cấu hình máy*, hoặc `DoHienTrang.sql` |
| `MachineLive` | Trạng thái sống (`0` Mất kết nối, `1` Chạy, `2` Dừng, `3` Lỗi) và lần cập nhật cuối `LastUpdate` | `DoHienTrang.sql` (đếm máy có dữ liệu trong 24h) |

- **Số liệu máy thực tế (đo 02/12/2026, `DoHienTrang.sql`)**: 37 máy, cả 37 đang bật và có dữ liệu 24 h, 27 máy có shot trong 24 h.

| Hãng | Giao thức | Dãy A | Dãy B | Tổng |
|---|---|---:|---:|---:|
| FANUC | Focas | 16 | 6 | 22 |
| NIIGATA | Focas | 4 | – | 4 |
| HAITAIN | Focas | – | 2 | 2 |
| ONGO | Focas | – | 1 | 1 |
| SUMITOMO | SumitomoIII | 2 | 6 | 8 |
| **Tổng** | | **22** | **15** | **37** |

## 3. Thiết bị hiển thị & truy cập

| Thiết bị | Cách kết nối & chế độ dùng | Nội dung / trang chính | Ghi chú vận hành |
| --- | --- | --- | --- |
| **TV Andon** | PC nối TV mở Chrome `--kiosk` tới Grafana cổng `3000` (không cần đăng nhập `[auth.anonymous]`), tự làm mới 10 giây | Playlist tự xoay (`Scripts/TaoPlaylistGrafana.ps1`, 30s/màn): *5. Andon TV* (`mes-andon`) → *0. Sơ đồ xưởng* (`mes-floor`) → *1. Tổng quan* (`mes-overview`) → *4. Check sheet* (`mes-checksheet`) | Chạy bằng Startup Windows, tắt chế độ ngủ màn hình; TV chỉ xem, sửa dashboard qua tài khoản admin Grafana |
| **Tablet tại máy** | Trình duyệt mở `https://192.168.70.250:8443` (hoặc `http://192.168.70.250:8080`) | Giao diện 761–820 px (menu trên): `#overview`, `#machine`, `#downtime`, `#molds`, `#moldshot`, `#checksheet`, `#rejects` | Phù hợp thao tác trực tiếp tại dãy máy |
| **Điện thoại PWA** | Mở `https://192.168.70.250:8443` (Wi-Fi nội bộ) hoặc `https://100.111.198.54:8443` (4G qua Tailscale VPN nếu bật `VpnAccess`), cài chứng chỉ & *Thêm vào màn hình chính* | Thanh dưới 5 nút (`Tổng quan`, `Lý do dừng`, `Quét QR`, `Shot khuôn`, `Menu`); quét QR có khung ngắm, chụp ảnh đóng dấu thời gian, nhận thông báo đẩy Web Push | iPhone cần iOS ≥ 16.4; Android dùng Chrome; bắt buộc HTTPS `:8443` để có khung quét QR & push |
| **PC văn phòng** | Trình duyệt Chrome/Edge/Firefox mở `http://192.168.70.250:8080` (hoặc `:8443` sau khi cài `CaiChungChi_MES.bat`) và Grafana `:3000` | Menu bên trái 8 nhóm: tra cứu thông số, phân tích sản xuất, báo cáo shot KH, KHSX, danh mục, quản trị hệ thống, xuất Excel/CSV | Ghi nhớ đăng nhập mặc định `30 ngày` (`rememberDays`), tự khóa phiên khi không thao tác `12 giờ` (`sessionHours`) |

## 4. Dịch vụ & tác vụ chạy nền (`SysSettings.cs`, `TINH_NANG.md`)

- **Windows Services trên server**: `InjectionCollector` (`x86`), `MesWeb` (`AnyCPU`, HTTP `8080`/80 & HTTPS `8443`), `MSSQL$SQLEXPRESS01` (cổng `14330`, DB `MES` bật RCSI), `Grafana` (cổng `3000`).

| Tác vụ nền | Nơi chạy | Thời điểm / Chu kỳ mặc định | Khóa cấu hình (`SysSettings.Defs` / WebSetting) | Ghi chú |
| --- | --- | --- | --- | --- |
| Đọc trạng thái & shot máy đúc | `InjectionCollector` | Mỗi `1000 ms` (`PollIntervalMs` trong mẫu) | `runWindowFactor=2`, `runWindowMinSec=30`, `runWindowNoStdSec=120`, `recoverMaxShots=20000` | Đọc thông số cài đặt/theo dõi mỗi `SetpointIntervalSec` (mặc định `5 giây`); đổi `SysSettings` áp dụng sau `~1 phút` |
| Ghi mẫu thông số định kỳ & `ParamCurrent` | `InjectionCollector` | Mẫu mỗi `60 giây`; `ParamCurrent` mỗi `~30 giây` | `SampleIntervalSec=60` | Bỏ `Sample` cũ hơn `keepSampleDays` |
| Tính OEE theo ca & Shot theo giờ | `InjectionCollector` / `MesWeb` | Collector tính `usp_CalcOee` mỗi `5 phút`; Web tính `ShotHour` mỗi `5 phút` | `oeeIntervalMin=5`, `oeeGoodPct=85`, `oeeWarnPct=60` | Tính tức thì khi gán lý do dừng, nhập lỗi hoặc đổi Lịch sản xuất |
| Tự nối lý do dừng | SQL (`usp_InheritStopReason`) | Chạy tự động đầu `usp_CalcOee` / `usp_CalcShotHour` | `dtIncludeOffline=true`, `dtInheritMaxDays=30`, `runSec=120` | Tách lần dừng khi máy chạy liên tục ≥ `120 giây` |
| Tự gán lý do dừng ngắn / không có KHSX | `MesWeb` | Khi gom nhóm / phát sinh lần dừng | `minMinutes=15` (`Downtime`), `dtShortReason=DUNGNGAN`, `dtAutoCalendar=true`, `dtAutoNoShotHours=12`, `dtAutoLongHours=24` | `dtPendingShiftOnly=true`: chỉ nhắc lần dừng ca hiện tại |
| Đồng bộ file Excel KHSX | `MesWeb` | Tự đọc ngay khi file đổi + định kỳ mỗi `5 phút` | `khsxFile` *(chưa đặt mặc định)*, `khsxSheet`, `khsxReloadMin=5` | Tự đọc lại toàn bộ và tự ghép lại khuôn |
| Tự chụp phiên bản Điều kiện đúc | `MesWeb` → `usp_MoldConditionSnapshot` | Mỗi `60 giây` | `condStableShots=20` | Lưu khi đổi thông số ổn định ≥ `20 shot` và không đổi tiếp trong `2 phút` |
| Giám sát truyền thông & máy chủ | `InjectionCollector` + `MesWeb` | Ghi `CommStat` / `SysStat` mỗi `1 phút` | `commDataOldSec=120`, `srvCollectorBadSec=300` | Giữ `commKeepDays=45 ngày` |
| Kiểm tra thông báo đẩy & ca đêm khuôn | `MesWeb` (`Notify.cs`) | Quét sự kiện mỗi `30 giây` | `moldNightFromHour=20`, `moldNightDeadlineHour=8`, `moldNightMissing=true`, `holidaySkipNotify=true` | Bỏ qua cảnh báo dừng lâu/mất KN/thiếu shot đêm/check sheet trễ trong ca nghỉ |
| Tự tạo báo cáo shot khách hàng | `MesWeb` (`ShotReport.cs`) | Mỗi ngày sau giờ chốt (mặc định `08:00`) | Cấu hình riêng ở `#shotreport` → *Cài đặt* | Chỉ tự tạo khi Quản trị đã nạp file gốc của khách; giữ `shotReportKeepDays=90 ngày` |
| Dọn dữ liệu DB & file cũ | SQL (`usp_PurgeOldData`) + `MesWeb` / `Collector` | SQL chạy lúc `02:00` mỗi đêm | `keepShotDays=730`, `keepSampleDays=180`, `keepEventDays=730`, `keepNotifyDays=90`, `keepCollectorLogDays=90`, `photoKeepYears=3`, `logFileDays=30` | Ảnh cắt vùng số OCR (`_so.jpg`) giữ vĩnh viễn |
| Sao lưu cơ sở dữ liệu | Windows Task + `MesWeb` (`#backup`) | Windows Task `02:00` mỗi đêm (giữ 30 ngày); lịch web mặc định TẮT | `backupLateHours=26` (báo quá hạn ở Giám sát máy chủ) | Quá `26 giờ` chưa có bản sao lưu mới → tô đỏ + thông báo sự cố `SYSTEM` |
| Làm mới giao diện web | Trình duyệt | Tổng quan mỗi `10 giây`; số đỏ menu mỗi `2 phút` | `overviewRefreshSec=10` | — |

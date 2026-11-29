# Kiến trúc hệ thống & Quy ước lập trình InjectionMES

Tài liệu tham chiếu cho skill `injection-mes`, đối chiếu trực tiếp từ mã nguồn
`C:\InjectionMES`.

---

## 1. Kiến trúc tổng thể & Tech Stack

- **Solution**: `C:\InjectionMES\InjectionMES.sln` (Visual Studio format, `Debug|x86` &
  `Release|x86`).
- **0 NuGet / 0 thư viện ngoài** trên toàn bộ C# và JavaScript — hệ thống vận hành hoàn
  toàn offline trong mạng nội bộ xưởng.
- **2 Windows Services C#** (`.NET Framework 4.8` thực tế trong `.csproj` — dù tài liệu
  cũ từng ghi `4.7`, `LangVersion 7.3`):
  1. `src\InjectionCollector\InjectionCollector.csproj`
     - Xuất ra: `bin\Release\Collector\InjectionCollector.exe` → triển khai tại
       `C:\InjectionMES\Collector\`.
     - **BẮT BUỘC `PlatformTarget=x86`** vì thư viện FANUC FOCAS2
       (`src\InjectionCollector\lib\Fwlib32.dll`, `fwlibe1.dll`) là DLL 32-bit.
  2. `src\MesWeb\MesWeb.csproj`
     - Xuất ra: `bin\Release\Web\MesWeb.exe` + `wwwroot\` → triển khai tại
       `C:\InjectionMES\Web\`.
     - `PlatformTarget=AnyCPU` (`Prefer32Bit=false`), dùng `HttpListener` tự chứa (không
       cần IIS).
     - Link dùng chung 3 file từ Collector: `Core\MiniJson.cs`, `Core\PasswordFile.cs`,
       `Core\SysSettings.cs`.
- **Công cụ phụ trợ**: `src\FanucMatcher` (WinForms chỉ đọc FOCAS2 để dò/so khớp địa chỉ
  PMC theo `DiaChi.csv`).
- **Frontend (`src\MesWeb\wwwroot\` ↔ đồng bộ 1:1 với `Web\wwwroot\`)**:
  - `index.html`, `app.js` (~6.476 dòng, Vanilla JS `'use strict'`, tạo DOM qua `h()` /
    `textContent` chống XSS, Tabler SVG icons nhúng trong đối tượng `TI` sinh bởi
    `Scripts\TaoIconTabler.py`), `app.css`, `jsQR.js` (quét QR client-side), `sw.js`
    (PWA Service Worker + Web Push), `manifest.webmanifest`, `huongdan.html`.
- **Database**:
  - **SQL Server 2025 Express**, instance **`.\SQLEXPRESS01`** (`MSSQL$SQLEXPRESS01`),
    TCP cổng cố định **`14330`**, Mixed Mode.
  - **CẢNH BÁO**: **KHÔNG dùng `.\SQLEXPRESS` cổng `1433`** (đó là SQL Server 2005 của
    phần mềm chấm công Wise Eye).
  - Database `MES`, `RECOVERY SIMPLE`, đã bật **`READ_COMMITTED_SNAPSHOT ON`**
    (`Database\40_RcsiDonDuLieu.sql`), lưu **giờ địa phương UTC+7** (`SE Asia Standard Time`;
    Grafana đổi giờ qua `dbo.fn_ToLocal` / `dbo.fn_ToUtc`).
- **3 tài khoản SQL & Cơ chế mật khẩu**:
  - File bí mật duy nhất: `C:\InjectionMES\MatKhau.txt` (gitignored; cấu trúc mẫu xem
    `C:\InjectionMES\MatKhau.mau.txt` với 3 khóa `COLLECTOR=`, `APP=`, `GRAFANA=`, độ dài
    8–64 ký tự `[A-Za-z0-9@#_.-]`).
  - `PasswordFile.Apply()` tự tìm `MatKhau.txt` từ thư mục `.exe` đi ngược tối đa 3 cấp
    thư mục cha → **không bao giờ** ghi mật khẩu thật vào `App.config` hay
    `Grafana\provisioning\datasources\mes-mssql.yaml` (chỉ giữ placeholder
    `XEM_FILE_MatKhau.txt` / `__MK_GRAFANA__`).
  - `mes_collector`: `db_datareader` + `db_datawriter` + `EXECUTE ON SCHEMA::dbo`.
  - `mes_app`: quyền tối thiểu (`SELECT` toàn `dbo` + `EXEC usp_CalcOee` + ghi danh mục /
    nhập tay; **KHÔNG** sửa/xóa `Shot`, `ParamChange`, `AlarmLog`).
  - `mes_grafana`: chỉ đọc (`db_datareader`).
  - Backup/Restore trong `BackupApi` chạy bằng tài khoản Windows `NT AUTHORITY\SYSTEM`
    của Windows Service.
- **Grafana, TemQR & Hạ tầng `MES-SERVER`**:
  - Grafana OSS 13.3.1 cổng `3000` (`C:\Program Files\GrafanaLabs\grafana`), datasource
    `Grafana\provisioning\datasources\mes-mssql.yaml` (`localhost:14330`), dashboards
    `Grafana\dashboards\*.json` (tên chuẩn `^\d\d-[a-z0-9-]+\.json$`).
  - TemQR: sinh tem qua `QRGEN` trong `app.js`, file sẵn `TemQR\TemQR_Khuon_*.pdf/.xlsx`,
    tra cứu qua `src\MesWeb\Qr.cs`.
  - Mạng `MES-SERVER`: LAN văn phòng `192.168.70.250` (HTTP `:80`/`:8080`, HTTPS
    `:443`/`:8443`), LAN máy đúc `192.168.10.10`, Tailscale VPN `100.111.198.54`.
  - Ổ dữ liệu chọn tự động qua `Scripts\OLuuTru.ps1` (ưu tiên `E:` → `D:` → ổ cố định
    khác → `C:`, bỏ qua USB): hiện tại `D:\MES_Backup`, `D:\MES_Anh\<Mục>\yyyy\MM`,
    `D:\MES_BaoCaoShot`.

---

## 2. Bản đồ file nguồn lõi

### A. `src\InjectionCollector\`
- `Program.cs`: Windows Service `InjectionCollector` + chế độ chạy thử `/console`.
- `CollectorHost.cs`: Quản lý mỗi máy 1 `MachineRunner`; reload cấu hình
  `dbo.Machine JOIN dbo.MachineTemplate` (qua `dbo.fn_MachineConfig(MachineId)`) mỗi
  `ReloadMachinesSeconds` (60s); kiểm tra đổi `MachineInfo.Signature`; chạy định kỳ
  `dbo.usp_CalcOee` (`oeeIntervalMin`, mặc định 5 phút).
- `MachineRunner.cs`: Vòng lặp đọc máy, phát hiện shot, máy trạng thái, `TrackSetpoints`,
  `TrackAlarms`, thống kê truyền thông `CommStat`.
- `Core\Db.cs`: Luồng `DbWriter` riêng đọc từ `BlockingCollection` (`MaxQueue=200000`,
  `BatchSize=200` lệnh/transaction).
- `Core\SysSettings.cs`: Nguồn duy nhất khai báo ~60 tùy chọn (`Defs`), lưu tại
  `dbo.WebSetting` dòng `'System'` (JSON), cache 60s; dùng chung cả Collector & MesWeb.
- `Drivers\`:
  - `FocasDriver.cs` + `Focas2.cs`: FANUC FOCAS2 (TCP `8193`, `Fwlib32.dll`).
  - `SumitomoDriver.cs` + `SumitomoServer`: Sumitomo iii-System TCP đảo chiều (`8501`,
    `8502`, `8504`, `8505`).
  - `Em63Driver.cs`: Euromap 63 (`FolderTransport` / `FtpTransport`).
  - `ModbusIoDriver.cs`: `ModbusTcpClient` tự viết (FC01–04, TCP `502`, `Counter` / `Edge`).

### B. `src\MesWeb\`
- `Program.cs`: Service `MesWeb`, hỗ trợ `/console`, `/nojobs` (tắt background jobs khi
  chạy thử song song), `/pushtest`.
- `WebServer.cs`: `HttpListener`, security headers (`X-Content-Type-Options`,
  `X-Frame-Options: DENY`, `CSP` chặn `eval`), bắt buộc CSRF header `X-MES: 1` với mọi
  method ≠ `GET`, `MaxBody = 8MB` (chống chunked DoS), `MapRaw` cho upload lớn.
- `Auth.cs`: 4 vai trò `Viewer(0) < Supervisor(1) < Engineer(2) < Admin(3)`, PBKDF2
  100.000 vòng, constant-time compare + dummy hash, `LoginThrottle`, `Sessions` (RAM) +
  `RememberTokens` (`dbo.LoginToken` SHA-256), `__Secure-` cookie khi HTTPS, `NetZone`
  kiểm soát LAN vs VPN (`AppUser.VpnAccess`).
- `Access.cs`: Phân quyền trang (`Pages`) + chặn API ở server (`RouteMap`), lưu tại
  `dbo.WebSetting 'Access'`.
- `Sql.cs`: Tham số hóa truy vấn, `Sql.Words()` tìm nhiều từ không dấu
  (`Latin1_General_CI_AI` + `đ→d`), `Sql.Audit()` ghi `dbo.AuditLog`.
- `PhotoStore.cs` + `PhotoStamp.cs`: Kho ảnh chung `Root\<Mục>\yyyy\MM\...jpg`
  (`BoDemShot`, `CheckSheet`, `XuLyBatThuong`, `LoiDuc`, `BaoLoi`).
- Nghiệp vụ: `Api.cs` (catalog whitelist `Tables`, overview, downtime gộp, thay khuôn),
  `MoldCondition.cs`, `MoldShot.cs`, `CheckSheet.cs` (phiên bản mẫu bất biến
  `CsTemplateVer`, đồng bộ offline IndexedDB), `Analysis.cs` (Pareto lỗi/dừng, SMED thay
  khuôn), `ShotHour.cs`, `ShotReport.cs` + `Xlsx.cs` (điền trực tiếp Excel khách hàng
  Samkwang/Seowon/UIL), `Notify.cs` + `WebPush.cs`, `CommMonitor.cs`, `Backup.cs` (7z
  AES-256 + DPAPI + NAS/SMTP/Drive iNET), `BugReport.cs`, `Vpn.cs`, `MenuLayout.cs`,
  `SystemSettings.cs`, `Qr.cs`.

### C. Lưu ý tĩnh đã ghi nhận trong repo (KHÔNG tự ý sửa ngoài phạm vi tác vụ)
- `InjectionCollector.csproj` có dòng trùng `<Compile Include="Core\SysSettings.cs" />`.
- `MesWeb.csproj` có dòng trùng `SystemSettings.cs` và link `SysSettings.cs` (có thể gây
  cảnh báo `CS2002` khi build).
- `src\MesWeb\Program.cs` gọi `SystemApi.Register(server)` 2 lần.
Chỉ dọn các mục này khi có yêu cầu rõ ràng của anh Sơn.

---

## 3. Quy ước lập trình bắt buộc

### Ngôn ngữ & Đặt tên
- **Tiếng Việt** cho mọi giao tiếp, giao diện, thông báo lỗi, bình luận, tài liệu, chuỗi
  SQL `N'...'`.
- **Tiếng Anh chuẩn** cho tên bảng, cột, class, method, API route, tag PLC (`MachineId`,
  `ShotDelta`, `InjSpeed1`).
- File văn bản tiếng Việt lưu **UTF-8**; riêng file `.sql` và `.ps1` lưu **UTF-8 có BOM**
  để Windows PowerShell và `sqlcmd` đọc đúng tiếng Việt.

### Quy tắc Tùy chọn cấu hình (Bắt buộc từ 26/11/2026)
- **KHÔNG hardcode** ngưỡng thời gian, giới hạn hay cờ tính năng mới trong code.
- Khai báo 1 dòng mới vào `SysSettings.Defs` (`src\InjectionCollector\Core\SysSettings.cs`),
  đọc bằng `SysSettings.Num/Int/Bool/Text("key")`. Nếu cần dùng ở frontend: đặt `Ui=true`
  và đọc qua `sysv('key')` trong `app.js`.
- Danh sách chọn có khả năng mở rộng phải đưa vào bảng danh mục (`Api.Tables`), không
  hardcode mảng cố định.

### Quy tắc Backend (`src\MesWeb\`)
- **Đọc query string**: BẮT BUỘC dùng `Ctx.Q("ten")` (tự giải mã UTF-8 từ `RawUrl`).
  **KHÔNG dùng `Request.QueryString`** vì `.NET Framework` giải mã ANSI làm hỏng dấu
  tiếng Việt.
- **Upload ảnh bằng chứng**: Mọi API lưu ảnh bằng chứng BẮT BUỘC đi qua
  `PhotoStore.Save()` để đóng dấu giờ server + tên người + máy/khuôn (nếu lỗi đóng dấu
  vẫn lưu ảnh gốc + ghi log; riêng ảnh OCR `_so.jpg` không đóng dấu và giữ vĩnh viễn).
- **Thêm trang / API mới**: cập nhật đồng bộ `Access.Pages` + `Access.RouteMap` trong
  `src\MesWeb\Access.cs` và `PAGES` + `HUBS` trong `src\MesWeb\wwwroot\app.js`.
- **Truy vấn SQL**: luôn dùng tham số (`@p`) chống SQL injection; không chèn chuỗi người
  dùng trực tiếp; lưu audit bằng `Sql.Audit()` cho các thao tác quan trọng.

### Quy tắc Giao diện (`src\MesWeb\wwwroot\`)
- **KHÔNG đặt chữ giải thích / hướng dẫn lên màn hình UI**: chỉ hiển thị số liệu, trạng
  thái, lỗi và cảnh báo sự cố. Phần giải thích đưa vào `TaiLieu\TINH_NANG.md` và
  `HuongDan\KyThuatVien\HuongDan.html`.
- **Ô nhập số**: BẮT BUỘC dùng helper `numInput('count' | 'int' | 'num')`, **KHÔNG dùng
  `<input type="number">`**.
- **Layout responsive**: mọi khung flex chứa bảng cuộn phải có `min-height: 0`.
- **Chống XSS**: tạo phần tử DOM bằng `h()` / `textContent`, tránh `innerHTML` với dữ
  liệu từ DB hoặc người dùng.

### Quy tắc SQL (`Database\`)
- Script phải **idempotent** (chạy lại nhiều lần không lỗi, không làm sai dữ liệu).
- Mọi script migration mới phải thêm vào `Database\THU_TU_CAI_DAT.txt`.
- Nếu thêm bảng, view hoặc stored procedure mới: nhớ cấp `GRANT` tương ứng cho `mes_app`
  (theo nguyên tắc quyền tối thiểu) và `mes_grafana` (chỉ đọc).
- Khi chạy thử script trên `MES_THU`, phải bỏ dòng `USE MES;`.

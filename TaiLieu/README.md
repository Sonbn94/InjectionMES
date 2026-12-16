# InjectionMES – Thu thập dữ liệu & OEE cho ~30 máy đúc

> **14/12/2026 – cấu trúc `TaiLieu\` & AI dùng chung:**
> - **Gốc `TaiLieu\`** (file lõi): [TIEP_TUC.md](TIEP_TUC.md) · [TINH_NANG.md](TINH_NANG.md) · [LICH_SU_CAP_NHAT.md](LICH_SU_CAP_NHAT.md) · [HUONG_DAN_CAI_DAT.md](HUONG_DAN_CAI_DAT.md)
> - **`TaiLieu\KienTruc\`**: [LOGIC_TINH_TOAN_HIEU_SUAT_VA_CHISO.md](KienTruc/LOGIC_TINH_TOAN_HIEU_SUAT_VA_CHISO.md) · [MOLD24_GiaoThuc.md](KienTruc/MOLD24_GiaoThuc.md) · [Sumitomo_iii.md](KienTruc/Sumitomo_iii.md) · [MAY_CHU.md](KienTruc/MAY_CHU.md) · [GIOI_THIEU_TRO_LY_AI_MES.md](KienTruc/GIOI_THIEU_TRO_LY_AI_MES.md) · [CHECK_SHEET_MAU_CO_SAN.md](KienTruc/CHECK_SHEET_MAU_CO_SAN.md)
> - **`TaiLieu\HuongDan\`**: [HUONG_DAN_TV.md](HuongDan/HUONG_DAN_TV.md) · [HUONG_DAN_VPN_TAILSCALE.md](HuongDan/HUONG_DAN_VPN_TAILSCALE.md)
> - **`TaiLieu\KeHoach\`**: các kế hoạch mở (`KE_HOACH_*.md`, `DAC_TA_TAI_SAN_THIET_BI_QR.md`, `LO_TRINH_NANG_CAP_AGENT_MES.md`)
> - **`TaiLieu\LoTrinh\`**: [DANH_GIA_DU_AN_2026-12-14.md](LoTrinh/DANH_GIA_DU_AN_2026-12-14.md) · [DANH_GIA_AI_AGENT_2026-12-14.md](LoTrinh/DANH_GIA_AI_AGENT_2026-12-14.md) · [TIEN_DO_LO_TRINH.md](LoTrinh/TIEN_DO_LO_TRINH.md) (đánh giá tổng thể, AI & tiến độ cải tiến kỹ thuật)
> - **Luật & Skill dùng chung cho Antigravity + Claude Code:** [`AGENTS.md`](../AGENTS.md), [`GEMINI.md`](../GEMINI.md), [`CLAUDE.md`](../CLAUDE.md), `.claude\skills\` (nạp cho Antigravity qua `.agents\skills.json`), tìm hàm nhanh `CongCu\TimHam.ps1`.
>
> **24/11/2026 – đổi PC server:** máy cũ chạy `CHUYEN_MAY_1_XUAT_GOI.bat` → máy mới chạy `CAI_DAT_SERVER_MOI.bat` trong gói ([HUONG_DAN_CAI_DAT.md](HUONG_DAN_CAI_DAT.md) mục đầu).
>
> **19/11/2026 – tài liệu mới:** cài máy chủ mới / chuyển máy → [HUONG_DAN_CAI_DAT.md](HUONG_DAN_CAI_DAT.md) (chạy `CAI_DAT_MAY_CHU_MOI.bat`) · danh sách tính năng → [TINH_NANG.md](TINH_NANG.md) · cập nhật → `CAP_NHAT.bat`.
> Các mục cài đặt bên dưới (`install_database.bat` / `install_service.bat` / `setup_*`) là cách làm tay cũ, giữ để tham khảo; `setup_backup_task.bat`, `setup_grafana.bat`, `open_sql_firewall.bat` đã chuyển vào `Scripts\LuuTru\` (thay bằng `CongCu\CAI_SAO_LUU.bat`, `CAI_GRAFANA.bat`).

Hệ thống chạy trên **một server Windows** đặt tại xưởng:

| Thành phần | Làm gì |
|---|---|
| **MesCollector** *(tên cũ `InjectionCollector`, Windows Service không giao diện, C# .NET Framework 4.8, x86)* | Mỗi máy một luồng: đọc máy qua FOCAS2 / Sumitomo iii-System / Euromap 63 / Modbus I/O, phát hiện shot, xác định trạng thái, ghi SQL Server; tính OEE mỗi 5 phút |
| **SQL Server 2025 Express** – database `MES` | Lưu danh mục, lịch sử shot + thông số, sự kiện trạng thái, OEE theo ca |
| **Grafana OSS** | 3 dashboard: Tổng quan xưởng · OEE · Chi tiết máy |
| **MesWeb** (Windows Service, tự chứa – không cần IIS, cổng 8080) | **Giao diện web**: mọi máy trong mạng chỉ cần trình duyệt (`http://192.168.70.250:8080`). Đăng nhập theo vai trò · Tổng quan xưởng · **Tra cứu thông số** (biểu đồ, bảng, thống kê, CSV) · **Lịch sử thay đổi thông số cài đặt** · Cảnh báo máy · OEE theo ca · Thay khuôn / nhập lỗi / lý do dừng · Danh mục · Người dùng · Nhật ký thao tác |

```
InjectionMES/
├─ InjectionMES.sln
├─ MatKhau.txt      ★ FILE MẬT KHẨU DUY NHẤT (3 tài khoản SQL) – mọi script và 2 dịch vụ đọc file này. KHÔNG nằm trong git (mẫu: MatKhau.mau.txt)
├─ Database/        01_Schema.sql … 06_Update_FanucConfig.sql, 99_SelfTest.sql, apply_passwords.sql,
│                   install_database.bat, backup_database.bat
├─ src/InjectionCollector/   dịch vụ thu thập (+ lib\ Fwlib32.dll, fwlibe1.dll …)
├─ src/MesWeb/               dịch vụ web (API C# + wwwroot\ HTML/CSS/JS thuần)
├─ Grafana/         provisioning\ (nguồn dữ liệu, nạp dashboard) + dashboards\*.json
└─ Scripts/         build.bat, install_service.bat, uninstall_service.bat, doi_mat_khau.bat,
                    setup_backup_task.bat, setup_grafana.bat, _doc_matkhau.bat (dùng chung)
```

> **Chép cả thư mục `InjectionMES` vào `C:\InjectionMES` trên server.** Các script và cấu hình Grafana dùng đường dẫn này.

---

## 1. Chuẩn bị server

1. Windows 10/11 Pro hoặc Windows Server, đặt **IP tĩnh**: card mạng văn phòng **192.168.70.250** (máy tính, điện thoại, TV truy cập web/Grafana), card mạng máy đúc **192.168.10.10**, đồng bộ giờ chính xác, tắt chế độ ngủ.
2. **SQL Server 2025 Express** + **SQL Server Management Studio (SSMS)**. Khi cài chọn *Mixed Mode* (SQL Server and Windows Authentication). Nếu đã cài: SSMS → chuột phải server → Properties → Security → *SQL Server and Windows Authentication mode* → khởi động lại dịch vụ SQL Server.
3. **Bật TCP/IP cổng 1433** (Grafana cần): *SQL Server Configuration Manager* → SQL Server Network Configuration → Protocols for SQLEXPRESS → TCP/IP = Enabled → tab IP Addresses → mục **IPAll**: xóa *TCP Dynamic Ports*, đặt *TCP Port* = `1433` → khởi động lại dịch vụ SQL Server.
4. **Grafana OSS** bản Windows installer (cài thành service, cổng 3000).
5. Để build: **Visual Studio 2017+** hoặc *Build Tools for Visual Studio* + **.NET Framework 4.7 Developer Pack** (có thể build trên máy khác rồi chép thư mục `bin` sang).

## 2. Tạo database

1. Mở **`C:\InjectionMES\MatKhau.txt`** bằng Notepad, đổi 3 dòng `COLLECTOR=`, `APP=`, `GRAFANA=` (8–64 ký tự, chỉ chữ không dấu, số, `@ # _ . -`), lưu. **Đây là nơi duy nhất chứa mật khẩu**: `install_database.bat` tạo tài khoản SQL theo file này (biến sqlcmd `MK_*`), 2 dịch vụ đọc file này khi khởi động (tìm `MatKhau.txt` ở thư mục .exe và tối đa 3 thư mục cha, ghi nguồn mật khẩu vào log), `setup_grafana.bat` ghi mật khẩu vào cấu hình Grafana. Các script báo lỗi ngay nếu thiếu dòng hoặc mật khẩu có ký tự không hợp lệ.
2. Chạy `Database\install_database.bat` bằng *Run as administrator* (chạy lần lượt 01 → 06). Chạy lại được: tài khoản đã có thì mật khẩu được đặt lại theo `MatKhau.txt`.
   **Đổi mật khẩu sau khi đã cài:** sửa `MatKhau.txt` → chạy `Scripts\doi_mat_khau.bat` (Run as administrator): đặt lại mật khẩu 3 tài khoản SQL, khởi động lại 2 dịch vụ, cập nhật Grafana nếu có.
   Các file `04_Users.sql`, `05_Upgrade_v2.sql`, `apply_passwords.sql` dùng biến `$(MK_…)` nên **không chạy trực tiếp trong SSMS**.
   Kết quả: database `MES`, 20 máy mẫu IM-01…IM-20 (đang **tắt**), 2 ca 12 giờ, danh sách lý do dừng.
3. **Tự kiểm tra:** chạy `sqlcmd -S .\SQLEXPRESS -E -f 65001 -i 99_SelfTest.sql`. Script tạo dữ liệu thử, tính OEE, so với kết quả đúng (A 85,71% · P 91,67% · Q 98% · OEE 77%), kiểm tra các view và phần tra cứu thông số, rồi hủy toàn bộ dữ liệu thử. Dòng cuối phải là `TẤT CẢ ĐỀU ĐÚNG`. Nên chạy lại sau mỗi lần sửa ca làm việc hoặc nâng cấp.
4. **Không** sửa mật khẩu trong các file `.config` hay `mes-mssql.yaml` (ở đó chỉ còn chỗ giữ chỗ `XEM_FILE_MatKhau.txt` / `__MK_GRAFANA__`).

## 3. Build và cài 2 dịch vụ

```bat
Scripts\build.bat              :: tạo bin\Release\Collector và bin\Release\Web
Scripts\install_service.bat    :: Run as administrator – chép sang C:\InjectionMES\Collector và C:\InjectionMES\Web,
                               :: tạo + khởi động 2 dịch vụ InjectionCollector và MesWeb, mở cổng 8080 cho mạng nội bộ
```

- Cả hai là **Windows Service không có giao diện**, tự khởi động cùng Windows và tự chạy lại nếu bị lỗi. Cập nhật bản mới: build rồi chạy lại `install_service.bat` (file `.config` đang dùng được giữ nguyên). `install_service.bat` chỉ chạy khi thư mục là đúng `C:\InjectionMES` và `MatKhau.txt` hợp lệ.
- Mở web: `http://localhost:8080` trên server, `http://192.168.70.250:8080` từ máy khác (HTTPS cho điện thoại: `https://192.168.70.250:8443` sau khi chạy `CongCu\CAI_HTTPS.bat`). Lần đầu trang web yêu cầu tạo tài khoản Quản trị.
- Chạy thử để xem log trực tiếp (dừng service trước): `InjectionCollector.exe /console`, `MesWeb.exe /console`.
- Log: `C:\InjectionMES\Collector\Logs\collector_*.log`, `C:\InjectionMES\Web\Logs\web_*.log` (tự xóa file cũ hơn 30 ngày); cảnh báo/lỗi của dịch vụ thu thập đồng thời ghi vào bảng `dbo.CollectorLog`.
- Đổi cổng web: `UrlPrefix` trong `MesWeb.exe.config`.

**Dịch vụ thu thập đã được tối ưu:**

| Việc | Trước | Nay |
|---|---|---|
| Hỏi máy FANUC | mỗi tag một lần gọi FOCAS: 88 lần/giây/máy | tag cùng vùng, gần nhau gộp vào một lần đọc dải byte: **11 lần đọc cho 88 tag** |
| Tần suất | mọi tag mỗi giây | bộ đếm shot + trạng thái mỗi giây (2 lần gọi); thông số cài đặt/theo dõi (10 lần đọc) mỗi `SetpointIntervalSec` giây (mặc định 5) |
| Ghi SQL Server | mỗi lệnh một lần ghi | gom tới 200 lệnh vào một transaction; lô lỗi thì ghi lại từng lệnh, chỉ bỏ lệnh hỏng |
| Địa chỉ PMC sai | — | dải chứa địa chỉ sai tự tách ra đọc riêng, các tag khác không bị ảnh hưởng |

Với 30 máy: khoảng 120 lần gọi FOCAS/giây thay vì khoảng 2.700. Phần gộp đã kiểm tra bằng bộ nhớ PMC giả lập với đúng 88 tag (kết quả giải mã trùng khớp từng tag); **chưa chạy với máy thật** – nếu máy từ chối đọc một dải, log ghi `[WARN] FOCAS <ip>: đọc dải … lỗi … Chuyển sang đọc từng giá trị riêng` và dải đó tự tách ra đọc từng tag; địa chỉ đơn lẻ không đọc được báo 1 lần `không đọc được <tên tag>` rồi bỏ qua. Hệ quả: một thay đổi thông số cài đặt được ghi nhận sau tối đa ~2 × `SetpointIntervalSec` giây (phải thấy ở 2 lần đọc liên tiếp).

## 4. Khai báo máy

Mở web → **Danh mục** → **Máy** (vai trò Kỹ thuật trở lên), bấm vào một dòng để sửa. Mỗi máy:

| Cột | Ý nghĩa |
|---|---|
| Code | Mã máy, VD `IM-01` |
| IpAddress | IP máy (FOCAS, Sumitomo) hoặc IP module I/O (ModbusIO) |
| Enabled | Bật = bắt đầu thu thập (dịch vụ tự nhận trong ≤ 1 phút, không cần khởi động lại) |
| TemplateCode | Mẫu cấu hình (tab **Mẫu cấu hình máy**): giao thức `Focas` · `SumitomoIII` · `Euromap63` · `ModbusIO` + cấu hình driver (ConfigJson). Để trống = máy không đọc dữ liệu |
| ScrewDiameter | Đường kính trục vít (mm, máy FANUC) – để trống = theo mẫu |

Chu kỳ đọc = khóa `PollIntervalMs` trong cấu hình của mẫu (không ghi = 1000 ms). Từ SQL 39 (26/11/2026) máy không còn cột Giao thức / Chu kỳ đọc / Cấu hình riêng: máy nào cần cấu hình khác thì tạo mẫu riêng. Các ví dụ JSON dưới đây là ConfigJson của **mẫu**.

### 4.1 FANUC ROBOSHOT – `Focas`

```json
{
  "Port": 8193, "TimeoutSec": 5,
  "UseCncStatus": true,
  "ShotCounterTag": "ShotCount",
  "CycleTimeTag": "CycleTime_s",
  "AutoModeTag": "Auto",
  "AlarmTag": "",
  "Tags": [
    { "Name": "ShotCount",    "Source": "Pmc", "Area": "D", "Address": 0,  "DataType": "Long" },
    { "Name": "CycleTime_s",  "Source": "Pmc", "Area": "D", "Address": 4,  "DataType": "Long", "Scale": 0.01 },
    { "Name": "Cushion_mm",   "Source": "Pmc", "Area": "D", "Address": 12, "DataType": "Long", "Scale": 0.01 },
    { "Name": "Auto",         "Source": "Pmc", "Area": "F", "Address": 0,  "Bit": 5, "DataType": "Byte" }
  ]
}
```

- **ROBOSHOT S-2000i (CNC 31i-A BL05): đã có bản đồ PMC thật** (xác minh 2026-11-13 trên máy 192.168.1.25/.35/.38) – nằm sẵn trong `03_SeedData.sql` (cài mới) và `06_Update_FanucConfig.sql` (DB đã cài: ghi đè máy còn dùng cấu hình ví dụ). 88 tag: bộ đếm shot D8232 + thông số **cài đặt** (`Kind: Setpoint`): phun 10 bước, ép 6 bước, đùn 6 bước, nhiệt độ cài, làm nguội (T264, kiểu `MsSec`), lực kẹp D1218, vị trí đóng/mở khuôn (R744…R884, D1164), timer pin đẩy/hẹn giờ mở (T20–T68, ×0.008 s). Chi tiết địa chỉ + công thức quy đổi: `RoboshotCollector\CLAUDE.md`.
  - **Không có trong PMC** (không đọc được qua FOCAS): thời gian chu kỳ (collector tự tính từ khoảng cách 2 shot), giá trị đo từng shot (đệm, áp đỉnh…), nhiệt độ thực, tốc độ đóng/mở khuôn, vị trí/tốc độ pin đẩy → cần Euromap 63 / ROBOSHOT-LINKi.
  - Máy đời khác: dùng RoboshotCollector (tab *PMC Scanner*) hoặc `RoboshotCollector\tools\PmcScan` để dò: đổi 1 giá trị lẻ trên máy → dump → so sánh.
  - **18/11/2026 – 105 tag**: thêm D130 lỗi áp phun bật/tắt, D284 lỗi áp phun cài đặt, T66 dừng trước phun (Word ×0.0001 s – raw 1000 = 0,1 s, anh Sơn xác nhận), D1152/D1154 số bước đóng/mở khuôn (Byte), D1184/D1188 chế độ pin đẩy / chế độ bắt đầu đẩy, D1164 vị trí bắt đầu đẩy (mở hết chuyển sang R884, cùng giá trị), D3068/D3070 lực đẩy MAX % (kiểu `UWord` = Word không dấu; máy lưu phần còn lại: % = 100 − raw×100/65536 ⇒ Scale -0.00152587890625, Offset 100; xác minh 10 % = 58982, 11 % = 58326), D5500/D5862 nhiệt trục vít / nhiệt đồng bộ, D5518/5548/5558/5568/5608 bật/tắt nhiệt VP/N1/N2/N3/phễu (3 bật, 2 tắt). DB đã cài: `14_TrucVit_DiaChiMoi.sql` (thêm tag còn thiếu, không đụng tag đã có).
  - **Đường kính trục vít** – `"ScrewDiameter": 36, "PressRefDiameter": 36` trong ConfigJson. Mã áp suất PMC tỉ lệ với LỰC, hệ số 2576.61 hiệu chuẩn trên D36 ⇒ máy trục vít khác: mọi tag áp suất × (36/D)² (D32 ⇒ ×1,2656, máy 192.168.10.11). Tag áp suất = `"Press": true`, hoặc Offset = -1302.25063 (mã áp ROBOSHOT), hoặc `Unit` chứa "kgf". Khi khởi động, log collector ghi `trục vít D32 (chuẩn D36) => 16 tag áp suất x1.2656`. Máy thay trục vít: sửa `ScrewDiameter` (web: Danh mục → Máy).
  - **Đối chiếu / dò địa chỉ mới:** `src\FanucMatcher` – app FOCAS chỉ đọc, giao diện kiểu màn hình máy, bảng địa chỉ sửa được (`DiaChi.csv`), cột *Giá trị máy* để so ✓/✗, log thay đổi / theo shot / bảng so khớp. Xem `src\FanucMatcher\README.md`.
- `ShotCounterTag` **bắt buộc** (dùng để đếm shot và xác định máy đang chạy).
- `UseCncStatus: true` → lấy cờ alarm/emergency của bộ điều khiển. `AutoModeTag` (tùy chọn) = bit chế độ tự động; khi bằng 0 máy được tính là *Dừng*.
- `Source`: `Pmc` (Area G F Y X A R T K C D M N E Z, địa chỉ theo byte, `Bit` 0–7 để lấy 1 bit), `Macro` (biến #), `Param`.
- **Loại thông số** – thêm `"Kind"` cho từng tag để thu được nhiều dữ liệu nhất:

  | Kind | Dùng cho | Lưu ở đâu |
  |---|---|---|
  | `Process` (mặc định) | Giá trị thực tế mỗi shot: chu kỳ, đệm, áp đỉnh, thời gian phun… | `Shot.Params` (mỗi shot) + `Sample` (mỗi phút) |
  | `Setpoint` | **Giá trị cài đặt**: tốc độ phun, áp giữ, nhiệt độ đặt, thời gian làm mát… | `ParamChange` – **mỗi lần đổi giá trị 1 dòng** (cũ → mới, thời điểm) |
  | `Monitor` | Giá trị thay đổi liên tục không theo shot: nhiệt độ thực các vùng, nhiệt dầu… | `Sample` (mỗi phút, kể cả khi máy không chạy) |

  Mọi thông số thuộc cả 3 loại đều có giá trị mới nhất trong `ParamCurrent` (cập nhật 30 giây/lần).
- **`Blocks` – đọc cả một dải PMC**: khi chưa biết từng địa chỉ là gì, khai báo cả dải để thu trước, đặt tên sau:
  `"Blocks": [ { "Prefix": "D", "Area": "D", "Start": 1000, "Count": 100, "DataType": "Long", "Kind": "Setpoint" } ]`
  → tạo 100 thông số `D1000, D1004, …`; với `Kind: "Setpoint"` mọi thay đổi trong dải đều được ghi lại (cách nhanh nhất để tìm địa chỉ của một giá trị cài đặt: đổi nó trên màn hình máy rồi xem dòng nào xuất hiện ở trang *Thay đổi thông số*). Tối đa 2.000 phần tử mỗi dải. Không đặt `Setpoint` cho dải chứa giá trị đo thay đổi liên tục (sẽ sinh rất nhiều dòng thay đổi) – dải đó dùng `Monitor`.
- `"SampleIntervalSec": 60` – chu kỳ lấy mẫu định kỳ (0 = tắt). `"ReadAlarmMessages": true` – đọc mã + nội dung cảnh báo của bộ điều khiển vào `AlarmLog` (tự tắt nếu máy không hỗ trợ).
- `DataType`: `Byte | Word | Long | Float | Double | MsSec` (`MsSec` = 2 Word: ms + giây, dùng cho timer làm nguội ROBOSHOT).
- `"SetpointIntervalSec": 5` – chu kỳ đọc nhóm thông số cài đặt/theo dõi (bộ đếm shot và tín hiệu trạng thái vẫn đọc mỗi `PollIntervalMs`).
- Một thay đổi cài đặt chỉ được ghi khi giá trị mới xuất hiện ở **2 lần đọc liên tiếp** (lọc nhiễu), nên thời điểm ghi trễ tối đa khoảng 2 × `SetpointIntervalSec`.

### 4.2 Máy có Euromap 63 (Sumitomo, Niigata… – giai đoạn 2) – `Euromap63`

```json
{
  "SessionPath": "D:\\EM63\\IM-21",
  "MachineSidePath": "",
  "ResponseTimeoutSec": 30,
  "ShotCounterTag": "ActCntCyc",
  "CycleTimeTag": "ActTimCyc",
  "Parameters": ["DATE","TIME","ActCntCyc","ActTimCyc","ActTimFill","ActTimPlst","ActStrCsh"]
}
```

Mỗi máy một thư mục session riêng (chia sẻ cho máy đúc ghi được) hoặc `ftp://ip/...` nếu máy là FTP server. Tên tham số theo tài liệu EM63 của hãng.
Tham số có tên bắt đầu bằng `Set` (quy ước EM63, VD `SetTimCyc`) hoặc liệt kê trong `"SetpointTags": [...]` được coi là thông số cài đặt và theo dõi thay đổi.

### 4.3 Máy cũ, lấy tín hiệu tiếp điểm – `ModbusIO`

Đấu 3 tín hiệu có sẵn của máy (tự động · kết thúc chu kỳ · lỗi) vào module I/O Modbus TCP gắn trong tủ máy (loại có **bộ đếm xung**, VD Advantech ADAM-6051, Moxa ioLogik E1214…):

```json
{
  "Port": 502, "UnitId": 1,
  "ShotSource": "Counter", "CounterRegister": 0, "CounterHolding": false, "Counter32": true, "CounterLowWordFirst": true,
  "AutoInput": 1, "AlarmInput": 2, "AlarmActiveLow": false
}
```

Địa chỉ thanh ghi bộ đếm và thứ tự word xem trong tài liệu module. `ShotSource: "Edge"` + `CycleInput` = tự đếm sườn xung (chỉ dùng khi xung dài hơn chu kỳ đọc).

#### Moxa ioLogik E2210 / E2214 (DI + DO)

- **Sơ đồ đấu chuẩn (cập nhật 07/12/2026 cho `MOXA-E2210`):** khuyên đấu qua rơ-le trung gian 24 VDC lấy tiếp điểm khô vào DI, COM nối chung GND module.

| Kênh | Tín hiệu | Ghi chú |
|---|---|---|
| `DI0` | **Inject ACT** (`CounterChannel: 0`, `InjectInput: 0`) | Đặt chế độ **Counter** trên module; vừa đếm shot vừa đo `InjTime_s`, `FillHoldTime_s`, `CycleTime_s` |
| `DI1` | Tự động (`AutoInput: 1`) | Lọc chỉ tính shot & đo pha khi máy đang Auto |
| `DI2` | Lỗi (`AlarmInput: 2`) | Đèn tháp đỏ (có thể nhấp nháy → dùng `AlarmHoldSec`) |
| `DI3` | **Hold Press ACT** (`HoldPressInput: 3`) | Đo thời gian giữ áp / nén (`HoldTime_s`), cắt mốc chuyển V-P tách `InjTime_s` thuần (bỏ `RunInput` cũ) |
| `DI4` | **Charge ACT** (`ChargeInput: 4`) | Đo thời gian lấy nhựa / định lượng (`ChargeTime_s`) |
| `DI5` | **Mold Open ACT** (`MoldOpenInput: 5`) | Đo thời gian mở khuôn (`MoldOpenTime_s`) và làm nguội (`CoolTime` từ hết nén → mở khuôn) |
| `DI6`–`DI11` | Dự phòng (trên E2210) | — |
| `DO0`–`DO7` | Relay DO | Chưa dùng |

- **Bảng địa chỉ Modbus (manual E2200 bản 2012, 0-based – kiểm lại trên module thật):**

| Đối tượng | Function Code | Địa chỉ (0-based) | Ghi chú |
|---|---|---|---|
| Giá trị DI (`DI0`–`DI11`) | FC02 (Read Discrete Inputs) | `0x0000`–`0x000B` | 1 bit / kênh (kênh đặt Counter vẫn đọc được mức 0/1 trên E2210) |
| Bộ đếm DI kênh `n` | FC04 (Read Input Registers) | `2n` (word cao), `2n+1` (word thấp) | 32-bit, **word cao trước** (`CounterLowWordFirst: false`) |
| Chế độ DI kênh `n` | FC03 (Read Holding Registers) | `0x0024 + n` | `0` = DI, `1` = Count |
| Trạng thái chạy bộ đếm kênh `n` | FC03 (Read Holding Registers) | `0x004E + n` | `0` = Stop, `1` = Start |
| Relay DO (`DO0`–`DO7`) | FC01 đọc / FC05 ghi | `0x0000`–`0x0007` | 1 coil / kênh |

- **ConfigJson mẫu (`MOXA-E2210`):** độ phân giải đo chỉnh trực tiếp qua `PollIntervalMs` (mặc định `100` ms, sàn tối thiểu `50` ms) ở **Danh mục → Mẫu cấu hình máy**.

```json
{
  "Port": 502, "UnitId": 1, "TimeoutMs": 2000, "PollIntervalMs": 100,
  "ShotSource": "Counter", "CounterChannel": 0, "CounterHolding": false,
  "Counter32": true, "CounterLowWordFirst": false,
  "InjectInput": 0, "AutoInput": 1, "AlarmInput": 2,
  "HoldPressInput": 3, "ChargeInput": 4, "MoldOpenInput": 5,
  "AlarmHoldSec": 5, "AutoHoldSec": 3, "CheckMoxaSetup": true
}
```

- **Các bước cài module trên giao diện web E2214:**
  1. Cắm LAN cấu hình: IP mặc định `192.168.127.254`, mật khẩu trống → đổi sang IP của máy đã khai báo trong MES, subnet mask `255.255.255.0`.
  2. Cấu hình `DI0`: **Mode = Counter**, **Trigger = Lo→Hi**, **Filter = 100** (`= 50 ms`), bật **Save status on power failure**, bấm **Counter Start**.
  3. Đổi mật khẩu quản trị của module.
  4. Tắt **Click&Go** / **peer-to-peer**; để **Watchdog** tắt (do chưa dùng relay DO).

### 4.4 Khuôn và ca

- **Khuôn (Mold)**: mã khuôn, sản phẩm, **Cavity**, **StdCycleSec** (chu kỳ chuẩn) – bắt buộc để tính Performance.
- Mỗi lần thay khuôn: web → **Thay khuôn** → chọn máy, khuôn, thời điểm. Có thể nhập bù sau, OEE được tính lại.
- **Ca / Giờ nghỉ**: mặc định Ca ngày 08:00–20:00 (nghỉ 12:00–13:00), Ca đêm 20:00–08:00 (nghỉ 00:00–01:00). Sửa theo thực tế; ca qua đêm có giờ kết thúc nhỏ hơn giờ bắt đầu.

## 5. Grafana

1. Chạy `Scripts\setup_grafana.bat` (Run as administrator): chép cấu hình nguồn dữ liệu + nạp dashboard, mở cổng 3000, khởi động lại Grafana.
2. Mở `http://localhost:3000` (máy văn phòng: `http://<IP văn phòng của server>:3000`), đăng nhập `admin / admin`, **đổi mật khẩu**.
3. Thư mục **InjectionMES** có 3 dashboard:
   - **1. Tổng quan xưởng** – số máy chạy/dừng/lỗi, ô màu trạng thái từng máy, OEE ca hiện tại, bảng chi tiết. Tự làm mới 10 s.
   - **2. OEE** – OEE theo ngày, theo máy, thời gian dừng theo lý do, bảng OEE từng ca (chọn máy và khoảng thời gian).
   - **3. Chi tiết máy** – dải trạng thái theo thời gian, shot mỗi giờ, chu kỳ từng shot, thông số quá trình, danh sách dừng, thay đổi thông số cài đặt, cảnh báo của máy (2 bảng cuối cần `05_Upgrade_v2.sql`).
4. TV xưởng: mở dashboard Tổng quan, bấm phím `F` hoặc thêm `?kiosk` vào URL.
5. Muốn người xem không cần đăng nhập: sửa `conf\custom.ini` → `[auth.anonymous] enabled = true`, `org_role = Viewer`.

## 6. Vận hành hằng ngày

| Ai | Việc | Ở đâu |
|---|---|---|
| Tổ trưởng | Ghi nhận khi thay khuôn | Web → Thay khuôn |
| Tổ trưởng | Nhập số sản phẩm lỗi cuối ca | Web → Sản phẩm lỗi |
| Tổ trưởng | Gán lý do cho các lần dừng ≥ 3 phút | Web → Lý do dừng (đánh dấu nhiều dòng) |
| Kỹ thuật | Theo dõi OEE, máy dừng nhiều | Grafana |

Lý do dừng có đánh dấu **có kế hoạch** (thay khuôn theo kế hoạch, bảo trì định kỳ, không có kế hoạch SX) được trừ khỏi thời gian kế hoạch, không làm giảm OEE.

## 6a. Giao diện web (MesWeb), người dùng và vai trò

**Truy cập:** mọi máy tính, máy tính bảng, điện thoại trong mạng nội bộ mở trình duyệt (Chrome/Edge/Firefox bản mới) tới `http://192.168.70.250:8080`; điện thoại cài thành app theo trang *Cài app lên điện thoại*. Không cài gì trên máy người dùng; mật khẩu SQL chỉ nằm trên server; cổng SQL 1433 **không** cần mở ra mạng (nếu trước đây đã chạy `open_sql_firewall.bat`, chạy lại file đó để đóng cổng).

**Người dùng:** lần đầu (chưa có ai) trang web yêu cầu tạo tài khoản **Quản trị**. Sau đó Quản trị tạo các tài khoản khác ở mục *Người dùng*; người mới phải đổi mật khẩu ở lần đăng nhập đầu. Mật khẩu lưu dạng băm PBKDF2, tối thiểu 8 ký tự gồm chữ và số. Sai 5 lần liên tiếp bị khóa 5 phút. Không thao tác 12 giờ phải đăng nhập lại (`SessionHours`).

| Vai trò | Được làm |
|---|---|
| Chỉ xem (Viewer) | Tổng quan xưởng, Tra cứu thông số, Thay đổi thông số, Cảnh báo máy, OEE theo ca, xem danh sách thay khuôn/lỗi/lý do dừng, xuất CSV |
| Tổ trưởng (Supervisor) | + gán Lý do dừng, ghi Thay khuôn, nhập Sản phẩm lỗi |
| Kỹ thuật (Engineer) | + Danh mục: máy (ConfigJson), khuôn, ca, giờ nghỉ, lý do dừng |
| Quản trị (Admin) | + Người dùng, Nhật ký thao tác |

**Quyền được kiểm tra ở server cho từng thao tác** (không chỉ ẩn nút trên giao diện). Mọi thao tác ghi được lưu vào **Nhật ký thao tác** kèm tên người dùng và địa chỉ IP máy thao tác. Khóa tài khoản hoặc đặt lại mật khẩu có hiệu lực ngay (người đó bị đăng xuất).

**Giới hạn cần biết:** web chạy bằng **HTTP không mã hóa** – phù hợp mạng nội bộ của xưởng; không đưa cổng 8080 ra Internet. Muốn dùng HTTPS: gắn chứng chỉ vào cổng bằng `netsh http add sslcert` rồi đổi `UrlPrefix` thành `https://+:8443/`. Phiên đăng nhập giữ trong bộ nhớ: khởi động lại dịch vụ MesWeb thì mọi người đăng nhập lại.

**Các trang tra cứu:**

- **Tổng quan xưởng** – mỗi máy một ô màu (xanh chạy, cam dừng, đỏ lỗi, xám mất kết nối) kèm shot ca, chu kỳ, OEE, khuôn; tự làm mới 10 giây. Bấm vào ô → mở Tra cứu thông số của máy đó.
- **Tra cứu thông số** – chọn máy, khoảng thời gian (nút nhanh 1 giờ / 8 giờ / 24 giờ / 7 ngày), đánh dấu thông số → *Biểu đồ* (mỗi thông số một khung, rê chuột xem giá trị), *Bảng dữ liệu*, *Thống kê* (nhỏ nhất, trung bình, lớn nhất, độ lệch chuẩn), *Giá trị hiện tại* của mọi thông số; xuất CSV. Thông số **cài đặt** được vẽ dạng bậc thang dựng từ lịch sử thay đổi, đặt cạnh chu kỳ shot để thấy ảnh hưởng của mỗi lần chỉnh. Nguồn *Theo từng shot* hoặc *Theo thời gian* (mẫu mỗi phút, dùng cho thông số Monitor).
- **Thay đổi thông số** – *Lịch sử thay đổi*: máy nào, lúc nào, thông số nào, giá trị cũ → mới, khuôn đang chạy lúc đó, số lần đổi theo thông số. *Bộ thông số cài đặt tại một thời điểm*: dựng lại toàn bộ giá trị cài đặt của máy tại thời điểm bất kỳ và đánh dấu thông số khác hiện tại (dùng khi cần quay về bộ thông số của một lô chạy tốt).
- **Cảnh báo máy** – từng cảnh báo với lúc bắt đầu/kết thúc, mã, nội dung; thống kê cảnh báo xuất hiện nhiều nhất.

## 7. Sao lưu

`Scripts\setup_backup_task.bat` (Run as administrator) đặt lịch 02:00 mỗi đêm chạy `Database\backup_database.bat`:
sao lưu `MES` ra `D:\MES_Backup` (giữ 30 ngày), xóa dữ liệu shot cũ hơn 2 năm và mẫu định kỳ cũ hơn 180 ngày để database luôn dưới giới hạn **50 GB** của bản Express. Lịch sử thay đổi thông số, cảnh báo, trạng thái, OEE và nhật ký được giữ vĩnh viễn.

**Dung lượng khi thu nhiều thông số:** mỗi thông số tốn khoảng 20–25 byte cho mỗi shot và mỗi mẫu. Ví dụ 30 máy × 50 thông số × 4.000 shot/ngày ≈ 150 MB/ngày ≈ 55 GB/năm – vượt giới hạn Express. Khi khai báo nhiều thông số, hãy để phần lớn là `Setpoint` (chỉ ghi khi đổi, gần như không tốn chỗ) hoặc `Monitor` (1 mẫu/phút), chỉ để `Process` cho các thông số cần theo từng shot; hoặc giảm `@KeepShotDays` trong `backup_database.bat`.
Nên để `D:\MES_Backup` trên ổ cứng khác ổ cài SQL Server. Thử khôi phục 1 lần sau khi cài: SSMS → Restore Database.

## 8. Cách tính

**Trạng thái** (ghi vào `StatusEvent` mỗi khi đổi):

| Trạng thái | Điều kiện |
|---|---|
| Mất kết nối | Không đọc được máy |
| Lỗi | Máy báo alarm / emergency (hoặc tín hiệu lỗi) |
| Dừng | Chế độ tay, hoặc không có shot mới trong *cửa sổ chạy* |
| Chạy | Có shot mới trong cửa sổ chạy = max(2 × chu kỳ chuẩn, 30 s); 120 s nếu máy chưa có khuôn |

Khi dịch vụ thu thập (hoặc server) dừng quá 2 phút, khoảng thời gian đó được ghi là *Mất kết nối* cho mọi máy, không tính là Chạy.

**Shot**: mỗi lần bộ đếm của máy tăng → 1 dòng `Shot` (`ShotDelta` > 1 nếu lỡ vài shot giữa 2 lần đọc). Khi dịch vụ khởi động lại, shot chạy trong lúc dịch vụ dừng được ghi bù bằng 1 dòng có `ShotDelta` tương ứng (tối đa 500 shot; nhiều hơn thì lấy làm mốc mới).

**OEE theo ca** (`dbo.usp_CalcOee`, chạy mỗi 5 phút cho hôm qua + hôm nay):

```
Thời gian kế hoạch = thời gian ca đã trôi qua – giờ nghỉ – dừng có kế hoạch
A   = Thời gian Chạy / Thời gian kế hoạch
P   = Σ(shot × chu kỳ chuẩn của khuôn) / Thời gian Chạy
Q   = (Σ shot × cavity – số lỗi) / (Σ shot × cavity)
OEE = A × P × Q          (mỗi hệ số tối đa 100%)
```

Trang web **OEE theo ca** (từ 30/11/2026) mặc định hiện **1 dòng / ca gộp mọi máy**: A = Σ giờ Chạy / Σ giờ kế hoạch, P = trung bình P từng máy có trọng số giờ Chạy, Q = (Σ sản phẩm – Σ lỗi) / Σ sản phẩm (cùng cách tính ô *OEE ca hiện tại* ở Tổng quan). Bấm 1 dòng ca → bảng từng máy của ca đó, nút **← Tất cả ca** để quay lại. Nút CSV vẫn xuất chi tiết từng máy × ca.

Tính lại các ngày cũ (VD sau khi nhập bù thay khuôn): `EXEC dbo.usp_CalcOee '2026-11-01', '2026-11-12';`

Giờ trong database là **giờ địa phương** (UTC+7). Truy vấn Grafana đổi giờ qua `dbo.fn_ToLocal` / `dbo.fn_ToUtc`.

## 9. Xử lý sự cố

| Hiện tượng | Kiểm tra |
|---|---|
| Máy luôn *Mất kết nối*, log `EW_SOCKET` | Ping IP máy; cổng 8193 (RoboshotCollector → Dò mạng); máy có option FOCAS Ethernet |
| Log `Thiếu Fwlib32.dll` | Thư mục Collector phải có `Fwlib32.dll`, `fwlibe1.dll` và các `Fwlib*.dll` |
| Máy *Dừng* dù đang chạy | `ShotCounterTag` sai địa chỉ → bộ đếm không tăng; xem ô `Shot ca` ở Tổng quan |
| OEE trống | Chưa khai báo khuôn cho máy (P không tính được) hoặc ca chưa có dữ liệu |
| Grafana báo lỗi đăng nhập SQL | Mixed Mode, TCP 1433; mật khẩu: sửa dòng `GRAFANA=` trong `MatKhau.txt` rồi chạy `doi_mat_khau.bat` |
| Hàng đợi database tăng (log) | SQL Server dừng / đầy ổ; dịch vụ giữ tối đa 200.000 lệnh và ghi bù khi SQL chạy lại |
| Máy khác không mở được web | Dịch vụ MesWeb đang chạy (`sc query MesWeb`); tường lửa server cho cổng 8080 (`install_service.bat` đã mở cho mạng cùng subnet); đúng IP server |
| Web báo "Lỗi cơ sở dữ liệu… Login failed" / log collector "Không đọc được danh sách máy" | Mật khẩu SQL không khớp: chạy `Scripts\doi_mat_khau.bat` để đồng bộ SQL với `MatKhau.txt`. Xem dòng `Cấu hình: mật khẩu SQL lấy từ …` đầu log để biết dịch vụ đọc file nào |
| MesWeb không khởi động, log "Access is denied" | Dịch vụ phải chạy bằng LocalSystem (mặc định), hoặc cấp quyền: `netsh http add urlacl url=http://+:8080/ user=<tài khoản>` |
| Web báo "Invalid object name dbo.AppUser" | Chưa chạy `Database\05_Upgrade_v2.sql` trên server |
| Trang *Thay đổi thông số* trống | Chưa có tag nào khai `"Kind": "Setpoint"`; hoặc chưa cài lại dịch vụ thu thập bản mới |
| Quên mật khẩu của Quản trị duy nhất | Trên server (SSMS), nâng một tài khoản khác lên Quản trị: `UPDATE MES.dbo.AppUser SET Role = 'Admin' WHERE UserName = N'ten_khac'`, rồi đăng nhập web bằng tài khoản đó để đặt lại mật khẩu. Nên có ít nhất 2 tài khoản Quản trị |
| Bộ đếm “nhảy” lớn | Log cảnh báo, lấy làm mốc mới (không tính shot ảo); bình thường khi máy reset bộ đếm |

## 10. Mở rộng

- **Thêm máy**: thêm dòng ở bảng Máy, Enabled = 1. Không cần build lại.
- **Euromap 77 (OPC UA)** cho máy đời mới: thêm driver mới trong `src\InjectionCollector\Drivers` (cài gói OPC UA .NET), đăng ký trong `MachineRunner.CreateDriver`.

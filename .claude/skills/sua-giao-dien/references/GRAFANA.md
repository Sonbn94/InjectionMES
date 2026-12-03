# Tài liệu tham chiếu Grafana — InjectionMES

## 1. Cơ chế nạp cấu hình (Provisioning) & Tác động Production

- **Dashboard provisioning** ([injectionmes.yaml](file:///C:/InjectionMES/Grafana/provisioning/dashboards/injectionmes.yaml#L1-L12)):
  - Đường dẫn nguồn (`options.path`, `:12`): `C:/InjectionMES/Grafana/dashboards` (file cấu hình được copy sang thư mục cài Grafana bởi [CaiGrafana.ps1](file:///C:/InjectionMES/Scripts/CaiGrafana.ps1#L67)).
  - Thư mục trên Grafana (`folder`, `:6`): `InjectionMES`.
  - Chu kỳ quét (`updateIntervalSeconds`, `:10`): `60` giây; `allowUiUpdates: true` (`:9`); `disableDeletion: false` (`:8`).
  - **Hệ quả quan trọng**: Sửa hoặc tạo file `*.json` trực tiếp trong `Grafana/dashboards/` là **sửa thẳng Grafana đang chạy production** (tối đa sau 60s tự nạp lại; mọi file `.json` thừa để trong thư mục này đều bị nạp gây trùng dashboard).
- **Datasource MSSQL** ([mes-mssql.yaml](file:///C:/InjectionMES/Grafana/provisioning/datasources/mes-mssql.yaml#L1-L22)):
  - `name: MES`, `uid: mes-mssql` (`:10`), `type: mssql` (`:9`), `isDefault: true` (`:16`).
  - Máy chủ & DB đích: `url: localhost:14330` (`:11`), `user: mes_grafana` (`:12`), `database: MES` (`:15`), `encrypt: "false"` (`:18`).
  - Mật khẩu trong repo giữ nguyên placeholder `password: "__MK_GRAFANA__"` (`:22`); khi cài máy chủ mới, `CaiGrafana.ps1:65` tự thay từ cấu hình triển khai.

---

## 2. Danh sách Dashboard (`Grafana/dashboards/*.json`)

| File | UID | Tiêu đề | Refresh | Số panel | Loại panel chính | Nguồn sinh / bảo trì | URL xem (kiosk) | View / Bảng SQL sử dụng |
|---|---|---|---:|---:|---|---|---|---|
| [00-so-do-xuong.json](file:///C:/InjectionMES/Grafana/dashboards/00-so-do-xuong.json) | `mes-floor` | `0. Sơ đồ xưởng` | `10s` | 14 | 2 `stat`, 7 `canvas` (panel 3 tiến độ ca/PO tuần + 6 thẻ máy), 4 `text` (HTML), 1 `table` | [CongCu/TaoDashboardSoDo.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardSoDo.ps1) (nguồn số KH = `dbo.PlanNowSnap`, MesWeb `PlanSnap.cs` ghi mỗi phút; [CaiSoDoXuong.ps1](file:///C:/InjectionMES/Scripts/CaiSoDoXuong.ps1) chỉ nạp DB view & đặt làm trang chủ) | `/d/mes-floor?orgId=1&kiosk` *(trang chủ Grafana)* | `dbo.vw_FloorStatus`, `dbo.vw_MachineOverview`, `dbo.OeeShift`, `dbo.Mold`, `dbo.PlanItemMold`, `dbo.PlanNowSnap` |
| [01-tong-quan-xuong.json](file:///C:/InjectionMES/Grafana/dashboards/01-tong-quan-xuong.json) | `mes-overview` | `1. Tổng quan xưởng` | `10s` | 7 | 5 `stat`, 1 `bargauge`, 1 `table` | Sửa JSON tay | `/d/mes-overview?kiosk` | `dbo.vw_MachineOverview`, `dbo.OeeShift`, `dbo.vw_StatusInterval` |
| [02-oee.json](file:///C:/InjectionMES/Grafana/dashboards/02-oee.json) | `mes-oee` | `2. OEE` | `1m` | 5 | 1 `stat`, 1 `timeseries`, 2 `barchart`, 1 `table` | Sửa JSON tay | `/d/mes-oee?kiosk` | `dbo.OeeShift`, `dbo.Machine`, `dbo.vw_Downtime`, `dbo.vw_OeeShift`, `dbo.fn_ToLocal`, `dbo.fn_ToUtc` |
| [03-chi-tiet-may.json](file:///C:/InjectionMES/Grafana/dashboards/03-chi-tiet-may.json) | `mes-machine` | `3. Chi tiết máy` | `30s` | 9 | 1 `state-timeline`, 2 `stat`, 3 `timeseries`, 3 `table` | Sửa JSON tay | `/d/mes-machine?kiosk` | `dbo.vw_StatusInterval`, `dbo.OeeShift`, `dbo.vw_MachineOverview`, `dbo.Shot`, `dbo.ParamChange`, `dbo.AlarmLog`, `dbo.Machine`, `dbo.fn_ToLocal`, `dbo.fn_ToUtc` |
| [04-check-sheet.json](file:///C:/InjectionMES/Grafana/dashboards/04-check-sheet.json) | `mes-checksheet` | `4. Check sheet` | `1m` | 9 | 4 `stat`, 1 `timeseries`, 2 `barchart`, 2 `table` | [CongCu/TaoDashboardCheckSheet.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardCheckSheet.ps1) | `/d/mes-checksheet?kiosk` | `dbo.vw_CsResultFlat`, `dbo.vw_CsActionFlat`, `dbo.vw_CsSlotFlat` |
| [05-andon-tv.json](file:///C:/InjectionMES/Grafana/dashboards/05-andon-tv.json) | `mes-andon` | `5. Andon TV` | `10s` | 9 | 1 `canvas` (tiến độ ca / PO tuần), 6 `stat`, 2 `table` | [CongCu/TaoDashboardAndon.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardAndon.ps1) | `/d/mes-andon?kiosk` | `dbo.vw_MachineOverview`, `dbo.vw_MoldShotStatus`, `dbo.PlanNowSnap`, `dbo.Mold`, `dbo.PlanItemMold` |
| [06-truyen-thong.json](file:///C:/InjectionMES/Grafana/dashboards/06-truyen-thong.json) | `mes-comm` | `6. Truyền thông` | `1m` | 12 | 4 `stat`, 7 `timeseries`, 1 `table` | [CongCu/TaoDashboardTruyenThong.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardTruyenThong.ps1) | `/d/mes-comm?kiosk` | `dbo.vw_MachineOverview`, `dbo.vw_CommOutage`, `dbo.vw_CommStatFlat`, `dbo.vw_SysStatFlat` |

- **Sơ đồ xưởng 03/12/2026 (k) (`00-so-do-xuong.json`)**: TaoDashboardSoDo nay sinh thêm panel 1 (ô Alarm 0 = nền tối), 2 (OEE chữ màu), 5 (lối đi B w=18), 10 (bảng chú ý: SQL + h=16) và tạo panel 17 (giờ + ca). Thẻ máy 4 phần tử chữ (_n,_t,_m,_cp). Màu sáng riêng cho TV nền đen: `#4ade80` / `#facc15` / `#fb923c` / `#d1d5db` – đỏ `#dc2626` chỉ dùng cho Alarm.
- **Bố cục TV Andon 03/12/2026 (`05-andon-tv.json`)**: TV 1920×1080, tổng `h = 27` không cuộn: tầng 1 canvas `w=24,h=7` 2 khối TIẾN ĐỘ CA / PO TUẦN (chép `BuildTopPlanPanel` của TaoDashboardSoDo, chữ to); tầng 2 6 stat `w=4,h=4` (Chạy/Dừng/Lỗi/Mất KN/OEE ca/Khuôn quá hạn PM); tầng 3 bảng TIẾN ĐỘ THEO MÃ HÀNG `w=17,h=16` (ô % tô màu bằng ký tự ẩn U+200B/C/D + mapping regex, mã chậm nhất lên đầu) + MÁY CẦN CHÚ Ý `w=7,h=16`.

---

## 3. Cách chạy script sinh & Thử nghiệm ra thư mục riêng

| Script | Tham số đầu vào | File đầu ra | Ghi ra thư mục thử (scratchpad) |
|---|---|---|---|
| [CongCu/TaoDashboardSoDo.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardSoDo.ps1) | `[string]$In`, `[string]$Out` *(mặc định `Grafana\dashboards\00-so-do-xuong.json`)* | `Grafana\dashboards\00-so-do-xuong.json` | **Đã hỗ trợ `-Out <đường dẫn tạm>`** để sinh thử trước khi ghi đè production |
| [CongCu/TaoDashboardCheckSheet.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardCheckSheet.ps1) | *(không có tham số)* | `Grafana\dashboards\04-check-sheet.json` (`:31`) | **Chưa hỗ trợ, cần thêm tham số `-Out`** (hiện ghi thẳng vào production) |
| [CongCu/TaoDashboardAndon.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardAndon.ps1) | `[string]$Out` *(mặc định `Grafana\dashboards\05-andon-tv.json`)* | `Grafana\dashboards\05-andon-tv.json` | **Đã hỗ trợ `-Out <đường dẫn tạm>`** để sinh thử trước khi ghi đè production |
| [CongCu/TaoDashboardTruyenThong.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardTruyenThong.ps1) | *(không có tham số)* | `Grafana\dashboards\06-truyen-thong.json` (`:33`) | **Chưa hỗ trợ, cần thêm tham số `-Out`** |
| [Scripts/CaiSoDoXuong.ps1](file:///C:/InjectionMES/Scripts/CaiSoDoXuong.ps1) | `-SqlServer '.\SQLEXPRESS01'` | Chạy `Database\07_FloorMap.sql`, ghi `custom.ini` đặt `00-so-do-xuong.json` làm trang chủ, khởi động lại dịch vụ `Grafana` | Chỉ chạy khi triển khai/cấu hình server; **không** chạy thử trên máy thật nếu chưa được phép dừng dịch vụ |
| [Scripts/CaiGrafana.ps1](file:///C:/InjectionMES/Scripts/CaiGrafana.ps1) | *(không có tham số; đọc mật khẩu khi cài)* | Cài Grafana, ghi `mes-mssql.yaml` (thay `__MK_GRAFANA__`), `injectionmes.yaml`, `custom.ini`, mở tường lửa cổng `3000` | Script cài đặt máy chủ mới; không dùng để sinh JSON |
| [Scripts/TaoPlaylistGrafana.ps1](file:///C:/InjectionMES/Scripts/TaoPlaylistGrafana.ps1) | `-Url` (`http://localhost:3000`), `-User` (`admin`), `-GiayMoiMan` (`30`), `-Dashboards` (`@('mes-andon','mes-floor','mes-overview','mes-checksheet')`), `-Ten` (`'TV xưởng'`) | Tạo/cập nhật playlist qua Grafana HTTP API (`Read-Host -AsSecureString` hỏi mật khẩu lúc chạy) | Gọi API lên server Grafana đích |

Cách chạy script sinh trong PowerShell (chỉ chạy khi đã sẵn sàng cập nhật file đích trong `Grafana\dashboards\`):
```powershell
powershell -ExecutionPolicy Bypass -File C:\InjectionMES\CongCu\TaoDashboardAndon.ps1
```
*(Nếu muốn kiểm tra JSON sinh ra trước khi đè bản production, phải bổ sung tham số `[string]$Out` vào script trước hoặc sao lưu/so sánh cẩn thận vì bản gốc ghi thẳng vào `Grafana\dashboards\`.)*

- **Grafana thử cổng 3099**: [CongCu/Grafana/ThuGrafana.ps1](file:///C:/InjectionMES/CongCu/Grafana/ThuGrafana.ps1) `-Dir <thư mục JSON>`; dừng bằng `-Lenh dung` (chạy tách biệt trên `127.0.0.1:3099` với thư mục tạm `%TEMP%\cc_grafana_thu`, không đụng dịch vụ `Grafana` production).

---

## 4. `Grafana/BanXuat/` và quy trình đưa bố cục sắp tay vào script

- **`Grafana/BanXuat/` là gì**: Thư mục lưu các file JSON do anh Sơn tự kéo thả/chỉnh sửa trực tiếp trên giao diện Grafana rồi bấm *Export* (nhiều bản mang định dạng schema v2 của Grafana 13, ví dụ `0. Sơ đồ xưởng-1794967721690.json`, ghi nhận tại [LICH_SU_CAP_NHAT.md](file:///C:/InjectionMES/TaiLieu/LICH_SU_CAP_NHAT.md#L1216)). Script cập nhật (`CapNhat.ps1`) cũng tự động dọn các file không theo chuẩn `NN-ten.json` từ `Grafana/dashboards/` vào `Grafana/BanXuat/` để tránh Grafana nạp trùng.
- **Quy trình đưa bố cục sắp tay vào code/script**:
  1. Anh Sơn sắp xếp vị trí/kích thước panel trên UI Grafana và xuất file vào `Grafana/BanXuat/`.
  2. Lập trình viên đối chiếu `gridPos` (`x, y, w, h`), `targets` (SQL), `fieldConfig` (`overrides`, `thresholds`, `mappings`) và `options` từ file trong `BanXuat/`.
  3. Cập nhật ngược vào `CongCu/TaoDashboard*.ps1` (với `04`, `05`, `06`) hoặc chuyển đổi về schema v1 chuẩn cho `00`–`03` để ghi lại file `NN-*.json` trong `Grafana/dashboards/`.
  4. Không giữ file xuất thô trong `Grafana/dashboards/` và kiểm tra lại xem schema v2 có khiến layout hoặc panel bị lỗi trên TV trước khi chốt.

---

## 5. Xem không đăng nhập & Playlist TV

- **Xem ẩn danh (`[auth.anonymous]`)**:
  - Cấu hình trong [Scripts/CaiGrafana.ps1](file:///C:/InjectionMES/Scripts/CaiGrafana.ps1#L91-L95) và [Scripts/CaiSoDoXuong.ps1](file:///C:/InjectionMES/Scripts/CaiSoDoXuong.ps1#L40-L44):
    - `enabled = true`
    - `org_name = Main Org.`
    - `org_role = Viewer`
    - `hide_version = true`
  - Ngoài ra cấu hình `[dashboards] default_home_dashboard_path = C:/InjectionMES/Grafana/dashboards/00-so-do-xuong.json` (`CaiGrafana.ps1:96-97`, `CaiSoDoXuong.ps1:45-46`) và `[security] allow_embedding = true`.
- **Playlist xoay vòng màn hình TV** ([Scripts/TaoPlaylistGrafana.ps1](file:///C:/InjectionMES/Scripts/TaoPlaylistGrafana.ps1#L1-L23)):
  - Mặc định xoay 4 màn: `mes-andon` → `mes-floor` → `mes-overview` → `mes-checksheet`, mỗi màn `30s` (`-GiayMoiMan`).
  - URL phát toàn màn hình không thanh điều hướng: `http://<IP-máy-chủ>:3000/playlists/play/<uid>?kiosk`.

---

## 6. Lưu ý kỹ thuật trích từ comment các script

1. **PowerShell tự bung mảng 1 phần tử** ([TaoDashboardAndon.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardAndon.ps1#L3-L4)):
   - Khi hàm trả về mảng có đúng 1 phần tử, PowerShell mặc định bung thành object đơn khi gọi `ConvertTo-Json`, làm Grafana nhận `targets: {...}` thay vì `targets: [{...}]` và **không chạy truy vấn SQL**.
   - **Cách đúng**: Luôn bọc `@(...)`, ví dụ `targets = @(Target $sql)` (`:10`, `:16`, `:22`...) và `transformations = @(...)` (`:64`).
2. **Tô màu ô bảng theo giá trị bằng ký tự ẩn Unicode** ([TaoDashboardAndon.ps1](file:///C:/InjectionMES/CongCu/TaoDashboardAndon.ps1#L27-L63)):
   - Dùng `NCHAR(8203)` (`\u200B`), `NCHAR(8204)` (`\u200C`), `NCHAR(8205)` (`\u200D`) nối vào cuối chuỗi `SP` trong SQL kết hợp `groupingToMatrix` và `regex` value mapping trong Grafana để tô màu ô giờ chạy trong bảng `Sản lượng theo giờ` mà không làm đổi số hiển thị và giữ cột tổng không bị tô nhầm.
3. **Mã hóa file JSON & file cấu hình** ([TaoDashboardAndon.ps1:95](file:///C:/InjectionMES/CongCu/TaoDashboardAndon.ps1#L95), [TaoDashboardCheckSheet.ps1:32](file:///C:/InjectionMES/CongCu/TaoDashboardCheckSheet.ps1#L32), [TaoDashboardTruyenThong.ps1:34](file:///C:/InjectionMES/CongCu/TaoDashboardTruyenThong.ps1#L34), [CaiGrafana.ps1:66,104](file:///C:/InjectionMES/Scripts/CaiGrafana.ps1#L66)):
   - Luôn ghi `*.json` và `mes-mssql.yaml` bằng `[IO.File]::WriteAllText(..., (New-Object Text.UTF8Encoding $false))` (**UTF-8 không BOM**) để tránh Grafana đọc lỗi.
   - Ghi `custom.ini` bằng **ASCII** và luôn sao lưu `custom.ini.bak_<timestamp>` trước khi sửa (`CaiGrafana.ps1:78`, `CaiSoDoXuong.ps1:31`).
4. **Giữ danh sách tắt plugin tiết kiệm RAM** ([CaiGrafana.ps1:50](file:///C:/InjectionMES/Scripts/CaiGrafana.ps1#L50), [CaiSoDoXuong.ps1:24,50](file:///C:/InjectionMES/Scripts/CaiSoDoXuong.ps1#L24)):
   - `[plugins] disable_plugins = ...` tắt 17 datasource/app thừa đi kèm Grafana 13.3.1 giúp giảm ~283 MB RAM; khi cập nhật `custom.ini` phải giữ lại phần này (tránh ghi đè mất).

## 7. Đối chiếu Grafana đang chạy ↔ repo (đo 02/12/2026, API ẩn danh, chỉ đọc)
- `GET http://localhost:3000/api/dashboards/uid/<uid>` đọc được không cần đăng nhập. API trả `meta.provisioned=false` cho cả 7 dashboard dù log báo "finished to provision dashboards" → **chưa chắc ghi file JSON có tự đè bản đang chạy** (cần kiểm chứng khi làm gói B: đổi 1 giá trị vô hại, chờ 60 s, đọc lại API).
- **ĐÃ KIỂM CHỨNG 02/12/2026 (gói B):** ghi file JSON → Grafana tự nạp đè bản đang chạy trong ≤ 60 s (version tăng, kể cả dashboard đã chỉnh tay trên UI – chỉnh tay sẽ MẤT nếu file đổi). Bản trước gói B: `Grafana/BanXuat/TruocGoiB_20261202/`. 03 trong repo nay = bản đang chạy.
- Bố cục (title / type / gridPos) cả 7 dashboard **giống file repo**. Nội dung panel giống hệt ở 00, 01, 02, 04, 05, 06.
- **`03-chi-tiet-may` (mes-machine, v3, sửa 25/11 17:10) khác repo**: 1 panel đổi `color.mode`, `fixedColor`, `thresholds`, `colorMode`, `textMode` + các mặc định Grafana tự thêm → **phải xuất bản đang chạy vào `Grafana/BanXuat/` và gộp vào repo TRƯỚC khi sửa 03**.

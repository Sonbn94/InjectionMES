# Kế hoạch: trang TV nhẹ `/tv` trong MesWeb (soạn 08/12/2026 – CHỜ DUYỆT)

## 1. Bối cảnh / lý do
- TV xưởng: Android 65", mở Grafana bằng app tự build **GrafanaTV** (nguồn `RiengTu\GrafanaTV\`, không commit).
- Đã xử lý tạm:
  - **1.2** – khóa khung 1920×1080 + `kiosk&autofitpanels` → hết kéo dãn / mất hàng dưới.
  - **1.3** – giữ trang sống (2–3 link, mỗi link 1 WebView) → chuyển trang tức thì.
- Còn tồn tại: **lần mở đầu vẫn chậm**. Đo 08/12/2026:
  - Server nhanh: truy vấn Sơ đồ xưởng tổng 0,12 s (11 truy vấn), Andon 0,47 s; 716/734 truy vấn trong ngày < 0,2 s; HTML 0,008 s; JS cache 1 năm, đã gzip.
  - Chậm do TV: Grafana 13 ≈ 5,3 MB JS (1,2 MB nén) phải biên dịch + dashboard `mes-floor` có **7 panel canvas ~150 phần tử** dựng lại mỗi lần mở.
- Hướng gốc: trang TV riêng, HTML/JS thuần ~30–50 KB, 1 API → mở < 1–2 s trên TV yếu. Grafana giữ nguyên cho PC văn phòng.

## 2. Phạm vi
| Hạng mục | Nội dung |
|---|---|
| Trang | `src/MesWeb/wwwroot/tv.html` + `tv.js` + `tv.css` (file mới). **Không nạp `app.js`.** Sân khấu cố định 1920×1080, co giãn `transform: scale(min(innerWidth/1920, innerHeight/1080))`, căn giữa, nền tối – không kéo dãn ở mọi tỉ lệ. |
| Màn hình | `/tv?v=floor` = Sơ đồ xưởng; `/tv?v=andon` = Andon; `/tv?v=floor,andon&t=30` tự luân phiên trong cùng trang (không tải lại) → app GrafanaTV chỉ cần 1 link. |
| API | `GET /api/tv` (file mới `src/MesWeb/TvBoard.cs`) trả JSON gộp, làm mới 10 s; cache RAM 5 s (nhiều TV không tăng tải SQL Express). |
| Đăng nhập | Đề xuất: **không cần đăng nhập, chỉ trong LAN** (giống Grafana ẩn danh). Phương án khác: tài khoản TV chỉ xem. → **anh Sơn chọn.** |
| Bố cục khu | Danh sách khu đưa vào `SysSettings.Defs` (`src/InjectionCollector/Core/SysSettings.cs`), khóa đề xuất `TvFloorLayout`, Quản trị sửa trên web; giá trị mặc định = mảng `$khus` hiện tại của `CongCu/TaoDashboardSoDo.ps1:17-24`. |
| Không đổi | DB schema, Collector, dashboard Grafana. → **Gói chỉ Web.** |

## 3. Nội dung hiển thị (chép đúng nguồn số của Grafana để số khớp)
### 3.1 `v=floor` (theo `CongCu/TaoDashboardSoDo.ps1`)
- Hàng đầu:
  - Đếm Chạy / Dừng / Alarm / Mất kết nối / Tổng máy – `dbo.vw_FloorStatus` (script `:420-424`).
  - OEE ca % – `dbo.OeeShift`, ca mới nhất (`:425-433`).
  - Tiến độ ca + PO tuần (`ca_p/ca_s/ca_g`, `t_p/t_s/t_g`) – `dbo.PlanNowSnap`, `UpdatedAt` trong 10 phút (`:228-311`).
- 6 khu thẻ máy: A01–A07, A08–A12, A13–A18, A21–A25, B01–B11, B12–B14 + nhãn lối đi / cửa xưởng.
- Thẻ máy gồm 4 dòng (`:55-107`, `:152-198`):
  - mã vị trí;
  - `Txt` (trạng thái + thời lượng, `vw_FloorStatus`);
  - `MoldModel #MoldNo` (`vw_MachineOverview`);
  - `Ca XX%` (`PlanNowSnap` qua `PlanItemMold`).
- Nối máy ↔ vị trí: `Pos = UPPER(REPLACE(Code,'-',''))` (`Database/07_FloorMap.sql:15`).
- Màu nền thẻ theo `Kind` (`:187-193`): 1 `#16a34a`, 2 `#d97706`, 3 `#dc2626`, 0 `#6b7280`, 9 `#3A3A3A`, -1 `#1C1C1C`.
- Màu chữ % ca: <75 `#fb923c`, 75–90 `#facc15`, ≥90 `#4ade80`, không có KH `#d1d5db`.
- Bảng "Máy cần chú ý" (Máy, Trạng thái, Bao lâu, Alarm) – `vw_FloorStatus` với `Kind IN (0,2,3)` (`:313-353`).
- Thứ / ngày / giờ + tên ca – `dbo.Shift` (`:355-406`).

### 3.2 `v=andon` (theo `CongCu/TaoDashboardAndon.ps1`)
- Khối TIẾN ĐỘ CA / PO TUẦN chữ lớn (`:102-152`): <75 đỏ, 75–90 cam, ≥90 xanh.
- 6 ô số:
  - Đang chạy / Dừng / Lỗi / Mất KN – `vw_MachineOverview.Status` 1/2/3/0;
  - OEE ca có trọng số (`:75-88`);
  - Khuôn quá hạn PM – `vw_MoldShotStatus`, `Active=1 AND MaintLevel=2`.
- Bảng TIẾN ĐỘ THEO MÃ HÀNG (`:153-205`): Mã hàng, Máy, Ca SL/KH, % ca, Tuần SL/PO, % tuần; mã chậm nhất lên đầu.
- Bảng MÁY CẦN CHÚ Ý: TOP 11 `Status <> 1` (`:225`).
- Ghi chú: panel `$gio` "Sản lượng theo giờ" (`:29-74`) đang bị bỏ khỏi `$panels` (`:226`) → hỏi anh có cần trên `/tv` không.

## 4. Vị trí sửa (khảo sát Hydrogen 08/12/2026)
- **Route trang:** `src/MesWeb/WebServer.cs:444` – neo `if (path == "/" || path == "") path = "/index.html";` → thêm `/tv` → `/tv.html`. File tĩnh không cần đăng nhập (`HandleStatic`, `WebServer.cs:440-463`).
- **Route API:** đăng ký `w.Map("GET", "/api/tv", null, TvBoard.Get)` (`minRole = null` = ẩn danh, `WebServer.cs:148-151, 273-284`); thêm vào danh sách đăng ký ở `src/MesWeb/Program.cs:89-103`.
- **Bắt buộc chặn ngoài LAN** trong handler: `if (!NetZone.IsLan(ctx.Client)) → 403` (`src/MesWeb/Auth.cs:41`). Lý do: `NetZone.Blocked` chỉ chạy khi có session (`WebServer.cs:268-272`).
- **Quyền:** cập nhật `Access.Pages` (`Access.cs:28-51`) + `Access.RouteMap` (`Access.cs:55-100`) theo quy ước dự án (nếu chọn tài khoản TV thay cho ẩn danh).
- **Có thể tham khảo:** `GET /api/overview` (`Api.cs:30`), `PlanNow.Get` (`PlanNow.cs:14`) – nhưng `/api/tv` chỉ trả đúng trường TV cần.
- **Ràng buộc:** C# 7.3 / .NET 4.8 / 0 NuGet; SQL tham số hóa qua `Ctx.Q()`; JS `'use strict'`, DOM qua `textContent`, không `innerHTML` với dữ liệu; màu đúng `CHUAN_THI_GIAC.md`.

## 5. Các bước
1. Anh duyệt plan + chọn cách đăng nhập (mục 2).
2. Hydrogen `giao` lượt 1: `TvBoard.cs` + route + `SysSettings` (≈150 dòng C#) → MSBuild OK.
3. Hydrogen `giao` lượt 2: `tv.html/js/css` (≈300 dòng) + kịch bản thử `CongCu/MayChuThu/KichBan/Tv_Board.mjs`.
4. Review (`mes-reviewer`).
5. Thử trên MES_THU 8099:
   - 3 cỡ 1920×1080 / 1366×768 / 960×540;
   - so số với Grafana;
   - đo dung lượng trang (< 60 KB) và thời gian API (< 100 ms).
6. Gửi ảnh → anh duyệt → `dong-goi-cai-dat` (gói Web, tự cài) → LICH_SU + `HUONG_DAN_TV.md`.
7. Đổi link trên app GrafanaTV sang `http://192.168.10.10:8080/tv?v=floor,andon&t=30` (MesWeb mặc định `http://+:8080/`, `Program.cs:84`).

## 6. Câu hỏi chờ anh Sơn
- [ ] Duyệt plan?
- [ ] `/tv` xem không cần đăng nhập trong LAN, hay tài khoản TV chỉ xem?
- [ ] Có cần bảng "Sản lượng theo giờ" trên màn Andon không?

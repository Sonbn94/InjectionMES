# Chuẩn thị giác InjectionMES

Tài liệu tham chiếu các giá trị màu sắc, kích thước, khoảng cách đang dùng trong [app.css](file:///C:/InjectionMES/src/MesWeb/wwwroot/app.css), [app.js](file:///C:/InjectionMES/src/MesWeb/wwwroot/app.js) và các dashboard Grafana.

---

## 1. Biến `:root` hiện có (`src/MesWeb/wwwroot/app.css:1-4`)

| Tên biến | Giá trị | Ý nghĩa | Số chỗ dùng `var(--x)` |
|---|---|---|---|
| `--side` | `#1f2937` | Nền thanh menu trái & header mobile | CSS: 2 (`:13`, `:226`) · JS: 0 |
| `--side-hover` | `#374151` | Nền hover mục menu & nút hộp người dùng | CSS: 2 (`:18`, `:23`) · JS: 0 |
| `--accent` | `#2563eb` | Xanh chủ đạo (nút `.primary`, tab/mục đang chọn, viền focus) | CSS: 44 · JS: 4 (`:822`, `:1248`, `:1270`×2) |
| `--bg` | `#f3f4f6` | Nền tổng thể trang & khung phụ | CSS: 3 (`:7`, `:493`, `:560`) · JS: 0 |
| `--line` | `#d1d5db` | Viền bảng, thẻ, ô nhập, đường kẻ phân cách | CSS: ~70 · JS: 1 (`:1300`) |
| `--dim` | `#6b7280` | Chữ phụ, nhãn gợi ý, chú thích mờ | CSS: 55 · JS: 15 |
| `--ink` | `#111827` | Chữ chính, tiêu đề đậm | CSS: 14 · JS: 0 |
| `--run` | `#16a34a` | Trạng thái Chạy / Tốt / Đạt | CSS: 3 (`:301`, `:305`, `:334`) · JS: 15 |
| `--idle` | `#d97706` | Trạng thái Dừng / Cảnh báo vàng / Sắp đến hạn | CSS: 3 (`:157`, `:415`×2) · JS: 14 |
| `--alarm` | `#dc2626` | Trạng thái Lỗi / Nguy hiểm / Số đếm đỏ | CSS: 18 · JS: 15 |
| `--off` | `#6b7280` | Trạng thái Mất kết nối | CSS: 0 · JS: 2 (`:193`, `:1239`) |

> **Biến `var(--x)` đang được gọi nhưng CHƯA khai báo trong `:root`** (dễ lỗi màu hoặc lệ thuộc fallback):
> - `--card` (`app.css:308`): có fallback `#fff`
> - `--nomold` (`app.js:1226`): có fallback `#7c3aed` (màu tím máy chạy chưa gán khuôn)
> - `--border` (`app.js:2632`): **không có fallback**
> - `--muted` (`app.js:5562`, `:5868`): **không có fallback**
> - `--ok` (`app.js:6719`): có fallback `#1a7f37`; `--bad` (`app.js:6719`): có fallback `#c62828`

---

## 2. Top 25 mã màu viết thẳng trong `app.css` + `app.js`

*(Không tính 11 dòng khai báo trong `:root` ở `app.css:2-3`; ghi rõ nếu chỉ là giá trị fallback của `var(...)`.)*

| # | Mã màu | Số lần CSS | Số lần JS | Nghĩa suy ra | Biến hiện có nên dùng |
|---:|---|---:|---:|---|---|
| 1 | `#fff` | >80 *(+1 fallback `:308`)* | 4 | Nền thẻ/bảng/hộp thoại, chữ trên nền nút màu | *(chưa có trong `:root`)* |
| 2 | `#f3f4f6` | 20 | 3 | Nền nhạt dòng/chip/hover, track phụ | `var(--bg)` |
| 3 | `#dc2626` | 16 | 5 | Lỗi, vi phạm, cảnh báo đỏ, giá trị NG | `var(--alarm)` |
| 4 | `#e5e7eb` | 11 | 4 | Nền đầu bảng (`thead`), track thanh tiến độ | *(chưa có)* |
| 5 | `#000` | 11 | 3 | Nền camera QR, khung chữ ký, vẽ QR | *(chưa có)* |
| 6 | `#2563eb` | 1 *(+15 fallback)* | 4 *(+1 fallback)* | Xanh nút chính, liên kết, giá trị chuẩn | `var(--accent)` |
| 7 | `#6b7280` | 4 | 8 | Chữ phụ, trạng thái tắt/chưa có | `var(--dim)` / `var(--off)` |
| 8 | `#d97706` | 7 | 4 | Trạng thái Dừng, cảnh báo mức trung bình | `var(--idle)` |
| 9 | `#eff6ff` | 10 | 0 | Nền xanh dương rất nhạt (chip/dòng/vùng thả) | *(chưa có)* |
| 10 | `#374151` | 9 | 1 | Chữ xám đậm / viền tối hover | `var(--side-hover)` *(đang dùng lẫn vai trò)* |
| 11 | `#16a34a` | 7 | 2 | Chạy tốt, đạt chuẩn (OK), hoàn tất | `var(--run)` |
| 12 | `#eef0f2` | 9 | 0 | Đường kẻ mảnh phân cách các dòng | *(chưa có)* |
| 13 | `#9ca3af` | 7 | 2 | Chữ rất nhạt, nhãn vô hiệu / không phải hàng đúc | *(chưa có)* |
| 14 | `#f9fafb` | 8 | 0 | Nền sọc xen kẽ / hover bảng nhẹ | *(chưa có)* |
| 15 | `#dbeafe` | 8 | 0 | Nền dòng đang chọn (`tr.sel`), hover chip xanh | *(chưa có)* |
| 16 | `#bfdbfe` | 8 | 0 | Viền xanh dương nhạt quanh chip / thẻ focus | *(chưa có)* |
| 17 | `#fef2f2` | 7 | 0 | Nền đỏ rất nhạt cho dòng/ô cảnh báo, NG | *(chưa có)* |
| 18 | `#fffbeb` | 7 | 0 | Nền vàng nhạt cho ô chờ xử lý / thay đổi | *(chưa có)* |
| 19 | `#f59e0b` | 7 | 0 | Viền/thanh tiến độ vàng cam đang chạy | *(chưa có)* |
| 20 | `#4b5563` | 6 | 1 | Chữ phụ đậm, nền hover nút tối | *(chưa có)* |
| 21 | `#111827` | 4 | 2 | Chữ đậm nội dung, nền tối | `var(--ink)` |
| 22 | `#1d4ed8` | 6 | 0 | Chữ xanh đậm trong chip, hover nút `.primary` | *(chưa có)* |
| 23 | `#fef3c7` | 4 | 0 | Nền vàng đánh dấu (`tr.mark`), nhãn SQL | *(chưa có)* |
| 24 | `#fecaca` | 4 | 2 | Viền/nền đỏ nhạt (`< 60%`, ô lỗi nhẹ) | *(chưa có)* |
| 25 | `#d1d5db` | 3 | 2 | Viền khung, viền ô nhập / bảng | `var(--line)` |

*(Ngoài ra còn `#fee2e2` 4 lần CSS và `#92400e` 4 lần CSS cho nền đỏ nhạt `rowbad` và chữ nâu cam trên nền vàng.)*

---

## 3. Cỡ chữ, khoảng cách / bo góc và chiều cao nút — chip (`app.css`)

### 3.1 Cỡ chữ (`font-size`)

| Cỡ chữ | Số lần (CSS) | Vị trí / vai trò chính |
|---|---:|---|
| `12px` | ~38 | Nhãn gợi ý, chip, bảng phụ, badge, ô nhật ký |
| `13px` | ~34 | Nút `.btn`, ô nhập, mục menu, dòng bảng chi tiết |
| `14px` | ~22 | Cỡ chuẩn `body` (`app.css:7`), tiêu đề thẻ, giá trị ô |
| `16px` | ~15 | Input & nút trên mobile `≤ 760px` chống iOS auto-zoom (`:239`, `:245`), tiêu đề hộp thoại |
| `15px` | ~11 | Tiêu đề phần, `h3`, giá trị KPI vừa |
| `11px` | ~11 | Nhãn phụ nhỏ, badge đếm, chú thích ảnh |
| `13.5px` | 1 | Cỡ chữ bảng chính `table.grid` (`app.css:50`) |
| `11.5px` / `12.5px` | 2 / 1 | Chip nhỏ, bảng danh mục / nhật ký |
| `18px` / `20px` | 3 / 4 | Số shot nổi bật mobile, tiêu đề trang & thương hiệu (`:14`, `:26`) |
| `10px` | 1 | Chữ siêu nhỏ (chú thích in / nhãn phụ) |
| `5px` / `7px` / `8px` | 5 | Chỉ dùng trong `@media print` in tem/bảng A4 |

### 3.2 Khoảng cách & bo góc (`border-radius`)

| Thuộc tính | Giá trị phổ biến | Số lần ước tính | Áp dụng chính |
|---|---|---:|---|
| `border-radius` | `4px` | ~24 | Nhãn, tag nhỏ, ô matrix, khung bảng nhỏ |
| `border-radius` | `6px` | ~20 | Thẻ máy, hộp thoại phụ, ô nhập tìm kiếm, khung bọc |
| `border-radius` | `8px` | ~21 | Thẻ `.card`, `.dialog`, khung Check sheet, khối nội dung |
| `border-radius` | `3px` | ~14 | Nút `.btn` (`:36`), ô nhập cơ bản (`:44`), `.sbox` (`:30`) |
| `border-radius` | `10px` | ~8 | Khung thẻ lớn, nút rộng |
| `border-radius` | `999px` | ~8 | Chip lọc (`.dchip`, `.syshchip`, `.waitchip`, badge đếm) |
| `gap` / `padding` | `4px`, `6px`, `8px`, `10px`, `12px`, `16px` | Đa số | Khoảng cách thanh công cụ (`6px–8px`), thẻ (`10px–16px`) |

### 3.3 Chiều cao nút (`.btn`) & chip hiện tại

| Thành phần | Vị trí CSS | Desktop | Mobile (`≤ 760px`) |
|---|---|---|---|
| `.btn` mặc định | `app.css:36`, `:246` | `padding: 5px 12px` (~30px) | `.bar > .btn`: `min-height: 44px` |
| `.acts .btn` | `app.css:155` | `padding: 2px 8px` (~22px, nút nhỏ trong ô bảng) | *(kế thừa hoặc xuống dòng)* |
| `.btn.ib` (nút có icon) | `app.css:879`, `:895` | `min-height: 32px` | `min-height: 36px` |
| `.btn.rbtn` (nút cuộn / thao tác máy) | `app.css:723` | `min-height: 34px` | *(chưa đổi riêng)* |
| `.csfoot .btn` (chân Check sheet) | `app.css:494` | `min-height: 44px` | `min-height: 44px` |
| `.dchip` (chip ngày) | `app.css:1342`, `:1347` | `padding: 3px 10px` | `min-height: 32px` |
| `.syshchip` (chip tìm nhanh) | `app.css:1097` | `padding: 3px 10px` | *(chưa đặt `min-height` riêng)* |
| `.waitchip` (chip khuôn chờ nhập shot) | `app.css:413`, `:420` | `padding: 4px 10px` | `min-height: 36px` |
| `.cschip` (chip chọn Check sheet) | `app.css:466` | `min-height: 40px` | `min-height: 40px` |
| `.cssym` (nút ký hiệu OK/NG Check sheet) | `app.css:484`, `:512` | `min-height: 44px` | `min-height: 48px` |
| `.rchip` (chip tham số máy) | `app.css:708`, `:729` | `min-height: 52px` | `min-height: 56px` |

---

## 4. Đối chiếu màu trạng thái máy: MES Web ↔ Grafana

| Trạng thái | MES Web (`app.css:3`, `app.js:192-194, 1223`) | `00-so-do-xuong.json` | `01-tong-quan-xuong.json` & `03-chi-tiet-may.json` | `05-andon-tv.json` (`CongCu/TaoDashboardAndon.ps1`) | `04-check-sheet` & `06-truyen-thong` |
|---|---|---|---|---|---|
| **Chạy** | `--run`: `#16a34a` | `#1F9D3A` | `green` (tên chuẩn Grafana) | `green` (`:13`, `:19`) | *(chưa cấu hình màu trạng thái máy)* |
| **Chạy chưa gán khuôn** | `--nomold`: `#7c3aed` (`app.js:1226`) | *(chưa phân biệt)* | *(chưa phân biệt)* | *(chưa phân biệt)* | *(chưa cấu hình)* |
| **Dừng** | `--idle`: `#d97706` (cam đất) | `#F2A91B` (vàng cam) | `yellow` (vàng tươi) | `orange` (`:13`, `:19`) | *(chưa cấu hình)* |
| **Lỗi** | `--alarm`: `#dc2626` | `#E02F44` *(nhãn ghi `ALARM`)* | `red` | `red` (`:13`, `:19`) | *(chưa cấu hình)* |
| **Mất kết nối** | `--off`: `#6b7280` | `#7A7A7A` | `#8e8e8e` | `dark-gray` (`:13`, `:19`) | *(chưa cấu hình)* |
| **Tắt / Trống** | *(không hiển thị màu riêng)* | Tắt: `#3A3A3A` · Trống: `#1C1C1C` | *(không có)* | *(không có)* | *(chưa cấu hình)* |

### Các chỗ đang lệch nhau cần lưu ý
1. **Trạng thái Dừng dùng 4 mã khác nhau**: Web `#d97706`, Sơ đồ `#F2A91B`, Tổng quan/Chi tiết `yellow`, Andon TV `orange`.
2. **Mất kết nối dùng 4 mã khác nhau**: Web `#6b7280`, Sơ đồ `#7A7A7A`, Tổng quan/Chi tiết `#8e8e8e`, Andon TV `dark-gray`.
3. **Trạng thái Lỗi**: Web dùng `#dc2626` + chữ `Lỗi`, Sơ đồ dùng `#E02F44` + chữ `ALARM` (chưa Việt hóa đồng nhất như màn khác), các dashboard khác dùng tên màu `red`.
4. **Chạy chưa gán khuôn**: Web có màu tím `#7c3aed` để nhắc gán khuôn ngay; Grafana chưa tách màu trạng thái này.

---

## 5. Đề xuất bộ biến chuẩn — **CHƯA ÁP DỤNG**

*(Chỉ là đề xuất chuẩn hóa cho đợt nâng cấp CSS sau; hiện tại các biến dưới đây chưa được thêm vào `:root`.)*

### 5.1 Nhóm trạng thái máy (5 biến)
- `--st-run`: `#16a34a` (Đang chạy)
- `--st-idle`: `#d97706` (Đang dừng)
- `--st-alarm`: `#dc2626` (Đang lỗi)
- `--st-off`: `#6b7280` (Mất kết nối)
- `--st-nomold`: `#7c3aed` (Chạy chưa có khuôn)

### 5.2 Nhóm nút bấm (4 biến)
- `--btn-primary-bg`: `#2563eb` (Nền nút chính)
- `--btn-primary-hover`: `#1d4ed8` (Hover nút chính)
- `--btn-danger-bg`: `#dc2626` (Nền nút xóa/nguy hiểm)
- `--btn-surface`: `#ffffff` (Nền nút phụ chuẩn)

### 5.3 Nhóm nền (5 biến)
- `--bg-page`: `#f3f4f6` (Nền trang — thay `--bg`)
- `--bg-surface`: `#ffffff` (Nền thẻ, bảng, hộp thoại — thay `#fff` & `--card`)
- `--bg-subtle`: `#f9fafb` (Nền hàng xen kẽ, hover nhẹ)
- `--bg-head`: `#e5e7eb` (Nền đầu bảng `thead`, track tiến độ)
- `--bg-selected`: `#dbeafe` (Nền dòng/chip đang chọn; phụ nhạt `#eff6ff`)

### 5.4 Nhóm viền (3 biến)
- `--line-strong`: `#d1d5db` (Viền khung/ô nhập — thay `--line` / `--border`)
- `--line-soft`: `#eef0f2` (Đường kẻ mảnh giữa dòng bảng)
- `--line-accent`: `#bfdbfe` (Viền xanh nhạt quanh thẻ/chip chọn)

### 5.5 Nhóm chữ (4 biến)
- `--ink-main`: `#111827` (Chữ chính — thay `--ink`)
- `--ink-muted`: `#6b7280` (Chữ phụ — thay `--dim` / `--muted`)
- `--ink-soft`: `#9ca3af` (Chữ mờ / nhãn vô hiệu)
- `--ink-accent`: `#1d4ed8` (Chữ nhấn xanh trên chip/liên kết)

### 5.6 Nhóm cảnh báo / phản hồi (4 biến)
- `--warn-bg`: `#fffbeb` (Nền cảnh báo vàng nhạt; đánh dấu: `#fef3c7`)
- `--warn-ink`: `#92400e` (Chữ nâu cam trên nền vàng)
- `--err-bg`: `#fef2f2` (Nền báo lỗi đỏ nhạt; nhấn mạnh: `#fee2e2`, viền `#fecaca`)
- `--ok-bg`: `#dcfce7` *(hoặc xanh nhạt thống nhất khi chuẩn hóa trạng thái đạt)*

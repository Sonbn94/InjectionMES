---
name: sua-giao-dien
description: Sửa / cải tiến giao diện InjectionMES – web MES (app.js, app.css, index.html, huongdan.html) và dashboard Grafana (Grafana\dashboards, TaoDashboard*.ps1). Dùng khi anh Sơn nói "sửa giao diện", "tràn ô", "lệch", "xấu / vỡ trên điện thoại", "đổi bố cục", "thêm cột / nút / thẻ", "đổi màu", "sửa dashboard / Grafana / TV Andon". KHÔNG dùng cho báo lỗi đã duyệt (skill xu-ly-bao-loi riêng).
---

# Sửa giao diện MES + Grafana (anh Sơn duyệt 02/12/2026)

Skill này là lớp điều phối + kiến thức giao diện. Các bước giao việc / thử / cài dùng lại skill có sẵn: `giao-hydrogen` → `thu-may-chu-thu` → `dong-goi-cai-dat`. Claude không tự đọc `app.js` (729 KB) / `app.css` – hỏi Hydrogen (`GiaoViec.bat hoi`).

Tham chiếu (đọc phần cần, không đọc hết):
- `references/LUAT_UI.md` – luật bắt buộc + chuẩn nút cho công nhân.
- `references/BAN_DO_TRANG.md` – `#hash` → hàm render → selector CSS → API → quyền → kịch bản thử có sẵn.
- `references/THANH_PHAN.md` – hàm dùng chung (`h`, `numInput`, `grid`, `btn`, `toast`, chip ngày, modal…) + các trang đang dùng.
- `references/CHUAN_THI_GIAC.md` – biến màu, cỡ chữ, khoảng cách, breakpoint; bảng màu MES ↔ Grafana.
- `references/GRAFANA.md` – dashboard nào sinh bằng script nào, cách sửa, cách thử.
- `references/LOI_HAY_GAP.md` – bài học cũ (lấy từ `TaiLieu/LICH_SU_CAP_NHAT.md`).

## 1. Phân loại yêu cầu (quyết định đường đi)
| Loại | Ví dụ | Đường đi |
|---|---|---|
| A. Chỉ CSS | tràn ô, khoảng cách, màu, cỡ chữ | `hoi` tìm selector → `giao` medium → thử |
| B. JS dựng DOM | thêm cột, đổi bố cục, nút, chip | `hoi` tìm hàm render + trang dùng chung → `giao` high → thử |
| C. Trang / API mới | màn hình mới | thêm `Access.Pages` + `Access.RouteMap`, `Ctx.Q()`, CSRF `X-MES: 1`; hỏi anh duyệt plan |
| D. Có SQL / Collector | số liệu mới cần bảng / view | theo CLAUDE.md đầy đủ (SQL idempotent, BOM, GRANT, MES_THU); KHÔNG tự cài |
| G. Grafana | panel, màu, bố cục, truy vấn dashboard | mục 6 |

Sửa ≤ 5 dòng hiển nhiên (đổi chữ, 1 giá trị CSS) → Claude tự sửa (CLAUDE.md), vẫn thử đủ.

## 2. Khảo sát (Hydrogen `hoi`, chạy song song)
Câu hỏi mẫu: "Trang `#<hash>`: hàm render (file:dòng + neo), selector CSS áp dụng cho <phần tử>, hàm dùng chung nào được gọi và **những trang khác cũng dùng nó**, API cấp dữ liệu, độ dài dữ liệu lớn nhất có thể (mã khuôn, tên SP, số)". Ghi trả lời mới vào `references/BAN_DO_TRANG.md` nếu bảng chưa có.

## 3. Chụp TRƯỚC khi sửa
`MayChuThu.ps1 DongBo` (bản hiện tại) → `ThuTay.mjs` chụp trang ở 1366×768 và 375×812 → giữ ảnh `truoc_*.png` trong scratchpad để so sau.

## 3b. ẢNH MÔ PHỎNG TRƯỚC / SAU → DUYỆT RỒI MỚI SỬA CODE (anh Sơn chốt 09/12/2026, bắt buộc)
Mọi việc sửa giao diện: **chưa đụng code** cho tới khi anh duyệt mẫu. Dựng HTML tĩnh ở `%TEMP%\cc_<viec>\mock.html` chép đúng CSS hiện tại (biến màu `:root`, rule desktop + rule `@media` điện thoại), dữ liệu lấy theo ảnh/số thật → hiển thị **TRƯỚC và SAU cạnh nhau**, cả điện thoại 375 px và máy tính → chụp Edge headless (`Start-Process msedge --headless=new --force-device-scale-factor=2 --screenshot=... -Wait`) → SendUserFile `display: "render"`, caption nêu điểm đổi. Anh góp ý → sửa mẫu, gửi lại bản mới. Anh nói "duyệt" mới sang mục 4. Sau khi sửa code vẫn gửi ảnh thật ở mục 5.

## 4. Đặc tả + giao (`giao-hydrogen`)
Đặc tả ngắn gồm: mô tả trước → sau; cỡ màn hình; `target_files`; luật trong `LUAT_UI.md` (dán nguyên khối "Luật bắt buộc"); "**không đổi hàm dùng chung** ngoài danh sách trang đã liệt kê; nếu buộc phải đổi → liệt kê trang ảnh hưởng"; màu chỉ dùng biến trong `CHUAN_THI_GIAC.md` (không thêm mã màu mới); giao luôn kịch bản thử `CongCu/MayChuThu/KichBan/<Trang>_<Viec>.mjs` (mẫu `VD_TongQuan.mjs`) + cập nhật `huongdan.html` nếu nhãn / bố cục người dùng thấy thay đổi. `app.js` ≤ ~80 dòng / lượt.

## 5. Thử + duyệt ảnh (`thu-may-chu-thu`)
**Chỉ sửa giao diện** (JS hiển thị / CSS / HTML tĩnh, không đổi API, SQL, C#, `Access`, đăng nhập) → **KHÔNG chạy thử MES_THU** (anh Sơn chốt 09/12/2026): ảnh mô phỏng đã duyệt (mục 3b) + review diff + `node --check` là đủ → đóng gói `DongGoi -Cai` thẳng. Các bước dưới chỉ dùng khi có đụng logic / API / dữ liệu.
1. Review diff bằng `hoi` (hoặc agent `mes-reviewer`): soát thêm `innerHTML` với dữ liệu, `type="number"`, mã màu `#xxxxxx` mới, chữ hướng dẫn trên màn hình.
2. `DongBo` → chạy kịch bản: 1366×768, 1280×768, 375×812 (+ 375×420 nếu có ô nhập). Đạt khi: không cuộn ngang, `DO_TRAN` = 0, nhãn không xuống dòng, chiều cao thẻ ổn định, không lỗi JS, gán tạm dữ liệu dài nhất vẫn đạt, trang dùng chung hàm bị sửa cũng đạt.
3. **Gửi ảnh trước / sau cho anh Sơn** (SendUserFile, `display: "render"`, caption: màn hình + cỡ + dữ liệu giả nếu có) → **chờ anh duyệt**.
4. `ChayKiemTra.bat --trang=<trang sửa + trang dùng chung hàm/CSS bị đụng>` → `0 lỗi` (chỉ chỗ liên quan, anh Sơn 02/12/2026; toàn bộ khi đụng khung chung – xem `thu-may-chu-thu` mục 5). Dọn Edge / `mesthu-*` / ảnh.
5. `dong-goi-cai-dat`. Gói chỉ giao diện (không SQL / Collector) → được tự cài `CAP_NHAT nogit`. Màn hình đang treo ở xưởng (TV Andon, tablet máy) nhận bản mới khi tải lại trang – ghi trong báo cáo nếu cần F5.

## 6. Grafana
- **Cảnh báo:** Grafana production đọc trực tiếp `C:\InjectionMES\Grafana\dashboards\*.json` (provisioning, 60 giây). **Ghi đè file JSON trong repo = sửa production ngay.** Không có Grafana thử.
- 04 / 05 / 06 có script sinh (`CongCu\TaoDashboard*.ps1`) → sửa **script**, không sửa JSON tay (lần chạy sau ghi đè). Script hiện ghi thẳng vào `Grafana\dashboards\` → lần đầu sửa script nào thì giao Hydrogen thêm tham số `-Out` (mặc định giữ đường dẫn cũ) để sinh thử ra scratchpad. 00–03 sửa JSON tay (xem `GRAFANA.md`); `Scripts\CaiSoDoXuong.ps1` chỉ cài view + trang chủ, có khởi động lại dịch vụ Grafana → không chạy khi chưa hỏi anh.
- Anh Sơn hay sắp bố cục trên giao diện Grafana (`allowUiUpdates`) → trước khi sửa, hỏi anh đã có bản sắp tay chưa xuất ra repo không; bản xuất nằm `Grafana\BanXuat\` – phải đưa bố cục đó vào script trước, nếu không sẽ mất.
- Quy trình: chép JSON hiện tại sang scratchpad (bản lưu để khôi phục) → Hydrogen sửa script, sinh JSON vào **scratchpad** → kiểm JSON hợp lệ, `uid` không đổi → chạy từng truy vấn panel bằng `sqlcmd` trên MES (chỉ SELECT) / MES_THU, đo thời gian (panel làm mới 10 s phải < 1 s) → gửi anh mô tả + ảnh panel mẫu, **xin duyệt** → mới ghi vào `Grafana\dashboards\` → sau 60 s chụp `http://localhost:3000/d/<uid>?kiosk` bằng Edge headless (xem không cần đăng nhập) gửi anh. Lỗi → chép lại bản lưu.
- Màu Grafana dùng đúng mã trong `CHUAN_THI_GIAC.md` (Chạy / Dừng / Lỗi / Mất kết nối khớp MES). Mật khẩu Grafana: chỉ placeholder `__MK_GRAFANA__`.

## 7. An toàn
Chỉ thử trên MES_THU 8099; DB `MES` chỉ SELECT. Không OCR thật. Không dừng service khi chưa hỏi. Không `git stash / reset --hard / rebase`. Điểm nghiệp vụ / cách hiển thị chưa rõ → hỏi anh, không đoán. Bài học mới → ghi vào `references/LOI_HAY_GAP.md` ngay.

## 8. Báo cáo
7 mục theo CLAUDE.md; nêu rõ: trang + cỡ đã thử, ảnh đã gửi / anh đã duyệt, đã cập nhật `huongdan.html` / references chưa.

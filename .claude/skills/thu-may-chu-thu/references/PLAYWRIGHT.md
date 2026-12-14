---
name: mes-ui-playwright
description: >-
  Kỹ năng kiểm thử giao diện tự động bằng Playwright cho hệ thống InjectionMES
  (Vanilla JS app.js + CSS thuần, máy chủ thử MES_THU cổng 8099, CongCu\KiemTraGiaoDien.js,
  CongCu\MayChuThu\ChayKiemTra.bat và kịch bản ThuTay.mjs trên 5 cỡ màn hình).
  Kích hoạt khi cần viết, sửa lỗi hoặc mở rộng kịch bản kiểm thử UI, kiểm tra
  responsive 5 cỡ màn hình, xử lý flaky test hoặc xác minh giao diện sau khi sửa
  src\MesWeb\wwwroot\.
---

# InjectionMES — Kiểm thử Giao diện Tự động (Playwright & Responsive)

Skill này tổng hợp thực hành chuẩn về **Playwright E2E / Visual Testing** và tùy biến trực tiếp cho hệ thống kiểm thử giao diện của **InjectionMES** trên máy chủ thử `MES_THU` (cổng `8099`).

> **Nguyên tắc an toàn:**
> - **KHÔNG** chạy kịch bản thao tác ghi (tạo/sửa/xóa) lên máy chủ production đang chạy thật. Luôn chạy trên **`MES_THU` (`bin\ThuWeb`, cổng `8099`)**.
> - Trước khi kiểm tra giao diện mới sửa, đồng bộ bản build sang máy chủ thử:
>   `powershell -NoProfile -File CongCu\MayChuThu\MayChuThu.ps1 DongBo`
> - Tham khảo bản đồ trang & selector hiện có tại `.claude/skills/sua-giao-dien/references/BAN_DO_TRANG.md` và luật UI tại `LUAT_UI.md`.

---

## 1. Công cụ kiểm thử có sẵn trong repo

| Mục đích | Lệnh / Đường dẫn |
| :--- | :--- |
| Kiểm tra tự động các trang liên quan trên `8099` | `CongCu\MayChuThu\ChayKiemTra.bat --trang=<danh-sách-trang>` |
| Kiểm tra layout 5 cỡ màn hình toàn diện | `CongCu\KiemTraGiaoDien.js` |
| Viết/chạy kịch bản tương tác tay tự động (`.mjs`) | Theo mẫu `CongCu\MayChuThu\KichBan\VD_TongQuan.mjs`, chạy qua `CongCu\MayChuThu\ThuTay.mjs` |
| Kiểm tra cú pháp JS trước khi chạy browser | `node --check src\MesWeb\wwwroot\app.js` (và `sw.js`) |

---

## 2. Bộ 5 cỡ màn hình bắt buộc (Responsive Gate)

Mọi thay đổi bố cục/CSS/bảng trên `MesWeb` phải vượt qua đủ **5 cỡ màn hình chuẩn xưởng**:
1. **`1024×768`** — Màn hình vuông / máy tính xưởng cũ.
2. **`1366×650` / `1366×768`** — Laptop phổ biến của kỹ thuật viên / quản lý.
3. **`1920×1080`** — Màn hình Full HD / TV theo dõi xưởng.
4. **`768×1024`** — Máy tính bảng dọc (iPad / tablet xưởng).
5. **`375×812`** — Điện thoại di động.

### Tiêu chí đạt tại mọi cỡ màn hình
- **0 lỗi Console (`pageerror` / `console.error`)** và **0 lỗi mạng HTTP `5xx`** (hoặc `4xx` ngoài ý muốn).
- **Không tràn ngang (`scrollWidth <= clientWidth`)** trên trang chính và modal/dialog.
- **Bảng cuộn đúng chuẩn:** khung flex chứa bảng cuộn phải có `min-height: 0` để thanh cuộn nằm trong bảng, không đẩy vỡ trang hay che nút thao tác dưới cùng.
- **Không chồng lấn chữ / nút bấm bị cắt**, đặc biệt ở thanh lọc (filter bar), thẻ KPI và hộp thoại nhập liệu.
- **Ô nhập số (`numInput`):** kiểm tra nhập số nguyên/thập phân, xóa trắng, giá trị biên không bị NaN hoặc vỡ định dạng.

---

## 3. Quy chuẩn viết kịch bản Playwright (Chống Flaky Test)

1. **Thứ tự ưu tiên Locator (Locator Ladder):**
   - Ưu tiên `getByRole(...)`, `getByLabel(...)`, `getByPlaceholder(...)`, hoặc thuộc tính ổn định (`data-*`, ID rõ nghĩa) thay vì CSS selector phụ thuộc cấu trúc sâu như `div > div:nth-child(3) > button`.
2. **Cấm `waitForTimeout(...)` cứng (sleep mù):**
   - ❌ Tránh: `await page.waitForTimeout(2000);`
   - ✅ Dùng chờ theo điều kiện thật (Web-first Assertions & Network):
     - Chờ API hoàn tất: `await Promise.all([page.waitForResponse(r => r.url().includes('/api/...') && r.status() === 200), btn.click()]);`
     - Chờ phần tử hiển thị/cập nhật: `await expect(locator).toBeVisible();` hoặc `await locator.waitFor({ state: 'visible' });`
3. **Bắt trọn lỗi ẩn trên mỗi kịch bản:**
   - Luôn gắn listener `page.on('pageerror', ...)` và `page.on('response', r => { if (r.status() >= 500) ... })` để kịch bản fail ngay nếu backend hoặc JS có lỗi ngầm.
4. **Dọn sạch trạng thái thử & Cache:**
   - Nếu sửa `app.js` / `style.css` / `sw.js`, đảm bảo tải mới (tránh Service Worker cache bản cũ làm sai kết quả test).
   - Khi kịch bản thất bại, tự động lưu **ảnh chụp màn hình (`screenshot`)** đúng thời điểm lỗi để chẩn đoán nhanh.

---

## 4. Quy trình chẩn đoán khi test UI thất bại

1. **Phân biệt lỗi thật vs lỗi kịch bản:**
   - Xem ảnh chụp màn hình + log `pageerror` + response HTTP từ `ThuWeb`.
   - Nếu HTTP `401/403` → kiểm tra phiên đăng nhập test hoặc phân quyền `Access.Pages` / `Access.RouteMap`.
   - Nếu HTTP `400` trên `POST/PUT/DELETE` → kiểm tra header CSRF `X-MES: 1` hoặc query UTF-8 qua `Ctx.Q()`.
2. **Sửa đúng gốc rồi chạy lại toàn bộ 5 cỡ màn hình**, không hạ tiêu chí kiểm thử hoặc bỏ qua lỗi nhỏ.

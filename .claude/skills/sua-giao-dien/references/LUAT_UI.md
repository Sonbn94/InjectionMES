# Luật giao diện InjectionMES (dán nguyên khối "Luật bắt buộc" vào đặc tả giao Hydrogen)

## Luật bắt buộc
1. Vanilla JS trong `src/MesWeb/wwwroot/app.js` (`'use strict'`), CSS thuần trong `app.css`. Không thư viện mới, không framework.
2. Tạo DOM bằng `h(tag, attrs, kids)` / `textContent`. CẤM `innerHTML` với dữ liệu từ API / người dùng (chống XSS).
3. Ô nhập số dùng `numInput(kind, attrs)`. CẤM `<input type="number">`.
4. KHÔNG đặt chữ hướng dẫn / chú thích giải thích trên màn hình (hướng dẫn để trong `huongdan.html`).
5. Khung flex chứa bảng cuộn phải có `min-height: 0` (nếu không bảng đẩy tràn trang).
6. Không cuộn ngang ở 375 px; bảng rộng thì cuộn trong khung bảng, không cuộn cả trang.
7. Nhãn (label, tiêu đề cột, chip) không xuống dòng ở 1366 / 1280; ở 375 được rút gọn chứ không vỡ.
8. Chiều cao thẻ / ô KPI không đổi khi dữ liệu dài hơn (dùng `white-space: nowrap; overflow: hidden; text-overflow: ellipsis` hoặc co chữ).
9. Màu chỉ dùng biến `var(--…)` trong `:root` của `app.css` (xem `CHUAN_THI_GIAC.md`). Không thêm mã màu `#xxxxxx` mới vào CSS / JS. Chưa có biến phù hợp → hỏi Claude, không tự đặt.
10. Không đổi hàm dùng chung (`h`, `numInput`, `grid`, `btn`, `toast`, chip ngày, modal…) trừ khi đặc tả cho phép và đã liệt kê mọi trang dùng nó.
11. API mới: đọc query bằng `Ctx.Q()`, method ≠ GET gửi header `X-MES: 1`, SQL tham số hóa, thêm `Access.Pages` + `Access.RouteMap`.
12. Đổi nhãn / bố cục người dùng thấy → cập nhật `huongdan.html` cùng lượt.

## Chuẩn nút cho công nhân (anh Sơn chốt 02/12/2026)
- Nút / chip / ô bấm trên màn hình công nhân dùng (tablet máy, điện thoại): **cao tối thiểu 44 px**, vùng bấm ≥ 44 × 44 px, cách nhau ≥ 8 px.
- Chữ tối thiểu **16 px** (ô nhập trên điện thoại ≥ 16 px để iOS không tự phóng to).
- Nút chính của luồng (Lưu, Xác nhận, Thay khuôn…) to và rõ nhất màn hình; nút nguy hiểm (Xóa, Hủy) màu `--alarm`, tách xa nút chính.
- Màn hình quản lý trên máy tính (1366 / 1280) được phép gọn hơn nhưng nút vẫn ≥ 32 px.

## Cỡ màn hình phải thử
1366×768 (PC văn phòng), 1280×768 (PC cũ / tablet ngang), 375×812 (điện thoại), 375×420 (điện thoại khi bật bàn phím – chỉ màn có ô nhập).

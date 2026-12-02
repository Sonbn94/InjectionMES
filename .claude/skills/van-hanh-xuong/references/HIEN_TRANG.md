# Hiện trạng dùng MES (đo từ DB, không tên người)

Đo bằng `sqlcmd -S localhost,14330 -E -C -d MES -W -s"|" -i CongCu\VanHanh\DoHienTrang.sql`. Lần đo mới → THÊM cột ngày, giữ cột cũ để so xu hướng. Nhận định có "(cần anh Sơn xác nhận)" là suy luận từ số liệu.

## 1. Số liệu
| Chỉ số | 02/12/2026 (7 ngày) | 02/12/2026 (30 ngày) |
|---|---|---|
| Tài khoản: Admin / Engineer / Viewer / Supervisor | 1 / 17 / 3 / **0** | – |
| Tài khoản đăng nhập trong 7 ngày | 19 / 21 (Engineer 15/17) | 19 / 21 |
| Máy có dữ liệu 24 h / có shot 24 h | 37 / 27 (của 37) | – |
| Sự kiện dừng / tỷ lệ đã gán lý do (theo sự kiện) | 9.663 / **88,8 %** | 15.373 / 71,6 % |
| Phút dừng đã gán lý do | **97,3 %** | 93,7 % |
| Check sheet: số phiếu / tỷ lệ ô đã điền / số cột đã xác nhận | 17 / 96,6 % / **0** | 17 / 96,6 % / 0 |
| Thay khuôn ghi nhận (lắp / tháo) | 37 (35 / 2) | 55 (51 / 4) |
| Lần nhập số shot khuôn (kiểm tra định kỳ) / đang chờ nhập | 149 (100) / 2 | 178 (117) / 2 |
| Bản ghi hàng NG (`#rejects`) | **0** | **0** |
| Báo lỗi / góp ý trên web | 0 | 0 |
| Dòng KHSX ca / số ngày có KH | 289 / 10 | 786 / 30 |

Thao tác ghi 7 ngày theo Role: Admin – thay khuôn 18, ghi shot 28, xác nhận shot 22, điều kiện đúc tay 31, check sheet 18 ô; Engineer – lý do dừng 47, thay khuôn 20, ghi shot 93, xác nhận shot 32, check sheet 2 ô; hệ thống tự ghi shot 29.

## 2. Nhận định (02/12/2026)
1. **Lý do dừng dùng tốt**: 97 % thời gian dừng đã có lý do trong 7 ngày (tăng từ 94 % / 30 ngày) – phần lớn do tự gán; chỉ 47 lần gán tay. Gán tay do kỹ thuật nhập tại máy (xác nhận 02/12).
2. **Shot khuôn và thay khuôn đang chạy thật**: 149 lần nhập shot / 7 ngày, chủ yếu do tài khoản Engineer; chỉ 2 khuôn chờ nhập.
3. **Hàng NG chưa dùng**: 0 bản ghi trong 30 ngày → **đã xác nhận 02/12: NG ghi giấy tại máy**.
4. **Check sheet trên MES đang thử** (xác nhận 02/12: chính thức vẫn ghi giấy): 17 phiếu, chưa cột nào xác nhận.
5. **Không dùng Role Supervisor**: đã xác nhận 02/12 – kỹ thuật chia 3 loại (đúc / khuôn / nhựa), ai cũng được nhập liệu → giữ Engineer có chủ đích.
6. **Thao tác của Admin là thử nghiệm / đào tạo** (xác nhận 02/12) → khi đo mức dùng thật, chỉ tính Engineer / Viewer / hệ thống; check sheet thật hiện gần như chưa dùng (Engineer 2 ô / 7 ngày).
7. **Báo lỗi trên web không ai dùng** trong 30 ngày.
8. 10 / 37 máy không có shot 24 h (có thể không có kế hoạch / đang dừng) – đối chiếu KHSX.

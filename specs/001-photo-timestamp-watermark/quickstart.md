# Kiểm thử nhanh: đóng dấu ngày giờ lên ảnh

Làm trên web thử `MES_THU` (cổng 8099), không đụng dữ liệu thật.

1. Đăng nhập tài khoản thử, ghi "Đọc kiểm tra" một khuôn đang lắp trên máy, chụp ảnh bộ đếm → mở ảnh trong danh sách: góc dưới trái có `dd/MM/yyyy HH:mm:ss · Họ tên · Máy … · Khuôn …`.
2. Chỉnh đồng hồ điện thoại lệch 1 giờ, lặp lại → giờ trên ảnh vẫn là giờ máy chủ.
3. Khuôn chưa lắp máy nào → dấu không có cụm "Máy".
4. Thay khuôn (tháo + lắp) → cả hai ảnh có dấu.
5. Ảnh sáng chói, ảnh tối, ảnh dọc, ảnh nhỏ → dấu vẫn đọc rõ, không che dãy số.
6. Gửi ảnh không phải JPEG / ảnh >4 MB → báo lỗi như cũ, không có file mới.
7. Kiểm file `_so.jpg` (ảnh vùng số): không có dấu, vẫn được lưu.
8. Ảnh cũ trong `PhotoDir` không đổi (so ngày sửa file).
9. Rà giao diện 5 cỡ bằng `CongCu\KiemTraGiaoDien.js`; thử thật trên 1 điện thoại Android và 1 iPhone.

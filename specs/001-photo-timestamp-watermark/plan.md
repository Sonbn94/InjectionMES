# Kế hoạch thực hiện: Đóng dấu ngày giờ lên ảnh làm bằng chứng

**Nhánh**: `001-photo-timestamp-watermark` | **Ngày**: 2026-11-23 | **Đặc tả**: [spec.md](spec.md)
**Trạng thái**: Bản nháp – chờ anh Sơn duyệt (chưa viết code)

## Tóm tắt

Khi máy chủ nhận ảnh bộ đếm shot, in một dòng chữ (ngày giờ · họ tên · máy · khuôn) vào góc dưới trái ảnh rồi mới lưu. Làm ở **một chỗ duy nhất**: hàm `SavePhoto` trong `src\MesWeb\MoldShot.cs`, nơi mọi ảnh hiện đều đi qua (3 nơi gọi: tháo khuôn, lắp khuôn, đọc kiểm tra/bảo dưỡng). Không đổi cấu trúc DB, không đổi giao diện, không đổi cách điện thoại gửi ảnh.

## Bối cảnh kỹ thuật

- **Ngôn ngữ / nền tảng**: C# .NET Framework 4.7, MesWeb (HttpListener). Thêm tham chiếu `System.Drawing` (có sẵn trong .NET Framework, không cài thêm gì).
- **Lưu trữ**: ảnh JPEG trong `PhotoDir` (E:\MES_AnhBoDem); DB chỉ lưu tên file – giữ nguyên.
- **Kiểm thử**: DB `MES_THU` + web thử cổng 8099 (nguyên tắc III); không có bộ test tự động, kiểm bằng ảnh mẫu và xem mắt.
- **Hiệu năng**: ảnh đã thu nhỏ trên điện thoại (cạnh dài 1600 px, <4 MB); giải mã + vẽ + mã hóa lại < 0,3 s.
- **Ràng buộc**: không đổi cách điện thoại chụp/gửi; ảnh vùng số `_so.jpg` đi đường riêng (`ReadOcr`), không đụng tới.

## Đối chiếu nguyên tắc nền (v1.0.0)

| Nguyên tắc | Kết quả |
|---|---|
| I. Hiểu đúng trước khi làm | Đạt: đã đọc `SavePhoto`, `PlanChange`, `AddReading`, `ReadOcr`; sửa nhỏ nhất tại một hàm |
| II. Hỏi trước việc rủi ro | Đạt: không đổi DB, không xóa/ghi đè ảnh cũ; cài lên server chỉ sau khi anh đồng ý |
| III. Thử trên bản sao | Sẽ làm: thử trên `MES_THU` + web 8099 |
| IV. Không báo xong khi chưa kiểm | Sẽ báo cáo 7 mục, nói rõ phần chưa thử trên điện thoại thật |
| V. Giao diện | Không đổi giao diện, không thêm chữ giải thích; vẫn chạy rà 5 cỡ để chắc không hỏng gì |
| VI. Tài liệu | Cập nhật hướng dẫn + ảnh + PDF + `TINH_NANG.md` + lịch sử + `TIEP_TUC.md` |
| VII. Bảo mật | Giờ lấy từ máy chủ (không tin giờ điện thoại); họ tên lấy từ phiên đăng nhập, không từ dữ liệu gửi lên; tên máy/khuôn lấy từ DB |
| VIII. Đơn giản | Một hàm mới nhỏ, không thư viện ngoài, không bảng mới |

Không có vi phạm cần ngoại lệ.

## Thiết kế

### Luồng xử lý (trong `SavePhoto`)
1. Giải mã base64, kiểm JPEG, kiểm kích thước (như hiện tại).
2. **Mới**: `PhotoStamp.Apply(jpegBytes, text)` → vẽ dòng dấu vào ảnh, mã hóa lại JPEG chất lượng 90.
3. Ghi file như cũ. Nếu bước 2 lỗi → ghi nhật ký và **lưu ảnh gốc** (anh Sơn quyết định 23/11/2026), không chặn người dùng (FR-009).

### Nội dung dấu (FR-002..FR-004)
`dd/MM/yyyy HH:mm:ss · <Họ tên> · Máy <mã máy> · Khuôn <mã khuôn>`
- Giờ = `DateTime.Now` của máy chủ **lúc nhận ảnh** (không dùng `t` là giờ đọc người dùng chọn, vì có thể là giờ quá khứ).
- Họ tên = `c.Session.FullName` (nếu trống thì dùng `UserName`).
- Máy: lấy từ máy đang lắp khuôn (đọc kiểm tra) hoặc máy đang thay khuôn; khuôn: tên/mã khuôn theo cách hiển thị hiện có. Trường nào không có thì **bỏ cả cụm**, không in "Máy" trống.
- Cần đổi chữ ký `SavePhoto(...)` để nhận thêm ngữ cảnh dấu (họ tên, máy, khuôn); 3 nơi gọi đều có sẵn các thông tin này.

### Vẽ dấu (FR-005, FR-006)
- Góc dưới trái, 1 dòng; cỡ chữ ≈ 2,2% cạnh ngắn ảnh (tối thiểu 12 px); chữ trắng, viền đen dày ~1/8 cỡ chữ (đọc rõ trên nền sáng/tối); phông Arial (hỗ trợ tiếng Việt, có sẵn trên Windows).
- Dòng quá dài so với bề ngang ảnh → thu nhỏ chữ cho vừa, nếu còn quá nhỏ (<10 px) thì xuống 2 dòng.
- Vẽ trực tiếp vào điểm ảnh (GDI+), nên tải xuống/in/gửi khách vẫn còn dấu.
- Mã hóa lại JPEG chất lượng 90: ảnh lớn hơn khoảng 0–15%, chấp nhận được; vẫn ≤ 4 MB vì kiểm kích thước trước khi vẽ.

### Không đóng dấu / không đổi (FR-008, FR-008b, FR-011)
- `ReadOcr` ghi `_so.jpg` từ dữ liệu điện thoại gửi riêng → không đi qua `SavePhoto`, không đóng dấu, vẫn giữ vĩnh viễn.
- Phân tích QR/số chạy trên điện thoại trên ảnh chưa dấu → không ảnh hưởng.
- Ảnh cũ trong `PhotoDir` không bị đụng.
- Không giữ bản gốc toàn khung (đã chốt).

### Chống đóng dấu chồng (FR-010)
Máy chủ không có chỗ nào nhận lại ảnh đã lưu để lưu mới; mỗi ảnh vào hệ thống đúng một lần qua `SavePhoto` nên chỉ đóng dấu một lần. Ghi chú trong mã để người làm tính năng sau không gọi hai lần.

### Ảnh sau này (FR-007)
Quy ước: mọi chức năng tải ảnh mới PHẢI lưu bằng `SavePhoto` (hoặc hàm dấu dùng chung) – ghi vào `TINH_NANG.md` phần "Quy tắc" và vào nguyên tắc dự án khi anh đồng ý.

## Rủi ro và cách xử lý

| Rủi ro | Cách xử lý |
|---|---|
| Dấu che dãy số trên màn bộ đếm | Dấu nhỏ, góc dưới; thử bộ ảnh mẫu thật, xem mắt |
| GDI+ lỗi trên dịch vụ Windows (thiếu phông, quyền) | Thử trên web thử chạy `/console` và chạy như dịch vụ; lỗi → ghi nhật ký, lưu ảnh gốc |
| Ảnh có EXIF xoay | Ảnh gửi lên đã vẽ lại qua canvas trên điện thoại (không còn EXIF); vẫn kiểm bằng ảnh mẫu |
| Tăng dung lượng đĩa E: | Ước tính tăng nhỏ; kiểm dung lượng sau 1 tuần |

## Các việc dự kiến (chi tiết sẽ ở `tasks.md`)

1. Thêm tham chiếu `System.Drawing` và lớp `PhotoStamp` (một file nhỏ).
2. Sửa `SavePhoto` + 3 nơi gọi để truyền họ tên/máy/khuôn.
3. Build, thử trên `MES_THU`: ảnh mẫu (sáng, tối, dọc, ngang, nhỏ), thiếu máy/khuôn, ảnh hỏng, ảnh quá lớn.
4. Chạy rà giao diện 5 cỡ (xác nhận không hỏng).
5. Cập nhật hướng dẫn + ảnh + PDF, `TINH_NANG.md`, lịch sử, `TIEP_TUC.md`.
6. Đóng gói `CapNhat\2026-11-23a_dau_ngay_gio_anh` (chỉ có `MesWeb.exe`, không có SQL), commit + push.
7. Hỏi anh Sơn đồng ý rồi mới cài lên server và kiểm tra sau cài.

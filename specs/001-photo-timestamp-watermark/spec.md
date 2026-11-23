# Đặc tả tính năng: Đóng dấu ngày giờ lên ảnh làm bằng chứng

**Nhánh tính năng**: `001-photo-timestamp-watermark` (thư mục đặc tả; chưa tạo nhánh git riêng)
**Ngày tạo**: 2026-11-23
**Trạng thái**: Đã chốt – đã có kế hoạch, chờ duyệt
**Yêu cầu gốc**: "Các ảnh tải lên chụp shot hoặc các ảnh sau này upload lên đều thêm ngày giờ kiểu time mark để làm bằng chứng"

## Kịch bản người dùng và kiểm thử *(bắt buộc)*

### Câu chuyện 1 – Ảnh bộ đếm shot có dấu ngày giờ (Ưu tiên: P1)

Kỹ thuật viên chụp ảnh bộ đếm shot khi đọc kiểm tra, bảo dưỡng, thay khuôn (tháo ra / lắp vào). Ảnh lưu trong hệ thống phải có dòng ngày giờ in thẳng lên ảnh, giống kiểu "time mark" của camera hành trình, để khi xem lại hoặc gửi khách hàng thì ảnh tự chứng minh được thời điểm chụp.

**Lý do ưu tiên**: Đây là loại ảnh duy nhất đang được tải lên và là bằng chứng số shot với khách hàng.

**Kiểm thử độc lập**: Ghi một lần đọc bộ đếm kèm ảnh trên điện thoại, mở lại ảnh trong danh sách: thấy ngày giờ in trên ảnh, khớp thời điểm ghi.

**Kịch bản nghiệm thu**:

1. **Cho** kỹ thuật viên đang ghi đọc kiểm tra bộ đếm, **Khi** chụp và lưu, **Thì** ảnh xem lại có dòng ngày giờ (ngày/tháng/năm giờ:phút:giây) đọc rõ ở một góc ảnh.
2. **Cho** thay khuôn có ảnh khuôn tháo ra và khuôn lắp vào, **Khi** lưu, **Thì** cả hai ảnh đều có dấu ngày giờ.
3. **Cho** điện thoại bị chỉnh sai đồng hồ, **Khi** chụp và lưu, **Thì** dấu trên ảnh vẫn là giờ chuẩn của máy chủ MES, không phải giờ điện thoại.

---

### Câu chuyện 2 – Mọi ảnh tải lên sau này đều tự có dấu (Ưu tiên: P1)

Về sau hệ thống có thêm loại ảnh khác (ví dụ ảnh sự cố, ảnh khuôn, ảnh kiểm tra). Người làm tính năng mới không phải nhớ đóng dấu: mọi ảnh vào hệ thống đều có dấu theo cùng một quy tắc.

**Lý do ưu tiên**: Yêu cầu nêu rõ "các ảnh sau này upload lên", nên quy tắc phải áp dụng chung, không rời rạc theo từng màn hình.

**Kiểm thử độc lập**: Thêm thử một chỗ tải ảnh bất kỳ, ảnh lưu ra tự có dấu mà không cần viết thêm xử lý đóng dấu riêng.

**Kịch bản nghiệm thu**:

1. **Cho** một chức năng tải ảnh mới dùng đường lưu ảnh chung, **Khi** tải ảnh, **Thì** ảnh lưu có dấu ngày giờ như ảnh bộ đếm.

---

### Câu chuyện 3 – Dấu không che số đếm và không làm hỏng nhận dạng (Ưu tiên: P2)

Hệ thống tự nhận QR, tự cắt vùng màn số để học nhận dạng số. Dấu ngày giờ không được làm sai các việc này và không được che dãy số trên bộ đếm.

**Lý do ưu tiên**: Nếu dấu che số đếm thì ảnh mất giá trị làm bằng chứng.

**Kiểm thử độc lập**: Chụp ảnh bộ đếm, kiểm tra tự nhận QR và ảnh cắt vùng số vẫn đúng như trước; ảnh lưu có dấu mà dãy số vẫn đọc được.

**Kịch bản nghiệm thu**:

1. **Cho** ảnh bộ đếm có tem QR, **Khi** lưu, **Thì** ảnh vùng số (cắt riêng để học) không có dấu và nhận dạng QR hoạt động như trước.
2. **Cho** ảnh có nền sáng hoặc tối, **Khi** xem ảnh lưu, **Thì** dòng dấu vẫn đọc rõ (chữ có viền hoặc nền mờ).

---

### Trường hợp biên

- Ảnh quá nhỏ hoặc dọc/ngang khác nhau: cỡ chữ dấu tự co theo kích thước ảnh, vẫn đọc rõ.
- Ảnh gửi lên không phải JPEG hoặc hỏng: giữ nguyên cách báo lỗi hiện tại, không lưu.
- Đóng dấu thất bại: ảnh gốc vẫn được lưu, lỗi ghi vào nhật ký (FR-009).
- Ảnh đã có dấu rồi (tải lại, chụp lại): không in chồng hai lớp dấu.
- Ảnh cũ đã lưu trước khi có tính năng: giữ nguyên (FR-011).
- Dọn ảnh sau 3 năm: không bị ảnh hưởng.

## Yêu cầu *(bắt buộc)*

### Yêu cầu chức năng

- **FR-001**: Mọi ảnh được tải lên hệ thống sau khi tính năng có hiệu lực PHẢI được in dòng ngày giờ lên ảnh trước khi lưu.
- **FR-002**: Ngày giờ in lên ảnh PHẢI lấy từ đồng hồ máy chủ MES tại thời điểm hệ thống nhận ảnh, không lấy từ đồng hồ điện thoại hoặc dữ liệu do người dùng gửi.
- **FR-003**: Dấu PHẢI gồm ngày, tháng, năm, giờ, phút, giây theo giờ địa phương của xưởng, định dạng cố định, ví dụ `23/11/2026 14:35:07`.
- **FR-004**: Ngoài ngày giờ, dấu PHẢI kèm người tải ảnh lên (họ tên đầy đủ), mã máy và mã khuôn (nếu có). Thông tin nào không có (ví dụ ảnh chỉ gắn khuôn, không gắn máy) thì bỏ hẳn trường đó, không in ô trống hay chữ "N/A". Ví dụ: `23/11/2026 14:35:07 · Nguyễn Văn A · Máy M12 · Khuôn K184`.
- **FR-005**: Dấu PHẢI đọc rõ trên ảnh sáng và tối, đặt ở góc ảnh để không che vùng màn số bộ đếm, cỡ chữ tỉ lệ theo kích thước ảnh.
- **FR-006**: Dấu PHẢI nằm trong chính ảnh lưu (không phải lớp hiển thị riêng), để tải xuống, in hoặc gửi khách hàng vẫn còn dấu.
- **FR-007**: Quy tắc đóng dấu PHẢI áp dụng tại một nơi duy nhất mà mọi đường tải ảnh đều đi qua, kể cả chức năng tải ảnh thêm về sau.
- **FR-008**: Ảnh vùng số cắt riêng và dữ liệu phục vụ nhận dạng số (OCR) / huấn luyện AI PHẢI vẫn được lưu đầy đủ như hiện tại (giữ vĩnh viễn, không bị dọn sau 3 năm) và KHÔNG bị đóng dấu, để dữ liệu huấn luyện sạch.
- **FR-008b**: Việc tự nhận QR và nhận dạng số trên ảnh vừa chụp PHẢI chạy trên ảnh chưa đóng dấu; dấu chỉ được in ở bước lưu ảnh bằng chứng.
- **FR-009**: Khi đóng dấu không thành công, hệ thống PHẢI vẫn lưu ảnh gốc (không dấu) để không mất ảnh của người dùng, đồng thời ghi lỗi vào nhật ký để quản trị biết. (Anh Sơn quyết định 23/11/2026, thay cho "từ chối lưu".)
- **FR-010**: Hệ thống KHÔNG được in chồng dấu lên ảnh đã có dấu.
- **FR-011**: Ảnh đã lưu trước khi tính năng có hiệu lực PHẢI giữ nguyên, không bị sửa hay đóng dấu bổ sung.
- **FR-012**: Hướng dẫn sử dụng (HTML, PDF), `TINH_NANG.md`, `LICH_SU_CAP_NHAT.md` và `TIEP_TUC.md` PHẢI được cập nhật cùng gói; giao diện không thêm dòng chữ giải thích.

### Thực thể chính

- **Ảnh bộ đếm**: ảnh JPEG gắn với một lần đọc/thay khuôn; có thời điểm nhận ảnh (cũng là ngày giờ in trên ảnh).
- **Dấu thời gian**: dòng chữ ngày giờ (và thông tin kèm theo nếu anh chọn) được in vào điểm ảnh của ảnh lưu.

## Tiêu chí thành công *(bắt buộc)*

### Kết quả đo được

- **SC-001**: 100% ảnh mới lưu trong hệ thống có dấu ngày giờ đọc rõ khi mở ở kích thước gốc.
- **SC-002**: Chênh lệch giữa ngày giờ in trên ảnh và thời điểm ghi trong bản ghi không quá 5 giây.
- **SC-003**: Người dùng không thêm thao tác nào: số bước chụp và lưu ảnh giữ nguyên như hiện tại.
- **SC-004**: Thời gian lưu một lần đọc bộ đếm kèm ảnh không chậm đi quá 1 giây so với hiện tại.
- **SC-005**: Nhận QR tự động và ảnh cắt vùng số cho kết quả như trước khi có tính năng, trên bộ ảnh kiểm thử mẫu.
- **SC-006**: Ở ảnh kiểm thử mẫu, 100% dãy số trên màn bộ đếm vẫn đọc được bằng mắt sau khi đóng dấu.

## Giả định

- Chỉ hiện có ảnh bộ đếm shot (đọc kiểm tra, bảo dưỡng, thay khuôn); mọi ảnh này đi qua một đường lưu ảnh chung ở máy chủ.
- Máy chủ MES có đồng hồ chính xác (đồng bộ giờ Windows); giờ tính theo múi giờ của máy chủ.
- Anh Sơn đã chọn: ảnh cũ giữ nguyên, không sửa (phù hợp nguyên tắc II).
- Anh Sơn đã chọn nội dung dấu: ngày giờ + người tải lên + mã máy + mã khuôn; trường nào không có thì bỏ.
- Ảnh bằng chứng chỉ lưu bản đã đóng dấu; riêng ảnh vùng số phục vụ OCR/huấn luyện AI vẫn lưu riêng không dấu như hiện nay (anh Sơn yêu cầu giữ). Anh Sơn đã xác nhận: không cần lưu bản gốc toàn khung không dấu.
- Anh Sơn đã chọn: dấu 1 dòng ở góc dưới trái, chữ trắng viền đen, tự co theo cỡ ảnh; tên người hiển thị là họ tên đầy đủ; chỉ lưu bản có dấu, không giữ bản gốc.
- Tuân theo nguyên tắc nền v1.0.0: thử trên `MES_THU`, rà giao diện 5 cỡ nếu có đổi UI, cài lên server sau khi anh Sơn đồng ý.

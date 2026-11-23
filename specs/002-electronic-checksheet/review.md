# Rà soát lần cuối (kiểu /speckit-analyze) – 23/11/2026

Đối chiếu `spec.md` ↔ `plan.md` ↔ `data-model.md` ↔ mã hiện có (`Notify.cs`, `Sql.cs`, `Access.cs`, `MoldShot.cs`, `app.js`). Tìm thấy 9 vấn đề; điều chỉnh dưới đây **có hiệu lực hơn** nội dung cũ trong plan / data-model.

| # | Mức | Vấn đề | Điều chỉnh |
|---|---|---|---|
| 1 | Cao | Plan để ảnh gửi chung trong lệnh "lưu cột": 10 ảnh × ~0,5–4 MB = một yêu cầu vài chục MB, dễ lỗi trên mạng yếu / vượt giới hạn | **Tải ảnh riêng từng cái** (`POST /api/checksheet/photo` ngay khi chụp): máy chủ đóng dấu + lưu, trả về `photoId` ở trạng thái "chờ"; lệnh "lưu cột" chỉ gửi danh sách `photoId`. Ảnh chờ không được gắn sau 24 giờ thì tự dọn. `CsPhoto` có thêm SheetId, SlotKey, ItemKey, UploadedBy, `ResultId` null khi chờ |
| 2 | Cao | `Sql.Exec` mỗi lệnh một kết nối, **không có giao dịch** nên "lưu cả cột hoặc không" chưa đảm bảo | Gộp ghi cột thành **một lô SQL** `SET XACT_ABORT ON; BEGIN TRAN … COMMIT` với tham số, chạy bằng một lần `Sql.Exec` |
| 3 | Cao | Cột sau nửa đêm (1h, 3h, 5h) thuộc ngày làm việc hôm trước nhưng giờ hạn rơi vào hôm sau; plan chưa có chỗ khai báo | Cột có thêm `nextDay` (true = hạn rơi vào ngày dương lịch kế tiếp). Hạn = `WorkDate (+1 ngày nếu nextDay) + due`. Hạn bù = hết ngày làm việc kế tiếp (24:00 của ngày sau) |
| 4 | Trung bình | Chưa nói **khi nào được điền một cột** (điền trước giờ?) và cột mặc định là cột nào | Cột `openBeforeMin` (mặc định 120): được điền từ (hạn − 120 phút). Cột mặc định khi mở = cột **chưa điền gần hạn nhất** trong cửa sổ cho phép; có thể chọn cột khác của ngày |
| 5 | Trung bình | Thông báo `CHECK_NG` chưa có quy tắc "hết sự cố" (hệ thống Thông báo tự đóng khi dò không còn thấy) | `CHECK_NG` tồn tại cho tới khi **cột được xác nhận** hoặc quá 24 giờ kể từ lúc điền; `CHECK_LATE` tồn tại tới khi cột được điền (hoặc đánh dấu Không áp dụng) |
| 6 | Trung bình | Vai trò điền thấp nhất: Viewer không ghi được theo `Access` (ghi cần ≥ Tổ trưởng) | Ô chọn vai trò điền / xác nhận chỉ cho Tổ trưởng / Kỹ thuật / Quản trị; kiểm tra ở máy chủ |
| 7 | Trung bình | Đổi loại đối tượng (máy → khuôn) của mẫu đã có phiếu sẽ làm hỏng phiếu cũ | Khóa `TargetKind` khi mẫu đã có phiếu; muốn đổi thì sao chép sang mẫu mới |
| 8 | Thấp | JSON mẫu không giới hạn kích thước | Giới hạn: ≤ 12 cột, ≤ 120 hạng mục, ≤ 12 ký hiệu mỗi hạng mục, chuỗi ≤ 300 ký tự, JSON ≤ 100 KB; kiểm tra ở máy chủ, mã hạng mục / cột chỉ chữ-số-gạch |
| 9 | Thấp | Cùng lúc nhiều người mở một phiếu: ai đến sau ghi đè nhưng người xem cũ không biết | Lệnh lưu gửi kèm "giờ ô được sửa lần cuối"; ô đã bị người khác sửa trong lúc đang mở → máy chủ báo xung đột, hiện giá trị mới để chọn |

## Kết luận

- Đặc tả khớp với yêu cầu của anh (mẫu tùy chỉnh giống Thông báo, hạng mục nào cần ảnh) và 7 quyết định đã chốt; không phát hiện mâu thuẫn giữa các FR.
- Cần thêm vào `spec.md`: FR-025 (ảnh tải riêng, lưu cột nguyên tử), FR-026 (cửa sổ điền trước hạn, cột mặc định).
- Kế hoạch giữ nguyên 6 giai đoạn A–F; điều chỉnh 1–9 đưa vào giai đoạn A (SQL / API) và C (giao diện điền).
- Chưa kiểm chứng bằng chạy thử; sẽ kiểm trong quá trình thực hiện trên `MES_THU`.

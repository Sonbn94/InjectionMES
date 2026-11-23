# Kế hoạch thực hiện: Check sheet điện tử (mẫu tùy chỉnh)

**Thư mục**: `002-electronic-checksheet` | **Ngày**: 2026-11-23 | **Đặc tả**: [spec.md](spec.md)
**Trạng thái**: Đã rà soát (xem review.md) – anh Sơn duyệt thực hiện

## Tóm tắt

Thêm 2 trang: **Check sheet** (điền + bảng tháng + xác nhận, mọi người dùng theo phân quyền) và **Quản trị → Check sheet** (dựng mẫu, giống trang Thông báo). Mẫu lưu dạng **phiên bản bất biến** (JSON) nên sửa giữa tháng không làm đổi phiếu cũ; kết quả lưu theo ô (hạng mục × cột) trong bảng riêng. Ảnh dùng chung đường lưu + đóng dấu ngày giờ của đặc tả 001. Thông báo thêm 2 loại vào hệ thống Thông báo hiện có (`CHECK_NG`, `CHECK_LATE`). DB đang giai đoạn cài đặt nên thêm bảng mới `28_CheckSheet.sql` thoải mái.

## Bối cảnh kỹ thuật

- C# .NET Framework 4.7 (MesWeb) + `app.js` / `app.css` thuần; SQL Server `SQLEXPRESS01`, DB `MES`; quyền theo `Access.cs`; thông báo theo `Notify.cs`.
- Tái sử dụng: `MoldShotApi.SavePhoto` (đặc tả 001) → tách thành hàm lưu ảnh dùng chung; `camera()` / `photoPicker` trên giao diện; `numInput('num')` cho số thập phân; QR chọn máy / khuôn; `dialog()`.
- Kiểm thử: `MES_THU` + web thử 8099; rà giao diện 5 cỡ bằng `KiemTraGiaoDien.js`; thử trên điện thoại thật sau cài.

## Đối chiếu nguyên tắc nền (v1.0.0)

| Nguyên tắc | Kết quả |
|---|---|
| I. Hiểu đúng trước | Đạt: đã đọc file mẫu 23 trang tính, `Notify.cs`, `Access.cs`, `MoldShot.cs`, `numInput` |
| II. Hỏi trước việc rủi ro | Thêm bảng mới (anh đã cho phép đổi DB); chỉ cài server sau khi anh đồng ý; không đụng bảng đang chạy |
| III. Thử trên bản sao | Thử trên `MES_THU` |
| IV. Không báo xong khi chưa kiểm | Báo cáo 7 mục theo từng giai đoạn |
| V. Giao diện | Không chữ giải thích; `numInput`; `min-height:0` cho khung bảng; rà 5 cỡ |
| VI. Tài liệu | Hướng dẫn mới (mục Check sheet) + chụp ảnh + PDF + `TINH_NANG.md` + lịch sử + `TIEP_TUC.md` |
| VII. Bảo mật | Kiểm quyền ở backend theo vai trò của từng mẫu; tham số hóa SQL; ảnh ngoài DB; JSON mẫu được kiểm tra giới hạn kích thước / kiểu trước khi lưu |
| VIII. Đơn giản | Không thư viện mới; mẫu là JSON + vài bảng; thông báo dùng lại hệ thống sẵn có |

Không có vi phạm cần ngoại lệ.

## Thiết kế

### Dữ liệu (chi tiết ở [data-model.md](data-model.md))
Bảng: `CsTemplate` (loại), `CsTemplateVer` (phiên bản bất biến, JSON cột + hạng mục), `CsSheet` (phiếu = mẫu × đối tượng × ngày làm việc, gắn phiên bản), `CsSlot` (cột: người điền, giờ, bù, không áp dụng, người xác nhận, khóa), `CsResult` (ô), `CsPhoto`, `CsHistory` (lịch sử sửa / mở khóa).

### Phiên bản mẫu (FR-011)
Sửa mẫu = tạo `CsTemplateVer` mới; phiếu tạo **sau** đó dùng bản mới, phiếu cũ giữ `VerId` cũ. Hạng mục có `key` cố định xuyên các phiên bản để bảng tháng gộp đúng cột; hạng mục bị bỏ hiện mờ ở ngày cũ.

### Ngày làm việc, ca, hạn (FR-021)
Cột khai báo: nhãn, ca (từ `Shift`), giờ hạn, thời gian cho phép (mặc định 60 phút). Ngày làm việc của ca đêm = ngày bắt đầu ca. Hàm tính "cột hiện tại / ngày làm việc" dùng chung cho giao diện và thông báo.

### API (tiền tố `/api/checksheet`)
- Người dùng: `GET /templates` (mẫu đang bật + đối tượng), `GET /sheet?template&target&date` (phiếu hôm nay, tự tạo khi mở), `POST /slot/save` (lưu cả cột: kết quả + ảnh, kiểm tra ảnh / ghi chú bắt buộc), `POST /slot/na`, `POST /slot/confirm`, `GET /month?template&target&ym` (bảng tháng), `GET /photo/{id}`.
- Quản trị: `GET/POST /api/checksheet-admin/templates`, `POST /{id}/copy`, `POST /{id}/active`, `DELETE /{id}` (chỉ khi chưa có phiếu), `POST /slot/unlock`.
- Đăng ký trong `Api.cs`; thêm chức năng `checksheet` vào `Access.Pages` (xem: Viewer, sửa: Tổ trưởng) + `RouteMap`; trang cài đặt `checksheetcfg` chỉ Quản trị như `notify`. Quyền điền / xác nhận theo mẫu kiểm ở máy chủ.

### Ảnh (FR-006..008)
Tách `SavePhoto` trong `MoldShot.cs` thành `PhotoStore.Save(dataUrl, thư mục con, tiền tố tên, nội dung dấu)`; ảnh check sheet vào `PhotoDir\CS\yyyy\MM\`. Dấu: `ngày giờ · họ tên · tên mẫu · đối tượng · hạng mục` (1–2 dòng). Mỗi hạng mục tối đa 3 ảnh. Lỗi đóng dấu → lưu ảnh gốc + ghi nhật ký (đã chốt ở 001). Dọn ảnh sau 3 năm dùng chung bộ dọn hiện có.

### Thông báo (FR-018)
Thêm vào `NotifyApi.Defs`: `CHECK_NG` (hạng mục bất thường vừa lưu) và `CHECK_LATE` (cột quá hạn chưa điền); người nhận / mức / mẫu tin chỉnh ở trang Thông báo như loại khác; `Detect` quét theo chu kỳ có sẵn; khóa sự cố theo (phiếu, cột, hạng mục) để không báo trùng.

### Giao diện
- **Trang Check sheet**: chọn mẫu → chọn đối tượng (danh sách / QR) → thấy cột hiện tại; hạng mục gom theo nhóm gập mở; nút bấm lớn O / Δ / X / I (hoặc ký hiệu của mẫu), ô số `numInput('num')` tự báo NG, nút 📷 ở hạng mục cần ảnh, nút "Tất cả OK"; Lưu cột. Tab **Bảng tháng**: lưới hạng mục × ngày / cột, màu OK / NG / chưa điền / bù / không áp dụng; bấm ô xem ảnh + người + giờ; Tổ trưởng trở lên xác nhận.
- **Quản trị → Check sheet**: danh sách mẫu (bật / tắt, sao chép), trình sửa mẫu (thông tin chung, cột, hạng mục sắp xếp, kiểu kết quả, giới hạn, yêu cầu ảnh / ghi chú); lưu = phiên bản mới.
- Điện thoại: thêm chức năng vào Menu bottom sheet; không chữ giải thích.

## Rủi ro

| Rủi ro | Cách xử lý |
|---|---|
| Khối lượng lớn (DB + API + 2 trang + thông báo) | Chia giai đoạn có kiểm thử riêng (xem dưới), cài từng bước |
| Giao diện bảng tháng trên điện thoại hẹp | Bảng cuộn ngang có cột hạng mục cố định; rà 375×812 |
| Dữ liệu cũ của mẫu bị lệch khi sửa mẫu | Phiên bản bất biến + khóa định danh hạng mục; kiểm thử trên MES_THU |
| Ảnh nhiều làm đầy ổ E: | Giới hạn 3 ảnh / hạng mục, 1600 px, dọn sau 3 năm; theo dõi dung lượng |
| Thông báo spam | Một sự cố một lần + nhắc lại theo cài đặt + giờ yên lặng |

## Giai đoạn thực hiện (mỗi giai đoạn kiểm thử trên MES_THU, cài từng gói khi anh đồng ý)

1. **A – Nền**: SQL `28_CheckSheet.sql`, `PhotoStore` dùng chung, API mẫu (admin), kiểm tra JSON mẫu.
2. **B – Trình dựng mẫu** (Quản trị → Check sheet), tạo thử 3 mẫu thật: 3D5S, kiểm tra thiết bị máy ép, nhiệt độ bracket.
3. **C – Điền phiếu**: chọn mẫu / đối tượng / QR, lưu cột, ảnh bắt buộc, số tự đánh giá, bù, không áp dụng.
4. **D – Bảng tháng + xác nhận + khóa / mở khóa + lịch sử**.
5. **E – Thông báo** `CHECK_NG`, `CHECK_LATE`.
6. **F – Tài liệu** + rà giao diện 5 cỡ + gói cập nhật; (giai đoạn sau: xuất Excel theo mẫu gốc).

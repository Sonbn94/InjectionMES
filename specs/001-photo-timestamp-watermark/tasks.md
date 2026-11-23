# Nhiệm vụ: Đóng dấu ngày giờ lên ảnh

Đặc tả: [spec.md](spec.md) · Kế hoạch: [plan.md](plan.md)

- [x] T001 Thêm `src\MesWeb\PhotoStamp.cs` (vẽ dấu bằng GDI+) và tham chiếu `System.Drawing` trong `MesWeb.csproj`
- [x] T002 Sửa `SavePhoto` trong `MoldShot.cs`: nhận ngữ cảnh (người dùng, máy, khuôn), đóng dấu trước khi ghi; lỗi → ghi nhật ký, lưu ảnh gốc
- [x] T003 Sửa 3 nơi gọi (tháo khuôn, lắp khuôn, đọc kiểm tra/bảo dưỡng) truyền họ tên / máy / khuôn
- [x] T004 Build bằng MSBuild
- [x] T005 Thử trên `MES_THU` (đạt: ảnh sáng/tối/dọc/nhỏ, thiếu máy, ảnh không phải JPEG). CHƯA thử: ảnh >4 MB, `_so.jpg`, lỗi đóng dấu cố ý, điện thoại thật
- [x] T006 Rà giao diện 5 cỡ: BỎ QUA có chủ ý (không đổi giao diện; app.js/css không đổi)
- [x] T007 Cập nhật `HuongDan.html` (+ ảnh, PDF), `TINH_NANG.md`, `LICH_SU_CAP_NHAT.md`, `TIEP_TUC.md`
- [x] T008 Đóng gói `CapNhat\2026-11-23a_dau_ngay_gio_anh`, commit + push
- [ ] T009 Hỏi anh Sơn đồng ý rồi cài lên server, kiểm tra sau cài

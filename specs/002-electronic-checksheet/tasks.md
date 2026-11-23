# Nhiệm vụ: Check sheet điện tử

Đặc tả: [spec.md](spec.md) · Kế hoạch: [plan.md](plan.md) · Rà soát: [review.md](review.md)

## Giai đoạn A – Nền
- [x] T001 `Database\28_CheckSheet.sql`: 7 bảng Cs* (BOM + CRLF, cấp quyền `mes_app`, thêm vào `THU_TU_CAI_DAT.txt`)
- [x] T002 `PhotoStore.cs`: lưu ảnh dùng chung có dấu ngày giờ; `MoldShot.SavePhoto` dùng lại
- [x] T003 `CheckSheet.cs`: kiểm tra + chuẩn hóa JSON mẫu (giới hạn kích thước), phiên bản bất biến
- [x] T004 API quản trị: danh sách / lưu / sao chép / bật-tắt / xóa mẫu, mở khóa cột

## Giai đoạn B – Trình dựng mẫu
- [x] T005 Trang Quản trị → Mẫu check sheet (đối tượng, vai trò, cột, hạng mục, ký hiệu, số đo, ảnh, ghi chú, dán nhiều dòng)

## Giai đoạn C – Điền phiếu
- [x] T006 API: mẫu cho người dùng, phiếu (ảo nếu chưa có), tải ảnh riêng, lưu cột nguyên tử, không áp dụng, xung đột
- [x] T007 Trang Check sheet: chọn mẫu / đối tượng (QR máy, khuôn), cột, hạng mục, ảnh, Tất cả OK, điền bù

## Giai đoạn D – Bảng tháng + xác nhận
- [x] T008 API + giao diện bảng tháng, xác nhận / khóa, lịch sử (CsHistory)

## Giai đoạn E – Thông báo
- [x] T009 `CHECK_NG`, `CHECK_LATE` trong `Notify.cs` + mẫu tin / biến

## Giai đoạn F – Kiểm thử, tài liệu, gói
- [x] T010 Thử API trên `MES_THU` (thiếu ảnh, NG, sai kiểu, xung đột, khóa, mở khóa, không áp dụng, điền bù, phiên bản mẫu, chặn đổi loại / xóa)
- [x] T011 Rà giao diện 5 cỡ cho 2 trang mới + hộp soạn mẫu (không lỗi)
- [x] T012 Hướng dẫn mục 11 + 4 ảnh + PDF, `TINH_NANG.md`, `LICH_SU_CAP_NHAT.md`, `TIEP_TUC.md`
- [x] T013 Gói `CapNhat\2026-11-23b_check_sheet_dien_tu`, commit + push
- [x] T015 Nạp 13 mẫu có sẵn (29_CheckSheetMau.sql, rà soát nội dung: mau-co-san.md), sấy / Hours / thông báo quá hạn gộp, tối đa 24 cột
- [x] T014 Anh Sơn đồng ý; cài lên server 23/11 18:42, kiểm tra sau cài đạt (13 mẫu, tắt)

## Chưa kiểm chứng (ghi rõ)
- Camera thật trên điện thoại (Android, iPhone), push thông báo thật, quét QR máy trong trang Check sheet.
- Bảng tháng với dữ liệu nhiều tháng; xuất Excel theo mẫu giấy (giai đoạn sau).

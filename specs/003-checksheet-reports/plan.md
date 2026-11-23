# Kế hoạch và nhiệm vụ: Check sheet giai đoạn 2

Đặc tả: [spec.md](spec.md)

## Thiết kế
- **Không đổi DB**. Máy chủ: 3 API chỉ đọc trong `CheckSheet.cs` – `/api/checksheet/stats/compliance`, `/pareto`, `/trend` (SQL tham số hóa, tổng hợp bằng C#); bảng tháng trả thêm ký hiệu để làm chú giải; danh sách mẫu trả thêm `numItems` cho biểu đồ.
- **Excel**: tạo ở trình duyệt bằng `makeXlsx` có sẵn, mở rộng nhẹ (kiểu ô, gộp ô, cố định cột / dòng, in ngang) – các nơi gọi cũ không đổi. Không cần thư viện, không cần Excel trên server.
- **In A4**: dựng bảng tạm `#csprint`, CSS `@media print` (A4 ngang), gọi `window.print()`; không mở cửa sổ phụ nên không bị chặn pop-up.
- **Biểu đồ xu hướng**: canvas riêng nhỏ (điểm, vùng tiêu chuẩn, đường giới hạn, gợi ý khi rê chuột); Pareto dùng thanh CSS.
- Quyền: giống trang Check sheet (xem: mọi vai trò theo Phân quyền).

## Rủi ro đã xử lý
| Rủi ro | Cách xử lý |
|---|---|
| Báo cáo đúng giờ tính sai cột trước khi mẫu tồn tại → "bỏ trống" ảo | Bỏ qua cột trước lúc tạo mẫu, trừ ngày đã có phiếu |
| Xu hướng lệch vì điền bù (giờ điền ≠ giờ đo) | Dùng ngày làm việc + giờ cột |
| Khung bảng tháng làm thanh cuộn ngang tụt xuống cuối trang trên điện thoại | Khung bảng chiếm phần cao còn lại (`min-height:0`), kiểm 5 cỡ |
| Dòng nhóm trong bảng tháng mất chữ khi cuộn ngang | Chữ nhóm đặt ở ô đầu cố định |

## Nhiệm vụ
- [x] T1 3 API thống kê + dữ liệu phụ cho Excel / biểu đồ
- [x] T2 Xuất Excel (bảng tháng) · [x] T3 In A4 · [x] T4 Tab Báo cáo (3 báo cáo)
- [x] T5 Thử trên MES_THU: số liệu mẫu, đọc lại .xlsx bằng ACE, dựng bản in, rà giao diện 5 cỡ
- [x] T6 Hướng dẫn mục 11 (+ PDF), `TINH_NANG.md`, `LICH_SU_CAP_NHAT.md`; gói `CapNhat\2026-11-24a_check_sheet_bao_cao`
- [x] T7 Cài lên server 23/11 19:19 (THÀNH CÔNG)

## Chưa kiểm chứng
Mở .xlsx bằng Microsoft Excel thật; in thật ra giấy; dữ liệu nhiều tháng / nhiều máy thật.

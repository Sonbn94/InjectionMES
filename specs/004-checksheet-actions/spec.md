# Đặc tả và kế hoạch: Check sheet – việc cần xử lý, nhắc giờ, sau thay khuôn, thư viện ảnh, ngoại tuyến, Grafana

**Ngày**: 2026-11-23 · **Trạng thái**: Đã làm, đã thử trên MES_THU · Liên quan: [002](../002-electronic-checksheet/spec.md), [003](../003-checksheet-reports/spec.md)
**Yêu cầu gốc**: anh Sơn: "Làm hết các hạng mục từ 1–6" trong danh sách hướng mở rộng (Nhóm 5 của `KE_HOACH_MO_RONG.md`).

## 1. Việc cần xử lý từ NG
- **FR-1.1** Mục X / NG khi lưu cột PHẢI tự tạo một việc (nếu chưa có việc đang mở cho cùng phiếu + cột + hạng mục), kèm ảnh lúc phát hiện và ghi chú.
- **FR-1.2** Trạng thái: Mới → Đang xử lý → Đã xử lý; Hủy. Nhận việc / Đã xử lý: Tổ trưởng trở lên (Đã xử lý bắt buộc ghi cách xử lý, ảnh sau tùy chọn, ảnh có dấu ngày giờ). Giao việc / Hủy / Mở lại: Kỹ thuật trở lên.
- **FR-1.3** Sửa kết quả mục đó thành OK PHẢI tự hủy việc đang mở. Ô máy ở Tổng quan hiện chấm số việc đang mở; ô tóm tắt "Check sheet cần xử lý".
- DB: `CsAction` (`30_CheckSheetViec.sql`), chỉ mục duy nhất lọc cho việc đang mở.

## 2. Nhắc trước giờ điền
- **FR-2.1** Thông báo `CHECK_DUE`: cột chưa điền sắp đến hạn trong N phút (mặc định 10), gộp theo mẫu + đối tượng + ngày; người nhận / giờ yên lặng chỉnh ở trang Thông báo.

## 3. Phiếu bắt buộc sau thay khuôn
- **FR-3.1** Mẫu có `trigger = moldchange`: điền bất kỳ lúc nào, không tính quá hạn theo giờ. Máy đang lắp khuôn (≤ 14 ngày) mà chưa có phiếu điền sau lúc lắp → cờ ⏳ ở Tổng quan, banner ở Hoạt động máy, thông báo `CHECK_MOLD` sau N phút (mặc định 30).
- **FR-3.2** Mẫu có sẵn `CS_SAUTHAYKHUON` (7 hạng mục) nạp tắt; trình dựng mẫu có ô "Kiểu điền".

## 4. Nháp ngoại tuyến
- **FR-4.1** Mất mạng khi Lưu cột: phiếu + ảnh chưa tải được giữ trên máy (IndexedDB), thanh "n phiếu chờ gửi", tự gửi lại khi có mạng (sự kiện online + 40 giây); lỗi nghiệp vụ khi gửi lại ghi rõ để người dùng xử lý. Nháp đang nhập lưu 24 giờ (localStorage).

## 5. Thư viện ảnh NG
- **FR-5.1** Tab Ảnh: ảnh mục NG (hoặc tất cả) theo mẫu / đối tượng / ngày; xem lớn kèm thông tin, tải ảnh, xuất Excel; ảnh nhỏ (`?w=`) để lưới tải nhanh.

## 6. Grafana
- **FR-6.1** View chỉ đọc `vw_CsSlotFlat`, `vw_CsResultFlat`, `vw_CsActionFlat` (cấp SELECT cho `mes_grafana`) + dashboard `Grafana\dashboards\04-check-sheet.json` (sinh bởi `CongCu\TaoDashboardCheckSheet.ps1`).

## Rủi ro đã xử lý
| Rủi ro | Cách xử lý |
|---|---|
| Lần đầu bật mẫu sau thay khuôn: mọi máy đang lắp khuôn đều "thiếu" | Chỉ xét khuôn lắp ≤ 14 ngày; người dùng điền 1 lần là hết |
| Thông báo quá hạn tràn khi mẫu nhiều cột | Gộp theo mẫu + đối tượng + ngày (đã làm ở gói trước) |
| Chỉ mục lọc cần `QUOTED_IDENTIFIER ON` khi chạy bằng sqlcmd | Đặt `SET QUOTED_IDENTIFIER ON` đầu script 30 |
| Ảnh gốc 1600 px làm lưới thư viện chậm | Ảnh nhỏ tạo tại chỗ (4 KB so với 76 KB) |

## Chưa kiểm chứng
Grafana nạp dashboard; camera thật khi chụp ảnh sau xử lý; mất mạng thật trên điện thoại; push thông báo thật.

# KẾ HOẠCH MỞ RỘNG MES (ghi 18/11/2026 – để làm dần)

> MES hiện có: thu thập FOCAS, OEE theo ca, tra cứu / lịch sử thông số, điều kiện đúc chuẩn, cảnh báo máy, lý do dừng, thay khuôn, sản phẩm lỗi, danh mục, sơ đồ xưởng, phân quyền, app điện thoại.
> Đánh dấu: `[ ]` chưa làm · `[~]` đang làm · `[x]` xong (ghi gói cài).

## Nhóm 1 – Làm nhanh, dùng dữ liệu sẵn có (ưu tiên)
- [~] **Shot khuôn khi lắp/tháo bằng ảnh bộ đếm + lịch sử + cảnh báo bảo trì khuôn** → phương án: `PHUONG_AN_SHOT_KHUON.md`; đã code, gói `2026-11-18o_shot_khuon` chờ cài. Sau: OCR đọc số từ ảnh.
- [ ] **Báo lệch điều kiện đúc**: thông số đang chạy so với "Điều kiện đúc chuẩn" của khuôn, ngoài dung sai → báo đỏ trên Tổng quan.
- [ ] **Báo tin Zalo / Telegram**: máy dừng > X phút, báo động, lệch điều kiện đúc, khuôn đến hạn bảo trì.
- [ ] **Báo cáo ca / ngày tự động** (Excel / email): sản lượng, OEE, lỗi, dừng theo máy & khuôn.
- [ ] **Màn hình TV xưởng (Andon)**: toàn màn hình, tự xoay trang, màu theo trạng thái.

## Nhóm 2 – Kế hoạch & sản lượng
- [ ] **Lệnh sản xuất**: mã hàng, khuôn, máy, số lượng, hạn; đã làm (shot × cavity − lỗi), dự kiến giờ xong.
- [ ] **Lập kế hoạch máy** dạng Gantt, cảnh báo không kịp hạn (nguồn: `Kế hoạch 2026 V1.xlsx`).
- [ ] **Kế hoạch so với thực tế** theo ca + lý do không đạt.
- [ ] **Truy xuất nguồn gốc**: lô/thùng ↔ máy, khuôn, ca, người, lô nhựa, bộ thông số; in tem QR khi đóng thùng.

## Nhóm 3 – Chất lượng
- [ ] **SPC theo shot**: đệm, áp đỉnh, thời gian nạp, chu kỳ; giới hạn kiểm soát, cảnh báo xu hướng (cần dò địa chỉ FOCAS giá trị *thực tế*, lưu vào `Shot.Params`).
- [ ] **Kiểm mẫu đầu ca / đầu khuôn** (QC duyệt mới tính sản xuất).
- [ ] **Pareto lỗi** theo khuôn / máy / ca, tỉ lệ PPM.
- [ ] **Phiếu QC định kỳ** trên điện thoại (kích thước, ngoại quan, ảnh).

## Nhóm 4 – Máy, vật tư, con người
- [ ] **Bảo trì máy**: lịch theo giờ chạy, phiếu báo hỏng từ điện thoại, MTBF / MTTR.
- [ ] **Nguyên liệu**: lô nhựa, thời gian sấy, tỉ lệ tái chế, tiêu hao theo khối lượng shot.
- [ ] **Người đứng máy**: quét thẻ vào máy, năng suất theo người, bảng tay nghề.
- [ ] **Điện năng**: đồng hồ đo, kWh / sản phẩm.
- [ ] **Thiết bị phụ trợ** (máy sấy, điều nhiệt khuôn, chiller) qua Modbus.
- [ ] **GĐ2**: máy Sumitomo / Niigata; kết nối ERP.

## Thứ tự đề xuất
1. Shot khuôn + bảo trì khuôn → 2. Báo lệch điều kiện đúc → 3. Zalo/Telegram + báo cáo ca → 4. Lệnh sản xuất / kế hoạch → 5. SPC theo shot.

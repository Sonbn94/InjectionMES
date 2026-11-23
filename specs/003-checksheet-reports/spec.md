# Đặc tả: Check sheet giai đoạn 2 – xuất file, in và báo cáo

**Ngày**: 2026-11-23 · **Trạng thái**: Đã làm, đã thử trên MES_THU · **Liên quan**: [002-electronic-checksheet](../002-electronic-checksheet/spec.md)
**Yêu cầu gốc**: "Kiểm tra các tính năng có thể mở rộng và triển khai thêm" → anh Sơn chọn **Check sheet giai đoạn 2** và trả lời: xuất **cả Excel và trang in A4**; thống kê cần **điền đúng giờ theo ca / người**, **Pareto hạng mục NG**, **biểu đồ xu hướng số đo**.

## Câu chuyện người dùng
1. **Xuất Excel** (P1): từ Bảng tháng, tải file .xlsx đúng dáng tờ giấy để gửi / lưu / chỉnh sửa. *Nghiệm thu*: mở thấy hạng mục × ngày × cột, ô OK / NG / bù / chưa điền / không áp dụng có màu khác nhau, dòng người điền và xác nhận, chú giải ký hiệu.
2. **In A4** (P1): từ Bảng tháng, in khổ A4 ngang (hoặc lưu PDF) có tên mẫu, mã tài liệu, đối tượng, tháng, chú giải, chỗ ký Người lập / Kiểm tra / Phê duyệt.
3. **Điền đúng giờ** (P1): theo mẫu × đối tượng, theo cột (ca / giờ) và theo người điền: số cần điền, đúng hạn, điền bù, bỏ trống, tỉ lệ đúng hạn.
4. **Pareto NG** (P2): hạng mục và đối tượng hay NG nhất trong khoảng ngày; số lần NG / tổng số lần kiểm, tỉ lệ, lũy kế.
5. **Xu hướng số đo** (P2): đường theo thời gian cho một hạng mục số đo của một đối tượng, vùng tiêu chuẩn, điểm NG nổi bật.

## Yêu cầu
- **FR-001**: File Excel PHẢI giữ bố cục bảng tháng (hạng mục × ngày × cột), tạo ngay trên trình duyệt, tên file không dấu.
- **FR-002**: Trang in PHẢI là khổ A4 ngang, vừa một trang với mẫu 1–4 cột mỗi ngày (mẫu nhiều cột hơn vẫn in được nhưng chữ nhỏ); có chỗ ký.
- **FR-003**: "Cần điền" chỉ tính cột đã đến hạn; không tính cột Không áp dụng; không tính cột trước lúc mẫu tồn tại (trừ ngày đã có phiếu).
- **FR-004**: "Đúng hạn" = điền trước hạn + thời gian cho phép; "Điền bù" = sau đó; "Bỏ trống" = quá hạn bù mà chưa điền; "Chưa đến hạn bù" tách riêng.
- **FR-005**: Xu hướng lấy thời điểm đo = ngày làm việc + giờ của cột (không lấy giờ nhập), giới hạn từ mẫu hiện tại.
- **FR-006**: Báo cáo chỉ đọc, ai xem được trang Check sheet cũng xem được; khoảng ngày tối đa 93 ngày.
- **FR-007**: Giao diện dùng tốt trên điện thoại, không chữ giải thích; tài liệu cập nhật cùng gói.

## Ngoài phạm vi
Xuất Excel kèm ảnh nhúng; gửi báo cáo tự động qua email; báo cáo cho mẫu gắn khuôn (không có danh sách đối tượng bắt buộc nên không tính "cần điền").

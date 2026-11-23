# KẾ HOẠCH MỞ RỘNG MES (ghi 18/11/2026 – để làm dần)

> MES hiện có: thu thập FOCAS, OEE theo ca, tra cứu / lịch sử thông số, điều kiện đúc chuẩn, cảnh báo máy, lý do dừng, thay khuôn, sản phẩm lỗi, danh mục, sơ đồ xưởng, phân quyền, app điện thoại.
> Đánh dấu: `[ ]` chưa làm · `[~]` đang làm · `[x]` xong (ghi gói cài).

## Nhóm 1 – Làm nhanh, dùng dữ liệu sẵn có (ưu tiên)
- [x] **Shot khuôn khi lắp/tháo bằng ảnh bộ đếm + lịch sử + cảnh báo bảo trì khuôn** → `PHUONG_AN_SHOT_KHUON.md`, đã cài (gói 18o … 19k). Sau: OCR đọc số từ ảnh (`PHUONG_AN_OCR_BO_DEM.md`).
- [x] **Lý do dừng dễ nhập** (đã cài 19/11) (19/11: chỉ ≈1% lần dừng có lý do): gộp lần dừng, chỉ hỏi lần ≥ 5 phút, gợi ý lý do, số đỏ nhắc việc → `PHUONG_AN_LY_DO_DUNG.md`, gói `2026-11-19q_ly_do_dung_gop` chờ cài.
- [ ] **Báo lệch điều kiện đúc** – ĐỂ LÀM SAU (anh Sơn 19/11: lưu ý kiến). Cách xử lý "chỉnh tạm" (máy hay phải chỉnh vì gas, thiếu nhựa…), đề xuất 19/11:
  - So **thông số chính** (nhiệt độ, áp, tốc độ, vị trí chuyển, thời gian giữ áp / làm nguội, đệm) với chuẩn đã duyệt; **dung sai theo loại** (nhiệt ±5 °C, áp / tốc độ ±5 %, thời gian ±0,3 s, vị trí ±0,5 mm – kỹ sư chỉnh được từng khuôn).
  - 3 mức trên ô máy Tổng quan: **xanh** đúng chuẩn · **đỏ** lệch chưa giải thích · **vàng** đã xác nhận "chỉnh tạm".
  - Kỹ thuật bấm **Xác nhận chỉnh** trên điện thoại, chọn lý do (gas / bọt khí, thiếu nhựa / short, ba via, cong vênh, kích thước, đổi lô nhựa, khác) + ghi chú → hết đỏ, giữ vàng tới khi thông số đổi tiếp hoặc tháo khuôn. Không chặn sản xuất.
  - Cùng một kiểu chỉnh lặp lại ≥ 3 lần trên một khuôn → gợi ý kỹ sư **cập nhật chuẩn** (dùng chức năng duyệt phiên bản sẵn có) hoặc **bảo trì khuôn** (gas nhiều → vệ sinh thoát khí).
  - Báo cáo: số lần / phút chạy lệch theo khuôn, theo lý do → thấy khuôn "khó chạy".
- [~] **Báo tin điện thoại** – đợt 1 xong (gói `2026-11-19r_thong_bao_day`, push chờ anh Sơn bật & thử 20/11) – **CHỐT 19/11: thông báo đẩy trên app MES** (không dùng KakaoTalk), có trang cài đặt cho Quản trị (bật loại nào, nội dung tin, khi nào gửi, gửi cho ai) → phương án: `PHUONG_AN_THONG_BAO.md`. Các lựa chọn đã cân nhắc:
  - **Thông báo đẩy ngay trong app MES** (web push, app đã cài từ `:8443`): không cần tài khoản bên thứ ba, chọn người nhận theo vai trò. Android ổn; iPhone cần iOS 16.4+ và app đã "thêm vào màn hình chính".
  - **KakaoTalk – "Gửi cho tôi"** (Kakao Message API): miễn phí, mỗi người tự đăng nhập Kakao cấp quyền 1 lần, server gửi vào chat riêng của người đó; token phải gia hạn định kỳ; không gửi được vào nhóm chat.
  - **KakaoTalk – AlimTalk** (tin doanh nghiệp chính thức): cần Kakao Business channel + đại lý, đăng ký doanh nghiệp, duyệt mẫu tin, tính phí theo tin.
  - **Email** công ty (SMTP): đơn giản nhất nếu có máy chủ mail.
- [→ Grafana] **Báo cáo ca / ngày, màn hình TV xưởng (Andon)**: anh Sơn dùng Grafana (19/11). MES cung cấp view / dữ liệu khi cần.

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
- [ ] **GĐ2**: máy Sumitomo / Niigata; kết nối ERP. **Nối thêm 13 máy còn lại (19/11 mới 6 / 19 máy gửi dữ liệu): sau ~2 tuần khi có dây mạng (≈03/12/2026).**

## Thứ tự đề xuất
1. ~~Shot khuôn + bảo trì khuôn~~ (xong) → 2. Lý do dừng dễ nhập (gói 19q) → 3. Thông báo đẩy trên app MES (`PHUONG_AN_THONG_BAO.md`) → 4. Nối thêm máy (~03/12) → 5. Báo lệch điều kiện đúc (làm sau) → 6. Lệnh sản xuất / kế hoạch → 7. SPC theo shot. Báo cáo / TV: Grafana.

## Nhóm 5 – Check sheet và vận hành (đề xuất 23/11/2026, sau khi Check sheet giai đoạn 1–2 đã cài)
- [x] **Check sheet điện tử + 13 mẫu có sẵn + xuất Excel / in A4 + báo cáo đúng giờ / Pareto NG / xu hướng** → `specs\002-…`, `specs\003-…` (gói 23b, 24a, 24b).
- [x] **Việc cần xử lý từ check sheet**: mục X / NG tự tạo việc (máy, hạng mục, ảnh lúc phát hiện), giao cho kỹ thuật, trạng thái Mới → Đang xử lý → Đã xử lý (kèm ảnh sau), hạn xử lý; ô máy ở Tổng quan hiện chấm khi còn việc mở. Là nền cho Bảo trì máy.
- [x] **Nhắc trước giờ điền** (`CHECK_DUE`): thông báo đẩy cho người phụ trách ~10 phút trước hạn cột (hiện chỉ báo khi đã quá hạn).
- [x] **Phiếu bắt buộc sau thay khuôn**: lắp khuôn xong tự mở "Kiểm tra sau thay khuôn" (bảo quản khuôn, điều kiện đúc, mẫu đầu); chưa điền xong thì Hoạt động máy báo "chưa kiểm sau thay khuôn".
- [x] **Nháp ngoại tuyến khi điền phiếu**: Wi-Fi xưởng yếu thì lưu nháp trên điện thoại, tự gửi khi có mạng (ảnh gửi sau).
- [x] **Thư viện ảnh NG**: tìm ảnh bất thường theo máy / khuôn / hạng mục / ngày (dùng cho họp chất lượng, gửi khách).
- [x] **View Grafana cho check sheet**: tỉ lệ điền đúng giờ, số NG theo máy / ca (dùng dữ liệu Cs*).
- [ ] **Báo cáo cuối ca tự gửi** (Zalo / email): OEE, lần dừng chưa có lý do, số đọc bộ đếm còn thiếu, check sheet quá hạn / NG của ca.
- [ ] **Báo lệch điều kiện đúc** và **Bảo trì máy**: xem Nhóm 1 / Nhóm 4 (thiết kế sẵn).

## Nhóm 6 – Nâng cao các tính năng hiện có (rà soát 23/11/2026 tối, dựa trên dữ liệu thật)
Số liệu hiện tại: 6 máy bật thu thập nhưng chỉ 4 gửi dữ liệu trong 24 giờ; 21 lần đọc bộ đếm / 30 ngày cho 184 khuôn; 15 tài khoản; 10 ảnh vùng số cho OCR.
- [ ] **Sức khỏe thu thập & hệ thống** (ưu tiên cao): trang cho Quản trị – độ trễ dữ liệu từng máy, thời gian mất kết nối trong tuần (uptime %), dung lượng ổ `E:` (ảnh tăng dần) và `MES_Backup`, kết quả sao lưu gần nhất, lỗi trong nhật ký; cảnh báo đầy ổ (thông báo `SYSTEM`). Lý do: 2/6 máy không có dữ liệu, ảnh check sheet + bộ đếm sẽ lớn dần.
- [ ] **Tăng tỉ lệ đọc bộ đếm khuôn**: nhắc (thông báo) khuôn đang lắp quá N ngày chưa đọc / khuôn sắp tới hạn mà chưa có số; ô "Khuôn chưa đọc quá 7 ngày" ở Tổng quan; đọc nhanh nhiều khuôn bằng QR liên tiếp. Lý do: chỉ 21 lần đọc / 30 ngày.
- [ ] **OCR bộ đếm**: khi đủ ~300 ảnh có vùng số + số đã nhập → huấn luyện / thử mô hình, gợi ý số trước khi người dùng gõ (hiện 10 ảnh) – xem `PHUONG_AN_OCR_BO_DEM.md`.
- [ ] **Báo cáo shot khách hàng tự gửi**: sau khi tạo file lúc giờ chốt → gửi email (SMTP) kèm file cho khách; nhật ký đã gửi; thử gửi cho nội bộ trước.
- [ ] **OEE & dừng máy nâng cao**: Pareto lý do dừng theo máy / khuôn / ca; OEE theo khuôn và theo sản phẩm; so sánh ca ngày / đêm và xu hướng tuần; xuất Excel / in A4 như check sheet.
- [ ] **Báo cáo cuối ca tự gửi** (Zalo / email): OEE, lần dừng chưa có lý do, số đọc bộ đếm thiếu, check sheet quá hạn / NG, việc cần xử lý còn mở.
- [ ] **Hàng chờ ngoại tuyến dùng chung**: mở rộng cơ chế hàng chờ của check sheet cho Lý do dừng, Thay khuôn, Đọc bộ đếm khi Wi-Fi xưởng yếu.
- [→ Grafana] **Màn hình TV (Andon)**: KHÔNG làm riêng trong MES (24/11/2026, anh Sơn chốt dùng Grafana) – dashboard `5. Andon TV` + playlist tự xoay + kiosk, xem `HUONG_DAN_TV.md`.
- [ ] **Điều kiện đúc**: báo lệch + xác nhận "chỉnh tạm" (xem Nhóm 1).
- [ ] **Người dùng & bảo mật**: báo cáo hoạt động người dùng (ai điền / ai đăng nhập), khóa tài khoản không dùng 60 ngày, nhật ký thao tác có lọc + xuất Excel; hết hạn mật khẩu tùy chọn.
- [ ] **Tìm kiếm toàn cục** (một ô tìm ở thanh trên): máy, khuôn, phiếu check sheet, việc cần xử lý, lý do dừng.

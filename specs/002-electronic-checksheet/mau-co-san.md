# Rà soát và nạp các mẫu check sheet có sẵn (23/11/2026)

Nguồn: `CHECK_SHEET_KIỂM_TRA_THIẾT_BỊ_HẰNG_NGÀY.xls` (23 trang tính: 12 trang hiện, 11 trang ẩn). Script nạp: `Database\29_CheckSheetMau.sql`, sinh bởi `CongCu\TaoMauCheckSheet.ps1` (sửa nội dung ở script rồi chạy lại). Tất cả mẫu nạp ở trạng thái **TẮT**; chỉ nạp khi chưa có mã đó (không ghi đè mẫu đã sửa).

## 14 mẫu đã nạp

| Mã | Mẫu | Đối tượng | Cột | Hạng mục | Từ trang tính |
|---|---|---|---|---|---|
| CS_3D5S | 3D5S – Kiểm tra 5S hằng ngày | Khác: "Xưởng ép phun" | 2 (ca ngày 8h30, ca đêm 20h30) | 13 | 3정5S |
| CS_THIETBI | Kiểm tra thiết bị hằng ngày – Máy phun ép (IJ-003) | Máy (tất cả) | 1 (10h) | 12 | KIỂM TRA THIẾT BỊ 003 |
| CS_NOZZLE | Kiểm tra tràn nhựa ở đầu Nozzle | Máy | 4 (9h30, 16h, 21h30, 4h) | 1 | tách từ mục 13 của trang 003 (4 lần/ngày) |
| CS_BAOQUAN | Bảo quản khuôn hằng ngày (IJ-001) | Máy | 12 (9h … 7h, mỗi 2 giờ) | 5 | KIỂM TRA BẢO QUẢN KHUÔN 001 |
| CS_PMKHUON | PM khuôn – Kiểm tra, vệ sinh theo giờ (IJ-003) | Máy | 24 (mỗi giờ) | 1 | KIỂM TRA PM KHUÔN + bản (2) trùng |
| CS_GATE | Máy cắt / khoan gate (IJ-005) | Khác: "Máy cắt gate" | 1 | 9 | CHECK MÁY CẮT GATE 005 |
| CS_JIG | Jig kiểm tra insert (IJ-004) | Khác: "Jig kiểm tra insert" | 1 | 7 | KIỂM TRA JIG INSERT |
| CS_SANDING | Máy sanding | Khác: "Máy sanding" | 1 | 9 | KIỂM TRA THIẾT BỊ SANDING |
| CS_BRK_W2019 | Nhiệt độ bracket W2019 (IJ-008) | Khác: CVT1, CVT2 | 4 (9h, 15h, 21h, 3h) | 1 (150 ± 10 °C) | NHIỆT ĐỘ BRACKET W2019 |
| CS_BRK_A600 | Nhiệt độ bracket A600P (IJ-008) | Khác: CVT1, CVT2 | 4 | 1 (140 ± 10 °C) | NHIỆT ĐỘ BRACKET A600 |
| CS_BRK_T835 | Nhiệt độ bracket T835 / T825 (IJ-010) | Máy | 6 (9h, 14h, 18h, 21h, 2h, 6h) | 1 (140 – 160 °C) | NHIỆT ĐỘ BRACKET T835, T825 010 (ẩn: bản (2) 225–255 °C bỏ) |
| CS_HOPPER | Mức nhựa tồn trên hopper (IJ-011) | Máy | 6 (9h, 13h, 18h, 21h, 1h, 6h) | 5 | NHỰA TỒN HOPPER 011 (ẩn) |
| CS_SAY | Sấy nhựa hằng ngày (IJ-015) | Khác: Máy sấy 1–4 | 1 (10h) | 6 | NHIỆT ĐỘ SẤY 015 + THỜI GIAN SẤY 014 (ẩn, gộp) |
| CS_XILANH | Nhiệt độ xi lanh hằng ngày (CTQ) | Máy | 2 (ca ngày, ca đêm) | 14 | XI LANH, XI LANH (2) (ẩn, gộp FANUC / SUMI) |

## Đã sửa / bỏ / thêm

**Sửa từ ngữ và chính tả**
- "Trạmg thái tác động senser" → "Sensor tác động bình thường (đèn đỏ sáng là bình thường)"; "bộ phân truyền lực" → "bộ phận truyền lực"; "thược tế" → "thực tế"; "van giám áp" → "van giảm áp"; "máy gắp sản phẩm ra" → "máy gắp sản phẩm (robot)"; "Trạng thái vốn cố định" → "Cố định chắc chắn (bắt chặt)"; "Công tác máy" → "Công tắc máy hoạt động"; "kg/cm³" → "kg/cm²" (đơn vị áp lực, 2 chỗ).
- Câu hỏi "…đã thực hiện đúng hay chưa? Có … hay không?" (3D5S) viết lại thành câu khẳng định để chọn Đạt / Không đạt, không lẫn nghĩa.
- Bỏ phần tiếng Hàn lặp lại trong các hạng mục (MES chỉ để tiếng Việt).

**Bỏ vì thừa hoặc trùng**
- "Kiểm tra thanh đẩy hàng" lặp 2 lần trong Bảo quản khuôn (mục 3 và 6) → giữ 1.
- Trang PM khuôn bản (2) trùng hoàn toàn → gộp.
- Mục "Pic" / "Người kiểm tra" / "Xác nhận" / "Model, Item, Số #, Số máy": MES tự ghi người điền, người xác nhận, ảnh theo hạng mục, khuôn đang lắp theo máy.
- Các hàng ngày 1–31 và cột Model / Item: thay bằng bảng tháng.
- Mục đánh số nhảy (6, 9, 11 trong trang thiết bị 003) không có nội dung → không nạp.

**Thêm mục cần thiết (đề xuất, có thể xóa ở trang Mẫu check sheet)**
- 3D5S: lối đi / thiết bị chữa cháy / tủ điện không bị cản trở; rác thải phân loại đúng nơi; mặt nền không dầu nước.
- Thiết bị máy ép: mức dầu thủy lực đủ, không rò dầu; không rò khí nén, nước làm mát.
- Sanding: hệ thống hút bụi hoạt động.
- Cắt gate: số shot dao đã dùng, tự báo NG khi ≥ 500.000 shot (trước đây chỉ ghi chú "500k shot thay dao mới").
- Mức nhựa hopper: ba mức Đủ / Sắp hết / Hết (sắp hết, hết = bất thường) thay cho ô tự do.
- Sấy nhựa: bảng nhiệt độ và thời gian sấy chuẩn theo từng loại nhựa ghi ở cột Tiêu chuẩn; ô "đạt tiêu chuẩn" để đánh giá.

**Quy ước chung**
- Ký hiệu: O / Δ / X / I (OK, Chú ý, Hỏng, Máy dừng) với các mẫu thiết bị; O / X (Đạt, Không đạt) với 3D5S; O / Δ / X (Tốt, Chưa đầy đủ, Lỗi) với Bảo quản khuôn; Đạt / Chưa tiến hành / Máy dừng với PM khuôn. X = bất thường: bắt buộc ghi chú và chụp ảnh. Số đo ngoài tiêu chuẩn tự báo NG.
- Điền: Tổ trưởng trở lên; xác nhận: Kỹ thuật trở lên.

## Không nạp (cần anh xác nhận)

| Trang tính | Lý do |
|---|---|
| THAY ĐỔI ĐK INJECTION 007 | MES đã có trang **Điều kiện đúc** (tự lưu theo cặp khuôn + máy, so với chuẩn) – làm thêm check sheet sẽ trùng. |
| CHECK LIST KHUÔN (lịch sử thay khuôn) | MES đã có trang **Thay khuôn** ghi lên / xuống khuôn, thời gian, số shot. |
| QUẢN LÝ CTQ 002 / TREND QUẢN LÝ CTQ (bỏ) | Biểu đồ trend nhiệt độ khuôn (tên đã ghi "bỏ"); trang tính là biểu đồ, không có hạng mục. |
| VỆ SINH FILTER 012, LÒ SẤY CƯỠNG BỨC 013 | Trang ẩn, chỉ có hình ảnh – không đọc được nội dung. Cần anh chụp / gửi nội dung để nạp. |

## Chỗ cần anh xác nhận thực tế
1. Danh sách **line** của 3D5S ("Xưởng ép phun" là giá trị tạm), tên máy cắt gate, jig, sanding, máy sấy 1–4: sửa ở Quản trị → Mẫu check sheet → mẫu → Danh sách.
2. "Quản lý timer – 2 giờ / lần" ở trang thiết bị 003 chưa rõ nghĩa nên **không nạp**; nếu cần thì thêm lại với chu kỳ rõ.
3. Nhiệt độ bracket T835 / T825: bảng ghi 6 mốc giờ nhưng ghi chú ghi "kiểm tra 1 lần trên ca" – em theo bảng (6 mốc).
4. Giờ hạn các cột là giờ theo bảng giấy (cho phép trễ 30–180 phút tùy mẫu); sửa nếu khác thực tế ca.

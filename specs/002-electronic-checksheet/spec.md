# Đặc tả tính năng: Check sheet điện tử (mẫu tùy chỉnh)

**Thư mục đặc tả**: `002-electronic-checksheet`
**Ngày tạo**: 2026-11-23
**Trạng thái**: Đã làm rõ 7 câu + tính trường hợp đặc biệt – chờ anh Sơn duyệt
**Yêu cầu gốc**: "Thêm tính năng check sheet điện tử: một form để tạo các loại check sheet khác nhau, nội dung tùy chỉnh, giống như tùy chỉnh tính năng thông báo. Khi check sheet, mục nào cần chụp ảnh." (kèm file mẫu `CHECK_SHEET_KIỂM_TRA_THIẾT_BỊ_HẰNG_NGÀY.xls`)

## Hiện trạng (từ file mẫu của anh)

File gồm 23 trang tính đang dùng giấy / Excel, thuộc các nhóm:
- **Kiểm tra hằng ngày theo ngày × ca**: 3D5S, kiểm tra thiết bị máy ép (PD-PR-010-IJ-003), máy sanding, máy cắt/khoan gate, jig insert. Mỗi hạng mục có quy cách + chu kỳ; kết quả ghi ký hiệu O (OK) / Δ (chú ý) / X (hỏng) / I (máy dừng); có dòng "Pic" (ảnh), người kiểm tra, xác nhận.
- **Kiểm tra theo khung giờ**: bảo quản khuôn mỗi ngày (9h, 11h … 7h, ca ngày / đêm), PM khuôn (8H/20H …).
- **Đo giá trị có tiêu chuẩn**: nhiệt độ bracket (140±10 °C, 150±10 °C…) theo CVT × giờ, đánh giá OK/NG, người đo, leader xác nhận; nhiệt độ sấy, thời gian sấy, nhựa tồn hopper, xi lanh, quản lý CTQ.
- **Lịch sử thay đổi điều kiện injection**: bảng thông số ±10%, lý do, ngày thay đổi.

Các mẫu khác nhau về: số hạng mục, cột thời điểm (ngày / ca / giờ), kiểu kết quả (ký hiệu, số đo, văn bản), đối tượng kiểm tra (máy, khuôn, line, CVT).

## Kịch bản người dùng và kiểm thử *(bắt buộc)*

### Câu chuyện 1 – Quản trị tạo / sửa một loại check sheet (Ưu tiên: P1)

Quản trị vào trang cài đặt Check sheet (cùng kiểu trang cài đặt Thông báo): thấy danh sách các loại check sheet, bật/tắt từng loại, thêm loại mới, sao chép loại có sẵn, sửa nội dung. Một loại gồm: tên, mã tài liệu, đối tượng áp dụng (máy / khuôn / line / khác), chu kỳ (hằng ngày / theo ca / theo khung giờ), danh sách hạng mục.

**Lý do ưu tiên**: Không có phần này thì mỗi mẫu mới phải nhờ lập trình; anh yêu cầu tự tạo được nhiều loại.

**Kiểm thử độc lập**: Tạo loại "Kiểm tra máy sanding" 8 hạng mục từ trang cài đặt, lưu, thấy loại này xuất hiện cho người dùng điền.

**Kịch bản nghiệm thu**:
1. **Cho** Quản trị, **Khi** thêm loại check sheet mới và khai báo hạng mục (nội dung, quy cách / tiêu chuẩn, phương pháp), **Thì** lưu được và dùng ngay.
2. **Cho** một loại đã có phiếu điền, **Khi** Quản trị sửa nội dung hạng mục giữa tháng, **Thì** các phiếu cũ giữ nguyên nội dung lúc điền; từ lúc sửa trở đi dùng bản mới.
3. **Cho** một loại không dùng nữa, **Khi** Quản trị tắt, **Thì** không còn hiện để điền nhưng dữ liệu cũ vẫn xem được.

---

### Câu chuyện 2 – Kỹ thuật viên điền check sheet trên điện thoại (Ưu tiên: P1)

Kỹ thuật viên chọn loại check sheet và đối tượng (máy / khuôn / line, có thể quét QR như các chức năng khác), thấy danh sách hạng mục, chọn kết quả từng mục (O / Δ / X / I hoặc OK / NG) hoặc nhập số đo, rồi lưu. Hạng mục được cấu hình "cần chụp ảnh" thì bắt buộc chụp trước khi lưu; ảnh có dấu ngày giờ như tính năng đóng dấu ảnh.

**Lý do ưu tiên**: Đây là việc người dùng làm hằng ngày; chụp ảnh là yêu cầu nêu rõ.

**Kiểm thử độc lập**: Điền một phiếu có 1 mục cần ảnh trên điện thoại; không chụp ảnh thì không lưu được; chụp rồi lưu được, mở lại thấy ảnh có dấu.

**Kịch bản nghiệm thu**:
1. **Cho** hạng mục cấu hình "cần chụp ảnh", **Khi** người dùng chưa chụp, **Thì** không lưu được phiếu và báo rõ mục nào thiếu ảnh.
2. **Cho** hạng mục "chụp ảnh khi bất thường (X / NG)", **Khi** chọn OK, **Thì** không bắt chụp; **Khi** chọn X, **Thì** bắt chụp ảnh và ghi chú.
3. **Cho** hạng mục đo số có tiêu chuẩn (ví dụ 140 °C ± 10 °C), **Khi** nhập 155, **Thì** tự đánh giá NG và đánh dấu, nhập 145 thì OK.
4. **Cho** một mục đã điền xong, **Khi** mở lại, **Thì** thấy kết quả, người điền, giờ điền; người khác không sửa được trừ khi đủ quyền.

---

### Câu chuyện 3 – Xem lại bảng tháng và xác nhận (Ưu tiên: P2)

Tổ trưởng trở lên xem bảng tổng hợp theo tháng (hạng mục × ngày / ca / giờ) giống tờ giấy hiện nay, thấy ô chưa điền, mục X / NG, và xác nhận (ký) phiếu.

**Lý do ưu tiên**: Giá trị chính của check sheet là kiểm tra việc đã được làm; phần này mới cho thấy.

**Kiểm thử độc lập**: Điền vài ô, mở bảng tháng thấy đúng ô đã làm / chưa làm / bất thường.

**Kịch bản nghiệm thu**:
1. **Cho** một loại hằng ngày, **Khi** mở bảng tháng, **Thì** thấy từng ngày đã điền hay chưa, ô X / NG nổi bật.
2. **Cho** phiếu đã điền, **Khi** Tổ trưởng trở lên xác nhận, **Thì** ghi tên + giờ xác nhận và phiếu khóa (chỉ mở khóa khi đủ quyền).

---

### Câu chuyện 4 – Thông báo khi bất thường hoặc quá hạn (Ưu tiên: P2)

Hạng mục X / NG, hoặc check sheet quá giờ chưa điền, gửi thông báo cho người phụ trách bằng hệ thống thông báo hiện có (cài người nhận, máy, mức, mẫu tin giống các thông báo khác).

**Lý do ưu tiên**: Anh chọn đưa vào giai đoạn đầu; biến check sheet từ ghi chép thành cảnh báo kịp thời.

**Kiểm thử độc lập**: Điền một mục X, người phụ trách nhận thông báo; để quá giờ chưa điền, nhận thông báo quá hạn.

**Kịch bản nghiệm thu**:
1. **Cho** thông báo check sheet đang bật, **Khi** một mục được lưu là X / NG, **Thì** người nhận cấu hình nhận thông báo có tên loại, đối tượng, hạng mục.
2. **Cho** một loại hằng ngày có giờ hạn, **Khi** quá giờ hạn mà chưa điền, **Thì** gửi thông báo quá hạn một lần (nhắc lại theo cài đặt).

---

### Câu chuyện 5 – Xuất ra Excel theo mẫu gốc (Ưu tiên: P3 – giai đoạn sau)

Xuất bảng tháng ra Excel giữ dáng tờ giấy hiện nay để in / gửi khách. Chưa làm ở giai đoạn đầu.

### Trường hợp biên

- Hạng mục có cả "cần ảnh" lẫn "bắt buộc ghi chú khi bất thường".
- Cùng một loại điền cho nhiều máy / khuôn cùng ngày: phiếu tách theo đối tượng.
- Hai người điền cùng một ô cùng lúc: ghi nhận lần lưu sau, giữ lịch sử người / giờ.
- Mạng yếu khi chụp / gửi ảnh: báo lỗi, không mất phần đã điền trên màn hình.
- Loại bị sửa hoặc tắt giữa tháng: phiếu cũ giữ nguyên cấu trúc lúc điền.
- Ô không áp dụng (ví dụ ca đêm không chạy): có cách đánh dấu "không áp dụng".
- Hạng mục thêm giữa tháng: chỉ có từ ngày thêm.

## Yêu cầu *(bắt buộc)*

### Yêu cầu chức năng

- **FR-001**: Quản trị PHẢI tạo, sửa, sao chép, bật / tắt được các loại check sheet từ giao diện, không cần lập trình, theo cách tương tự trang cài đặt Thông báo.
- **FR-002**: Mỗi loại PHẢI khai báo được: tên, mã tài liệu, đối tượng áp dụng (máy / khuôn / line / khác), chu kỳ điền và các cột thời điểm (ngày; ngày + đêm; các khung giờ như 9h, 11h, 15h…).
- **FR-003**: Mỗi hạng mục PHẢI khai báo được: nội dung, quy cách / tiêu chuẩn, phương pháp kiểm, nhóm (phân loại), thứ tự.
- **FR-004**: Mỗi hạng mục PHẢI chọn được kiểu kết quả: (a) ký hiệu chọn sẵn (O / Δ / X / I hoặc OK / NG – danh sách tùy chỉnh), (b) số đo kèm giới hạn trên / dưới và đơn vị, (c) văn bản ngắn.
- **FR-005**: Với kiểu số đo, hệ thống PHẢI tự đánh giá OK / NG theo giới hạn và đánh dấu giá trị ngoài giới hạn.
- **FR-006**: Mỗi hạng mục PHẢI cấu hình được yêu cầu ảnh: không cần / **luôn cần** / chỉ cần khi bất thường (X, NG, Δ).
- **FR-007**: Hạng mục có yêu cầu ảnh mà thiếu ảnh PHẢI không lưu được và báo rõ mục nào thiếu.
- **FR-008**: Ảnh trong check sheet PHẢI có dấu ngày giờ như quy tắc đóng dấu ảnh (đặc tả 001), dùng chung đường lưu ảnh; dấu gồm người điền và tên loại / đối tượng thay cho mã máy – khuôn khi phù hợp.
- **FR-009**: Hạng mục PHẢI cấu hình được "bắt buộc ghi chú khi bất thường".
- **FR-010**: Mỗi lần điền PHẢI ghi người điền và giờ điền (giờ máy chủ); sửa lại PHẢI để lại lịch sử.
- **FR-011**: Phiếu đã điền PHẢI giữ nguyên cấu trúc (nội dung hạng mục, tiêu chuẩn) lúc điền, kể cả khi loại sau đó bị sửa / tắt; sửa mẫu giữa tháng chỉ áp dụng từ lúc sửa trở đi (anh Sơn chọn).
- **FR-012**: Người dùng PHẢI chọn được đối tượng bằng danh sách hoặc quét QR máy / khuôn (như các chức năng hiện có) rồi điền phiếu của ngày / ca / khung giờ hiện tại.
- **FR-013**: PHẢI có bảng tổng hợp theo tháng (hạng mục × ngày / ca / giờ), thấy ô chưa điền và ô bất thường.
- **FR-014**: Xác nhận (ký) PHẢI theo từng cột (ngày / ca / khung giờ), ghi tên + giờ; cột đã xác nhận PHẢI khóa; người điền KHÔNG được tự xác nhận cột mình điền (trừ Quản trị); cột còn thiếu hạng mục bắt buộc thì chưa xác nhận được.
- **FR-015**: Phân quyền: Quản trị tạo / sửa loại; mỗi loại tự chọn vai trò tối thiểu để điền và vai trò tối thiểu để xác nhận (anh Sơn chọn); mặc định điền = Tổ trưởng trở lên, xác nhận = Kỹ thuật trở lên. Trang cài đặt Check sheet chỉ Quản trị; quyền xem / sửa trang điền chỉnh được ở Phân quyền & tính năng như các chức năng khác.
- **FR-016**: Giao diện dùng tốt trên điện thoại; không có dòng chữ giải thích trên giao diện (nguyên tắc nền V).
- **FR-017**: Hướng dẫn sử dụng (HTML, PDF), `TINH_NANG.md`, `LICH_SU_CAP_NHAT.md`, `TIEP_TUC.md` PHẢI được cập nhật cùng gói (nguyên tắc nền VI).
- **FR-018**: Hạng mục bất thường (X / NG) hoặc check sheet quá giờ chưa điền PHẢI gửi được thông báo cho người phụ trách, dùng hệ thống thông báo hiện có (anh Sơn chọn đưa vào giai đoạn đầu).
- **FR-019** *(giai đoạn sau)*: Xuất bảng tháng ra Excel dáng giống tờ giấy hiện nay.

### Thực thể chính

- **Loại check sheet**: tên, mã tài liệu, đối tượng áp dụng, chu kỳ, bật / tắt, phiên bản.
- **Hạng mục**: thuộc một loại; nhóm, nội dung, tiêu chuẩn, phương pháp, kiểu kết quả, giới hạn, yêu cầu ảnh, yêu cầu ghi chú.
- **Phiếu**: một lần kiểm tra của một loại, cho một đối tượng, một ngày / ca; người điền, giờ điền, trạng thái xác nhận.
- **Kết quả hạng mục**: giá trị / ký hiệu, đánh giá OK / NG, ảnh, ghi chú.

## Tiêu chí thành công *(bắt buộc)*

- **SC-001**: Quản trị tạo được một loại check sheet mới (khoảng 10 hạng mục) trong dưới 10 phút, không nhờ lập trình.
- **SC-002**: Kỹ thuật viên điền xong một phiếu 10 hạng mục trên điện thoại trong dưới 3 phút (chưa tính chụp ảnh).
- **SC-003**: 100% hạng mục "cần ảnh" có ảnh (có dấu ngày giờ) khi phiếu được lưu.
- **SC-004**: 100% giá trị đo ngoài giới hạn được đánh dấu NG.
- **SC-005**: Trưởng ca nhìn bảng tháng biết ngay trong 10 giây ngày / ca nào chưa điền hoặc có mục bất thường.
- **SC-006**: Ít nhất 3 mẫu thật trong file của anh (3D5S, kiểm tra thiết bị hằng ngày, nhiệt độ bracket) tạo được bằng chính tính năng này mà không cần sửa mã.
- **SC-007**: Thông báo mục bất thường đến người nhận trong vòng 1 phút sau khi lưu.

## Giả định

- Giai đoạn đầu gồm Câu chuyện 1–4 (tạo mẫu, điền có ảnh, bảng tháng + xác nhận, thông báo); xuất Excel theo mẫu gốc làm sau.
- Ảnh dùng lại đường lưu và dấu thời gian của đặc tả 001 (lưu ngoài DB, nguyên tắc VII).
- "Line" và "CVT" là danh sách do Quản trị khai báo trong từng loại (chưa có danh mục riêng).
- Trang tính "Lịch sử thay đổi điều kiện injection" chưa nằm trong giai đoạn đầu: MES đã có tính năng Điều kiện đúc.
- Ký hiệu mặc định theo file mẫu: O = OK, Δ = chú ý, X = hỏng, I = máy dừng; Quản trị có thể đổi.
- Tuân theo nguyên tắc nền v1.0.0: thử trên `MES_THU`, đổi cấu trúc DB phải hỏi anh, cài server sau khi anh đồng ý.

## Quyết định đã chốt (anh Sơn, 23/11/2026)

1. Phạm vi giai đoạn đầu gồm cả thông báo khi bất thường / quá hạn; xuất Excel theo mẫu gốc để sau.
2. Mỗi loại tự chọn vai trò điền và vai trò xác nhận (FR-015).
3. Xác nhận theo từng cột: ngày / ca / khung giờ (FR-014).
4. Sửa mẫu giữa tháng: phiếu cũ giữ nguyên, từ lúc sửa dùng bản mới (FR-011).
5. Điền trễ: cho điền đến hết ngày hôm sau, ô điền trễ đánh dấu "bù" và ghi giờ thật; quá hạn đó chỉ Tổ trưởng trở lên điền bù kèm lý do (FR-020).
6. Ca ngày / đêm lấy từ Ca trong Danh mục; mỗi cột khai báo giờ hạn + thời gian cho phép, mặc định 60 phút (FR-021).
7. Cơ sở dữ liệu đang trong giai đoạn cài đặt: được phép thêm / đổi bảng tự do (không phải giữ tương thích).

## Trường hợp đặc biệt đã tính

| Tình huống | Cách xử lý |
|---|---|
| Ca đêm qua nửa đêm (20h → 8h) | Cột thuộc **ngày làm việc** của ngày bắt đầu ca; 1h, 3h, 5h sáng vẫn nằm trong phiếu của ngày hôm trước |
| Khung giờ không rơi vào ca nào | Quản trị chọn ca gắn cho cột; không chọn thì cột thuộc ngày dương lịch |
| Máy / khuôn / line không hoạt động hôm đó | Đánh dấu cả cột "Không áp dụng" (kèm lý do ngắn), không tính quá hạn; máy dừng dùng ký hiệu I nếu mẫu có |
| Nhiều máy cùng một mẫu | Mỗi đối tượng một phiếu riêng mỗi ngày; bảng tháng lọc theo đối tượng; danh sách đối tượng cần điền khai báo trong mẫu (tất cả máy hoặc chọn máy) |
| Khuôn không gắn máy | Mẫu gắn khuôn chọn khuôn trực tiếp; mẫu gắn máy tự gợi khuôn đang lắp để ghi vào phiếu |
| Số đo ngoài giới hạn | Đánh NG, màu đỏ; giới hạn có thể một phía (≥ x hoặc ≤ y) hoặc hai phía (x ± y); giá trị nhập có số thập phân; nhập sai kiểu (chữ) báo lỗi ngay |
| Hạng mục không có tiêu chuẩn số | Chỉ ký hiệu / văn bản; không tự đánh giá |
| Hạng mục chọn "Δ" (chú ý) | Mẫu cấu hình Δ có tính là bất thường để bắt ảnh / ghi chú / thông báo hay không |
| Nhiều ảnh cho một hạng mục | Cho tối đa 3 ảnh mỗi hạng mục / cột; ảnh bắt buộc thì cần ít nhất 1 |
| Mất mạng hoặc ảnh gửi lỗi giữa chừng | Giữ nguyên phần đã nhập trên màn hình, báo lỗi, bấm lưu lại; không lưu nửa vời (lưu cả cột hoặc không) |
| Hai người điền cùng cột cùng lúc | Lưu sau ghi đè nhưng cả hai lần đều có trong lịch sử (người, giờ, giá trị cũ → mới) |
| Sửa ô đã điền (chưa xác nhận) | Người điền hoặc cấp trên sửa được; ghi lịch sử; ô sửa muộn đánh dấu |
| Cột đã xác nhận | Khóa; chỉ Quản trị mở khóa, ghi nhật ký người mở và lý do |
| Thêm / bớt / đổi hạng mục giữa tháng | Tạo phiên bản mẫu mới; các ngày trước giữ phiên bản cũ; bảng tháng gộp theo hạng mục (khóa định danh hạng mục), hạng mục bị bỏ hiện mờ ở các ngày đã có dữ liệu |
| Xóa loại có phiếu | Không xóa; chỉ tắt; loại chưa có phiếu mới được xóa hẳn |
| Máy / khuôn bị ngưng sử dụng sau này | Phiếu cũ vẫn hiện đúng tên lúc điền |
| Đổi giờ hạn của cột | Áp dụng cho ngày từ lúc sửa; ngày cũ không bị tính quá hạn lại |
| Quên điền cả ngày | Có thông báo quá hạn; điền bù theo mục 5; ô trống sau khi hết hạn bù hiện "Không điền" trên bảng tháng |
| Thông báo trùng lặp | Một sự cố (một hạng mục X / một cột quá hạn) chỉ báo một lần, nhắc lại theo cài đặt, tự hết khi đã xử lý (như thông báo hiện có); giờ yên lặng dùng chung cài đặt Thông báo |
| Ảnh quá cũ | Dọn sau 3 năm như ảnh bộ đếm; bản ghi giữ lại, ghi "ảnh đã dọn" |
| Điện thoại không có camera / từ chối quyền | Dùng "App camera" hoặc chọn ảnh có sẵn như màn Shot khuôn; vẫn qua đường đóng dấu của máy chủ |
| Mẫu cùng hạng mục dài (30+) | Điền theo nhóm gập mở; nút "Tất cả OK" cho các mục chưa chọn; không cần cuộn mất vị trí |
| Người điền sai đối tượng | Sửa được trước khi xác nhận; đổi đối tượng ghi lịch sử |

- **FR-020**: Điền trễ PHẢI cho phép đến hết ngày làm việc kế tiếp; ô điền trễ đánh dấu "bù" kèm giờ thật; quá thời hạn đó chỉ Tổ trưởng trở lên điền bù và bắt buộc ghi lý do.
- **FR-021**: Cột thời điểm PHẢI khai báo được: nhãn, ca (từ Danh mục Ca), giờ hạn và thời gian cho phép trễ (mặc định 60 phút); ca đêm qua nửa đêm thuộc ngày bắt đầu ca.
- **FR-022**: Quản trị PHẢI đánh dấu được "Không áp dụng" cho cả cột của một phiếu (cùng Tổ trưởng trở lên, kèm lý do); cột này không tính quá hạn và không báo thiếu.
- **FR-023**: Loại đã có phiếu KHÔNG được xóa, chỉ tắt; mở khóa cột đã xác nhận chỉ Quản trị và ghi nhật ký.
- **FR-024**: Mỗi hạng mục PHẢI chỉ định được Δ có tính là bất thường hay không (ảnh, ghi chú, thông báo).
- **FR-025**: Ảnh PHẢI được tải lên riêng từng ảnh ngay khi chụp (máy chủ đóng dấu, lưu, trả mã ảnh chờ); lệnh lưu cột chỉ tham chiếu mã ảnh và PHẢI lưu cả cột hoặc không lưu gì (nguyên tử).
- **FR-026**: Một cột chỉ được điền từ (hạn − 120 phút, chỉnh được theo cột) trở đi; khi mở phiếu hệ thống chọn sẵn cột chưa điền gần hạn nhất; cột sau nửa đêm (ví dụ 1h, 3h) thuộc ngày làm việc hôm trước.
- **FR-027**: Nếu một ô đã bị người khác sửa trong lúc người dùng đang mở phiếu, hệ thống PHẢI báo xung đột và cho chọn giữ giá trị nào.
- **FR-028**: Quản trị không đổi được loại đối tượng của mẫu đã có phiếu; mẫu bị giới hạn kích thước (≤ 12 cột, ≤ 120 hạng mục).

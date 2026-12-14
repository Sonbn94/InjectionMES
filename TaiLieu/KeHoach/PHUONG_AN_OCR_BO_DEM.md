# PHƯƠNG ÁN – Đọc số bộ đếm shot khuôn từ ảnh (OCR) – bản 2 (19/11/2026, anh Sơn: ĐỂ SAU)

Nối tiếp `PHUONG_AN_SHOT_KHUON.md` mục 7. Gói shot khuôn đã cài (18/11): kỹ thuật chụp ảnh bộ đếm + nhập tay số. Phương án này **tự điền sẵn số đọc từ ảnh**, kỹ thuật chỉ nhìn lại rồi bấm Lưu.
Bản 1 (18/11) đề xuất dùng Windows OCR; đo thử ngày 19/11 trên ảnh thật cho thấy **không dùng được** (mục 2) → bản này đổi cách đọc.

## 1. Nguyên tắc (giữ như bản 1)
- OCR **chỉ gợi ý, không bao giờ tự lưu**: người chụp luôn nhìn số và bấm Lưu (sửa được). Ảnh vẫn là bằng chứng.
- So với **số dự kiến** (lần trước + shot máy đếm) để chọn kết quả và cảnh báo khi nghi ngờ.
- Mỗi lần ghi lưu kết quả OCR cạnh số người nhập → tự đo được % đúng, có dữ liệu để cải tiến.
- Chạy trên server, offline là chính; gửi ảnh ra ngoài chỉ khi anh cho phép (mục 4, cách C).

## 2. Đo thử trên ảnh thật (19/11/2026)
Hiện có **2 ảnh thật** (khuôn #14 SM-A186B CAMERA DECO LOWER, 18/11) trong `E:\MES_AnhBoDem`.

| Phát hiện | Ý nghĩa |
|---|---|
| Bộ đếm là **ShotLine "Mold Sensor" 2nd Gen**: màn **LCD 7 đoạn**, chữ đen nền xanh nhạt, 6 chữ số (ảnh 1 hiện "000148…"), bên phải có **tem QR riêng** (số serial `CSC2621J80096`) | Mọi bộ đếm cùng 1 kiểu → làm bộ đọc riêng cho đúng kiểu này được |
| **Windows OCR** trên vùng cắt rất rõ của ảnh 1 → trả "ILJ(3i$" / rỗng (6 cách xử lý ảnh) | **Bỏ cách A** – Windows OCR không đọc được chữ số 7 đoạn |
| **jsQR** (đã có trong web) đọc được QR **bảng tên khuôn** = mã tài sản `J46657` ở **cả 2 ảnh** (kể cả ảnh lóa) | Ảnh tự nhận ra khuôn – kiểm chéo với khuôn đang chọn |
| jsQR đọc được **QR của bộ đếm** ở ảnh 1 (phóng ×2); màn LCD nằm ngay bên trái QR, rộng ≈ 2,6 lần QR | Từ vị trí QR → **tự cắt đúng vùng số**, không cần người khoanh |
| Ảnh 2 **lóa đèn** che hết màn LCD; QR bộ đếm quá nhỏ, không đọc được | Phải xử lý **lúc chụp** (kiểm tra lóa, chụp gần, nghiêng máy) – không thuật toán nào đọc được số bị lóa che mất |
| Số đã nhập (4533, 4666) **không khớp** màn hình (~000148x) | 3 dòng 18/11 của `admin` là nhập thử → cần xóa trước khi dùng làm dữ liệu chuẩn |

## 3. Cách làm mới – 4 khâu
### 3.1 Chụp đúng ngay từ đầu (quan trọng nhất)
Chế độ camera "Chụp bộ đếm" (đã có khung ngắm khi mở web bằng https://…:8443) được nâng cấp:
- Khung ngắm vẽ **đúng hình bộ đếm ShotLine**: ô màn số + ô QR bên phải. Hướng dẫn: "Đưa máy gần, màn số + QR nằm trong khung, nghiêng nhẹ để tránh lóa".
- Trong lúc ngắm, web **đọc QR bộ đếm liên tục** (jsQR, ~5 lần/giây): thấy QR → biết vị trí màn số → đo **lóa** (tỉ lệ điểm ảnh trắng cháy trong vùng số) và **độ nét**. Khung chuyển **xanh** khi đạt → tự chụp hoặc bấm chụp; còn **đỏ** kèm câu nhắc ("Lóa – nghiêng máy", "Mờ – giữ yên", "Lại gần hơn").
- Lưu kèm ảnh: serial bộ đếm, vùng màn số (`CropBox`), chỉ số lóa/nét.
- Mở web bằng HTTP (không có khung ngắm): vẫn chụp như hiện nay, server tự tìm QR trong ảnh (chậm hơn, kém chắc hơn).

### 3.2 Nhận diện bộ đếm ↔ khuôn
- Cột mới `Mold.CounterSerial`. Lần đầu quét QR bộ đếm của khuôn chưa có serial → hỏi "Gán bộ đếm CSC… cho khuôn …?" (Tổ trưởng trở lên), giống cách gán mã tài sản hiện nay.
- Từ đó, chụp bộ đếm có serial khác khuôn đang chọn → **cảnh báo** "Bộ đếm này thuộc khuôn …" (chống chụp nhầm khuôn, phát hiện bộ đếm bị chuyển sang khuôn khác / thay mới → gợi ý đánh dấu "Bộ đếm đã thay").

### 3.3 Đọc số
| Cách | Mô tả | Chọn |
|---|---|---|
| **B. Bộ đọc 7 đoạn riêng** (C# trên server, `CounterOcr.cs`) | Cắt màn số theo vị trí QR → nắn thẳng, cân sáng → tìm hàng chữ số → chia 6 ô → đo 7 nét mỗi ô (sáng/tối) → tra bảng ra chữ số. Độ tin = độ tương phản các nét + khớp số dự kiến. Chữ số cuối đang đổi: chọn giá trị gần số dự kiến | **Chính** – offline, miễn phí, < 0,5 s, chỉ cần vài chục ảnh để chỉnh |
| **C. AI nhìn ảnh – Claude Haiku 5.5** (`claude-haiku-5-5`) | Chỉ gửi **ảnh màn số đã cắt** (~300×120 px, không có người / bảng tên), hỏi "dãy số trên màn LCD". Gọi khi B không chắc hoặc lệch số dự kiến | **Dự phòng, bật/tắt** – cần internet + khóa API. Chi phí: giá $0,10 / 1 triệu token vào, $0,50 / 1 triệu token ra; mỗi ảnh ~ 150 token vào + ~ 10 token ra ≈ **$0,00002** → 60 ảnh/ngày ≈ **$0,04 / tháng (~1.000 đ)** |
| A. Windows OCR | Đã đo: không đọc được 7 đoạn | Bỏ |
| Tesseract + bộ học 7 đoạn | Phải cài thêm, không hơn B với 1 kiểu bộ đếm | Không làm |

### 3.4 Gợi ý trên web
Ô "Số đếm khuôn" **điền sẵn**, nền vàng, kèm ảnh màn số phóng to:
- Khớp số dự kiến → "Đọc từ ảnh – kiểm tra rồi Lưu".
- Lệch nhiều / độ tin thấp → viền đỏ "Không chắc – nhìn kỹ bộ đếm".
- Không đọc được → để trống, nhập tay như hiện nay.

## 4. Thử hỏi nhà cung cấp trước (có thể khỏi cần OCR)
ShotLine "Mold Sensor 2nd Gen" có QR + số serial riêng → **có thể** có ứng dụng / cổng dữ liệu (Bluetooth, NFC hoặc máy chủ của hãng / của Samsung) để lấy số shot trực tiếp. Em **chưa xác minh** được. Nếu lấy được → MES đọc thẳng số, chính xác 100 %, không cần chụp. Đề nghị anh hỏi nhà cung cấp khuôn / bên Samsung (SEVT) song song với bước 1.

## 5. Dữ liệu (`Database\23_OcrBoDem.sql`, chạy lại nhiều lần không sao)
- `dbo.Mold`: `CounterSerial varchar(40) NULL` (không trùng giữa các khuôn).
- `dbo.MoldCounter`: `CounterSerial`, `CropBox varchar(40)`, `Glare decimal(4,3)`, `Sharp decimal(6,1)`, `OcrValue bigint`, `OcrConfidence decimal(4,3)`, `OcrEngine varchar(10)` (`seg7` / `cloud`), `OcrMs int`. "OCR đúng" = `OcrValue = CounterValue`.
- View `vw_OcrAccuracy`: theo tuần / khuôn / cách đọc: số lần, % đúng, % sửa tay.

## 6. Đề xuất triển khai
| Bước | Việc | Khi nào | Kết quả |
|---|---|---|---|
| **1. Chụp chuẩn + gán bộ đếm** | 3.1 + 3.2 + SQL 23 (phần serial, CropBox, lóa/nét). Xóa 3 dòng nhập thử 18/11 | **Làm ngay** (~1 ngày), gói `…_chup_bo_dem` | Ảnh rõ, có vùng số + serial; bộ đếm gắn với khuôn; dữ liệu có nhãn đúng |
| **2. Bộ đọc 7 đoạn + đo thử** | `CounterOcr.cs` + công cụ đo trên toàn bộ ảnh đã có (so với số người nhập), xuất CSV % đúng | Khi có **≥ 50 ảnh đạt** (~1–2 tuần với ~10 lần thay khuôn/tuần + đọc kiểm tra) | Biết % đúng thực tế |
| **3. Gợi ý trên web** | 3.4 + lưu kết quả OCR mỗi lần ghi; ô "OCR đúng x %" ở trang Shot khuôn | Ngay sau bước 2 nếu ≥ 90 % | Kỹ thuật chỉ kiểm tra + Lưu |
| **4. Dự phòng Haiku** (tùy chọn) | Bật C khi B < 90 % hoặc không chắc | Nếu anh duyệt | Nâng % đúng với ảnh khó |
| **5. Theo dõi** | Xem % đúng sau 1 tháng; chỉnh ngưỡng | +1 tháng | — |

**Mục tiêu chấp nhận**: ≥ 90 % ảnh "khung xanh" đọc đúng cả 6 số; trả kết quả < 2 s; không có số sai nào được lưu mà người dùng không thấy cảnh báo.

**Muốn tăng tốc lấy ảnh**: nhờ kỹ thuật dùng "Đọc kiểm tra" ở trang Shot khuôn chụp bộ đếm các khuôn đang chạy (mỗi khuôn 1–2 ảnh, nhập đúng số) – 1 buổi có thể đủ 50 ảnh.

## 7. Cần anh Sơn chốt
1. Làm **bước 1 ngay** (chụp chuẩn + gán serial bộ đếm) không?
2. Mọi khuôn đều dùng bộ đếm **ShotLine 2nd Gen** hay còn loại khác (cơ khí, hãng khác)?
3. Cho phép **dự phòng Claude Haiku** (gửi ảnh màn số đã cắt ra ngoài, cần khóa API công ty) không?
4. Xóa 3 dòng shot khuôn nhập thử ngày 18/11 (`admin`, khuôn #14) không?
5. Anh hỏi được nhà cung cấp / Samsung về cách lấy dữ liệu trực tiếp từ ShotLine không (mục 4)?

## 8. Lịch sử quyết định
- 18/11/2026 (bản 1): anh chốt **đợi ảnh thật** (≥ 150 ảnh) rồi mới đo thử.
- 19/11/2026 (bản 2): anh yêu cầu làm phương án + đề xuất triển khai; đo thử trên 2 ảnh thật → bỏ Windows OCR, chuyển sang bộ đọc 7 đoạn định vị bằng QR bộ đếm; đề xuất làm "chụp chuẩn" trước để có ảnh tốt.
- 19/11/2026: anh trả lời **"Để sau"** – chưa làm bước 1; các câu mục 7 còn mở.
- 19/11/2026 (sau): anh yêu cầu **lưu ảnh bộ đếm để lấy dữ liệu huấn luyện mô hình offline** → làm xong phần thu dữ liệu (gói `2026-11-19e_du_lieu_ocr_tem_qr_may`): web tự cắt vùng số theo tem QR bộ đếm, lưu `_so.jpg` + serial + lóa/nét; bộ đếm cơ khoanh tay; xuất bộ dữ liệu bằng `CongCu\XUAT_DU_LIEU_OCR.bat`. Chưa làm bộ đọc số.
  Phát hiện từ 6 ảnh thật: có **ít nhất 4 loại bộ đếm** – ShotLine Mold Sensor 2nd Gen (LCD 7 đoạn + QR), Samsung "Digital Shot Counter" S-GTM (LCD 7 đoạn + QR, màn số cao hơn tem), PRACTICABLE và PROGRESSIVE (bánh xe số cơ, 7 chữ số, không QR). → Mô hình phải đọc được cả 7 đoạn lẫn bánh xe số; bộ đọc 7 đoạn tự viết (mục 3.3 B) chỉ đủ cho 2 loại LCD.

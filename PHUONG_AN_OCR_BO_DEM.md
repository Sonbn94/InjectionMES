# PHƯƠNG ÁN – Đọc số bộ đếm shot khuôn từ ảnh (OCR) (18/11/2026, chờ anh Sơn duyệt)

Nối tiếp `PHUONG_AN_SHOT_KHUON.md` mục 7. Gói shot khuôn (`2026-11-18o_shot_khuon`) đã có chụp ảnh + nhập tay số đếm; phương án này **tự điền sẵn số đọc từ ảnh**, kỹ thuật chỉ kiểm tra rồi bấm lưu.

## 1. Nguyên tắc
- OCR **chỉ gợi ý**, không bao giờ tự lưu: người chụp luôn nhìn số và xác nhận (có thể sửa). Ảnh vẫn là bằng chứng như hiện nay.
- Chạy **trên server, không cần internet, không cài thêm phần mềm** ở giai đoạn đầu.
- Tận dụng thứ đã có: **số dự kiến** (số lần trước + shot máy đếm, API `/api/moldcounter/expect`) dùng để chọn kết quả OCR đúng và báo khi nghi ngờ.
- Mỗi lần ghi đều lưu kết quả OCR cạnh số người nhập → **tự có bộ dữ liệu đo độ chính xác** và để cải tiến sau.

## 2. Đã kiểm tra trên server (18/11/2026)
| Hạng mục | Kết quả |
|---|---|
| Windows OCR (`Windows.Media.Ocr`, có sẵn trong Windows 10) | **Có**, ngôn ngữ `en-US`, đủ đọc chữ số |
| Tesseract | Chưa cài |
| Python / Node | Không có (đúng như TIEP_TUC) |
| Internet ra ngoài | Có (gọi tới được api.anthropic.com) |
| Ảnh bộ đếm thật | **Chưa có** – gói shot khuôn chưa cài, `E:\MES_AnhBoDem` chưa tồn tại |

## 3. Loại bộ đếm cần đọc
- **Cơ khí kiểu bánh xe số** (phổ biến nhất trên khuôn): số trắng trên nền đen hoặc ngược lại, 6–8 chữ số, có kính che, hay **bám dầu, lóa đèn**; chữ số cuối có thể **đang lăn giữa 2 số**.
- **Điện tử màn LCD 7 đoạn**: chữ số dạng 7 nét, OCR thông thường đọc kém hơn.
- Cần anh xác nhận nhà máy dùng loại nào là chính (mục 9).

## 4. Các cách đọc đã cân nhắc
| Cách | Ưu | Nhược | Dùng khi |
|---|---|---|---|
| **A. Windows OCR trên server** (MesWeb gọi thẳng) | Có sẵn, miễn phí, offline, nhanh (< 1 s), không cài gì | Chữ số 7 đoạn và ảnh lóa đọc kém; cần xử lý ảnh trước | **Giai đoạn 1 – mặc định** |
| B. Tesseract trên server | Offline, giới hạn chỉ chữ số, có bộ học riêng cho 7 đoạn | Phải cài + đóng gói thêm ~30 MB; với số bánh xe không hơn A nhiều | Nếu A kém với **LCD 7 đoạn** |
| C. AI nhìn ảnh qua mạng (Claude Haiku) | Chính xác nhất với ảnh nghiêng, lóa, bẩn, số đang lăn | Cần internet + khóa API; phí rất nhỏ (~vài chục đồng/ảnh, ~60 ảnh/ngày); ảnh gửi ra ngoài | **Dự phòng** khi A không chắc (tùy anh duyệt) |
| D. OCR trên điện thoại (Tesseract.js) | Server không phải làm gì | Tải ~10 MB, chậm trên máy yếu, khó cập nhật | Không chọn |
| E. Tự huấn luyện mô hình riêng | Chính xác cao nhất về lâu dài | Cần hàng nghìn ảnh có nhãn + công cụ huấn luyện | Xem lại sau 1 năm dữ liệu |

**Đề xuất: A làm chính, C làm dự phòng có thể bật/tắt; B chỉ khi thực tế nhiều bộ đếm LCD.**

## 5. Luồng trên điện thoại (Thay khuôn / Đọc kiểm tra / Ghi bảo dưỡng)
1. Bấm 📷 chụp bộ đếm → ảnh thu nhỏ như hiện nay (1600 px, JPEG 0.85).
2. **Khoanh vùng số** (mới): hiện ảnh vừa chụp với một khung chữ nhật ở giữa, kéo/co khung cho ôm dãy số → bấm "Đọc số". Có thể bỏ qua (gửi cả ảnh). Khung khoanh giúp OCR đúng hơn rất nhiều và được lưu lại để dùng về sau.
3. Gửi `POST /api/moldcounter/ocr` → trong ~1 giây ô "Số đếm khuôn" được **điền sẵn**, nền vàng, ghi chú *"Đọc từ ảnh – kiểm tra lại"* kèm ảnh cắt vùng số phóng to để so.
4. Ba trường hợp:
   - Khớp số dự kiến (trong ngưỡng lệch 2 % / 50 shot): điền sẵn, chỉ cần bấm Lưu.
   - Đọc được nhưng lệch nhiều / độ tin thấp: điền sẵn + cảnh báo đỏ *"Không chắc – nhìn kỹ bộ đếm"*.
   - Không đọc được: để trống, nhập tay như hiện nay.
5. Người dùng sửa số → ghi nhận là "OCR sai" (để thống kê), không cần làm thêm gì.

## 6. Xử lý trên server (`src\MesWeb\CounterOcr.cs`, mới)
1. Nhận ảnh JPEG (data URL như `SavePhoto`) + vùng khoanh (x, y, w, h theo tỉ lệ) + `moldId`, `expected`.
2. **Xử lý ảnh** bằng `System.Drawing` (có sẵn .NET 4.8): cắt vùng → phóng to để chữ cao ~60–100 px → xám → tăng tương phản / cân bằng sáng → tạo thêm **bản đảo màu** (số trắng nền đen) và 2–3 mức ngưỡng.
3. Chạy Windows OCR trên mỗi bản (song song, tổng < 1 s), lấy các dãy chữ số; sửa nhầm thường gặp (`O/D→0`, `I/l→1`, `S→5`, `B→8`, `Z→2`), bỏ khoảng trắng giữa các số.
4. **Chọn kết quả**: ưu tiên dãy có đúng số chữ số của bộ đếm (nếu khai báo), nhiều bản cùng ra một số, và **gần số dự kiến nhất**. Chữ số cuối đang lăn: nếu hai cách đọc chỉ khác chữ số cuối thì chọn cái gần số dự kiến.
5. Trả về `{ value, confidence (0–1), candidates[], engine, ms, cropJpeg }`. Độ tin = đồng thuận giữa các bản + độ tin của Windows OCR + khoảng cách tới số dự kiến.
6. (Tùy chọn, mục C) Nếu độ tin < ngưỡng và bật `OcrCloud=1` trong `MesWeb.exe.config`: gửi **ảnh đã cắt** (nhỏ, không có người) tới Claude Haiku, chỉ hỏi "dãy số trên bộ đếm là gì", thời gian chờ tối đa 5 s; lỗi mạng thì bỏ qua, giữ kết quả A.
- Windows OCR gọi từ .NET 4.8 qua tham chiếu `Windows.winmd` + `System.Runtime.WindowsRuntime` (không cần NuGet). Dịch vụ chạy tài khoản hệ thống vẫn dùng được – sẽ thử bằng bản `bin\ThuWeb` trước.

## 7. Dữ liệu (`Database\23_OcrBoDem.sql`, chạy lại nhiều lần không sao)
- Thêm cột `dbo.MoldCounter`: `OcrValue bigint NULL`, `OcrConfidence decimal(4,3) NULL`, `OcrEngine varchar(20) NULL` (`win` / `tess` / `cloud`), `OcrMs int NULL`, `CropBox varchar(40) NULL` (vùng khoanh). "OCR đúng" = `OcrValue = CounterValue`.
- Thêm cột `dbo.Mold`: `CounterDigits tinyint NULL` (số chữ số của bộ đếm), `CounterType varchar(10) NULL` (`Mech` / `LCD`) – sửa ở Danh mục → Khuôn, không bắt buộc.
- View `vw_OcrAccuracy`: theo tuần / theo khuôn / theo cách đọc: số lần, % đúng, % sửa tay, thời gian TB.

## 8. Các bước làm
| Bước | Việc | Kết quả |
|---|---|---|
| **0. Thu ảnh** | Cài gói `2026-11-18o_shot_khuon`, dùng 2–4 tuần. Ảnh + số nhập tay = bộ mẫu có nhãn sẵn | ≥ 150 ảnh thật, đủ các loại bộ đếm |
| **1. Đo thử (không đụng web)** | Công cụ dòng lệnh `CongCu\OcrThu.exe`: chạy OCR trên toàn bộ `E:\MES_AnhBoDem`, so với `CounterValue` trong DB, xuất CSV + tỉ lệ đúng theo loại bộ đếm. Có thể thử ngay với vài ảnh anh chụp trước | Biết A đúng bao nhiêu % → quyết B/C |
| **2. Gói OCR** | SQL 21 + `CounterOcr.cs` + API `/api/moldcounter/ocr` + khung khoanh vùng & điền sẵn trong `app.js`; bật/tắt bằng chức năng `ocr` trong Phân quyền | Gói `CapNhat\…_ocr_bo_dem` |
| **3. Theo dõi** | Thêm ô "OCR đúng x %" ở trang Shot khuôn; xem lại sau 1 tháng | Chỉnh xử lý ảnh / bật C nếu cần |

**Mục tiêu chấp nhận**: ≥ 90 % ảnh có khoanh vùng đọc đúng toàn bộ số; trả kết quả < 2 s; không có trường hợp số sai được lưu mà người dùng không thấy cảnh báo (nhờ so số dự kiến).

## 9. Cần anh Sơn chốt
1. Bộ đếm trên khuôn chủ yếu là **cơ khí bánh xe số** hay **LCD điện tử**? Bao nhiêu chữ số? Gửi giúp 5–10 ảnh chụp thử (mỗi loại) để em đo bước 1 sớm.
2. Có cho **gửi ảnh vùng số ra ngoài (Claude API)** làm dự phòng không? Nếu có cần khóa API của công ty.
3. Có bắt **khoanh vùng số** sau khi chụp không, hay để tùy (đề xuất: hiện sẵn, cho bỏ qua)?
4. Làm ngay bước 1 với ảnh anh gửi, hay đợi dùng gói shot khuôn 2–4 tuần lấy ảnh thật rồi mới làm?

## 10. Anh Sơn đã chốt (18/11/2026)
- Câu 4: **đợi ảnh thật** từ gói shot khuôn (dùng 2–4 tuần, ≥ 150 ảnh) rồi mới làm bước 1 (đo thử). Câu 1–3 trả lời khi có ảnh.

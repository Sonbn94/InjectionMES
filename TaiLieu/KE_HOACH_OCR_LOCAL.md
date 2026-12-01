# KẾ HOẠCH – OCR LOCAL đọc số bộ đếm shot khuôn (chỉ dẫn cho AI thực hiện)

> Lập 01/12/2026 (Claude, anh Sơn yêu cầu). **Trạng thái: CHỜ ĐỦ DỮ LIỆU** – bắt đầu khi cổng 0 (mục 2) đạt.
> Đọc kèm: `PHUONG_AN_OCR_BO_DEM.md` (bản 2, 19/11 – kiểu bộ đếm, định vị bằng QR), `LICH_SU_CAP_NHAT.md` gói 12-01f…j, `CLAUDE.md` (quy trình 5 bước, giao Hydrogen, kiểm tra 8099 bắt buộc).
> Người làm: Kỹ sư trưởng (Claude) lập đặc tả, Hydrogen viết code C#/JS; script Python trong mục 5 Claude được tự viết (công cụ ngoài MES, không thuộc sản phẩm .NET).

## 1. Vì sao & quyết định đã chốt (01/12/2026)
- Hiện OCR dùng **Gemini API** (gói 12-01j): model chính `gemini-3.1-flash-lite-preview`, ảnh `mediaResolution=medium` ≈ 830 token vào + ~60 ra ≈ **0,0005–0,0009 USD/ảnh**; 20–30 ảnh/ngày → **dưới 1 USD/tháng**. Key đã bật thanh toán, có trần `moldOcrBudgetUsd`, xoay vòng key × model khi lỗi.
- ⇒ OCR local **không nhằm tiết kiệm tiền** mà để: đọc được khi **mất Internet / Google lỗi / hết hạn mức**, nhanh hơn (< 1 s), không gửi ảnh ra ngoài.
- Đo trên 14 ảnh thật (01/12): lite·medium 14/14 · 3-flash·high 12/14 (hay bỏ chữ số cuối) · **Windows OCR 3/14** (không đọc được LCD 7 đoạn) · máy chủ **i7-7700 4 nhân, 32 GB RAM, KHÔNG GPU**, Python 3.13 có sẵn.
- **Phương án chốt: LAI (hybrid) – local đọc trước, Gemini dự phòng.** Local chỉ được dùng kết quả khi đủ tự tin **và** qua 3 quy tắc kiểm tra sẵn có (đủ chữ số `moldOcrDigits`, không nhỏ hơn lần trước, không lệch ước tính). Ngược lại gọi Gemini như hiện nay.

## 2. Cổng 0 – điều kiện bắt đầu (AI tự kiểm tra trước khi làm)
Chạy trên DB `MES` (chỉ đọc):
```sql
SELECT CASE WHEN CounterSerial LIKE 'CSC%' THEN 'LCD ShotLine' WHEN CounterSerial LIKE 'DX%' THEN 'PROGRESSIVE (cơ)' ELSE 'Chưa rõ' END AS Loai,
       COUNT(*) AS SoAnh, SUM(CASE WHEN ISJSON(Geo) = 1 AND JSON_QUERY(Geo, '$.box') IS NOT NULL THEN 1 ELSE 0 END) AS CoBox
FROM dbo.vw_OcrDataset WHERE CropFile IS NOT NULL AND NhanTinCay = 1
GROUP BY CASE WHEN CounterSerial LIKE 'CSC%' THEN 'LCD ShotLine' WHEN CounterSerial LIKE 'DX%' THEN 'PROGRESSIVE (cơ)' ELSE 'Chưa rõ' END;
```
Đạt khi: **tổng ≥ 500** ảnh nhãn tin cậy có ảnh cắt `_so.jpg`, và **mỗi kiểu bộ đếm có mặt trong xưởng ≥ 150** (01/12: 93 ảnh – LCD 47, cơ 3, chưa rõ 43; chỉ 14 ảnh có `box` vì Gemini mới lưu tọa độ từ 30/11 – khâu đọc số chỉ cần ảnh cắt, khâu tìm vùng số cần ≥ 300 ảnh có `box`, nếu chưa đủ thì giai đoạn đầu chỉ chạy local khi web gửi kèm ảnh cắt). Thiếu ảnh bộ đếm cơ → báo anh Sơn nhắc công nhân, hoặc chỉ bật local cho kiểu đủ dữ liệu. Chưa đạt → ghi số liệu vào `TIEP_TUC.md`, dừng.

## 3. Kiến trúc đích
```
Điện thoại chụp ảnh ─► POST /api/moldcounter/ocr (MoldTagOcr.CounterOcr)
   ├─ moldOcrLocalMode = off    → như hiện nay (Gemini xoay vòng)
   ├─ moldOcrLocalMode = shadow → gọi Gemini như cũ + chạy local song song, chỉ GHI LOG so sánh (không ảnh hưởng người dùng)
   └─ moldOcrLocalMode = first  → chạy local (≤ moldOcrLocalTimeoutSec)
          conf ≥ moldOcrLocalMinConf  VÀ không có warn  → trả kết quả local (Geo.src = "local", không tốn API)
          ngược lại                                     → gọi Gemini (RecognizeLogged) như hiện nay
```
Bộ local gồm 2 khâu chạy trên CPU bằng **onnxruntime** (Python):
1. **Tìm vùng số** trong ảnh 900 px: ưu tiên ảnh cắt sẵn từ web (tham số `crop` khi có QR bộ đếm), nếu không có → mô hình phát hiện nhỏ.
2. **Đọc dãy số** trên ảnh cắt: mô hình CRNN + CTC (nhận dạng chuỗi số 0–9).

## 4. Chọn mô hình (đã cân nhắc giấy phép + CPU không GPU)
| Khâu | Lựa chọn khuyến nghị | Thay thế / thử trước | KHÔNG dùng |
|---|---|---|---|
| Đọc số (chính) | **CRNN nhỏ + CTC tự huấn luyện** (PyTorch CPU → xuất ONNX, chạy onnxruntime – MIT). Ảnh xám 48×192, ~1–3 triệu tham số, suy luận < 30 ms | **PaddleOCR PP-OCRv5 mobile rec** (Apache-2.0): thử zero-shot trước, fine-tune nếu ≥ 80% ngay từ đầu, xuất ONNX bằng paddle2onnx | Windows OCR (3/14) |
| Thử zero-shot nhanh | **Florence-2-base** (MIT, 0,23 tỉ tham số, tác vụ `<OCR>` trên ảnh cắt, ~1–3 s CPU) | `ssocr`-kiểu xử lý 7 đoạn cổ điển cho LCD | – |
| Tìm vùng số | Nhãn có sẵn: **`Geo.box`** (Gemini trả, 0..1000 theo ảnh gửi API) + ảnh cắt `_so.jpg`. Mô hình: **PP-PicoDet** (Apache-2.0) xuất ONNX, hoặc dùng QR bộ đếm làm mốc như bản 2 | Bỏ khâu này nếu web luôn gửi được ảnh cắt | **Ultralytics YOLO (AGPL-3.0)** – rủi ro giấy phép cho phần mềm nội bộ chạy dịch vụ web |
| AI tổng quát chạy local | – | – | **Ollama + Qwen2.5-VL 3B/7B, LLaVA…**: không GPU → ước tính 30–90 s/ảnh, quá chậm cho công nhân |

Gợi ý mặc định cho AI: **làm CRNN tự huấn luyện**; chỉ chuyển sang PaddleOCR fine-tune nếu sau bước 5.4 CRNN < 97% trên tập thử.

## 5. Các bước thực hiện (AI làm theo thứ tự, mỗi bước ghi kết quả vào `TIEP_TUC.md`)
**Quy ước thư mục**: script ở `CongCu\OcrLocal\` (commit); dữ liệu + mô hình + venv ở **`D:\MES_OcrLocal\`** (KHÔNG commit, không nằm trong repo). Không chép ảnh ra ngoài server, không gửi ảnh cho dịch vụ mới nào.

5.1 **Môi trường**: `python -m venv D:\MES_OcrLocal\.venv`; cài cố định phiên bản: `numpy`, `opencv-python-headless`, `onnxruntime`, `torch` (bản CPU), `onnx`; ghi `CongCu\OcrLocal\requirements.txt`. Kiểm tra `onnxruntime` chạy được trên Python 3.13 (nếu không → cài Python 3.12 riêng trong `D:\MES_OcrLocal\py312`).

5.2 **Xuất dữ liệu** (`xuat_du_lieu.py`): đọc `dbo.vw_OcrDataset` (Windows auth, chỉ SELECT) hoặc CSV `GET /api/moldcounter/dataset`; ảnh gốc tại `D:\MES_Anh\<PhotoFile>`, ảnh cắt `D:\MES_Anh\<CropFile>`. Mỗi mẫu: `crop`, `photo`, `label` = `CounterValue` đệm số 0 bên trái tới số chữ số hiển thị (độ dài `Geo.ocrRaw` nếu có, ngược lại `moldOcrDigits` = 7), `box`, `serial`, `glare`, `moldId`, `readAt`.
   - Loại: `NhanTinCay = 0`, `Glare > 0,3`, ảnh cắt không tồn tại, `IsReset = 1` ở lần đầu sau reset nếu nhãn nghi ngờ.
   - **Chia tập theo khuôn + ngày** (tránh lẫn ảnh gần giống nhau): train 70% / val 15% / **test 15% đóng băng** (ghi danh sách Id vào `D:\MES_OcrLocal\test_ids.txt`, không bao giờ dùng để huấn luyện).
   - Tự xem nhanh 50 ảnh cắt ngẫu nhiên + nhãn, báo số mẫu nhãn sai.

5.3 **Đo mốc zero-shot** (`do_moc.py`) trên tập test: PaddleOCR rec, Florence-2 `<OCR>` → bảng % đúng tuyệt đối, thời gian/ảnh. Lưu `D:\MES_OcrLocal\ket_qua\moc_<ngày>.md`.

5.4 **Huấn luyện CRNN** (`huan_luyen.py`): ảnh xám 48×192 giữ tỉ lệ + đệm; tăng cường: sáng/tối, tương phản, mờ, nhiễu, xoay ±5°, phối cảnh nhẹ, vệt lóa giả, đảo màu (LCD chữ đen nền sáng ↔ bánh số cơ chữ trắng nền đen); CTC, 10 lớp + blank; AdamW, ~60–100 epoch, dừng sớm theo val. CPU 4 nhân: ước tính 10–40 phút. Độ tin cậy `conf` = tích xác suất ký tự lớn nhất (hoặc trung bình log-prob đổi ra 0–1).

5.5 **Xuất & chạy thử** (`ocr_local.py`): xuất ONNX; CLI `python ocr_local.py <anh.jpg> [--crop <anh_cat.jpg>]` in **đúng 1 dòng JSON** ra stdout, khớp khóa của `CounterPrompt`: `{"value":186221,"raw":"0186221","box":[ymin,xmin,ymax,xmax],"serial":"","conf":0.97,"engine":"local"}` (không đọc được → `"value":null`). Thời gian mỗi lần gọi phải ≤ 1,5 s **tính cả khởi động Python**; nếu import chậm → chế độ thường trú `--serve 127.0.0.1:8765` (HTTP POST ảnh, trả JSON) + MES thêm engine `local_http` (mục 5.6).

5.6 **Sửa MES** (giao Hydrogen theo `CLAUDE.md`, C# 7.3, 0 NuGet, MSBuild x86; mỗi lượt ≤ 80 dòng):
   - `SysSettings.cs` nhóm Khuôn: `moldOcrLocalMode` (text: off/shadow/first, mặc định off), `moldOcrLocalCmd` (lệnh, dùng `{file}` và `{crop}`), `moldOcrLocalMinConf` (num 0,90), `moldOcrLocalTimeoutSec` (int 5).
   - `MoldTagOcr.CounterOcr`: luồng ở mục 3; tái dùng `LocalCmdOcrProvider`/`RunProcess` (thêm truyền ảnh cắt từ web nếu có); `Geo` thêm `"src":"local","conf":…`; log `OCR bộ đếm: local … ms · conf …`; shadow: log `OCR local so sánh: local=… gemini=… khớp/lệch`.
   - `MoldShot.cs` API `/api/moldshot/log`: `Source` thêm giá trị `local` / `local_edit` khi `Geo.src = 'local'`; `app.js` tab Lịch sử nhập hiện "OCR local" (nhóm + chip).
   - **Không đổi schema DB** (mọi thứ nằm trong `Geo` JSON và log). Có cần cột mới → hỏi anh Sơn.
   - Kiểm tra bắt buộc: build, `ChayKiemTra.bat` 0 lỗi, thử 8099 với `moldOcrLocalMode` = shadow rồi first.

5.7 **Chạy shadow 1–2 tuần trên bản thật** (anh Sơn duyệt bật). Báo cáo từ log + `dbo.MoldCounter`: % local khớp số người xác nhận, % đủ tự tin, thời gian p50/p95, các ca sai (kèm ảnh).

5.8 **Cổng chuyển sang `first`** – chỉ khi ĐỦ cả 4 và anh Sơn duyệt:
   - Trên tập test đóng băng + dữ liệu shadow: **độ đúng trên các ca được chấp nhận ≥ 99%**;
   - **tỉ lệ được chấp nhận (không phải gọi Gemini) ≥ 70%**;
   - thời gian p95 ≤ 1,5 s;
   - không có ca sai nào lọt qua 3 quy tắc cảnh báo mà lệch > 100 shot.

5.9 **Bảo trì**: mỗi tháng (hoặc khi thêm kiểu bộ đếm mới) chạy lại 5.2–5.5 với dữ liệu mới; giữ mô hình cũ `D:\MES_OcrLocal\models\<ngày>\` để quay lại; ghi kết quả vào `LICH_SU_CAP_NHAT.md`.

## 6. Rủi ro & cách xử lý
| Rủi ro | Xử lý |
|---|---|
| Ít ảnh bộ đếm cơ (PROGRESSIVE) | Tách thống kê theo kiểu; chỉ bật local cho kiểu đạt cổng 5.8 (serial `CSC…` = LCD) |
| Nhãn sai (người nhập nhầm) | Chỉ dùng `NhanTinCay = 1`; đối chiếu `Geo.ocrValue` của Gemini – lệch thì xem tay |
| Ảnh lóa / mờ | Giữ cảnh báo lóa lúc chụp; local `conf` thấp → tự sang Gemini |
| Python / onnxruntime lỗi sau cập nhật Windows | Hết giờ hoặc lỗi → tự gọi Gemini (không bao giờ chặn việc nhập số); log cảnh báo |
| Bánh số cơ đang lăn giữa 2 số | Nhãn = số người đọc; mô hình học quy ước "số chiếm phần lớn ô"; `conf` thấp → Gemini |

## 7. Phải hỏi anh Sơn trước khi
- Bật `shadow` và `first` trên bản thật; thêm cột DB; cài thêm phần mềm hệ thống ngoài `D:\MES_OcrLocal` (VD Python bản khác cho toàn máy).
- Dữ liệu thiếu kiểu bộ đếm nào đó → có cho chạy local một phần không.

## 8. Không được làm
Đọc/ghi `MatKhau.txt`; commit ảnh, dữ liệu, mô hình (> vài MB) vào git; gửi ảnh cho dịch vụ bên ngoài mới; dùng thư viện giấy phép AGPL/GPL vào sản phẩm; `git stash` / `reset --hard` / `rebase`; dừng dịch vụ ngoài `CAP_NHAT.bat`.

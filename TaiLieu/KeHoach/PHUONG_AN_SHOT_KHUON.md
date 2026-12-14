# PHƯƠNG ÁN – Shot khuôn khi lắp / tháo bằng ảnh bộ đếm (18/11/2026, chờ anh Sơn duyệt)

## 1. Mục tiêu
- Mỗi lần **lắp** hoặc **tháo** khuôn, kỹ thuật **chụp ảnh bộ đếm shot trên khuôn** bằng điện thoại và nhập số đọc được. Ảnh là bằng chứng.
- Có **lịch sử** số đếm của từng khuôn: lắp ở máy nào, lúc nào, số đếm lúc lắp/tháo, máy đếm được bao nhiêu shot trong lần lắp đó.
- **Cảnh báo**: khuôn sắp hoặc quá hạn bảo trì; số đếm khuôn lệch với bộ đếm máy; số đếm bị lùi; lắp/tháo mà thiếu ảnh.

## 2. Cách làm trên điện thoại (trang Thay khuôn)
1. Chọn máy → Lắp khuôn / Tháo khuôn (như hiện nay).
2. Thêm ô **"Số đếm khuôn"** và nút **📷 Chụp bộ đếm** (mở camera điện thoại qua `<input type="file" accept="image/*" capture="environment">`).
3. Ảnh được **thu nhỏ ngay trên điện thoại** (cạnh dài 1600 px, JPEG ~200–400 KB) rồi gửi kèm. Giới hạn hiện tại của web là 2 MB nên vừa.
4. Hiện **số dự kiến** để kỹ thuật so: lúc tháo = số lúc lắp + shot máy đếm trong thời gian lắp. Nếu số nhập lệch nhiều thì hỏi lại trước khi lưu.
5. Bắt buộc ảnh + số? → **đề xuất: bắt buộc khi tháo, khuyến khích khi lắp** (cho phép "Bỏ qua" nhưng ghi lại là thiếu, hiện trong cảnh báo).

## 3. Dữ liệu (script `Database\20_ShotKhuon.sql`, chạy lại nhiều lần không sao)
- `dbo.MoldCounter` – mỗi lần đọc bộ đếm là 1 dòng:
  `Id, MoldId, MoldChangeId (lần lắp/tháo liên quan, có thể NULL nếu đọc lẻ), Kind ('Mount' | 'Unmount' | 'Check' | 'Maint'), ReadAt, CounterValue bigint, PhotoPath, MachineShots (shot máy đếm từ lần lắp đến lúc tháo), Note, CreatedBy, CreatedAt, VerifiedBy, VerifiedAt`.
- Thêm cột cho `dbo.Mold`: `MaintIntervalShots` (chu kỳ bảo trì, ví dụ 50 000), `WarnPercent` (báo trước, mặc định 90 %), `LifeShots` (tuổi thọ thiết kế, không bắt buộc).
- Bảo trì khuôn: khi bảo trì xong, kỹ thuật ghi một dòng `Kind = 'Maint'` kèm số đếm lúc đó. Từ số đó tính mốc bảo trì tiếp theo.
- View `dbo.vMoldShotStatus` cho mỗi khuôn:
  - số đếm đọc gần nhất
  - **số ước tính hiện tại** = số đọc gần nhất + shot máy đếm từ lúc đó (nếu khuôn đang lắp)
  - shot đã chạy từ lần bảo trì gần nhất, % so với chu kỳ, trạng thái (Bình thường / Sắp đến hạn / Quá hạn).
- Shot máy trong thời gian lắp tính từ `dbo.Shot` (SUM `ShotDelta` của máy từ lúc lắp đến lúc tháo). Đã có sẵn, không phải sửa collector.

## 4. Lưu ảnh
- Ảnh **không lưu trong SQL** (bản Express giới hạn 10 GB). Lưu file tại `C:\InjectionMES\Data\AnhBoDem\yyyy\MM\<MoldCode>_<Id>.jpg`, SQL chỉ giữ đường dẫn.
- Thêm `Data/AnhBoDem/` vào `.gitignore`. Thêm thư mục này vào bản sao lưu hằng đêm (`backup_database.bat` → `E:\MES_Backup`).
- Xem ảnh qua API có kiểm tra đăng nhập: `GET /api/moldcounter/{id}/photo` (không để thư mục ảnh truy cập tự do).
- Ước tính: 30 máy × ~2 lần lắp/tháo mỗi ngày × 300 KB ≈ 18 MB/ngày ≈ 6,5 GB/năm. Thêm tùy chọn tự xóa ảnh cũ hơn N năm, nhưng vẫn giữ số đếm.

## 5. Web
- **Thay khuôn**: thêm ô số đếm + chụp ảnh như mục 2; bảng lịch sử thêm cột "Số đếm" và biểu tượng ảnh (bấm để xem to).
- **Trang mới "Shot khuôn"** (chức năng `moldshot` trong `Access.Pages`):
  - Bảng mọi khuôn: số đếm gần nhất, ngày đọc, số ước tính, đã chạy / chu kỳ bảo trì (thanh %), trạng thái màu, đang lắp máy nào. Sắp xếp và lọc như các bảng khác.
  - Bấm một khuôn → lịch sử: các lần lắp/tháo/bảo trì, ảnh, số máy đếm và số khuôn đếm, độ lệch, người ghi.
  - Nút "Ghi bảo trì" và "Đọc kiểm tra" (chụp lẻ, không cần lắp/tháo).
  - Phân quyền: xem = mọi người; ghi = Kỹ thuật/Trưởng ca; sửa chu kỳ bảo trì = Kỹ thuật trở lên.
- **Tổng quan / Cảnh báo**: thêm số khuôn "Sắp đến hạn" và "Quá hạn", bấm vào thì mở trang Shot khuôn.

## 6. Cảnh báo
| Loại | Điều kiện | Mức |
|---|---|---|
| Sắp bảo trì | shot từ lần bảo trì ≥ `WarnPercent` × chu kỳ | Vàng |
| Quá hạn bảo trì | ≥ 100 % chu kỳ | Đỏ |
| Lệch bộ đếm | khi tháo: |(số tháo − số lắp) − shot máy| > 2 % và > 50 shot | Vàng (QC/kỹ thuật xác nhận) |
| Số đếm lùi | số nhập < số đọc trước của khuôn | Chặn khi lưu, trừ khi chọn "đã thay/reset bộ đếm" (bắt buộc ghi chú) |
| Thiếu ảnh/số | lần lắp/tháo không có số đếm | Xám, liệt kê để bổ sung |

Giai đoạn sau: báo qua Zalo/Telegram (nhóm 1 trong `KE_HOACH_MO_RONG.md`).

## 7. Đọc số tự động từ ảnh (OCR) – để sau (phương án chi tiết: `PHUONG_AN_OCR_BO_DEM.md`)
- Giai đoạn đầu: kỹ thuật **nhập tay** số đọc được, ảnh dùng làm bằng chứng, có đối chiếu với shot máy. Cách này đơn giản và chắc chắn.
- Sau này có thể thêm OCR (Tesseract chạy trên server, không cần internet) để tự điền sẵn số, người dùng chỉ xác nhận. Cần ảnh thật của các loại bộ đếm để thử độ chính xác trước.

## 8. Các bước làm (một gói `CapNhat\…_shot_khuon`)
1. `Database\20_ShotKhuon.sql`: bảng, cột, view, cập nhật `99_SelfTest.sql`.
2. `MesWeb`: API `POST /api/moldcounter` (nhận JSON có ảnh base64, lưu file, ghi dòng), `GET /api/moldcounter?moldId=`, `GET …/{id}/photo`, `GET /api/moldshot` (trạng thái), sửa `POST /api/moldchanges` nhận thêm số đếm + ảnh; `Access.Pages` + `RouteMap`.
3. `app.js`/`app.css`: ô chụp ảnh + thu nhỏ ảnh, trang Shot khuôn, ô cảnh báo trên Tổng quan, `PLABELS`.
4. Thêm `.gitignore` và bản sao lưu ảnh.
5. Build MesWeb → đóng gói → `CAP_NHAT.bat` → thử trên điện thoại.

## 9. Anh Sơn đã chốt (18/11/2026) – các mục trên được điều chỉnh theo đây
1. Hầu hết khuôn có bộ đếm, có ngoại lệ → cột `Mold.NoCounter` ("Không có bộ đếm shot"): không bắt buộc ảnh/số, chỉ tính theo shot máy.
2. Chu kỳ bảo dưỡng theo đề xuất: mặc định **50 000 shot**, sửa riêng từng khuôn ở Danh mục (`Mold.MaintIntervalShots`); báo vàng từ 90 %.
3. Ảnh + số **bắt buộc khi tháo**, khuyến khích khi lắp.
4. Lệch 2 % / 50 shot; **có trường hợp tháo bộ đếm khi sản xuất giai đoạn đầu MP** → khi lệch chọn lý do (có sẵn "Giai đoạn đầu MP – tháo bộ đếm"), chờ trưởng ca xác nhận.
   Shot tính bảo dưỡng mỗi lần lắp = **lớn hơn** của (shot máy đếm, chênh số đếm khuôn) → không tính thiếu khi tháo bộ đếm hoặc máy chưa kết nối.
5. Chỉ cần **trưởng ca (Tổ trưởng trở lên) xác nhận** các lần ghi lệch.
6. Giữ ảnh **3 năm** (còn dùng để OCR) → ảnh 1600 px, JPEG 0.85; tự xóa ảnh quá 3 năm (số đếm vẫn giữ).
- Ảnh lưu ở **`E:\MES_AnhBoDem`** (ổ C: server chỉ còn ~13 GB), đổi bằng khóa `PhotoDir` trong `MesWeb.exe.config`. Bỏ ý lưu ở `Data\AnhBoDem`.
- Khi **lắp khuôn mới lên máy đang có khuôn**: ghi luôn số đếm khuôn cũ (tháo ra) + khuôn mới (lắp vào) trong cùng 1 lần.

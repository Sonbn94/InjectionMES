# Hướng dẫn cài InjectionMES lên máy chủ mới

Cập nhật 19/11/2026. Danh sách tính năng: [TINH_NANG.md](TINH_NANG.md). Tài liệu kỹ thuật (cấu hình máy, tag FANUC): [README.md](README.md).

Có **2 trường hợp**, cả hai đều chạy cùng một file `CAI_DAT_MAY_CHU_MOI.bat`:

| Trường hợp | Chọn khi chạy | Dữ liệu |
|---|---|---|
| **Chuyển sang máy chủ mới** (máy cũ hỏng / thay máy) | `1` – khôi phục từ file sao lưu `.bak` | Giữ toàn bộ: máy, khuôn, shot, thông số, OEE, tài khoản web, lịch sử |
| **Cài mới hoàn toàn** (xưởng khác, thử nghiệm) | `2` – tạo database trống | Máy mẫu IM-01…IM-20 (đang tắt), 2 ca 12 giờ, lý do dừng; tùy chọn nạp 185 khuôn của xưởng |

---

## Bước 1. Chuẩn bị máy chủ (làm tay, 1 lần)

1. **Windows 10/11 Pro hoặc Windows Server**, tắt chế độ ngủ, đồng bộ giờ.
   - Đặt **IP tĩnh**:
     - card mạng văn phòng: **192.168.70.250** (máy tính, điện thoại, TV dùng địa chỉ này);
     - card mạng máy đúc: **192.168.10.10**.
   - Dùng IP khác thì xem mục 4.
   - Cần **ổ E:** để chứa bản sao lưu `E:\MES_Backup` và ảnh bộ đếm `E:\MES_AnhBoDem`.
2. **SQL Server 2025 Express**, đặt tên instance **`SQLEXPRESS01`**. Mọi script và cấu hình đều dùng tên này.
   - Không cần chỉnh gì thêm: script tự bật đăng nhập Mixed và cổng TCP 14330.
   - Nên cài thêm **SSMS** để xem dữ liệu khi cần.
3. **Git for Windows**: để `CAP_NHAT.bat` tự kéo bản mới từ GitHub.
4. **Lấy chương trình về** `C:\InjectionMES`. Đường dẫn bắt buộc đúng như vậy.
   ```bat
   git clone https://github.com/Sonbn94/InjectionMES C:\InjectionMES
   ```
   Không có Internet thì chép nguyên thư mục `C:\InjectionMES` từ máy cũ (hoặc USB).
   - `Collector\` và `Web\` đã có sẵn file chạy, **không cần build**.
5. **Mật khẩu:** chép `MatKhau.txt` từ máy cũ (bản sao: `E:\MES_Backup\MatKhau\`). File này **không có trong git**; máy mới chưa có thì bộ cài tạo từ `MatKhau.mau.txt` để điền.
   - Khi khôi phục dữ liệu thì **phải dùng đúng file của máy cũ** để các tài khoản SQL khớp.
   - Cài mới thì tự đặt 3 dòng `COLLECTOR=`, `APP=`, `GRAFANA=`: dài 8–64 ký tự, chỉ gồm chữ không dấu, số và `@ # _ . -`.
6. **Chuyển máy:** chép file sao lưu mới nhất `E:\MES_Backup\MES_yyyyMMdd_HHmm.bak` từ máy cũ sang máy mới, đặt vào `E:\MES_Backup\`.
   - Nên dừng 2 dịch vụ trên máy cũ rồi chạy `Database\backup_database.bat` để có bản sao lưu cuối cùng.
   - Chép cả thư mục ảnh `E:\MES_AnhBoDem\` nếu muốn giữ ảnh bộ đếm.

## Bước 2. Chạy cài đặt

Chuột phải **`C:\InjectionMES\CAI_DAT_MAY_CHU_MOI.bat`** → *Run as administrator*. Màn hình hỏi:

- **Khôi phục (1) hay tạo mới (2)?** Nếu chọn 1, script tự tìm file `.bak` mới nhất trong `E:\MES_Backup`; bấm Enter để đồng ý hoặc gõ đường dẫn khác.
- Nếu tạo mới: **có nạp danh sách 185 khuôn của xưởng không** (Y/N).
- **Có cài Grafana không** (Y/N). Grafana cần Internet; dùng cho TV sơ đồ xưởng và các dashboard.

Script tự làm lần lượt:

| # | Việc | Ghi chú |
|---|---|---|
| 1 | Kiểm tra quyền, thư mục, `MatKhau.txt`, SQL Server, ổ E: | Thiếu gì thì dừng và nói rõ |
| 2 | Khôi phục hoặc tạo DB `MES`, rồi chạy mọi script trong `Database\THU_TU_CAI_DAT.txt`; gắn lại tài khoản SQL | Các script chạy lại được nhiều lần. DB khôi phục từ bản cũ cũng được nâng cấp lên bản mới nhất |
| 3 | SQL Server: đăng nhập Mixed, TCP 14330 (`Scripts\SuaSQL2025.ps1`) | Khởi động lại SQL Server |
| 4 | Tạo và khởi động 2 dịch vụ **InjectionCollector**, **MesWeb**; mở tường lửa cổng 80 và 8080 | Tự khởi động cùng Windows, tự chạy lại khi lỗi |
| 5 | HTTPS 8443 cho điện thoại; sao lưu tự động 02:00 mỗi đêm; Grafana nếu chọn | Kết quả từng việc ở `KetQua\*_ketqua.txt` |
| 6 | Đánh dấu các gói trong `CapNhat\` là đã cài | Bản cài đã gồm sẵn mọi cập nhật |
| 7 | Kiểm tra: 2 dịch vụ đang chạy, web trả lời, `99_SelfTest` ra **TẤT CẢ ĐỀU ĐÚNG** | |

Kết quả đầy đủ ghi trong `KetQua\CaiDatMoi_ketqua.txt`. Dòng cuối là **THÀNH CÔNG**, hoặc liệt kê các mục cần xem.

Chạy lại file này bao nhiêu lần cũng được. Khi đã có DB `MES`, script chỉ nâng cấp và kiểm tra, không xóa dữ liệu.

## Bước 3. Kiểm tra sau khi cài

1. Mở `http://localhost:8080` trên máy chủ, và `http://192.168.70.250:8080` từ máy khác.
   - DB mới: lần đầu web yêu cầu tạo tài khoản Quản trị.
   - DB khôi phục: đăng nhập bằng tài khoản cũ.
2. **Tổng quan xưởng**: các máy đã bật thu thập phải hiện Chạy / Dừng sau khoảng 1 phút.
   - Mất kết nối thì kiểm tra card mạng máy đúc (192.168.10.x).
   - Xem thêm log `Collector\Logs\collector_*.log`.
3. **Điện thoại:**
   - Mở `https://192.168.70.250:8443` → Menu → **Cài app lên điện thoại**.
   - Cài chứng chỉ theo hướng dẫn trên trang. Bước này cần làm để camera quét QR hiện khung ngắm.
   - Chứng chỉ mới được tạo trên máy chủ mới, nên **điện thoại phải cài lại chứng chỉ**.
4. DB mới: khai báo máy thật ở **Danh mục → Máy** (IP, giao thức, bật thu thập). Có thể xóa hoặc tắt các máy mẫu IM-xx.
5. In tem QR:
   - **Danh mục → Máy → In tem QR**;
   - **Danh mục → Khuôn → In tem QR**, hoặc dùng file sẵn `TemQR\TemQR_Khuon_*.pdf`.

## Bước 4. Khi IP máy chủ khác 192.168.70.250

- Sửa dòng `var SERVER_IP = '192.168.70.250';` ở đầu file `Web\wwwroot\app.js`. Dòng này dùng cho trang Cài app và nút mở bằng HTTPS.
- Chạy lại `CongCu\CAI_HTTPS.bat` để chứng chỉ ghi đúng IP mới.
- Cổng 80 bị IIS chiếm thì chạy `CongCu\MES_CONG_80.bat`. Vẫn dùng được `:8080` như bình thường.

## Cập nhật bản mới sau này

Chuột phải **`CAP_NHAT.bat`** → *Run as administrator*. Script kéo bản mới từ GitHub và cài mọi gói mới trong `CapNhat\`.
- Kết quả: `KetQua\CapNhat_TatCa_ketqua.txt`.
- Lịch sử thay đổi: `LICH_SU_CAP_NHAT.md`.
- Các gói đã cài trước 20/11/2026 nằm trong `LuuTru\GoiCapNhat_2026-11\` (chỉ còn LyDo + SQL làm hồ sơ).

## Sơ đồ thư mục

```
C:\InjectionMES\
├─ CAI_DAT_MAY_CHU_MOI.bat   ★ cài máy chủ mới / cài lại (Scripts\CaiDatMayChuMoi.ps1)
├─ CAP_NHAT.bat              ★ cập nhật bản mới (GitHub + gói CapNhat\)
├─ DON_DEP.bat                 dọn file thừa, log cũ, bản sao lưu cũ (liệt kê trước, gõ Y mới làm)
├─ MatKhau.txt               ★ mật khẩu 3 tài khoản SQL – file DUY NHẤT chứa mật khẩu (KHÔNG nằm trong git từ 19/11/2026; mẫu: MatKhau.mau.txt)
├─ HUONG_DAN_CAI_DAT.md · TINH_NANG.md · README.md · LICH_SU_CAP_NHAT.md · TIEP_TUC.md
├─ Collector\  Web\            chương trình đang chạy (2 dịch vụ) – CAP_NHAT ghi vào đây
├─ Database\                   01…23_*.sql, THU_TU_CAI_DAT.txt (thứ tự cài), install_database.bat, backup_database.bat, 99_SelfTest.sql
├─ CapNhat\                    gói cập nhật mới (chờ cài) – trống là đã cài hết
├─ CongCu\                     công cụ dùng khi cần (bảng dưới); LuuTru\ = công cụ xử lý sự cố 18/11, không dùng cho máy mới
├─ Scripts\                    script dùng chung (gọi từ các file .bat); LuuTru\ = script cũ / thay thế
├─ Grafana\                    nguồn dữ liệu + dashboard
├─ Data\                       danh sách khuôn, kế hoạch (nguồn cho 11_DanhSachKhuon.sql)
├─ TemQR\                      file tem QR khuôn làm sẵn
├─ src\                        mã nguồn (InjectionCollector, MesWeb, FanucMatcher) – build: Scripts\build.bat
├─ LuuTru\                     gói cập nhật đã cài (hồ sơ)
├─ KetQua\                     kết quả các lần chạy script
└─ Backup\                     bản cũ được CAP_NHAT sao lưu trước khi ghi đè (quay lại khi cần)
```

## Công cụ (`CongCu\` – chuột phải → Run as administrator)

| File | Dùng khi |
|---|---|
| `CAI_HTTPS.bat` | Tạo lại chứng chỉ HTTPS 8443 (đổi IP, chứng chỉ sắp hết hạn sau 800 ngày) |
| `CAI_SAO_LUU.bat` | Đặt lại lịch sao lưu 02:00 → `E:\MES_Backup` (giữ 30 ngày) + chạy thử |
| `CAI_GRAFANA.bat`, `CAI_SO_DO_XUONG.bat` | Cài Grafana + dashboard; sơ đồ xưởng trên TV |
| `MES_CONG_80.bat` | Cho web nhận địa chỉ không cần `:8080` (chuyển IIS sang cổng khác) |
| `KIEM_TRA_SERVER_DB.bat` | Kiểm tra phần cứng, SQL, dung lượng DB (chỉ đọc) |
| `KIEM_TRA_MOI_TRUONG.bat` | Kiểm tra môi trường SQL + chạy thử các script cài DB (dùng khi cài DB báo lỗi) |
| `KIEM_TRA_HTTPS.bat`, `KIEM_TRA_PORT.bat` | Kiểm tra cổng 8443 / cổng đang mở (chỉ đọc) |
| `XUAT_DU_LIEU_OCR.bat` | Xuất ảnh bộ đếm + số đã nhập làm dữ liệu huấn luyện đọc số |
| `Scripts\doi_mat_khau.bat` | Đổi mật khẩu SQL: sửa `MatKhau.txt` rồi chạy file này |
| `Scripts\uninstall_service.bat` | Gỡ 2 dịch vụ (không xóa dữ liệu) |

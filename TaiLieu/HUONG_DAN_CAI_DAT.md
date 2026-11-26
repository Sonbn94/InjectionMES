# Hướng dẫn cài InjectionMES lên máy chủ mới

Cập nhật 24/11/2026. Danh sách tính năng: [TINH_NANG.md](TINH_NANG.md). Tài liệu kỹ thuật (cấu hình máy, tag FANUC): [README.md](README.md).

## ★ Chuyển sang máy chủ mới: 2 file .bat (từ 24/11/2026)

| Bước | Máy | Làm gì |
|---|---|---|
| 1 | **Máy cũ** | Chuột phải **`C:\InjectionMES\CHUYEN_MAY_1_XUAT_GOI.bat`** → *Run as administrator*. Hỏi nơi lưu gói (mặc định `E:\MES_ChuyenMay`) và **chuyển chính thức?** (`Y` = dừng MES máy cũ trước khi sao lưu, không mất dữ liệu sau thời điểm đó; `N` = chạy thử, máy cũ vẫn chạy). Tạo thư mục `MES_ChuyenMay_yyyyMMdd_HHmm` khoảng 1,8 GB. |
| 2 | – | Chép **nguyên** thư mục gói sang máy mới (USB / ổ mạng), đặt ngoài `C:\InjectionMES` (vd. `D:\` hoặc chạy thẳng trên USB). |
| 3 | **Máy mới** | Chuột phải **`CAI_DAT_SERVER_MOI.bat`** trong thư mục gói → *Run as administrator*. Không hỏi gì, khoảng 15–30 phút. |

Gói gồm:
- **Phần mềm:**
  - SQL Server 2025 Express, bộ cài offline;
  - Git;
  - Grafana.
- **Chương trình:** toàn bộ `C:\InjectionMES`, kèm git, `MatKhau.txt`, cấu hình. Không gồm log, bản build, sao lưu cũ.
- **Dữ liệu:**
  - `MES.bak`: sao lưu mới, đã kiểm tra đọc lại được;
  - ảnh bộ đếm, lỗi đúc, check sheet;
  - báo cáo shot khách hàng;
  - Grafana: dashboard, tài khoản, playlist;
  - **chứng chỉ gốc HTTPS**: điện thoại đã cài chứng chỉ không phải cài lại;
  - `ThongTin.txt`: IP và múi giờ máy cũ.

`CAI_DAT_SERVER_MOI.bat` tự làm:
1. Kiểm tra Windows 64 bit và .NET 4.8. Tắt chế độ ngủ, đặt múi giờ như máy cũ.
2. Chép chương trình vào `C:\InjectionMES`.
3. Cài **SQL Server 2025 Express** (instance `SQLEXPRESS01`) và **Git** nếu máy chưa có.
4. Chép ảnh và báo cáo vào ổ E:. Không có ổ cứng E: thì dùng `C:\MES_Data` (ảnh, báo cáo) và `C:\MES_Backup` (sao lưu).
5. Nạp chứng chỉ gốc HTTPS cũ.
6. Chạy `CaiDatMayChuMoi.ps1` (mục dưới):
   - khôi phục DB và nâng cấp lên bản mới nhất;
   - SQL đăng nhập Mixed, TCP 14330;
   - tạo 2 dịch vụ, mở tường lửa;
   - HTTPS 8443;
   - sao lưu 02:00;
   - cài Grafana.
7. Đưa dữ liệu Grafana cũ vào. Cổng web như máy cũ (80 / 8080 / 8443). Tạo lại tác vụ cập nhật mẫu virus.
8. Kiểm tra cuối: các dịch vụ, số máy, shot mới nhất, tài khoản web.

Kết quả: `C:\InjectionMES\KetQua\CaiServerMoi_ketqua.txt`, có kèm một bản trong `DuLieu\` của gói.

**Làm tay sau khi cài:**
1. **Tắt máy cũ.** Không chạy 2 máy cùng lúc, vì sẽ trùng IP và 2 Collector cùng đọc máy.
2. Đặt **IP tĩnh** cho máy mới giống máy cũ (xem `DuLieu\ThongTin.txt`): 192.168.70.250 cho mạng văn phòng, 192.168.10.10 cho mạng máy đúc.
3. Nếu lúc cài máy mới chưa có IP 192.168.70.250, chạy `CongCu\CAI_HTTPS.bat` sau khi đặt IP.
4. Lần đầu chạy `CAP_NHAT.bat`: đăng nhập GitHub 1 lần trong cửa sổ hiện ra (repo riêng tư).
5. Xóa gói trên USB sau khi xong, vì gói có mật khẩu.

Lưu ý:
- Không mang sang: SQL 2005 `SQLEXPRESS` của phần mềm chấm công Wise Eye, UltraViewer, Claude Code. Cần thì cài riêng.
- Lỗi giữa chừng: sửa theo dòng `[DỪNG]` rồi chạy lại `CAI_DAT_SERVER_MOI.bat`. Chạy lại không mất dữ liệu: DB đã có thì chỉ nâng cấp.

---
## Cài thủ công từng bước (cách cũ – dùng khi không có gói chuyển máy)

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
   - Cần **một ổ cứng dữ liệu riêng** (không phải ổ C:, không phải USB) để chứa sao lưu `<ổ>:\MES_Backup`, ảnh `<ổ>:\MES_Anh`, báo cáo shot `<ổ>:\MES_BaoCaoShot`.
     - Bộ cài tự chọn theo thứ tự **E: → D: → ổ khác → C:** và **bỏ qua USB / CD** (`Scripts\OLuuTru.ps1`). Máy hiện tại dùng **D:**, xem [MAY_CHU.md](MAY_CHU.md).
     - Đã lỡ cài dữ liệu vào C: hoặc ra USB: chạy `CongCu\CHUYEN_DU_LIEU_SANG_O_CUNG.bat` (không xóa gì, chỉ chép sang ổ cứng + đặt lại lịch sao lưu).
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
   - Chép cả thư mục ảnh `<ổ>:\MES_Anh\` (bản cũ: `MES_AnhBoDem\`) nếu muốn giữ ảnh.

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

**Địa chỉ không cần ghi cổng (từ 25/11/2026):** `CaiHttps.ps1` cho MesWeb nghe thêm cổng chuẩn, nên gõ `http://192.168.70.250` (cổng 80) hoặc `https://192.168.70.250` (cổng 443) là vào. `:8080` và `:8443` vẫn dùng được. Máy đang chạy IIS thì bỏ qua cổng 80/443, dùng `CongCu\MES_CONG_80.bat`.

## Bước 4. Khi IP máy chủ khác 192.168.70.250

- Sửa dòng `var SERVER_IP = '192.168.70.250';` ở đầu file `Web\wwwroot\app.js`. Dòng này dùng cho trang Cài app và nút mở bằng HTTPS.
- Chạy lại `CongCu\CAI_HTTPS.bat` để chứng chỉ ghi đúng IP mới.
- Cổng 80 bị IIS chiếm thì chạy `CongCu\MES_CONG_80.bat`. Vẫn dùng được `:8080` như bình thường.

## Cập nhật bản mới sau này

Chuột phải **`CAP_NHAT.bat`** → *Run as administrator*. Script kéo bản mới từ GitHub và cài mọi gói mới trong `CapNhat\`.
- Kết quả: `KetQua\CapNhat_TatCa_ketqua.txt`.
- Lịch sử thay đổi: `LICH_SU_CAP_NHAT.md`.
- Các gói đã cài (đến gói 25e, 24/11/2026) nằm trong `LuuTru\GoiCapNhat_2026-11\` (chỉ còn LyDo + SQL làm hồ sơ).

## Sơ đồ thư mục

```
C:\InjectionMES\
├─ CHUYEN_MAY_1_XUAT_GOI.bat ★ chuyển máy: xuất gói trên máy cũ (Scripts\XuatChuyenMay.ps1 → gói có CAI_DAT_SERVER_MOI.bat → Scripts\CaiServerMoi.ps1)
├─ CAI_DAT_MAY_CHU_MOI.bat   ★ cài máy chủ mới / cài lại (Scripts\CaiDatMayChuMoi.ps1)
├─ CAP_NHAT.bat              ★ cập nhật bản mới (GitHub + gói CapNhat\)
├─ DON_DEP.bat                 dọn file thừa, log cũ, bản sao lưu cũ (liệt kê trước, gõ Y mới làm)
├─ MatKhau.txt               ★ mật khẩu 3 tài khoản SQL – file DUY NHẤT chứa mật khẩu (KHÔNG nằm trong git từ 19/11/2026; mẫu: MatKhau.mau.txt)
├─ TaiLieu\                  ★ TẤT CẢ file .md: HUONG_DAN_CAI_DAT · TINH_NANG · README · LICH_SU_CAP_NHAT · TIEP_TUC · MAY_CHU · PHUONG_AN_* · KE_HOACH_MO_RONG · BAO_CAO_*
│                              (riêng specs\, .specify\, src\FanucMatcher\README.md giữ chỗ cũ vì công cụ khác dùng)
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

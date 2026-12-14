# PHƯƠNG ÁN SAO LƯU DỮ LIỆU – trang "Sao lưu dữ liệu" trên web (26/11/2026)

> **Tiến độ 26/11/2026 – gói `2026-11-26r_trang_sao_luu`**: đã làm trang 3 tab, lịch, BACKUP + VERIFYONLY, 7z AES-256, chép thư mục thứ 2 (+ ảnh), nơi lưu ngoài **Thư mục mạng / NAS** và **Email (SMTP)**, giữ bản theo ngày / đầu tháng, lịch sử, tải về, khôi phục thử, mật khẩu DPAPI, thông báo lỗi. **Drive iNET: xong ở gói `2026-11-26s_drive_inet`** (anh Sơn đăng nhập Drive trong trình duyệt của Claude 26/11; luồng API ghi ở chú thích lớp `InetDriveTarget` trong `src\MesWeb\Backup.cs`). Còn: WebDAV / S3 / Google Drive / OneDrive.
> **Luồng Drive iNET (26/11/2026)**: đăng nhập `POST /api/user/login {account, password, fingerPrintId}` → cookie `onemail-session`; liệt kê `user-fm-list` (page_size ≤ 50, path `home/<thư mục>/`); tải lên (≤ 200 MB) `user-fm-fast-upload-file` → PUT địa chỉ S3 ký sẵn → `user-fm-fast-upload-file` nameAction `upload_custom` (thư mục cha tự tạo); xóa `user-fm-move-trash-file` → `user-fm-list-trash` (path thư mục cha trong trash) → `user-fm-delete-file` đúng file đó.

> Anh Sơn chốt 26/11/2026:
> - Bản đầu: đẩy bản sao lưu DB vào **Drive iNET** của mail công ty `mail.kbtech.biz`.
> - Sửa cùng ngày: làm thành **tính năng sao lưu trên giao diện web**. Quản trị tự chọn loại cloud, tài khoản và mật khẩu cloud, mật khẩu mã hóa bản sao lưu, cùng các tùy chọn khác.
>
> Lý do: hiện bản sao lưu chỉ nằm trên ổ `D:` của server, cùng chỗ với ảnh. Hỏng ổ, cháy hoặc mất máy là mất cả DB lẫn bản sao. Ngoài ra, muốn đổi nơi lưu hay xem kết quả sao lưu đều phải vào server.

## 1. Hiện trạng
- Tác vụ Windows `InjectionMES Backup` chạy 02:00 mỗi đêm, dưới tài khoản SYSTEM, gọi `Database\backup_database.bat`:
  - Ghi `<ổ dữ liệu>\MES_Backup\MES_yyyyMMdd_HHmm.bak` (nén, CHECKSUM), giữ 30 ngày.
  - Chạy `usp_PurgeOldData`.
- Tab **Giám sát truyền thông → Máy chủ** hiện bản sao lưu gần nhất. Thông báo *Sự cố hệ thống MES* báo khi quá 26 giờ không có bản mới (gói 26p).
- **mail.kbtech.biz** (kiểm tra 26/11/2026):
  - Là webmail **iNET OneMail**, có **Drive** ở `/drive/`.
  - Drive không có WebDAV, S3 hay API công khai, chỉ có API nội bộ `/drive/api/v1/user-fm-*`.
  - Luồng tải lên: `user-fm-upload-file` → `PUT` từng khúc lên S3 của iNET → `user-fm-merge-chunk-file`.
  - Server gọi tới được (không đăng nhập thì trả 401).
- 7-Zip có sẵn trên server (`C:\Program Files\7-Zip\7z.exe`).

## 2. Trang web "Sao lưu dữ liệu" (menu Hệ thống, chỉ Quản trị)

### 2.1 Tab "Cài đặt"
| Nhóm | Tùy chọn | Mặc định / ghi chú |
|---|---|---|
| **Lịch** | Bật sao lưu tự động; giờ chạy; tần suất (mỗi ngày / chọn thứ trong tuần) | Bật, 02:00, mỗi ngày |
| **Bản trên server** | Thư mục lưu; số ngày giữ | `<ổ dữ liệu>\MES_Backup`, 30 ngày |
| | Chép thêm sang ổ / thư mục thứ 2 (ổ HDD còn lại, ổ mạng NAS `\\…`) | Tắt |
| **Nội dung** | Database MES (luôn có); ảnh `D:\MES_Anh` (chỉ chép ảnh mới); báo cáo shot khách hàng; file cấu hình (`MesWeb.exe.config`, mẫu cấu hình máy) | Chỉ DB |
| **Mã hóa** | Mật khẩu mã hóa bản sao lưu: 7z AES-256, mã hóa cả tên file; nhập 2 lần | Bắt buộc khi bật cloud |
| | Gợi ý nhớ mật khẩu (chữ tự do, không phải mật khẩu) | – |
| **Cloud** | Bật / tắt; **loại cloud** (mục 3); các ô thay đổi theo loại: địa chỉ máy chủ, tài khoản, mật khẩu / khóa truy cập, thư mục trên cloud | Tắt |
| | Giữ trên cloud: số bản theo ngày, số bản đầu tháng | 30 ngày + 12 tháng |
| | Giới hạn tốc độ tải lên (KB/s, 0 = không giới hạn); số lần thử lại khi lỗi | 0; 3 lần, cách 10 phút |
| **Thông báo** | Báo khi sao lưu lỗi / quá hạn (dùng thông báo *Sự cố hệ thống MES*); báo cả khi thành công | Lỗi: bật, thành công: tắt |

Nút trên tab:
- **Lưu cài đặt**.
- **Thử kết nối cloud**: đăng nhập, tạo thư mục, tải lên rồi xóa một file thử khoảng 1 KB.
- **Sao lưu ngay**.

### 2.2 Tab "Lịch sử"
- Mỗi lần sao lưu ghi: thời gian, tự động hay bấm tay (ai bấm), kích thước `.bak` / `.7z`, đã lên cloud chưa (tên file trên cloud), thời gian chạy, lỗi (nếu có).
- Lọc theo ngày; xuất Excel.
- Ô tóm tắt:
  - Bản trên server gần nhất.
  - Bản trên cloud gần nhất.
  - Dung lượng đang dùng trên cloud.
  - Lần lỗi gần nhất.

### 2.3 Tab "Khôi phục"
- Danh sách bản trên server và trên cloud. Nút **Tải về** chỉ tải file `.7z` đã mã hóa.
- **Khôi phục thử** vào DB tạm `MES_KIEMTRA_SAOLUU` (không đụng `MES_THU`) để kiểm tra bản sao lưu mở được: giải nén bằng mật khẩu → khôi phục → đếm máy / khuôn / shot / người dùng → xóa DB tạm.
- **Không** khôi phục đè DB `MES` đang chạy từ web. Việc đó làm trên server theo `HUONG_DAN_CAI_DAT.md`, hoặc dùng bộ chuyển máy chủ.

## 3. Loại cloud
| Loại | Cần nhập | Độ ổn định | Ghi chú |
|---|---|---|---|
| **Drive iNET (mail.kbtech.biz)** – làm trước | Địa chỉ (`https://mail.kbtech.biz`), email, mật khẩu, thư mục | Trung bình | API nội bộ của iNET, có thể đổi khi iNET nâng cấp. Tài khoản **không bật xác thực 2 lớp**. Cần ghi lại đúng luồng đăng nhập (mục 6, bước 2). |
| **Email (SMTP)** | Máy chủ SMTP, cổng, SSL, tài khoản, mật khẩu, địa chỉ nhận | Cao | Gửi `.7z` đính kèm; quá 20 MB thì chia khúc. Dự phòng khi Drive iNET hỏng. |
| **Thư mục mạng / NAS (SMB)** | Đường dẫn `\\máy\thư mục`, tài khoản, mật khẩu | Cao | Nhanh, không cần Internet; chưa phải "ngoài xưởng". |
| **WebDAV** (Nextcloud, Synology, …) | URL, tài khoản, mật khẩu ứng dụng | Cao | Chuẩn chung. |
| **S3 tương thích** (iNET Cloud Storage, AWS, Wasabi, MinIO) | Endpoint, vùng, bucket, Access key, Secret key | Cao | Chuẩn chung, nên dùng nếu công ty mua dịch vụ lưu trữ. |
| Google Drive / OneDrive | Đăng nhập OAuth | Cao | Làm sau: phải đăng ký ứng dụng với Google / Microsoft. |

Mỗi loại là một lớp `ICloudTarget` trong MesWeb với các hàm `Test()`, `Upload(file, path)`, `List(path)`, `Delete(path)`, `Download(path)`. Thêm loại mới không phải sửa trang hay lịch.

## 4. Thiết kế kỹ thuật

### 4.1 Ai chạy sao lưu
- **MesWeb** (dịch vụ chạy tài khoản hệ thống) chạy theo lịch đặt trên web, giống các việc nền sẵn có như dọn ảnh hay báo cáo shot.
- Các bước:
  1. `BACKUP DATABASE … WITH COMPRESSION, CHECKSUM` ra thư mục đã chọn.
  2. `RESTORE VERIFYONLY`.
  3. Nén và mã hóa bằng 7z.
  4. Chép sang ổ thứ 2 (nếu bật).
  5. Tải lên cloud và so kích thước.
  6. Dọn bản cũ trên server và trên cloud theo số ngày giữ.
  7. Chạy `usp_PurgeOldData`.
- Lệnh BACKUP chạy bằng một kết nối riêng có quyền `db_backupoperator` (SQL 41 cấp quyền cho `mes_app`). Thư mục lưu phải cho dịch vụ SQL Server quyền ghi, giống `CaiSaoLuu.ps1`.
- **Tác vụ Windows 02:00 cũ giữ làm dự phòng.** Khi trang web chạy ổn định 2 tuần, MesWeb tự bỏ qua lịch cũ (cờ `BackupByWeb`). Nếu MesWeb dừng, tác vụ cũ vẫn tạo `.bak` trên ổ.

### 4.2 Lưu mật khẩu
- Lưu ở `dbo.WebSetting` dòng `Backup` (JSON). Mật khẩu cloud, khóa truy cập và mật khẩu mã hóa **được mã hóa bằng Windows DPAPI (LocalMachine)** trước khi ghi vào DB. Chỉ đúng máy server giải mã được, nên bản sao lưu DB bị lộ cũng không lộ mật khẩu.
- API **không bao giờ trả mật khẩu về trình duyệt**:
  - Ô mật khẩu hiện "đã lưu ●●●●".
  - Để trống = giữ mật khẩu cũ; nhập mới = thay.
  - Có nút "Xóa mật khẩu".
- Mọi lần đổi cài đặt, bấm **Sao lưu ngay**, **Tải về** hay **Khôi phục thử** đều ghi `AuditLog`, không ghi mật khẩu.
- Chỉ Quản trị mở được trang (`Access.Pages` + `RouteMap`). Tải về chỉ được file `.7z` đã mã hóa.
- **Mất mật khẩu mã hóa = không mở được bản sao lưu.** Trang nhắc ghi mật khẩu ra giấy hoặc chỗ khác ngoài server. Đổi mật khẩu thì bản cũ vẫn dùng mật khẩu cũ, và lịch sử ghi bản nào dùng mật khẩu nào bằng số thứ tự, không ghi mật khẩu.
- Chuyển sang PC server mới: DPAPI không mang theo được, nên phải nhập lại mật khẩu cloud trên trang. Bộ chuyển máy chủ sẽ nhắc việc này.

### 4.3 Dữ liệu mới
- `dbo.BackupRun`: Id, StartAt, EndAt, Kind (Auto / Manual / Test / Restore), UserName, BakFile, BakMB, ZipFile, ZipMB, PasswordNo, LocalOk, CopyOk, CloudOk, CloudPath, Error.
- Giữ 2 năm, dọn bằng `usp_PurgeOldData`.
- `WebSetting 'Backup'`: cài đặt ở mục 2.1.

### 4.4 Theo dõi
- Tab Máy chủ của Giám sát truyền thông thêm ô **Cloud gần nhất**.
- Thông báo *Sự cố hệ thống MES* báo khi lỗi hoặc quá hạn, cho cả bản trên server lẫn bản trên cloud.

## 5. Khôi phục khi mất server
1. Tải `.7z` từ cloud: qua web Drive iNET, hoặc qua trang Khôi phục nếu server còn chạy.
2. Giải nén bằng 7-Zip với mật khẩu mã hóa, được `MES_….bak`.
3. Khôi phục theo `HUONG_DAN_CAI_DAT.md` hoặc `CAI_DAT_SERVER_MOI.bat`.

Mỗi quý bấm **Khôi phục thử** một lần.

## 6. Các bước làm
| Bước | Việc | Ai |
|---|---|---|
| 1 | Tạo hộp thư riêng `mes-backup@kbtech.biz` (không bật xác thực 2 lớp); xem dung lượng Drive của gói mail | Anh Sơn / quản trị mail |
| 2 | Đăng nhập Drive iNET 1 lần trong trình duyệt của Claude (anh tự gõ mật khẩu) để ghi lại luồng đăng nhập và tải lên | Anh Sơn + Claude |
| 3 | SQL 41 (`BackupRun`, quyền backup) + MesWeb (lịch, `ICloudTarget`: Drive iNET + Email + Thư mục mạng) + trang web 3 tab + hướng dẫn | Claude |
| 4 | Thử trên MES_THU: sao lưu, cloud, xoay vòng, khôi phục thử; thử khi sai mật khẩu hoặc mất mạng | Claude |
| 5 | Cài gói; anh nhập tài khoản và mật khẩu trên trang → **Thử kết nối** → **Sao lưu ngay** | Anh Sơn |
| 6 | Sau 2 tuần ổn định: chuyển hẳn lịch sang web (tác vụ 02:00 cũ thành dự phòng) | Claude |

Làm sau: Google Drive / OneDrive (OAuth), S3, WebDAV. Các loại này thêm theo `ICloudTarget` khi công ty có dịch vụ.

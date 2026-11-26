# PHƯƠNG ÁN SAO LƯU DB LÊN CLOUD – Drive của mail.kbtech.biz (26/11/2026, chưa làm)

> Anh Sơn chốt 26/11/2026: đẩy bản sao lưu DB vào **Drive iNET** của mail công ty `mail.kbtech.biz` (không dùng email đính kèm).
> Lý do cần: hiện bản sao lưu chỉ nằm trên ổ `D:` của server (cùng chỗ với ảnh) – hỏng ổ / cháy / mất máy là mất cả DB lẫn bản sao.

## 1. mail.kbtech.biz là gì (đã kiểm tra 26/11/2026)
- Webmail **iNET OneMail** (nginx, IP 103.57.220.204), có ứng dụng **Drive** ở `https://mail.kbtech.biz/drive/`.
- Drive **không có WebDAV / S3 / API công khai**. Chỉ có API nội bộ mà trang web Drive dùng: `https://mail.kbtech.biz/drive/api/v1/user-fm-*`
  (gọi thử từ server không đăng nhập → 401, tức là server ra được Internet tới Drive).
- Cách trang Drive tải file lên (đọc từ mã trang): `user-fm-upload-file` (khai báo file, nhận địa chỉ tải từng khúc) → `PUT` từng khúc lên kho S3
  của iNET (địa chỉ ký sẵn) → `user-fm-merge-chunk-file` (ghép). Các lệnh khác dùng được: `user-fm-list` (liệt kê), `user-fm-move-trash-file` (xóa),
  `user-fm-create-file` / thư mục, `user-fm-download-file`.
- **Rủi ro**: API nội bộ, iNET có thể đổi khi nâng cấp → script hỏng. Cách giảm: script ghi kết quả + MES báo "Sao lưu cloud quá hạn" (mục 4),
  dự phòng gửi email kèm file (mục 6).

## 2. Cách làm đề xuất
| Bước | Việc | Ai |
|---|---|---|
| 1 | Tạo **hộp thư riêng** cho sao lưu, vd. `mes-backup@kbtech.biz` (không dùng hộp thư cá nhân; **không bật xác thực 2 lớp** cho tài khoản này – script không nhập mã OTP được). Xem dung lượng Drive của gói mail. | Anh Sơn / quản trị mail |
| 2 | Ghi mật khẩu tài khoản đó vào `C:\InjectionMES\MatKhau.txt` dòng `CLOUD=…` và **mật khẩu mã hóa file** dòng `CLOUD_ZIP=…` (tự đặt, cất thêm 1 bản ngoài server – mất mật khẩu này thì không mở được bản sao lưu). File này không lên GitHub. | Anh Sơn |
| 3 | Đăng nhập Drive 1 lần trong trình duyệt của Claude (anh tự gõ mật khẩu) để Claude ghi lại đúng lệnh đăng nhập / tải file (cách lấy mã đăng nhập, tên trường). | Anh Sơn + Claude |
| 4 | Viết `Scripts\SaoLuuCloud.ps1` + thử với file nhỏ, rồi file thật; thử **tải về + khôi phục** vào DB thử `MES_THU`. | Claude |
| 5 | Đặt lịch 02:30 mỗi đêm (sau sao lưu 02:00), tài khoản SYSTEM; cài bằng `CongCu\CAI_SAO_LUU.bat` (thêm bước). | Claude (gói cập nhật) |

## 3. Script `Scripts\SaoLuuCloud.ps1` (mỗi đêm)
1. Lấy bản `MES_yyyyMMdd_HHmm.bak` mới nhất trong `<ổ>\MES_Backup` (chưa có bản trong 3 giờ qua → báo lỗi, dừng).
2. Nén + mã hóa: `7z a -t7z -mx=5 -mhe=on -p<CLOUD_ZIP> MES_yyyyMMdd_HHmm.7z` (AES-256, mã hóa cả tên file). DB 47 MB → ước ~10–15 MB.
   7-Zip đã có trên server (`C:\Program Files\7-Zip\7z.exe`).
3. Đăng nhập Drive bằng `CLOUD` → tạo (nếu chưa có) thư mục `MES_Backup\yyyy` → tải file theo khúc → liệt kê lại, **so kích thước** với file gốc.
4. Giữ trên Drive: **30 bản ngày gần nhất + 1 bản đầu mỗi tháng trong 12 tháng** (~0,5 GB); bản cũ hơn chuyển vào thùng rác Drive.
5. Ghi `KetQua\SaoLuuCloud_ketqua.txt` và `<ổ>\MES_Backup\cloud_last.json` (thời điểm, tên file, kích thước, OK / lỗi).
6. Không lưu mật khẩu / mã đăng nhập ra file nhật ký.

## 4. Theo dõi trong MES
- Tab **Giám sát truyền thông → Máy chủ**: thêm ô "Sao lưu cloud gần nhất" (đọc `cloud_last.json`), đỏ khi quá 26 giờ hoặc lần cuối lỗi.
- Thông báo **Sự cố hệ thống MES** (gửi Quản trị) như sao lưu trên ổ (gói 26p): "Sao lưu cloud quá hạn / lỗi: …".

## 5. Khôi phục khi cần
Tải file `.7z` từ Drive (web) → giải nén bằng 7-Zip với mật khẩu `CLOUD_ZIP` → `MES_….bak` → cài như `HUONG_DAN_CAI_DAT.md` (khôi phục .bak)
hoặc bộ chuyển máy chủ (`CAI_DAT_SERVER_MOI.bat`). Mỗi quý thử khôi phục 1 lần vào `MES_THU`.

## 6. Dự phòng nếu iNET đổi API
Cùng script, chế độ `-Email`: gửi file `.7z` (≤ 20 MB, quá thì chia khúc 7z) qua SMTP `mail.kbtech.biz` tới chính hộp thư `mes-backup@` – chuẩn, ít hỏng.

## 7. Chưa gồm
- Ảnh (`D:\MES_Anh`, hiện ~45 ảnh, sẽ lớn dần): làm sau, chép tăng dần mỗi tuần nếu dung lượng Drive đủ.
- Ổ HDD thứ 2 trên server (2 × TOSHIBA 2 TB, mới thấy 1 ổ `D:`): nên kiểm tra trong Disk Management – nếu ổ còn trống thì chép thêm bản sao lưu sang đó (nhanh, không cần Internet).

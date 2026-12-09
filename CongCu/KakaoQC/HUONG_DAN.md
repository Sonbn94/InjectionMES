# Hướng dẫn tự động đẩy log KakaoTalk nhóm QC lên server MES

## 1. Luồng hoạt động
1. Hàng ngày lúc **08:05**, Task Scheduler trên laptop chạy `ChayHangNgay.bat` → `GuiKakaoLenServer.ps1`.
2. Script gọi `kakao_export.ps1` xuất chat phòng **INJECTION & QC TEAM** thành file `KakaoTalk_*_auto.txt`.
3. File được gửi qua HTTPS (`POST /api/qc-kakao/upload`) kèm khóa riêng ở `khoa_tai_len.txt` lên MesWeb.
4. Server lưu tối đa 7 file mới nhất tại `D:\MES_KakaoQC\inbox`.
5. MES Agent worker chạy nền tự động phát hiện file mới, gọi `kakao_qc_extract.py` tạo báo cáo theo ngày tại `D:\MES_KakaoQC\out\YYYY-MM-DD\QC_YYYY-MM-DD.json` / `.md` và `D:\MES_KakaoQC\out\_data\*.csv`.

## 2. Cài đặt trên laptop
- Chép toàn bộ thư mục `CongCu\KakaoQC\` sang laptop (không cần cài Python trên laptop).
- Tạo file `khoa_tai_len.txt` ngay trong thư mục `KakaoQC\` và dán chuỗi khóa (tối thiểu 24 ký tự) lấy từ web MES: **Quản trị → Cài đặt hệ thống → "Khóa tải log KakaoTalk QC lên server"**.
- Nếu lần đầu kết nối HTTPS báo lỗi chứng chỉ: cài chứng chỉ **InjectionMES Local CA** vào **Trusted Root Certification Authorities** của laptop (tải file cài đặt từ web MES).
- Tạo lịch chạy tự động 08:05 mỗi ngày (thay `<đường dẫn>` bằng thư mục `KakaoQC` trên laptop):

```bat
schtasks /Create /SC DAILY /ST 08:05 /TN "KakaoQC_GuiServer" /TR "<đường dẫn>\ChayHangNgay.bat" /RL LIMITED /IT
```

> Lưu ý: Tác vụ chỉ xuất được chat khi người dùng đã đăng nhập Windows, màn hình không khóa và cửa sổ phòng chat KakaoTalk đang mở (có thể thu nhỏ).

### Tham số chờ máy rảnh (`GuiKakaoLenServer.ps1`)
- `-IdleMin` (mặc định `5`): số phút người dùng không thao tác chuột/phím trước khi bắt đầu tự động xuất chat.
- `-RetryMin` (mặc định `10`): số phút chờ giữa mỗi lần kiểm tra lại nếu người dùng đang sử dụng máy.
- `-Deadline` (mặc định `"10:00"`): mốc giờ trong ngày; nếu tới hạn này vẫn chưa rảnh thì vẫn tiến hành xuất chat.
- Lưu ý Task Scheduler: tác vụ chạy từ `08:05` có thể chờ tối đa tới hạn `$Deadline` mới xuất, vì vậy không đặt giới hạn thời gian chạy ("Stop the task if it runs longer than") nhỏ hơn **3 giờ**.

## 3. Gửi lại thủ công khi cần
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "<đường dẫn>\GuiKakaoLenServer.ps1" -File "E:\KakaoQC\_kakao_export\KakaoTalk_20261209_080500_auto.txt"
```

## 4. Mã thoát & kiểm tra lỗi
- Nhật ký chạy lưu tại `run.log` cùng thư mục (tự xoay sang `run.old.log` khi vượt 1 MB).
- Mã `2–5`: lỗi xuất chat (`2` không thấy cửa sổ phòng chat, `3` không đưa được cửa sổ lên trước, `4` Ctrl+S không mở hộp thoại lưu, `5` quá thời gian chờ file hoặc không thấy file).
- Mã `10`: thiếu `khoa_tai_len.txt` hoặc file khóa rỗng.
- Mã `11`: gửi file lên server thất bại sau 3 lần thử.
- Mã `12`: server từ chối (sai khóa / tên / cỡ).

## 5. Kết quả trên server & ghi chú
- Báo cáo JSON/MD theo ngày sản xuất và CSV tổng hợp nằm tại `D:\MES_KakaoQC\out`.
- Ghi chú: server hiện chưa ghép ảnh đính kèm (`photo_files` trong JSON để trống).

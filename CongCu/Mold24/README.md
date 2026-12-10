# Công cụ thử giao thức FANUC MOLD 24i (`ThuMold24.cs`)

## Mục đích
Công cụ console độc lập lắng nghe TCP cổng `9100` để thử nghiệm kết nối, giải mã gói dữ liệu thời gian thực (`0x0020`), log gói đẩy lên từ máy ép nhựa FANUC (ví dụ A-03 `192.168.10.13`) và ghi thay đổi vùng `Promoni.mmf` / `actual.dat` nhằm đối chiếu bảng offset. Không đụng `InjectionCollector`, `MesWeb` hay cơ sở dữ liệu `MES`.

> **An toàn:** Chỉ gửi xuống máy `0x0100` (handshake), `0x0020` (poll) và ACK (`MsgType=2`) cho gói máy đẩy lên. Tuyệt đối không gửi `0x2000`, `0x0080`, `0x1000`, `0x0800`.

## Cách biên dịch
Chạy `CongCu\Mold24\DICH.bat` (biên dịch ra `%TEMP%\cc_mold24\ThuMold24.exe`).

## Cách chạy
- Tự kiểm tra khung tin mẫu: `ThuMold24.exe --selftest`
- Chạy giả lập nội bộ: `ThuMold24.exe --giaLap --port 19100 --seconds 8 --poll 500`
- Chạy thật với máy A-03: `ThuMold24.exe --ip 192.168.10.13 --poll 1000 --seconds 300`

## Tham số dòng lệnh
- `--port <cổng>`: cổng TCP lắng nghe (mặc định `9100`).
- `--ip <địa chỉ>`: chỉ nhận kết nối từ IP này (mặc định rỗng = nhận mọi IP, vẫn log IP bị từ chối).
- `--poll <ms>`: chu kỳ gửi lệnh `0x0020` (mặc định `1000`, tối thiểu `200`).
- `--seconds <giây>`: tự dừng sau N giây (`0` = chạy tới khi nhấn `Ctrl+C`, mặc định `300`).
- `--out <thư mục>`: thư mục lưu kết quả (mặc định `%TEMP%\cc_mold24\run_yyyyMMdd_HHmmss\`).
- `--minor <số>`: `ServerVerMinor` gửi trong handshake (mặc định `12`).
- `--tempunit <cờ>`: byte cờ đơn vị nhiệt (mặc định `0` = máy đổi sang °C×10; `1` = giữ thô °F×10 — đã thử thật trên A-03, ngược tài liệu).
- `--hex`: ghi thêm hex 96 byte đầu mỗi gói gửi/nhận vào `log.txt`.
- `--selftest` / `--giaLap`: chế độ tự kiểm tra khung tin / chạy client giả lập.

## File kết quả trong `--out`
- `log.txt`: nhật ký gói gửi/nhận và tổng kết cuối phiên.
- `handshake.txt`: thông tin máy trả về ở gói `0x0100`.
- `du_lieu.csv`: dữ liệu giải mã ASCII & nhị phân theo từng lần `0x0020` (UTF-8 BOM, mở bằng Excel).
- `ascii_dau.txt`: dump vùng ASCII `0..1023` ở lần nhận đầu tiên.
- `actual_<HHmmss_fff>.bin`: payload thô `10.000` byte (lần đầu và mỗi lần `promoni` đổi, tối đa 200 file).
- `promoni_doi.txt`: chênh lệch `Int32` / `Int16` trong vùng `4100..8111` (dùng chốt cột shot).
- `actual_doi.txt`: chênh lệch `Int16` trong vùng `2052..3075` (tối đa 1 lần / 10s).
- `push_<cmd>_<sub>_<HHmmss_fff>.bin`: payload các gói máy tự đẩy lên.

## Lưu ý triển khai trên xưởng
1. **Tường lửa Windows:** Mở cho phép inbound TCP cổng `9100` (hoặc cấp quyền cho `ThuMold24.exe`).
2. **Cấu hình trên máy ép FANUC:** Mục **MOLD 24i** đặt IP máy chủ `192.168.10.10`, cổng `9100`, trạng thái **MOLD 24i: BẬT**.

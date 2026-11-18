# FanucMatcher – đối chiếu địa chỉ PMC với màn hình máy FANUC ROBOSHOT

App WinForms nhỏ, **chỉ FOCAS2, chỉ đọc**, không database. Dùng để đứng cạnh máy, so giá trị phần mềm đọc được với màn hình máy, tìm/xác nhận địa chỉ PMC mới trước khi đưa vào InjectionMES.

## Chạy
- Build: `build.bat` (MSBuild VS 2017+, .NET Framework 4.7, x86). Kết quả `bin\Release\FanucMatcher.exe` + `Fwlib*.dll` (lấy từ `src\InjectionCollector\lib`) + `DiaChi.csv`.
- Chép cả thư mục `bin\Release` sang máy tính cầm theo là chạy được.
- Nhập IP máy, đường kính trục vít (**Trục vít D**: máy 192.168.10.11 = 32, máy khác = 36) → **Kết nối**.

## 3 tab
1. **Màn hình máy** – các nhóm PHUN / ÉP / ĐÙN / NHIỆT ĐỘ / KHUÔN / PIN ĐẨY… nền xanh như máy, tự dựng theo cột *Nhóm* của bảng địa chỉ. Ô vừa đổi giá trị tô vàng 10 giây. Bấm đúp vào ô → nhảy tới dòng đó trong bảng.
2. **Địa chỉ / So khớp** – bảng sửa trực tiếp, lưu ra `DiaChi.csv` (mở được bằng Excel):
   - Nhóm, Tên hiển thị, Tag (tên dùng trong InjectionMES), Vùng (D R T F G X Y K C E A M N), Địa chỉ (byte), Kiểu (Byte / Word / Long / MsSec / Float / Double / Bit + cột Bit).
   - Hệ số, Offset, Số lẻ, Đơn vị: giá trị = raw × Hệ số + Offset.
   - **Áp suất** (tick): nhân thêm (Chuẩn D / Trục vít D)² – D32 ⇒ ×1,2656.
   - **Ánh xạ**: `0=Tắt;2=Bật` → hiện chữ thay mã.
   - Chỉ đọc: Raw, Giá trị đọc, **Byte/Word/Long [hex]** (cùng địa chỉ đọc theo 3 kiểu – để thấy ngay nên dùng kiểu nào, vd D1154 Word 261 = byte thấp 5 bước).
   - **Giá trị máy**: gõ số/chữ đang hiện trên màn hình máy → cột *Lệch* xanh ✓ / đỏ ✗ (sai số = nửa đơn vị chữ số cuối anh gõ: "1100" ±0,5; "12.37" ±0,005).
   - Nút: Thêm dòng, **Thêm dải...** (vd D5500–D5620 kiểu Word để dò), Xóa, ▲▼, Lưu, Lưu thành, Mở file, Xóa cột Giá trị máy.
3. **Nhật ký** – kết nối, lỗi, từng lần đổi giá trị.

## Log (thư mục `Log\` cạnh exe, CSV UTF-8 mở bằng Excel)
- `ThayDoi_<ngày>.csv` – mỗi lần 1 địa chỉ đổi giá trị (tick *Log khi đổi*): thời gian, địa chỉ, tag, raw cũ → mới. Cách dò: đổi 1 thông số trên máy → xem dòng nào hiện ra.
- `TheoShot_<ngày>.csv` – 1 dòng mọi địa chỉ mỗi khi `ShotCount` tăng (tick *Log mỗi shot*).
- `SoKhop_<ngày_giờ>.csv` – nút **Ghi bảng so khớp**: toàn bộ bảng + giá trị máy anh nhập + OK/SAI.
- `NhatKy_<ngày>.txt` – nhật ký.

Cấu hình (IP, trục vít, chu kỳ, file địa chỉ) tự lưu ở `FanucMatcher.ini`.

## DiaChi.csv mặc định (18/11/2026)
109 dòng: toàn bộ bản đồ đã xác minh của RoboshotCollector + địa chỉ mới anh Sơn gửi 18/11 (ghi chú "mới 18/11"):
D130 lỗi áp phun bật/tắt (2/0), D284 lỗi áp phun cài đặt, T66 dừng trước phun (ms ×0,001 s – xác minh máy .11: raw 1000 = 1,000 s),
D1152 / D1154 số bước đóng / mở khuôn (đọc Byte; D1155 = byte cao, đang = 1, chưa rõ), D1184 chế độ pin đẩy, D1188 chế độ bắt đầu đẩy, D1164 vị trí bắt đầu đẩy (mở hết chuyển sang R884 – cùng giá trị),
D3068 / D3070 lực đẩy MAX % (UWord, máy lưu 100 % − giá trị: % = 100 − raw×100/65536, xác minh máy .11: 10 % = 58982, 11 % = 58326; D3070 đổi cùng D3068), D5500 nhiệt trục vít, D5862 nhiệt đồng bộ, D5518 / D5548 / D5558 / D5568 / D5608 bật/tắt nhiệt VP / N1 / N2 / N3 / phễu (N1–phễu chưa có ánh xạ – điền khi biết).

## Ghi chú kỹ thuật
- Mỗi địa chỉ đọc ≥ 4 byte (để hiện B/W/L); các địa chỉ gần nhau cùng vùng gộp thành dải ≤ 128 byte; dải lỗi thì đọc lẻ (4 → 2 → 1 byte).
- Handle FOCAS chỉ dùng trong luồng đọc riêng; giao diện chỉ giải mã byte thô ⇒ sửa hệ số/kiểu thấy kết quả ngay không cần đọc lại.
- Không gọi bất kỳ hàm ghi nào của FOCAS.

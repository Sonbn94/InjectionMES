# Báo cáo rà soát code toàn bộ InjectionMES (24/11/2026)

Phạm vi: MesWeb (máy chủ web C#), giao diện `app.js`, InjectionCollector (đọc máy) và các script CSDL.
Cách làm: 4 lượt đọc code độc lập (chỉ đọc, không sửa), sau đó Claude kiểm chứng từng phát hiện trước khi sửa.
Bản sửa nằm trong gói `2026-11-25d_loi_duc_phan_tich`, đã thử trên bản sao CSDL MES_THU, **chưa cài server**.

## 1. Đã sửa trong đợt này

| # | Mức | Lỗi | Sửa | Đã kiểm tra |
|---|---|---|---|---|
| 1 | **Cao** | Gửi JSON lồng sâu (vd. 200 000 dấu `[`) vào `/api/login` làm tràn ngăn xếp → **sập dịch vụ web**, không cần đăng nhập | `MiniJson`: giới hạn độ sâu 64 | Gửi thử → báo "không phải JSON hợp lệ", web vẫn chạy |
| 2 | TB | Gửi kiểu chunked không có Content-Length vượt giới hạn 8 MB → ăn hết RAM | Đọc thân yêu cầu có giới hạn | Gửi 9 MB → 413 |
| 3 | TB | Lỗi tạm khi nhận kết nối (bắt tay TLS hỏng…) → web **ngừng trả lời vĩnh viễn** dù dịch vụ còn chạy | Luôn nhận kết nối tiếp khi listener còn chạy | Build + chạy thử |
| 4 | TB | Khóa đăng nhập (5 lần sai) bị vượt khi gửi song song; lần sai cũ không bao giờ hết; bảng khóa tăng mãi | Tính lần thử trước khi kiểm mật khẩu, hết sau 15 phút, dọn mục cũ | 7 yêu cầu song song → lần 6, 7 bị khóa 300 giây |
| 5 | Thấp | Thời gian trả lời lộ tên đăng nhập có tồn tại hay không | Băm giả khi tên không có | – |
| 6 | TB | Đổi mật khẩu: phiên đang mở ở thiết bị khác vẫn dùng được | Xóa các phiên khác của tài khoản | Build |
| 7 | TB | Tổ trưởng gọi thẳng API tab **Máy chủ** (chỉ dành cho Kỹ sư) | Kiểm vai trò trong API | Tổ trưởng → 403, tab Máy đúc vẫn 200 |
| 8 | TB | Tra cứu / Lý do dừng nhận khoảng ngày tùy ý (từ năm 2000) → truy vấn cả bảng, treo máy chủ | Tối đa 1 năm; lần dừng tối đa 93 ngày; chu kỳ shot có TOP | Build |
| 9 | **TB–Cao** | Quản trị → Thông báo: **không lưu được cài đặt** (loại "Check sheet quá hạn" mặc định ngưỡng 0 bị coi là sai) | Cho phép 0 với loại có mặc định 0 (máy chủ + giao diện) | Build |
| 10 | TB | OEE ca cũ hơn hôm qua không bao giờ tính lại → nhập lỗi / gán lý do dừng có kế hoạch cho ca cũ không đổi Q / A | Nhập / xóa lỗi, gán lý do dừng → tính lại OEE các ngày đó (≤ 93 ngày) | Nhập lỗi ca 20/11 → Q 75 %, xóa → 100 % |
| 11 | TB | Báo cáo shot khách hàng: tạo tay trước giờ chốt thì lần tự tạo sau giờ chốt bị bỏ (thiếu số đọc cuối); tự tạo không chống chạy chồng; lỗi lâu dài thử lại mỗi 5 phút | Tự tạo lại nếu file tạo trước giờ chốt; chống chồng; lỗi thử lại mỗi giờ | Build |
| 12 | Thấp | Đóng dấu ảnh: tạo tới ~25 Font GDI+ mỗi ảnh không giải phóng | Giải phóng ngay | Build; ảnh lỗi có dấu đúng |
| 13 | **Cao** | Mọi hộp thoại: bấm Enter khi đang gửi → **gửi 2 lần** (số đọc bộ đếm trùng, điều kiện đúc trùng, dòng danh mục trùng) | Bỏ qua khi nút Lưu đang khóa | Build |
| 14 | **Cao** | Check sheet "Lưu cột" bấm 2 lần → ảnh lưu 2 lần, báo xung đột với chính mình | Khóa khi đang lưu | – |
| 15 | TB | Phiếu check sheet gửi lại sau mất mạng **tự lưu đè** giá trị người khác vừa nhập | Không tự đè: báo xung đột, có nút **Gửi đè** để người dùng quyết | – |
| 16 | Thấp | Gửi lại phiếu ngoại tuyến bị đứt giữa chừng → tải lại ảnh đã tải (ảnh mồ côi) | Nhớ ảnh đã tải trước khi dừng | – |
| 17 | TB | Check sheet: đổi máy nhanh khi mạng chậm → hiện phiếu máy cũ, **Lưu ghi nhầm sang máy mới** | Bỏ kết quả không còn khớp mẫu / máy / ngày | – |
| 18 | TB | Bảng danh sách (Lý do dừng, Thay khuôn, OEE…): đổi máy nhanh → kết quả máy cũ hiện dưới bộ lọc máy mới (gán lý do nhầm) | Bỏ kết quả của lần tải cũ | – |
| 19 | TB | Tra cứu thông số: đổi máy nhanh → "Giá trị hiện tại" của máy trước | Như trên | – |
| 20 | TB | Ô số thập phân không gõ được dấu âm (sai lệch kích thước −0,03 thành 0,03 → đánh giá OK/NG sai) | Giữ dấu − ở đầu | `-0.03` giữ nguyên |
| 21 | Thấp | Phiên hết hạn: bộ định tuyến cũ vẫn chạy, trang cũ hỏi máy chủ liên tục (401) | Tắt khi về màn đăng nhập | – |
| 22 | TB | Mẫu check sheet "Lưu (phiên bản mới)" bấm 2 lần → 2 mẫu / 2 phiên bản | Khóa nút khi đang lưu | – |
| 23 | Thấp | SP lỗi: máy tính bảng để sẵn qua giờ đổi ca → lỗi ghi vào ca trước | Tự theo ca hiện tại khi Lưu (trừ khi đã chọn tay) | – |
| 24 | Thấp | Phân tích theo khuôn: chu kỳ chuẩn nhập sai (vd. 40 000) → lỗi tràn số làm hỏng cả trang | Mở rộng kiểu số | Build |
| 25 | Thấp | `02_Oee_Views.sql`: OEE chọn khuôn không ổn định khi tháo + lắp cùng 1 giây; chạy lại riêng 02 làm thủ tục xóa dữ liệu cũ về bản thiếu | Thêm thứ tự `Id`; bỏ định nghĩa trùng (bản đúng ở 05) | Chỉ áp dụng khi cài máy chủ mới |

"–" ở cột kiểm tra: đã build và chạy thử giao diện không lỗi, chưa thử đúng tình huống lỗi (cần 2 người / mạng chập chờn thật).

## 2. Chưa sửa – đề xuất, cần anh quyết

### A. Thu thập dữ liệu máy (InjectionCollector) – ĐÃ SỬA 24/11/2026 các dòng có ✅ (gói `2026-11-25e_collector_khong_mat_shot`, thử bằng máy giả lập Modbus)
| Mức | Vấn đề | Đề xuất |
|---|---|---|
| ✅ **Cao** | SQL quá thời gian chờ / deadlock bị coi là "dữ liệu lỗi" → **bỏ luôn dòng shot / trạng thái** (vd. lúc xóa dữ liệu cũ 2 h sáng, sao lưu, Grafana nặng) | Coi -2 / 1205 / 1222 / lỗi kết nối là tạm thời: giữ lại, thử lại |
| ✅ TB | Mỗi lần dừng tính thêm ~1 chu kỳ chuẩn (≥ 30 s, không khuôn 120 s) vào thời gian chạy → A cao, P thấp | Ghi giờ dừng = shot cuối + chu kỳ chuẩn |
| ✅ TB | Mất kết nối rồi nối lại: bước nhảy bộ đếm > 500 shot bị **bỏ hẳn** (vd. 3 giờ × 20 s = 540 shot mất), ≤ 500 dồn vào 1 dòng | Nhận bước nhảy hợp lý theo thời gian mất kết nối, đánh dấu "bù" |
| ✅ TB | Sửa cấu hình máy → khởi động lại bộ đọc có thể đếm trùng shot / 2 luồng đọc 1 máy | Chuyển trạng thái trong bộ nhớ, chờ luồng cũ dừng hẳn |
| TB (chưa xảy ra) | Giờ nghỉ: máy chạy trong giờ nghỉ làm A > 1 bị cắt về 1 (đang chưa khai giờ nghỉ nên chưa ảnh hưởng) | Tính thời gian chạy ngoài giờ nghỉ |
| TB (chưa có máy) | Euromap 63 không bao giờ báo mất kết nối | Kiểm tuổi file dữ liệu |
| ✅ Thấp | Lỗi FOCAS lẻ làm đọc chậm vĩnh viễn (88 lần đọc / chu kỳ thay vì 11); mất chữ cảnh báo | Chỉ tách sau nhiều lần lỗi liên tiếp, dựng lại khi kết nối lại |
| Thấp | Máy tắt / Protocol None hiện OEE 0 % kéo trung bình xuống | OEE trống khi mất kết nối cả ca |
| ✅ Thấp | Bộ đếm Modbus 16 bit quay vòng mất shot; dừng dịch vụ không ghi trạng thái Mất kết nối | Xử lý quay vòng; ghi Offline khi dừng |

### B. Cơ sở dữ liệu
- ✅ (gói 26p) Bật `READ_COMMITTED_SNAPSHOT` để báo cáo / sao lưu / xóa dữ liệu cũ không chặn ghi shot (cần vài giây không ai dùng).
- ✅ (gói 26p: StatusEvent / AlarmLog / AuditLog 2 năm, Notification 90 ngày, ParamChange giữ) Xóa dữ liệu cũ theo lô nhỏ (≤ 4 000 dòng) tránh khóa cả bảng; thêm thời hạn giữ cho StatusEvent, AlarmLog, ParamChange, AuditLog, NotificationUser (hiện giữ mãi, ~1,3 triệu dòng StatusEvent / năm khi đủ 19 máy).
- Chỉ mục `AlarmLog (MachineId) WHERE EndTime IS NULL`; giới hạn quét StatusEvent trong thủ tục OEE và view Grafana.

### C. Web / bảo mật
- ✅ (gói 26p – cờ Secure; anh Sơn chốt KHÔNG ép chuyển HTTP → HTTPS) Cookie đăng nhập gắn cờ `Secure` khi dùng HTTPS và chuyển HTTP → HTTPS (hiện mã phiên đi dạng chữ thường trong mạng LAN khi dùng :8080).
- ✅ (gói 26p) Mã "ghi nhớ đăng nhập" đổi mới mỗi lần dùng.
- Thông báo đẩy: chỉ nhận địa chỉ của Google / Apple / Microsoft / Mozilla; tự bỏ thiết bị lỗi nhiều lần.
- Báo cáo shot khách hàng: tự bù các ngày bị bỏ (dịch vụ tắt lúc giờ chốt); bỏ quan hệ ảnh đầu / chân trang khi chép sheet (Excel đòi sửa file).
- Lắp khuôn: kiểm + ghi trong 1 giao dịch (2 người lắp cùng khuôn cùng lúc); ảnh lưu trước khi kiểm hợp lệ → ảnh mồ côi.
- Check sheet: cột ca đêm sang ngày sau – thông báo quá hạn tự đóng sớm ~8 giờ; xóa hạng mục không bắt buộc còn giữ ảnh.
- Giao diện (✅ gói 26p: thời gian chờ 60 s / 180 s khi gửi ảnh, chặn công thức khi xuất CSV): thời gian chờ tối đa cho mỗi yêu cầu (Wi-Fi yếu làm nút Lưu khóa lâu); ảnh chụp lúc mất mạng chỉ giữ trong bộ nhớ (đóng app là mất); Tổng quan làm mới chồng nhau khi mạng chậm (ô trùng); xuất CSV chặn ô bắt đầu bằng `=`, `+`, `-`, `@`.
- Mã lỗi: nhiều chỗ `int.Parse` trả lỗi 500 + chi tiết SQL thay vì 400; giới hạn số yêu cầu đồng thời để vài báo cáo nặng không làm treo máy chủ.

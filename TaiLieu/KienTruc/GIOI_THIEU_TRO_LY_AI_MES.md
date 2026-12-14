# Giới thiệu Trợ lý AI MES — Thư ký kỹ thuật trực xưởng 24/7

> **Áp dụng cho:** Xưởng đúc nhựa ép phun KB Tech (37 máy, vận hành 2 ca: Ca ngày `08:00–20:00`, Ca đêm `20:00–08:00`)  
> **Mục tiêu:** Giảm việc ghi chép thủ công khi dừng máy và đổi ca, không bỏ sót sự cố kéo dài, và tích lũy kinh nghiệm "bệnh quen" của từng máy qua từng ngày.

---

## 1. Trợ lý AI MES là gì?

Hãy hình dung **Trợ lý AI MES** giống như một **thư ký kỹ thuật trực xưởng 24/7** ngồi ngay bên cạnh bảng theo dõi 37 máy ép nhựa:

- **Không bao giờ quên, không nghỉ ca:** Luôn dõi theo tình trạng chạy/dừng của cả 37 máy suốt ca ngày lẫn ca đêm.
- **Không đụng vào máy hay số liệu gốc:** Trợ lý chỉ *quan sát, ghi nhớ, nhắc việc và soạn sẵn biên bản* — tuyệt đối không can thiệp vào máy ép, không tự sửa số shot hay sản lượng.
- **Hỗ trợ con người ra quyết định nhanh hơn:** Tổ trưởng, kỹ thuật và quản đốc vẫn là người chốt cuối cùng, nhưng không còn phải đi hỏi từng dãy máy rồi ngồi gõ lại báo cáo mỗi lần đổi ca.

---

## 2. Bốn chức năng chính (qua ví dụ thực tế tại xưởng)

### 2.1. Báo lý do dừng máy nhanh 1–2 chạm & đọc bằng giọng nói

**Tình huống thực tế:**  
10:15 sáng, máy **A-06** dừng 45 phút do kẹt chốt đẩy (ejector) khi đang chạy khuôn `SM-X236B`.  
- *Trước đây:* Tổ trưởng thường chọn nhanh mục chung chung *"Máy hỏng"* cho xong, không kịp gõ chi tiết. Đến tối đổi ca, ca đêm nhìn vào chỉ thấy "Máy hỏng" mà không biết hỏng phần nào, đã gọi kỹ thuật chưa hay đang chờ đồ.
- *Nay với hệ thống mới:*
  - Nếu máy chỉ dừng ngắn (dưới 30 phút): chỉ cần **1 chạm** chọn nhóm lý do là lưu xong ngay.
  - Nếu máy dừng sự cố từ **30 phút trở lên** (hoặc chọn mục *Khác*): màn hình tự mở thêm các thẻ gợi ý chi tiết để **chạm thêm 1 cái** (ví dụ: *Kẹt pin/ejector*, *Lỗi nhiệt/heater*, *Lỗi cảm biến*...) và chọn trạng thái hiện tại (*Đã báo kỹ thuật*, *Đang chờ sửa*, *Đang chờ QC*, *Chờ phụ tùng*, *Đã xong*).
  - Tay đang dính dầu hoặc đang vội? Bấm nút **Micro** trên điện thoại rồi nói thẳng bằng tiếng Việt (ví dụ: *"Kẹt chốt đẩy bên khuôn động, đang chờ kỹ thuật tháo kiểm tra"*), hệ thống tự chuyển thành chữ.

---

### 2.2. Tự theo dõi sự cố & nhắc việc (không bỏ quên máy nằm lâu)

**Tình huống thực tế:**  
14:10 chiều, tổ trưởng báo máy **A-06** đang ở trạng thái *"Chờ phụ tùng"*.  
- Ngay khi tổ trưởng bấm lưu, Trợ lý AI tự ghi máy **A-06** vào **"Sổ theo dõi sự cố"** và **tự đặt chuông hẹn 30 phút sau kiểm tra lại**.
- Đến **14:40**, Trợ lý nhìn lại bảng máy:
  - Nếu **A-06 đã chạy lại bình thường**: Trợ lý tự gạch tên khỏi danh sách cần nhắc, không làm phiền ai.
  - Nếu **A-06 vẫn đang nằm im**: Trợ lý bật một thẻ cảnh báo gọn trên mục **Cảnh báo** (và hiện chấm đỏ ở biểu tượng chuông trên điện thoại của quản đốc/tổ trưởng) để nhắc xử lý, tránh tình trạng máy nằm quên cả nửa ca.
- Ngoài ra, nếu một máy **không dừng hẳn nhưng cứ chạy vài phút lại dừng vặt liên tục** (ví dụ dừng ngắn 4–5 lần trong vòng 2 giờ), Trợ lý cũng tự nhận ra dấu hiệu bất thường và nhắc kỹ thuật kiểm tra sớm trước khi hỏng nặng.

---

### 2.3. Tự động soạn Biên bản giao ca chuẩn KakaoTalk

**Tình huống thực tế:**  
19:50 tối, chỉ còn 10 phút nữa là giao ca từ Ca ngày sang Ca đêm.  
- *Trước đây:* Tổ trưởng phải mở nhiều bảng xem hôm nay chạy được bao nhiêu máy, tổng sản lượng bao nhiêu, máy nào đang hỏng dở, quản đốc có dặn dò gì ưu tiên không, rồi tự gõ tin nhắn dài gửi lên nhóm KakaoTalk.
- *Nay với Trợ lý AI:*
  - Đúng **19:50** (và **07:50** buổi sáng), Trợ lý tự gom toàn bộ dữ liệu thực tế của ca đó: số máy đang chạy, tổng shot, tổng sản phẩm, hiệu suất OEE, các sự cố còn tồn sang ca sau và mọi **Ghi chú / Chỉ thị ưu tiên** quản đốc đã nhắn trong ca.
  - Trợ lý soạn sẵn một **bản tin giao ca tiếng Việt có dấu, cực gọn (dưới 750 ký tự)**, đi thẳng vào việc cần làm cho ca sau.
  - Ngay cả vào **ngày nghỉ Chủ nhật** hoặc khi cả dãy máy tắt theo kế hoạch, Trợ lý cũng tự biết gộp gọn thành 1 dòng (ví dụ: *"16 máy dừng nghỉ xưởng theo kế hoạch"*) thay vì liệt kê dài lê thê từng máy.
  - Tổ trưởng chỉ cần mở mục **Giao ca AI** trên điện thoại, liếc qua 10 giây, bấm **Copy KakaoTalk** rồi dán thẳng vào nhóm xưởng. Nếu giữa ca quản đốc muốn xem sớm, chỉ cần bấm nút **Tạo lại** là sau khoảng 15 giây có ngay bản cập nhật mới nhất.

---

### 2.4. Tự rút kinh nghiệm mỗi đêm — càng chạy lâu càng hiểu "tính nết" từng máy

**Tình huống thực tế:**  
Trong 1 tuần, máy **B-12** đã 3 lần phải dừng vì lỗi nhiệt vùng vòi phun khi chạy hàng nhựa cứng; ngoài ra hôm nay tổ trưởng có bấm nút **Sửa sai AI** trên điện thoại để góp ý: *"Máy A-06 dừng thay khuôn theo kế hoạch, không cần báo cảnh báo đỏ"*.
- Đúng **02:30 sáng mỗi ngày** (sau khi hệ thống sao lưu dữ liệu lúc 02:00 và xưởng đang chạy ổn định), Trợ lý AI dành ít phút **"đọc lại nhật ký cả ngày"**:
  - Ghi nhớ vào hồ sơ riêng của máy **B-12** rằng máy này đang có xu hướng lặp lại lỗi nhiệt vòi phun — lần sau máy B-12 vừa báo lỗi nhiệt, Trợ lý sẽ nhắc ngay: *"Máy này đã bị tương tự 3 lần trong tuần, nên kiểm tra đầu dò nhiệt/dây nhiệt"*.
  - Ghi nhận ngay góp ý từ nút **Sửa sai AI** của tổ trưởng vào sổ quy tắc để lần sau không báo nhầm nữa.
  - Tự dọn gọn các sự cố đã xử lý xong để sổ nhớ của cả 37 máy luôn sạch, nhẹ và chính xác.

---

## 3. Logic hoạt động xuyên suốt 24 giờ của Trợ lý AI

Trợ lý hoạt động theo **4 nhịp rõ ràng**, tách biệt giữa lúc xử lý nhanh trong ca và lúc suy nghĩ sâu vào ban đêm:

```mermaid
flowchart LR
    A["1. Quan sát liên tục\n(24/7 từng giây)"] --> B{"Có việc đáng chú ý?\n(Lọc bỏ nhiễu vặt)"}
    B -- "Không\n(máy chạy đều / chớp tín hiệu)" --> A
    B -- "Có\n(Dừng lâu / Dừng vặt lặp lại /\nTổ trưởng gửi ghi chú)" --> C["2. Mở sổ nhớ máy\n& Nhắc việc theo hẹn"]
    C --> D["3. Đổi ca 07:50 & 19:50\n(hoặc bấm Tạo lại)\nXuất bản nháp KakaoTalk"]
    D --> E["4. Rạng sáng 02:30\nTổng hợp kinh nghiệm ngày\n& Học từ nút Sửa sai AI"]
    E --> A
```

| Thời điểm | Trợ lý AI đang làm gì? | Người dùng ở xưởng thấy gì? |
| :--- | :--- | :--- |
| **Liên tục trong ca** | Lắng nghe trạng thái 37 máy và các lần tổ trưởng nhập lý do dừng / gửi ghi chú ca. **Tự động lọc bỏ nhiễu** (chớp tín hiệu, dừng thử vài chục giây) để không spam. | Không bị làm phiền khi xưởng chạy êm. Chỉ hiện chấm đỏ khi có sự cố thật hoặc cảnh báo cần chú ý. |
| **Khi có sự cố / Chờ sửa** | Ghi nhận sự cố vào hồ sơ riêng của máy đó, đặt hẹn tự kiểm tra lại sau 30 phút (hoặc tùy loại sự cố). | Thẻ cảnh báo gọn trên tab **Cảnh báo** kèm 3 nút: *Xác nhận*, *Sửa sai AI*, *Ẩn*. |
| **07:50 & 19:50 hàng ngày** | Chốt số liệu thực tế của ca, ghép cùng sự cố tồn và chỉ thị của quản đốc để soạn sẵn biên bản giao ca. | Mở tab **Giao ca**, xem nhanh trong 10 giây, bấm **Copy KakaoTalk** là xong. |
| **02:30 sáng mỗi ngày** | Đọc lại toàn bộ nhật ký 24 giờ qua, cập nhật "bệnh quen" của từng máy, tiếp thu các góp ý *Sửa sai AI* và dọn gọn việc đã đóng. | Sáng hôm sau Trợ lý hiểu xưởng sát thực tế hơn, nhắc đúng bệnh và gọn gàng hơn. |

---

## 4. Cách sử dụng nhanh trên điện thoại

Trên điện thoại, màn hình **Giao ca AI** được chia gọn thành **3 tab** để không phải cuộn dài:

1. **Tab `Giao ca`:** Xem bản nháp giao ca mới nhất. Có sẵn 3 nút trên cùng 1 hàng: **Copy KakaoTalk** · **Tạo lại** · **Sửa sai AI**.
2. **Tab `Cảnh báo`:** Xem các máy đang có sự cố tồn hoặc dừng ngắn lặp lại bất thường cần chú ý. Bấm **Xác nhận** khi đã nắm thông tin, **Ẩn** nếu không cần xem nữa, hoặc **Sửa sai AI** để dạy lại Trợ lý.
3. **Tab `Ghi chú`:** Quản đốc hoặc tổ trưởng gửi nhanh chỉ thị cho ca sau (chọn 1 máy cụ thể hoặc toàn xưởng, chọn *Ghi chú thường* hoặc *Chỉ thị ưu tiên*, hỗ trợ bấm **Micro** đọc giọng nói). Ghi chú này sẽ tự động được đưa vào bản giao ca tiếp theo.

---

## 5. Nguyên tắc an toàn để xưởng yên tâm 100%

- **Tuyệt đối không điều khiển máy:** Trợ lý chỉ có quyền *xem* số liệu từ MES, không thể tác động vào máy ép nhựa, không thể sửa số shot hay dữ liệu sản lượng gốc.
- **Độc lập hoàn toàn với MES chính:** Nếu mất mạng internet hoặc tạm tắt Trợ lý AI để bảo trì, hệ thống MES ghi nhận shot, bảng điện tử và màn hình web xưởng vẫn hoạt động bình thường 100%.
- **Con người luôn nắm quyền quyết định:** Mọi bản giao ca đều là *bản nháp* để tổ trưởng duyệt trước khi dán sang KakaoTalk; mọi cảnh báo đều có nút **Sửa sai AI** để xưởng trực tiếp uốn nắn Trợ lý theo đúng thực tế sản xuất tại KB Tech.

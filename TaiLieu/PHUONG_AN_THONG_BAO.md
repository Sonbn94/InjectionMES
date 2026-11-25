# Thông báo đẩy trên app MES (19/11/2026)

> **Trạng thái:** ĐỢT 1 ĐÃ LÀM – gói `2026-11-19r_thong_bao_day`.
> - **Công tắc gửi push để TẮT**: anh Sơn bật và thử thực tế ngày 20/11. Xem mục 0 bên dưới.
> - Khi TẮT, thông báo vẫn được tạo và hiện ở chuông 🔔 trong app, chỉ không gửi tới điện thoại.

## 0. Ngày mai bật và thử (Android + iPhone)

1. **Quản trị → Thông báo → Cài đặt.**
   - Ô **Liên hệ**: điền email thật của công ty, dạng `mailto:it@…` hoặc trang web `https://…`. iPhone (Apple) từ chối tên miền ảo; đã thử: `.invalid` bị từ chối.
   - Xem lại từng loại (bấm dòng để sửa): người nhận, ngưỡng, mẫu tin.
   - **Chưa** tick "Gửi thông báo đẩy" vội.
2. **Trên mỗi điện thoại thử:**
   - Mở app MES bằng `https://<server>:8443`, đã cài chứng chỉ như khi dùng camera.
   - **iPhone:** Safari → Chia sẻ → **Thêm vào MH chính**, mở app từ biểu tượng đó (iOS ≥ 16.4).
   - Menu → **🔔 Thông báo trên máy này** → **Bật thông báo trên máy này** → cho phép → **Gửi thử cho tôi**.
   - "Gửi thử" chạy cả khi công tắc chính đang tắt.
   - Nhận được tin "Thử thông báo MES" là đường gửi đã thông.
3. Thử đủ Android (Chrome) và iPhone xong thì tick **Gửi thông báo đẩy tới điện thoại** → **Lưu**.
4. **Theo dõi** ở tab **Nhật ký gửi**: số máy nhận, số lỗi, ghi chú. Tab **Thiết bị đã bật**: ai đã bật, lỗi gần nhất của từng máy.

**Lưu ý dữ liệu thật (19/11):**
- Xưởng **chưa có tài khoản Tổ trưởng**; 14 tài khoản là Kỹ thuật. Vì vậy "Máy dừng lâu" mặc định gửi cả Tổ trưởng **và Kỹ thuật**.
- Nên thu hẹp lại (chọn từng người) để không làm phiền cả 14 người.
- **A-06** đang mất kết nối từ 18/11 → Quản trị sẽ thấy thông báo "A-06 mất kết nối" ở chuông ngay khi cài.

**Đã kiểm tra (19/11, bản sao DB):**
- Mã hóa khớp bộ số mẫu RFC 8291 (`MesWeb.exe /pushtest`).
- Gửi tới máy chủ đẩy thật bằng đăng ký giả:
  - **Google**: 410, nghĩa là đã qua bước xác thực VAPID, chỉ báo thiết bị không tồn tại.
  - **Apple**: với Liên hệ thật thì 400 BadDeviceToken, nghĩa là chữ ký đúng; với tên miền ảo thì 403 BadJwtToken.
  - **Mozilla**: 404.
  - Thiết bị báo hết hạn (404 / 410) được tự xóa.
- **Chưa thử trên điện thoại thật**: trình duyệt dùng để thử chặn quyền thông báo.

Anh Sơn chốt 19/11: không dùng KakaoTalk / Telegram / Zalo. Gửi **thông báo đẩy ngay trên app MES** (app đã cài trên điện thoại từ `https://<server>:8443`). Có **trang cài đặt** để Quản trị chỉnh: loại thông báo nào bật, nội dung tin, khi nào gửi, gửi cho ai.

## 1. Người dùng thấy gì

- **Trên điện thoại** (app MES đã cài): thông báo hiện ở màn hình khóa / thanh thông báo như tin nhắn, kể cả khi đang không mở app. Bấm vào → mở **đúng chỗ cần xử lý** (Lý do dừng của máy đó, Hoạt động máy, Shot khuôn của khuôn đó…).
- **Trong app / trên máy tính**: chuông 🔔 ở đầu trang, số đỏ = thông báo chưa đọc, danh sách 7 ngày gần nhất. Có cả khi máy tính không bật push (mở bằng `http://…:8080`).
- **Bật thông báo**: lần đầu mở app, người dùng bấm **"Bật thông báo"** (điện thoại hỏi cho phép). Tắt / bật lại ở Menu → Thông báo của tôi.

## 2. Trang cài đặt (Quản trị → **Thông báo**, chỉ Quản trị sửa)

### 2.1 Bảng loại thông báo
Mỗi dòng là một loại. Các cột chỉnh được:

| Cột | Ý nghĩa |
|---|---|
| **Bật** | Tắt thì không gửi |
| **Khi nào gửi** | Ngưỡng của loại đó (số phút, %…) |
| **Gửi cho** | Vai trò (Tổ trưởng / Kỹ thuật / Quản trị) và / hoặc từng người |
| **Máy áp dụng** | Tất cả hoặc chọn máy / khu |
| **Giờ gửi** | Cả ngày, hoặc chỉ trong ca / khung giờ (ví dụ không gửi 22:00–06:00 trừ loại khẩn) |
| **Nhắc lại** | Chưa xử lý sau N phút thì gửi lại, tối đa M lần (0 = không nhắc) |
| **Mức** | Thường / Khẩn (khẩn: rung + âm thanh, bỏ qua giờ yên lặng) |
| **Tiêu đề, Nội dung** | Mẫu tin có biến, xem trước ngay bên cạnh |

### 2.2 Loại thông báo đề xuất (mặc định)

| Loại | Mặc định gửi khi | Gửi cho | Ví dụ nội dung (mẫu sửa được) |
|---|---|---|---|
| Máy dừng lâu | Dừng ≥ 15 phút chưa có lý do | Tổ trưởng | `{may} dừng {phut} phút – chưa có lý do` |
| Máy lỗi | Lỗi ≥ 5 phút | Kỹ thuật, Tổ trưởng | `{may} lỗi {phut} phút: {loi}` |
| Mất kết nối | Máy mất kết nối ≥ 10 phút | Quản trị | `{may} mất kết nối từ {gio}` |
| Chu kỳ chậm | Chu kỳ chậm hơn chuẩn ≥ 10% trong 30 phút | Kỹ thuật | `{may} chu kỳ {chu_ky}s, chuẩn {chuan}s (+{lech}%)` |
| Khuôn sắp bảo dưỡng | Shot từ lần BD ≥ 90% chu kỳ | Kỹ thuật | `Khuôn {khuon} đã {shot}/{chu_ky_bd} shot – sắp đến hạn bảo dưỡng` |
| Khuôn quá hạn bảo dưỡng | ≥ 100% | Kỹ thuật, Quản trị (khẩn) | `Khuôn {khuon} QUÁ HẠN bảo dưỡng ({shot}/{chu_ky_bd})` |
| Số đếm khuôn chờ xác nhận | Có lần đọc lệch cần trưởng ca xác nhận | Tổ trưởng | `Khuôn {khuon}: số đếm lệch {lech}, chờ xác nhận` |
| Nhắc lý do dừng cuối ca | 30 phút trước hết ca, còn lần dừng chưa có lý do | Tổ trưởng | `Ca {ca}: còn {so_lan} lần dừng chưa có lý do ({phut} phút)` |
| Tóm tắt ca | Hết ca | Quản trị (tắt sẵn) | `Ca {ca} {ngay}: OEE {oee}% · {shot} shot · dừng {phut_dung} phút` |
| Hệ thống | Collector ngừng ghi dữ liệu ≥ 5 phút, ổ đĩa đầy, sao lưu lỗi | Quản trị (khẩn) | `MES: {noi_dung}` |
| *(sau)* Lệch điều kiện đúc | khi làm mục này | Kỹ thuật | |

Biến dùng được: `{may} {khuon} {phut} {gio} {ngay} {ca} {loi} {so_lan} {shot} {chu_ky} {chuan} {lech} {oee}`… Trang cài đặt liệt kê biến của từng loại và có nút **Gửi thử cho tôi**.

### 2.3 Chống làm phiền
- **Một sự cố chỉ báo một lần** (máy dừng 2 tiếng không nhận 8 tin); nhắc lại chỉ theo cột *Nhắc lại*.
- **Tự hết** khi đã xử lý: máy chạy lại / đã gán lý do / đã xác nhận → không nhắc nữa, trong chuông ghi "đã xử lý".
- **Gộp** khi nhiều máy cùng lúc (ví dụ mất điện): 1 tin "5 máy dừng: A-01, A-02…".
- Mỗi người được tự tắt loại không liên quan (nếu Quản trị cho phép từng loại).

### 2.4 Nhật ký gửi
Thời gian, loại, nội dung, người nhận, gửi được / lỗi (điện thoại đã gỡ app, hết hạn đăng ký…). Đăng ký hỏng tự xóa.

## 3. Kỹ thuật

- **Chuẩn Web Push (VAPID)** – không cần tài khoản bên thứ ba. MesWeb gửi qua dịch vụ đẩy của Google (Android / Chrome) hoặc Apple (iPhone).
  - Server cần Internet: **đang có** (đã push GitHub được).
  - Điện thoại cần có mạng (wifi xưởng hoặc 4G).
- **Điều kiện trên điện thoại:**
  - Phải mở bằng **HTTPS `:8443`** và đã cài chứng chỉ (như hiện nay để dùng camera).
  - **Android:** Chrome, bật cho phép thông báo.
  - **iPhone:** iOS **16.4 trở lên** và app phải được **"Thêm vào màn hình chính"**; Safari thường không nhận.
  - Chế độ tiết kiệm pin của một số máy Android có thể làm tin đến trễ.
- **MesWeb**:
  - Luồng nền kiểm tra sự kiện mỗi 30 giây (`Notify.cs`), đọc dữ liệu có sẵn (`MachineLive`, `StatusEvent`, `vw_MoldShotStatus`).
  - **Máy dừng lâu** dùng đúng cách gộp lần dừng của trang Lý do dừng.
  - Mã hóa tin theo chuẩn (`WebPush.cs`, **không thêm thư viện**):
    - khóa chung ECDH lấy qua `DeriveKeyFromHmac` (đúng HKDF-Extract);
    - AES-128-GCM tự ghép từ AES-ECB + GHASH;
    - VAPID ký ES256 bằng `ECDsa`.
  - Khóa VAPID tự tạo lần đầu, lưu `WebSetting` 'NotifyVapid'. **Đừng xóa**: đổi khóa thì mọi máy phải bật lại.
- **DB** (gói SQL mới):
  - `PushSubscription`: người dùng – thiết bị – khóa.
  - `NotifyRule`: cài đặt từng loại.
  - `NotifyLog`: lịch sử gửi, để hiện chuông.
- **Quyền:**
  - Trang **Thông báo** nằm trong Quản trị, chỉ Admin sửa.
  - Người dùng chỉ bật / tắt thông báo của chính mình.

## 4. Chia đợt (ước tính)

| Đợt | Nội dung | Thời gian |
|---|---|---|
| 1 | Bật thông báo trên điện thoại, chuông 🔔, trang cài đặt (bật / ngưỡng / người nhận / mẫu tin / giờ gửi / nhắc lại), nhật ký; loại: Máy dừng lâu, Máy lỗi, Mất kết nối, Khuôn sắp / quá hạn bảo dưỡng, Hệ thống, nút Gửi thử | 3–4 ngày |
| 2 | Chu kỳ chậm, Số đếm chờ xác nhận, Nhắc lý do dừng cuối ca, Tóm tắt ca, gộp nhiều máy, người dùng tự tắt từng loại | 2 ngày |

**Cần trước khi làm / thử:**
- Danh sách điện thoại thật sẽ dùng (Android hay iPhone, đời nào) để thử.
- 1–2 người tổ trưởng / kỹ thuật thử 1 tuần trước khi bật cho cả xưởng.

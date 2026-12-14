# Hướng dẫn vào MES bằng 4G qua VPN Tailscale

Mục đích: dùng điện thoại (4G, Wi-Fi nhà) vào MES như đang ở trong xưởng, **không mở cổng router**. Chỉ máy đã cài Tailscale và đăng nhập đúng tài khoản Tailscale mới thấy được server.
Lớp thứ 2 nằm trong MES: tài khoản MES phải được **tick "Cho dùng VPN"** (Hệ thống → Người dùng) mới đăng nhập được từ ngoài mạng công ty.

## Làm 1 lần (Quản trị)
1. Vào https://login.tailscale.com tạo tài khoản (đăng nhập bằng Google / Microsoft của công ty). Gói Personal miễn phí đủ cho vài người.
2. **Trên server MES**: tải Tailscale cho Windows (https://tailscale.com/download) → cài → Log in cùng tài khoản. Xong, server có địa chỉ dạng `100.x.y.z` (xem trong biểu tượng Tailscale ở khay hệ thống, hoặc trang Machines).
3. Trang https://login.tailscale.com/admin/machines → chọn máy server → menu ⋯ → **Disable key expiry** (không thì sau ~180 ngày server tự rớt khỏi VPN).
4. **Trên điện thoại**: cài app Tailscale (App Store / Google Play) → đăng nhập cùng tài khoản → bật công tắc.
5. Mở trình duyệt điện thoại: `http://100.x.y.z` (địa chỉ của server ở bước 2) → đăng nhập MES như bình thường.
6. Trong MES: Hệ thống → Người dùng → bấm tài khoản → tick **Cho dùng VPN** → Lưu. Tài khoản Quản trị có sẵn dấu tick sau khi cài gói 27b.

## Cho thêm người dùng VPN
- Trong Tailscale: mời họ vào tailnet (Users → Invite) hoặc dùng "Share" riêng máy server cho tài khoản của họ.
- Trong MES: tick "Cho dùng VPN" cho tài khoản MES của họ.
- Muốn thu hồi: bỏ tick (có hiệu lực trong ~1 phút) và/hoặc gỡ họ khỏi Tailscale.

## Điều cần biết
- Trong mạng công ty (192.168.x, 10.x, 172.16-31.x) tick này không có tác dụng – ai cũng vào như cũ.
- Mạng ngoài = mọi địa chỉ khác, gồm Tailscale `100.64.0.0/10`. Nếu thêm VPN khác có dải riêng và muốn coi là nội bộ: Cài đặt hệ thống → Đăng nhập & bảo mật → "Dải mạng nội bộ thêm".
- Tắt hẳn giới hạn: Cài đặt hệ thống → bỏ ô "Truy cập từ ngoài mạng công ty chỉ cho tài khoản được tick VPN".
- Bị chặn sẽ ghi vào Nhật ký thao tác: "Đăng nhập bị chặn".
- Dùng `http://` qua Tailscale vẫn được mã hoá (WireGuard), không cần HTTPS riêng.
- Thông báo đẩy (Web Push) trên điện thoại cần HTTPS hợp lệ nên có thể không nhận được khi ở ngoài; mở app và xem trực tiếp thì bình thường.

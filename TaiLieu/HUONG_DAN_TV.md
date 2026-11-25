# Màn hình TV xưởng bằng Grafana (24/11/2026)

MES dùng **Grafana** (cổng 3000) cho màn hình TV – xem **không cần đăng nhập** (chỉ xem), cập nhật mỗi 10 giây.

| Dashboard | Địa chỉ (kiosk = ẩn thanh menu) | Nội dung |
|---|---|---|
| 0. Sơ đồ xưởng | `http://192.168.10.10:3000/d/mes-floor?kiosk` | Sơ đồ ô máy theo vị trí xưởng |
| **5. Andon TV** | `http://192.168.10.10:3000/d/mes-andon?kiosk` | Chữ lớn: số máy chạy / dừng / lỗi / mất kết nối, OEE ca, shot ca, việc check sheet đang mở, mục NG 24 giờ, khuôn chờ nhập số / quá hạn bảo dưỡng, bảng máy cần chú ý, bảng việc đang mở |
| 1. Tổng quan xưởng, 2. OEE, 3. Chi tiết máy | `.../d/mes-overview`, `mes-oee`, `mes-machine` | Xem chi tiết |
| 4. Check sheet | `.../d/mes-checksheet` | NG theo ngày / hạng mục / máy, đúng hạn theo người, việc đang mở |

## Tự xoay nhiều màn (playlist)
Playlist nằm trong cơ sở dữ liệu của Grafana nên tạo bằng tài khoản Quản trị Grafana:
1. Chạy `Scripts\TaoPlaylistGrafana.ps1` trên server (hỏi mật khẩu admin Grafana, không lưu ở đâu). Mặc định xoay **Andon → Sơ đồ xưởng → Tổng quan → Check sheet**, mỗi màn 30 giây (`-GiayMoiMan 20` để đổi).
2. Script in địa chỉ playlist dạng `http://192.168.10.10:3000/playlists/play/<mã>?kiosk` – mở địa chỉ này trên TV.
(Hoặc trong Grafana: Dashboards → Playlists → New playlist → thêm 4 dashboard → Start playlist → chọn chế độ Kiosk.)

## Cài máy tính nối TV
- Mở Chrome toàn màn hình: `chrome.exe --kiosk "http://192.168.10.10:3000/d/mes-andon?kiosk"` (hoặc địa chỉ playlist).
- Đặt lệnh trên vào **Startup** của Windows để TV tự mở khi bật máy; tắt chế độ ngủ màn hình.
- Sửa nội dung dashboard: đăng nhập admin Grafana (TV không sửa được).

## Sửa / thêm panel Andon
Nguồn: `CongCu\TaoDashboardAndon.ps1` (chỉnh rồi chạy lại để ghi `Grafana\dashboards\05-andon-tv.json`; Grafana tự nạp lại sau tối đa 60 giây). Dữ liệu lấy từ view `vw_MachineOverview`, `vw_MoldShotStatus`, `vw_CsActionFlat`, `vw_CsResultFlat` (tài khoản chỉ đọc `mes_grafana`).

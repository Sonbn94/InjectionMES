# Lý do dừng – gộp lần dừng, chỉ hỏi lần dừng dài (19/11/2026)

Gói `2026-11-19q_ly_do_dung_gop`. File này giải thích **vì sao** và **tính thế nào**, để sau này chỉnh ngưỡng hoặc làm báo cáo (Grafana) cho đúng.

## 1. Vấn đề

Số liệu thật 7 ngày (12–19/11/2026, 6 máy đang kết nối):

| Độ dài 1 lần dừng / lỗi | Số lần | Tổng phút |
|---|---:|---:|
| dưới 1 phút | 1 182 | 271 |
| 1 – 3 phút | 136 | 226 |
| 3 – 5 phút | 25 | 97 |
| 5 – 15 phút | 26 | 226 |
| 15 – 60 phút | 12 | 373 |
| trên 60 phút | 16 | 6 108 |

- Collector ghi mỗi lần máy đổi trạng thái (chạy → dừng → lỗi → chạy…). Một lần máy dừng thật (thay khuôn, chờ liệu…) thường bị chặt thành **hàng chục dòng**: bấm dừng khẩn, reset lỗi, chạy thử vài shot, lại dừng…
- Trang Lý do dừng cũ hiện **từng dòng** từ 3 phút trở lên. Tổ trưởng nhìn danh sách dài, trùng lặp, nên **chỉ 17 / ~1 400 dòng có lý do (≈1%)**. Khi đó OEE cho biết mất bao nhiêu giờ nhưng không biết **vì sao**.

## 2. Cách làm mới

### 2.1 Gộp thành "lần dừng"
Một **lần dừng** của 1 máy = chuỗi các đoạn Dừng / Lỗi (xen cả Mất kết nối) liền nhau. Chuỗi chỉ bị tách khi máy **chạy liên tục ≥ 120 giây** (chỉnh được).
- Chạy thử vài shot rồi lại dừng (< 2 phút) → vẫn là cùng một lần dừng.
- **Phút dừng** = tổng thời gian Dừng + Lỗi trong lần đó (không tính đoạn chạy thử, không tính mất kết nối). Cột hiện thêm "/ tổng khoảng" nếu khác nhau từ 1 phút trở lên (ví dụ `124,8 / 126,2`).
- **Số lần** = số đoạn Dừng/Lỗi đã gộp. **Lỗi máy** = nội dung lỗi kéo dài nhất + tổng phút lỗi.

### 2.2 Chỉ hỏi lý do lần dừng dài
- Mặc định **chỉ lần dừng từ 5 phút** mới cần lý do (ngưỡng do Quản trị đặt, nút **⚙ Ngưỡng** trên trang).
- Lần dừng ngắn hơn **không cần lý do**, nhưng vẫn được **thống kê** ở dòng tóm tắt trên bảng ("dừng ngắn N lần, X phút"). Đây là hao hụt tốc độ / dừng vặt, xử lý bằng cải tiến chứ không bằng ghi lý do từng lần.

Hiệu quả trên cùng 7 ngày: **~1 400 dòng → 41 lần dừng (≈6 lần / ngày cho 6 máy)**, nhưng 41 lần này chiếm **≈96% tổng thời gian dừng** (≈7 000 / 7 300 phút). 270 lần dừng ngắn còn lại chỉ ≈309 phút.

### 2.3 Gán lý do
- Đánh dấu một hoặc nhiều lần dừng → chọn Lý do → **Gán**. Web gán lý do cho **mọi đoạn Dừng/Lỗi bên trong** (bảng `StatusEvent` như cũ), nên OEE, `vw_StatusInterval`, Grafana **không phải đổi cách tính**.
- Lần dừng đã có lý do một phần: cột Lý do ghi "(còn N lần chưa có)" và vẫn nằm trong danh sách "chưa có lý do".
- Lần dừng **đang diễn ra** ghi "đang dừng" (màu cam). Gán sớm được, nhưng nếu máy còn dừng tiếp thì các đoạn mới sinh ra sau đó sẽ hiện lại để gán nốt.

### 2.4 Gợi ý lý do (người dùng vẫn phải bấm Gán)
| Điều kiện | Gợi ý |
|---|---|
| Dừng ≥ 4 giờ và thời gian lỗi < 10% | Không có kế hoạch sản xuất (`KHONGKH`) |
| Ngắn hơn, có **lắp / tháo khuôn** từ 10 phút trước đến 10 phút sau lần dừng | Thay khuôn / chỉnh khuôn (`KHUON`) |

Đánh dấu các lần có cùng gợi ý → ô Lý do tự điền gợi ý đó (nếu chưa tự chọn tay). Mã lý do bị xóa khỏi Danh mục thì không gợi ý.

### 2.5 Nhắc việc
- Số đỏ cạnh **Lý do dừng** (menu bên trái và thanh dưới điện thoại) = số lần dừng ≥ ngưỡng **trong 24 giờ qua** chưa có lý do. Tự cập nhật 2 phút/lần, chỉ hiện với người có quyền nhập lý do.
- Gợi ý vận hành: tổ trưởng xem số đỏ **trước khi giao ca**, đưa về 0.

### 2.6 Bảng cũ
Ô **Từng sự kiện** = bảng cũ (mỗi lần đổi trạng thái 1 dòng, không gộp, mặc định từ 3 phút) – dùng khi cần soi chi tiết. Xuất CSV theo đúng bảng đang xem.

## 3. Cấu hình

`dbo.WebSetting`, Name = `Downtime`, Value = `{"minMinutes":5,"runSec":120}` (chưa có dòng = mặc định 5 phút / 120 giây). Chỉ **Quản trị** đổi được (nút ⚙ Ngưỡng), có ghi Nhật ký thao tác.
- `minMinutes` 1 – 240: hỏi lý do từ bao nhiêu phút.
- `runSec` 0 – 1800: máy chạy liên tục bao lâu thì coi là hết lần dừng (0 = không gộp qua đoạn chạy nào).

Không đổi cấu trúc DB.

## 4. API (MesWeb)

| API | Việc |
|---|---|
| `GET /api/downtime/groups?from&machine&minMinutes&onlyNoReason` | Danh sách lần dừng đã gộp (cột `Ids` = các `StatusEvent.Id` Dừng/Lỗi bên trong) |
| `GET /api/downtime/pending?from&machine` | Ngưỡng + số lần dài / chưa có lý do / dừng ngắn (mặc định 24 giờ qua) |
| `POST /api/downtime/settings` | Lưu ngưỡng (Quản trị) |
| `POST /api/downtime/reason` | Như cũ, nhận tới 20 000 id, ghi theo lô 1 000 |
| `GET /api/downtime` | Bảng cũ "Từng sự kiện" (giữ nguyên) |

## 5. Để sau
- Màn TV / báo cáo dùng **Grafana** (anh Sơn chọn): biểu đồ Pareto phút dừng theo lý do, theo máy; tỉ lệ phút dừng có lý do. Có thể làm view SQL gộp lần dừng giống `/api/downtime/groups` nếu Grafana cần.
- Bỏ qua lần dừng nằm trọn trong giờ nghỉ ca (`ShiftBreak`).
- Thêm gợi ý từ mã lỗi máy (ví dụ lỗi nhiệt độ → Hỏng máy) khi đã có đủ dữ liệu gán tay để đối chiếu.

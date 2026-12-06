# Lộ trình Nâng cấp Trợ lý AI MES (Lưu cho giai đoạn sau)

> **Ngày lập:** 06/12/2026  
> **Cơ sở:** Số liệu thực tế 14 ngày gần nhất trên DB `MES` của xưởng KB Tech (37 máy).  
> **Trạng thái đợt 1 (`2026-12-06c` — triển khai ngay):**
> - Tự dọn thẻ cảnh báo cũ khi đã *Sửa sai AI* / tự thay thế bản nháp giao ca cũ cùng ca.
> - Bổ sung quy ước nghiệp vụ xưởng về *xả nhựa trục vít trước tan ca / nghỉ xưởng*.
> - **Mục 1:** Lọc "bệnh ẩn" trong `AlarmLog` (`BATTERY LOW`, mất pha `SINGLE PHASE`, `OVERTRAVEL`, `POWER MUST BE OFF` — loại trừ nhiễu `EMERGENCY`).
> - **Mục 2 (pha 1):** "Cảnh sát thông số ép" phát hiện máy bị chỉnh `ParamChange` dồn dập bất thường trong 2 giờ (loại trừ thời điểm vừa thay khuôn).
> - **Mục 6:** Đẩy Web Push thẳng về điện thoại qua `Notify.cs` khi có bản nháp giao ca mới (`AGENT_HANDOVER`) hoặc cảnh báo khẩn (`AGENT_ALERT`).

---

## Các mục lưu lại để triển khai ở giai đoạn sau

### 1. Tự "giải mã" cụm `DUNGNGAN` & `KHAC` vào chu kỳ Dreaming `02:30` sáng
- **Bối cảnh thực tế (14 ngày):** `KHAC` có **6.149 lần**, `DUNGNGAN` có **3.784 lần**, `(CHƯA NHẬP)` có **2.639 lần** — là vùng mù lớn nhất của dữ liệu dừng máy.
- **Cách hoạt động đề xuất:**
  - Trong phiên Dreaming `02:30` sáng, bổ sung 1 truy vấn read-only lấy Top 3–5 máy có nhiều `DUNGNGAN` hoặc `KHAC` nhất trong 24 giờ qua.
  - Ghép chéo mốc thời gian dừng của từng máy với `AlarmLog` và `ParamChange` xảy ra trong ±5 phút quanh thời điểm dừng.
  - Agent viết nhận định ngắn gọn vào `wiki/machines/<Máy>.md` và 1 dòng gợi ý bảo trì cho bản giao ca sáng `07:45` (ví dụ: *"B-03 hôm qua dừng ngắn 18 lần, đa phần đi kèm chỉnh áp phun + lỗi Overtravel → đề xuất kiểm tra cơ cấu kẹp/cảm biến"*).
- **Lợi ích:** Biến hàng nghìn dòng `DUNGNGAN`/`KHAC` vô nghĩa thành gợi ý sửa đúng bệnh cho tổ bảo trì.

---

### 2. Cảnh báo trễ tiến độ Kế hoạch sản xuất (`PlanShift`) giữa ca
- **Bối cảnh thực tế:** DB đã có đầy đủ `dbo.PlanShift` (1.135 dòng) và `dbo.OeeShift` (955 dòng), sản lượng thực tế 15.400–22.300 shot/ca, OEE 78–84,6%.
- **Cách hoạt động đề xuất:**
  - Tạo View chỉ-đọc `dbo.vw_AgentPlanProgress` nối `PlanShift` + `OeeShift` + `MachineLive` theo ca hiện tại.
  - Thêm 2 mốc standing timer giữa ca: **`14:00`** (giữa ca ngày) và **`02:00`** (giữa ca đêm).
  - Nếu máy đang chạy đơn hàng có `PlanQty > 0` mà tiến độ thực tế dự phóng cuối ca **thiếu > 20%** (hoặc đã dừng lâu khiến không thể kịp đơn) → gửi 1 thẻ cảnh báo gọn gộp tất cả máy đang chậm đơn để quản đốc kịp điều phối người/khuôn.
- **Lợi ích:** Phát hiện nguy cơ trễ đơn trước 6 tiếng thay vì đến lúc giao ca mới biết thiếu hàng.

---

### 3. Nhắc chéo Bộ đếm khuôn lệch (`MoldCounter`), Khuôn > 4.000 shot/24h (`#14`) & Check sheet đầu ca (`CsSheet`)
- **Bối cảnh thực tế:**
  - `MoldCounter` có **25 / 327 lần đọc bị lệch > 50 shot** trong 14 ngày (~7,6%).
  - Đã có kế hoạch mở rộng `#14` (cảnh báo khuôn vượt 4.000 shot/24h).
  - Xưởng đang vận hành Check sheet điện tử (`CsSheet`, `CsResult`).
- **Cách hoạt động đề xuất:**
  - Tạo View chỉ-đọc `dbo.vw_AgentMoldAndChecksheet` gom 3 tín hiệu:
    1. Lần đọc `MoldCounter` mới nhất trong 24h có `ABS(Deviation) > 50` chưa được xác nhận (`ConfirmedAt IS NULL`).
    2. Khuôn chạy vượt ngưỡng shot/24h (mặc định 4.000 shot) hoặc gần chạm hạn PM.
    3. Máy đã `RUNNING` liên tục > 60 phút từ đầu ca nhưng chưa có phiếu `CsSheet` của ngày/ca đó.
  - Gom tối đa 1 thẻ tổng hợp/ca (không báo lẻ từng máy để tránh nhiễu), đồng thời chèn 1 dòng nhắc ngắn vào bản nháp giao ca.

---

### 4. Đối chiếu thông số đang chạy (`ParamCurrent`) với Điều kiện ép chuẩn (`MoldConditionValue`)
- **Bối cảnh thực tế:** Xưởng đã có `485` bảng điều kiện khuôn (`MoldCondition`) với `44.878` giá trị chuẩn (`MoldConditionValue`) và `2.853` giá trị đang chạy (`ParamCurrent`).
- **Cách hoạt động đề xuất:**
  - Mở rộng "Cảnh sát thông số ép" (từ pha 1 đếm tần suất chỉnh `ParamChange`) sang pha 2: so sánh trực tiếp `ParamCurrent` với `MoldConditionValue` của khuôn đang lắp trên máy.
  - Nếu các thông số trọng yếu (nhiệt độ vùng xi-lanh/vòi phun, áp suất phun/giữ áp, thời gian làm nguội) lệch quá biên độ chuẩn (ví dụ ±5°C hoặc ±10%) kéo dài > 15 phút → báo gọn cho Kỹ thuật & QC kiểm tra tránh ra hàng lỗi hàng loạt.

---

## Thứ tự ưu tiên đề xuất khi triển khai tiếp
1. **Mục 1** (Giải mã `DUNGNGAN`/`KHAC` lúc `02:30` sáng) — tốn 0 thay đổi UI, tận dụng ngay phiên Dreaming sẵn có.
2. **Mục 2** (Cảnh báo trễ tiến độ `PlanShift` giữa ca) — giá trị quản trị trực tiếp cho Quản đốc.
3. **Mục 3** (Nhắc chéo `MoldCounter` + `#14` + `CsSheet`) — làm cùng đợt triển khai `#14`.
4. **Mục 4** (So sánh lệch `ParamCurrent` vs `MoldConditionValue`) — cần anh Sơn chốt trước danh sách thông số trọng yếu và dung sai cho phép của từng nhóm khuôn.

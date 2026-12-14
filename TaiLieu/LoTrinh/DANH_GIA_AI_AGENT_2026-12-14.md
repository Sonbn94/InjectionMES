# Đánh giá Hệ thống AI Agent & Dữ liệu Xưởng (14/12/2026)

> **Phạm vi khảo sát:** `C:\InjectionMES\MesAgent\memory\` (bộ nhớ 4 tầng), các bảng `dbo.Agent*` trên DB `MES`, log vận hành 7 ngày gần nhất và hồ sơ 37 máy / 112 khuôn / 160 phiếu QC.

---

## 1. Chấm điểm Tổng quan Hệ thống AI

| Hạng mục | Điểm | Nhận định cốt lõi |
|---|---:|---|
| **1. Kiến trúc & độ ổn định vận hành** | **9,0 / 10** | Kiến trúc 4 tầng bộ nhớ rất bài bản, RAM chỉ 32,6 MB, **0 lỗi** trên 666 sự kiện `AgentEventInbox` và 6/6 câu hỏi `AgentChat`. |
| **2. Chất lượng bộ nhớ & khả năng học từ xưởng** | **8,5 / 10** | `MEMORY.md` cô đọng (69 dòng / 7,9 KB) chứa 22 bài học thực chiến đúng đặc thù KB Tech; phủ hồ sơ 37/37 máy + 112 khuôn + 160 phiếu QC. |
| **3. Độ chính xác cảnh báo (Signal-to-Noise)** | **7,8 / 10** | Nhóm kỹ thuật sâu rất chuẩn (`PROCESS_DRIFT` ~97%, `PARAM_CHURN` 100%, `MICRO_STOP_CLUSTER` ~93%); nhưng `STOP_ESCALATION` (31,6% `DISMISSED`), `CRITICAL_ALARM` (28,6%) và `PARAM_DIFF` (17,5%) còn nhiễu. |
| **4. Chất lượng dữ liệu đầu vào từ xưởng** | **6,5 / 10** | Điểm nghẽn lớn nhất: `KHAC` + `Chưa nhập lý do` chiếm **19.827 phút/30 ngày (~330 giờ)**; dữ liệu phế phẩm định lượng `Reject` = **0,0%** trên 37/37 máy; 7 máy chưa có dữ liệu 7 ngày. |
| **5. Mức độ sử dụng thực tế trên xưởng** | **6,8 / 10** | Chủ yếu dùng bàn giao ca và anh Sơn theo dõi/dạy AI; hỏi đáp `AgentChat` mới 6 lượt/7 ngày, ít `ACK` từ tổ trưởng/KTV. |
| **ĐIỂM TỔNG THỂ HỆ THỐNG AI** | **7,7 / 10** | **Nền tảng kỹ thuật AI rất xuất sắc; trần hiệu quả hiện nay bị giới hạn chủ yếu bởi chất lượng dữ liệu đầu vào (lý do dừng, phế phẩm) và vài luật lọc nhiễu ở tầng Watcher.** |

---

## 2. Bức tranh Dữ liệu Thực tế của MesAgent AI (Đo 14/12/2026)

### 2.1. Dữ liệu Bộ nhớ Dài hạn (`C:\InjectionMES\MesAgent\memory\`, tổng ~4,0 MB)
| Thư mục / File | Số file | Dung lượng | Vai trò & Đánh giá |
|---|---:|---:|---|
| `MEMORY.md` + `INDEX.md` | 2 | 12,8 KB | Rất gọn (69 dòng, dưới trần 150 dòng). Chứa 22 quy luật vận hành đã kiểm chứng. |
| `wiki\profiles\machines\` | 37 | ~195 KB (cả `wiki\`) | Đủ **37/37 máy**, tự cập nhật OEE 7n, dừng #1, alarm, phế. |
| `wiki\profiles\molds\` | 112 | *(trong `wiki\`)* | Đủ hồ sơ 112 khuôn đang chạy/lắp gần đây. |
| `wiki\machines\` | 38 | *(trong `wiki\`)* | Bệnh sử kiểm chứng từng máy (rất giá trị, vd `B-03` là máy thử khuôn). |
| `wiki\molds\` | 8 | *(trong `wiki\`)* | Còn mỏng (8/112 khuôn) — cần Dreaming kết tinh thêm cho các khuôn hay kẹt pin/gate. |
| `qc\` | 160 | 1.607,7 KB | Phiếu QC KakaoTalk theo máy/ngày — nguồn dữ liệu chất lượng quan trọng nhất hiện nay. |
| `notes\` (`daily`, `users`) | 29 | 1.549,2 KB | Nhật ký hàng ngày & ghi chú người dùng, giữ 90 ngày. |
| `transcripts\` + `outbox_log\` | 20 | 597,8 KB | Log hội thoại & lịch sử phát cảnh báo. |
| `tasks\` | 25 | 36,4 KB | Hồ sơ các sự cố theo dõi dài hạn (monitoring/open/archived). |
| `instructions\` | 6 | 11,3 KB | Chính sách vận hành + `feedback_live.md` (2 dòng góp ý sống). |

### 2.2. Dữ liệu DB (`dbo.Agent*`) & Chất lượng Cảnh báo Toàn thời gian
| Bảng | Tổng dòng | Ghi chú |
|---|---:|---|
| `dbo.AgentEventInbox` | 666 | 7 ngày gần nhất: **0 lỗi `ERROR`** (`DOWNTIME_SUBMIT` 308, `FOLLOWUP_CHECK` 50, `PROCESS_DRIFT` 43, `STOP_ESCALATION` 43...). |
| `dbo.AgentOutbox` | 216 | Lưu đầy đủ lịch sử 90 ngày (`RESOLVED` không bị xóa). |
| `dbo.AgentTimer` | 63 | Hẹn giờ kiểm tra lại (follow-up). |
| `dbo.AgentChat` | 6 | 6/6 câu hỏi `DONE`, 0 lỗi (tần suất dùng còn thấp). |

**Tỉ lệ chính xác theo nhóm cảnh báo (`Kind = 'ALERT'`):**
| Nhóm cảnh báo | Tổng | Đã đóng / Hợp lệ (`RESOLVED`+`NEW`) | Bị ẩn / Báo sai (`DISMISSED`) | Tỉ lệ nhiễu (`DISMISSED %`) |
|---|---:|---:|---:|---:|
| `PARAM_CHURN` | 20 | 20 | 0 | **0,0%** (Rất chuẩn) |
| `PROCESS_DRIFT` | 37 | 36 | 1 | **2,7%** (Rất chuẩn) |
| `MICRO_STOP_CLUSTER` | 14 | 13 | 1 | **7,1%** (Tốt) |
| `DOWNTIME_SUBMIT` | 7 | 6 | 1 | **14,3%** (Khá) |
| `PARAM_DIFF` | 40 | 33 | 7 | **17,5%** (Cần lọc thêm) |
| `CRITICAL_ALARM` | 7 | 5 | 2 | **28,6%** (Nhiễu DI2 Moxa) |
| `STOP_ESCALATION` | 19 | 13 | 6 | **31,6%** (Nhiễu do mã `KHAC`) |

### 2.3. Điểm nghẽn Dữ liệu Đầu vào từ Xưởng (30 ngày gần nhất)
1. **Vùng mù lý do dừng máy (`19.827 phút ≈ 330 giờ`):**
   - `KHAC` (Lý do khác): **13.105 phút** (46 lần trên 21 máy) — đứng **#1 toàn xưởng** (lớn hơn cả `VATLIEU` 12.568 phút!).
   - `Chưa nhập lý do`: **6.722 phút** (60 lần trên 22 máy) — đứng **#3 toàn xưởng**.
   - Trong `KHAC` lẫn rất nhiều nguyên nhân thật khác nhau (*thiếu người*, *hết KHSX*, *test khuôn*, *vệ sinh khuôn*), buộc AI phải đọc ghi chú tự do để đoán → nguyên nhân chính gây 31,6% nhiễu ở `STOP_ESCALATION`.
2. **Dữ liệu phế phẩm định lượng = `0,0%` trên cả 37/37 máy:**
   - Trang *Sản phẩm lỗi* chưa bật nên `Q` và tỷ lệ phế trong DB = 0. AI không thể tự đối chiếu định lượng giữa *trôi thông số (`PROCESS_DRIFT`)* với *tỷ lệ phế thực tế* để ưu tiên cảnh báo theo thiệt hại sản phẩm.
3. **7 máy chưa có dữ liệu 7 ngày** (`A-02`, `A-24`, `B-01`, `B-11`, `B-12`, `B-13`, `B-14`) và **máy thử khuôn `B-03`** chưa có cờ loại trừ nên vẫn bắn `PARAM_DIFF`/`PARAM_CHURN` đều đặn.

---

## 3. Đề xuất Lộ trình Cải tiến Hệ thống AI & Dữ liệu

### Ưu tiên 1 — Giảm nhiễu ngay ở tầng Watcher (0 token, hiệu quả tức thì)
1. **Gắn cờ máy thử khuôn / R&D (như `B-03`) trong cấu hình (`SysSettings` hoặc cột ghi chú máy):**
   - Với máy thử khuôn: không phát `PARAM_DIFF`, `PARAM_CHURN`, `STALE_INCIDENT` (chỉ ghi `daily note`), giúp cắt ngay ~20% cảnh báo nhiễu và không kéo sai thống kê sự cố xưởng.
2. **Lọc cứng nhiễu Moxa `DI2` trong `watcher.py` theo góp ý `10:57` ngày 14/12 của anh Sơn:**
   - Với các máy dùng mẫu `MOXA-E2210` (`A-15..18`, `B-12..13`): không phát cảnh báo `CRITICAL_ALARM` suy diễn "nghi lỗi kết nối Moxa" khi `DI2` bật kèm 0 shot (chỉ báo khi mất kết nối Modbus thật sự hoặc dừng bất thường kéo dài).
3. **Bỏ qua `PARAM_DIFF` khi so với bản chưa duyệt chuẩn (`RefIsStd = 0`) hoặc trong vòng 12h sau thay khuôn theo KH:**
   - Giảm trực tiếp tỉ lệ `DISMISSED` của `PARAM_DIFF` từ 17,5% xuống dưới 5%.

### Ưu tiên 2 — Làm sạch dữ liệu đầu vào xưởng (Tác động lớn nhất cho cả MES lẫn AI)
4. **Chuẩn hóa thêm 2 mã lý do dừng chuẩn thay cho `KHAC`:**
   - Thêm mã **`NHANSU`** (Thiếu người / Nghỉ ăn ca / Lấy người) và **`THUKHUON`** (Thử khuôn / Test R&D — có thể đặt `IsPlanned = 1` tùy chính sách OEE).
   - Giảm mạnh 13.105 phút `KHAC` → AI hết đoán mò, OEE phản ánh đúng thực tế, báo cáo Pareto dừng máy sạch hẳn.
5. **Bật nhập nhanh hoặc đồng bộ số liệu phế từ QC (`qc\` → DB `Reject`):**
   - Nếu xưởng chưa tiện nhập tay trên web, có thể cho AI/tool trích xuất định lượng số lượng NG từ 160 phiếu QC KakaoTalk gắn với `(Máy, Khuôn, Ca)` để AI chấm điểm rủi ro khuôn chuẩn xác hơn.

### Ưu tiên 3 — Nâng chất lượng tri thức & tương tác AI
6. **Kích hoạt tự động `Dreaming Phase 2` (đã sửa lỗi `_staging` sáng nay):**
   - Khi đủ 7 ngày tóm tắt sạch, cho Dreaming tự kết tinh hồ sơ `wiki\molds\` cho Top 20 khuôn có nhiều `MICRO_STOP_CLUSTER` / `PROCESS_DRIFT` nhất (tăng từ 8 khuôn hiện tại lên ~30 khuôn trọng điểm).
7. **Tạo 3–5 câu hỏi gợi ý 1 chạm trên màn hình Hỏi đáp AI (`AgentChat`):**
   - VD: *"Top 5 máy dừng nhiều nhất 24h qua?"*, *"Khuôn nào đang trôi thông số hoặc sắp quá hạn PM?"*, *"Tóm tắt bệnh lặp lại của máy B-06 tuần này"* → giúp tổ trưởng/kỹ thuật bấm xem ngay thay vì phải tự gõ câu hỏi (tăng mức độ khai thác thực tế từ 6 lượt/tuần lên sử dụng hằng ngày).

---

## 4. Trạng thái Triển khai (Cập nhật 14/12/2026)
- **Đã triển khai ngay vào `MesAgent` (đang chạy thật):**
  - Lọc cứng máy thử khuôn (`B-03`, tùy biến qua `rd_machines` / `agentRdMachines`), lọc nhiễu Moxa `DI2`, bỏ qua `PARAM_DIFF` khi chưa có bản chuẩn duyệt (`RefIsStd=0`), không leo thang lý do `NHANSU`/`THUKHUON` (`src\MesAgent\agent\watcher.py`).
  - Cập nhật `MesAgent\memory\instructions\dreaming_policy.md` để Dreaming tự kết tinh hồ sơ `wiki/molds/` cho khuôn lặp bệnh.
- **Đã viết code, kiểm thử đạt & đóng gói sẵn `CapNhat\2026-12-14c_cai_tien_ai_va_du_lieu` (chờ anh Sơn duyệt cài gói có SQL):**
  - `Database\103_LyDoDungChuanAI.sql`: bổ sung idempotent 2 mã lý do dừng chuẩn `NHANSU` & `THUKHUON` (đã thử 2 lần trên `MES_THU`, `99_SelfTest.sql` đạt).
  - `src\InjectionCollector\Core\SysSettings.cs`: thêm cấu hình động `agentRdMachines` (`MesUnitTests` 10/10 PASS).
  - `src\MesWeb\wwwroot\js\ai-chat.js` + `app.css`: thêm 4 nút câu hỏi gợi ý 1 chạm trên khung Hỏi đáp Trợ lý AI (`node --check` 0 lỗi).

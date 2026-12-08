# Kế hoạch: cảnh báo Trợ lý AI – đóng đúng lúc, hết báo lặp (soạn 08/12/2026 – ĐÃ DUYỆT 08/12/2026)

## 1. Hiện trạng (đo 08/12/2026 ~10:00)
- **Số liệu:** 11 cảnh báo "Mới"; 6 máy đã chạy ổn định (A-01, A-03, A-06, A-07, B-06, B-10) nhưng cảnh báo vẫn "Mới". 11 task theo dõi, không task nào đóng.
- **Nguồn:** web đọc `dbo.AgentOutbox` (`Kind='ALERT'` / `'TASK_SNAPSHOT'`, `Status IN ('NEW','ACK')`) – `src/MesWeb/AgentApi.cs:539-546`.
- **Nút hiện có trên thẻ cảnh báo** (`app.js:4273-4299`):
  - *Xác nhận* = ACK;
  - *Sửa sai* = DISMISSED + gửi phản hồi cho AI;
  - *Ẩn* = DISMISSED.
  - Không có "Đã xử lý". Task không có nút nào.
- **Tự đóng hiện tại** (`src/MesAgent/agent/runner.py:105-121` → `db.py:606 resolve_followup_alerts`): chỉ đóng cảnh báo có `DedupKey` bắt đầu `STOP_ESCALATION|FOLLOWUP:` / `FOLLOWUP:` khi máy ra ≥ 3 shot/15 phút. Các loại khác không bao giờ tự đóng: `CRITICAL_ALARM`, `PARAM_DIFF`, `PARAM_CHURN`, `MICRO_STOP_CLUSTER`, `STOP_ESCALATION` thường.
- **Báo lặp B-05:**
  - Hiện tượng: alarm POWER chỉ xảy ra 1 lần lúc 07/12 10:59 (đã kết thúc) nhưng vẫn bị báo lại lúc 23:04 và 00:05.
  - Nguyên nhân: `src/MesAgent/agent/watcher.py:265-300` `_scan_critical_alarms` quét cửa sổ 24 h và dùng `dedup_key = ALARM:{mc}:{cat}:{ngày}` → sang ngày mới là báo lại cùng một lần alarm cũ.

## 2. Sửa 4 điểm
### 2.1 Hết báo lặp alarm cũ (MesAgent, `watcher.py`)
- `dedup_key` theo **lần alarm** (`ALARM:{mc}:{cat}:{FirstAt}`) thay cho theo ngày.
- Alarm đã kết thúc (`ActiveCount = 0`) và `LastAt` cũ hơn **120 phút** → không báo nữa.

### 2.2 Tự đóng cảnh báo khi máy đã ổn (MesAgent, quét mỗi vòng watcher)
Đặt `Status='RESOLVED'` cho cảnh báo NEW/ACK khi:

| Loại | Điều kiện tự đóng (đề xuất) |
|---|---|
| `STOP_ESCALATION` (mọi loại, không chỉ FOLLOWUP) | Máy ra ≥ 3 shot / 15 phút (như logic hiện có) |
| `CRITICAL_ALARM` (POWER, OVERTRAVEL…) | Alarm hết + máy chạy liên tục ≥ **30 phút** |
| `BATTERY_LOW` | Không tái diễn **48 giờ** (pin còn yếu thì vẫn giữ) hoặc người bấm "Đã xử lý" (đã thay pin) |
| `MICRO_STOP_CLUSTER`, `PARAM_CHURN` | Máy chạy liên tục ≥ **60 phút**, không lặp lại |
| `PARAM_DIFF` (chạy lại với thông số khác) | Máy chạy liên tục ≥ **60 phút** (anh Sơn chốt 08/12: tự đóng nếu chạy ổn định) |

- Ngưỡng khai báo trong `SysSettings.Defs` nhóm "Trợ lý AI" (`src/InjectionCollector/Core/SysSettings.cs:95+`, tự đồng bộ sang `MesAgent\config.json`), Quản trị chỉnh trên web.

### 2.3 Nút "Đã xử lý" trên thẻ cảnh báo (MesWeb)
- Nút trên thẻ:
  - **Đã xem** (đổi tên từ "Xác nhận", = ACK);
  - **Đã xử lý** (mới, = RESOLVED, có ô ghi chú ngắn tùy chọn như "đã thay pin");
  - *Sửa sai* giữ nguyên;
  - **bỏ *Ẩn*** (anh Sơn chốt 08/12).
- API: dùng lại `POST /api/agent/outbox/ack` (`AgentApi.cs:608-622`), cho thêm `status='RESOLVED'`. Ghi `AckBy/AckAt` + đẩy sự kiện vào `AgentEventInbox` để AI biết đã xử lý (cập nhật task tương ứng).

### 2.4 Nút "Đóng task" trên thẻ Task theo dõi (MesWeb + MesAgent)
- Nút **Đóng task** (quyền như nút cảnh báo: Trưởng ca trở lên):
  - đặt `TASK_SNAPSHOT.Status='RESOLVED'` → ẩn khỏi web ngay;
  - đẩy sự kiện `TASK_CLOSE` vào `AgentEventInbox`.
- MesAgent nhận `TASK_CLOSE` → chuyển `memory/tasks/<id>.md` vào `tasks/archive/` (giống Dreaming `dreaming_job.py:222-224`).

## 3. Phạm vi / rủi ro
- **Không đổi schema DB:** `CK_AgentOutbox_Status` đã có `RESOLVED`. Cần kiểm `AgentEventInbox` có cho loại sự kiện mới không – nếu có CHECK thì thêm 1 script SQL idempotent.
- **Sửa:**
  - Python `src/MesAgent/agent/{watcher,db,runner}.py`;
  - C# `AgentApi.cs`, `SysSettings.cs`;
  - `app.js` (`renderSide` ~`4245-4318`);
  - `huongdan.html`.
- **Cài đặt:** gói Web + MesAgent. Cần **khởi động lại tác vụ `InjectionMES_AgentWorker`** → hỏi anh trước khi cài. MesWeb restart theo quy trình gói Web.
- **Thử:**
  - MES_THU 8099 + MesAgent bản thử (`config.thu.json`, `memory_thu`);
  - giả lập 1 alarm cũ (không báo lại), máy chạy lại (tự đóng);
  - bấm Đã xử lý / Đóng task;
  - 1366 / 375.

## 4. Các bước
1. Anh duyệt plan + trả lời câu hỏi mục 5.
2. Hydrogen `giao` 3 lượt:
   - (a) MesAgent watcher/db/runner;
   - (b) AgentApi + SysSettings;
   - (c) app.js + huongdan.
3. Review `mes-reviewer`.
4. Thử MES_THU → gửi ảnh.
5. Anh duyệt → đóng gói → anh cho phép restart Agent → cài → LICH_SU + commit.
6. Dọn 11 cảnh báo hiện tại: sau khi cài, các máy đã ổn sẽ tự đóng; còn lại hướng dẫn trưởng ca bấm.

## 5. Quyết định anh Sơn (08/12/2026)
- [x] Duyệt plan + ngưỡng mục 2.2.
- [x] `PARAM_DIFF` tự đóng khi máy chạy ổn định (≥ 60 phút liên tục).
- [x] Bỏ nút "Ẩn".
- Không cần SQL: `AgentEventInbox.EventType` không có CHECK.

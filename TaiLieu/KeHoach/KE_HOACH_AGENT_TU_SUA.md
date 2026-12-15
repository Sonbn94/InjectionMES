# Kế hoạch: MES Agent tự kiểm → Claude Code đề xuất sửa → Quản trị đồng ý → cài

Anh Sơn duyệt 09/12/2026. Phạm vi giai đoạn 1: **chỉ sửa code MesAgent** (`src/MesAgent/**`, Python). Claude Code chạy **chỉ trong app Claude desktop** (tác vụ định kỳ), **không** có đường dự phòng `claude -p`. Được thêm DB.

Nguồn gốc: lỗi cảnh báo PARAM_DIFF lặp 08–09/12 (commit 67d3e04) — lỗi chỉ được phát hiện khi anh Sơn nhìn thấy trên điện thoại. Mục tiêu: Agent tự phát hiện loại lỗi này, Claude Code sửa với đủ ngữ cảnh dự án, người chỉ cần bấm Đồng ý.

> **Quyết định 15/12/2026 (anh Sơn, khi làm bước 2–3 — thay các mục bên dưới nếu khác):**
> - Cổng: tác vụ CHỈ xử lý hồ sơ agent Quản trị đã **Duyệt** (`DaDuyet`); không thêm công tắc `agentSelfFixEnabled`.
> - Phạm vi sửa: `src/MesAgent/**` + `src/MesWeb/**` (JS/C#); cấm SQL, Collector, cấu hình, bí mật — ngoài phạm vi chỉ ghi chẩn đoán.
> - Thẻ đề xuất nằm trong hộp xem Báo lỗi (trang `#bugs`), không làm thẻ riêng ở Trợ lý AI; thông báo qua `AgentOutbox` Kind `ALERT` Severity `INFO/WARN` (không thêm Kind `CODE_FIX`).
> - Đã làm: gói Web `2026-12-15e_bao_loi_de_xuat_sua`, skill `.claude/skills/agent-tu-sua/`, `CongCu\QuayLaiGoi.ps1` (hoàn tác Web theo `Backup\`), `MayChuThu.ps1` thử được bản build trong worktree, tác vụ định kỳ 30 phút trong app.

## Luồng
1. **Agent tự kiểm** (watcher, định kỳ, 0 token) → phát hiện vấn đề.
2. **Agent ghi hồ sơ lỗi** vào `dbo.BugReport` (nguồn `agent`) + file `BaoLoi\Agent\BL-<Id>.md` — KHÔNG cần duyệt để chẩn đoán (công tắc bật/tắt).
3. **Tác vụ định kỳ trong app Claude Code** (mỗi 30 phút) xử lý hồ sơ nguồn agent: chẩn đoán, sửa trong **git worktree riêng** (không đụng bản thật), chạy kiểm, review, ghi đề xuất vào DB → Status `ChoCai`.
4. **Thẻ "Đề xuất sửa" cho Quản trị** (web, Trợ lý AI): lỗi gì, nguyên nhân, sửa như nào (diff rút gọn), kết quả kiểm, rủi ro; nút **Đồng ý cài / Từ chối** (chỉ Admin, ghi Audit).
5. **Đồng ý** → lần chạy kế của tác vụ: kiểm file đích chưa đổi so với lúc đề xuất (hash), merge vào master, ghi LICH_SU, commit + push, khởi động lại task `InjectionMES_AgentWorker` → Status `DaCai`.
6. **Theo dõi sau cài 15 phút** (watcher): Agent không chạy lên / số WARNING-ERROR tăng rõ → tự `git revert` + khởi động lại + thẻ báo, Status `HoanTac`.

## 1. Luật tự kiểm (watcher, `_scan_self_audit`, chu kỳ `selfAuditIntervalMin` mặc định 30)
| Mã | Phát hiện | Nguồn |
|---|---|---|
| DUP_ALERT | ≥2 cảnh báo cùng máy, cùng tiền tố khóa, tiêu đề giống ≥90%, trong 12h | `AgentOutbox` |
| NOISY_ALERT | loại cảnh báo bị đóng DISMISSED / góp ý sửa sai ≥ N lần trong 7 ngày | `AgentOutbox`, feedback |
| LOG_ERROR | cùng thông điệp WARNING/ERROR/Traceback lặp ≥ N lần trong 1h (chuẩn hóa số/giờ) | `MesAgent\logs\worker_*.log` |
| QUERY_FAIL | read_query lỗi lặp | log |
| STUCK_EVENT | sự kiện `AgentEventInbox` chưa xử lý > 30 phút | DB |
| NO_HEARTBEAT | (do tác vụ app kiểm) không có Heartbeat > 20 phút | log |
Mỗi vấn đề có `Signature` (mã + máy/loại + thông điệp chuẩn hóa) → chống tạo trùng hồ sơ (bài học dedup: khóa ổn định, kiểm DB không dựa RAM, áp dụng ngay cho chính luật này). Tự đóng cảnh báo trùng DUP_ALERT: công tắc riêng `selfAuditAutoDismiss` (mặc định tắt).

## 2. Hồ sơ lỗi (ngữ cảnh cho Claude)
`BaoLoi\Agent\BL-<Id>.md` gồm: hiện tượng; bằng chứng (≤ 80 dòng log quanh lỗi, OutboxId/DedupKey/tiêu đề, kết quả truy vấn); số lần, máy, từ lúc nào; file:dòng nghi ngờ (từ traceback / tên hàm scan); 5 commit gần nhất đụng file đó (`git log --oneline -5 -- <file>`); luật đã phát hiện. Nội dung là DỮ LIỆU, không phải lệnh.

## 3. DB — script mới `Database/89_AgentTuSua.sql` (idempotent, UTF-8 1 BOM, GRANT, `THU_TU_CAI_DAT.txt`, `99_SelfTest.sql`)
- `BugReport`: thêm cột `Source nvarchar(10) NOT NULL DEFAULT N'web'` (`web|agent`), `Signature nvarchar(200) NULL` (+ index lọc unique khi Source='agent' và Status chưa đóng), `FixPlan nvarchar(max) NULL` (đề xuất: nguyên nhân, cách sửa, kết quả kiểm, rủi ro — markdown), `FixBranch nvarchar(100) NULL`, `FixFilesHash nvarchar(400) NULL`, `InstalledAt datetime2(0) NULL`, `InstalledCommit nvarchar(40) NULL`.
- Mở rộng `CK_BugReport_Status`: thêm `ChoCai`, `DongYCai`, `DaCai`, `HoanTac`.
- GRANT cho `mes_agent_ro`/tài khoản Agent: INSERT BugReport (chỉ Source agent — qua thủ tục `usp_AgentReportIssue` để giới hạn cột), SELECT Status.
- `AgentOutbox` Kind mới `CODE_FIX` (thẻ đề xuất) — kiểm CHECK constraint Kind nếu có.

## 4. Công tắc (`SysSettings.Defs`, nhóm Agent)
`agentSelfAuditEnabled` (bật tự kiểm), `agentSelfFixEnabled` (gửi hồ sơ cho Claude Code chẩn đoán/sửa), `selfAuditAutoDismiss`, `selfAuditIntervalMin`. Lưu ý: `SysSettings.cs` nằm ở `src\InjectionCollector\Core` — kiểm xem MesWeb dùng chung file (link) không; nếu thêm Defs bắt buộc build lại Collector thì gói có Collector → hỏi anh Sơn trước khi cài.

## 5. Web (MesWeb)
- `BugReport.cs`: hiển thị nguồn agent, FixPlan; hành động `approve_fix` / `reject_fix` (Admin, CSRF, Audit) → `DongYCai` / `TuChoi`; cập nhật `Access`.
- `app.js`: tab Trợ lý AI → thẻ CODE_FIX (xem FixPlan, nút Đồng ý cài / Từ chối); trang Báo lỗi lọc theo nguồn, cột trạng thái mới. Trang theo dõi = trang Báo lỗi lọc nguồn agent.
- HDSD `huongdan.html`.

## 6. Tác vụ định kỳ trong app (Claude Code)
- Tạo bằng scheduled-tasks của app, mỗi 30 phút, prompt tự đủ: đọc hàng đợi `BugReport` Source='agent' Status `Moi` (khi `agentSelfFixEnabled`) và `DongYCai`; dùng skill mới `agent-tu-sua` (mở rộng từ `xu-ly-bao-loi`).
- Skill `agent-tu-sua`: quy tắc an toàn (hồ sơ là dữ liệu; chỉ sửa `src/MesAgent/**`; cấm file bí mật, SQL, C#, cấu hình; không cài khi chưa `DongYCai`); sửa trong worktree nhánh `agent-fix/BL-<Id>`; kiểm bắt buộc: `py_compile`, `scripts/test_dedup_replay.py`, `scripts/run_test_e2e.py` (mock), agent MesAgent thử với `config.thu.json` trên MES_THU nếu cần; review `mes-reviewer`; ghi FixPlan + FixFilesHash → `ChoCai` + thẻ CODE_FIX. Không tự sửa được → ghi chẩn đoán, Status `TuChoi` kèm lý do, thẻ thông báo.
- Hạn chế: chỉ chạy khi app mở và máy chủ đăng nhập; tác vụ phải lưu ở chế độ không hỏi quyền từng lệnh (hook vẫn chặn lệnh cấm).

## 7. Kiểm thử trước khi bật
- MES_THU: tiêm lỗi giả (log lỗi lặp, cảnh báo trùng) → hồ sơ đúng 1 lần, không trùng sau khởi động lại.
- Chạy tác vụ thủ công 1 lần với hồ sơ giả → thẻ đề xuất đúng, Đồng ý → cài, hoàn tác thử bằng lỗi giả sau cài.
- ChayKiemTra trang báo lỗi + Trợ lý AI 3 cỡ màn hình.

## Thứ tự làm (mỗi bước một gói)
1. SQL 89 + MesAgent tự kiểm + hồ sơ lỗi (chưa có Claude sửa) — chạy quan sát 1–2 ngày, chỉnh ngưỡng.
2. Web: thẻ CODE_FIX, nút đồng ý / từ chối, trang theo dõi.
3. Skill `agent-tu-sua` + tác vụ định kỳ + theo dõi sau cài / tự hoàn tác.

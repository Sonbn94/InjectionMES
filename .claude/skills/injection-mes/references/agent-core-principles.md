# MES Agent – nguyên tắc cốt lõi (BẮT BUỘC khi sửa `src\MesAgent`)

Anh Sơn chốt 10/12/2026: mọi thay đổi MesAgent **không được trượt khỏi** các nguyên tắc dưới đây,
rút từ 2 bài Anthropic: *Building always-on agents* (William Hu, 13/11/2026) và
*The components of agent memory* (Lance Martin, 06/11/2026). Đặc tả / review phải ghi rõ thay đổi giữ nguyên tắc nào.

## A. Always-on (5 thành phần)
1. **Ngủ – thức theo lượt.** Agent không chạy liên tục; mỗi lượt: nhận event → đọc bộ nhớ → hành động trong quyền → ghi bộ nhớ → ghi outbox → ngủ.
2. **Event inbox** (`dbo.AgentEventInbox`) là nguồn sự thật duy nhất. Mọi nguồn (web, watcher, timer, phản hồi người dùng) ghi event vào inbox — **không gọi agent trực tiếp**. Một worker duy nhất (applock `MesAgentWorker`), lease + thử lại khi worker chết, gom lô event cùng máy, chống trùng theo khóa nguồn ổn định.
3. **Timer** (`dbo.AgentTimer`) tách khỏi inbox; đến giờ chỉ đẩy event vào inbox, không tự chạy lượt.
4. **Phát hiện 0-token:** watcher dùng SQL/Python thuần; LLM chỉ đánh giá và viết lời. Không chuyển luật phát hiện sang LLM.
5. **Quyền không người trông:** tối thiểu. LLM chỉ gọi truy vấn có tên trong allowlist, giới hạn dòng, không SQL tự do, không bí mật trong prompt/bộ nhớ, không mở rộng quyền ghi DB/bộ nhớ của LLM khi chưa được anh Sơn duyệt.
6. **Outbox:** chỉ báo kết quả + vài chi tiết, không tường thuật suy luận. Mỗi lượt kết thúc bằng: gửi tin / quyết định không gửi / hỏi người dùng. "Bắt đầu im lặng, giành sự chú ý dần" — chỉ HIGH mới đẩy Push. **Chống trùng kiểm trong DB** (`AgentOutbox`), không kiểm RAM/file. Phản hồi người dùng (ack/dismiss/sửa sai) quay lại thành event inbox; tác động đúng phạm vi người dùng bấm.
7. **Lỗi không được nuốt im lặng:** event lỗi / LLM hỏng phải để lại dấu vết người trực thấy được.

## B. Bộ nhớ (các tầng)
1. **Transcript** (`transcripts/*.jsonl`) là nền — nhật ký gốc để đối chiếu.
2. **Ghi chú** (`notes/`, `tasks/`) — ghi khi có điều đáng nhớ; chỉ lưu điều **không tra lại được**; dữ liệu có trong DB → lưu con trỏ/tên truy vấn.
3. **Wiki** (`wiki/`) — một trang một chủ đề, có liên kết + INDEX; một chủ ghi cho mỗi trang (không cho nhiều tiến trình ghi đè chung).
4. **Ngữ cảnh nạp sẵn** (MEMORY.md, INDEX.md, feedback_live) — **nhỏ** (giới hạn dòng/KB); chi tiết đẩy xuống tầng dưới, để AI đọc theo yêu cầu. Ghi chú sai ở tầng này lan ra mọi lượt.
5. **Dreaming** — pass offline: đối chiếu ghi chú với transcript, sửa ghi chú sai/cũ, xây wiki, nâng điều quan trọng lên tầng nạp sẵn. **Chỉ ghi vùng nó sở hữu** (MEMORY.md, wiki trừ profiles, tasks); tuyệt đối không ghi đè dữ liệu worker ghi trong lúc Dreaming chạy (transcripts, notes, outbox_log, feedback). Ghép kết quả an toàn (atomic), có guardrail + git commit.
6. **Prompt cho AI:** nói bộ nhớ dùng để làm gì, để model tự phán đoán; tránh luật cứng và tránh lặp con số mà code đã cưỡng chế (lệch nhau → sai + tốn token).
7. **Đo đạc:** cải tiến bộ nhớ/prompt nên so có/không (phát lại event thật) trước khi kết luận.

## Ngoại lệ đã duyệt (anh Sơn 10/12/2026)
- **Chat hỏi đáp** (`chat.py`) dùng hàng đợi DB riêng `dbo.AgentChat` thay vì `AgentEventInbox` (cần trả lời nhanh, ngân sách token riêng). Bắt buộc giữ: lease + thử lại, lỗi ghi `Status='ERROR'`, chỉ tool đọc trong `CHAT_ALLOWED_TOOLS`, truy vấn trong allowlist `LIVE_SQL_QUERIES`.
- **PARAM_DIFF** do watcher ghi thẳng `AgentOutbox` (0-token, không cần LLM); chống trùng phải kiểm DB (`outbox_exists`), RAM chỉ làm bộ đệm.
- Dreaming được **dọn** (xóa file > `memory_retention_days`, cắt bớt `feedback_live`) trong khóa bộ nhớ — chỉ xóa cũ, không ghi đè nội dung worker.
- Dreaming (code Python, không phải LLM) ghi `notes/metrics/<ngày>.summary.json` — bản tóm tắt số liệu ngày, chỉ khi đủ dữ liệu — trong khóa bộ nhớ, ghi atomic, cùng chỗ `run_profiles` ghi `notes/metrics/<ngày>.json` (anh Sơn duyệt 10/12/2026). LLM vẫn không được ghi `notes/`.

## C. Review từ chối nếu thay đổi
- gọi xử lý LLM ngoài inbox; chống trùng bằng RAM/file; Dreaming ghi ngoài vùng sở hữu;
- tăng quyền LLM (SQL tự do, ghi bảng mới, ghi MEMORY/wiki từ lượt live);
- phình tầng nạp sẵn không giới hạn; nuốt lỗi im lặng; dismiss/resolve rộng hơn phạm vi người dùng chọn.

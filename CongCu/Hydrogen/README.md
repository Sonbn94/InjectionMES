# Giao việc cho Hydrogen chạy nền

Bộ công cụ cho Kỹ sư trưởng (Claude) giao code cho Gemini 4 Hydrogen **ở nền**. Trong lúc Hydrogen viết code, Claude làm song song các việc khác: SQL, bật máy chủ thử, kịch bản thử tay.

Script dùng chung lõi với MCP `hydrogen-coder` (`C:\Tools\mcp-servers\hydrogen_coder_mcp.py`):
- cùng cách chụp snapshot;
- cùng khóa, mỗi repo chỉ chạy 1 lượt tại một thời điểm;
- cùng các bước kiểm tra MSBuild và `node --check`;
- cùng định dạng báo cáo, có kèm git diff.

## Cách dùng
1. Viết đặc tả vào thư mục scratchpad (không để trong repo), ví dụ `dac_ta.json`:
   ```json
   {"task_spec_file": "dac_ta.md", "target_files": ["src/MesWeb/wwwroot/app.js"], "model": "gemini-4-hydrogen-medium"}
   ```
2. Chạy ở nền, ví dụ qua Bash `run_in_background`:
   `CongCu\Hydrogen\GiaoViec.bat giao <đường dẫn>\dac_ta.json`
   - Khi chạy xong, báo cáo nằm ở `dac_ta.ketqua.txt`.
   - Đầu báo cáo có dòng `Thoi gian: agy …s, kiem tra …s` cho biết thời gian từng bước.
3. Nếu Hydrogen sửa sai, hoàn tác bằng một trong hai cách (đều không dùng git reset):
   - `GiaoViec.bat hoantac`;
   - hoặc gọi MCP `rollback_hydrogen_changes`.

## Lưu ý
- **Không** giao 2 lượt cùng lúc. Lượt sau sẽ bị từ chối vì khóa `running.lock`; khóa tự hết hạn sau 15 phút.
- Trong lúc Hydrogen đang chạy, Claude **không sửa** các file nằm trong `target_files`.
- Báo cáo mặc định ở dạng **gọn** (`HYDROGEN_REPORT=compact`, đặt trong `hydrogen_coder_mcp.py`) để tiết kiệm token: Hydrogen trả lời ≤ 3 dòng, diff `-U1`, tối đa 12.000 ký tự (phần dài hơn ghi ra `last_diff.txt`). Cần bản đầy đủ thì đặt biến môi trường `HYDROGEN_REPORT=full`.

## Hỏi Hydrogen chỉ đọc – `GiaoViec.bat hoi` (01/12/2026)
- `GiaoViec.bat hoi <hoi.json>` chạy `agy --mode plan` (KHÔNG kèm `--disable-slash-commands`, vì khi đó agy báo plan mất tác dụng): Hydrogen chỉ đọc file → trả lời ngắn có `file:dòng` + dòng neo vào `<hoi>.traloi.txt`.
- `hoi.json`: `{"cau_hoi": "...", "files": [...], "model": "gemini-4-hydrogen-high", "max_dong": 15}` (hoặc `cau_hoi_file`).
- Không dùng khóa → chạy song song với lượt `giao`. Thử 01/12: câu hỏi vị trí 3 phần (app.js + 2 file C#) đúng hết, 54 s; review DongGoi.ps1 tìm 4 lỗi thật, 58 s; được bảo "sửa luôn" vẫn KHÔNG sửa (md5 không đổi).
- Dùng cho: khảo sát trước khi viết đặc tả, tìm vị trí sửa, review diff (lưu diff ra file trong thư mục spec – thư mục spec được `--add-dir`), chẩn đoán. Mục đích: giảm token Claude (Claude không tự đọc file lớn).

## Hết hạn mức Gemini → dùng Claude/GPT trong Antigravity (10/12/2026)
- `agy usage` xem hạn mức. Gemini và nhóm Claude/GPT có hạn mức **riêng** (tuần + 5 giờ), không trừ vào hạn mức Claude Code.
- `agy models` liệt kê model: `claude-sonnet-5-5-low|medium|high`, `claude-opus-5-5-…`.
- Ghi vào spec `"model": "claude-sonnet-5-5-medium"`, áp dụng cho cả `giao` lẫn `hoi`.
  - `giao`: chạy như cũ.
  - `hoi`: model Claude/GPT bị chặn ở `--mode plan` (đòi quyền "command"), nên GiaoViec tự chuyển sang `accept-edits` + `--disable-slash-commands`. Prompt vẫn cấm sửa, và vẫn so `git status` trước/sau. Lượt `hoi` này không dùng khóa, nên đừng chạy song song với `giao` trên cùng file.
- Số đo 10/12: câu `hoi` nhỏ ~15 s, mỗi lượt tốn khoảng 1–2 % hạn mức 5 giờ.

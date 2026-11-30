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

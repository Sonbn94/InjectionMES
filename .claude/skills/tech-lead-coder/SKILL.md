---
name: tech-lead-coder
description: >-
  Quy trình phối hợp hai vai trò Kỹ sư trưởng (Claude: lập plan, thiết kế, review code)
  và Kỹ sư lập trình (Gemini 4 Hydrogen: chuyên sửa code, build, kiểm thử) cho dự án InjectionMES.
  Kích hoạt khi người dùng muốn phối hợp Claude lập kế hoạch/review và Gemini 4 Hydrogen triển khai code
  ngay trong Antigravity hoặc qua Claude Code CLI.
---

# Quy trình Kỹ sư trưởng (Claude) & Kỹ sư lập trình (Gemini 4 Hydrogen)

Skill này chuẩn hóa cách phối hợp 2 vai trò trên dự án **InjectionMES** (`C:\InjectionMES`), tuân thủ tuyệt đối các quy tắc an toàn production trong `GEMINI.md` và skill `injection-mes`.

## 1. Phân vai chuẩn

| Vai trò | Model / Công cụ | Trách nhiệm chính | Không làm |
| :--- | :--- | :--- | :--- |
| **Kỹ sư trưởng (Tech Lead & Architect)** | **Claude** (`claude` CLI hoặc Claude Opus/Sonnet 5.5) | Phân tích yêu cầu, đọc codebase, lập kế hoạch & đặc tả kỹ thuật, rà soát edge-case MES, **review `git diff` & kết quả build/test** | Không trực tiếp viết lại code dài |
| **Kỹ sư lập trình (Coder)** | **Gemini 4 Hydrogen** (`gemini-4-hydrogen-high`) | Sửa code surgical theo đúng đặc tả, cập nhật `.csproj` khi thêm `.cs`, chạy kiểm chứng (`MSBuild Release\|x86`, `node --check`, `99_SelfTest.sql`) | Không tự ý đổi kiến trúc ngoài đặc tả |

---

## 2. Hai cách vận hành

### Cách A — Làm việc ngay trong Antigravity (khi đang chat với Gemini 4 Hydrogen)

Khi nhận yêu cầu phát triển tính năng hoặc sửa lỗi quan trọng cần Kỹ sư trưởng (Claude) lập plan và review:

1. **Pha 1 — Xin Kế hoạch & Đặc tả từ Kỹ sư trưởng (Claude):**
   - Gọi Claude Code CLI ở chế độ **chỉ đọc (`--permission-mode plan`)** để Claude khảo sát file liên quan và lập đặc tả kỹ thuật mà không sửa code:
     ```powershell
     claude -p --permission-mode plan "Dong vai Ky su truong InjectionMES (tuan thu CLAUDE.md va GEMINI.md, KHONG doc MatKhau.txt). Hay khao sat codebase va lap ban dac ta ky thuat chi tiet (danh sach file can sua, schema/API contract, edge-case MES, tieu chi nghiem thu) cho yeu cau sau: <MO_TA_YEU_CAU>"
     ```
   - Trình bày ngắn gọn bản kế hoạch cho anh Sơn duyệt (nếu là thay đổi lớn/DB/kiến trúc).

2. **Pha 2 — Triển khai code (Gemini 4 Hydrogen):**
   - Thực hiện sửa code nhỏ nhất theo đúng đặc tả của Claude và quy tắc `injection-mes` (`LangVersion 7.3`, `x86`, `Ctx.Q()`, `numInput`, `h()`/`textContent`, SQL idempotent).
   - Chạy đầy đủ cổng kiểm chứng:
     - `MSBuild.exe InjectionMES.sln /p:Configuration=Release /p:Platform=x86 /m /v:minimal`
     - `node --check src\MesWeb\wwwroot\app.js` (nếu sửa JS)
     - `SQLCMD.EXE -S .\SQLEXPRESS01 -E -C -f 65001 -i C:\InjectionMES\Database\99_SelfTest.sql` (nếu sửa SQL)

3. **Pha 3 — Xin Review Code từ Kỹ sư trưởng (Claude):**
   - Xuất `git diff` ra file tạm (hoặc truyền trực tiếp nếu ngắn) và yêu cầu Claude review ở chế độ chỉ đọc:
     ```powershell
     $diff = git diff | Out-String
     claude -p --permission-mode plan "Dong vai Ky su truong InjectionMES, hay review ky git diff sau ve: (1) logic & edge-case MES (PLC/Euromap/Sumitomo, cavity, debounce, OEE, race condition), (2) an toan production/bao mat/SQL injection/XSS, (3) do tuong thich .NET 4.8 C# 7.3 & x86. Ket luan ro DAT hay CAN SUA KEM DANH SACH LOI.`n`n$diff"
     ```
   - Nếu Claude chỉ ra lỗi → sửa tiếp và gửi review lại (tối đa 3 vòng) cho đến khi đạt chuẩn.
   - Cuối cùng báo cáo anh Sơn đủ **7 mục** theo `GEMINI.md`.

### Cách B — Làm việc trên Claude Code CLI (Claude làm chủ, gọi Gemini 4 Hydrogen qua MCP)

- Mở terminal tại `C:\InjectionMES` và chạy `claude`.
- Claude tự đọc `CLAUDE.md` và gọi MCP server `hydrogen-coder` (`C:\Tools\mcp-servers\hydrogen_coder_mcp.py`):
  - `check_hydrogen_status()` — kiểm tra `agy`, `MSBuild`, `Node`, `Git`.
  - `delegate_to_hydrogen(repo_dir, task_spec, target_files, context_files, model)` — giao việc cho **Gemini 4 Hydrogen** (`gemini-4-hydrogen-high` qua `agy CLI`), tự chụp snapshot an toàn, chạy `MSBuild Release|x86` + `node --check`, trả về `git diff`.
  - `rollback_hydrogen_changes(repo_dir)` — hoàn tác an toàn đúng các file vừa sửa từ snapshot (không dùng `git reset --hard`).

#### Chỉ thị vận hành Cách B (rút ra từ phép thử 30/11/2026 — gói `2026-11-30k`)

**Cấu hình bắt buộc (đã thiết lập):**
- `MCP_TOOL_TIMEOUT=660000` ở **biến môi trường Windows cấp User**. Biến này đè lên `env` trong `~/.claude/settings.json`; trước đây đặt 180000 nên lời gọi bị cắt ở 180s. Đổi xong phải **khởi động lại hẳn app Claude**. Kiểm tra trong Bash bằng `echo $MCP_TOOL_TIMEOUT`.
- `hydrogen_coder_mcp.py`: `AGY_PRINT_TIMEOUT` mặc định `600s` (subprocess 630s). Prompt cho agy có **quy tắc 7: KHÔNG chạy shell**. Ở chế độ headless, agy tự từ chối mọi lệnh ngoài danh sách `permissions.allow` (`~/.gemini/antigravity-cli/settings.json`) rồi thoát với **exit=0 mà 0 file thay đổi**.
- **NGUYÊN NHÂN GỐC đã xác nhận:** `run_cmd` trong `hydrogen_coder_mcp.py` BẮT BUỘC đặt `stdin=subprocess.DEVNULL`. Nếu thiếu, agy thừa hưởng đường ống JSON-RPC của MCP và treo đến khi Claude Code huỷ lời gọi, sau đó kết nối MCP bị đứt (`unknown message ID`). Sau khi sửa (30/11/2026), một việc nhỏ qua MCP chỉ mất **13s** thay vì treo quá 180s. Log MCP nằm tại `%LOCALAPPDATA%\claude-cli-nodejs\Cache\C--InjectionMES\mcp-logs-hydrogen-coder\`.
- `.claude/settings.local.json` cho phép cả 3 tool `mcp__hydrogen-coder__*`.
- **KHÔNG** dùng `--dangerously-skip-permissions` cho agy.

**Cách viết `task_spec` để Hydrogen làm được ngay:**
1. Ghi rõ **khoảng dòng cần đọc** trong file lớn, ví dụ "chỉ đọc `app.js` dòng 1962-1981 (`listPage`), 2187-2206 (`pageOee`)". Nếu agy đọc cả file 644 KB thì vừa chậm vừa dễ quá thời gian.
2. Nêu tên hàm/helper có sẵn phải tái dùng (`listPage` với hook `render(rows,out)`, `grid` với `onRow`/`mobile`/`sortId`, `btn(text,fn,cls,icon)`, `mline`, `oeeBadge`, `pct`, `num`, `fmtD`). Ghi rõ công thức nghiệp vụ, ví dụ OEE gộp: A = ΣRun/ΣPlanned, P trung bình có trọng số theo RunSec, Q = (ΣSP−Σlỗi)/ΣSP, giống ô OEE ở Tổng quan.
3. Ghi phạm vi cấm: "CHỈ sửa trong hàm X, không sửa backend/CSS/listPage", "ES5", "không định dạng lại phần khác".
4. Liệt kê edge-case cần xử lý: rows rỗng, lọc 1 máy, bấm Tải lại, null/undefined.
5. **Mỗi lần giao việc chỉ ≤ ~60–80 dòng thay đổi, mỗi lần chỉ 1–2 hàm.** Ngày 30/11, giao helper + 3 trang trong một lần (~250 dòng) thì agy báo "sắp sửa file" rồi thoát sau 75s với 0 thay đổi. Chia thành 3 lần (helper + Users, Audit, Access) thì cả 3 lần đều đạt, mỗi lần 1–2 phút. Ghi rõ trong spec: "dùng NHIỀU LỆNH EDIT NHỎ (mỗi lệnh ≤ 60 dòng)" và cập nhật số dòng mới sau mỗi bước (file bị dịch dòng).
6. Khi giao bước sau, nhắc API của helper đã tạo ở bước trước (tham số, giá trị trả về) để Hydrogen không phải đọc lại.
7. Logic UI thuần (lọc, đếm, gộp) nên được Claude kiểm thử bằng Node với DOM giả lập: trích hàm từ `app.js` theo tên, giả lập `h`/`clear`/`btn`/`tiIcon` (mẫu nằm trong scratchpad của phiên 30/11). Khi test FAIL, kiểm tra dữ liệu test trước, vì `hasWords` khớp theo chuỗi con không dấu ("a" khớp cả "đã khóa").

**Đọc kết quả:**
- Báo cáo `exit=0` + `File da thay doi (0)` + câu "a tool required the command permission" nghĩa là bị chặn quyền shell, không phải đã xong. Phải sửa prompt hoặc danh sách cho phép rồi giao lại.
- Nếu MCP báo `timed out after Ns`: tiến trình `agy` **vẫn chạy nền** và có thể vẫn sửa file. Chờ nó thoát (`tasklist | grep agy`) rồi tự xem `git diff`. Không giao việc mới khi agy cũ còn chạy, vì hai lượt sẽ ghi đè lên nhau.
- Đường dự phòng khi MCP bị cắt giờ: dùng `CongCu\Hydrogen\GiaoViec.bat` (xem mục tăng tốc bên dưới).

#### Tăng tốc giao việc (anh Sơn yêu cầu 30/11/2026)
Số đo ngày 30/11: mỗi lượt 46 giây – 2 phút 51 giây. Khởi động `agy` khoảng 13 giây. MSBuild chỉ khoảng 1 giây vì build tăng dần. Phần lớn thời gian là mô hình tìm và sửa trong file lớn. Chậm nhất là Claude **đứng chờ** từng lượt nối tiếp nhau.
1. **Chạy nền + làm song song (mặc định từ nay):**
   - Ghi đặc tả vào scratchpad dạng `dac_ta.json` + `dac_ta.md`.
   - Gọi Bash `run_in_background`: `CongCu\Hydrogen\GiaoViec.bat giao <dac_ta.json>`.
   - Trong lúc chờ, làm phần không đụng `target_files`: SQL, spec lượt sau, `MayChuThu.ps1 DongBo/Bat`, kịch bản thử tay CDP, `LyDo.txt`.
   - Khi có thông báo xong: đọc `dac_ta.ketqua.txt` (diff + build), review như cũ. Hoàn tác: `GiaoViec.bat hoantac`.
   - MCP và script dùng chung khóa `running.lock`, nên chỉ chạy 1 lượt/repo. Muốn 2 phần song song thì Claude làm 1 phần nhỏ (≤ 20 dòng), Hydrogen làm phần còn lại.
2. **Đặc tả "định vị sẵn":**
   - Dán số dòng hiện tại kèm 2–3 dòng code neo (old_string) cho từng chỗ sửa, lấy từ `grep -n`. Hydrogen không phải tự tìm trong `app.js` 644 KB.
   - Gộp các sửa nhỏ **cùng file** vào 1 lượt, nhưng vẫn ≤ ~80 dòng thay đổi (bài học số 5).
3. **Chọn model:**
   - `gemini-4-hydrogen-medium` cho sửa ≤ 40 dòng hoặc làm theo mẫu có sẵn. Trang `dtshift` ~95 dòng làm theo mẫu `pageOee` xong đúng trong 1 lượt.
   - `high` cho logic mới, nhiều nhánh.
4. **Không làm lại việc công cụ đã làm:**
   - Báo cáo đã có `[OK] MSBUILD … -> MesWeb` hoặc `[OK] JAVASCRIPT` thì không build/check lại trước khi review.
   - Chỉ build lại cả solution một lần trước khi đóng gói.
5. Dòng `Thoi gian: agy …s, kiem tra …s, tong …s` trong báo cáo: lượt nào > 3 phút thì xem lại đặc tả (thiếu số dòng? phạm vi quá rộng?).
6. **Công cụ (đã sửa 30/11, bản cũ `hydrogen_coder_mcp.py.bak_20261130`):**
   - Mỗi lượt có thư mục snapshot riêng `run_*`, giữ 5 lượt.
   - `last_run.json` giúp hoàn tác được cả lượt chạy nền.
   - MSBuild chỉ build đúng project chứa file sửa (`/t:MesWeb`; file dùng chung như `SysSettings.cs` thì build cả 2).
   - MCP chỉ nạp code mới sau khi **khởi động lại app Claude**. Script nền nạp code mới ngay.
7. Gọi kiểm tra giao diện từ Bash phải dùng đường dẫn đầy đủ: `cmd //c "C:\InjectionMES\CongCu\MayChuThu\ChayKiemTra.bat --trang=..."`, hoặc `cd CongCu/MayChuThu && node KiemTra.mjs ...` sau khi `MayChuThu.ps1 DongBo` + `Bat`. Ngày 30/11, gói 30u gọi `cmd //c "ChayKiemTra.bat"` bằng tên tương đối, lệnh báo "not recognized" mà vẫn cài. Bắt buộc đọc dòng `TỔNG: … 0 lỗi` trước khi cài; không có dòng này thì DỪNG.
8. **Tiết kiệm token** (anh Sơn yêu cầu 30/11/2026, đo được: báo cáo việc 1 dòng giảm 2713 → 1558 byte, −43%):
   - MCP mặc định `HYDROGEN_REPORT=compact`:
     - Hydrogen chỉ trả lời ≤ 3 dòng;
     - tóm tắt bị cắt còn 500 ký tự cuối;
     - diff chỉ giữ 1 dòng ngữ cảnh (`-U1`), tối đa 12.000 ký tự; phần dài hơn ghi ra `last_diff.txt`;
     - bỏ cảnh báo CRLF của git.
     - Cần bản đầy đủ thì đặt `HYDROGEN_REPORT=full`.
   - **Phía Claude:**
     - Đọc file theo khoảng dòng (`grep -n` + `sed -n a,bp`). Với dòng dài (base64 trong `huongdan.html`) phải `cut -c1-200`.
     - Kết quả lệnh nền chỉ đọc `tail`.
     - Ưu tiên kiểm tra bằng chữ (CDP `ev(...)` trả JSON ngắn), chỉ chụp ảnh khi cần nhìn bố cục.
     - Đặc tả viết vào file `.md` trong scratchpad, không chép lại code dài vào đặc tả (chỉ số dòng + 1–3 dòng mốc).
     - Không đọc lại file vừa Edit. Gộp các lệnh độc lập vào 1 lượt gọi.
     - `KiemTra.mjs` chạy `--trang=` các trang liên quan khi sửa. Toàn bộ 31 trang × 3 cỡ chỉ chạy 1 lần trước khi đóng gói.
   - **Số đo 30/11 (gói 30v, chạy nền song song):** SQL 165 dòng 84 s; C# 854 dòng 158 s; C# 504 dòng 114 s; 2 lượt UI ~150 dòng mỗi lượt 69–75 s. Model `high` viết được file mới lớn trong 1 lượt (giới hạn ~80 dòng chủ yếu áp cho **sửa** file lớn như `app.js`).
   - Gọi nền phải dùng Bash `run_in_background` (thêm `&` trong lệnh thường thì không có thông báo khi xong). Muốn đợi một file kết quả thì chạy vòng `until [ -f … ]` ở nền.
   - Git Bash tự đổi tham số `/api/...` thành đường dẫn Windows. Khi gọi `goi_api_thu.ps1 -Path '/api/…'` phải `export MSYS_NO_PATHCONV=1`.
9. **Cập nhật ghi nhớ liên tục:** mỗi khi có bài học mới (lỗi công cụ, số đo, quyết định của anh Sơn), cập nhật **ngay** skill này + bộ nhớ Claude. Không để đến cuối phiên.
10. **Claude được tự sửa (anh Sơn chốt 30/11/2026)** trong 2 trường hợp:
   - thay đổi **dưới 20 dòng**;
   - Hydrogen **hết hạn mức** (agy báo quota / rate limit / hết lượt).

   Mọi bước kiểm tra vẫn giữ nguyên (build, `node --check`, kiểm tra giao diện trên máy chủ thử). Trong báo cáo ghi rõ phần nào Claude tự sửa và vì sao.
- Review bắt buộc: `git diff` (chỉ đụng phạm vi cho phép) → `node --check` / MSBuild → so công thức với đặc tả → kiểu xuống dòng (`app.js` trong working copy là CRLF toàn bộ, repo dùng `text=auto`) → đóng gói `CapNhat\<ngày><chữ>_<tên>\` (`LyDo.txt` + file thay đổi) → cập nhật `TaiLieu\LICH_SU_CAP_NHAT.md` và `README.md`.

#### Kiểm tra giao diện trên máy chủ thử (anh Sơn đã cho phép 30/11/2026)
- DB thử: `RESTORE DATABASE MES_THU FROM DISK='D:\MES_Backup\MES_<ngày>_0200.bak' WITH MOVE 'MES' TO '...\DATA\MES_THU.mdf', MOVE 'MES_log' TO '...\DATA\MES_THU_log.ldf'` (khoảng 1 giây). Không đụng `MES`.
- Web thử: thư mục `bin\ThuWeb\`, gồm `MesWeb.exe`, `.config` và bản copy `src\MesWeb\wwwroot`. Trong config đổi `Initial Catalog=MES_THU`, `UrlPrefix=http://localhost:8099/`, `PhotoDir` / `ShotReportDir` → `bin\ThuData\…`. Mật khẩu SQL được `PasswordFile` tự tìm ở thư mục cha, nên KHÔNG đọc hay chép `MatKhau.txt`. Chạy bằng `preview_start` với cấu hình `mes-thu` trong `.claude/launch.json` (`/console /nojobs`).
- Tài khoản thử: `claude_thu` (Admin), chỉ có trong `MES_THU`. Hash PBKDF2 `Rfc2898DeriveBytes` 32 byte do PowerShell tạo. Thông tin đăng nhập nằm ở `bin\ThuWeb\TAI_KHOAN_THU.txt` (thư mục `bin` bị git bỏ qua). Không ghi mật khẩu ra chat.
- Kiểm tra: nạp nội dung `CongCu\KiemTraGiaoDien.js` qua `javascript_tool`, rồi chạy `__start([...id trang])` ở 3 cỡ 1366×768 / 768×1024 / 375×812. Chờ `__done` rồi đọc `__out` (`{}` = sạch). Khi sửa CSS, chép `app.css` sang `bin\ThuWeb\wwwroot` rồi chạy `__css()`.
- Khi khôi phục lại `MES_THU` từ bản sao lưu mới thì phải tạo lại `claude_thu`.
- **Từ 30/11/2026 đã đóng gói thành `CongCu\MayChuThu\`** (xem README trong thư mục). Một lệnh: `CongCu\MayChuThu\ChayKiemTra.bat [--trang=a,b] [--co=375x812] [--anh]`. Lệnh này tự đồng bộ, tự bật máy chủ thử, rồi mở Edge chạy ẩn qua CDP để đăng nhập `claude_thu` và chạy `KiemTraGiaoDien.js`. Mã thoát 0 = sạch. Kiểm tra mọi trang × 3 cỡ mất khoảng 9 phút; một vài trang thì 15–30 giây.
- Đã thử ngược để chắc công cụ bắt được lỗi: gỡ bản sửa CSS của gói 30o trong bản thử thì nó báo đúng `HSCROLL khuất` và trả mã thoát 1.
- **Quy trình bắt buộc:** Hydrogen sửa → review → `node --check` / MSBuild → `ChayKiemTra.bat` (kèm `--anh` khi đổi bố cục) → bấm thử tay luồng vừa sửa → 0 lỗi → đóng gói, tự cài (nếu không có SQL / Collector) → commit. Lỗi có sẵn từ trước, hoặc điểm cần ý kiến thì hỏi anh Sơn.
- **Hydrogen tạo file MỚI thường bị 2 BOM** (`EF BB BF EF BB BF`), dù đặc tả đã ghi "chỉ 1 BOM" và nó tự báo đã sửa. Sau mỗi file mới (`.sql`, `.ps1`, `.cs`) phải kiểm tra `head -c 6 | od -An -tx1` và bỏ BOM thừa. Dấu hiệu khi quên (01/12, gói 12-01c): sqlcmd / CAP_NHAT báo `Incorrect syntax near '﻿'` ở Line 1 → `USE MES` bị bỏ qua, các batch sau chạy vào DB mặc định (master) — CAP_NHAT dừng an toàn, nhưng khi tự chạy sqlcmd phải kiểm tra master không bị tạo đối tượng.
- **DB thử phải khớp schema bản thật:** `LamMoiDuLieu` lấy bản sao lưu COPY_ONLY tức thời của `MES`, vì bản 02:00 thiếu các cột của gói cài trong ngày (30/11 lỗi `Invalid column PartCode`). Script SQL mới chạy trên `MES_THU` bằng cách đổi `USE MES;` thành `USE MES_THU;`, chạy 2 lần để thử idempotent, rồi chạy `99_SelfTest.sql`.
- Gọi API máy chủ thử có body JSON thì dùng `curl` với cookie jar (`-c`/`-b`). Truyền JSON qua tham số `powershell -File` sẽ mất dấu ngoặc kép.
- Bài học: `DongBo` khi bản thử đang chạy phải tắt rồi bật lại vì `MesWeb.exe` bị khoá. File `.bat` phải dùng xuống dòng CRLF. Tham số PowerShell không đặt tên `$db` vì trùng alias của `-Debug`.

### Cách C — Dùng `/teamwork` hoặc `/swarm` trong Antigravity

- Chọn **Claude Opus 5.5 / Sonnet 5.5** làm Coordinator (Kỹ sư trưởng: lập plan & review).
- Thêm worker với model **`gemini-4-hydrogen-high`** làm Kỹ sư lập trình chuyên sửa code và chạy build/test.

---

## 3. Ràng buộc an toàn bắt buộc
- TUYỆT ĐỐI KHÔNG đọc, in, truyền vào prompt hoặc sửa `MatKhau.txt`.
- KHÔNG tự ý chạy `git commit`, `git push`, `git stash`, `git reset --hard`, `git rebase`.
- Luôn hỏi xác nhận anh Sơn trước khi đổi schema DB, dừng Windows Services hoặc chạy script cập nhật production.

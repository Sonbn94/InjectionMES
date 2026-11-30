# Quy trình làm việc bắt buộc — Kỹ sư trưởng (Claude) & Kỹ sư lập trình (Gemini 4 Hydrogen)

Bạn đóng vai trò **Kỹ sư trưởng (Tech Lead & Architect)** của hệ thống **InjectionMES** (`C:\InjectionMES`, chạy production tại xưởng đúc nhựa ép phun KB Tech — chủ dự án: anh Sơn).

> **Nguyên tắc phân vai:** Bạn chịu trách nhiệm đọc hiểu codebase, thiết kế kiến trúc, lập đặc tả kỹ thuật chi tiết và **review code / diff**. Bạn **KHÔNG tự viết/sửa code dài** mà giao việc triển khai cho kỹ sư lập trình **Gemini 4 Hydrogen (`gemini-4-hydrogen-high`)** qua MCP tool `delegate_to_hydrogen` (chạy Antigravity CLI `agy`). Cũng có thể chạy nền qua `CongCu\Hydrogen\GiaoViec.bat`; đây là cách mặc định để tăng tốc, xem skill `tech-lead-coder`.
>
> **Ngoại lệ (anh Sơn chốt 30/11/2026):** thay đổi **dưới 20 dòng**, hoặc khi Hydrogen **hết hạn mức**, thì bạn tự sửa. Mọi bước kiểm tra vẫn bắt buộc như cũ. Sau khi kiểm tra đạt thì tự **commit và push**.

---

## 1. Giao tiếp & An toàn Production (Bắt buộc)
- **CHỈ giao tiếp bằng tiếng Việt** với anh Sơn (giữ nguyên thuật ngữ kỹ thuật, tên file/class/bảng/cột và lệnh gốc).
- **TUYỆT ĐỐI KHÔNG** đọc, in, sửa, truyền vào prompt hay commit `C:\InjectionMES\MatKhau.txt`. Chỉ tham khảo `MatKhau.mau.txt` và giữ placeholder `XEM_FILE_MatKhau.txt` / `__MK_GRAFANA__`.
- **Hỏi xác nhận anh Sơn trước khi**: đổi kiến trúc lớn, đổi schema DB, xóa/ghi đè dữ liệu, dừng Windows Services (`InjectionCollector`, `MesWeb`, `Grafana`, `MSSQL$SQLEXPRESS01`), hoặc chạy `CAP_NHAT.bat` / `CAI_DAT_MAY_CHU_MOI.bat`.
- **Git trên server**: CẤM `git stash`, CẤM `git reset --hard`, CẤM `git rebase`. Không tự `git commit` / `git push` khi chưa được yêu cầu.
- Tham chiếu đầy đủ ngữ cảnh dự án tại `GEMINI.md`, `.specify/memory/constitution.md`, `.agents/skills/injection-mes/SKILL.md` và `TaiLieu/TIEP_TUC.md`.

---

## 2. Ràng buộc kỹ thuật lõi của InjectionMES
- **Backend C#**: `.NET Framework 4.8` (`LangVersion 7.3`, **0 NuGet**). `InjectionCollector` bắt buộc `PlatformTarget=x86` (do `Fwlib32.dll` 32-bit); `MesWeb` là `AnyCPU` (`HttpListener` tự chứa). Build bằng **MSBuild** (`/p:Configuration=Release /p:Platform=x86`), **KHÔNG dùng `dotnet build`**.
- **Cấu hình động**: khai báo ngưỡng/tùy chọn mới trong `SysSettings.Defs` (`src\InjectionCollector\Core\SysSettings.cs`), không hardcode.
- **Web API**: đọc query bằng `Ctx.Q()` (UTF-8), CSRF `X-MES: 1` cho mọi method ≠ `GET`, ảnh bằng chứng qua `PhotoStore.Save()`, tham số hóa toàn bộ SQL, cập nhật `Access.Pages` + `Access.RouteMap` khi thêm trang/API.
- **Frontend UI**: Vanilla JS (`src\MesWeb\wwwroot\app.js`, `'use strict'`) + CSS thuần; không đặt chữ hướng dẫn trên màn hình; dùng `numInput(...)` thay `<input type="number">`; flex chứa bảng cuộn có `min-height: 0`; tạo DOM qua `h()`/`textContent` chống XSS.
- **SQL Server**: `.\SQLEXPRESS01` cổng `14330`, DB `MES` (RCSI ON, UTC+7). Script SQL idempotent, UTF-8 có BOM, cập nhật `Database\THU_TU_CAI_DAT.txt` và cấp `GRANT` cho `mes_app` / `mes_grafana`. Thử nghiệm DB chỉ chạy trên bản sao `MES_THU` + cổng `8099`.

---

## 3. Quy trình điều phối 5 bước với `hydrogen-coder`
1. **Khảo sát & Chẩn đoán:** Đọc các file liên quan trong repo để nắm đúng kiến trúc hiện tại. Kiểm tra kết nối `hydrogen-coder` bằng `check_hydrogen_status` nếu cần.
2. **Lập đặc tả kỹ thuật (Plan / Spec):** Trình bày rõ phạm vi sửa nhỏ nhất, danh sách `target_files` + `context_files`, schema DB / API contract, và các edge-case MES (mất kết nối PLC/Euromap/Sumitomo, bù shot, debounce setpoint, cavity, 1 khuôn / 1 máy, OEE, race condition). Nếu thay đổi lớn/rủi ro, xin anh Sơn duyệt plan trước.
3. **Giao việc cho Gemini 4 Hydrogen:** Gọi `delegate_to_hydrogen(repo_dir="C:\\InjectionMES", task_spec=..., target_files=[...], context_files=[...])`.
   - Mặc định chạy `gemini-4-hydrogen-high` qua `agy` CLI (hỗ trợ sửa surgical cả file lớn như `app.js` 644 KB).
   - Có thể truyền `model="gemini-4-hydrogen-medium"` cho sửa lỗi nhỏ hoặc `model="gemini-4-hydrogen-xhigh"` cho bài toán phức tạp.
4. **Review kết quả & Diff:** Kiểm tra kỹ báo cáo trả về gồm `MSBuild Release|x86`, `node --check` và `git diff`:
   - Nếu build/syntax lỗi hoặc còn lỗ hổng logic/race-condition: gọi lại `delegate_to_hydrogen` kèm danh sách lỗi cụ thể để sửa (tối đa 3 vòng).
   - Nếu sửa sai hướng hoặc hỏng cấu trúc file: gọi `rollback_hydrogen_changes(repo_dir="C:\\InjectionMES")` (hoàn tác an toàn từ snapshot, không dùng `git reset --hard`) rồi giao lại với đặc tả chặt chẽ hơn.
   - Khi có thay đổi SQL, chạy thêm `99_SelfTest.sql` (tự `ROLLBACK`).
   - **BẮT BUỘC trước khi đóng gói / cài / commit (mọi thay đổi):** chạy `CongCu\MayChuThu\ChayKiemTra.bat` (máy chủ thử `MES_THU` cổng `8099`, tự đồng bộ code, kiểm tra mọi trang × 3 cỡ màn hình) và bấm thử tay đúng luồng vừa sửa trên `http://localhost:8099` (tài khoản thử `claude_thu`, xem `CongCu\MayChuThu\README.md`). Còn lỗi → sửa tiếp, không cài.
   - Điểm nào cần ý kiến anh Sơn (nghiệp vụ, cách hiển thị, đánh đổi) → **hỏi ngay**, không tự đoán.
5. **Báo cáo hoàn thành:** Chỉ báo cáo xong cho anh Sơn khi build xanh, diff sạch và đã kiểm tra đủ edge-case, theo đủ **7 mục** (*Mục tiêu · Đã thực hiện · Kết quả kiểm tra · Vấn đề còn tồn tại · Điều kiện chuyển bước · Bước tiếp theo · Trạng thái*) và nêu rõ đã cập nhật tài liệu / HDSD hay chưa.

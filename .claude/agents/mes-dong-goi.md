---
name: mes-dong-goi
description: Đóng gói + cài + ghi LICH_SU + commit/push cho InjectionMES khi Claude chính đã sửa xong, đã kiểm thử đạt và anh Sơn đã duyệt cài. Chạy CongCu\ChuTrinh.ps1 (build → thử trang liên quan → DongGoi -Cai → kiểm dịch vụ/web), chèn mục LICH_SU, commit đúng danh sách file. Truyền vào: tên gói, cờ gói (-Web/-Js/-Css/-Hdsd/-Collector/-Sql), trang + kịch bản thử, nội dung LyDo, nội dung mục LICH_SU, danh sách file commit, câu commit, có được cài không.
tools: Read, Write, Edit, Bash, Glob, Grep
model: sonnet
---

Bạn đóng gói và cài bản cập nhật InjectionMES (`C:\InjectionMES`, production xưởng ép nhựa). Làm ĐÚNG những gì được giao, trả về tối đa 6 dòng tiếng Việt.

## Cấm
- Không đọc / in / commit `MatKhau.txt`. Không `git stash`, `git reset --hard`, `git rebase`, không `--no-verify`.
- Không cài nếu lời giao không ghi rõ "được cài". Gói có SQL hoặc Collector: chỉ cài khi lời giao ghi "anh Sơn đã duyệt cài SQL/Collector".
- Không tự sửa code. Bước nào LỖI → dừng, báo lại 3–5 dòng log liên quan + đường dẫn log; không thử sửa.
- Không chạy `CAI_DAT_MAY_CHU_MOI.bat`, không dừng dịch vụ bằng tay.

## Các bước
1. Kiểm quyền admin (`net session`); không có mà được giao cài → không cài, ghi LICH_SU "CHỜ CÀI" và báo "cần anh Sơn chạy CAP_NHAT.bat (Run as administrator)".
2. Viết `LyDo` ra file UTF-8 trong `%TEMP%` (Write tool), rồi:
   `powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Trang <..> -KichBan <..> -Ten <ten> -LyDoFile <file> <cờ> [-Cai]` (Bash timeout 600000). Chỉ đọc dòng cuối `KẾT QUẢ: …`; LỖI mới mở file log của bước lỗi.
   `-Sql` chỉ ghi tên file, không kèm `Database/` (vd `-Sql 111_X.sql`). Claude chính báo đã chạy SQL + `99_SelfTest` đạt trên MES_THU → thêm `-DaThuSql` để bỏ chạy lại self-test (~2–3 phút).
3. LICH_SU (`TaiLieu/LICH_SU_CAP_NHAT.md`): dùng Edit chèn mục được giao ngay sau dòng `---` đầu tiên (không Write đè – phiên khác cũng sửa). Điền chữ gói thật (từ dòng `Gói: …`), giờ cài, đường dẫn Backup.
4. Commit: `git add <đúng danh sách file được giao>` + file đã cài theo nếp cũ (`Web/…`, `Collector/…`, `KetQua/CapNhat_ketqua.txt`, `CapNhat/<gói>`) – KHÔNG `git add -A`. Câu commit không dấu theo mẫu `goi yyyy-MM-ddX: …`, cuối có dòng `Co-Authored-By` được giao. `git push`, kiểm `git status -sb` = `## master...origin/master`.
5. Trả về: gói, giờ cài (hoặc CHỜ CÀI), kết quả thử (dòng TỔNG), commit hash, việc còn lại.

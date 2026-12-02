---
name: dong-goi-cai-dat
description: Đóng gói cập nhật InjectionMES (CapNhat\<ngày><chữ>_<tên>), cài lên bản thật bằng CAP_NHAT nogit, ghi TaiLieu\LICH_SU_CAP_NHAT.md, commit + push đúng quy tắc. Dùng khi đã sửa xong code / SQL và đã kiểm tra đạt trên MES_THU, khi người dùng nói "cài", "đóng gói", "cài lên bản thật", "commit và push".
---

# Đóng gói & cài đặt (InjectionMES)

**Điều kiện trước khi đóng gói** (không có → dừng, làm trước):
1. Build xanh: `"C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe" InjectionMES.sln -p:Configuration=Release -p:Platform=x86 -t:MesWeb -v:m -nologo` (đổi `-t:` nếu sửa Collector), `node --check src\MesWeb\wwwroot\app.js`.
2. `CongCu\MayChuThu\ChayKiemTra.bat --trang=<trang liên quan>` → `0 lỗi` (bắt buộc kể cả gói chỉ có app.js / huongdan.html; chỉ các trang liên quan – anh Sơn 02/12/2026) – xem skill `thu-may-chu-thu` mục 5.
3. Gói có **SQL** hoặc **Collector**: anh Sơn đã duyệt (đổi schema / dừng InjectionCollector). Gói chỉ Web (exe + wwwroot, không SQL) → được tự cài.

**Ưu tiên (02/12/2026):** giao agent `mes-dong-goi` (Sonnet) hoặc chạy `CongCu\ChuTrinh.ps1 ... -Ten <ten> -LyDoFile <file> <cờ> -Cai` (thử + đóng gói + cài + kiểm web trong 1 lệnh, chỉ in dòng ĐẠT/LỖI).

## 1. Đóng gói + cài: `CongCu\DongGoi.ps1`
```
powershell -NoProfile -File CongCu\DongGoi.ps1 -Ten <ten_khong_dau> [-Web] [-Js] [-Css] [-Hdsd] [-Collector] [-Sql 61_X.sql,62_Y.sql] -LyDo "<nội dung>" -Cai
```
- Tự chọn chữ cái chưa dùng trong ngày (phiên khác cũng tạo gói cùng ngày), chép file, ghi `LyDo.txt` UTF-8 BOM, chặn SQL thiếu BOM / BOM kép.
- Gói dựng ở `%TEMP%` rồi mới chuyển vào `CapNhat\` (phiên khác chạy CAP_NHAT giữa chừng không cài gói dở). Chữ cái = chữ lớn nhất trong ngày + 1.
- `-Cai` TỪ CHỐI nếu còn gói khác chưa cài (có thể của phiên khác, chưa duyệt) – hỏi phiên đó / anh Sơn trước.
- `-Cai` gọi thẳng `Scripts\CapNhatTatCa.ps1 nogit` (KHÔNG treo ở "Press any key" như `CAP_NHAT.bat`), in dòng THÀNH CÔNG / LỖI / Sao lưu, kiểm tra `DA_CAI.txt`.
- Gọi từ **Bash**: KHÔNG dùng `` `r`n `` trong `-LyDo` (bash coi backtick là lệnh → mất xuống dòng, 01/12 gói 12-01t). Viết LyDo ra file `.txt` bằng Write tool rồi truyền `-LyDoFile <đường dẫn>`.
- Mẫu `-LyDo`: `Ngày: dd/MM/yyyy` · `Lý do: <anh Sơn yêu cầu / lỗi gì>` · `Thay đổi:` từng file + ý chính · `Không dừng InjectionCollector.` (nếu đúng). Xuống dòng bằng `` `r`n `` trong PowerShell.
- Có SQL: sau khi cài, xác nhận object nằm đúng DB: `sqlcmd -S localhost,14330 -E -C -h -1 -W -Q "SELECT OBJECT_ID('MES.dbo.<Bang>'), OBJECT_ID('master.dbo.<Bang>')"` (master phải NULL).
- Kiểm tra sau cài: dòng log mới trong `Web\Logs\web_<yyyyMMdd>.log` (vd KHSX đọc lại, tự ghép…), số liệu bằng SELECT chỉ đọc trên MES.

## 2. Ghi lịch sử – `TaiLieu\LICH_SU_CAP_NHAT.md`
Thêm mục MỚI lên đầu (ngay sau dòng `---` đầu tiên), theo mẫu:
```
## yyyy-MM-dd (<chữ>) – <tiêu đề ngắn> (gói `<tên gói>`)
**Lý do**: ...
**Nội dung**: file → thay đổi chính (tên hàm / bảng / API).
**Kiểm tra**: MES_THU ..., N trang × 3 cỡ 0 lỗi. **ĐÃ CÀI dd/MM HH:mm**. Quay lại: `Backup\<gói>_<yyyyMMdd_HHmmss>\Web`.
```
File này các phiên khác cũng sửa → dùng Edit chèn, không Write đè.

## 3. Commit + push
- Được commit khi: anh Sơn yêu cầu, HOẶC thay đổi < 20 dòng do Claude tự sửa đã kiểm tra đạt (CLAUDE.md). Gói do Hydrogen làm → hỏi trước.
- CẤM `git stash`, `git reset --hard`, `git rebase`, không commit `MatKhau.txt`. Phiên phụ: chỉ add file mình sửa; anh Sơn nói "commit toàn bộ" thì `git add -A` sau khi rà bí mật (config chỉ được có placeholder `XEM_FILE_MatKhau.txt`, không API key / token).
- Message: `goi yyyy-MM-ddX: <tóm tắt không dấu>` + gạch đầu dòng + dòng `Co-Authored-By` theo nhắc của hệ thống. Kiểm tra `git status -sb` = `## master...origin/master`.

## 4. Báo cáo anh Sơn (tiếng Việt)
Đã cài lúc mấy giờ, gói nào, commit gì; đã kiểm tra gì; điều CHƯA kiểm tra (vd chưa mở giao diện bản thật).

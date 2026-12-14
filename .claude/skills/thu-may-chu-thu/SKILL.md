---
name: thu-may-chu-thu
description: Kiểm thử thay đổi InjectionMES trên máy chủ thử MES_THU cổng 8099 trước khi cài – đồng bộ exe, chạy SQL lên MES_THU, gọi API bằng tài khoản thử, bấm thử giao diện headless ở 3 cỡ màn hình, ChayKiemTra, dọn file tạm. Dùng sau khi build / Hydrogen sửa xong, khi cần "thử", "test", "kiểm tra giao diện", hoặc trước skill dong-goi-cai-dat.
---

# Thử trên máy chủ thử MES_THU (8099)

Tất cả chạy từ `C:\InjectionMES`. KHÔNG thử ghi dữ liệu trên DB `MES` (chỉ SELECT đọc). Không in mật khẩu tài khoản thử (`bin\ThuWeb\TAI_KHOAN_THU.txt`).
> Hướng dẫn chi tiết viết/sửa kịch bản Playwright, kiểm tra 5 cỡ màn hình và xử lý flaky test: xem `references/PLAYWRIGHT.md`.

## 1. Đồng bộ code lên máy chủ thử
`powershell -NoProfile -File CongCu\MayChuThu\MayChuThu.ps1 DongBo` (tắt → chép exe + wwwroot → bật lại). Trạng thái: `... TrangThai`. Máy chủ thử chạy `/nojobs` → timer (đọc KHSX, tự gán lý do…) KHÔNG chạy; gọi API reload thay thế (vd `POST /api/plan/reload`).

## 2. SQL lên MES_THU
`powershell -NoProfile -File CongCu\MayChuThu\ChaySqlThu.ps1 -File Database\<NN_Ten>.sql` – tự bỏ BOM (kể cả kép), đổi `USE MES;` → `USE MES_THU;`, `-I`, cảnh báo nếu lỡ tạo object trong master. Hàm / thủ tục đọc: `sqlcmd -S localhost,14330 -E -C -d MES_THU -W -Q "..."`. Lưu ý: MES_THU là bản sao cũ – ghép khuôn, shot gần đây ít hơn MES → số liệu thấp không hẳn là lỗi (so bằng SELECT trên MES).

## 3. Gọi API bằng tài khoản thử
`powershell -NoProfile -File CongCu\MayChuThu\GoiApi.ps1 -Path "/api/..." [-Post '<json>']` (Git Bash: `export MSYS_NO_PATHCONV=1`). In thời gian + JSON. Thử cả trường hợp biên (gán lại y hệt, dữ liệu trống, quyền).

## 4. Bấm thử giao diện headless
`node CongCu\MayChuThu\ThuTay.mjs <kich_ban.mjs> <thu_muc_anh>` – tự đăng nhập, bắt lỗi JS, LUÔN tắt Edge theo tên profile + xóa profile. Kịch bản mẫu: `CongCu\MayChuThu\KichBan\VD_TongQuan.mjs` (hàm `go / size / ev / shot / DO_TRAN`).
- Đo 3 cỡ: 1366×768, 1280×768, 375×812 (mobile). Kiểm: không cuộn ngang, ô không tràn (`DO_TRAN`), nhãn không xuống dòng, chiều cao thẻ không đổi khi thêm chữ.
- Thử số dài nhất bằng cách gán tạm vào DOM (vd `18.288 / 21.600`). Giả lập bàn phím điện thoại: 375×420.
- KHÔNG chạy OCR thật (tốn hạn mức API) – gán ảnh giả vào DOM.
- Xem ảnh bằng Read; xong việc xóa ảnh `.png` trong scratchpad.
- Trường hợp cần agent riêng: subagent `mes-ui-tester`.

## 4b. Gửi ảnh sau sửa cho anh Sơn (BẮT BUỘC khi sửa giao diện – anh Sơn yêu cầu 01/12/2026)
Chụp đúng màn hình / luồng vừa sửa ở 1366×768 và 375×812 (thêm 1280 nếu bố cục chật) → gửi bằng **SendUserFile** (`display: "render"`, caption nêu màn hình, cỡ, số giả nếu có) → **chờ anh xem / góp ý** rồi mới cài bản thật và commit. Anh thường xem qua Remote Control trên điện thoại: gửi ảnh, không chỉ mô tả bằng chữ. Xóa ảnh khỏi scratchpad sau khi anh đã xem.

## 4b. Một lệnh cho cả chu trình (02/12/2026 – ưu tiên dùng)
`powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 [-Build MesWeb|Collector|Ca2] -Trang <a,b> [-KichBan X.mjs,Y.mjs] [-Anh <thư mục>]` → build → node --check → DongBo → kịch bản → KiemTra trang; mỗi bước 1 dòng `[ĐẠT]/[LỖI]`, log đủ ở `%TEMP%\chutrinh_*`. Đo: build + 1 kịch bản + 1 trang × 3 cỡ = 48 s. Chỉ mở log khi LỖI (exit 1).

## 5. Kiểm tra trang liên quan (bắt buộc trước khi cài / commit)
Anh Sơn chốt 02/12/2026: **chỉ kiểm thử chỗ liên quan** để giảm thời gian.
`cmd //c "C:\InjectionMES\CongCu\MayChuThu\ChayKiemTra.bat --trang=<a,b,c>"` (tên trang = hash không có `#`, vd `users,shothour,oee`) → dòng cuối `TỔNG: N trang × 3 cỡ – 0 lỗi`.
- Chọn trang: trang vừa sửa + mọi trang gọi hàm / dùng lớp CSS dùng chung bị đụng (tra `sua-giao-dien/references/THANH_PHAN.md` mục "Các trang đang gọi", `BAN_DO_TRANG.md`). Sửa C# / SQL: trang hiển thị dữ liệu của API / bảng đó (vd DowntimeAuto → `downtime,machine,oee`). Kèm kịch bản riêng của trang nếu có (`KichBan/`).
- Chạy TOÀN BỘ (không `--trang`, ~3–5 phút, Bash timeout 600000) chỉ khi sửa khung chung: `shell` / menu / `bottomnav`, `app.css` toàn cục (`:root`, `body`, `.bar`, `table.grid`, `@media` chung), hàm cốt lõi `h` / `grid` / `api` / `dialog` / `listPage` / `navSearchPage`, đăng nhập, `Access.Pages` / `RouteMap`; hoặc không xác định được phạm vi.
- Báo cáo ghi rõ đã kiểm những trang nào và vì sao đủ.

## 6. Dọn file tạm (bắt buộc cuối việc)
```
powershell -NoProfile -Command "'Edge: ' + (Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\" | ? { $_.CommandLine -like '*mesthu-*' }).Count + ', thu muc: ' + (Get-ChildItem $env:TEMP -Directory -Force | ? Name -like 'mesthu-*').Count"
```
Phải `0, 0` (trừ phiên khác đang chạy – chỉ dọn cái không đụng tới > 15 phút). Hook Stop của dự án cũng tự dọn cái > 30 phút.

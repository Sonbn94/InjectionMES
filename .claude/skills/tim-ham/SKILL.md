---
name: tim-ham
description: >-
  Tìm nhanh định nghĩa hàm, class, method, API route, SQL object và chỗ gọi kèm chính xác
  số dòng (StartLine-EndLine) trong InjectionMES bằng CongCu\TimHam.ps1 để tiết kiệm 70-90%
  token đọc file. Kích hoạt TRƯỚC khi đọc file dài như src\MesWeb\wwwroot\app.js, các file C#
  lớn trong src\ hoặc script SQL trong Database\.
---

# Tìm hàm & chỉ mục mã nguồn nhanh (`CongCu\TimHam.ps1`)

Skill dùng chung cho cả **Antigravity** và **Claude Code** nhằm tra đúng `File:DòngBắtĐầu-DòngKếtThúc` trước khi mở đọc code, tránh đọc nguyên file lớn (như `app.js` ~730 KB).

## Quy tắc sử dụng
1. **Không đọc cả file lớn** nếu chỉ cần xem/sửa 1–2 hàm. Luôn chạy `CongCu\TimHam.ps1` trước để lấy khoảng dòng, sau đó dùng công cụ đọc file theo đúng `StartLine`–`EndLine`.
2. Nếu phiên đang có MCP `context-mode`, có thể chạy lệnh qua `ctx_execute` khi kết quả dự kiến lớn; với kết quả ngắn (< 60 dòng) chạy trực tiếp PowerShell rất nhanh (< 1 giây).
3. Script đã tự động chặn `MatKhau.txt`, `TAI_KHOAN_THU.txt`, `RiengTu\`, `bin\`, `obj\`, `Backup\`, `CapNhat\`, `PhotoStore\`.

## Các lệnh thường dùng

```powershell
# 1. Tìm định nghĩa hàm / class / method / SP (ra File:Start-End)
powershell -NoProfile -File CongCu\TimHam.ps1 -Tim <ten_ham>

# Thu hẹp phạm vi theo ngôn ngữ: js | cs | sql | css
powershell -NoProfile -File CongCu\TimHam.ps1 -Tim <ten_ham> -PhamVi js

# 2. Xuất mục lục hàm trong 1 file dài (có thể kèm -Tim để lọc)
powershell -NoProfile -File CongCu\TimHam.ps1 -MucLuc src\MesWeb\wwwroot\app.js -Tim oee

# 3. Tìm nhanh route API ở cả C# backend và JS frontend
powershell -NoProfile -File CongCu\TimHam.ps1 -Api /api/oee

# 4. Tìm mọi chỗ gọi hàm / biến (lọc bỏ comment)
powershell -NoProfile -File CongCu\TimHam.ps1 -Goi PhotoStore.Save -PhamVi cs
```

## Lưu ý
- Khi tìm trang UI trên web MES, có thể kết hợp đọc thêm `.claude/skills/sua-giao-dien/references/BAN_DO_TRANG.md` để biết ngay `#hash` → hàm render → API → quyền.
- Với file SQL mới/đã tách trong `Database\`, dùng `-PhamVi sql` để tìm nhanh `CREATE TABLE / VIEW / PROCEDURE / FUNCTION / TRIGGER`.

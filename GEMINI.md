# InjectionMES — Quy tắc riêng cho Antigravity / Gemini

> **Luật lõi dùng chung nằm tại [`AGENTS.md`](AGENTS.md)** (Antigravity tự động nạp song song cả `AGENTS.md` và `GEMINI.md`). Mọi quy tắc bảo mật, an toàn production, kỹ thuật C#/Web/JS/SQL, kiểm chứng và cập nhật tài liệu trong `AGENTS.md` là **bắt buộc**.

## 1. Giải thích tiếng Việt trước mọi thao tác (Bắt buộc)
- Trước khi gọi bất kỳ tool **sửa file** hoặc **chạy lệnh terminal** nào, luôn viết 2–3 dòng tiếng Việt ngắn gọn nêu rõ:
  1. Sắp sửa file nào hoặc chạy lệnh gì,
  2. Lý do và tác động của thay đổi đó,
  rồi mới gọi tool để hệ thống hiện hộp thoại xác nhận.
- Mọi mô tả tóm tắt lệnh (`toolSummary`) và câu hỏi chọn phương án phải bằng tiếng Việt có diễn giải rõ ràng.

## 2. Chế độ làm việc & Nạp Skill dùng chung
- **Kho Skill dùng chung:** Antigravity tự động nạp toàn bộ skill dùng chung trong `.claude/skills/` thông qua file khai báo `.agents/skills.json` (đã loại trừ `giao-hydrogen` vốn chỉ dành cho Claude Code).
- **Chế độ Kỹ sư trưởng trực tiếp (`hydrogen-tech-lead`):** khi anh Sơn làm việc trực tiếp với Gemini/Hydrogen trong Antigravity (không qua Claude), kích hoạt skill `.agents/skills/hydrogen-tech-lead/SKILL.md` để tự chủ khảo sát, lập kế hoạch, điều phối subagent review/kiểm thử độc lập, chạy `CongCu\ChuTrinh.ps1` trên `MES_THU` và đóng gói `CongCu\DongGoi.ps1`.
- **Skill chuyên sâu ưu tiên kích hoạt đúng lúc:**
  - Tra cứu nhanh vị trí hàm/API/SQL trước khi mở file lớn → **`tim-ham`** (`CongCu\TimHam.ps1`).
  - Lập trình/bảo trì MES nói chung → **`injection-mes`**.
  - Sửa giao diện web MES / Grafana → **`sua-giao-dien`**.
  - Nghiệp vụ xưởng, vai trò, ca, máy → **`van-hanh-xuong`**.
  - Tối ưu SQL / thiết kế bảng & index → **`mes-sql-expert`**.
  - Gỡ lỗi khó & review diff → **`mes-debug-review`**, **`mes-security-audit`**.
  - Thử `MES_THU` / đóng gói / báo lỗi → **`thu-may-chu-thu`**, **`dong-goi-cai-dat`**, **`xu-ly-bao-loi`**.
- Luồng phối hợp 2 vai trò với Claude trong `.claude/skills/tech-lead-coder/SKILL.md` vẫn giữ nguyên khi cần.

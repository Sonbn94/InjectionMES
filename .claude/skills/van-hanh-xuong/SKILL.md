---
name: van-hanh-xuong
description: Kiến thức vận hành xưởng ép phun KB Tech với InjectionMES – tổ chức, vai trò, ai làm gì, ca, máy, quy trình hằng ngày, hiện trạng dùng MES. Dùng khi anh Sơn hỏi "ai làm gì / ai phụ trách / ca nào / xưởng đang dùng MES thế nào", khi anh kể thông tin vận hành mới ("ghi nhớ", "từ nay", "đổi người"), và TRƯỚC khi thiết kế tính năng / sửa giao diện (để biết ai dùng, dùng thiết bị gì, lúc nào).
---

# Vận hành xưởng + MES (anh Sơn duyệt 02/12/2026)

## Nơi lưu
| File | Nội dung | Lưu ở |
|---|---|---|
| `references/TO_CHUC.md` | Vai trò → việc hằng ngày, trang MES dùng, quyền MES, thiết bị | repo |
| `references/XUONG.md` | Ca, khu vực, máy (hãng, kết nối), vị trí TV / tablet | repo |
| `references/QUY_TRINH.md` | Luồng 1 ca + việc ngoài ca, ai làm bước nào trên trang nào | repo |
| `references/HIEN_TRANG.md` | Mức độ dùng MES đo từ DB (có ngày đo) + điểm nghẽn | repo |
| `references/CAU_HOI.md` | Bảng câu hỏi theo vai trò để hỏi dần anh Sơn; đánh dấu câu đã trả lời | repo |
| `references/NHAT_KY.md` | Thay đổi tổ chức / quy trình theo ngày | repo |
| `C:\InjectionMES\RiengTu\NHAN_SU.md` | **Tên người** – vai trò – ca – tài khoản MES | **CHỈ server** (`RiengTu/` trong `.gitignore`) |

**Quy tắc riêng tư:** tên người, SĐT, thông tin cá nhân CHỈ ghi vào `RiengTu\`. File trong repo chỉ ghi vai trò ("tổ trưởng ca đêm"), không ghi tên. Không lưu mật khẩu, không lưu SĐT / địa chỉ. Không đưa nội dung `RiengTu\` vào đặc tả giao Hydrogen hay commit message. Trước mỗi commit: `git status` không được có `RiengTu/`.

## 1. Trả lời câu hỏi
Đọc file liên quan (không đọc hết). Câu hỏi về người cụ thể → `RiengTu\NHAN_SU.md`. Không có thông tin → nói rõ "chưa có", thêm câu vào `CAU_HOI.md`, không đoán.

## 2. Ghi thông tin mới (anh Sơn kể)
1. Tách: phần có tên người → `RiengTu\NHAN_SU.md`; phần vai trò / quy trình → file repo tương ứng.
2. Ghi kèm ngày `(dd/MM/yyyy, nguồn: anh Sơn)`. Thông tin thay thế cái cũ → sửa tại chỗ + 1 dòng vào `NHAT_KY.md`.
3. Câu trong `CAU_HOI.md` đã được trả lời → đánh `[x]` + trỏ tới file đã ghi.
4. Commit file repo theo quy tắc CLAUDE.md (anh yêu cầu hoặc kèm gói khác). `RiengTu\` không bao giờ commit.

## 3. Cập nhật hiện trạng (số liệu)
`sqlcmd -S localhost,14330 -E -C -d MES -W -s"|" -i CongCu\VanHanh\DoHienTrang.sql` (CHỈ SELECT, không tên người) → cập nhật `HIEN_TRANG.md` (bảng có cột ngày đo; giữ số lần đo trước để so xu hướng). Danh sách tài khoản có tên: `CongCu\VanHanh\DanhSachTaiKhoan.sql` → chỉ ghi vào `RiengTu\NHAN_SU.md`.

## 4. Hỏi dần anh Sơn
Mỗi lần chỉ hỏi 3–5 câu chưa trả lời trong `CAU_HOI.md` (anh thường trả lời trên điện thoại), ưu tiên câu ảnh hưởng việc đang làm. Không hỏi lại câu đã `[x]`.

## 5. Dùng khi thiết kế / sửa giao diện
Trước khi đặc tả tính năng: tra `TO_CHUC.md` + `QUY_TRINH.md` xem ai dùng trang đó, thiết bị gì (điện thoại / tablet / PC / TV), lúc nào trong ca → đưa vào đặc tả (vd: công nhân đeo găng → nút ≥ 44 px, xem `sua-giao-dien/references/LUAT_UI.md`).

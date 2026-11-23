# InjectionMES – Nguyên tắc nền của dự án

Hệ thống MES theo dõi máy ép nhựa (FANUC ROBOSHOT…): dịch vụ thu thập dữ liệu, web MesWeb, SQL Server. Máy chủ chạy thật (production) đặt tại xưởng KB Tech. Chủ dự án: anh Sơn. Ngôn ngữ làm việc, tài liệu, thông báo trên giao diện: **tiếng Việt**.

## Nguyên tắc cốt lõi

### I. Hiểu đúng trước khi làm (BẮT BUỘC)
Không viết code khi chưa hiểu rõ yêu cầu và chưa có kế hoạch được anh Sơn xác nhận. Dự án đã chạy thật: kiểm tra hiện trạng trước, không làm lại từ đầu, không viết lại phần đang chạy tốt, không sửa mù (đọc hiểu → tìm nguyên nhân → đánh giá ảnh hưởng → sửa nhỏ nhất hợp lý → kiểm thử lại).

### II. Hỏi xác nhận trước việc rủi ro
Phải hỏi anh Sơn trước khi: đổi kiến trúc quan trọng, xóa / ghi đè dữ liệu, đổi cấu trúc DB, dùng dịch vụ tốn tiền, **cài gói lên server thật**, thay đổi có thể làm gián đoạn xưởng. Không bao giờ thử thao tác phá hủy trên dữ liệu thật.

### III. Thử trên bản sao, không thử trên dữ liệu thật
Mọi thay đổi được thử trên bản thử: khôi phục bản sao lưu `E:\MES_Backup\*.bak` thành DB `MES_THU` + web thử `bin\ThuWeb` (cổng 8099, PhotoDir riêng). Script SQL thử trên `MES_THU` phải bỏ dòng `USE MES;`. Xóa bản thử khi xong.

### IV. Không báo xong khi chưa kiểm chứng
Phân biệt rõ: đã viết code / đã kiểm tra cú pháp / đã chạy thử / đã kiểm thử đạt / đã triển khai / đã được anh Sơn nghiệm thu. Không kiểm được thì nói rõ. Báo cáo cuối mỗi giai đoạn theo 7 mục: Mục tiêu · Đã thực hiện · Kết quả kiểm tra · Vấn đề còn tồn tại · Điều kiện chuyển bước · Bước tiếp theo · Trạng thái.

### V. Giao diện dùng tốt trên điện thoại, kiểm ở mọi cỡ màn hình
Sau mỗi sửa giao diện chạy `CongCu\KiemTraGiaoDien.js` ở 5 cỡ (1024×768, 1366×650, 1920×1080, 768×1024, 375×812). Mọi khung flex chứa bảng phải có `min-height:0`. Ô nhập số dùng `numInput`, không dùng `type=number`. **Không đặt dòng chữ giải thích / hướng dẫn trên giao diện** – chỉ số liệu, trạng thái, lỗi và cảnh báo sự cố; phần giải thích để trong `TINH_NANG.md` và hướng dẫn sử dụng.

### VI. Tài liệu luôn đúng với phần mềm
Mỗi lần thêm / sửa tính năng hoặc giao diện phải cập nhật trong cùng gói: `HuongDan\KyThuatVien\HuongDan.html` (+ chụp lại ảnh bằng `CongCu\ChupAnhHuongDan.ps1`, chạy `TaoFileGuiDi.ps1`, in PDF bằng `CongCu\InPdfHuongDan.ps1`), `TINH_NANG.md`, `LICH_SU_CAP_NHAT.md`, `TIEP_TUC.md`. Báo cáo phải nói đã cập nhật hướng dẫn chưa.

### VII. Bảo mật và an toàn dữ liệu
Không để mật khẩu / khóa trong code hoặc git (dùng `MatKhau.txt`, đã `.gitignore`). Kiểm tra quyền và đầu vào ở backend (phân quyền theo `Access.cs`); chống SQL injection (tham số hóa), XSS, CSRF (`X-MES`). Không lưu mật khẩu người dùng dạng đọc được; không để dữ liệu nhạy cảm lọt vào log. Ảnh / file lớn để ngoài DB, DB chỉ lưu tham chiếu.

### VIII. Đơn giản, dễ bảo trì
Chọn công nghệ đơn giản, chi phí hợp lý; không lạm dụng thư viện. Không dồn mọi thứ vào một chỗ mới; mã thay đổi nhỏ nhất đủ dùng. Script SQL chạy lại nhiều lần không đổi kết quả và được thêm vào `Database\THU_TU_CAI_DAT.txt`.

## Ràng buộc kỹ thuật

- Backend: C# .NET Framework 4.7 (`src\MesWeb`, `src\InjectionCollector`); frontend: `wwwroot\app.js` + `app.css` thuần (không framework); DB: SQL Server Express `localhost\SQLEXPRESS01`, DB `MES`.
- Máy này là **server production** (INJ-MES-SERVER): không có Python / Node dùng cho MES; build bằng MSBuild (`C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe`); sqlcmd chạy bằng PowerShell.
- File văn bản tiếng Việt: UTF-8 (script `.ps1` và `.sql` cần BOM cho Windows PowerShell / sqlcmd); đường dẫn trong PowerShell luôn tuyệt đối.
- Không `git stash` / `git reset --hard` cả thư mục; đồng bộ với GitHub bằng `git merge`, **không `git rebase`** (rebase ghi đè web đang chạy).

## Quy trình làm việc và cách phát hành

1. Đặc tả (`/speckit-specify`) → làm rõ nếu cần (`/speckit-clarify`) → kế hoạch (`/speckit-plan`) → nhiệm vụ (`/speckit-tasks`) → thực hiện (`/speckit-implement`); anh Sơn xác nhận ở các mốc đặc tả và kế hoạch.
2. Phát hành bằng gói `CapNhat\<yyyy-mm-dd><chữ>_<tên>\` (`LyDo.txt`, `Database\*.sql`, `Web\…`, `Collector\…`, `KiemTra.sql`). Chép đúng file vào `Web\` / `Collector\` của repo và vào mọi gói chưa cài; ghi `LICH_SU_CAP_NHAT.md` + `TIEP_TUC.md`; commit + push `origin master`.
3. Cài lên server bằng `CAP_NHAT.bat` / `Scripts\CapNhatTatCa.ps1` **sau khi anh Sơn đồng ý**; kiểm tra sau cài (dịch vụ chạy, file khớp git, web trả lời); có sao lưu để quay lại.

## Quản trị nguyên tắc

Bản nguyên tắc này có hiệu lực hơn mọi thói quen làm việc khác. Sửa nguyên tắc phải được anh Sơn đồng ý, ghi lý do và nâng số phiên bản. Mọi đặc tả, kế hoạch và nhiệm vụ phải đối chiếu với các nguyên tắc trên; chỗ nào cần ngoại lệ phải ghi rõ lý do.

**Version**: 1.0.0 | **Ratified**: 2026-11-23 | **Last Amended**: 2026-11-23

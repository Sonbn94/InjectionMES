# Máy chủ thử & kiểm tra giao diện tự động

Bộ công cụ dùng để chạy **bản web thử** song song với bản thật, rồi **tự động kiểm tra giao diện** mọi trang ở 3 cỡ màn hình. Kiểm tra xong mới đóng gói, cài và commit.

| Thành phần | Giá trị |
| --- | --- |
| DB thử | `MES_THU` (khôi phục từ bản `D:\MES_Backup\MES_*.bak` mới nhất) |
| Dữ liệu DB thử | Dữ liệu `MES_THU` + bản sao lưu tạm ở `D:\MES_THU_Data` (từ 02/12/2026) |
| Web thử | `C:\InjectionMES\bin\ThuWeb\MesWeb.exe /console /nojobs`, địa chỉ `http://localhost:8099/` |
| Ảnh / báo cáo thử | `C:\InjectionMES\bin\ThuData\` |
| Tài khoản thử | `claude_thu` (Quản trị), **chỉ có trong `MES_THU`**; thông tin trong `bin\ThuWeb\TAI_KHOAN_THU.txt` (không commit) |

Không đụng tới DB `MES`, thư mục `Web\` hay các Windows Service đang chạy thật.

## Dùng nhanh

```powershell
CongCu\MayChuThu\ChayKiemTra.bat
```

Lệnh này đồng bộ code mới nhất sang bản thử (tự bật máy chủ thử nếu đang tắt), rồi kiểm tra mọi trang ở 1366×768, 768×1024 và 375×812. Mã thoát: `0` = sạch, `1` = có lỗi giao diện, `2`/`3` = lỗi môi trường. Có thể thêm tham số của `KiemTra.mjs`:

```powershell
CongCu\MayChuThu\ChayKiemTra.bat --trang=oee,users --co=375x812 --anh
```

## ChuTrinh.ps1 – 1 lệnh thử + đóng gói

Gộp build C#, `node --check app.js`, đồng bộ/bật máy chủ thử, kịch bản `ThuTay.mjs`, `KiemTra.mjs`, đóng gói `DongGoi.ps1` và kiểm tra dịch vụ sau cài; log đầy đủ ghi tại `%TEMP%\chutrinh_<thời điểm>\`, màn hình chỉ in 1 dòng mỗi bước.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Trang users -KichBan NguoiDung_ThuGon.mjs
powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Build MesWeb -TatCa -Anh bin\ThuData\AnhThu
powershell -NoProfile -ExecutionPolicy Bypass -File CongCu/ChuTrinh.ps1 -Build MesWeb -Trang oee -Ten sua_oee -LyDoFile C:\temp\lydo.txt -Web -Js -Cai
```

## Từng lệnh

| Lệnh | Việc làm |
| --- | --- |
| `MayChuThu.ps1 Bat` | Tắt bản thử cũ → tạo `MES_THU` nếu chưa có → đồng bộ code → tạo tài khoản thử nếu thiếu → bật và chờ HTTP 200 |
| `MayChuThu.ps1 DongBo` | Chép `src\MesWeb\wwwroot` và `MesWeb.exe` mới nhất (bản build `bin\Release\Web` hoặc `Web\`, lấy cái mới hơn) sang bản thử; nếu bản thử đang chạy thì tự bật lại |
| `MayChuThu.ps1 LamMoiDuLieu` | Khôi phục lại `MES_THU` từ bản sao lưu mới nhất và tạo lại tài khoản thử |
| `MayChuThu.ps1 TrangThai` | Cho biết DB, tài khoản, tiến trình và địa chỉ thử đang ở trạng thái nào |
| `MayChuThu.ps1 Tat` | Tắt bản thử (chỉ tắt đúng `bin\ThuWeb\MesWeb.exe`) |
| `node KiemTra.mjs [--trang=…] [--co=…] [--anh] [--giu]` | Mở Edge chạy ẩn, đăng nhập tài khoản thử, chạy `CongCu\KiemTraGiaoDien.js`; `--anh` chụp ảnh vào `bin\ThuData\AnhKiemTra\<thời điểm>\` |

Các lệnh PowerShell chạy bằng: `powershell -ExecutionPolicy Bypass -File CongCu\MayChuThu\MayChuThu.ps1 <Lệnh>`.

## Kết quả

- In trên màn hình theo từng cỡ: `OK – không lỗi` hoặc `✗ <trang>/<thẻ>: <lỗi>`.
- File đầy đủ: `bin\ThuData\KetQuaKiemTra.json`.
- Loại lỗi được bắt: thanh cuộn ngang bị khuất, nội dung tràn dọc, nút/ô tràn khỏi màn hình, chữ nút bị cắt, cả trang tràn ngang, lỗi JavaScript và thông báo lỗi đỏ khi mở trang hoặc bấm từng thẻ.

## Quy trình bắt buộc (từ 30/11/2026)

Sửa bất kỳ chỗ nào → `ChayKiemTra.bat` (kiểm tra cả các trang liên quan bằng `--trang`, xem ảnh với `--anh` khi đổi bố cục) → bấm thử bằng tay đúng luồng vừa sửa trên `http://localhost:8099` → hết lỗi mới đóng gói, cài và commit.

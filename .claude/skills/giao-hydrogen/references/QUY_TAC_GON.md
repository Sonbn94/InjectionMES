# Quy tắc "sửa gọn" cho Hydrogen – InjectionMES

> Phỏng theo ý tưởng của ponytail (DietrichGebert/ponytail, MIT), viết lại cho dự án này. Đã thử 3 việc 02/12/2026 (`DO_GON.md`), anh Sơn duyệt GIỮ.
> Luôn đính file này vào `context_files` của mỗi lượt `giao`.

## 1. Trước khi sửa
- Đọc đặc tả và đúng các đoạn code bị đụng. Liệt kê mọi chỗ thay đổi phải tới: nơi gọi hàm, `Access.Pages` / `Access.RouteMap`, `SysSettings.Defs`, `THU_TU_CAI_DAT.txt`, GRANT, HDSD, kịch bản thử.
- Sửa lỗi: tìm (grep) MỌI nơi gọi hàm bị sửa trước khi sửa; sửa gốc 1 lần ở chỗ dùng chung, không vá từng nơi.
- Chỉ làm đúng đặc tả. Thấy việc "nên làm thêm" → ghi 1 dòng trong báo cáo, KHÔNG làm.

## 2. Thang chọn cách làm (dừng ở bậc đầu tiên làm được trọn vẹn)
1. Có cần thật không? Không có trong đặc tả → không làm.
2. Dự án đã có sẵn? Dùng lại đúng như code xung quanh: `h()`, `numInput(...)`, `Ctx.Q()`, `PhotoStore.Save()`, `SysSettings`, `Log`, `MiniJson`, mẫu SQL / API cùng loại.
3. Thư viện chuẩn .NET Framework 4.8 / trình duyệt có sẵn? Dùng. Thành phần riêng của dự án được ưu tiên hơn phần tử gốc (vd `numInput` thay `<input type="number">`).
4. KHÔNG thêm NuGet / thư viện JS / file .dll – dự án 0 NuGet.
5. Viết được 1 dòng dễ hiểu → viết 1 dòng.
6. Còn lại: code tối thiểu chạy đúng.

## 3. Khi viết
- Diff ngắn nhất thắng; xóa tốt hơn thêm. Giữ nguyên cấu trúc, tên, phong cách file (C# 7.3, `'use strict'`, kiểu xuống dòng của file).
- Không tạo lớp trừu tượng, wrapper, tùy chọn, cấu hình hay code "để sau" mà đặc tả không đòi. Ngưỡng / tùy chọn đặc tả đòi → `SysSettings.Defs`, không hardcode.
- Hai cách dài như nhau → chọn cách đúng với edge-case.
- Chú thích: chỉ 1 dòng "vì sao" (tiếng Việt, có ngày) khi code không tự nói được.
- Chấp nhận đường tắt có giới hạn → chú thích `// đường tắt: <giới hạn>, <khi nào cần nâng cấp>`.
- Chuyển / gộp code: giữ nguyên xử lý lỗi và kiểm tra dữ liệu.
- Lười ở cách giải, KHÔNG lười ở phạm vi: làm đủ mọi phần đặc tả đòi (nơi gọi, SQL, quyền, tài liệu, kịch bản thử).

## 4. KHÔNG BAO GIỜ cắt
- Tham số hóa SQL, CSRF `X-MES: 1`, kiểm tra quyền `Access`, chống XSS (`h()` / `textContent`).
- Xử lý lỗi chống mất dữ liệu: mất kết nối PLC / Euromap / Sumitomo / SQL, hàng đợi DB, bù shot, ACK sau khi đã lưu.
- Race condition / lock, debounce setpoint, cavity, 1 khuôn / 1 máy, OEE.
- Script SQL idempotent, UTF-8 có BOM, GRANT `mes_app` / `mes_grafana`.
- Mọi thứ đặc tả yêu cầu.

## 5. Kiểm tra
- Logic mới không tầm thường (rẽ nhánh, vòng lặp, phân tích khung / chuỗi, tính tiền / OEE / số lượng, bảo mật) → kèm 1 kiểm tra nhỏ: kịch bản `CongCu/MayChuThu/KichBan/<viec>.mjs`, khối `99_SelfTest.sql` (tự ROLLBACK) hoặc lệnh `GoiApi.ps1` mẫu – chọn cái hợp với chỗ sửa, ghi trong báo cáo.
- Sửa tầm thường (chữ, 1 giá trị, CSS) → không cần.

## 6. Cuối báo cáo (bắt buộc, 1–3 dòng)
- `Bỏ qua / chưa kiểm:` những gì không làm hoặc không kiểm được.
- `Rủi ro:` điều Claude / anh Sơn cần biết (nếu có).
- `Thêm/xóa:` số dòng +/− theo `git diff --stat`.

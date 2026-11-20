# TIẾP TỤC – bàn giao để làm tiếp từ bất kỳ lúc nào (cập nhật 19/11/2026, đã cài hết đến gói 19k; gói cũ đã gom vào LuuTru\GoiCapNhat_2026-11)

> Quy tắc: cập nhật file này sau mỗi lần sửa phần mềm. Nếu file dài quá ~200 dòng → tạo `TIEP_TUC_2.md`, chép mục "Trạng thái hiện tại" + "Việc còn mở" sang, ở đây chỉ để lại 1 dòng tóm tắt + đường dẫn.
> Lịch sử chi tiết: `LICH_SU_CAP_NHAT.md` (thư mục này, mục a…z) và `..\LICH_SU_CAP_NHAT.md` (thư mục gốc). Tổng quan dự án: `..\CLAUDE.md`, `README.md`.

## 1. Người dùng & môi trường
- anh Sơn (KB Tech), trả lời tiếng Việt, ngắn gọn. Thích: tự commit + **tự push** lên GitHub sau mỗi lần sửa.
- Repo: `E:\DATA DQS\Inno\Fanuc Robotshot\InjectionMES` = clone của server `C:\InjectionMES`; remote `https://github.com/Sonbn94/InjectionMES`, nhánh `master`.
- Máy trạm: MSBuild `D:\DQS_DuLieu\VisualStudio\MSBuild\Current\Bin\MSBuild.exe` (build `src\InjectionCollector\InjectionCollector.csproj` `-p:Configuration=Release -p:Platform=x86` → `bin\Release\Collector\`); SQL `.\TEW_SQLEXPRESS` chỉ để thử script trên **tempdb**; FOCAS đọc được máy .11 (D32) và .35 (lúc được lúc EW_SOCKET).
- Server: SQL `.\SQLEXPRESS01`, DB `MES`; dịch vụ InjectionCollector + MesWeb (cổng 8080).
- **Từ 18/11/2026 tối: Claude chạy thẳng trên SERVER (`C:\InjectionMES`, máy INJ-MES-SERVER)** – sửa code ở đây rồi tự commit + push. Git dùng tên repo-local "InjectionMES Server". MSBuild server: `C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe`. sqlcmd: dùng PowerShell `sqlcmd -S "localhost\SQLEXPRESS01" -E -d MES`. Vẫn đóng gói `CapNhat\` như mục 2 rồi chạy `CAP_NHAT.bat` (Run as administrator) để cài – không chép đè `Web\`/`Collector\` khi dịch vụ đang chạy.

## 2. Cách cập nhật server (đã chốt)
1. Sửa `src\…` → build nếu đổi C#.
2. Tạo gói `CapNhat\<yyyy-mm-dd><chữ>_<tên>\` gồm `LyDo.txt`, tùy chọn `Database\*.sql`, `Web\wwwroot\…`, `Collector\InjectionCollector.exe`, `KiemTra.sql`.
3. **Bắt buộc**: chép cùng file vào `Web\` / `Collector\` của repo (bản đang chạy, git theo dõi) và thay `app.js` trong các gói chưa cài khác (để gói nào cài sau cùng cũng không trả web về bản cũ).
4. Ghi `LICH_SU_CAP_NHAT.md` (2 nơi) + file này → commit → push.
5. Anh Sơn trên server: chuột phải `CAP_NHAT.bat` → Run as administrator (chạy `Scripts\CapNhatTatCa.ps1`: kéo GitHub an toàn, cài mọi gói chưa có `DA_CAI.txt`, gói mới nhất trước). Sau đó Ctrl+F5 trên web.
- KHÔNG bảo anh `git stash` / `git reset --hard` cả thư mục trên server (18/11 đã làm mất app.js).
- Mỗi script SQL: chạy lại nhiều lần không đổi gì; thay cả tag bằng `JSON_QUERY(literal)`; không dùng subquery trong PRINT / INSERT…VALUES.
- Lỗi heredoc của Bash tool: `\\` trong heredoc bị rút thành `\` → script Python có đường dẫn Windows nên viết bằng Write tool rồi chạy `python -I file.py`.

## 3. Trạng thái hiện tại
- Commit mới nhất: xem `git log -1` (gói n – sắp xếp cột, phân quyền & bật/tắt chức năng, bộ lọc tra cứu).
- **Mọi gói đã cài trên server** (đến n, 18/11 16:50, THÀNH CÔNG; không còn gói chờ).
- Kiểm tra trên server 18/11 19:08 (Claude): 2 dịch vụ Running, collector không lỗi, hàng đợi DB 0; web 200, `/api/access` 401 khi chưa đăng nhập (đúng); `Web\wwwroot\app.js` khớp `src`; bảng `dbo.WebSetting` có, chưa lưu cấu hình (đang dùng mặc định).
  Dữ liệu ParamCurrent: áp suất số nguyên (A-01 D32 InjPressAlarm 2548), lực kẹp Ton (50/140/200/140/180), lực đẩy 10 %, InjDelay A-01 = 0.1 s, A-02…05 = 0.01 s. A-06 (.16) EW_SOCKET từ 17:01.
- Trên server: sqlcmd phải dùng PowerShell `sqlcmd -S "localhost\SQLEXPRESS01" -E -d MES` (từ Bash bị lỗi kết nối).
- ConfigJson mẫu: 105 tag, `ScrewDiameter`/`PressRefDiameter` (máy .11 = D32 → áp ×1.265625).
- Quy đổi đã xác nhận: áp kgf/cm² = (raw − 3355392)/2576.61 × (36/D)², làm tròn số nguyên; lực đẩy % = 100 − raw×100/65536 (`UWord`, Round 0); T66 dừng trước phun ×0.0001 s (raw 1000 = 0,1 s); lực kẹp D1218 ×0.1 Ton; D284 lỗi áp phun = áp suất (có bù).
- Web: trang Tra cứu hiện tên tiếng Việt (`PLABELS` trong app.js – thêm tag mới thì thêm nhãn ở đây), tìm không dấu; trang Thay khuôn có ô Tìm khuôn.
- Phân quyền: `src\MesWeb\Access.cs` (danh sách chức năng `Pages` + `RouteMap` API → chức năng); cấu hình ở `dbo.WebSetting` dòng `Access`; web `canView/canEdit`, trang Quản trị → Phân quyền & tính năng. Thêm trang mới: thêm vào `PAGES` (app.js) + `Access.Pages` + `RouteMap` nếu có API riêng.
- Bảng: `grid()` trong app.js tự sắp xếp khi bấm tiêu đề cột (`sort: false` để tắt, `sortBy` để sắp theo giá trị khác).
- Thử giao diện không cần server: máy chủ giả node (đã dùng 18/11, không lưu trong repo) – phục vụ `src\MesWeb\wwwroot` + trả JSON mẫu cho `/api/*`.
- App `src\FanucMatcher` (đối chiếu địa chỉ FOCAS, `DiaChi.csv`) – dùng khi thêm địa chỉ mới.

## 4. Việc còn mở
- Gia tốc user D296 (mm/s²): hệ số 1 chưa so với màn hình máy.
- D1155: chưa rõ ý nghĩa – giữ trong FanucMatcher để dò.
- T66: DB đã có A-01 = 0.1 s, A-02…05 = 0.01 s → anh Sơn so với màn hình máy A-02…05 (nếu máy hiện 0.01 là đúng).
- Anh Sơn kiểm tra trên web (cần đăng nhập, Ctrl+F5): tra cứu tiếng Việt + bộ lọc, tìm khuôn, sắp xếp cột, Phân quyền: lưu được và vai trò thấp bị ẩn/chặn đúng; InjDelay hiện 0.10 (không phải 0.10000000000000001).
- A-06 (192.168.10.16) mất kết nối FOCAS từ 17:01 18/11 – kiểm tra máy/mạng.
- **Hướng mở rộng**: `KE_HOACH_MO_RONG.md` (danh sách tính năng, đánh dấu tiến độ).
- **Shot khuôn bằng ảnh bộ đếm**: đã code (SQL 20 + `src\MesWeb\MoldShot.cs` + app.js), gói `2026-11-18o_shot_khuon` **đã cài 18/11 20:08**. Cần: thử chụp bộ đếm thật bằng điện thoại ở Thay khuôn, mở THEO DÕI → Shot khuôn; khai báo khuôn không có bộ đếm / chu kỳ bảo dưỡng riêng ở Danh mục → Khuôn. Ảnh ở `E:\MES_AnhBoDem` (chưa nằm trong sao lưu khác ổ). Bước sau: OCR đọc số từ ảnh – phương án `PHUONG_AN_OCR_BO_DEM.md`; **bản 2 (19/11)**: bộ đếm là ShotLine Mold Sensor 2nd Gen (LCD 7 đoạn + QR serial), Windows OCR không đọc được → bộ đọc 7 đoạn riêng định vị bằng QR bộ đếm, Claude Haiku dự phòng tùy chọn; đề xuất làm trước bước 1 "chụp chuẩn + gán serial bộ đếm" – anh chốt **ĐỂ SAU** (19/11), câu hỏi mục 7 còn mở. 3 dòng MoldCounter 18/11 của admin là nhập thử (số không khớp ảnh).
- **Quét QR khuôn / máy + camera có khung ngắm**: gói `2026-11-18p_qr_khuon_may` **đã cài**; gói `2026-11-18q_nap_ma_tai_san` **đã cài** (SQL 22: mã QR khuôn = số Asset, gán 184 khuôn; còn F971-REAR MAIN BTM#2 và EF-BX620 2ND-POGO LOWER#1 chưa có số). Gói p gồm SQL 21 `Mold.AssetCode` + `MoldCounter.QrVerified`, `src\MesWeb\Qr.cs`, app.js, `wwwroot\jsQR.js`). Khung camera chỉ có khi mở web bằng **https://<server>:8443** (app đã cài); mở bằng HTTP thì dùng app camera của điện thoại, QR đọc từ ảnh. Khuôn không có tem QR / không có bộ đếm: QR không bắt buộc ở đâu cả; quét tem chưa gán thì web hỏi gán cho khuôn đang chọn (Tổ trưởng trở lên). Tem máy phải chứa đúng mã máy (A-01…). Sau khi cài: thử quét tem thật bằng điện thoại Android + iPhone.
- **Ô tìm kiếm tìm mọi thông tin** (khuôn: model, item, số #, khách hàng, mã tài sản; nhiều từ, không dấu): gói `2026-11-19c_tim_kiem_moi_thong_tin` **đã cài 19/11 07:56** (MesWeb.exe + app.js). Thêm ô tìm mới thì dùng `words()`/`hasWords()`/`moldText()` (app.js) và `Sql.Words()` (máy chủ). Danh mục có ô tìm mọi cột.
- **Tem QR khuôn có đuôi "01"** (tài sản J4321 → QR J432101): `Qr.cs FindMold` khớp nguyên mã trước, rồi thử bỏ "01"; nút hộp thoại xuống dòng trên điện thoại. Gói `2026-11-19d_qr_duoi_01` **đã cài**. Lưu ý: CapNhatTatCa cài gói mới nhất TRƯỚC rồi gói cũ → có nhiều gói chờ thì chép file mới nhất vào mọi gói đang chờ.
- **Cài máy chủ mới / tổng hợp (19/11)**: `CAI_DAT_MAY_CHU_MOI.bat` (`Scripts\CaiDatMayChuMoi.ps1`), `HUONG_DAN_CAI_DAT.md`, `TINH_NANG.md`, `Database\THU_TU_CAI_DAT.txt` – **thêm script SQL mới thì thêm dòng vào THU_TU_CAI_DAT.txt** và cập nhật TINH_NANG.md. Gói đã cài 17–19/11 ở `LuuTru\GoiCapNhat_2026-11\`; công cụ sự cố 18/11 ở `CongCu\LuuTru\`, `Scripts\LuuTru\`.
- **Shot khuôn vào NHẬP LIỆU + 2 tab**: gói **`2026-11-19k_shot_khuon_nhap_lieu` đã cài** (chỉ app.js).
- **Quét QR nhanh + QR ở mọi ô tìm khuôn/máy + Hoạt động máy**: gói **`2026-11-19j_quet_qr_nhanh` đã cài** (cần MesWeb.exe mới). Ô Máy mới thì dùng `mfield(select)`, ô tìm khuôn dùng `qrFindBtn`.
- **Tem QR khuôn**: gói **`2026-11-19i_tem_qr_khuon` đã cài** (Danh mục → Khuôn: Excel kèm tem + In tem QR; `QRSPEC`). File sẵn `TemQR\TemQR_Khuon_20261119.xlsx/.pdf`.
- **Tách Nhập liệu / Lịch sử + QR máy ở Lý do dừng**: gói **`2026-11-19h_tach_nhap_lieu_lich_su` đã cài**. Trang nhập liệu mới thì dùng `entryTabs` + `listPage({lazy:true})`; chọn máy bằng QR dùng `machineQrBtn`.
- **iPhone không thấy khung quét QR**: gói **`2026-11-19g_khung_quet_ios` đã cài 19/11 11:07** (CSS khung ngắm cho Safari; trang HTTP trên iPhone chỉ có app camera, không khung → dùng HTTPS :8443).
- **Ô nhập số + tối giản nhập liệu**: gói **`2026-11-19f_o_nhap_so_toi_gian` đã cài 19/11 11:01**. Ô số dùng `numInput('count'|'int'|'num')` (bàn phím số, lọc ký tự); trường dialog kiểu `count/int/num`. Thêm ô số mới thì dùng `numInput`, KHÔNG dùng `type=number`.
- **Dữ liệu huấn luyện đọc số bộ đếm + tem QR máy đúc**: gói `2026-11-19e_du_lieu_ocr_tem_qr_may` **đã cài 19/11 09:15** (SQL 23 đã lỡ chạy lên MES thật lúc thử – vô hại). Sau khi chụp, web tìm tem QR bộ đếm (CSC…), cắt vùng số → lưu `_so.jpg` + serial/lóa/nét (giữ mãi); bộ đếm cơ: nút "Khoanh vùng số". Xuất bộ dữ liệu: `CongCu\XUAT_DU_LIEU_OCR.bat` → `E:\MES_DuLieuOCR`. Có ít nhất 4 loại bộ đếm: ShotLine Mold Sensor, Samsung Digital Shot Counter (LCD + QR), PRACTICABLE, PROGRESSIVE (cơ, không QR). Danh mục → Máy: Excel có cột/ảnh tem QR, nút In tem QR (bộ tạo QR `QRGEN` trong app.js). **Khi thử SQL trên MES_THU: bỏ dòng `USE MES;` trước khi chạy.**
- **Danh mục chọn nhiều dòng (kiểu Ecount) + giữ vị trí cuộn**: gói `2026-11-19a_danh_muc_chon_nhieu` đã cài; gói `2026-11-19b_sua_thanh_cuon` **đã cài 19/11 07:56** (sửa thanh cuộn ngang tụt xuống cuối trang – mọi khung flex chứa bảng phải có `min-height:0`). Sau mỗi lần sửa giao diện: chạy `CongCu\KiemTraGiaoDien.js` trên bản thử ở 5 cỡ màn hình (chỉ app.js/app.css). `grid()` có `preselect`/`onSelect`/`clearSel()` – dùng lại được cho bảng khác.
- Thử nghiệm trên server: khôi phục bản sao lưu `E:\MES_Backup\*.bak` thành DB `MES_THU` + chạy `MesWeb.exe /console` bản sao ở `bin\ThuWeb` (config trỏ MES_THU, cổng 8099; chạy nền bằng `tail -f /dev/null | ./MesWeb.exe /console`); xóa DB + thư mục khi xong. Server không có python/node.
- **Đánh giá 19/11 + đưa MatKhau.txt ra khỏi git**: xong cả 2 đợt (mục m LICH_SU; anh tự xóa file trên GitHub `4bab38c`). `CapNhatTatCa.ps1` giữ file trong `$KeepLocal`; mẫu `MatKhau.mau.txt`; `.gitignore`. Bản sao: `E:\MES_Backup\MatKhau\`. **Còn**: đổi 3 mật khẩu (`doi_mat_khau.bat`, bản cũ còn trong lịch sử git). Việc mở khác từ đánh giá: server chỉ có **1 SSD** (C: và E: cùng ổ) → sao lưu DB + ảnh chưa ra ngoài ổ (cần NAS/USB); ShiftBreak trống (anh tự nhập giờ nghỉ); Sản phẩm lỗi tắt (anh giữ tắt → OEE Q = 100%); 3 tài khoản kỹ sư chưa đăng nhập; mọi thay khuôn/shot khuôn mới do admin nhập thử.
- **Lý do dừng gộp** (19/11 tối): gói `2026-11-19q_ly_do_dung_gop` đã cài 19/11 23:06 (MesWeb.exe + app.js/css, không đổi DB). Logic: `PHUONG_AN_LY_DO_DUNG.md`. Anh Sơn chốt 19/11: báo tin = **thông báo đẩy trên app MES** có trang cài đặt cho Quản trị (`PHUONG_AN_THONG_BAO.md`) – **đợt 1 xong: gói `2026-11-19r_thong_bao_day`, công tắc push TẮT; 20/11 anh Sơn điền Liên hệ, bật trên điện thoại, Gửi thử, rồi bật công tắc (mục 0 của file)**; TV / báo cáo dùng Grafana; nối thêm máy sau ~2 tuần khi có dây mạng; báo lệch điều kiện đúc – **làm sau**, ý kiến đã lưu ở KE_HOACH_MO_RONG.md.
- **Hộp thoại điện thoại bị thẻ đè**: gói `2026-11-19o_sua_hop_thoai_dien_thoai` đã cài (chỉ app.css). Bảng trong hộp thoại: điện thoại không giới hạn cao (thẻ không cuộn riêng). Tiếp gói `2026-11-19p_hop_thoai_nut_co_dinh`: mọi hộp thoại nổi – tiêu đề + nút cố định, chỉ `.body` cuộn; thông tin khuôn ở lịch sử Shot khuôn đứng yên dưới tiêu đề.
- **Tài khoản kỹ thuật (19/11)**: 13 người – 10 tạo mới + tuynh/dai/trung có sẵn (mục n LICH_SU), tên dạng `<tên>.inj` (trùng tên Phương: `phuongnv` / `phuongnt`), bắt đổi mật khẩu lần đầu.
- **Hướng dẫn bằng hình cho kỹ thuật viên (20/11)**: `HuongDan\HUONG_DAN_KY_THUAT_VIEN.html` (1 file, ảnh nhúng sẵn – gửi Zalo / in). Nguồn: `HuongDan\KyThuatVien\HuongDan.html` + `anh\*.jpg`; sửa xong chạy `TaoFileGuiDi.ps1`. Ảnh chụp từ bản thử (MES_THU + gói 19r) bằng Chrome headless điều khiển qua CDP từ PowerShell, cỡ điện thoại 390×844; đã xóa MES_THU / bin\ThuWeb sau khi chụp. Nội dung có phần Thông báo (gói 19r) – nếu đổi giao diện các trang nhập liệu thì chụp lại ảnh tương ứng. **Có trong app**: gói `2026-11-20a_huong_dan_trong_app` **chờ cài** (Menu → Hướng dẫn sử dụng + link ở màn đăng nhập; `wwwroot\huongdan.html` hiện bằng Shadow DOM vì server cấm iframe). Sửa hướng dẫn → chạy `TaoFileGuiDi.ps1` (tự chép huongdan.html vào src + Web) → đóng gói huongdan.html.
- Sumitomo / Niigata (GĐ2): xem `..\CLAUDE.md` mục Việc tiếp theo.

## 5. Thêm 1 tag mới (quy trình)
1. Dò địa chỉ bằng FanucMatcher (`DiaChi.csv`), xác nhận kiểu/hệ số với màn hình máy.
2. Thêm tag vào mẫu `Database\03_SeedData.sql`, `06_Update_FanucConfig.sql`, `14_TrucVit_DiaChiMoi.sql` (danh sách `@new`) + script mới `Database\NN_….sql` thêm tag cho máy đang chạy.
3. Thêm nhãn tiếng Việt vào `PLABELS` (app.js) và ô trên màn hình FANUC nếu cần.
4. Đóng gói như mục 2.

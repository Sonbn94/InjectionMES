# TIẾP TỤC – bàn giao để làm tiếp từ bất kỳ lúc nào (cập nhật 15/12/2026, đến gói 2026-12-15b đã cài)

> Quy tắc: chỉ ghi **trạng thái hiện tại, quy tắc còn hiệu lực và việc còn mở**. Chi tiết từng gói nằm ở `LICH_SU_CAP_NHAT.md` – không chép nhật ký gói vào đây. Việc xong thì xóa khỏi mục 5; quy tắc bị thay thì sửa dòng cũ, không chồng thêm.
> Quy trình & luật dùng chung 2 AI: `..\AGENTS.md` (`..\CLAUDE.md`, `..\GEMINI.md`) + `.claude\skills\` (Antigravity nạp qua `.agents\skills.json`, công cụ tìm hàm `CongCu\TimHam.ps1`). Kiến trúc / quy ước / edge-case: `.claude\skills\injection-mes\`. Tính năng: `TINH_NANG.md`. Hướng mở rộng: `KeHoach\KE_HOACH_MO_RONG.md`.

## 1. Người dùng & môi trường
- anh Sơn (KB Tech), trả lời tiếng Việt, ngắn gọn. Thích tự commit + **tự push** lên GitHub sau mỗi lần sửa đã kiểm tra.
- Claude chạy thẳng trên SERVER `C:\InjectionMES` (máy INJ-MES-SERVER) từ 18/11/2026; remote `https://github.com/Sonbn94/InjectionMES`, nhánh `master`, git user repo-local "InjectionMES Server".
- MSBuild: `C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe` (hoặc `Scripts\build.bat`). sqlcmd chạy từ PowerShell: `sqlcmd -S "localhost\SQLEXPRESS01" -E -d MES` (từ Bash lỗi kết nối).
- Dịch vụ: `MesCollector` (tên cũ `InjectionCollector`), `MesWeb` (HTTP 8080, HTTPS 8443 cho camera / app, có `/api/health`), `Grafana`, `MSSQL$SQLEXPRESS01`. Tác vụ: `InjectionMES_AgentWorker`, `InjectionMES_AgentDreaming`, `InjectionMES Backup`.
- Máy chủ thử: DB `MES_THU` (đặt tại `D:\MES_THU_Data\`) + `bin\ThuWeb` cổng 8099 (`CongCu\MayChuThu\`, xem `README.md` trong đó; 62 test API + 4 test bảo mật trong `KiemTraApi.mjs`). Khi chạy SQL thử trên MES_THU: bỏ dòng `USE MES;`.
- Ổ đĩa (14/12): C: còn ~27,6 GB trống (DB `MES` chỉ ~1,36 GB ở đây), D: ~1,86 TB trống (sao lưu `D:\MES_Backup`, ảnh `D:\MES_Anh`, `D:\MES_THU_Data`); DB đã sao lưu cloud định kỳ (ảnh chưa cần sao lưu ngoài).

## 2. Cách cập nhật server (đã chốt)
1. Sửa `src\…` → build nếu đổi C#.
2. Gói `CapNhat\<yyyy-mm-dd><chữ>_<tên>\`: `LyDo.txt`, tùy chọn `Database\*.sql`, `Web\wwwroot\…`, `Collector\InjectionCollector.exe`, `KiemTra.sql` – dùng `CongCu\DongGoi.ps1` (tự chọn chữ gói; `-Cai` cài luôn) hoặc `CongCu\ChuTrinh.ps1`.
3. `CapNhatTatCa.ps1` cài mọi gói chưa có `DA_CAI.txt`, **gói mới nhất trước** → có nhiều gói chờ thì chép file mới nhất vào mọi gói đang chờ.
4. Ghi `LICH_SU_CAP_NHAT.md` → commit → push. Không chép đè `Web\` / `Collector\` khi dịch vụ đang chạy.
5. Cần quyền Administrator (`CAP_NHAT.bat` → Run as administrator). Sau đó Ctrl+F5 trên web.
- Script SQL: chạy lại nhiều lần không đổi gì; thay cả tag bằng `JSON_QUERY(literal)`; không subquery trong PRINT / INSERT…VALUES; thêm script mới → thêm dòng `Database\THU_TU_CAI_DAT.txt` + cập nhật `TINH_NANG.md`.
- Heredoc của Bash rút `\\` thành `\` → script có đường dẫn Windows viết bằng Write tool.
- Gói tháng 11 đã gom vào `LuuTru\GoiCapNhat_2026-11\`.

## 3. Trạng thái hiện tại (15/12/2026)
- **Gói 2026-12-16i** (16/12, Collector + Web + SQL 119, đã cài 14:43): FANUC đọc alarm đủ 3 path + lịch sử lỗi màn hình `[HMI]` qua MOLD 24i. Còn phải xem: alarm thật đầu tiên ở path 2 / 3; A-22 mất pha lặp lại (14:02, 14:04, 14:25), chờ bảo trì điện đo QF1 / QF2 / KM2.
- **Gói 2026-12-15o** (15/12, chỉ Web, đã cài 22:14): Shot khuôn nhập số khi xác nhận dòng chưa có số. Còn 6 dòng cũ trên MES có ảnh mà chưa có số (MoldCounter Id 455, 547, 549, 555, 603, 668) – Quản trị dùng nút "Nhập số" trong lịch sử khuôn để bổ sung.
- **Gói 2026-12-15n** (15/12, SQL 115 + Web, **đã cài 21:58**): Shot khuôn – gắn cố định serial QR bộ đếm (`CSC…`) với khuôn (`Mold.CounterSerial`, `MoldCounter.SerialMismatch`), tự gắn ở lần chụp đầu có tem QR, lệch thì cảnh báo vẫn ghi; chỉ Quản trị Gắn/Đổi/Gỡ (`POST /api/moldshot/{mold}/counterserial`). Chưa nạp serial ngược từ dữ liệu cũ (nhiễu) – sẽ tự gắn dần khi chụp.
- **Gói 2026-12-15l** (15/12, chỉ Web, đã cài): Shot khuôn – xác nhận dòng về 0 với lý do *Lần đọc trước ghi nhầm* không cần số đục (lần đọc sai trước đó → `CounterValue = NULL`, giữ số cũ trong ghi chú); Quản trị *Sửa số* lần đọc (`POST /api/moldshot/reading/{id}/value`).
- **Gói 2026-12-15b** (15/12, SQL 109 + Web, **đã cài 15/12 09:18**; nạp số đục #8 và #3, Quản trị còn phải bấm Xác nhận dòng bộ đếm về 0 của #8): Số đục khuôn (`dbo.MoldStamp`, API `/api/moldstamp` & `/api/moldstamp/ocr`, bắt buộc số đục khi Quản trị xác nhận bộ đếm về 0, nút "Số đục" trong hộp Shot khuôn, cảnh báo báo cáo shot khách hàng, `LOGIC_TINH_TOAN…` mục 7.1). Đã kiểm `MES_THU` đạt API + giao diện `1366` (trừ hộp xác nhận reset chưa bấm thử ở `375`).
- **Gói 2026-12-15a** (15/12, chỉ Web, đã cài): Hoạt động máy – QR + máy + giờ 1 hàng trên điện thoại, bỏ nút SP lỗi, thêm Lịch sử thay khuôn (`#molds?machine=<id>&hist=1`), icon QR mới trong hướng dẫn.
- **Gói tháng 12**: đã cài đến gói `2026-12-14t` (14/12, commit 5729a20, SQL 108: OEE ca bỏ máy không chạy + không shot + không KHSX → `PlannedSec = 0, OEE = NULL`; công tắc `oeeSkipNoPlan` mặc định bật; đã tính lại OEE 16/11–11/12: dòng OEE = 0 giảm 143 → 76, 724 dòng NULL) sau gói `2026-12-14p` (SQL 107 Agent KHSX & khuôn). Gói `2026-12-12c/d` đã đánh dấu bỏ qua. Đã hoàn tất refactor tách module `app.js` (còn 222 KB + `wwwroot\js\*.js`), tách `partial class` (100% file C# < 1.000 dòng), đổi tên dịch vụ sang `MesCollector`, thêm `/api/health`, mở rộng `KiemTraApi.mjs` (62 API + 4 bảo mật), tự động ghép mã hàng KHSX vào máy đang lắp khuôn và dừng nối lý do hết ca khi có KHSX (SQL 101).
- **Database** `.\SQLEXPRESS01` / `MES` (RCSI ON, ~1,36 GB): script `01_Schema.sql` → `108` đang chạy thật (`109_SoDucKhuon.sql` đã cài 15/12) + `99_SelfTest.sql`.
- **Máy ép** (37 máy `Enabled = 1`): FANUC `Focas` 22, Sumitomo `SumitomoIII` 8, Moxa `ModbusIO` mẫu `MOXA-E2210` 7 (`A-15`..`A-18`, `B-12`..`B-14`; 07/12 mới A-16/A-17 online).
- **Lộ trình cải tiến kỹ thuật**: theo dõi tại [LoTrinh/TIEN_DO_LO_TRINH.md](LoTrinh/TIEN_DO_LO_TRINH.md) (đã hoàn tất **8/9 hạng mục** LT-00..LT-08; bộ Unit Test C# chạy bằng `Scripts\chay_unit_test.bat`; chỉ còn LT-02 chờ lịch đổi 3 mật khẩu cũ).

## 4. Quy tắc & mẹo code còn hiệu lực
- **Tùy chọn để Quản trị cài trên giao diện** (anh Sơn 26/11): thêm 1 dòng `SysSettings.Defs` (`src\InjectionCollector\Core\SysSettings.cs`, dùng chung MesWeb + Collector), đọc bằng `SysSettings.Num/Int/Bool/Text("khoá")`; trình duyệt cần `Ui = true` + `sysv('khoá')`. Danh sách (lý do, loại…) = bảng danh mục (`Tables` trong Api.cs + `TABLES` ở pageCatalog).
- **Đổi tính năng / giao diện → sửa luôn hướng dẫn** (anh Sơn 21/11): `huongdan.html` (+ `HuongDan\KyThuatVien\`, `TaoFileGuiDi.ps1`, PDF qua `CongCu\InPdfHuongDan.ps1`, ảnh qua `CongCu\ChupAnhHuongDan.ps1`) và `TINH_NANG.md`; không thêm chữ giải thích trên giao diện.
- Phân quyền: `src\MesWeb\Access.cs` (`Pages` + `RouteMap`), cấu hình `dbo.WebSetting` dòng `Access`; web `canView/canEdit/canCreate`. Thêm trang: `PAGES` (app.js) + `Access.Pages` + `RouteMap`.
- Hàm app.js dùng lại: `grid()` (sắp xếp cột, `sort:false`, `sortBy`, `preselect`/`onSelect`/`clearSel()`); `numInput('count'|'int'|'num')`; `entryTabs` + `listPage({lazy:true})` cho trang nhập liệu; `mfield(select)` ô máy, `qrFindBtn` ô tìm khuôn, `machineQrBtn` chọn máy bằng QR; `words()`/`hasWords()`/`moldText()` + `Sql.Words()` cho ô tìm không dấu; `tiIcon(tên)` icon Tabler (`Scripts\TaoIconTabler.py`); hộp thoại có mật khẩu đặt `autocomplete` + `form: true`. Link chọn sẵn máy: `#molds|#downtime|#rejects|#moldshot?machine=<id>`.
- Tên thông số tiếng Việt: Danh mục → Tên / Nhóm thông số (bảng `ParamLabel` / `ParamGroup`); `PLABELS` trong app.js chỉ là dự phòng.
- Camera / khung quét QR chỉ có khi mở **https://<server>:8443**; HTTP thì dùng app camera của điện thoại.
- Quy đổi FANUC đã xác nhận: áp kgf/cm² = (raw − 3355392)/2576.61 × (36/D)², làm tròn; lực đẩy % = 100 − raw×100/65536 (`UWord`); T66 ×0.0001 s; lực kẹp D1218 ×0.1 Ton; D284 lỗi áp phun = áp suất (có bù). Máy .11 = D32 → áp ×1.265625.
- Code tham khảo: `ShotReport.cs` (báo cáo shot 3 khách Samkwang / Seowon / UIL), `Xlsx.cs` (sửa .xlsx có sẵn), `CommMonitor.cs` (giám sát truyền thông), `src\FanucMatcher` (dò địa chỉ FOCAS, `DiaChi.csv`), `CongCu\XUAT_DU_LIEU_OCR.bat` (xuất ảnh bộ đếm → `<ổ lưu trữ>:\MES_DuLieuOCR`).

## 5. Việc còn mở
- **Check sheet thiết bị (gói 2026-12-16d, SQL 117)**: đã cài; `CS_TB_MAY`, `CS_TB_KHI`, `CS_TB_NUOC` đã bật 16/12, mẫu tuần `CS_TB_TUAN` đang TẮT; gói 16g chỉ bắt buộc máy đang chạy – kiểm lại lúc đầu ca, B-11 / B-14 không có shot 30 ngày; gói 16f thêm Quản trị tự duyệt + Xóa phiếu. Thông báo `CHECK_NG`, `CHECK_LATE` đang tắt trong cài đặt. Chờ anh Sơn gán Bộ phận Thiết bị cho tài khoản (Tổ trưởng trở lên) rồi bật mẫu; chưa thử QR / camera / thông báo đẩy trên điện thoại thật; sau 1 tuần đo lại thời gian kiểm để chỉnh hạn. Zalo chưa làm.
- **Tem QR tài sản + báo hỏng / sửa chữa / bảo trì thiết bị**: để làm sau, đặc tả và câu hỏi còn mở ở `KeHoach\DAC_TA_TAI_SAN_THIET_BI_QR.md` (16/12). Không bật thông báo `CHECK_NG` trước khi xong giai đoạn 3 (lỗi cũ báo lại mỗi ca).
- **MES Agent chỉ phân tích lúc máy ra shot (gói 2026-12-16b, SQL 116)**: bỏ lúc dừng > 5 phút, 5 shot đầu, nền < 15 số đo thì chưa kết luận; bỏ thông số chạy tay, tên thông số bôi đậm. Cần xem cảnh báo trôi thật đầu tiên sau 09:01 16/12 có đúng văn phong không.
- **Agent tự sửa lỗi code (gói 2026-12-15e + skill `agent-tu-sua`, 15/12)**: Web đã cài; tác vụ định kỳ 30 phút "Agent tự sửa" trong app Claude — anh Sơn tự đặt chế độ quyền cho tác vụ; chỉ chạy khi app mở. Chưa chạy thật trọn vòng cài → hoàn tác trên bản thật (chờ hồ sơ agent đầu tiên được Duyệt; BL-7, BL-9, BL-11 đang chờ duyệt). Thẻ thông báo dùng `AgentOutbox` Kind `ALERT` (không thêm Kind `CODE_FIX`).
- **Số đục khuôn (gói 2026-12-15b)**: chờ anh Sơn duyệt cài gói có SQL `109_SoDucKhuon.sql` lên bản thật; hộp xác nhận reset chưa bấm thử được ở màn `375`. Sau khi cài: nạp số đục cho 6 khuôn (`#8 J18486 = 286916`, `#2 J18480 = 49880+148970`, `#3 J18481 = 383150`, `SM-F956U CTC#2 = 27564+62710`, `S-PEN#13 SM-S938U = 226101`, `SM-S908U S-PEN#4 = 40458+293299+67100` cần xác nhận lại), rồi tạo lại file khách các ngày 05–14/12 của `#8` nếu anh Sơn muốn.
- **Moxa**: so shot MES với bộ đếm máy trên A-16/A-17 (địa chỉ Modbus lấy từ manual 2012, chưa ghi nhận đối chiếu trên module thật); 5 máy còn lại chờ đấu. Relay (SetOutput) chưa gắn chức năng – anh Sơn chốt sau.
- **OCR local bộ đếm shot**: theo `KeHoach\KE_HOACH_OCR_LOCAL.md` khi đủ ≥ 500 ảnh nhãn tin cậy (mỗi kiểu ≥ 150; 01/12 mới 93).
- **Báo cáo shot khách hàng**: Quản trị nạp file khách gửi gần nhất cho từng khách; khuôn trong file chưa có trong MES (Samkwang 7, Seowon 28, UIL 8) cần thêm mã tài sản. Email tự động chưa làm (cần người nhận + tài khoản gửi).
- **Bảo mật**: đổi 3 mật khẩu cũ còn trong lịch sử git (`Scripts\doi_mat_khau.bat`, chờ anh Sơn chốt lịch). *(DB đã sao lưu cloud; ảnh chưa cần sao lưu ngoài).*
- **Đồng bộ giờ máy FANUC (14/12/2026)**: nguyên nhân giờ màn hình không đổi = Collector trả `-PCDATE-` sai định dạng (chuỗi ASCII) — máy cần 12 byte nhị phân (6 `UInt16`) trong 2 s, khi đúng sẽ đặt cả đồng hồ màn hình CE (`SetLocalTime`) lẫn CNC; máy tự xin lại mỗi 30 phút. Đã sửa (gói 14r) và bật `mold24PcDateSync`; còn chờ xác nhận màn hình A-23 đúng giờ. Chi tiết mốc phiên bản: `TaiLieu/KienTruc/MOLD24_GiaoThuc.md` mục 4.3.
- **OEE gói 15k (SQL 114)**: máy không KHSX trong ca chạy < `oeeNoPlanMinShots` (100 shot) hoặc < `oeeNoPlanMinMin` (30 phút) = chạy thử, OEE trống. Theo dõi máy chu kỳ dài (A-15 ca 14/12: 98 shot / 43 phút bị bỏ) – có thể cần hạ ngưỡng shot.
- **PO Sản xuất gói 15j (SQL 112, 113)**: từ 15/12 tiến độ tuần (Tổng quan, Tiến độ, Andon TV, Sơ đồ xưởng, MES Agent) và luật OEE `oeeSkipPoDone` dùng **PO SX** (cột "Sản xuất" KHSX) thay PO tuần (PO WEEK SHORT – vẫn lưu `PlanWeekPo.PoQty`, ẩn). PO SX cả tuần < `poSxMinShiftPct` (50%) sản lượng 1 ca: không xếp máy ca nào trong tuần → bỏ PO SX (tuần đó không chạy mã); có xếp máy → giữ nguyên PO SX và gắn nhãn `PO < ½ ca`. `khsxFile` bản thật nay trỏ thẳng `D:\MES_KHSX\Kế hoạch 2026 V1.xlsx` (đổi tên file thì sửa cài đặt). **Việc mở:** `CongCu\TaoDashboardSoDo.ps1` lệch panel 17 (PIC) so với `00-so-do-xuong.json` – đồng bộ script trước khi chạy lại; mã chỉ có PO tuần (không PO SX, không KH ca) không còn hiện ở tiến độ tuần.
- **OEE gói 15i (SQL 110)**: từ 15/12 `usp_CalcOee` gọi `usp_CalcOeeShift` (trước đó luật SQL 78/108 bị Collector ghi đè bằng luật cũ); thêm luật bỏ thời gian đứng sau khi xong PO tuần (`oeeSkipPoDone`). Đã tính lại 12–15/12. Chưa tính lại trước 12/12 (cần anh Sơn quyết, VD `EXEC dbo.usp_CalcOee '2026-11-16','2026-12-11'`).
- **OEE gói 14t**: chưa thử công tắc `oeeSkipNoPlan = false` (kiểm OEE trở lại 0 % cho máy không kế hoạch); ngày trước 16/11/2026 không còn trong `OeeShift` nên không tính lại được.
- **FANUC chưa rõ**: gia tốc D296 (hệ số 1 chưa so màn hình), D1155 chưa rõ nghĩa, T66 A-02…05 = 0.01 s cần so màn hình máy.
- Hai khuôn chưa có số tài sản: F971-REAR MAIN BTM#2, EF-BX620 2ND-POGO LOWER#1.
- Báo lệch điều kiện đúc nâng cao: làm sau, ý kiến ở `KeHoach\KE_HOACH_MO_RONG.md`. *(Chuẩn hóa màu CSS đã hoàn thành ở LT-08).*

## 6. Thêm 1 tag mới
1. Dò địa chỉ bằng FanucMatcher (`DiaChi.csv`), xác nhận kiểu/hệ số với màn hình máy.
2. Web → Danh mục → **Mẫu cấu hình máy** → sửa mẫu → **Bảng tag** → Thêm tag → Lưu (máy dùng mẫu nhận ngay, Collector áp dụng trong 1 phút). Đường kính trục vít: tab Máy.
3. Đặt tên tiếng Việt + nhóm: Danh mục → Tên thông số.

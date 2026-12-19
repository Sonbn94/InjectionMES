# LỊCH SỬ CẬP NHẬT – InjectionMES

Mỗi lần cập nhật ghi 1 mục (mới nhất ở trên): ngày, lý do, nội dung thay đổi/thêm, cách cập nhật, đã kiểm tra gì, cách quay lại.

**Cách cập nhật chung (từ 17/11/2026):** mỗi bản cập nhật là 1 gói trong `C:\InjectionMES\CapNhat\<ngày_tên>\` (có `LyDo.txt`). Chuột phải `C:\InjectionMES\CAP_NHAT.bat` → Run as administrator: tự chạy SQL, sao lưu bản cũ vào `Backup\`, dừng dịch vụ → thay file (đồng thời cập nhật `bin\Release`) → chạy lại → kiểm tra → ghi `KetQua\CapNhat_ketqua.txt` và dòng "Đã cài" vào file này.

**Từ 18/11/2026 (chiều): CHẠY 1 LẦN** – chuột phải `CAP_NHAT.bat` → Run as administrator: tự kéo bản mới từ GitHub (an toàn, xem mục w) rồi cài lần lượt MỌI gói mới (mới nhất trước), gói nào lỗi thì dừng. Kết quả tổng: `KetQua\CapNhat_TatCa_ketqua.txt`. `CAP_NHAT.bat nogit` = không kéo GitHub.

---

## 2026-12-19 (q) – Tối ưu 6 điểm tác vụ chạy ngầm + tách partial class C# < 1.000 dòng + sửa tràn dọc lịch sử chu kỳ 375 px (gói `2026-12-19q_tu_dong_ck_va_toi_uu`, chỉ Web)
**Giờ cài**: 2026-12-19 22:37 – THÀNH CÔNG. **Backup**: `C:\InjectionMES\Backup\2026-12-19q_tu_dong_ck_va_toi_uu_20261219_223726`.
**Lý do**: anh Sơn duyệt tối ưu 6 điểm sau đợt kiểm tra các hàm chạy ngầm `MesWeb` (`Program.StartServer`) và dọn nợ 4 tệp C# vượt 1.000 dòng, đồng thời khắc phục lỗi tràn dọc bảng Lịch sử chu kỳ chuẩn ở màn hình 375 px (đã ghi nhận ở gói 19p).
**Nội dung**:
- Lệch pha khởi động 12 timer `MesWeb` (`5s, 15s, 25s, 35s, 45s, 55s, 70s, 85s, 100s, 130s, 165s, 300s`), xóa 4 cụm nổ cùng lúc.
- `Program.cs`: đưa `PhotoStore.MigrateOld()` và `LoginThrottle.Seed()` sang nền (`ThreadPool`) để không chặn `ServiceBase.OnStart()`.
- `Backup.cs`, `Notify.cs`: cache `Installed()` (bỏ ~5.760 truy vấn `SELECT OBJECT_ID` thừa/ngày); bổ sung `Interlocked` chống chồng cho `BackupApi.Tick()` và `PhotoStore.CleanOld()`.
- `CommMonitor.cs`: giới hạn tối đa 8 luồng ping song song (`Parallel.ForEach MaxDegreeOfParallelism = 8`, trần 20 s) thay 37 `Task.Run`; sửa log cứng `"45 ngày"` / `"90 ngày"` (`CommMonitor.cs`, `Notify.cs`) sang in đúng biến cài đặt `keep` / `keepNotifyDays`.
- Tách 4 tệp C# vượt 1.000 dòng về dưới 1.000 dòng (`100%` tệp C# < 1.000 dòng): `Api.Downtime.Unassigned.cs`, `Analysis.Cycles.cs`, `ShotReport.Formats.Uil.cs`, `MoldShot.Readings.Crud.cs` (+ `MesWeb.csproj`).
- `app.css`: bọc `.cyc-hist .tablewrap { max-height: 260px; }` trong `@media (min-width: 761px)` (hết tràn dọc trên điện thoại 375 px; mã phiên bản giao diện `d1d860a8`).
- Tài liệu: `TIEN_DO_LO_TRINH.md`, `AGENTS.md`, `TIEP_TUC.md`. Không đổi SQL, không dừng `MesCollector`.
**Kiểm tra**: MSBuild Release x86 0 lỗi; Unit Test 11/11 PASS; `ChuTrinh.ps1` trên `MES_THU` 7 trang (`analysis, downtime, moldshot, shotreport, comm, backup, syscfg`) × 3 cỡ – 0 lỗi; `KiemTraApi.mjs` 61 endpoint + 5 kiểm thử hệ thống/bảo mật – 0 lỗi. Sau cài: 4 dịch vụ `Running`, `/api/health` 200 OK (`dbMs: 0`, `collectorLagSec: 0`), log khởi động không lỗi.
**Quay lại**: dừng `MesWeb`, chép `Backup\2026-12-19q_tu_dong_ck_va_toi_uu_20261219_223726\Web` vào `C:\InjectionMES\Web`.

## 2026-12-19 (p) – Shot khuôn: nới ngưỡng lệch DƯƠNG bộ đếm khuôn + Phân tích: tự động áp dụng chu kỳ chuẩn (gói `2026-12-19p_lech_duong_chu_ky_tu_dong`, chỉ Web)
**Giờ cài**: 2026-12-19 22:23 – THÀNH CÔNG. **Backup**: `C:\InjectionMES\Backup\2026-12-19p_lech_duong_chu_ky_tu_dong_20261219_222330`.
**Lý do**: anh Sơn 19/12: bộ đếm khuôn tăng cả khi đóng/mở khuôn bằng tay nên thường cao hơn shot máy → hạn chế xác nhận số lệch ít (ca J16775 tháo khuôn +329 / 609 shot máy phải xác nhận). Gộp gói tự áp chu kỳ chuẩn của phiên song song (commit 90c5d2b).
**Nội dung**: `MoldShot.Readings.cs` `Deviates` + đánh giá lắp/kiểm: lệch dương chờ xác nhận khi vượt CẢ `moldDevPlusShots` (500) VÀ `moldDevPlusPct` (20% shot máy); lệch âm giữ `moldDevShots` 50 / `moldDevPct` 2%. `MoldTagOcr.Providers.cs` cảnh báo "AI đọc nghi sai" dùng cùng ngưỡng. `SysSettings.cs` 2 ô mới nhóm Shot khuôn; `sys-config-backup.js` nhóm 2 ô. Cùng gói: `CycleAuto.cs` + cài đặt `cycAuto*` (xem commit 90c5d2b). Tài liệu: LOGIC_TINH_TOAN_HIEU_SUAT_VA_CHISO.md (ngưỡng lệch bộ đếm khuôn).
**Kiểm tra**: MSBuild 0 lỗi; ChuTrinh MES_THU trang moldshot, syscfg + kịch bản ShotKhuon_HopChup đạt; trang analysis 1 lỗi ở 375 px: bảng "Lịch sử chuẩn" tab Chu kỳ thực tế tràn dọc (CSS có từ gói 19m, dữ liệu thử MES_THU nhiều dòng lịch sử hơn – không do gói này, để xử lý riêng). Sau cài: MesWeb RUNNING, web 200, log không lỗi.
**Quay lại**: dừng MesWeb, chép Backup\...\Web vào Web.

## 2026-12-19 (o) – Shot khuôn: ảnh cắt "Khoanh vùng số" luôn thẳng (gói `2026-12-19o_anh_cat_khoanh_tay`, chỉ JS)
**Giờ cài**: 2026-12-19 22:14 – THÀNH CÔNG. **Backup**: `C:\InjectionMES\Backup\2026-12-19o_anh_cat_khoanh_tay_20261219_221442`.
**Lý do**: anh Sơn báo ảnh cắt số shot khuôn J16775 (bản ghi MoldCounter 832) bị quay 90° – người dùng chạm 4 góc đúng chiều kim đồng hồ nhưng bắt đầu từ góc trên-phải; `manualCrop` luôn coi điểm chạm đầu là góc trên-trái.
**Nội dung**: `moldshot-qr.js` `manualCrop`: sau khi đảo chiều (nếu chạm ngược kim đồng hồ) tự chọn góc bắt đầu sao cho cạnh dài nằm trên (tỉ lệ ≥ 1,5) và hướng đọc gần trái→phải nhất; vùng gần vuông → chọn hướng gần trái→phải nhất trong 4 hướng.
**Kiểm tra**: node --check; chạy thử hàm chọn góc với 4 điểm thật của bản ghi 832 → bắt đầu đúng (314,645); ChuTrinh MES_THU trang moldshot + syscfg + kịch bản ShotKhuon_HopChup: 0 lỗi. Gói chỉ chép `moldshot-qr.js` (các file JS khác của phiên song song chưa cài, đã loại khỏi gói).
**Còn lại**: nới ngưỡng lệch DƯƠNG bộ đếm khuôn (`moldDevPlusShots` 500 / `moldDevPlusPct` 20%, sửa `MoldShot*.cs`, `MoldTagOcr.Providers.cs`, `SysSettings.cs`, `sys-config-backup.js`, LOGIC doc) đã sửa + thử đạt trên MES_THU nhưng CHƯA cài – chờ gộp với gói "tự áp chu kỳ chuẩn" của phiên song song (chung SysSettings.cs / MesWeb.exe).
**Quay lại**: chép Backup\...\Web vào Web.

## 2026-12-19 (n) – Theo khuôn dùng chu kỳ chuẩn theo thời điểm + sửa self-test tự nối (gói `2026-12-19n_theo_khuon_chuan_thoi_diem`, chỉ Web)
**Giờ cài**: 2026-12-19 21:38 – THÀNH CÔNG. **Backup**: `C:\InjectionMES\Backup\2026-12-19n_theo_khuon_chuan_thoi_diem_20261219_213835`.
**Lý do**: anh Sơn duyệt 19/12 (việc còn mở sau gói 19m): tab Theo khuôn vẫn so với chuẩn hiện hành; self-test báo 3 mục "tự nối" sai.
**Nội dung**: `Analysis.cs` `Molds()`: LEFT JOIN `dbo.vw_MoldStdCycle` theo thời điểm shot; cột Chu kỳ chuẩn = bình quân chuẩn trên shot bình thường; P = Σ chuẩn / Σ chu kỳ thực; Norm và Giờ mất do chậm theo chuẩn từng shot. `99_SelfTest.sql`: đặt `inheritMinGapSec = 0` đầu transaction và trong JSON WebSetting System dựng lại ở kịch bản lịch – 3 mục sai trước đây do giãn cách 30 s của SQL 123 (self-test gọi thủ tục liên tiếp), không phải lỗi logic SQL 122.
**Kiểm tra**: MSBuild 0 lỗi; so truy vấn cũ/mới trên MES 7 ngày (60 khuôn, 229.462 shot): chuẩn lệch 0, P lệch 0; self-test MES_THU TẤT CẢ ĐỀU ĐÚNG (bản 101 cũng đạt – xác nhận logic 122/123 tương đương); ChuTrinh trang analysis: 1 trang × 3 cỡ – 0 lỗi. Tài liệu: LOGIC_TINH_TOAN_HIEU_SUAT_VA_CHISO.md mục 5, TIEP_TUC.md (B2 Agent Dreaming, B3 rà khuôn lệch chuẩn để sau).
**Cài đặt**: 21:38, Backup `C:\InjectionMES\Backup\2026-12-19n_theo_khuon_chuan_thoi_diem_20261219_213835`. Quay lại: chép Backup\...\Web vào Web (dừng MesWeb trước).

## 2026-12-19 (m) – Phân tích: tab *Chu kỳ thực tế* + chu kỳ chuẩn có hiệu lực theo thời điểm (gói `2026-12-19m_chu_ky_thuc_te`, Web + SQL 124)
**Giờ cài**: 2026-12-19 20:44:58 – THÀNH CÔNG. **Backup**: `C:\InjectionMES\Backup\2026-12-19m_chu_ky_thuc_te_20261219_204449`.
**Nội dung**:
- Tab *Chu kỳ thực tế* (Phân tích): theo khuôn → máy, trung vị/P10–P90/lệch %, lọc shot bất thường theo trung vị của chính dữ liệu (cycOutLo 50%, cycOutHi 150%, cycMinShots 50, cycDevPct 10% – nút Cài đặt cho Quản trị ngay trên tab), biểu đồ chu kỳ theo giờ + đường chuẩn bậc thang, lịch sử chu kỳ chuẩn, nút Áp dụng (Admin; mặc định trung vị, chọn theo máy hoặc sửa tay; API `POST /api/analysis/cycles/apply`), xuất Excel.
- SQL 124: `dbo.MoldStdCycleHist` (mốc 'goc' 2000-01-01 cho mọi khuôn), trigger `tr_Mold_StdCycleHist` ghi mọi lần đổi (Danh mục, thẻ khuôn, Excel, Áp dụng), view `vw_MoldStdCycle`; `usp_CalcOeeShift` (#mold_iv cắt theo khoảng hiệu lực) và `usp_CalcShotHour` (#std) dùng chuẩn tại thời điểm shot; đổi chuẩn chỉ tính lại hôm qua + hôm nay, đổi Cavity vẫn tính lại ≤ 93 ngày.
- Đo MES_THU 7 ngày: usp_CalcOee 6,1 s → 4,7 s, ShotHour 1,8 s, kết quả trùng khớp; API cycles 92 ngày 1,5 s (cache 5 phút 4 ms).
- Tài liệu: LOGIC_TINH_TOAN_HIEU_SUAT_VA_CHISO.md, TINH_NANG.md, TIEP_TUC.md, huongdan.html.
**Đã kiểm**: ChuTrinh trang analysis,catalog 3 cỡ 0 lỗi; kịch bản PhanTich_ChuKyThucTe.mjs đạt. Self-test: 3 mục tự nối lý do dừng sai có sẵn trước gói (đã có trên MES trước khi cài), tách xử lý riêng.
**Quay lại**: khôi phục từ thư mục Backup nêu trên (SQL 124 idempotent, bảng/trigger mới không ảnh hưởng bản cũ).

## 2026-12-19 (l) – Trợ lý AI: nhận máy thử khuôn theo lý do dừng Thử khuôn (±4 giờ), bỏ ô cài đặt máy thử khuôn cố định (gói `2026-12-19l_agent_thu_khuon_theo_ly_do`, Web + MesAgent)
**Lý do**: anh Sơn – máy thử khuôn không cố định (không chỉ B-03), ô `agentRdMachines` không phản ánh đúng; dựa vào báo lý do dừng *Thử khuôn / Test R&D* (`THUKHUON`).
**Nội dung**:
- `src/MesAgent/agent/db_queries.py`: truy vấn mới `rd_trial_windows` – các khoảng dừng `THUKHUON` trong 48 giờ (StatusEvent, EndTime = mốc sự kiện kế tiếp).
- `src/MesAgent/agent/watcher.py`: `_rd_trial_windows()` mở rộng mỗi khoảng thêm 4 giờ trước / sau (`rd_trial_margin_h`, mặc định 4); `_scan_param_churn` bỏ các đợt chỉnh thông số nằm trong cửa sổ đó (không phát PARAM_CHURN / PARAM_DIFF); leo thang dừng vẫn bỏ qua lý do `NHANSU` / `THUKHUON`, bỏ danh sách máy cố định.
- `src/InjectionCollector/Core/SysSettings.cs`: bỏ ô *Máy thử khuôn / R&D* (`agentRdMachines`) – ô này thực ra chưa từng được Agent đọc (Agent dùng mặc định B-03 trong code).
**Đã kiểm**: MSBuild đạt; `py_compile`; `test_p2_an_toan` 6/6, `test_p3` 7/7, `test_p4` 13/13, `test_process_drift` 14/14, `test_dedup_replay` 0 lặp; chạy thử truy vấn trên MES thật (chỉ đọc): 48 giờ qua nhận ra A-16, B-01, B-03 có báo Thử khuôn; ChuTrinh trang `syshome` 3 cỡ 0 lỗi. **ĐÃ CÀI 19/12 19:30**, MesWeb.exe mới không còn `agentRdMachines`; `InjectionMES_AgentWorker` (tác vụ định kỳ) khởi động lại 19:31, lượt quét đầu không lỗi.
**Quay lại**: `git revert` commit này + gói Web `Backup\2026-12-19l_*` + khởi động lại tác vụ `InjectionMES_AgentWorker`.

## 2026-12-19 (k) – Hoạt động máy: nút Lịch sử sản xuất (gói `2026-12-19k_lich_su_san_xuat`, chỉ Web: JS + CSS + HDSD)
**Lý do**: Hoạt động máy: thêm nút Lịch sử sản xuất – cửa sổ bảng chi tiết sản xuất từng ca (khuôn/mã hàng, shot, SP, NG, chu kỳ TB, giờ chạy, OEE, dòng tổng), chip Hôm nay/24 giờ/7 ngày/30 ngày, xuất Excel.
**Nội dung**:
- Nút *Lịch sử sản xuất* cạnh *Tra cứu thông số* trên màn Hoạt động máy (chỉ hiện khi có quyền trang OEE).
- Dữ liệu lấy từ `/api/oee?machine=` + `/api/moldchanges` (không đổi API/SQL/C#). Hàm mới `machineProdHistory` trong `js/oee-shothour.js`; CSS `.dialog.prodhist` trong `app.css`; cập nhật mục Hoạt động máy trong `huongdan.html`.
- Lưu ý: CK TB = giờ chạy ÷ shot (gần đúng); chip *Hôm nay* tính ca bắt đầu từ 0h.
**Đã kiểm**: `node --check` app.js / oee-shothour.js / sw.js đạt; thử tay `KichBan/HoatDongMay_LichSuSX.mjs` ở 1366 + 375, 0 lỗi JS (ngoại lệ chỉ sửa giao diện 09/12/2026, không chạy MES_THU).
**Cài**: 2026-12-19 19:19:11 – sao lưu `C:\InjectionMES\Backup\2026-12-19k_lich_su_san_xuat_20261219_191859`. **Quay lại**: chép lại từ thư mục Backup trên.

---

## 2026-12-19 (j) – Check sheet Thiết bị gọn điện thoại (gói `2026-12-19j_cs_gon_dienthoai`, chỉ Web: JS + CSS)
**Lý do**: Check sheet Thiết bị gọn trên điện thoại: Lỗi đang mở dạng thẻ (hết ngắt chữ), thanh công cụ lưới 2 hàng, nút Hoàn tất ca sát đáy.
**Nội dung**:
- "Lỗi đang mở": bỏ bảng 6 cột → thẻ 3 dòng (Máy · Hạng mục cắt "…" · nhãn Trạng thái/Quá hạn; Mô tả tối đa 2 dòng; Nhóm · giờ phát hiện), áp dụng cả máy tính. Hàm `buildActionsBox()` trong `js/checksheet-equip.js`; CSS `.eq-ali/.eq-alr/.eq-alt/.eq-ald/.eq-alm`, xóa `.eq-tbl/.eq-tblwrap/.eq-desc`.
- Thanh công cụ ≤ 820 px: lưới 4 cột (Ngày span 2 | Ca ngày | Ca đêm; Xuất Excel | Máy mẫu), bỏ marginLeft inline của nút Máy mẫu (chuyển sang CSS `.eq-std-btn`).
- Nút Hoàn tất ca ≤ 760 px: bottom -28px bù padding đáy `.page` → không còn ô máy lọt dưới nút.
**Kiểm tra**: node --check; MES_THU 375 + 1366 kịch bản `CheckSheet_GonDienThoai.mjs` + KiemTra checksheet 1 trang × 3 cỡ 0 lỗi. Điện thoại/tablet đang mở trang cần tải lại.
**Cài đặt**: 19/12/2026 17:24:30 – THÀNH CÔNG; sao lưu `C:\InjectionMES\Backup\2026-12-19j_cs_gon_dienthoai_20261219_172422`. Quay lại: chép thư mục `Web` trong Backup trên vào `C:\InjectionMES\Web` sau khi dừng MesWeb (chỉ Web, không SQL).

## 2026-12-19 (i) – Excel KPI Thiết bị: dòng OEE đầu bảng Tổng quan, bỏ 2 sheet tuần (gói `2026-12-19i_kpi_dong_oee`, chỉ Web)
**Lý do**: anh Sơn 19/12/2026: 2 sheet thêm ở gói (h) không cần; cần dòng Hiệu suất thiết bị tổng thể (OEE) ở trang Tổng quan, đặt đầu bảng.
**Nội dung**: KpiEquip.Export.cs – bỏ sheet "OEE tổng hợp tuần", "Tổng quan tuần" và truy vấn khuôn/KH theo tuần; sheet "Tổng quan KPI" thêm STT 1 "Hiệu suất thiết bị tổng thể - OEE" (E = OEE gộp OeeShift trong kỳ: A=ΣChạy/ΣKH, P trọng số giờ chạy, Q; F = mục tiêu OEE; Đạt ≥ mục tiêu, Cảnh báo ≥ 95 % mục tiêu; kỳ chưa có dữ liệu → để trống), 16 KPI cũ lùi STT 2–17 (dời cả vùng shared formula). Tài liệu LOGIC mục 7d.
**Kiểm tra**: build 0 lỗi; MES_THU xuất tuần 14–20/12 (OEE 83,8 %), tháng 12 (84,1 %), tháng 10 không dữ liệu (để trống) – mở bằng Excel thật 5 sheet không lỗi; mes-reviewer không lỗi chặn.
**Cài đặt**: 19/12/2026 11:49:35 – THÀNH CÔNG; sao lưu `C:\InjectionMES\Backup\2026-12-19i_kpi_dong_oee_20261219_114926`. Quay lại: chép nội dung thư mục Backup trên (thư mục `Web`) vào `C:\InjectionMES\Web` sau khi dừng MesWeb, hoặc chạy lại gói `2026-12-19h_kpi_tuan` (chỉ Web, không SQL).

## 2026-12-19 (h) – KPI Thiết bị: sửa Giờ chạy TĐ + xuất Excel theo tuần (gói `2026-12-19h_kpi_tuan`, chỉ Web)
**Lý do**: Tỉ lệ TĐ giờ chạy trong Excel KPI lên ~500 % vì cột Giờ chạy TĐ giữ số mẫu cứng của file mẫu; anh Sơn cần xuất theo tuần kèm OEE tổng hợp tuần và dữ liệu Tổng quan (anh Sơn duyệt 19/12/2026).
**Nội dung**: Sheet "Theo dõi KPI 37 Máy" cột E = IF(OR(B="Tự động",B="Bán tự động"),D,0) (cả tháng và tuần). Trang KPI Thiết bị thêm Kỳ xuất Tháng/Tuần + ô ngày; `GET /api/kpiequip/export?week=` (KpiEquip.Export.cs, WeekWindow trong KpiEquip.cs): tuần thứ Hai 08:00 → thứ Hai 08:00, chốt hết ca đêm hôm qua; giờ KH/chạy từ OeeShift, dừng ngắn/PM từ StatusEvent (cùng logic SQL 106), nhật ký hỏng hóc theo khoảng tuần; thêm sheet "OEE tổng hợp tuần" (tổng / theo ngày / theo máy, A·P·Q·OEE giống trang OEE) và "Tổng quan tuần" (mỗi máy: khuôn, shot, SP, lỗi, KH, % đạt, giờ chạy/dừng, A, OEE + tổng xưởng). Tài liệu LOGIC mục 7d. Lưu ý: KH sản lượng có thể cộng trùng nếu 1 khuôn chạy 2 máy trong cùng ca (giống Chi tiết ca).
**Kiểm tra**: build 0 lỗi, node --check; MES_THU: xuất tuần 14–20/12 khớp SQL (KH 1858,1 h, chạy 1611,8 h, 167 887 shot, OEE 83,8 %), mở bằng Excel thật 7 sheet / tháng 5 sheet không lỗi; ChayKiemTra kpiequip × 3 cỡ 0 lỗi; mes-reviewer không lỗi nghiêm trọng.
**Cài đặt**: 19/12/2026 11:38:23 – THÀNH CÔNG; sao lưu `C:\InjectionMES\Backup\2026-12-19h_kpi_tuan_20261219_113815`. Quay lại: chạy lại gói `2026-12-19g_canh_bao_ai_thoi_gian` hoặc khôi phục từ thư mục Backup trên (chỉ Web, không SQL).

## 2026-12-19 (g) – Cảnh báo AI Agent sắp theo thời gian (gói `2026-12-19g_canh_bao_ai_thoi_gian`, chỉ Web)

**Lý do**: cảnh báo cũ mức HIGH đứng trên cảnh báo mới → nhìn như lộn thứ tự (anh Sơn chọn 19/12/2026).

**Nội dung**: trang Giao ca / AI Agent (`/api/agent/dashboard`, `AgentApi.cs`): cảnh báo sắp theo thời gian – chưa xem (NEW) lên trước, trong nhóm mới nhất lên đầu; bỏ sắp theo mức độ (`ORDER BY CASE Status WHEN 'NEW' THEN 0 ELSE 1 END, CreatedAt DESC, OutboxId DESC`).

**Kiểm tra**: build MesWeb, ChayKiemTra handover × 3 cỡ 0 lỗi.

**Cài đặt**: ĐÃ CÀI 2026-12-19 11:32, không dừng tay dịch vụ. Sao lưu: `C:\InjectionMES\Backup\2026-12-19g_canh_bao_ai_thoi_gian_20261219_113220`. Quay lại: chạy lại gói trước từ Backup.

---

## 2026-12-19 (f) – OCR bộ đếm shot: ảnh cắt vùng số (gói `2026-12-19f_ocr_cat_so`, chỉ Web)

**Lý do**: ảnh cắt vùng số shot phải chỉ còn hàng chữ số, xoay nằm ngang, cao 96 px; khoanh vùng tay 4 góc (anh Sơn duyệt).

**Nội dung**:
- AI trả thêm `quad` 4 góc hàng số (thứ tự đọc); máy chủ (`OcrDigitCrop.cs` mới) tìm từng chữ số trong vùng AI khoanh, đo góc nghiêng (±30° quanh hướng quad, xoay được 90/180/270°), cắt sát chỉ hàng số, lấy mẫu từ ảnh gốc (không góc đen), cao 96 px giữ tỉ lệ. Không tìm được chữ số → cắt theo box (vẫn xoay theo quad).
- "Khoanh vùng số" bằng tay: chạm 4 góc (tự đảo khi chạm ngược chiều), nắn phối cảnh. `geo.manual` đổi 4 → 8 số.

**Kiểm tra**: 40 ảnh thật 39/40 tìm được hàng số (~86 ms/ảnh); xoay 90/270° 4/4, 180° 3/4; 5 ảnh qua API 8099 đọc số giống trước; ChayKiemTra moldshot × 3 cỡ 0 lỗi; MSBuild + node --check đạt.

**Tồn tại**: LCD rất tối (#782) rơi về cắt box; bộ đếm cơ đôi khi còn nửa số lăn hàng trên. Ảnh cũ không tạo lại.

**Cài đặt**: ĐÃ CÀI 2026-12-19 10:54, không dừng tay dịch vụ. Sao lưu: `C:\InjectionMES\Backup\2026-12-19f_ocr_cat_so_20261219_105444`. Quay lại: chạy lại gói trước từ Backup.

---

## 2026-12-19 (e) – Giãn cách tự nối lý do dừng (gói `2026-12-19e_gian_noi_ly_do`, chỉ SQL 123)

**Lý do**: rà soát truy vấn DB 19/12/2026, mục 5 (anh Sơn duyệt): `usp_CalcOeeShift` đo lại sau gói 19c chỉ ~2,2 s (trước 6,95 s), trong đó ~1,2 s là `usp_InheritStopReason`; thủ tục tự nối vẫn bị gọi ~11 s/lần vì MesWeb, `usp_CalcOee` và `usp_CalcShotHour` cùng gọi.

**Nội dung**: `123_GianNoiLyDo.sql` – bảng mốc `dbo.ProcRunMark` (1 dòng); đầu `usp_InheritStopReason` giữ chỗ bằng 1 lệnh UPDATE, lần gọi cách lần trước < `inheritMinGapSec` giây (WebSetting System, mặc định 30, 0 = tắt) thì thoát ngay, vẫn trả dạng "không nối gì" cho MesWeb. Thân thủ tục giữ nguyên bản 122. `SysSettings.cs` thêm `inheritMinGapSec` (nhóm Lý do dừng) – chưa đóng gói exe vì phiên khác đang sửa MesWeb, sẽ hiện ở gói Web kế tiếp. `LOGIC_TINH_TOAN…` mục 4.3 ghi độ trễ tự nối.

**Kiểm tra**: MES_THU – lần 1 2,0 s, lần 2–3 trong 30 s 0 ms, sau 31 s chạy lại 1,6 s; gap = 0 luôn chạy; `usp_CalcOee` lần 2 3,5 s → 1,9 s; chạy lại script không lỗi; downtime, oee, syscfg × 3 cỡ 0 lỗi; MSBuild 0 lỗi. Bản thật sau cài (4 phút 43 s): 7 lần gọi, tổng 6,5 s (trước ~26 s / 4 phút); `usp_CalcOee` 3,1 s → 1,6 s, `usp_CalcShotHour` 1,4 s → 0,12 s.

**Cài đặt**: ĐÃ CÀI 2026-12-19 10:13, không dừng dịch vụ. Quay lại: đặt `inheritMinGapSec = 0` hoặc chạy lại `Database\122_NoiLyDoNhanh.sql`.

## 2026-12-19 (d) – Tăng tốc truy vấn dừng máy (gói `2026-12-19d_dung_may_nhanh`, chỉ Web)

**Lý do**: rà soát truy vấn DB 19/12/2026, mục 2–4 (anh Sơn yêu cầu làm tiếp sau gói 19c).

**Nội dung**:
- `Api.Downtime.cs` `DtGroupSqlShift` (dùng chung cho danh sách / gộp lần dừng, phân tích, thay khuôn, thông báo, tự động lý do): dựng lịch ca `#dtsw` rồi tra ca theo index thay `fn_ShiftOfTime` từng dòng; chỉ gọi `fn_MachineHasShiftPlan` ở dòng sang ca. 30 ngày 4,3 s → 1,3 s; 7 ngày 1,2 s → 0,4 s.
- `Api.Catalog.cs`: đổi "Có kế hoạch" của lý do dừng tìm khoảng tính lại OEE bằng `LEAD()` – 8,0 s → 0,1 s.
- `AgentApi.cs`, `Api.Downtime.cs` (lưu / xóa lý do, chia phần ca, gộp lùi): tìm sự kiện kế tiếp bằng `MIN()` theo index thay `TOP (1) … ORDER BY StartTime, Id` – 2.000 sự kiện 1,0 s → 0,02 s.

**Kiểm tra**: MES_THU (dữ liệu đứng yên) so checksum 12 cặp cũ/mới (1/7/30 ngày, có / không cột chi tiết) giống hệt; mục 3, 4 so giá trị khớp trên MES; MSBuild 0 lỗi; downtime, analysis, oee, molds × 3 cỡ 0 lỗi; API pending / groups / unassigned 30 ngày trả dữ liệu bình thường. Logic tính không đổi.

**Cài đặt**: ĐÃ CÀI 2026-12-19 09:50. Backup: `C:\InjectionMES\Backup\2026-12-19d_dung_may_nhanh_20261219_095042`.

## 2026-12-19 (c) – Tăng tốc tự nối lý do dừng `usp_InheritStopReason` (gói `2026-12-19c_noi_ly_do_nhanh`, chỉ SQL 122)

**Lý do**: rà soát truy vấn DB 19/12/2026 (anh Sơn duyệt cài): thủ tục chạy mỗi ~35 s (MesWeb + Collector qua `usp_CalcShotHour`), mỗi lần ~5,7 s (tối đa 19 s), chiếm ~65% CPU SQL từ 14/12; Collector chờ khóa khi ghi `StatusEvent` tới 29 s. Nguyên nhân: `fn_MachineHasShiftPlan` và `fn_ShiftOfTime` bị gọi cho từng sự kiện trong 30 ngày (~48.000 dòng, `PlanShift` 8,5 triệu lượt đọc).

**Nội dung**: `122_NoiLyDoNhanh.sql` – chép thủ tục từ SQL 101, đổi: dựng bảng tạm `#ev`; chỉ gọi `fn_MachineHasShiftPlan` cho dòng sang ca (chỗ duy nhất dùng `HasPlan`); tra ca theo lịch ca dựng sẵn `#sw` thay `fn_ShiftOfTime`; phần trả khoảng dùng `MIN()` theo index. Logic nối không đổi.

**Kiểm tra**: MES_THU (làm mới 19/12): xóa 7.644 lý do "(tự nối)" rồi chạy bản cũ / mới – cùng nối 5.815 sự kiện, so từng cột 51.030 dòng 0 khác biệt; 9,4 s → 1,26 s (ca nặng 12,8 s → 1,6 s); `99_SelfTest` đạt; trang downtime, oee × 3 cỡ 0 lỗi. Bản thật sau cài: 5 lần đầu trung bình 1,23 s, tối đa 1,25 s; log Web / Collector không lỗi.

**Cài đặt**: ĐÃ CÀI 2026-12-19 09:40, không dừng dịch vụ. Quay lại: chạy lại `Database\101_DungNoiLyDoHetCa.sql`.

## 2026-12-19 (b) – Trang OEE: hiện khuôn / tóm tắt ca nhanh hơn (gói `2026-12-19b_oee_khuon_nhanh`, chỉ Web)

**Lý do**: anh Sơn báo 19/12/2026 vào trang OEE mất ~10 giây mới hiện khuôn đang chạy của máy.

**Nguyên nhân**: cột Khuôn và thẻ "Thay khuôn · Dừng chưa lý do" chờ `/api/oee/shift-detail`; API chạy 2 truy vấn dừng máy dùng `OUTER APPLY` tìm sự kiện kế tiếp trên `StatusEvent` (7 ngày), mỗi truy vấn ~4,9 s.

**Nội dung**: `Api.Downtime.cs` `OeeShiftDetail` – thay `OUTER APPLY` bằng `LEAD()` theo máy. Logic tính không đổi.

**Kiểm tra**: trên DB MES ca đêm 16/12 cách cũ và cách mới cho cùng kết quả (457 sự kiện, 907.247 s dừng, 4 lần dừng chưa lý do); 4.889 ms → 42 ms / truy vấn. MSBuild 0 lỗi; MES_THU trang oee × 3 cỡ 0 lỗi.

**Cài đặt**: ĐÃ CÀI 2026-12-19 08:42. Backup: `C:\InjectionMES\Backup\2026-12-19b_oee_khuon_nhanh_20261219_084202`.

## 2026-12-19 (a) – Shot khuôn: sửa số tính lại các lần đọc sau + hỏi lại khi số lệch quá xa (gói `2026-12-19a_shot_khuon_so_lech`, chỉ Web)

**Lý do**: anh Sơn báo 19/12/2026 log ghi nhận shot sai khi OCR đọc sai. Tra 14 ngày: số sai lưu vào là do gõ tay thừa/thiếu chữ số (OCR nghi sai vốn không tự điền); sửa số #768 (khuôn 16) / #721 (khuôn 49) nhưng #723, #784, #789 vẫn giữ ước tính từ số sai → lệch ±1.000.000.

**Nội dung**: `MoldShot.Readings.cs` `ApplyValueEdit` – sửa số một lần đọc thì dời `ExpectedValue`/`Deviation` của lần đọc kế tiếp (không phải Tháo) và lần Tháo cùng lần lắp (khi sửa số Lắp), không đổi trạng thái. `Evaluate` – số lệch ước tính ≥ `moldBigDevShots` (mới, mặc định 100.000, 0 = tắt, nhóm Khuôn) trả lỗi `BIG_DEV:`; giao diện (đọc kiểm tra, hộp Đọc kiểm tra/PM, form Thay khuôn) hiện hộp hỏi "Số đúng, vẫn ghi" rồi gửi lại với `bigDevOk`. HDSD + LOGIC_TINH_TOAN cập nhật.

**Kiểm tra**: MSBuild 0 lỗi, node --check; MES_THU: lệch 1.000.034 không cờ → 400, có cờ → lưu Pending; sửa số 1.004.700 → 4.700 thì lần đọc sau ExpectedValue 1.004.700 → 4.700 (đã xóa dữ liệu thử); trang moldshot, molds × 3 cỡ 0 lỗi. Chưa thử trên MES_THU luồng sửa số Lắp → dời số Tháo. Dữ liệu cũ #723/#784/#789 đã sửa trên MES 19/12 (anh Sơn duyệt): ExpectedValue −1.000.000, Deviation còn 0 / +52 / +52.

**Cài đặt**: ĐÃ CÀI 2026-12-19 08:39. Backup: `C:\InjectionMES\Backup\2026-12-19a_shot_khuon_so_lech_20261219_083921`.

## 2026-12-16 (k) – Trợ lý AI: báo tắc vòi phun (519) và bảo vệ khuôn (063) khi lặp nhiều lần (gói `2026-12-16k_fanuc_hmi_lap_lai`, SQL 121 + Web)
**Lý do**: anh Sơn yêu cầu 16/12/2026; hai lỗi này chỉ đáng báo khi lặp lại.
**Nội dung**: `121_AlarmHmi_LapLai.sql` – `vw_AgentCriticalAlarms` thêm loại riêng `NOZZLE_PLUG` (519), `MOLD_PROTECT` (63), chỉ giữ các lần nằm trong khoảng 60 phút có từ 3 lần trở lên trên cùng máy (loại riêng để khóa chống trùng 12 giờ `ALARM:<máy>:<loại>` không bị lỗi khác che). `SysSettings.cs`: `hmiRepeatCount` (3), `hmiRepeatMinutes` (60), nhóm Trợ lý AI. Lỗi 064 không nằm trong quy tắc.
**Kiểm tra**: MES_THU 6 tình huống đúng (3 lần / 45 phút, đúng biên 60 phút, 2 lần, rải rác, trộn mã, hai mã cùng lúc), đổi ngưỡng có tác dụng, `mes_agent_ro` đọc được; trang syscfg × 3 cỡ 0 lỗi. **ĐÃ CÀI 16/12 15:03**, không dừng Collector. Quay lại: chạy lại `Database\120_AlarmHmi_MoRong.sql`; Web `Backup\2026-12-16k_fanuc_hmi_lap_lai_20261216_150336\Web`.

## 2026-12-16 (j) – Trợ lý AI: thêm 5 nhóm lỗi màn hình FANUC `[HMI]` vào danh sách nghiêm trọng (gói `2026-12-16j_fanuc_hmi_nghiem_trong`, chỉ SQL 120)
**Lý do**: anh Sơn chọn theo đề xuất 16/12/2026 (danh sách cũ chỉ có 11 mã nguồn / servo).
**Nội dung**: `120_AlarmHmi_MoRong.sql` – `vw_AgentCriticalAlarms` giữ 147 mã `[HMI]`: nguồn / servo (38, 598, 599, 841–848); A. điện, an toàn (2–6, 20–22, 27–34, 37, 39–41, 43–48, 527, 556, 600–619, 850, 851, 860, 861, 864, 865); B. bơm mỡ (502–510, 836–838, 900–905); C. áp suất phun (520, 535–538, 549, 859); D. gia nhiệt (454–501, 631, 834, 885–887, 899, 996); E. pin (1062, 1063 → `BATTERY_LOW`). Không thêm: mở cửa, bảo vệ khuôn, hết nhựa, quá nhiệt vùng, 001.
**Kiểm tra**: MES_THU đưa đủ mọi mã trong bảng tên lỗi, khớp 147/147, không thừa / thiếu; chạy 2 lần được. **ĐÃ CÀI 16/12**, không dừng dịch vụ. Quay lại: chạy lại `Database\119_AlarmHmi_Agent.sql`.

## 2026-12-16 (i) – FANUC: đọc cảnh báo đủ 3 path CNC + lịch sử lỗi màn hình ROBOSHOT qua MOLD 24i (gói `2026-12-16i_fanuc_alarm_3path_hmi`, Collector + Web + SQL 119)
**Lý do**: A-22 báo mất pha nguồn servo (SV0607 / DS0613) nhưng MES chỉ ghi trục X2; anh Sơn hỏi cách lấy chi tiết alarm từ máy. Nguyên nhân: FOCAS mặc định path 1, máy có 3 path (1 trục phun / quay vít, 2 khuôn Y, 3 đẩy A); gói lịch sử lỗi 0x0002 của MOLD 24i trước đây chỉ ACK rồi bỏ.
**Nội dung**:
- `Focas2.cs`, `FocasDriver.cs` (`ReadCncStatus`, `ReadPathAlarms`, `ReadAlarmMessages`): `cnc_getpath` / `cnc_setpath`, đọc trạng thái + alarm mọi path, luôn trả về path 1; nội dung thêm mã `SV0607 …`, `DS0613 …`. Lỗi ở path 2 / 3 giờ cũng tính là máy đang báo lỗi.
- `FanucAlarm.cs` (mới), `Resources/FanucAlarmVi.txt` (1.361 tên lỗi tiếng Việt), `Mold24Server.cs`, `Db.EnqueueHmiAlarm`, `MachineRunner.cs`: giải mã bản ghi 36 byte, ghi `AlarmLog` với nhãn `[HMI]`, cập nhật giờ xóa, bù lệch đồng hồ màn hình; không đổi trạng thái / OEE. Mã 999 (lỗi CNC) bỏ qua vì đã đọc qua FOCAS.
- SQL `119_AlarmHmi_Agent.sql`: `vw_AgentCriticalAlarms` bỏ dòng `[HMI]` trừ 38, 598, 599, 841–848.
- Cài đặt mới (Cài đặt hệ thống, nhóm Collector): `focasAllPaths`, `mold24AlarmLog`, mặc định bật.
**Kiểm tra**: giải mã 34/34 lỗi gói thật A-03; giả lập TCP → MES_THU 12/12 đạt; 22/22 máy FANUC đọc đủ 3 path (+ ~30 ms mỗi lượt); SQL 119 chạy 2 lần; trang syscfg, alarms, machine × 3 cỡ 0 lỗi; mes-reviewer không có lỗi chặn. **ĐÃ CÀI 16/12 14:43**; sau cài 0 ERROR, 134 shot / 17 máy trong 5 phút, A-05 ghi lỗi 065 đủ giờ xuất hiện + giờ xóa. Chưa gặp alarm thật ở path 2 / 3. Quay lại: tắt 2 cài đặt trên, hoặc `Backup\2026-12-16i_fanuc_alarm_3path_hmi_20261216_144342`.

## 2026-12-16 (h) – Check sheet: gộp QR vào nút Quét QR ở thanh dưới, menu mở thẳng tab Thiết bị (gói `2026-12-16h_checksheet_gop_qr`, chỉ giao diện)
**Lý do**: anh Sơn yêu cầu gộp nút QR nổi của tab Thiết bị vào thanh điều hướng; bấm menu Check sheet ra tab Điền phiếu trống (chỉ tài khoản bộ phận TB mới tự vào tab Thiết bị). Đã duyệt mẫu 16/12/2026.
**Nội dung**:
- `js/moldshot-qr.js` (`quickScan`), `js/checksheet.js` (`state.csQr`, `equipNav`), `app.js`: đang ở tab Thiết bị (kể cả đang mở phiếu máy khác) thì quét tem máy mở phiếu kiểm của máy đó, ghi nhận có quét QR; nơi khác vẫn mở Hoạt động máy, tem khuôn vẫn mở Shot khuôn.
- `js/checksheet.js` (`load`, `buildTabs`): chỉ có mẫu nhóm Thiết bị đang bật thì mở thẳng tab Thiết bị và ẩn tab Điền phiếu, số đỏ quá hạn chuyển sang tab Thiết bị; bật lại mẫu khác thì tab Điền phiếu tự hiện.
- `app.css`: ẩn `.eq-fab` từ 760 px trở xuống (761–820 px không có thanh dưới nên giữ). `huongdan.html` cập nhật.
**Kiểm tra**: MES_THU `CheckSheet_QR.mjs` (giả lập kết quả quét), `CheckSheet_MayDung_UI.mjs`, `CheckSheet_XoaPhieu.mjs`, `CheckSheet_Tab.mjs` 0 lỗi; trang checksheet, moldshot, machine × 3 cỡ 0 lỗi. **ĐÃ CÀI 16/12 13:20**. Chưa quét tem thật bằng camera điện thoại. Quay lại: `Backup\2026-12-16h_checksheet_gop_qr_20261216_132038\Web`.

## 2026-12-16 (g) – Check sheet thiết bị: chỉ bắt buộc kiểm máy đang chạy, bật mẫu Khí nén + Nước giải nhiệt (gói `2026-12-16g_checksheet_may_dung`, chỉ Web)
**Lý do**: anh Sơn thấy kiểm đủ 37 máy mỗi ca quá lâu (ước tính 63–66 phút / người) và thiếu máy nén khí, tháp giải nhiệt; đã duyệt mẫu lưới máy 16/12/2026. Thay quyết định cũ "đủ 37 máy kể cả máy dừng".
**Nội dung**:
- `CheckSheet.Equip.cs` (`EquipDashboard`, `EquipComplete`, `RunningMachines`, `EquipRunFrom`): máy không có shot từ giờ mở cột thì không tính vào tổng điểm, không chặn Hoàn tất ca; chạy lại giữa ca thì thành bắt buộc; 30 phút đầu ca tính cả shot 30 phút trước đó.
- `CheckSheet.AdminStats.cs`: `DetectLate` mốc 2 bỏ máy dừng, máy chạy lại sau 60 phút mới tính trễ; `StatsCompliance` không tính máy dừng chưa kiểm là thiếu.
- `SysSettings.cs`: cài đặt `csSkipStopped` (mặc định bật; tắt = đủ mọi máy như cũ).
- `js/checksheet-equip.js`, `app.css`: ô Máy dừng viền đứt, chữ xám. `huongdan.html` cập nhật.
- DB MES: bật mẫu `CS_TB_KHI`, `CS_TB_NUOC` lúc 12:49 (ghi AuditLog). Hạn hai mẫu này 09:00 / 21:00, mẫu máy ép 10:00 / 22:00.
**Kiểm tra**: MES_THU ca ngày 15/12: 23 máy chạy + 2 ngoài xưởng = 25 điểm, 14 máy dừng; `CheckSheet_MayDung.mjs`, `CheckSheet_MayDung_UI.mjs`, `CheckSheet_XoaPhieu.mjs` 0 lỗi; trang checksheet, settings × 3 cỡ 0 lỗi; truy vấn gộp 92 ngày trên MES 0,6 giây. **ĐÃ CÀI 16/12 13:03**. Chưa thử đúng lúc đầu ca; máy mất kết nối bị coi là máy dừng (B-11, B-14 không có shot 30 ngày). Quay lại: `Backup\2026-12-16g_checksheet_may_dung_20261216_130312\Web`.

## 2026-12-16 (f) – Check sheet: Quản trị tự duyệt được, thêm nút Xóa phiếu (gói `2026-12-16f_checksheet_xoa_phieu`, Web + SQL 118)
**Lý do**: anh Sơn yêu cầu Quản trị có toàn quyền; trước đó Quản trị bị chặn tự duyệt việc mình xử lý và web chưa có chức năng xóa phiếu. Đã duyệt mẫu và cho phép chạy SQL 16/12/2026.
**Nội dung**:
- `CheckSheet.AdminStats.cs` (`ActionUpdate`), `CheckSheet.Equip.cs`: Quản trị tự duyệt đóng / trả lại / nhận bàn giao máy mẫu do chính mình làm; người khác vẫn bị chặn.
- `CheckSheet.cs`: `GET /api/checksheet-admin/slot/delete-info`, `POST /api/checksheet-admin/slot/delete` (chỉ Quản trị, lý do ≥ 3 ký tự). Xóa hẳn kết quả, việc xử lý, ảnh của một ca; ca khác giữ nguyên; mẫu nhóm EQUIP thì bỏ luôn dấu Hoàn tất của ca đó. Lưu vết ở `CsHistory` (Action `Delete`) và nhật ký thao tác.
- `js/checksheet.js` (`drawFill`): nút Xóa phiếu ở dòng "Điền: …"; `app.js` (`dialog`): tùy chọn `okCls`, `okIcon`; `app.css`: `.csdel`; `huongdan.html`.
- `Database/118_CheckSheetXoaPhieu.sql`: `GRANT DELETE` trên `CsShiftRun` cho `mes_app`.
**Kiểm tra**: MES_THU `CheckSheet_XoaPhieu.mjs` + `CheckSheet_Tab.mjs` 0 lỗi; xóa ca ngày chỉ bỏ dấu Hoàn tất ca ngày; 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 16/12 12:30**. Chưa bấm thử nút trên bản thật. Quay lại: `Backup\2026-12-16f_checksheet_xoa_phieu_20261216_122954\Web`.

## 2026-12-16 (e) – Check sheet: hàng tab cố định trên cùng, Check sheet là mục riêng trên menu (gói `2026-12-16e_checksheet_tab_co_dinh`, chỉ Web)
**Lý do**: anh Sơn báo tab "Việc cần xử lý" đẩy hàng tab xuống dưới, và yêu cầu Check sheet là mục riêng trên menu; đã duyệt mẫu 16/12/2026.
**Nội dung**:
- `js/checksheet.js` (`pageCheckSheet`): hàng tab gắn trước thanh chọn mẫu và khung Cần làm; khung Cần làm chỉ ở tab Điền phiếu; tab Việc cần xử lý và Ảnh bỏ thanh chọn mẫu / ngày (có bộ lọc riêng); mở thẳng `#checksheet?tab=act` ra đúng danh sách khi chỉ có mẫu Thiết bị đang bật.
- `app.js` (`shellBuild`): số đỏ Check sheet theo quyền xem trang, không theo nhóm menu.
- Cấu hình menu trên DB MES (`WebSetting` 'Menu'): thêm nhóm `c_checksheet` ngay dưới Nhập liệu; nhóm AI AGENT đổi biểu tượng `bookmark-ai`.
**Kiểm tra**: `node --check`; MES_THU `CheckSheet_Tab.mjs` 1366 / 1280 / 375, cả khi có và không có mẫu Thiết bị: 0 lỗi; trang checksheet, overview × 3 cỡ 0 lỗi. **ĐÃ CÀI 16/12 11:36**. Chưa mở giao diện bản thật bằng tài khoản người dùng. Quay lại: `Backup\2026-12-16e_checksheet_tab_co_dinh_20261216_113615\Web`; menu cũ: `Menu_cu.json` cùng thư mục.

## 2026-12-16 (d2) – Shot theo giờ: thêm cột Asset No ở bảng Chi tiết từng giờ (đi cùng gói `2026-12-16d_checksheet_thiet_bi`, chỉ Web)
**Lý do**: anh Sơn yêu cầu, đã duyệt mẫu 16/12/2026.
**Nội dung**: `ShotHour.cs` (`GET /api/shothour`) trả thêm `AssetNo` = `Mold.AssetCode`; `oee-shothour.js` (`pageShotHour`) thêm cột Asset No sau cột Khuôn, CSV có thêm cột. Không SQL, không Collector.
**Kiểm tra**: hai dòng sửa nằm trong thư mục mã lúc phiên khác build gói 16d nên **ĐÃ CÀI 16/12 10:49** theo gói đó, thử SAU khi cài: MES_THU `ShotGio_AssetNo.mjs` 1366 / 1280 / 375 + trang `shothour` × 3 cỡ 0 lỗi. Bảng ở 1366 cuộn ngang trong khung (trước đó cũng đã cuộn).

## 2026-12-16 (d) – Check sheet thiết bị hằng ngày cho nhóm Thiết bị (gói `2026-12-16d_checksheet_thiet_bi`, Web + SQL 117)
**Lý do**: anh Sơn đưa đặc tả SPEC-MES-CS-001, duyệt mẫu + hạng mục 16/12/2026 (1 người / ca, đủ 37 máy + 2 khu vực, áp khí 6–8, áp nước 4–7 kg/cm²).
**Nội dung**:
- `Database/117_CheckSheetThietBi.sql`: `AppUser.Dept`, `Machine.IsStandard`, `CsTemplate.GroupCode / ActivatedAt`, nhóm lỗi + trạng thái `Review` của `CsAction`, `CsSlot.ViaQr / ClientAt / IsFast`, bảng `CsShiftRun`, `EquipHandover`; 4 mẫu `CS_TB_MAY / KHI / NUOC / TUAN` (tắt sẵn).
- `CheckSheet.Equip.cs` (mới): `/api/checksheet/equip`, `/complete`, `/history`, `/handover`, `/std`, `/action/{id}`. `CheckSheet.cs`, `CheckSheet.AdminStats.cs`: quyền điền theo bộ phận TB, nhóm lỗi + mô tả ≥ 5 ký tự + ảnh, nhớ Không có, tự điền Máy dừng, duyệt đóng (không tự duyệt), báo trễ gộp 2 mốc, `CHECK_5S_LATE`. Người vừa điền tự sửa phiếu của mình tới khi Hoàn tất ca.
- Giao diện: `js/checksheet-equip.js` (mới) + thẻ Thiết bị, Việc cần xử lý, cột Bộ phận ở Người dùng, `huongdan.html`. Cài đặt: `csFix5sHours`, `csFastSec`.
**Kiểm tra**: build + `node --check`; review độc lập máy chủ và giao diện, đã sửa góp ý; MES_THU: SQL 117 chạy 2 lần, self-test đạt, kịch bản API 89 bước 0 lỗi (kể cả hai người bấm cùng lúc, ca đêm hôm qua), bấm thử 375 / 1280 / 1366 gồm mất mạng, 6 trang × 3 cỡ 0 lỗi. Chưa thử: quét QR và camera bằng điện thoại thật, thông báo đẩy thật (máy chủ thử không chạy việc nền). **ĐÃ CÀI 16/12 10:49** (4 mẫu đang tắt); bản thật: SQL 117 + self-test đạt, web và Collector chạy. Gói kèm 1 thay đổi của phiên song song: cột Asset No ở Shot theo giờ (`ShotHour.cs`, `oee-shothour.js`), phiên đó tự commit. Self-test chạy trên bản thật làm vài tác vụ nền bị deadlock / quá giờ một lần (10:49–10:50, cũng gặp 09:03) – tránh chạy trong giờ sản xuất. Quay lại: `Backup\2026-12-16d_checksheet_thiet_bi_20261216_104854\Web`; SQL chỉ thêm, để lại không ảnh hưởng.
**Sau khi cài**: gán Bộ phận cho tài khoản nhóm Thiết bị (vai trò từ Tổ trưởng) → bật 4 mẫu ở Mẫu check sheet.

## 2026-12-16 (c) – Tiến độ: mã PO SX < 1/2 ca nhưng KHSX vẫn xếp máy → giữ PO SX + nhãn "PO < ½ ca" (gói `2026-12-16c_po_nho_co_xep_may`, Web + dashboard Andon TV)
**Lý do**: anh Sơn yêu cầu – luật gói 15j đặt PO SX = 0 cho mọi mã PO SX < 50% ca, kể cả mã đã xếp máy; VD `GH61-18106B` (PO SX 1.118, nửa ca 1.309, A-05 đang chạy) chỉ hiện PO SX "–", không phân biệt được.
**Nội dung**:
- `PlanShift.cs`: chỉ bỏ PO SX khi mã không xếp máy ca nào trong tuần hiện tại; có xếp máy thì giữ PO SX thật, thông báo nhập thêm "giữ k mã PO SX < x% ca có xếp máy". `PlanWeek.cs`: cột `PoSmall`. `oee-shothour.js`: nhãn cam ở bảng Tiến độ (máy tính + điện thoại), tìm kiếm, xuất file. `SysSettings.cs`: mô tả `poSxMinShiftPct`.
- Grafana `05-andon-tv.json` (script `TaoDashboardAndon.ps1`): cột Mã hàng thêm "· PO < ½ ca" chữ cam.
- Ảnh hưởng: các mã này được cộng lại vào tổng PO SX; luật OEE `oeeSkipPoDone` lấy mốc PO SX thật thay cho tổng KH ca.
**Kiểm tra**: mẫu + ảnh sau sửa anh Sơn duyệt; nhập bản sao KHSX thật vào MES_THU: chỉ `GH61-18106B` đổi (0 → 1.118); kịch bản `TienDo_PoNho.mjs` 1366 / 1280 / 375 đạt; ChayKiemTra analysis, overview, oee × 3 cỡ 0 lỗi; Andon xem trước cổng 3099 đạt. Bản thật: nhập KHSX "PO SX 39 mã, giữ 1 mã PO SX < 50% ca có xếp máy", PlanNowSnap có PO 1.118. Chưa thử bằng số thật: mã dưới ngưỡng không xếp máy (tuần này không có); chưa so OEE trước / sau. **ĐÃ CÀI 16/12 09:55**. Quay lại: `Backup\2026-12-16c_po_nho_co_xep_may_20261216_095544\Web` + `Grafana\05-andon-tv.json` cùng thư mục.

## 2026-12-16 (b) – Trợ lý AI: tên thông số theo màn hình FANUC, bỏ thông số chạy tay, bôi đậm tên thông số, chỉ phân tích lúc máy ra shot (gói `2026-12-16b_agent_ten_thong_so`, Web + SQL 116 + MesAgent)
**Lý do**: anh Sơn đọc báo cáo A-12 – "vị trí trước định lượng" khó hiểu (trên máy là B.đầu đùn), "làm nguội" phải là "làm mát", áp lưng tay chỉ có tác dụng khi chạy manual nên bỏ khỏi báo cáo, tên thông số cần bôi đậm.
**Nội dung**:
- `thuat_ngu.py`: `CoolTime` = Thời gian làm mát; `boi_dam_thong_so()` tự bọc `**…**` quanh tên thông số (ALERT + TASK_SNAPSHOT; tiêu đề, tin Kakao, giao ca giữ chữ thường); 2 luật văn phong mới. `db_queries.py`: nhãn xu hướng lấy theo `thuat_ngu.py` thay cho tên cũ trong DB; bỏ `ManBackPress`, `ManRecPos`, `ManScrewRpm` khỏi dữ liệu đổi thông số đưa cho Agent (không đổi luật bỏ qua cảnh báo trôi). `tools.py`, `watcher.py`: áp dụng bôi đậm.
- **Chỉ phân tích khi có shot** (anh Sơn 16/12): `Database/116_AgentXuHuongKhiCoShot.sql` – hàm `fn_AgentProcessTrendRun` bỏ số đo lúc máy dừng (> 5 phút không shot), bỏ 5 shot đầu sau khi chạy lại, nền < 15 số đo thì không kết luận; `db_queries.py`, `watcher.py`, `runner.py`, `config.py` gọi hàm mới (hàm cũ giữ nguyên). Cảnh báo A-12 07:23 16/12 (đệm +29%) là báo nhầm: 2 shot khởi động 06:46–06:47 có đệm −0,01 kéo nền xuống, từ 06:48 đệm đứng 8,8–8,9 mm.
- Web: `downtime-handover.js` `hoRich()` hiện chữ đậm ở thẻ cảnh báo + việc theo dõi (không dùng innerHTML); `Notify.cs` gỡ `**` khỏi thông báo đẩy.
**Kiểm tra**: build MesWeb + `node --check` đạt; `test_ten_thong_so` (mới), `test_p2_an_toan` 6/6, `test_p3` 7/7, `test_p4` 13/13, `test_process_drift` 14/14, `test_dedup_replay`, `test_self_audit` đạt; đọc thử dữ liệu thật A-12: không còn áp lưng tay, nhãn B.đầu đùn; trang `handover` trên MES_THU. SQL 116 cài thử MES_THU 2 lần, self-test đạt; phát lại 24 giờ số liệu thật (mỗi 90 phút): lượt vượt ngưỡng 26 → 12, A-12 lúc 07:23 không còn báo; quét toàn xưởng ~0,5 s. **ĐÃ CÀI 16/12 09:00**, `InjectionMES_AgentWorker` khởi động lại 09:01, đợt quét đầu không lỗi; chưa có cảnh báo thật nào do bản mới viết.
**Quay lại**: `Backup\2026-12-16b_agent_ten_thong_so_20261216_090052\Web` + `git revert` + khởi động lại `InjectionMES_AgentWorker`; hàm SQL 116 để lại không ảnh hưởng.

## 2026-12-16 (a) – Tổng quan: dải ô tổng trên máy tính gọn, hết chồng số (gói `2026-12-16a_tong_quan_dai_o_may_tinh`)
**Lý do**: anh Sơn yêu cầu sửa giao diện máy tính cho đẹp và gọn – ô đôi bị ép 150 px nên "112%" chồng sang ô PO SX, "Mất kết nối" xuống 2 dòng làm cả hàng cao lên.
**Nội dung**: `app.css` thêm khối `@media (min-width: 761px)` cho `.summary.ovsum`: thẻ rộng theo nội dung (thay lưới chia đều), chữ số 27 → 24 px, hàng thấp hơn. Điện thoại giữ nguyên.
**Kiểm tra**: mẫu trước / sau anh Sơn duyệt; trang mẫu dùng `app.css` thật, số giả dài nhất ở 761 / 1280 / 1366 / 1920: 0 ô tràn, không cuộn ngang; chỉ giao diện → không chạy MES_THU (ngoại lệ 09/12). **ĐÃ CÀI 16/12 08:23**. Quay lại: `Backup\2026-12-16a_tong_quan_dai_o_may_tinh_20261216_082344\Web`.

## 2026-12-15 (r) – Tổng quan: gộp ô Đang chạy + Dừng thành thẻ đôi Chạy | Dừng (gói `2026-12-15r_tong_quan_gop_chay_dung`)
**Lý do**: anh Sơn yêu cầu gộp thẻ máy chạy và dừng thành 1 khung, cùng kiểu thẻ Lỗi | Mất kết nối.
**Nội dung**: `app.js` (`draw` – ô tổng Tổng quan) → thẻ `.sbox.dual` Chạy | Dừng, bấm từng nửa lọc máy như cũ (`stFilter`), viền trái xanh khi có máy chạy, vàng khi không; vẽ chung một đoạn với thẻ Lỗi | Mất kết nối.
**Kiểm tra**: mẫu máy tính + 375 anh Sơn duyệt; `node --check app.js` OK; chỉ giao diện → không chạy MES_THU (ngoại lệ 09/12). **ĐÃ CÀI 15/12 23:13**. Quay lại: `Backup\2026-12-15r_tong_quan_gop_chay_dung_20261215_231347\Web`.

## 2026-12-15 (q) – Hoạt động máy: nút Đổi mã hàng + icon các nút thẻ máy (gói `2026-12-15q_nut_doi_ma_hang`)
**Lý do**: anh Sơn cần đổi mã hàng của khuôn đang lắp (đổi màu, khuôn giữ nguyên) ngay trên thẻ máy; các nút cần icon đẹp, đúng nghĩa.
**Nội dung**: `app.js` thẻ máy (trang Hoạt động máy) thêm nút **Đổi mã hàng** (icon `tags`, cần quyền tạo Thay khuôn + máy đang lắp khuôn) mở hộp thoại Mã đang chạy có sẵn `runItemDialog` (`/api/runitem`, bảng `MachineItemRun`; chỉ chọn mã đã gắn khuôn qua KHSX); icon Tabler: Thay khuôn `replace`, Nhập shot khuôn `numbers`, Lịch sử nhập shot `file-digit`, Lý do dừng `player-pause`, Lịch sử thay khuôn `history`, Tra cứu thông số `adjustments-horizontal`. `huongdan.html` mục nút nhanh thêm Đổi mã hàng. Không ghi MoldChange (tránh sai SMED / shot khuôn).
**Kiểm tra**: mẫu ảnh anh Sơn duyệt; `node --check` đạt; chỉ giao diện nên không chạy MES_THU (ngoại lệ 09/12). **ĐÃ CÀI 15/12 22:41**. Quay lại: `Backup\2026-12-15q_nut_doi_ma_hang_20261215_224110\Web`.

## 2026-12-15 (p) – Tổng quan: gộp ô Lỗi | Mất kết nối thành thẻ đôi (gói `2026-12-15p_tongquan_the_doi_loi_mkn`)
**Lý do**: anh Sơn yêu cầu gộp 2 ô tổng Lỗi và Mất kết nối thành một thẻ đôi cho gọn hàng ô tổng.
**Nội dung**: `app.js` (`draw` – ô tổng Tổng quan) → thẻ `.sbox.dual` 2 nửa Lỗi | Mất kết nối, bấm từng nửa lọc máy như cũ (`stFilter`), nhãn cho xuống dòng (không cắt chữ trên điện thoại), viền trái đỏ khi có máy lỗi, xám khi không; `app.css` → `.sbox.dual .half.on` (nửa đang lọc nền xanh).
**Kiểm tra**: mẫu 1366 + 375 anh Sơn duyệt (chọn cho xuống dòng); `node --check app.js` OK; chỉ giao diện → không chạy MES_THU (ngoại lệ 09/12). **ĐÃ CÀI 15/12 22:22**. Quay lại: `Backup\2026-12-15p_tongquan_the_doi_loi_mkn_20261215_222213\Web`.

## 2026-12-15 (o) – Shot khuôn: nhập số khi xác nhận dòng chưa có số + thẻ chia đôi Thiếu shot | Chờ duyệt (gói `2026-12-15o_shot_khong_so`, chỉ Web)
**Lý do**: anh Sơn chốt 15/12/2026 – có 6 dòng `MoldCounter` có ảnh bộ đếm nhưng `CounterValue` NULL (vd Id 668: lắp khuôn, có ảnh, tích về 0, không số → Quản trị xác nhận "Lần đọc trước ghi nhầm" mà không có ô nhập số); lắp khuôn vẫn cho để trống số nhưng cần tách rõ thẻ "Chưa chụp shot" và "Chờ xác nhận" trên Tổng quan.
**Nội dung**:
- `MoldShot.Readings.cs`: `ApplyValueEdit` cho phép nhập bổ sung dòng `CounterValue` NULL; `Confirm` nhận thêm `value` (bắt buộc khi dòng `IsReset` chưa có số), gọi `ApplyValueEdit` trước khi xác nhận để logic "Lần đọc trước ghi nhầm" chạy đúng (lắp khuôn vẫn cho để trống số).
- `app.js` (`drawExtras`): gộp 2 thẻ `Thiếu shot` và `Shot chờ duyệt` ở Tổng quan thành 1 thẻ chia đôi `Thiếu shot` | `Chờ duyệt` (mỗi nửa bấm điều hướng riêng) để tránh nhầm thiếu shot với chờ xác nhận.
- `js/moldshot-qr.js`: `confirmReading` thêm ô `Số đếm shot` khi `CounterValue` NULL và luôn hiện nút **Xem ảnh** khi có ảnh; bảng lịch sử khuôn hiện nút **Nhập số** (Quản trị) cho dòng chưa có số (trừ `Khuôn tháo shot` / `Shot hỏng`), `editValue` hỗ trợ tiêu đề/ghi chú khi chưa có số.
- `huongdan.html`: cập nhật hướng dẫn nhập số cho dòng chưa có số và thẻ chia đôi ở Tổng quan.
**Kiểm tra**: build MesWeb + `node --check` đạt; ChuTrinh `overview,moldshot` 3 cỡ – 0 lỗi (MES_THU); cài 15/12/2026 22:14, MesWeb chạy lại, dịch vụ ổn.
**Quay lại**: `Backup\2026-12-15o_shot_khong_so_20261215_221407\Web`; không có SQL.

## 2026-12-15 (n) – Shot khuôn: gắn cố định serial QR bộ đếm với khuôn, cảnh báo khi lệch (gói `2026-12-15n_serial_bo_dem_khuon`, Web + SQL 115)
**Lý do**: anh Sơn chốt 15/12/2026 – gắn cố định serial QR bộ đếm shot (tem `CSC…`) cho từng khuôn (1 serial chỉ 1 khuôn) để phát hiện chụp nhầm khuôn / đổi bộ đếm; chỉ Quản trị mới được đổi hoặc gỡ.
**Nội dung**:
- `Database/115_SerialBoDemKhuon.sql` (`THU_TU_CAI_DAT.txt`): thêm `dbo.Mold.CounterSerial / CounterSerialBy / CounterSerialAt` (1 serial – 1 khuôn kiểm ở MesWeb, không dùng filtered index vì sqlcmd bộ cài không có `-I`), cột `dbo.MoldCounter.SerialMismatch` (không cần GRANT mới).
- `MoldShot.Readings.cs`: thêm `HasSerialColumns()`, `Pending.SerialQr`; lần chụp đầu có tem QR bộ đếm đọc bằng jsQR (`SerialQr = 1`, `^CSC[A-Z0-9]{4,}$` – không lấy serial AI đoán) tự gắn cho khuôn nếu chưa có và serial chưa thuộc khuôn khác; nếu lệch với khuôn hoặc đang thuộc khuôn khác vẫn ghi bình thường và đánh dấu `SerialMismatch = 1`.
- `MoldShot.cs`: route `POST /api/moldshot/{mold}/counterserial` (Role.Admin) để gắn/đổi/gỡ (`serial` rỗng = gỡ, kiểm tra trùng 409, định dạng 400); `/api/moldshot` trả thêm `MoldCounterSerial`; `/api/moldshot/{mold}/history` và `/api/moldshot/log` trả thêm `SerialMismatch`. `Api.cs`: lookup `molds` trả thêm `CounterSerial`.
- `js/moldshot-qr.js`: `analyzeCounter` đọc `CounterSerial` từ `state.lookups.molds`, ưu tiên cảnh báo lệch serial/thuộc khuôn khác hơn cảnh báo lóa; `photoPicker` gửi `SerialQr = 1` chỉ từ jsQR; hộp lịch sử khuôn hiện serial ở tiêu đề, nút **Gắn/Đổi bộ đếm** (Quản trị), dấu `⚠ lệch bộ đếm` ở dòng đọc & tab lịch sử nhập. Cập nhật `huongdan.html`, `TINH_NANG.md`.
**Kiểm tra**: build MSBuild + `node --check` đạt; SQL 115 chạy thử `MES_THU` 2 lần đạt; ChuTrinh trang `moldshot` 3 cỡ – 0 lỗi; cài 15/12/2026 21:58, MesWeb chạy lại, web 8080 trả 200, Health DB/Collector ok. Chưa nạp serial ngược từ dữ liệu cũ (nhiễu) – serial tự gắn dần khi chụp.
**Quay lại**: `Backup\2026-12-15n_serial_bo_dem_khuon_20261215_215800\Web`; SQL chỉ thêm cột/index mới, không ảnh hưởng dữ liệu cũ.

## 2026-12-15 (m-2) – Trợ lý AI: nhiệt Sumitomo so nhiệt cài đặt, tách thẻ alarm nghiêm trọng theo loại, tin kỹ thuật chỉ cho Quản trị (gói `2026-12-15m_tin_ky_thuat_quan_tri`, Web + MesAgent)
**Lý do**: anh Sơn – 3 lỗi tìm thấy khi rà câu chữ: (1) nhiệt thực Sumitomo (TempH30x) không được so với nhiệt cài đặt khi xét trôi; (2) thẻ alarm A-24 lẫn 2 alarm (APC 13:32 và POWER_PHASE 16:39) – Kakao vẫn giữ tin cũ; (3) tin kỹ thuật (CODE_FIX, DREAM_ERR, AI_FAIL) hiện chung với tin xưởng.
**Nội dung**:
- `watcher.py`: `_SUMI_TEMP_SETPOINT` (H305→N1, H304→N2, H303→N3, H302→N4, H301→N5, H306→Nozzle, H307→Hopper, TempMold1/2→TempMoldSet1/2) + `_drift_setpoint_name()` dùng chung cho so cài đặt và lọc "trôi do chỉnh setting"; bỏ so khi cài đặt ≤ 0 (vùng tắt Sumitomo gửi -0,01/0); `_DRIFT_RELATED_DEFAULT` thêm tempn4, tempn5. `test_process_drift.py` thêm 3 ca Sumitomo.
- Alarm nghiêm trọng: `runner.py` lấy loại alarm của lượt (nhiều loại khác nhau → không ép); `tools.py` ép khóa `CRITICAL_ALARM|<máy>|<loại>`; `db_outbox.merge_open_alert_by_group` gộp theo khóa chính xác (tham số `dedup_exact`) và cập nhật luôn `KakaoText` (giá trị mới hoặc NULL).
- `AgentApi.cs`: hằng `TechOutboxCond` (`ISNULL(DedupKey,'') LIKE CODE_FIX% / DREAM_ERR% / DREAM_FAIL% / AI_FAIL%`); `Badge`, `Dashboard` ẩn tin kỹ thuật với người dưới Quản trị; `OutboxAck`, `Feedback` chặn 403. `Notify.cs`: rule `AGENT_ALERT` bỏ tin kỹ thuật (không chuông / Push cho trưởng ca, kỹ thuật).
**Kiểm tra**: `py_compile`; `test_process_drift` 14/14, `test_dedup_replay` 0 lặp, `test_p3` 7/7, `test_p4` 13/13; review mes-reviewer (Python) – đã sửa góp ý lượt gom nhiều loại alarm; MSBuild 0 lỗi; dữ liệu thật 14 ngày: lọc ẩn đúng 5 tin kỹ thuật, giữ 210 cảnh báo + 21 giao ca + 29 việc (DedupKey NULL không bị loại); MES_THU: Quản trị thấy tin kỹ thuật thử, Trưởng ca không thấy (huy hiệu 11 → 10), đã trả tài khoản thử về Admin + xóa tin thử; KiemTra handover 3 cỡ 0 lỗi. Chưa thử trực tiếp lệnh chặn 403 (gọi sai đường dẫn API thử). **ĐÃ CÀI 15/12 17:18** (ChuTrinh -Cai + khởi động lại `InjectionMES_AgentWorker`). Lưu ý: thẻ alarm cũ đang mở theo khóa cũ có thể sinh thêm 1 thẻ mới một lần.
**Quay lại**: `Backup\2026-12-15m_tin_ky_thuat_quan_tri_*\Web` + `git revert` commit này + khởi động lại `InjectionMES_AgentWorker`.
## 2026-12-15 (m-1) – Trợ lý AI: câu chữ thông báo theo cách nói của xưởng + biết hãng máy (chỉ MesAgent, không gói CapNhat)
**Lý do**: anh Sơn – tin cảnh báo của Trợ lý AI lẫn mã tiếng Anh (PROCESS_DRIFT, DriftPct, ShotCount, StdCycle…), từ lạ ("trôi", "cửa sổ 2h"), lẫn mã màn hình Sumitomo với tên FANUC. Chốt: Sumitomo dùng CHUNG tên thông số với FANUC, không ghi mã S303/T302/H30x.
**Nội dung**:
- `src/MesAgent/agent/thuat_ngu.py` (mới): `hang_may()` suy hãng từ `TemplateCode` (ROBOSHOT-S2000I → FANUC, SUMITOMO-III → Sumitomo, MOXA-E2210 → máy Moxa); `ten_tham_so()` + bảng ~160 tên thông số tiếng Việt (nhiệt thực Sumitomo H305…H301 quy về N1…N5, H306 đầu vòi, H307 nước họng liệu); `khoi_van_phong()` – luật văn phong chèn vào system prompt mọi sự kiện: tiêu đề `<Máy> (<hãng>): …`, nội dung 3 dòng Tình hình / Số liệu / Việc cần làm, cấm mã sự kiện / tên biến / IP / DI / mã lý do, OEE ghi rõ chạy máy – tốc độ – chất lượng.
- `runner.py`: payload thêm `hang_may`, nối khối văn phong vào prompt, gợi ý trực ca thêm câu văn phong; tin "vẫn dừng" dùng tên lý do. `watcher.py`: tin chỉnh thông số (PARAM_DIFF) dùng tên tiếng Việt + hãng, payload trôi/chỉnh thêm `TenThongSo`. `tools.py`: `[open]/[monitoring]` → `[Đang mở]/[Đang theo dõi]`. `worker.py`: "Mã sự kiện".
- Chỉ thị `MesAgent/memory/instructions/` (`alert_policy.md`, `live_policy.md`, `shift_handover.md`) + bản mẫu `init_memory.py` cùng nội dung. Không đổi logic, ngưỡng, `dedup_key`.
**Kiểm tra**: `py_compile`; `test_process_drift` 11/11, `test_dedup_replay` 0 lặp, `test_p3` 7/7, `test_p4` 13/13; không nhãn nào còn mã Sumitomo; review độc lập (mes-reviewer) – không đổi logic. **ĐÃ CÀI 15/12 17:08** (MesAgent chạy thẳng từ `src`, khởi động lại `InjectionMES_AgentWorker`). Chưa có tin mới phát ra sau cài để xem văn phong thật.
**Quay lại**: `git revert` commit này + chép lại chỉ thị cũ (sao lưu `Backup\2026-12-15m_agent_cau_chu\instructions`) + khởi động lại `InjectionMES_AgentWorker`.

## 2026-12-15 (l) – Shot khuôn: xác nhận "Lần đọc trước ghi nhầm" không cần số đục + Quản trị sửa số đọc (gói `2026-12-15l_sua_so_dem_khuon`, chỉ Web)
**Lý do**: anh Sơn – số đếm nhỏ hơn lần trước bị chặn lưu (đúng), nhưng khi lần đọc trước bị ghi sai thì chỉ còn cách tích "Bộ đếm về 0", Quản trị lại bị bắt nhập số đục → kẹt / cộng dồn sai.
**Nội dung**:
- `MoldShot.Readings.cs` `Confirm`: dòng về 0 có thêm lý do **"Lần đọc trước ghi nhầm"** – không cần số đục; dòng chuyển `IsReset = 0`; nếu số lần này < lần đọc trước thì lần đọc trước bị loại khỏi tính shot (`CounterValue = NULL`, `Deviation = NULL`, số cũ ghi vào `Note` + AuditLog, ảnh giữ nguyên) – trong 1 transaction. Lý do "Bộ đếm về 0" giữ nguyên luồng bắt số đục.
- API mới `POST /api/moldshot/reading/{id}/value` (Quản trị): sửa số một lần đọc, kiểm biên lần trước / lần sau, bắt lý do, ghi `Note` + AuditLog. Ghi chú dòng đọc > 300 ký tự giữ phần mới nhất.
- `js/moldshot-qr.js`: hộp xác nhận dòng về 0 chọn lý do (chọn ghi nhầm thì ẩn số đục); nút **Sửa số** (Quản trị) trong lịch sử khuôn.
- `huongdan.html`, `TaiLieu/KienTruc/LOGIC_TINH_TOAN_HIEU_SUAT_VA_CHISO.md` (mục Xác nhận bộ đếm về 0); kịch bản thử `CongCu/MayChuThu/KichBan/sua_so_dem_khuon.mjs`.
**Kiểm tra**: build MesWeb, `node --check`; MES_THU: kịch bản sửa số (trùng / thiếu lý do → 400, sửa → 200, trả lại → 200) + xác nhận ghi nhầm (200, dòng mới IsReset = 0 Confirmed, lần trước `CounterValue = NULL` có ghi chú "Số sai") ĐẠT, dọn dữ liệu thử; KiemTra moldshot 3 cỡ 0 lỗi; ChuTrinh -Cai ĐẠT, dịch vụ chạy.
**Quay lại**: `Backup\2026-12-15l_sua_so_dem_khuon_20261215_165147\Web` (bản Web trước gói); không có SQL.

## 2026-12-15 (k) – OEE: máy không KHSX chạy ít = chạy thử, không tính OEE (gói `2026-12-15k_oee_may_khong_kh_chay_thu`, SQL 114)
**Lý do**: anh Sơn – B-03 lắp khuôn F981 (không có KHSX) thử khuôn 44 shot / 13 phút vẫn bị tính OEE 6,1% (luật 108 chỉ bỏ máy không KHSX khi hoàn toàn không chạy).
**Nội dung**: `114_OeeMayKhongKhChayThu.sql` – `usp_CalcOeeShift` (chép 113): máy không KHSX trong ca chỉ `IsActivePlan = 1` khi `Shots >= oeeNoPlanMinShots` (mặc định 100) VÀ `RunSec >= oeeNoPlanMinMin` phút (mặc định 30); thiếu 1 trong 2 → OEE trống (shot / sản lượng vẫn ghi); 0 = bỏ qua ngưỡng. `SysSettings.cs`: 2 cài đặt mới nhóm Lịch / OEE. `99_SelfTest.sql`: phần giờ nghỉ KHONGKH tạm đặt 2 ngưỡng = 0 (máy thử ít shot).
**Kiểm tra**: MES_THU tính lại 14–15/12 so trước/sau: chỉ đổi B-03 ca ngày 15/12 (44 shot, 6,1% → trống), A-07 ca ngày 15/12 (2 shot), A-15 ca ngày 14/12 (98 shot / 43 phút – chu kỳ dài, chú ý ngưỡng shot); SQL 114 chạy 2 lần, SelfTest TẤT CẢ ĐỀU ĐÚNG. Lưu ý: B-03 ca đêm 14/12 (363 shot / 2,4 giờ khuôn F981) vượt ngưỡng nên vẫn tính OEE. **ĐÃ CÀI 15/12 15:39**. Quay lại: `Backup\2026-12-15k_oee_may_khong_kh_chay_thu_20261215_153920\Web` (SQL: chạy lại 113_OeeTheoPoSx.sql).

## 2026-12-15 (j) – PO Sản xuất thay PO tuần ở tiến độ + luật OEE; PO SX < 50% ca thì không chạy mã (gói `2026-12-15j_po_san_xuat`, SQL 112, 113)
**Lý do**: anh Sơn yêu cầu – file KHSX sheet "Lệnh SX" có cột "Sản xuất" (= kế hoạch sản xuất tuần); "PO WEEK SHORT" chỉ là kế hoạch giao hàng. Dùng PO SX thay PO tuần ở mọi chỗ, nhãn "PO SX"; tổng PO SX cả tuần < 50% sản lượng 1 ca thì tuần đó coi như không chạy mã.
**Nội dung**:
- `112_PoSanXuat.sql`: thêm `dbo.PlanWeekPo.PoProdQty`; `fn_PlanShiftProgress` trả `PoWeek = NULLIF(PoProdQty,0)` và tạo dòng PoOnly (tự chia KH) theo PO SX.
- `113_OeeTheoPoSx.sql`: `usp_CalcOeeShift` chép 110, mục tiêu "xong PO" (`#wk_target`, `oeeSkipPoDone`) theo PO SX.
- `PlanShift.cs` / `PlanShift.Sync.cs`: dò cột theo tiêu đề "Sản xuất", làm tròn AwayFromZero, trùng mã lấy max; luật ngưỡng `poSxMinShiftPct` (cài đặt mới, mặc định 50%, 0 = tắt) đặt PoProdQty = 0 khi < % × (1 day working ÷ 2); thông báo nhập "PO SX n mã (bỏ m mã PO SX < x% ca)". PO tuần (`PoQty`) vẫn lưu, lịch sử PO_CHANGE vẫn theo PO tuần.
- `PlanSnap.cs`, `PlanNow.cs`: PO lấy `PoProdQty` (giữ tên trường `PoWeek`/`wkPo`/`poWeek`).
- `app.js`, `js/oee-shothour.js`, `SysSettings.cs` (`oeeSkipPoDone`): nhãn "PO SX".
- Grafana `05-andon-tv.json` (script `TaoDashboardAndon.ps1`) + `00-so-do-xuong.json` (sửa tay nhãn – script `TaoDashboardSoDo.ps1` đang lệch panel 17 PIC so với JSON, KHÔNG chạy lại script khi chưa đồng bộ).
- Cấu hình bản thật: `khsxFile` đổi từ thư mục `D:\MES_KHSX` sang đúng file `D:\MES_KHSX\Kế hoạch 2026 V1.xlsx` (thư mục có BOM.xlsx / Tồn kho.xlsx mới hơn → MES đọc nhầm, không nhập kế hoạch từ chiều 14/12). Đổi tên file KHSX thì phải sửa cài đặt này.
**Kiểm tra**: MES_THU: SQL 112/113 chạy 2 lần, SelfTest TẤT CẢ ĐỀU ĐÚNG (PoWeek = PO SX), nhập bản sao KHSX thật: PO SX khớp ô GR (19.562,26→19.562), 1 mã dưới ngưỡng bị loại, snapshot / fn / API lệch 0; `usp_CalcOeeShift` chạy được; ChayKiemTra overview, analysis 2 trang × 3 cỡ 0 lỗi; kịch bản `TongQuan_TienDo.mjs` 1366 + 375 đạt. Review độc lập 2 vòng. Bản thật: 15:02 nhập KHSX "PO tuần 42 mã, PO SX 38 mã (bỏ 1 mã PO SX < 50% ca)", PlanNowSnap 38 mã, ảnh Andon TV đã gửi. **ĐÃ CÀI 15/12 14:51**. Quay lại: `Backup\2026-12-15j_po_san_xuat_20261215_145120\Web` (SQL: chạy lại 60_PoTuan.sql + 110_OeeBoMayXongPo.sql).

## 2026-12-15 (i) – OEE bỏ thời gian máy đứng sau khi xong PO tuần + nối lại usp_CalcOee (gói `2026-12-15i_oee_bo_may_xong_po`, SQL 110)
- **Nguyên nhân:** máy đã đủ PO tuần mà đứng chờ vẫn bị tính `PlannedSec`, OEE 0% (VD máy 16 khuôn 218 đứng 3 ca). Đồng thời phát hiện Collector/Web gọi `dbo.usp_CalcOee` (bản 70), còn gói 78 và 108 sửa `dbo.usp_CalcOeeShift` mà không ai gọi → luật bật máy sớm (78) và bỏ máy không KHSX (108) chỉ có hiệu lực ở các lần tính lại tay, Collector 5 phút/lần ghi đè bằng luật cũ.
- **Nội dung:** `Database\110_OeeBoMayXongPo.sql`: `usp_CalcOee` thành lớp gọi `usp_CalcOeeShift` (bổ sung `keepEventDays`, bỏ ca chưa bắt đầu, 1 applock). Luật mới: mục tiêu tuần = `PlanWeekPo.PoQty` (không có PO → tổng KHSX tuần), sản lượng chia theo mã như `fn_PlanShiftProgress`, khuôn xong PO khi TẤT CẢ mã đủ; thời gian đứng sau lúc xong (trừ giờ nghỉ, chưa có lý do kế hoạch) → dừng kế hoạch; xong trước đầu ca và không chạy → OEE trống. Công tắc `oeeSkipPoDone` (mặc định bật, nhóm Lịch). `99_SelfTest.sql` kịch bản 7 tắt `oeeSkipNoPlan` để vẫn kiểm riêng lịch làm việc.
- **Đã kiểm (MES_THU, 12–15/12):** máy 16 3 ca 0% → trống; máy 15, 25 ca 1 15/12 0% → trống; máy 25 ca 2 14/12 54% → 88%, máy 15 42% → 89%; máy chạy bình thường không đổi; tắt công tắc = luật 108. OEE TB xưởng ca 1 14/12 43% → 63%. Thời gian 2 ngày ~12 s, 30 ngày ~24 s. Review mes-reviewer đạt. Self-test MES: TẤT CẢ ĐỀU ĐÚNG.
- **Còn biên:** khuôn đầu ca đã xong PO, giữa ca đổi khuôn chưa xong mà máy đứng cả ca → OEE trống thay vì 0% (hiếm).
- **Hoàn nguyên:** tắt `oeeSkipPoDone`; hoặc chạy lại `Database\70_ApplockOeeVaTuNoi.sql` (trả `usp_CalcOee` cũ) rồi tính lại OEE.
- **Đã cài:** 2026-12-15 13:03 – THÀNH CÔNG; SQL 110 đã chạy, MesCollector + MesWeb Running; đã chạy `usp_CalcOee` 12–15/12 (10 s), kết quả khớp MES_THU.
- **Backup:** `C:\InjectionMES\Backup\2026-12-15i_oee_bo_may_xong_po_20261215_130326`

## 2026-12-15 (h) – Shot khuôn: PM chỉ tính theo bộ đếm có ảnh (gói `2026-12-15h_pm_chi_bo_dem`, SQL 111)
**Lý do**: PM khuôn chỉ tính theo bộ đếm khuôn có ảnh xác nhận, không dùng shot máy (khuôn SM-F971U REAR MAIN BTM #8 báo quá hạn PM sai do đoạn shot máy 4 khai báo sai khuôn 17/11–28/11).
- Sửa view `dbo.vw_MoldShotStatus` (`Database/111_PmChiBoDem.sql`): shot PM chỉ tính theo chuỗi số đọc bộ đếm có ảnh (OK/Confirmed); mốc = lần PM gần nhất hoặc lần đọc có ảnh đầu tiên; đoạn số đọc lỗi tính 0 (đếm `PmBadSegments`); bỏ shot máy (`PmMachineShots` = 0), bỏ ước tính sau lần đọc cuối.
- Khuôn chưa có phiếu PM lấy mốc là lần đọc có ảnh đầu tiên; % PM chỉ tăng khi nhập số đọc mới.
- Kết quả: F971U REAR MAIN BTM #8 135% → 67%, X526B BRACKET FRONT #8 86% → 21%; self-test (f) cập nhật số kỳ vọng.
- Cài 15/12/2026 12:57 (chỉ SQL, không đổi C#/JS). Backup: `C:\InjectionMES\Backup\2026-12-15h_pm_chi_bo_dem_20261215_125707`.

## 2026-12-15 (g) – Agent tự sửa BL-11: đếm CheckSheet trong báo cáo ca (gói `2026-12-15g_agent_fix_bl11`)
**Lý do**: Agent tự sửa – Quản trị đồng ý cài. Log Web lặp `[WARN] Api.Downtime: lỗi đếm CheckSheet – Invalid column name 'Result'` khi mở báo cáo chưa gán lý do theo ca.
**Nội dung**: `src/MesWeb/Api.Downtime.cs:150,152` – đếm NG theo `vw_CsResultFlat.Status = 'NG'`; đếm thiếu theo `vw_CsSlotFlat.FilledAt IS NULL AND NotApplicable = 0` và đã quá `DueAt + GraceMin` (bỏ cột `Result` / `IsDone` không tồn tại). Nhánh `agent-fix/BL-11`.
**Kiểm tra**: MSBuild đạt, `node --check` đạt; MES_THU `#downtime` 3 cỡ 0 lỗi. Gói chỉ Web. **ĐÃ CÀI 15/12 12:48**. Quay lại: `Backup\2026-12-15g_agent_fix_bl11_20261215_124849\Web` (`CongCu\QuayLaiGoi.ps1 -Goi 2026-12-15g_agent_fix_bl11`).

## 2026-12-15 (f) – Tổng quan: đủ PO tuần → dòng "PO tuần" màu xanh (gói `2026-12-15f_tongquan_po_xanh`)
**Lý do**: anh Sơn yêu cầu – máy đã chạy đủ PO tuần của mã đang lắp thì dòng PO tuần không còn xám.
**Nội dung**: `app.js` (thẻ máy Tổng quan, dòng `line dim`) → tô `var(--run)` khi đã SX ≥ PO tuần (`poShort = 0`); Lỗi / Mất kết nối giữ màu trạng thái.
**Kiểm tra**: chỉ giao diện – mẫu trước/sau anh duyệt + `node --check` OK. **ĐÃ CÀI 15/12 12:33**. Quay lại: `Backup\2026-12-15f_tongquan_po_xanh_20261215_123308\Web`.

## 2026-12-15 (e) – Báo lỗi: Đề xuất sửa của Claude + Agent tự sửa lỗi code (gói `2026-12-15e_bao_loi_de_xuat_sua`)
- **Lý do:** anh Sơn 15/12/2026 – làm bước 2 và 3 của `KeHoach\KE_HOACH_AGENT_TU_SUA.md` (bước 1 tự kiểm đã có; hồ sơ duyệt rồi không ai xử lý). Chốt: chỉ xử lý hồ sơ agent đã **Duyệt**; phạm vi sửa `src/MesAgent` + `src/MesWeb`.
- **Web (gói):** `BugReport.cs` – danh sách trả thêm `FixPlan`, `FixBranch`, `InstalledAt`, `InstalledCommit`; review thêm `approve_fix` → `DongYCai`, `reject_fix` → `TuChoi` (chỉ khi `ChoCai`, sai trạng thái 409, từ chối bắt buộc ghi chú). `app.js` (`pageBugs`) – 4 trạng thái mới, khối "Đề xuất sửa của Claude" + nút Đồng ý cài / Từ chối đề xuất (Admin); `app.css` `.dialog .fixplan`.
- **Công cụ (không cài):** skill `.claude/skills/agent-tu-sua/` (tác vụ định kỳ 30 phút trong app Claude: theo dõi sau cài → cài hồ sơ đã đồng ý → sửa 1 hồ sơ đã duyệt trong worktree `agent-fix/BL-<Id>`); `CongCu\QuayLaiGoi.ps1` (trả Web về `Backup\<gói>_*`); `MayChuThu.ps1` lấy bản build của worktree; kịch bản `KichBan\BaoLoi_DeXuatSua.mjs`.
- **Kiểm tra:** MSBuild 0 lỗi, `node --check` đạt; MES_THU `#bugs` 3 cỡ 0 lỗi; API 5 trường hợp (đồng ý, từ chối, sai trạng thái 409, thiếu lý do 400, bấm lặp 409) đạt; hộp đề xuất 1366/375 không tràn; `QuayLaiGoi.ps1 -ThuKhongChep` đạt. Chưa chạy thật trọn vòng cài → hoàn tác trên bản thật. Gói chỉ Web. **ĐÃ CÀI 15/12/2026 11:15**. Quay lại: `Backup\2026-12-15e_bao_loi_de_xuat_sua_20261215_111539\Web`.

## 2026-12-15 (d) – Báo cáo shot UIL: file xuất chỉ giữ khuôn KB (gói `2026-12-15d_UilChiKhuonKB`)
- **Lý do:** anh Sơn 15/12/2026 – đã nạp file gốc UIL mới (`2026-12-14__Deflashing_Shot_Total.xlsx`, ~2 253 khuôn mọi nhà cung cấp); file gửi khách chỉ để lại các khuôn KB đang có, các khuôn khác bỏ đi.
- **Nội dung:** `ShotReport.Formats.cs` – `UilKeepKb` / `UilFilterSheet`: sheet `RUBBER,INECTION` giữ dòng tiêu đề + dòng Location = KB, XÓA hẳn dòng khác và đánh lại số dòng; sheet `Theo dõi PM`, `Sheet2` giữ dòng có Asset của KB; đổi công thức dùng chung thành công thức thường, đổi số dòng trong công thức, cập nhật dimension / autoFilter / sortState / FilterDatabase / định dạng có điều kiện / kiểm tra dữ liệu / mergeCell, bỏ `calcChain.xml`. Chạy lại nhiều lần không đổi. `LOGIC_TINH_TOAN…` cập nhật.
- **Kiểm tra:** MES_THU với file gốc thật: còn 14 dòng KB (bỏ 2 239 dòng), XML hợp lệ, Excel mở không báo sửa chữa, công thức tính lại 0 lỗi; tạo lại lần 2 giữ nguyên; `mes-reviewer` – đã sửa 5 điểm phòng ngừa. Gói chỉ Web. **ĐÃ CÀI 15/12/2026 09:43**. Quay lại: `Backup\2026-12-15d_UilChiKhuonKB_20261215_094331\Web`.

## 2026-12-15 (c) – Báo cáo shot khách hàng: nghỉ chủ nhật (gói `2026-12-15c_ShotKhNghiChuNhat`)
- **Lý do:** anh Sơn 15/12/2026 – xưởng nghỉ chủ nhật: không tạo báo cáo / sheet ngày chủ nhật, số đọc sáng chủ nhật dồn sang báo cáo gửi khách sáng thứ 2.
- **Nội dung:** `ShotReport.cs` – cài đặt `skipSunday` (mặc định bật, lưu trong WebSetting `ShotReport`); `Generate` từ chối ngày chủ nhật, báo cáo thứ 2 lấy số đọc từ giờ chốt thứ 7 đến giờ chốt thứ 2; tự tạo hằng ngày bỏ qua chủ nhật. `reports-comm.js` – ô "Nghỉ chủ nhật" trong Cài đặt (Quản trị). Cập nhật `LOGIC_TINH_TOAN…`, `huongdan.html`.
- **Kiểm tra:** MSBuild 0 lỗi, `node --check` đạt; MES_THU `#shotreport` 3 cỡ 0 lỗi; API tạo Samkwang thứ 7 12/12 đạt, chủ nhật 13/12 bị từ chối (400), thứ 2 14/12 đạt. Gói chỉ Web (không SQL / Collector). **ĐÃ CÀI 15/12/2026 09:29**. Quay lại: `Backup\2026-12-15c_ShotKhNghiChuNhat_20261215_092917\Web`.

## 2026-12-15 (b) – Số đục khuôn: quản lý lịch sử đục, OCR đề xuất, báo cáo khách cảnh báo (gói `2026-12-15b_SoDucKhuon`)
- **Lý do & nguyên tắc (anh Sơn chốt 15/12/2026):** bộ đếm shot khuôn hỏng → thay bộ đếm mới, số cuối bộ đếm cũ đục lên khuôn cạnh bộ đếm; một khuôn có thể có 3–5 dòng đục; **shot cộng dồn khuôn = TỔNG số đục + số bộ đếm hiện tại**; số đục bất biến, chỉ thêm khi có số đục mới; shot máy đếm chỉ để tham khảo / cảnh báo lệch.
- **Nội dung:**
  - SQL `Database\109_SoDucKhuon.sql`: tạo bảng `dbo.MoldStamp` (ràng buộc unique `MoldId` + `StampValue`), nạp dữ liệu từ `Mold.ShotOffset` cũ, cấp `GRANT`.
  - API: `/api/moldstamp` (`GET`/`POST`/`DELETE`) và `/api/moldstamp/ocr` (AI đọc số đục từ ảnh bộ đếm, chỉ đề xuất, nhận `counterId`, trả `fresh` / `known` / `matchTotal`).
  - Giao diện: nút "Số đục" trong hộp Shot khuôn; xác nhận bộ đếm về 0 (Quản trị) **bắt buộc** có số đục (OCR điền sẵn, người dùng xem lại ảnh).
  - Báo cáo shot khách hàng: thêm cảnh báo *"bộ đếm về 0 chưa có số đục"* và *"số đọc lệch shot máy, chờ xác nhận"* (không đổi giá trị).
  - Tài liệu: cập nhật `TaiLieu\KienTruc\LOGIC_TINH_TOAN_HIEU_SUAT_VA_CHISO.md` mục 7.1.
- **Đã kiểm (`MES_THU`):** API thêm / trùng `409` / xác nhận thiếu số `400` / OCR `#8 = 286916`, `#2 = 49880 + 148970` (khớp tổng `198850`) – đạt; giao diện `1366` đạt; `375`: hộp Shot khuôn + hộp Số đục đạt, hộp xác nhận reset chưa bấm thử được ở `375`.
- **Trạng thái cài đặt:** **ĐÃ CÀI 15/12/2026 09:18** (anh Sơn duyệt; SQL 109 chạy trên `MES`, MesWeb chạy lại). Đã nạp số đục #8 = 286.916 (gắn dòng bộ đếm về 0 Id 622, **chờ Quản trị bấm Xác nhận**) và #3 = 383.150 (khớp file khách 383.185). Còn chờ: S-PEN#13 (226.101) và S-PEN#4 (cần xác nhận lại 3 số). Quay lại: `Backup\2026-12-15b_SoDucKhuon_20261215_091834\Web`.
- **Việc sau khi cài:** nạp số đục cho 6 khuôn có đục (`#8 J18486 = 286916`, `#2 J18480 = 49880+148970`, `#3 J18481 = 383150`, `SM-F956U CTC#2 = 27564+62710`, `S-PEN#13 SM-S938U = 226101`, `SM-S908U S-PEN#4 = 40458+293299+67100` cần xác nhận lại), rồi tạo lại file khách các ngày 05–14/12 của `#8` nếu anh muốn.

---

## 2026-12-15 (a) – Hoạt động máy: QR + máy + giờ 1 hàng, Lịch sử thay khuôn, icon QR trong hướng dẫn (gói `2026-12-15a_HoatDongMay_QR1Hang`)
- **Lý do:** Hoạt động máy: QR + chọn máy + chọn giờ cùng 1 hàng trên điện thoại; bỏ nút SP lỗi, thêm Lịch sử thay khuôn (mở tab lịch sử lọc sẵn máy); Hướng dẫn: icon QR mới thay ký tự cũ.
- **Hoạt động máy (`#machine`):** điện thoại – nút QR đứng trước ô chọn máy, `[QR][Máy][Trong]` cùng 1 hàng, ẩn nhãn (class `.bar.machbar`, `app.css` cuối file); máy tính giữ thanh ngang, QR trước ô máy.
- **Nút:** bỏ nút "✕ SP lỗi"; nút "Lịch sử thay khuôn" hiện cho mọi người xem được trang Thay khuôn → `#molds?machine=<id>&hist=1`: mở thẳng tab Lịch sử thay khuôn, chọn sẵn nhóm máy (`navSearchPage` thêm tùy chọn `grp0`, mặc định giữ hành vi cũ).
- **`huongdan.html`:** 8 chỗ ký tự ▦/▣ → icon Tabler qrcode (class `.qri`, CSS mask); cập nhật danh sách nút nhanh Hoạt động máy, bỏ nhắc nút SP lỗi.
- **Đã kiểm:** `node --check` đạt; thử 8099 máy A-03 ở 375×812 và 1366×768 – không cuộn ngang, DO_TRAN 0, 0 lỗi JS (chỉ giao diện – theo ngoại lệ 09/12 không chạy ChayKiemTra).
- **Đã cài:** 2026-12-15 08:40 – THÀNH CÔNG (gói `2026-12-15a_HoatDongMay_QR1Hang`, Web: JS + CSS + HDSD); MesWeb Running, HTTP 200.
- **Backup:** `C:\InjectionMES\Backup\2026-12-15a_HoatDongMay_QR1Hang_20261215_083950`
- **Hoàn nguyên:** chép `Backup\...\Web` về `Web` (dừng/khởi động `MesWeb`).

---

## 2026-12-14 (u) – Báo cáo chưa gán lý do dừng theo ca: cắt theo ca, gán muộn, chi tiết họp (gói `2026-12-14u_chuagan_theo_ca`)
- **Nguyên nhân:** lần dừng vắt qua ca được tính hết cho ca chứa giờ kết thúc → ca sau gánh phần ca trước bỏ trống; thiếu thông tin để họp với kỹ thuật.
- **Nội dung:** `src/MesWeb/Api.Downtime.cs` `DowntimeUnassigned` cắt lần dừng tại giờ giao ca (mỗi phần ≥ ngưỡng hỏi lý do mới hiện; lùi tìm lần dừng dài tới `dtInheritMaxDays`), thêm dòng Gán muộn từ `DowntimeReasonLog` (gán tay sau khi hết ca), `shifts.StopMinutes` cho % chưa gán, trả `{rows, shifts}`, cache 60 s (xóa khi gán lý do); API mới `GET /api/downtime/unassigned/detail` (khuôn, KHSX, alarm, 5 shot cuối, lắp/tháo khuôn ±10 phút, ghi chú ca, nhật ký gán). `js/downtime-handover.js` `dtShiftTab`: Theo ca | Theo máy, % chưa gán (≥50% đỏ, ≥25% vàng), Gán muộn (không có nút gán), chi tiết lần dừng, nút In (danh sách họp, tối đa 40 dòng). `app.js` `listPage` thêm `o.pick`; `app.css` class `dtu-*` + in. Không SQL, không Collector, không đổi OEE.
- **Đã kiểm:** build 0 lỗi; review 2 lớp; MES_THU: API 7 ngày 23,8 s → ~2 s (cache 38 ms), lọc 1 ngày ra đúng lần dừng kéo dài; ChayKiemTra downtime 0 lỗi 3 cỡ; ThuTay 1366/375 không tràn, không cuộn ngang. Chưa in thử ra giấy.
- **Đã cài:** 2026-12-14 21:43 – THÀNH CÔNG (gói `2026-12-14u_chuagan_theo_ca`); MesWeb Running, HTTP 200.
- **Backup:** `C:\InjectionMES\Backup\2026-12-14u_chuagan_theo_ca_20261214_214330`
- **Hoàn nguyên:** chép `Backup\...\Web` về `Web` (dừng/khởi động `MesWeb`).

---

## 2026-12-14 (t) – OEE bỏ máy không có KHSX và không chạy trong ca (gói `2026-12-14t_oee_bo_may_khong_khsx`)
- **Nguyên nhân:** máy không có KHSX trong ca và không chạy (VD A-01) vẫn có `PlannedSec = ElapsedSec`, A = 0 → OEE `0%` bị tính vào trung bình, kéo tụt OEE chung của ca.
- **Nội dung:** `Database\108_OeeBoMayKhongKhsx.sql` tạo lại `usp_CalcOeeShift` (từ bản 78), ca làm việc chỉ tính OEE khi `RunSec > 0` hoặc có shot hoặc có KHSX (`fn_MachineHasShiftPlan`); còn lại `PlannedSec = 0`, OEE `NULL` như ca nghỉ. Công tắc mới `oeeSkipNoPlan` (mặc định bật) trong `SysSettings.Defs` (Quản trị → Cấu hình); tắt = luật cũ.
- **Đã kiểm (MES_THU, 07–10/12):** 55 dòng máy-ca chuyển OEE `0%` → trống; 111/111 dòng máy có chạy giữ nguyên OEE; không dòng nào khác đổi.
- **Hoàn nguyên:** chạy lại `Database\78_BatMaySomSauDemNghi.sql` (hoặc tắt `oeeSkipNoPlan`) rồi tính lại OEE.
- **Đã cài:** 2026-12-14 17:07 – THÀNH CÔNG (gói `2026-12-14t_oee_bo_may_khong_khsx`); SQL 108 đã chạy, MesCollector + MesWeb Running; đã chạy `usp_CalcOeeShift` 12–14/12 (A-01 các ca 12–13/12 = NULL; ca 14/12 ca 1 còn 0% do máy có KHSX).
- **Backup:** `C:\InjectionMES\Backup\2026-12-14t_oee_bo_may_khong_khsx_20261214_170727`

## 2026-12-14 (s) – Sửa thông báo COMM_FLAP sai khi khởi động lại MesCollector (gói `2026-12-14s_comm_flap_khoidong`)
- **Nguyên nhân:** mỗi lần khởi động lại `MesCollector`, mọi máy bị ghi StatusEvent Status=0 → `DetectFlap` coi là "máy chập chờn". Ngày 14/12 khởi động lại 3 lần sinh 34 thông báo sai (16:28–16:49).
- **Nội dung:** `src/MesWeb/CommMonitor.cs` `DetectFlap` bỏ qua các lần mất kết nối đồng loạt (≥ 5 máy cùng Status=0 trong ±10 giây). Chỉ Web, không SQL/Collector.
- **Đã kiểm:** truy vấn DB MES: cũ 34 máy, mới 0; build 0 lỗi; thử `#comm`, `#notify` trên MES_THU 0 lỗi.
- **Hoàn nguyên:** chép `Backup\...\Web` về `Web` (dừng/khởi động `MesWeb`).
- **Đã cài:** 2026-12-14 16:53 – THÀNH CÔNG; MesWeb Running, http://localhost:8080 trả 200.
- **Backup:** `C:\InjectionMES\Backup\2026-12-14s_comm_flap_khoidong_20261214_165345`

## 2026-12-14 (r) – Sửa định dạng trả giờ cho MOLD 24i: 12 byte nhị phân (gói `2026-12-14r_mold24_gio_nhiphan`)
- **Nguyên nhân:** gói `-PCDATE-` (0x0400 sub 71) trước đây trả chuỗi ASCII 15 byte nên máy bỏ qua, giờ không đổi (dịch ngược CE-MOLD24_MIPS.exe 0x18c7c→0x1dd38).
- **Định dạng đúng:** 12 byte nhị phân = 6 UInt16 little-endian năm/tháng/ngày/giờ/phút/giây; máy memcpy 12 byte → SetLocalTime (đồng hồ màn hình CE) + cnc_settimer.
- **Nội dung:** sửa `src/InjectionCollector/Drivers/Mold24Server.cs`; đính chính `TaiLieu/KienTruc/MOLD24_GiaoThuc.md`. Chỉ Collector, không SQL/Web.
- **Hoàn nguyên:** tắt `mold24PcDateSync` (Quản trị → Cài đặt) + khởi động lại `MesCollector`, hoặc khôi phục Collector từ Backup.
- **Đã cài:** 2026-12-14 16:48 – THÀNH CÔNG; MesCollector Running, log không ERROR; 5 máy (A-22, A-11, B-05, B-02, A-03) đã nhận giờ sau cài.
- **Backup:** `C:\InjectionMES\Backup\2026-12-14r_mold24_gio_nhiphan_20261214_164836`

## 2026-12-14 (q) – Cài đặt đồng bộ giờ máy MOLD 24i (FANUC A-03) theo máy chủ (gói `2026-12-14q_mold24_dongbo_gio`)
- **Lý do:** thử đồng bộ giờ máy FANUC A-03 (giờ HMI chậm ~4 phút).
- **Nội dung:** thêm cài đặt `mold24PcDateSync` (nhóm Collector, **mặc định TẮT**) trong `SysSettings.cs` + `Drivers/Mold24Server.cs`. Khi bật: bắt tay MOLD 24i báo ServerVer 2.13.0.10 và trả giờ máy chủ cho gói xin giờ `-PCDATE-` (0x0400 sub 71). Tắt = hành vi cũ nguyên vẹn, nên cài gói không đổi gì.
- **Bật / hoàn nguyên:** Quản trị → Cài đặt → bật/tắt `mold24PcDateSync` rồi khởi động lại Collector (`MesCollector`). Hoàn nguyên: tắt cờ + khởi động lại Collector, hoặc khôi phục bản Collector từ Backup bên dưới.
- **Rủi ro:** bật có thể làm đổi thang nhiệt độ ở lệnh 0x0020 → sau khi bật PHẢI kiểm nhiệt độ A-03 trên MES; lệch thì tắt cờ ngay.
- **Đã kiểm:** build Collector 0 lỗi, `node --check` đạt, dịch vụ chạy sau cài. **Chưa thử trên máy thật** (cờ chưa bật).
- **Backup:** `C:\InjectionMES\Backup\2026-12-14q_mold24_dongbo_gio_20261214_162504`

## 2026-12-14 (p) – Agent AI hiểu KHSX theo ca, model / item và khuôn tương ứng (gói `2026-12-14p_agent_khsx_khuon`)
- **Lý do:** Agent trả lời KHSX còn nhầm đơn vị (gọi số lượng kế hoạch là "shot") và không liệt kê được model / item / khuôn tương ứng, khuôn chưa lắp.
- **Nội dung:**
  - SQL `107_AgentKhsxKhuon.sql`: cập nhật `vw_AgentPlanNow`, `vw_AgentMoldOnMachine`, `vw_AgentMoldCounter` (chỉ thêm cột cuối: `Vendor`, `Model`, `Item`, `PlanSource`, `MappedMolds`, `MountedMachines`…), thêm `vw_AgentPlanShift` (KHSX chi tiết từng ca) và `vw_AgentItemMold` (quy đổi mã hàng ↔ khuôn kèm máy đang lắp); GRANT `mes_app`, `mes_agent_ro`.
  - `src\MesAgent\agent\`: `tools.py` thêm truy vấn `plan_shift`, `item_molds`; `db_queries.py` mở rộng `plan_now` (lọc `item_code`, `model`, `only_unmounted`), ngày ca mặc định theo ca 08:00→08:00, "chưa lắp" chỉ tính mã hàng đã có quy đổi khuôn; `chat.py` quy tắc 11 (đơn vị KHSX là sản phẩm EA/cái, không phải shot).
  - Không Web, không Collector.
- **Kiểm tra:** SQL 107 chạy trên `MES_THU`; 12/12 trường hợp `read_query` đạt (kể cả tham số xấu / chuỗi chèn SQL), các view < 30 ms; `mes-reviewer` đạt (đã sửa 3 điểm nên sửa); `py_compile` đạt. **ĐÃ CÀI SQL 107 14/12 16:17** (anh Sơn chạy `CAP_NHAT.bat`; Backup `C:\InjectionMES\Backup\2026-12-14p_agent_khsx_khuon_20261214_161753`); đủ 5 view trên `MES`, thử `read_query` chỉ-đọc trên `MES` 7/7 đạt (ca hiện tại 38 dòng KHSX). Đã khởi động lại `InjectionMES_AgentWorker` 16:20, log sau khởi động 0 lỗi.
- **Cách cài:** chuột phải `CAP_NHAT.bat` → Run as administrator, rồi khởi động lại tác vụ `InjectionMES_AgentWorker` (Agent chạy thẳng từ `src`; phải cài SQL 107 TRƯỚC khi khởi động lại worker).
- **Quay lại:** `git revert` commit này + khởi động lại worker; 5 view giữ lại vô hại (3 view cũ chỉ thêm cột).
- **Kèm theo:** 2 gói cũ `2026-12-12c`, `2026-12-12d` đã ghi `DA_CAI.txt` "bỏ qua" (anh Sơn duyệt 14/12) để `CapNhatTatCa.ps1` không cài lại JS cũ đè bản 14/12.

## 2026-12-14 (o) – Tách chính xác Mở cửa và Emergency thật trên máy FANUC bằng PMC `X8` (gói `2026-12-14o_fanuc_x8_mocua_emg`)
- **Lý do:** anh Sơn báo máy **A-11** (FANUC S2000i-300B) đang mở cửa nhưng báo lỗi `EMERGENCY`; khảo sát trực tiếp 3 trạng thái PMC trên `192.168.10.21` và đối chiếu trang 838 Manual chính hãng FANUC ROBOSHOT xác nhận `X8.4 = 1` (*Emergency stop circuit normal*) và `X8.0 = 1` (*Safety gate*).
- **Nội dung:**
  - `MesCollector.exe` (`Core\Common.cs`, `Drivers\FocasDriver.cs`, `MachineRunner.cs`): thêm cờ `Reading.DoorOpen`; trong `FocasDriver.ReadCncStatus`, chỉ khi `cnc_statinfo.emergency = 1` và không có alarm thật (`alm = 0` hoặc `batteryLow`), đọc thêm đúng 1 byte PMC `X8` — nếu `X8.4 == 1` và `X8.0 == 1` thì xác định là **Mở cửa an toàn** (`DoorOpen = true`, không gắn `EMERGENCY` / không ghi `AlarmLog`), còn `X8.4 == 0` giữ nguyên là **Lỗi `EMERGENCY`**; `MachineRunner` giữ **Chạy** khi máy đang sản xuất mở cửa lấy hàng ≤ ngưỡng và chuyển **Dừng – `MỞ CỬA`** (`Status = 2`) khi mở lâu hoặc máy đang dừng.
  - Không đổi Web, không đổi SQL.
- **Kiểm tra:** Khảo sát thực tế 3 trạng thái PMC trên `A-11` (`192.168.10.21`) + xác nhận Manual FANUC tr. 838; build MSBuild `Release|x86` 0 lỗi; `Scripts\chay_unit_test.bat` 10/10 PASS; sau cài xác minh `MesCollector` `Running`, `/api/health` HTTP 200 (`DB=ok 0ms`, `MesCollector=ok lag 1-2s`), `A-11` cập nhật live `Status = 2`. **ĐÃ CÀI 14/12 14:16**.
- **Quay lại:** `Backup\2026-12-14o_fanuc_x8_mocua_emg_20261214_141623\Collector`.

## 2026-12-14 (n) – Nâng cấp form Xuất Excel OEE đẹp đồng bộ như KPI (công thức động, màu nền & 2 biểu đồ) (gói `2026-12-14n_excel_oee_form_kpi`)
- **Lý do:** anh Sơn yêu cầu kiểm tra tính năng xuất Excel mục OEE và nâng cấp form xuất ra đẹp tương đương báo cáo KPI Thiết bị.
- **Nội dung:**
  - `Web\wwwroot\js\xlsx-io.js`: nâng cấp `makeXlsx` hỗ trợ công thức Excel `{ f, v }`, `fullCalcOnLoad="1"` và biểu đồ Native Excel Charts (`opts.charts` → `xl/charts/chart*.xml` + `xl/drawings/drawing1.xml`); nâng cấp `xlStyleBook` & `oeeBuildXlsx` thêm banner xanh navy `#1F3864`, dòng phụ & tiêu đề 3 bảng nền xanh `#D9E1F2`, dòng xen kẽ zebra `#F8FAFC`, tô màu nền dịu theo mức Đạt (`#DCFCE7`) / Cảnh báo (`#FEF3C7`) / Chưa đạt (`#FEE2E2`), toàn bộ công thức Excel động (`=SUM`, `=IFERROR`, `=MAX`, `=MIN`) trên Sheet 1 & Sheet 2, và nhúng **2 biểu đồ Native Excel Charts** (*Top Lý do dừng máy – Giờ* & *Xu hướng OEE % theo Ca*) bên phải Bảng 2 & Bảng 3 không đè chữ (mã giao diện `16a4a536`).
  - Không đổi C#, không đổi SQL, không dừng `MesCollector`.
- **Kiểm tra:** `node --check` 0 lỗi; chạy thực tế trên `MES_THU` tại `#oee` bấm *Xuất Excel* sinh `OEE_07-12-2026_14-12-2026.xlsx`, kiểm tra Python `ET.fromstring` trên toàn bộ 13 file XML bên trong đạt `ALL XML VALID!` (195 công thức Sheet 1, 1.063 công thức Sheet 2, đủ `chart1.xml`/`chart2.xml`, `fullCalcOnLoad=1`); sau cài `/api/health` HTTP 200 (`DB=ok 0ms`, `MesCollector=ok lag 0s`). **ĐÃ CÀI 14/12 13:37**.
- **Quay lại:** `Backup\2026-12-14n_excel_oee_form_kpi_20261214_133728\Web`.

## 2026-12-14 (l–m) – Xuất Excel KPI Thiết bị theo đúng file mẫu gốc (đủ công thức, màu nền & 2 biểu đồ) & xuất riêng từng tab (gói `2026-12-14l`, `2026-12-14m`)
- **Lý do:** anh Sơn yêu cầu file Excel xuất từ Tab *Tổng quan KPI* phải giống y hệt form `KPI_Thiet_bi.xlsx` (đủ công thức, màu nền, 2 biểu đồ, không báo lỗi khôi phục khi mở Excel), còn các tab *Chi tiết Máy*, *Nhật ký Hỏng hóc & LK*, *Xu hướng 3 Năm* xuất ra đúng dữ liệu của tab đang xem.
- **Nội dung:**
  - `src\MesWeb\Templates\KPI_Thiet_bi_Mau.xlsx`: nhúng trực tiếp file mẫu chuẩn làm `EmbeddedResource` trong `MesWeb.exe`.
  - `MesWeb.exe` (`KpiEquip.Export.cs`, `KpiEquip.cs`, `MesWeb.csproj`): API `GET /api/kpiequip/export?month=YYYY-MM` (0 NuGet, `ZipArchive` + `XDocument`) bơm dữ liệu thật từ DB `MES` vào file mẫu, giữ nguyên 100% màu nền, font, viền, Conditional Formatting, 753 công thức động, 2 biểu đồ gốc; gỡ bỏ `xl/calcChain.xml` (+ tham chiếu trong `[Content_Types].xml` & `workbook.xml.rels`) và bật `fullCalcOnLoad="1"` để Microsoft Excel mở sạch không cảnh báo.
  - `Web\wwwroot\js\kpi-equip.js`: nút *Xuất Excel* tự xuất theo tab đang mở (Tab 1 = file mẫu 5 sheet `/api/kpiequip/export`; Tab 2/3/4 = file `.xlsx` dữ liệu đúng của tab đang xem qua `makeXlsx` + `download`) (mã giao diện `a1bbef5d`).
  - Không đổi SQL, không dừng `MesCollector`.
- **Kiểm tra:** Build MSBuild `Release|x86` 0 lỗi; `Scripts\chay_unit_test.bat` 10/10 PASS; `node --check` 0 lỗi; kiểm tra XML trên `MES_THU` xác nhận đủ 5 sheet, 753 công thức, 2 biểu đồ, `fullCalcOnLoad=1`; sau cài `/api/health` HTTP 200 (`DB=ok 0ms`, `MesCollector=ok lag 0s`). **ĐÃ CÀI 14/12 13:06**.
- **Quay lại:** `Backup\2026-12-14m_fix_excel_calcchain_tab_20261214_130645\Web`.

## 2026-12-14 (k) – Sửa Xuất Excel 5 sheet, bỏ nút Chốt tháng & tự động chốt KPI đến hết ca đêm ngày hôm qua (gói `2026-12-14k_excel_va_chot_cadem`)
- **Lý do:** anh Sơn yêu cầu sửa nút *Xuất Excel*, bỏ nút *Chốt tháng* thủ công vì hệ thống chốt tự động hằng ngày, và chốt dữ liệu theo ngày tính đến thời điểm **hết ca đêm ngày hôm qua (`08:00`)**.
- **Nội dung:**
  - `Database\106_KpiChotHetCaDem.sql`: cập nhật idempotent `dbo.usp_SnapshotEquipKpiMonth` tính 1 tháng sản xuất từ `08:00` mùng 1 đến `08:00` mùng 1 tháng sau, cắt tự động đến mốc `08:00` hết ca đêm ngày hôm qua (không trộn ca ngày đang chạy dở), tự động khóa (`IsLocked = 1`) khi tháng cũ đã trọn vẹn qua hết ca đêm ngày cuối tháng.
  - `MesWeb.exe` (`KpiEquip.cs`): bổ sung `MonthWindow()` đồng bộ mốc `08:00` cho `AutoSyncFromStatusEvents` và `GetSummary`, trả nhãn mốc chốt `cutoffLabel` (*Chốt đến hết ca đêm dd/MM/yyyy* hoặc *Đã chốt tròn tháng MM/yyyy*).
  - `Web\wwwroot\js\kpi-equip.js`: bỏ nút *Chốt tháng*, hiển thị `cutoffLabel` trên thanh công cụ; sửa `exportExcel5Sheets` gọi đúng `makeXlsx(name, rows, widths, { extraSheets })` và `download(blob, fileName)` (mã giao diện `001c9ee4`).
  - Không dừng `MesCollector`.
- **Kiểm tra:** `106_KpiChotHetCaDem.sql` chạy 2 lần idempotent trên `MES_THU`; `Scripts\chay_unit_test.bat` 10/10 PASS; `node --check` 0 lỗi; trên `MES_THU` xác nhận thanh công cụ còn 4 nút (`Xem`, `Xuất Excel`, `Mục tiêu`, `Tính lại`), hiện `Chốt đến hết ca đêm 13/12/2026`, bấm *Xuất Excel* sinh `KPI_ThietBi_2026-12.xlsx` **65,1 KB** (5 sheet); sau cài xác minh snapshot `2026-12` trên `MES` (37 máy, 3.641,5h chạy, 5 hỏng lớn), `/api/health` HTTP 200 (`DB=ok 0ms`, `MesCollector=ok lag 0s`). **ĐÃ CÀI 14/12 12:55**.
- **Quay lại:** `Backup\2026-12-14k_excel_va_chot_cadem_20261214_125512\Web`.

## 2026-12-14 (j) – Chuyển Hồ sơ kỹ thuật máy vào Danh mục Máy (`MM/YYYY`), Chi tiết máy trong tháng & Sort bảng KPI (gói `2026-12-14j_hosomay_chitiet_sort`)
- **Lý do:** anh Sơn yêu cầu chuyển phần nhập Hồ sơ kỹ thuật máy vào **Danh mục → Máy**, đổi định dạng năm sản xuất sang `tháng/năm` (hết lỗi hiển thị dấu chấm `2.018`), bấm vào 1 máy ở Tab *Chi tiết Máy* mở chi tiết KPI + sự cố + xu hướng của máy đó trong tháng đang xem, và bật sắp xếp khi bấm tiêu đề cột ở bảng Tổng quan KPI.
- **Nội dung:**
  - `Database\105_MachineManufactureDate.sql`: thêm idempotent cột `ManufactureDate nvarchar(10) NULL` vào `dbo.Machine` (tự sao chép giá trị cũ từ `ManufactureYear` cho 37 máy), cập nhật `dbo.vw_EquipKpiMonthly` và cấp `GRANT`.
  - `MesWeb.exe`: `Api.Catalog.cs` thêm 3 cột `Truyền động` (*Điện hoàn toàn / Thủy lực / Hybrid*), `Tháng/Năm SX` (`MM/YYYY`), `Trạng thái TB` vào danh mục `machine` (hỗ trợ cả xem, sửa từng máy, sửa hàng loạt & nhập/xuất Excel); `KpiEquip.cs` trả thêm `manufactureDate`.
  - `Web\wwwroot\js\kpi-equip.js`: bỏ `noSort: true` trên các bảng Tổng quan KPI & Xu hướng; hiển thị `Tháng/Năm SX` dạng chuỗi không có dấu chấm hàng nghìn; bấm vào 1 dòng máy ở Tab *Chi tiết Máy* mở hộp thoại **Chi tiết máy trong tháng** (6 thẻ KPI máy, danh sách sự cố `AUTO-*`/`BD-*` trong tháng, xu hướng 12 tháng gần nhất) (mã giao diện `54d5d72a`).
  - Không dừng `MesCollector`.
- **Kiểm tra:** `105_MachineManufactureDate.sql` chạy 2 lần idempotent trên `MES_THU`; `Scripts\chay_unit_test.bat` 10/10 PASS; `node --check` 0 lỗi; chụp ảnh thực tế trên `MES_THU` xác nhận 20 tiêu đề cột sort ở Tab 1, modal *Chi tiết máy A-08 – Tháng 2026-12* đủ 6 thẻ KPI + 2 bảng và Danh mục Máy có đủ 3 cột mới; sau cài xác minh `InMes = 20, InMaster = NULL, FilledCnt = 37`, `/api/health` HTTP 200 (`DB=ok 0ms`, `MesCollector=ok lag 0s`). **ĐÃ CÀI 14/12 12:46**.
- **Quay lại:** `Backup\2026-12-14j_hosomay_chitiet_sort_20261214_124634\Web`.

## 2026-12-14 (e–i) – Hoàn thiện KPI Thiết bị: đồng bộ style, tự động hóa sự cố, sửa bảng/hộp thoại & tối ưu tốc độ chuyển tab (gói `2026-12-14e`..`i`)
- **Lý do:** anh Sơn yêu cầu (1) đồng bộ giao diện `#kpiequip` theo đúng chuẩn các trang MES, (2) tự động hóa 100% việc tổng hợp sự cố từ trang *Lý do dừng* để kỹ thuật không phải nhập lại lần 2, (3) hiện đầy đủ nút *Chốt tháng* / *Tính lại* / *Mục tiêu*, bảng dữ liệu và các hộp thoại nhập liệu, (4) loại bỏ độ trễ ~2 giây mỗi lần chuyển trang/tab.
- **Nội dung:**
  - `MesWeb.exe` (`KpiEquip.cs`): bổ sung `AutoSyncFromStatusEvents(ym)` tự động đồng bộ mọi sự kiện `MAYHONG`/`MAYHONG2` > 1h từ `dbo.StatusEvent` sang `dbo.EquipBreakdownLog` (`Code = 'AUTO-<Id>'`); thêm bộ nhớ đệm TTL 5 phút cho `EnsureMonthData` (vẫn tính ngay khi bấm *Tính lại* / *Chốt tháng* hoặc lưu sự cố).
  - `Web\wwwroot\js\kpi-equip.js`: đồng bộ toàn bộ class chuẩn `app.css` (`.tabs`, `.anakpi`, `.anabox`, `.anaout`, `.tablewrap`, icon Tabler); sửa kiểm tra quyền Quản trị `state.user.level >= 3`; sửa thứ tự `grid(rows, cols, opts)` và `onRow`/`noSort`; sửa cấu trúc `fields` chuẩn cho 3 hộp thoại (*Mục tiêu*, *Hồ sơ máy*, *Sự cố & linh kiện*); dùng lại `cache` khi chuyển qua lại giữa các tab con (mã giao diện `e998d9a9`).
  - Không dừng `MesCollector`, không đổi SQL.
- **Kiểm tra:** `node --check` 0 lỗi; `Scripts\chay_unit_test.bat` 10/10 PASS; chụp ảnh thực tế trên `MES_THU` ở PC (1366×768) và Mobile (375×812) xác nhận đủ 17 dòng KPI, 4 nhóm nguyên nhân, MTBR cụm linh kiện, 5 dòng `AUTO-*` tự đồng bộ, thanh nút `Mục tiêu / Tính lại / Chốt tháng` và hộp thoại *Mục tiêu KPI năm 2026*; sau cài `/api/health` HTTP 200 (`DB=ok 0ms`, `MesCollector=ok lag 0s`). **ĐÃ CÀI 14/12 12:36**.
- **Quay lại:** `Backup\2026-12-14i_tocdo_kpiequip_20261214_123611\Web`.

## 2026-12-14 (d) – Phân hệ KPI Thiết bị & Độ tin cậy 3–5 năm (gói `2026-12-14d_kpi_thiet_bi_3_nam`)
- **Lý do:** anh Sơn chốt dựng mới hoàn chỉnh phân hệ KPI Thiết bị & Độ tin cậy cho 37–40+ máy đúc, đặt ngay cạnh *OEE theo ca*, bỏ hoàn toàn phần Tự động hóa, hỗ trợ `DriveType` (*Điện hoàn toàn / Thủy lực / Hybrid*), ngưỡng hỏng lớn cố định 1h, lưu trữ snapshot 3–5 năm.
- **Nội dung:**
  - `Database\104_KpiThietBi3Nam.sql`: mở rộng `dbo.Machine` (`DriveType`, `ManufactureYear`, `EquipStatus`), thêm L2 `Chờ linh kiện` dưới `MAYHONG`/`MAYHONG2`, tạo `dbo.EquipKpiTarget`, `dbo.EquipBreakdownLog`, `dbo.EquipKpiMonthly` (lưu ≥ 5 năm ngoài job dọn 2 năm), `dbo.usp_SnapshotEquipKpiMonth`, `dbo.vw_EquipKpiMonthly`.
  - `MesWeb.exe`: `KpiEquip.cs` (10 API `/api/kpiequip/*`), đăng ký trang `kpiequip` trong `Access.cs` & `Api.cs`.
  - `Web\wwwroot\`: `js/kpi-equip.js` (4 tab: Tổng quan 17 chỉ số + Rolling 12M + MTBR theo cụm linh kiện, Chi tiết 37–40 máy, Nhật ký hỏng hóc & linh kiện, Xu hướng 3 năm 12–36 tháng + Chốt tháng + Mục tiêu KPI + Xuất Excel 5 sheet), gắn cạnh `oee` trong `app.js`, `index.html`, `sw.js` (mã `773d578e`).
  - Không dừng `MesCollector`.
- **Kiểm tra:** `104_KpiThietBi3Nam.sql` chạy 2 lần idempotent trên `MES_THU`; `Scripts\chay_unit_test.bat` 10/10 PASS; `node --check` 0 lỗi; `ChayKiemTra.bat --trang=kpiequip,oee,overview` 3 trang × 3 cỡ – 0 lỗi; sau cài xác minh `InMes != NULL, InMaster = NULL`, snapshot `2026-12` trên `MES` (37 máy, 3.689,9h chạy, 5 hỏng lớn, 970,9h chờ LK), `/api/health` HTTP 200 (`DB=ok 0ms`, `MesCollector=ok lag 0s`). **ĐÃ CÀI 14/12 11:38**.
- **Quay lại:** `Backup\2026-12-14d_kpi_thiet_bi_3_nam_20261214_113756\Web`.

## 2026-12-14 (c) – Cải tiến AI Agent lọc nhiễu, mã lý do chuẩn & nút hỏi nhanh AI (gói `2026-12-14c_cai_tien_ai_va_du_lieu`)
- **Lý do:** anh Sơn duyệt triển khai toàn bộ đề xuất trong `TaiLieu\LoTrinh\DANH_GIA_AI_AGENT_2026-12-14.md`.
- **Nội dung:**
  - `Database\103_LyDoDungChuanAI.sql`: đảm bảo idempotent 2 mã lý do dừng chuẩn `NHANSU` (`IsPlanned=0`) và `THUKHUON` (`IsPlanned=1`).
  - `MesWeb.exe`: thêm cấu hình động `agentRdMachines` (mặc định `"B-03"`) trong `SysSettings.Defs`.
  - `Web\wwwroot\`: bổ sung **4 nút câu hỏi gợi ý 1 chạm** trên khung Hỏi đáp Trợ lý AI (`ai-chat.js`, `app.css`, mã giao diện `313a86a3`).
  - `MesAgent` (`watcher.py`, `dreaming_policy.md`): lọc cứng máy thử khuôn R&D (`B-03`), lọc nhiễu Moxa `DI2`, bỏ qua `PARAM_DIFF` khi chưa có bản chuẩn duyệt (`RefIsStd=0`), không leo thang lý do `NHANSU`/`THUKHUON`, chủ động kết tinh `wiki/molds/` cho khuôn lặp bệnh.
  - Không dừng `MesCollector`.
- **Kiểm tra:** `103_LyDoDungChuanAI.sql` chạy 2 lần idempotent trên `MES_THU`; `99_SelfTest.sql` (`-I`) đạt `TẤT CẢ ĐỀU ĐÚNG`; `Scripts\chay_unit_test.bat` 10/10 PASS; `node --check` 0 lỗi; sau cài xác minh `/api/health` HTTP 200 (`DB=ok 0ms`, `MesCollector=ok lag 0s`), DB `MES` có đủ `NHANSU`/`THUKHUON`, 4 dịch vụ + `InjectionMES_AgentWorker` đang `Running`. **ĐÃ CÀI 14/12 11:08**.
- **Quay lại:** `Backup\2026-12-14c_cai_tien_ai_va_du_lieu_20261214_110749\Web`.

## 2026-12-14 (a–b) – Triển khai đợt cải tiến lộ trình LT-04..LT-08 & vá MIME ảnh hướng dẫn (gói `2026-12-14a_lo_trinh_lt04_08`, `2026-12-14b_mime_jpg_huongdan`)
- **Lý do:** anh Sơn duyệt triển khai toàn bộ đợt cải tiến lộ trình kỹ thuật (LT-04 siết log `catch {}` rỗng, LT-05 tách `MesAgent\agent\db.py`, LT-07 tách 37 ảnh `huongdan.html`, LT-08 chuẩn hóa 54 mã màu `app.css`) lên production.
- **Nội dung:**
  - `MesWeb.exe`: siết log 9 vị trí `catch {}` nghiệp vụ (`Api`, `Api.Downtime`, `PlanWeek`, `Auth`, `MoldShot.Readings`, `Vpn`, `MenuLayout`, `CrewOnline`); `WebServer.cs` bổ sung MIME `.jpg`/`.jpeg`/`.webp` phục vụ `/huongdan-img/*` và bắt lỗi URL sai định dạng (HTTP 400); thêm `InternalsVisibleTo("MesUnitTests")`.
  - `Web\wwwroot\`: tối ưu `huongdan.html` (**4.141 KB → 69 KB**) + 37 ảnh tĩnh lazy-load `huongdan-img\*`; chuẩn hóa 54 mã màu cứng `app.css` sang biến `:root`; cập nhật mã giao diện `26be1850` trong `index.html`/`sw.js`.
  - `MesCollector.exe`: siết log 3 vị trí `catch {}` trong `MachineRunner.cs`.
  - `src\MesAgent\agent\`: tách `db.py` (1.792 dòng) thành 4 module Mixin dưới 900 dòng (`db.py`, `db_outbox.py`, `db_queries.py`, `db_chat.py`).
  - Không thay đổi SQL.
- **Kiểm tra:** `Scripts\chay_unit_test.bat` 10/10 PASS; `MES_THU` `KiemTraApi.mjs` 61 API + 5 bảo mật 0 lỗi; `ChayKiemTra.bat --trang=overview,guide,downtime,oee` 4 trang × 3 cỡ – 0 lỗi; sau cài xác minh trực tiếp production `http://localhost:8080/api/health` (`DB=ok 0ms`, `MesCollector=ok lag 0s`), `/huongdan.html` HTTP 200 (69 KB), `/huongdan-img/06_tong_quan.jpg` HTTP 200 (88,2 KB, `image/jpeg`). **ĐÃ CÀI 14/12 10:47**.
- **Quay lại:** `Backup\2026-12-14a_lo_trinh_lt04_08_20261214_104555\` (`Web` & `Collector`) và `Backup\2026-12-14b_mime_jpg_huongdan_20261214_104655\Web`.

## 2026-12-11c_oee_excel_mau – Xuất Excel OEE theo mẫu 3 sheet; bỏ cột Chất lượng
- **Lý do:** anh Sơn 11/12: file Excel xuất phải giống mẫu (báo cáo có tiêu đề, ô KPI, Top 10 lý do dừng, tổng hợp theo máy, chi tiết ca × máy, danh sách từng lần dừng); bỏ cột Chất lượng ở web và Excel, sau này cần thì thêm lại.
- **Thay đổi:** pp.js: bỏ cột \"Chất lượng\" khỏi 2 bảng trang HS tổng hợp; viết lại oeeExportExcel (+ oeeBuildXlsx, xlStyleBook, xlSheet, oeeAggRows) xuất 3 sheet: **Tổng hợp** (KPI, theo ca có Tổ, Top 10 lý do dừng, theo máy kèm lý do dừng nhiều nhất), **Chi tiết ca - máy** (khuôn, Cav, KH ca, giờ, hiệu suất, phút dừng theo từng lý do), **Danh sách dừng** (từng lần dừng, nhóm lý do, có KH, người nhập, ghi chú). Dữ liệu lấy từ /api/oee, /api/oee/shift-detail, /api/downtime; lần dừng tính vào ca × máy chứa giờ bắt đầu. makeXlsx thêm tùy chọn 
oFreeze; sheet phụ thêm reezeY, landscape. Api.cs: /api/downtime trả thêm cột UpdatedBy (Người nhập).
- **Kiểm tra:** build MSBuild Release x86, 
ode --check, chạy thử xuất trong Node (3 sheet, XML hợp lệ), giao diện trang OEE 3 cỡ trên MES_THU.
- **Cài:** gói CapNhat\2026-12-11c_oee_excel_mau (Web + Js + Shell), không SQL; MesWeb khởi động lại khi cài.
- **Quay lại:** khôi phục Web\ từ Backup\ của gói.

---
## 2026-12-11b_oee_tong_dung_excel – HS tổng hợp: thêm Tổng dừng / Tỉ lệ dừng, xuất Excel thay CSV và In A4
- **Lý do:** anh Sơn 11/12: trang HS tổng hợp (OEE) cần thấy ngay tổng giờ dừng và tỉ lệ dừng (= Giờ kế hoạch − Giờ chạy, gồm dừng, lỗi, mất kết nối) và xuất báo cáo ra Excel.
- **Thay đổi (chỉ `app.js`, không SQL, không đổi `MesWeb.exe`):** `groupOeeByShift` tính `StopTotSec`/`StopPct` (cộng từ tổng giờ, không trung bình %). Bảng ca và bảng chi tiết có thêm cột \"Tổng dừng (h)\" + \"Tỉ lệ dừng\" (tô màu theo ngưỡng HS thời gian), hộp KPI \"Tỉ lệ dừng\" ở màn tổng kỳ và chi tiết ca, dòng điện thoại thêm \"· Dừng x% (yh)\". Thay nút \"Xuất CSV\" (`listPage` thêm tùy chọn `noCsv`), \"CSV ca\" và \"In A4 Phiếu ca\" bằng \"Xuất Excel\" / \"Excel ca\" (hàm mới `oeeExportExcel`, dùng `makeXlsx`); bỏ `printOeeShift`; tách `zipStoredBlob` khỏi `makeXlsx`.
- **Kiểm tra:** `node --check` app.js + sw.js; chạy thử `oeeExportExcel` trong Node (file .xlsx hợp lệ, đủ 20 cột + dòng tổng); giao diện trang OEE trên MES_THU ở 3 cỡ 1366×768 / 768×1024 / 375×812.
- **Cài:** gói `CapNhat\2026-12-11b_oee_tong_dung_excel` (Js + Shell). Không dừng dịch vụ nào.
- **Quay lại:** khôi phục `Web\wwwroot\app.js` từ `Backup\` của gói này (nút CSV / In A4 trở lại).

---

## 2026-12-11a_ly_do_dung_khu_vuc – Chọn khu vực cho lý do dừng ngay trên Danh mục
- **Lý do:** anh Sơn 11/12: muốn tự chọn lý do dừng thuộc khu vực Kỹ thuật & Khuôn hay Vận hành & Khác trên giao diện MES thay vì hardcode trong app.js.
- **Thay đổi:** SQL `100_LyDoDungKhuVuc.sql` thêm cột `dbo.StopReason.Area` (nvarchar(20) NULL; 'Kỹ thuật'/'Vận hành'; điền sẵn MAYHONG, KHUON, KHUONKH, CHATLUONG = Kỹ thuật, còn lại Vận hành). `Api.cs`: Danh mục → Lý do dừng có cột "Khu vực" (select), Lookups trả thêm `area` (có kiểm AreaInstalled nên chạy được khi chưa có cột). `app.js` `reasonPad()` xếp cụm theo area, chưa gán thì theo mã mặc định; lý do "(có kế hoạch)" luôn vào cụm Có kế hoạch.
- **Kiểm tra:** build MesWeb, node --check, trang catalog 3 cỡ 0 lỗi, SQL 100 trên MES_THU 12 dòng điền đúng.
- **Cài:** gói `CapNhat\2026-12-11a_ly_do_dung_khu_vuc` (Web + Js + SQL 100). Chưa cài do phiên không có quyền admin – cần anh Sơn chạy `CAP_NHAT.bat` (Run as administrator). Backup: sẽ tạo khi cài (`Backup\`).
- **Quay lại:** cột Area vô hại, có thể bỏ nguyên; hoàn tác web bằng bản MesWeb/app.js trước trong Backup.

---

## 2026-12-10i_drift_chinh_setting – MES Agent: không báo trôi khi setting LIÊN QUAN vừa đổi trong cửa sổ
- **Lý do:** anh Sơn 10/12: A-22 báo 21:11 ChargeTime +27 %, InjTime +97 %, nhiệt vòi tụt — thực tế 20:10–21:31 thợ chỉnh liên tục (ScrewRpm 150→120, BackPress 60→35, InjSpeed1/2 125→45→95, VPPos 10→8, nhiệt hạ 280 rồi 320). Anh chốt: thông số trôi có setting liên quan đổi trong cửa sổ → bỏ thông số đó (chỉnh lúc chạy đã có PARAM_CHURN).
- **Thay đổi:** (1) `db.py` truy vấn nội bộ `setpoint_changes_window` (ParamChange trong `drift_window_h` giờ, quyền cột từ SQL 97 – không SQL mới). (2) `watcher.py` bảng `_DRIFT_RELATED_DEFAULT` (ChargeTime/ChargeEnd/Plast*/Backflow ↔ ScrewRpm*, BackPress*, RecPos*, Decompress, nhiệt xi lanh…; InjTime/VpTime ↔ InjSpeed*, InjPos*, VPPos, RecPos*, nhiệt…; InjPress*/VPPress* thêm InjPressMax, BackPress*; HoldPress* ↔ HoldPress*/HoldTime*/VPPos; Cushion* ↔ HoldPress*, HoldTime*, VPPos, RecPos*, InjSpeed*, BackPress*…; CycleTime* ↔ CoolTime, HoldTime*, MoldOpen*/Close*, Eject*…; `…Act` ↔ setting cùng tên bỏ `Act`), ghi đè được bằng `worker.drift_related`; `build_drift_events(..., changes, skipped)` bỏ thông số khớp, log INFO "PROCESS_DRIFT bỏ qua máy X: … do chỉnh setting liên quan".
- **Kiểm tra:** test_process_drift 11/11, test_p2/p3/p4/dedup_replay đạt; mes-reviewer đạt; dựng lại cảnh báo A-22 21:11 với 39 setting đổi thật 19:11–21:11: cũ báo InjTime/ChargeTime/Cushion, mới không báo. Sau cài: vòng quét đầu bỏ B-09 ChargeTime (đổi ScrewRpm4), không warning.
- **ĐÃ CÀI 10/12 21:58** (MesAgent chạy thẳng từ `src`, khởi động lại `InjectionMES_AgentWorker`; không Web/SQL/Collector). Quay lại: `git revert` commit này + khởi động lại worker.

---

## 2026-12-10h_drift_setpoint – MES Agent: cảnh báo trôi nhiệt so với setpoint FOCAS, bỏ số đo cũ khi máy chưa chạy
- **Lý do:** anh Sơn 10/12: cảnh báo A-23 "nhiệt xi lanh & vòi phun trôi tăng ~17–23%" không so setpoint. Tra: setpoint đổi 14:51 theo khuôn mới (vòi 235→320, N1 235→315, N2 230→310, N3 225→285); 15:27–20:21 máy chưa ra shot, MOLD24 giữ số cũ = setpoint cũ; 20:22 Act = setpoint mới (lệch ≤ 0,3 °C) → báo nhầm, AI còn ghi "không có bản ghi chỉnh setpoint".
- **Thay đổi:** (1) `watcher.py` `build_drift_events(..., setpoints, run_min)`: thông số `…Act` có setpoint cùng tên bỏ `Act` (`ParamCurrent` Kind=Setpoint) → |TB 30 phút cuối − setpoint| ≤ `worker.drift_sp_tol` (5 °C) thì bỏ, ngược lại payload thêm `setValue`/`devFromSet`; dòng `SAMPLE` bị bỏ khi máy chạy lại (shot sau khoảng trống > `worker.drift_run_gap_min` = 15 phút) chưa đủ `drift_window_h` giờ; sự kiện theo máy thêm `paramChangesSinceMount` (≤ 15 lần đổi từ lúc lên khuôn, đọc `ParamChange`). (2) `db.py` 3 truy vấn nội bộ `setpoints_now`, `run_start`, `param_changes_since` (không mở cho LLM); lỗi DB → watcher chạy như cũ, log warning 1 lần. (3) `runner.py` gợi ý PROCESS_DRIFT: nhiệt thực đánh giá theo lệch setpoint, nêu lần đổi setpoint. (4) SQL `98_AgentQuyenSetpoint.sql`: GRANT SELECT cột `ParamCurrent (MachineId, ParamName, Kind, Value)`, `ParamChange (OldValue, NewValue)` cho `mes_agent_ro`.
- **Kiểm tra:** test_process_drift 8/8 (venv worker, thêm 3 ca A-23), test_p2/p3/p4/dreaming không hỏng; mes-reviewer đạt; SQL 98 + 3 truy vấn chạy bằng `mes_agent_ro` trên MES_THU; phát lại dữ liệu thật A-23 21:4x: logic cũ vẫn báo TempNozzleAct +11,7 %, logic mới không báo.
- **ĐÃ CÀI 10/12 21:48** (SQL 98 qua gói `CapNhat\2026-12-10h_drift_setpoint`; MesAgent chạy thẳng từ `src`, đã khởi động lại `InjectionMES_AgentWorker`, không có warning). Quay lại: `git revert` commit này + khởi động lại worker (quyền SQL 98 để lại vô hại).

---

## 2026-12-10h_cushion_high – MES Agent: cảnh báo trôi Cushion (đệm nhỏ nhất) luôn mức HIGH → vào chuông
- **Lý do:** anh Sơn 10/12: cảnh báo B-06 Cushion trôi +320% (19:09) không có trong chuông vì AI xếp WARN; chuông (`Notify` AGENT_ALERT) chỉ lấy `Severity = 'HIGH'`. Anh chốt: trôi Cushion / đệm min → HIGH.
- **Thay đổi:** `config.py` thêm `worker.drift_high_params` = `Cushion*` (mẫu fnmatch, rỗng = tắt); `runner.py` sự kiện PROCESS_DRIFT có thông số khớp mẫu → `executor.force_high_reason`, gợi ý prompt nêu Cushion là HIGH; `tools.py` `publish_outbox` ALERT PROCESS_DRIFT tự nâng HIGH (ghi log "Nâng cảnh báo PROCESS_DRIFT lên HIGH"), lưu đúng mức đã nâng vào Outbox + outbox log. Gộp vào cảnh báo mở cũ cũng nâng HIGH + đặt lại NEW (sẵn có).
- **Kiểm tra:** py_compile 3 file; test_process_drift 5/5 (venv worker); thử `publish_outbox` giả lập: Cushion_mm → HIGH, không Cushion → giữ WARN. Worker khởi động lại 20:25, chạy bình thường.
- **ĐÃ CÀI 10/12 20:25** (MesAgent chạy thẳng từ `src`, đã khởi động lại `InjectionMES_AgentWorker`; không Web/SQL/Collector). Quay lại: đặt `"drift_high_params": ""` trong `MesAgent\config.json` (mục worker) + khởi động lại worker, hoặc `git revert` commit này.

---

## 2026-12-10g_dreaming_p5 – MES Agent Dreaming P5: đọc đủ số liệu ngày + xu hướng 7/30 ngày, tự điều tra SQL sau 7 ngày
- **Lý do:** Dreaming chỉ đọc `metrics[:24000]` (~15% số liệu ngày ~156 nghìn ký tự, cắt giữa downtime) → không thấy báo động nghiêm trọng, khuôn, lệnh SX; không so nhiều ngày; ngữ cảnh tăng gần bình phương theo lượt (22 lượt, 1,9 triệu token đọc cache/đêm) do ghi đè cả tệp + tự list/read.
- **Thay đổi:** (1) `db.py` 6 truy vấn nhiều ngày chỉ đọc (kpi_machine_day, downtime_machine_day cắt theo ngày ca, alarm_machine_day, reject_mold_day, param_change_day, mold_machine_day; days 1..35, TOP, timeout 60 s). (2) Mới `agent/day_summary.py`: Python dựng bản tóm tắt mỗi máy 1 dòng + Δ% so TB7/TB30 (cần ≥3 ngày nền, ▲/▼ theo `agentSummaryDriftPct`), top lý do dừng / báo động / phế theo khuôn×máy; thiếu dữ liệu hiện "–" + cảnh báo; ngày tóm tắt = ngày ca đủ gần nhất (08:00→08:00); lưu `notes/metrics/<ngày>.summary.json` chỉ khi đủ dữ liệu. (3) `dreaming_job.py`: nạp sẵn tóm tắt + ghi chú/góp ý/task mở (≤ 60 nghìn ký tự), tool `edit_staging_file` / `append_staging_file`, rào ghi chuẩn hóa đường dẫn (chặn wiki/Profiles…), prompt viết lại theo B6; GĐ2 khi `agentDreamingPhase2`=auto và ≥7 bản tóm tắt đủ (hoặc on): tool `sql_read_query` allowlist live + 6 truy vấn mới (150 dòng), Dreaming sâu theo `agentDeepDreamingWeekday` (mặc định Chủ nhật, 40 lượt, xu hướng 4 tuần + 30 ngày khuôn×máy), tham số `--deep`. (4) `llm.py` chỉ tier dreaming: effort theo `agentDreamingEffort` (mặc định high), max_tokens 32000, timeout 600 s, context editing `clear_tool_uses` (beta, tự tắt nếu API trả 400). (5) 4 thiết lập mới nhóm Agent (SysSettings + AgentApi đồng bộ). (6) SQL `97_AgentQuyenCotDreaming.sql`. (7) Nguyên tắc cốt lõi: thêm ngoại lệ đã duyệt cho `summary.json`.
- **Kiểm tra:** MSBuild 0 lỗi; `test_dreaming_p5.py` 76/76; `run_test_e2e.py` MES_THU 11/11; test_p4 13/13, test_p3 7/7, test_p2_an_toan 6/6, test_process_drift 5/5, test_dreaming_merge 14/14, test_dedup_replay OK; MES_THU `EXECUTE AS USER='mes_agent_ro'` chạy 6 truy vấn không lỗi 229 (downtime 1333 dòng / 0,5 s); Dreaming mock thường + `--deep` rc=0 (37 máy, 13.100 / 20.596 ký tự); 99_SelfTest TẤT CẢ ĐÚNG; review độc lập 3 lỗi đã sửa. Chưa thử API Anthropic thật — theo dõi `dreaming_<ngày>.log` đêm đầu. Sửa code do subagent Sonnet (Hydrogen hết hạn mức), Claude review.
- **ĐÃ CÀI 10/12/2026 17:23** (Web + SQL 97, khởi động lại `InjectionMES_AgentWorker`; không Collector). Backup: `C:\InjectionMES\Backup\2026-12-10g_dreaming_p5_20261210_172258`. Quay lại: `git revert` commit này + khởi động lại worker; Web: chép Backup\…\Web; SQL 97 chỉ thêm GRANT (REVOKE nếu cần).

## 2026-12-10f_tien_do_ca_po_tuan – Tổng quan: thẻ Tiến độ ca | PO tuần tính theo KH ca giống Grafana
- **Vấn đề:** ô "Tiến độ ca" trên web tính theo máy đang chạy (Σ sp / Σ công suất máy chạy đúng KH ca), còn Grafana tính theo KH ca (Σ đã SX / Σ KH ca mọi mã, kể cả KH tự chia từ PO và mã chưa có máy) → cùng ca 1 ngày 10/12 web 61% (60,6%), Grafana 40%.
- **Sửa:** API `/api/overview/plan` (`PlanNow.cs`) đọc `dbo.PlanNowSnap` cùng công thức panel Grafana, trả caProd/caPlan/caFrac/wkProd/wkPo/wkFrac; Tổng quan thay ô cũ bằng 1 thẻ cỡ thường chia đôi "Ca | PO tuần" (% đạt + SL/KH gọn, màu theo nhịp: ≥90 xanh, ≥75 cam, còn lại đỏ; toàn xưởng, không theo khu); HDSD cập nhật; kịch bản thử `TongQuan_TienDo.mjs`; `ThuTay.mjs` tự tắt hộp nhắc "Bật thông báo MES" khi chụp ảnh thử. Máy tính/tablet đang mở Tổng quan cần tải lại trang (F5).
- **Kiểm tra:** ChuTrinh MesWeb + overview + TongQuan_TienDo.mjs: 1 trang × 3 cỡ, 0 lỗi (MES_THU). Gói chỉ Web (không SQL, không Collector).
- **ĐÃ CÀI 10/12/2026 16:18:35** (gói `2026-12-10f_tien_do_ca_po_tuan`, Backup `C:\InjectionMES\Backup\2026-12-10f_tien_do_ca_po_tuan_20261210_161826`). MesWeb Running, web cổng 80 trả 200.
- **Quay lại:** dừng MesWeb, chép `Backup\...\Web` vào `Web` (hoặc `git revert` commit gói rồi cài lại).

## 2026-12-10e_mold24_ten_sumi – MOLD24 FANUC dùng tên tag Sumitomo + màn hình FANUC hiện giá trị MOLD24
- **Lý do:** anh Sơn yêu cầu ghép tag MOLD24 FANUC với tag theo dõi Sumitomo; màn hình Giá trị hiện tại làm giống màn hình máy (ảnh 01/12 máy F766).
- **Ghép tag:** trùng sẵn CycleTime_s, InjTime_s, Cushion_mm, PlastStartPos_mm; đổi PlastTime_s→ChargeTime_s, VPPosAct_mm→ChargeEnd_mm, PeakPress→InjPressPeak (Fill peak – anh Sơn chọn); giữ riêng PlastEndPos_mm, VPPressAct, Backflow_mm, Temp*Act (Sumi không có tag cùng nghĩa).
- **Thay đổi:** SQL 96 (mẫu ROBOSHOT-S2000I Mold24.Cols; Shot.Params + Sample.Params từ 10/12 đổi khóa, trừ máy Sumitomo; ParamCurrent đổi tên; xóa 3 nhãn cũ); 95_Mold24.sql dùng tên mới; API /api/shots/recent thêm cột Params; app.js fanucScreen: hàng H.tại nhiệt thực 5 vùng, khối 1 CHU KÌ (9 thông số), bảng shot 11 cột, giá trị null hiện "—". Không đổi schema, không đổi Collector.
- **Kiểm tra:** MES_THU: SQL 96 chạy 2 lần (lần 1: 70 shot, 1 mẫu, 9 giá trị hiện tại, 3 nhãn; lần 2: 0), A-03 hiện đủ giá trị, 1366/375 không tràn; ChuTrinh lookup 0 lỗi; review độc lập không lỗi nghiêm trọng. Code: Sonnet (Hydrogen hết hạn mức), Claude sửa nhỏ.
- **Hạn chế:** máy chưa gọi cổng 9100 (A-01, A-02, A-24, B-01) hiện "—"; HDSD chưa có mục màn hình FANUC.
- **ĐÃ CÀI 10/12/2026 15:58:37** (gói `2026-12-10e_mold24_ten_sumi`, Backup `C:\InjectionMES\Backup\2026-12-10e_mold24_ten_sumi_20261210_155824`). SQL 96 trên DB MES: lần 1 (lúc cài) mẫu 1, Shot.Params 362 dòng, Sample.Params 5, ParamCurrent đổi tên 18, xóa sót 0; lần 2 (sau ~2 phút, dọn shot tên cũ do Collector chưa nạp cấu hình) Shot.Params 6 dòng, ParamCurrent xóa sót 3, ShotConKhoaCu = 0. Kiểm: ParamCurrent tên cũ = 0; 8 máy gửi InjPressPeak trong 5 phút; MesWeb + InjectionCollector Running; web cổng 80/8080 trả 200; Collector log không [ERROR] mới; ChuTrinh lookup 1 trang × 3 cỡ 0 lỗi.
- **Quay lại:** `git revert` commit gói rồi cài lại Web (hoặc chép `Backup\...\Web` vào `Web` sau khi dừng MesWeb); dữ liệu đổi tên quay lại bằng REPLACE ngược trên Shot.Params/Sample.Params/ParamCurrent (ChargeTime_s→PlastTime_s, ChargeEnd_mm→VPPosAct_mm, InjPressPeak→PeakPress, chỉ máy FANUC, từ 10/12).

## 2026-12-10d_mold24 – Thu dữ liệu FANUC MOLD 24i: nhiệt độ thực + 10 thông số giám sát từng shot cho mọi máy FANUC
- **Lý do:** FOCAS không có nhiệt thực / áp đỉnh / đệm (đã dò 09/12). Máy FANUC có tùy chọn MOLD 24i (máy là TCP client gọi vào máy chủ cổng 9100). Giao thức dịch ngược + đính chính theo thực tế: `TaiLieu/MOLD24_GiaoThuc.md`; công cụ thử `CongCu/Mold24/ThuMold24.cs`.
- **Thay đổi:** (1) Collector `Drivers/Mold24Server.cs` (mới): 1 cổng TCP dùng chung, nhận máy theo IP; chỉ gửi bắt tay 0x0100 (cờ nhiệt 0 = °C), hỏi 0x0020 mỗi 1 s, ACK gói máy đẩy (kể cả xin giờ: ACK rỗng, không ghi đồng hồ máy). (2) `FocasDriver.cs`: nhiệt live vào ParamCurrent/Sample (Monitor); dòng Promoni ghép vào `Shot.Params` theo số shot (bộ đếm FOCAS D8232 = cột 10 Promoni); Promoni tới ~8,5 s sau bộ đếm → giữ bộ đếm tối đa `mold24WaitMs` (15 s), giờ shot vẫn là lúc bộ đếm tăng; không bao giờ trả bộ đếm nhỏ hơn giá trị đã trả (chống shot trùng). (3) `SysSettings`: mold24Enabled, mold24Port 9100, mold24PollMs 1000, mold24AliveSec 60, mold24WaitMs 15000. (4) SQL 95: 11 nhãn ParamLabel mới; khối `Mold24` trong mẫu ROBOSHOT-S2000I (TempMap VP/N1/N2/N3/KD, Cols 4,5,6,7,8,9,15,27,72,90 ghép với màn hình A-03); bật mold24Enabled. (5) Tường lửa: luật "MES MOLD24 9100" (192.168.10.0/24) thêm tay 10/12. Không đổi schema.
- **Kiểm tra:** A-03 chạy thật (công cụ thử): 10 cột khớp màn hình 3/3 shot. MES_THU + Collector thử song song bản thật, 22 máy FANUC: 18 máy bắt tay; 6 máy chạy có 100% shot sau bắt tay đủ 10 thông số, ShotDelta = 1, giờ shot lệch bản thật < 1 s; 13 máy có nhiệt 5 vùng. Review độc lập: sửa 1 lỗi nghiêm trọng (shot trùng khi MOLD24 nối lại) + 3 lỗi nhỏ. SQL 95 chạy 2 lần + 99_SelfTest đạt. ChuTrinh: trang lookup 0 lỗi.
- **Hạn chế:** A-01, A-02, A-24, B-01 chưa gọi vào cổng 9100 (kiểm cấu hình MOLD 24i trên máy). Shot trước lúc máy bắt tay không có giá trị MOLD24. Chưa ghép: khung "HIỆN TẠI", điện năng (lệnh 0x0080/1101), vài cột Promoni (41, 49, 89…). Đồng bộ giờ máy: chưa đạt, ghi ở TIEP_TUC.
- **Ghi chú tên:** chữ d trùng ký hiệu gói agent 2026-12-10d (commit 18006fa) – khác tên đầy đủ, không ảnh hưởng cài.
- **ĐÃ CÀI 10/12/2026 15:27:40** (gói `2026-12-10d_mold24`, Backup `C:\InjectionMES\Backup\2026-12-10d_mold24_20261210_152732`). Kiểm sau cài: dịch vụ InjectionCollector Running; sau 8 phút: 19 máy bắt tay OK, 0 [ERROR]; 194 shot có PeakPress (12 máy); ParamCurrent TempNozzleAct 13 máy. Quay lại: đặt mold24Enabled = false trên trang Quản trị (Collector tự áp dụng ≤ 60 s) hoặc `git revert` commit này rồi cài lại Collector.

## 2026-12-10e_agent_p4 – MES Agent P4: chat kiểm allowlist truy vấn, khóa chống trùng alarm ổn định, bỏ giờ bàn giao sai trong bộ nhớ, trần tầng nạp sẵn chung (không đóng gói, sửa thẳng worker)
- **Lý do:** rà soát tiếp theo nguyên tắc cốt lõi (`.agents/skills/injection-mes/references/agent-core-principles.md`): A5 chat AI gọi được truy vấn nội bộ ngoài allowlist; A2 khóa `CRITICAL_ALARM` lấy `LastAt` trong view 24 giờ trượt → alarm lặp sinh event mới (A-18: 8 event / 3 ngày); B6 MEMORY.md + chỉ thị bàn giao ghi 07:45/19:45 trong khi cấu hình chạy 07:50/19:50; B4 lượt live cắt tầng nạp sẵn ở 32 KB, lệch guardrail Dreaming 15 KB, INDEX.md không có trần.
- **Thay đổi:** (1) `tools.py` `ChatToolExecutor`: `sql_read_query` ngoài `LIVE_SQL_QUERIES` → từ chối, không gọi DB. (2) `watcher.py`: khóa `ALARM:<máy>:<loại>` (bỏ mốc thời gian), cửa sổ chống trùng `alert_alarm_dedup_min` mặc định 720 phút (`config.py`, `config.example.json`). (3) `init_memory.py`, `dreaming_job.py`, docstring `watcher.py`: bỏ số giờ bàn giao, ghi "theo cấu hình `handover_times`"; `config.example.json` 07:50/19:50; vá tay bộ nhớ thật `MEMORY.md`, `instructions/shift_handover.md`, `INDEX.md`. (4) `memory_io.py` hằng chung `PRELOAD_MAX_*` (MEMORY 15 KB/150 dòng, INDEX 8 KB, policy 8 KB); `runner.py` `read_preload` đọc có trần + log cảnh báo khi cắt; Dreaming dùng chung hằng, cảnh báo log khi INDEX.md vượt trần. (5) Ghi ngoại lệ đã duyệt vào nguyên tắc: chat dùng hàng đợi `AgentChat` riêng, PARAM_DIFF ghi thẳng outbox 0-token, Dreaming được dọn file cũ. (6) Bài thử mới `scripts/test_p4.py`.
- **Kiểm tra:** `test_p4.py` 13/13, `test_p3.py` 7/7, `test_p2_an_toan.py` 6/6, `test_dreaming_merge.py` 14/14, `test_process_drift.py` 5/5; `run_test_e2e.py` MES_THU **11/11 ĐẠT**. Trước sửa, Agent chạy thật từ 08:04: 0 lỗi, inbox không kẹt/trùng, outbox không trùng thẻ mở. Lưu ý: cùng máy + cùng loại alarm chỉ sinh 1 event / 12 giờ (chỉnh `alert_alarm_dedup_min`). Sửa code do subagent Sonnet (Hydrogen hết hạn mức), Claude review.
- **ĐÃ CÀI 10/12 12:59** (khởi động lại `InjectionMES_AgentWorker`; không SQL, không Web, không Collector); log sau cài 0 lỗi. Quay lại: `git revert` commit này rồi khởi động lại `InjectionMES_AgentWorker`.

## 2026-12-10c_agent_p3 – MES Agent P3: phản hồi Bỏ qua thành tín hiệu học, báo Trợ lý AI ngừng chạy, dọn dữ liệu cũ, chỉ dẫn AI khớp code
- **Lý do:** tiếp rà soát theo nguyên tắc cốt lõi (`.agents/skills/injection-mes/references/agent-core-principles.md`): A2 mọi tín hiệu qua inbox, A6 "bắt đầu im lặng" – học từ cảnh báo bị bỏ qua, A7 lỗi không im lặng, B tầng dưới không phình vô hạn, B6 chỉ dẫn không lặp số liệu sai với code.
- **Thay đổi:** (1) Web `AgentApi.cs`: bấm Bỏ qua (DISMISSED) thẻ ALERT đang mở → ghi event `ALERT_DISMISSED` (outboxId, máy, task, tiêu đề, dedupKey, người bấm) vào `AgentEventInbox`. (2) Web `Notify.cs`: luật thông báo mới `AGENT_DOWN` "Trợ lý AI ngừng chạy" (nhóm Trợ lý AI, mặc định 15 phút, Kỹ thuật + Quản trị, nhắc 6 giờ/lần tối đa 3) – kiểm khóa `MesAgentWorker` bằng `APPLOCK_TEST`. (3) Agent `runner.py`: xử lý `ALERT_DISMISSED` 0-token → ghi `notes/daily` dòng `[Phản hồi] Bỏ qua cảnh báo…`; Dreaming được dặn ghi nhận cảnh báo hay bị bỏ qua vào wiki máy. (4) `dreaming_job.py` `prune_old_files`: trước mỗi lượt Dreaming xóa transcripts / notes/daily / outbox_log và log worker/dreaming/chat/usage cũ hơn `memory_retention_days` (90). (5) Chỉ dẫn `live_policy` (init_memory.py + file đang chạy trong memory): bỏ "≥5 shot / hẹn 10 phút" lệch code, tool `schedule_followup` tối thiểu 30 phút; IO_OFFLINE hẹn +30. (6) Sửa dữ liệu thử E2E TEST 9 (bản điều kiện giả đặt trước đợt chỉnh thật sớm nhất trong 6 giờ) – lỗi chỉ ở bài thử, không phải production.
- **Kiểm tra:** `test_p3.py` 7/7, `test_p2_an_toan.py` 6/6, `test_dreaming_merge.py` 14/14; `run_test_e2e.py` MES_THU **11/11 bài ĐẠT** (63 ca); review độc lập không lỗi chặn; MES_THU: Bỏ qua tạo đúng 1 `ALERT_DISMISSED`, tiếng Việt lưu đúng; ChayKiemTra handover 3 cỡ 0 lỗi. Lưu ý: máy không cài Agent cần tắt luật AGENT_DOWN; file đã xóa vẫn nằm trong lịch sử git của thư mục memory.
- **ĐÃ CÀI 10/12** – Agent: khởi động lại `InjectionMES_AgentWorker` 08:04 (trước Web); Web: gói `CapNhat\2026-12-10c_agent_p3` cài 08:06:18, Backup `C:\InjectionMES\Backup\2026-12-10c_agent_p3_20261210_080610`. Quay lại: `git revert` commit này + khởi động lại worker; Web: chép Backup\…\Web vào `Web` (dừng MesWeb trước).

## 2026-12-10_agent_p2 – MES Agent vận hành an toàn: allowlist truy vấn AI, báo người trực khi AI lỗi, tự đóng cảnh báo IO/trôi/không gắn máy, tự kiểm bỏ qua sự kiện chờ do hết token (không đóng gói, sửa thẳng worker)
- **Lý do:** rà soát P2 vận hành an toàn theo các nguyên tắc A4, A5, A6, A7 trong `.agents/skills/injection-mes/references/agent-core-principles.md`: siết quyền truy vấn của LLM, không nuốt im lặng event chuyển `ERROR`, tự đóng cảnh báo hết hiệu lực không tốn token và tránh tự kiểm `STUCK_EVENT` báo nhầm các sự kiện đang chờ do chạm trần ngân sách token.
- **Thay đổi:** (1) `tools.py`: tách `LIVE_SQL_QUERIES` dùng chung cho schema `enum` và kiểm tra đầu vào trong `LiveToolExecutor._dispatch` (`ValueError` nếu ngoài allowlist). (2) `db.py` + `worker.py`: `release_for_retry` trả danh sách dòng `ERROR` qua `OUTPUT INSERTED`; `worker.py` thêm `_publish_ai_fail` đẩy cảnh báo `WARN` (`AI_FAIL|<EventType>|<MachineCode hoặc ->`, chống trùng DB 6 giờ, bỏ qua `FOLLOWUP_CHECK`, `AGENT_FEEDBACK`, `ALERT_RESOLVED`, `TASK_CLOSE`, `SHIFT_NOTE`). (3) `config.py` + `db.py` + `watcher.py`: thêm ngưỡng `alert_resolve_io_min=15`, `alert_resolve_drift_min=270`, `alert_resolve_nomc_hours=12`; `open_alerts` bỏ lọc `MachineCode IS NOT NULL`; `_sweep_auto_resolve` tự đóng `IO_OFFLINE` (dữ liệu mới ≥ 15 phút), `PROCESS_DRIFT` (đang chạy không tái diễn ≥ 270 phút) và cảnh báo không gắn máy / không có `|` (≥ 12 giờ). (4) `db.py`: `self_audit_stuck_events` loại trừ `ErrorText LIKE N'%trần ngân sách token%'` ở cả hai nhánh `cond_sql`. (5) Thêm kiểm thử không cần DB `src/MesAgent/scripts/test_p2_an_toan.py`.
- **Kiểm tra:** `py_compile` toàn bộ Agent đạt; `test_p2_an_toan.py` ĐẠT 6/6; `test_process_drift.py` 5/5; `test_dedup_replay.py` không cảnh báo lặp; review độc lập không lỗi. `run_test_e2e.py` (MES_THU) đạt TEST 1–8, dừng ở TEST 9 ca PARAM_DIFF – lỗi có sẵn, bản HEAD trước sửa cũng dừng đúng chỗ đó (việc mở). Lưu ý: cảnh báo không gắn máy (kể cả `AI_FAIL`, `DREAM_FAIL`) tự đóng sau 12 giờ không cập nhật. Hydrogen hết hạn mức giữa lượt (chèn lặp 3 khối `_publish_ai_fail` trong `worker.py`) – Claude gỡ lặp.
- **ĐÃ CÀI 10/12 07:35** (khởi động lại `InjectionMES_AgentWorker`; không SQL, không Web, không Collector); log sau cài 0 lỗi, tự đóng 2 thẻ PROCESS_DRIFT cũ. Quay lại: `git revert` commit này rồi khởi động lại `InjectionMES_AgentWorker`.

---

## 2026-12-10_agent_p1 – MES Agent sửa 3 lỗi lệch nguyên tắc cốt lõi (Dreaming đè dữ liệu worker, chống trùng kiểm file, Sửa sai AI đóng cả loạt) (không đóng gói, sửa thẳng worker)
- **Lý do:** rà soát theo 2 bài Anthropic 11/2026 (always-on agents, agent memory); nguyên tắc ghi ở `.agents/skills/injection-mes/references/agent-core-principles.md` (B5 Dreaming chỉ ghi vùng sở hữu; A6 chống trùng kiểm DB, phản hồi đúng phạm vi).
- **Thay đổi:** (1) `dreaming_job.py`: `snapshot_to_staging` trả `snapshot_ts`; `atomic_swap_and_commit` chỉ ghép vùng Dreaming sở hữu (`MEMORY.md`, `wiki/**` trừ `wiki/profiles/**`, `tasks/*.md`, `tasks/archive/*.md`) qua file tạm `.dreamtmp` + `os.replace`, giữ nguyên file worker có `mtime > snapshot_ts` (kể cả task đang mở bị archive trong staging), giữ nguyên `transcripts`/`notes`/`outbox_log`/`instructions`/`wiki/profiles`, gọi `rebuild_index` + `_ensure_profiles_in_index` trong lock và trả danh sách task thực sự được archive cho `run_dreaming` (`do_git` cho phép tắt khi test). (2) `db.py` + `tools.py`: thêm `outbox_closed_recently(dedup_key, minutes)` kiểm tra `AgentOutbox` đã đóng/bỏ qua (`RESOLVED`/`DISMISSED`); `publish_outbox` dùng DB thay cho `was_outbox_sent_recently` (lỗi DB log warning và không chặn cảnh báo; cảnh báo NEW/ACK vẫn qua `merge_open_alert_by_group`). (3) `db.py` + `runner.py`: `dismiss_outbox_for_feedback(outbox_id, ref_task_id)` chỉ đóng đúng thẻ theo `OutboxId` (`NEW`/`ACK`) hoặc `RefTaskId` (`NEW`), bỏ nhánh đóng mọi cảnh báo NEW 24h theo máy. (4) Thêm bài thử độc lập `src/MesAgent/scripts/test_dreaming_merge.py`.
- **Kiểm tra:** `test_dreaming_merge.py` ĐẠT 14/14 (transcripts/notes/outbox_log worker ghi sau snapshot còn nguyên, task worker sửa sau snapshot không bị archive, wiki/profiles không bị đè, INDEX phản ánh file mới); E2E MES_THU TEST 6–8 (Dreaming guardrail, archive, git, feedback) đạt; review độc lập không lỗi chặn – đã sửa thêm: chỉ xóa task live khi ghi archive thành công.
- **ĐÃ CÀI 10/12 07:35** cùng 10d (khởi động lại `InjectionMES_AgentWorker`; Dreaming dùng bản mới từ lượt 02:30 tới). Quay lại: `git revert` commit này rồi khởi động lại `InjectionMES_AgentWorker`.

---

## 2026-12-10b_loc_o_tong_quan – Tổng quan: bấm ô tổng trạng thái để lọc máy
- Gói: 2026-12-10b_loc_o_tong_quan · cài 2026-12-10 06:33:58 · Backup: `C:\InjectionMES\Backup\2026-12-10b_loc_o_tong_quan_20261210_063346`
- Trang Tổng quan (`#tongquan`): 4 ô tổng trạng thái (Chạy / Dừng / Lỗi / Mất kết nối) bấm được (class `.sbox.flt`); ô đang lọc có `.on` viền `var(--accent)` nền `var(--accent-soft)`.
- Biến `stFilter` trong `pageOverview`: thẻ máy khác trạng thái không vẽ; ô tổng, OEE, KH vẫn tính đủ máy trong Khu. Bấm lại ô để bỏ lọc, hiện tất cả.
- Lọc chạy cùng tab Khu, giữ qua lần làm mới 30 s, mất khi rời trang.
- Màn hình đang mở cần tải lại trang (F5) để nhận bản mới.
- File: `app.js` (pageOverview), `app.css`. Kiểm: `node --check`; mẫu mô phỏng anh Sơn duyệt; không chạy MES_THU (ngoại lệ chỉ giao diện).

## 2026-12-10a_mau_may_dung_loi – Thẻ máy Tổng quan: máy Dừng màu vàng, máy Lỗi chia mức theo thời gian
- Gói: 2026-12-10a_mau_may_dung_loi · cài 2026-12-10 06:30:07 · Backup: `C:\InjectionMES\Backup\2026-12-10a_mau_may_dung_loi_20261210_062955`
- Trang Tổng quan (`#tongquan`): thanh đầu thẻ máy Dừng dùng `var(--warn)` chữ `var(--warn-ink)` (class `.idle-y`).
- Máy Lỗi dưới 5 phút: nền `var(--err-line)` chữ `var(--err-ink)` (`.al-new`); 5–30 phút giữ `var(--alarm)`; từ 30 phút thêm viền trong 3px `var(--alarm)` quanh thẻ (`.al-long`, box-shadow inset, không đổi kích thước thẻ).
- Ô tổng "Dừng" đổi sang `var(--warn)`.
- Mốc 5/30 phút cố định (anh Sơn chọn không cấu hình), dựa trên `r.StatusMinutes`.
- Màn hình đang mở cần tải lại trang (F5) để nhận bản mới.
- File: `app.js` (pageOverview), `app.css`. Kiểm: `node --check`; mẫu mô phỏng anh Sơn duyệt; không chạy MES_THU (ngoại lệ chỉ giao diện).

## 2026-12-09l_the_may_chu_ky – Thẻ máy Tổng quan: chu kỳ thực/chuẩn, OEE sát cạnh phải
- Gói: 2026-12-09l_the_may_chu_ky · cài 2026-12-09 22:55:58 · Backup: `C:\InjectionMES\Backup\2026-12-09l_the_may_chu_ky_20261209_225551`
- Ô "Chu kỳ (s)" đổi thành "Chu kỳ" dạng thực/chuẩn (VD 40,0/42), bỏ đơn vị; số thực xanh khi đạt, cam khi chậm hơn chuẩn ≥ `cycleSlowPct` % (mặc định 5, Quản trị chỉnh được); "/chuẩn" chữ xám.
- Dòng tên khuôn bỏ "· chuẩn X s" (đã có ở ô Chu kỳ).
- OEE: máy tính căn phải sát cạnh thẻ; điện thoại "OEE 99%" sát nhau căn phải.
- File: `app.js` (pageOverview), `app.css`. Thử MES_THU trang overview 1366/768/375: 0 lỗi.

## 2026-12-09k – Tự kiểm Agent đọc toàn bộ log (Agent, Dreaming, Collector, Web) + cài đặt bỏ qua lỗi thiết bị/mạng
- **Lý do:** anh Sơn yêu cầu bộ tự kiểm đọc toàn bộ log; trước chỉ đọc `MesAgent\Logs\worker_*.log`.
- **Thay đổi:** (1) `self_audit.py` luật LOG_ERROR đọc thêm `MesAgent\Logs\dreaming_*.log`, `Collector\Logs\collector_*.log` (mức WARN/ERROR/FATAL, có mili giây), `Web\Logs\web_*.log` (không có mức – dòng chứa "lỗi/exception/thất bại/failed" coi là ERROR); thư mục suy từ `log_dir` hoặc `collector_log_dir`/`web_log_dir`; thiếu thư mục → bỏ qua im lặng; chữ ký nguồn Agent giữ nguyên, nguồn khác `LOG_ERROR|<NGUON>|…`; Evidence ghi nguồn + file, khung stack C# (InjectionCollector/MesWeb); lỗi Collector/Web chỉ chẩn đoán. (2) Cài đặt hệ thống nhóm Agent `agentSelfAuditLogIgnore` "Bỏ qua lỗi chứa (thiết bị/mạng)" – mặc định EW_SOCKET, lỗi socket, Kết nối thất bại, connection attempt failed, transport connection, Modbus exception, khung có dữ liệu, nonexistent network connection, network name is no longer available, semaphore timeout (đồng bộ `self_audit_log_ignore` sang `MesAgent\config.json` khi bấm Lưu). (3) `test_self_audit.py` thêm ca Collector (loại trừ + stack C#), Web (BOM, loại trừ, Invalid column name), Dreaming.
- **Kiểm tra:** test_self_audit đạt 2 chế độ (new1=7, new2=0); MSBuild 0 lỗi; mes-reviewer không lỗi nặng (đã sửa: thiếu thư mục không ghi cảnh báo, lỗi đọc 1 file vẫn đọc file kia). Chạy trên log thật 09/12 (DB giả): 2 hồ sơ – lỗi quyền BugReport (đã sửa ở 09m) và **Web: "Báo cáo shot UIL: lỗi tự tạo – Sheet RUBBER,INECTION không có cột ngày" lặp** (lỗi thật mới); 246 cảnh báo Sumitomo khung rỗng + lỗi socket Collector bị loại trừ đúng.
- **ĐÃ CÀI 09/12 20:36** (khởi động lại `InjectionMES_AgentWorker` 20:35; gói Web `CapNhat\2026-12-09k_tu_kiem_doc_toan_bo_log`). Quay lại: `git revert` commit này + khởi động lại worker; Web: chép `Backup\2026-12-09k_tu_kiem_doc_toan_bo_log_20261209_203630\Web` vào `Web` (dừng MesWeb trước).

---

## 2026-12-09m – Tự kiểm Agent: cấp quyền đọc BugReport/AlarmLog + luật LOG_ERROR bắt lỗi lặp chậm và lỗi quyền SQL (không đóng gói, sửa thẳng worker)
- **Lý do:** log Agent 15:09–17:15 lặp `[TuKiem] Lỗi tra DoneAt … SELECT permission was denied on the object 'BugReport' (229)` 30 phút/lần → bản 09l (không báo lại lỗi đã sửa) không có tác dụng trên MES thật (`mes_agent_ro` không đọc được `BugReport`). Bộ tự kiểm không tự phát hiện được vì luật LOG_ERROR bỏ qua mọi dòng `[TuKiem]` và chỉ xét ≥ 5 lần/60 phút. Rà toàn bộ đối tượng Agent dùng: truy vấn `alarm_last` (watcher pin thấp + tool) cũng thiếu quyền `AlarmLog`/`Machine`.
- **Thay đổi:** (1) SQL `94_AgentQuyenCot.sql`: GRANT SELECT **theo cột** cho `mes_agent_ro` – `BugReport(Source, Signature, Status, DoneAt)` (không cấp cột nội dung/người gửi), `AlarmLog(MachineId, StartTime, EndTime, Message)`, `Machine(MachineId, Code, Enabled)`; `99_SelfTest.sql` kiểm 11 cột bằng `EXECUTE AS USER = 'mes_agent_ro'`. (2) `self_audit.py` `_check_log_error`: đọc cửa sổ 6 giờ; tạo hồ sơ khi lặp nhanh (≥ ngưỡng/60 phút như cũ), lặp chậm (≥ 3 lần trong 6 giờ, trải ≥ 60 phút) hoặc lỗi quyền/schema SQL (229/208/207, Invalid object/column, ≥ 2 lần); không bỏ qua dòng `[TuKiem] Lỗi…`; Evidence ghi lý do + gợi ý sửa bằng GRANT; chữ ký giữ nguyên. (3) `test_self_audit.py`: thêm ca lặp chậm, lỗi quyền `[TuKiem]`, lỗi hiếm (không báo).
- **Kiểm tra:** MES_THU: SelfTest trước 94 báo thiếu 11 cột → sau 94 thiếu 0, chạy 94 hai lần đạt; truy vấn DoneAt + alarm_last chạy được dưới `mes_agent_ro`, cột `Title` vẫn bị chặn. `test_self_audit.py` đạt cả 2 chế độ (new1=4, new2=0, new3=0, new4=1). Chạy luật mới trên log thật 09/12: chỉ 1 hồ sơ (lỗi quyền BugReport), không báo nhiễu. MES: 94 + 99_SelfTest TẤT CẢ ĐỀU ĐÚNG.
- **ĐÃ CÀI 09/12 20:19** (SQL 94 lên MES, khởi động lại `InjectionMES_AgentWorker`; không Web, không Collector). Quay lại: `git revert` commit này rồi khởi động lại worker; quyền theo cột để lại vô hại (hoặc `REVOKE SELECT ON dbo.BugReport/AlarmLog/Machine FROM mes_agent_ro`).

---
## 2026-12-09l – Tự kiểm Agent không báo lại lỗi đã sửa bằng bằng chứng cũ (không đóng gói, sửa thẳng worker)
- **Lý do:** anh Sơn 09/12: báo lỗi trong Trợ giúp đã xử lý nhưng Agent lại báo lại. Luật DUP_ALERT quét cảnh báo 12 giờ; BL-2 (PARAM_DIFF phát trùng) đóng 07:52 thì 08:52 Agent tạo BL-4 từ chính các cảnh báo A-23 cũ (05:04–05:34, trước bản sửa 67d3e04).
- **Thay đổi:** dùng cột sẵn có `BugReport.DoneAt` làm thời điểm xử lý (không đổi schema). `db.py` thêm `get_self_issue_done_at()` (MAX DoneAt hồ sơ agent `DaSua`/`DaCai` cùng Signature); `self_audit.py`: DUP_ALERT chỉ tính cảnh báo `CreatedAt > DoneAt` (cụm còn ≥ 2 mới báo), LOG_ERROR chỉ tính dòng log sau DoneAt; STUCK_EVENT giữ nguyên. Lỗi tra DoneAt chỉ ghi cảnh báo log, không chặn báo cáo.
- **Kiểm tra:** `scripts/test_self_audit.py` trên MES_THU đạt cả 2 chế độ (thêm ca: đóng hồ sơ → chạy lại 0 hồ sơ mới; 2 cảnh báo trùng sau DoneAt → đúng 1 hồ sơ mới; lưu ý cột datetime2(0) nên thử chờ 1,1 s). Trên MES thật sau khởi động lại: lượt tự kiểm không cộng dồn BL-4 (HitCount giữ 13).
- **ĐÃ CÀI 09/12 14:54** (khởi động lại `InjectionMES_AgentWorker`; không SQL, không Web, không Collector). Quay lại: `git revert` commit này rồi khởi động lại task Agent.

---
## 2026-12-09j_canh_bao_troi_thong_so – MES Agent cảnh báo sớm thông số quá trình đang trôi (PROCESS_DRIFT)
- **Lý do:** anh Sơn 09/12 duyệt mục 1 đề xuất sau gói 2026-12-09k: AI chỉ thấy xu hướng thông số khi có sự kiện khác; đo thật 09/12 thấy TempH307 (nhiệt nước) tăng +23..36% đồng thời B-06..B-10 và Cushion B-06/B-07 +18..34% mà không ai được báo.
- **Thay đổi:** (1) `watcher.py`: luật 0-token mỗi lượt quét 15 phút – `process_drift_scan` (db.py: `vw_AgentMachineNow` CROSS APPLY `fn_AgentProcessTrend`, cửa sổ 2h, N ≥ 30, |nền| ≥ 1) → lọc thông số theo mẫu, |DriftPct| ≥ ngưỡng, máy đang chạy, bỏ 45 phút đầu sau lắp khuôn; ≥ 3 máy cùng trôi 1 thông số → 1 sự kiện cụm `PDRIFT_CL:{thông số}`, còn lại 1 sự kiện/máy `PDRIFT:{máy}`; chống trùng 240 phút; hàm thuần `build_drift_events`. (2) `runner.py`: PROCESS_DRIFT được phép cảnh báo + hướng dẫn đánh giá (cụm thường do nguyên nhân chung: nước làm mát/môi trường/vật liệu; WARN mặc định, HIGH khi có dấu hiệu NG/QC). (3) Cài đặt hệ thống nhóm Trợ lý AI: `agentDriftEnabled` (bật), `agentDriftPct` (10 %), `agentDriftParams` (`Temp*,Cushion_mm,InjPressPeak,HoldPressPeak,ChargeTime_s,InjTime_s,VpTime_s`), `agentDriftClusterMin` (3 máy) – đồng bộ sang `MesAgent\config.json` khi bấm Lưu (chưa lưu thì Agent dùng mặc định trong `config.py`). (4) Bài thử `src/MesAgent/scripts/test_process_drift.py`.
- **Kiểm tra:** test_process_drift 5/5; e2e 11/11 (MES_THU, mock); MSBuild MesWeb 0 lỗi; ChuTrinh syscfg 0 lỗi × 3 cỡ; chạy luật trên MES thật chế độ không ghi: 0,5 s, 2 cụm (TempH307 5 máy, Cushion_mm 3 máy) – phát hiện và sửa lỗi quyền (`mes_agent_ro` không SELECT `dbo.Machine` → quét qua `vw_AgentMachineNow`); mes-reviewer không lỗi nặng (đã sửa mẫu rỗng → mặc định, bỏ NaN). Sau cài: 15:30 tạo cụm TempH307 (4 máy) + B-06, B-07 → AI ra 3 cảnh báo (cụm WARN; B-06 HIGH vì khớp QC "loang" sáng 09/12; B-07 WARN).
- **ĐÃ CÀI 09/12 15:30** (gói Web; MesAgent chạy thẳng từ `src`, đã khởi động lại `InjectionMES_AgentWorker`). Quay lại: tắt "Cảnh báo sớm thông số quá trình đang trôi" trong Cài đặt hệ thống (bấm Lưu) – hoặc `git revert` commit này + khởi động lại worker; Web: backup `Backup\2026-12-09j_canh_bao_troi_thong_so_20261209_152952`.

---
## 2026-12-09k – MES Agent đọc thêm dữ liệu (xu hướng thông số, check sheet NG, lịch sử khuôn/mã hàng) + cache prompt 1 giờ (không đóng gói, SQL + sửa thẳng worker)
- **Lý do:** anh Sơn 09/12 hỏi tăng dữ liệu gửi AI cho trợ lý thông minh hơn; khảo sát: dùng ~48–59% hạn mức token hiệu dụng, AI chưa đọc được Sample/Shot.Params, check sheet, MoldChange/MachineItemRun; cache_creation 600–780k token/ngày (TTL 5 phút, system prompt gộp phần tĩnh + động); Dreaming chạm trần 16 lượt. Anh duyệt nhóm 1, 2, 3 + D.
- **Thay đổi:** (1) SQL `93_AgentDuLieuMoRong.sql`: `fn_AgentProcessTrend(@MachineCode,@Hours 1–24)` (Sample + Shot.Params, nền vs 30 phút cuối, `DriftPct`, nhãn ParamLabel, bỏ SAMPLE trùng SHOT), `vw_AgentCheckSheetNg` (ô ≠ OK 31 ngày + việc NG mở), `vw_AgentMoldHistory` (thay khuôn 180 ngày, RunHours, PLANNED/UNPLANNED, quá giờ), `vw_AgentItemRunHistory`; không cột tên người; GRANT `mes_agent_ro`, `mes_app`; `99_SelfTest.sql` mục (k). (2) `db.py`/`tools.py`: query `process_trend`, `checksheet_ng`, `mold_history`, `item_run_history`. (3) `runner.py`: lượt live nạp sẵn theo máy (xu hướng 4h top 12, cond_diff 15, check sheet NG 3 ngày, khuôn 30 ngày; lỗi → rỗng); giao ca thêm `checksheet_ng_24h`, `mold_changes_24h`. (4) `llm.py`/`runner.py`/`chat.py`: system prompt tách khối tĩnh (policy) / động (MEMORY, INDEX, góp ý) bằng `SYSTEM_CACHE_SPLIT`, cache_control `ttl: 1h` cho live/handover/chat (tắt bằng `llm.cache_ttl_live = "5m"`). (5) `max_turns_dreaming` 16 → 24 (`config.py`, `dreaming_job.py`, `MesAgent\config.json`).
- **Kiểm tra:** SQL lên MES_THU đạt, SelfTest (k) đạt; thân hàm trend trên MES thật (chỉ SELECT): B-08 4h 41 dòng 166 ms (bắt TempH307 66,8→87,5 °C), A-14 24h 1,2 s; e2e 11/11 đạt (mock) + test `_build_system_blocks`; gọi API thật Haiku 2 lượt: lượt 2 đọc cache 31.536 token (API nhận ttl 1h); mes-reviewer 2 lượt không lỗi chặn. Lưu ý: FANUC dòng A hầu như chỉ gửi ShotCount → xu hướng có ý nghĩa chủ yếu với Sumitomo dòng B, A-14, A-15; MES chưa có ô check sheet NG (324 ô OK).
- **ĐÃ CÀI 09/12 15:11** (SQL 93 lên MES, `config.json` max_turns_dreaming 24, khởi động lại `InjectionMES_AgentWorker`; không Web, không Collector). Quay lại: `git revert` commit này, đặt `max_turns_dreaming` 16, khởi động lại lịch `InjectionMES_AgentWorker` (view/hàm SQL 93 để lại vô hại).

---
## 2026-12-09j – MES Agent nạp log QC KakaoTalk (QC-INJ) an toàn hơn (không đóng gói, sửa thẳng worker)
- **Lý do:** anh Sơn 09/12 yêu cầu kiểm tra cách Agent học dữ liệu nhóm chat QC-INJ; khảo sát thấy 4 rủi ro trong `agent/qc_kakao.py` / `worker.py`.
- **Thay đổi:** (1) File chat xuất sai giao diện (không phải English: 0 dòng ngày/tin, > 1 KB) không còn bị đánh dấu đã nạp trong `qc/state.json`, cảnh báo log 1 lần, trả `bad_files`; (2) lọc phiếu PQC + tiền tố trường không phân biệt dấu (giống `kakao_qc_extract.py`), dòng lẫn chữ Hàn vẫn nhận trường; thêm trường `prod_date` (ngày sản xuất từ 08:00), khóa phiếu giữ nguyên; (3) không nạp QC trong khung Dreaming 02:00–03:30, mặc định inbox `D:\MES_KakaoQC\inbox` (worker + `import_qc_kakao.py`); (4) máy hợp lệ = wiki/machines ∪ mặc định A-01..A-25, B-01..B-14 (trước thiếu A-19, A-20).
- **Kiểm tra:** parse file chat mới nhất (126 ngày, 25.300 tin) trên bản sao: cũ/mới cùng 4.304 phiếu, khóa trùng 100%, 0 trường đổi, 1.207 phiếu có prod_date khác date; thử file định dạng Hàn → bad_files, state không ghi; py_compile đạt, không BOM; mes-reviewer không lỗi chặn (góp ý dòng chữ Hàn đã sửa). Khởi động lại `InjectionMES_AgentWorker` 14:30 → log khởi động bình thường.
- **ĐÃ CÀI 09/12 14:30** (chỉ MesAgent Python; không SQL, không Web, không Collector). Phiếu cũ có `prod_date` khi file chat kế tiếp được nạp. Quay lại: `git revert` commit này rồi khởi động lại lịch `InjectionMES_AgentWorker`.

---
## 2026-12-09i_bao_mat_dang_nhap – Tăng cường bảo mật đăng nhập (gói 2–4)
- **Lý do:** anh Sơn 09/12 yêu cầu tăng cường bảo mật đăng nhập; tra AuditLog thấy truy cập từ Internet qua router (SNAT 192.168.71.1) bị coi là LAN.
- **Thay đổi:** (2) Tùy chọn `loginHttpsOutside` (mặc định bật): từ ngoài LAN đăng nhập / dùng phiên / khôi phục ghi nhớ qua HTTP → 403, phải dùng https://…:8443 (`NetZone.PlainOutside`, Api.Login, WebServer.HandleApi). (3) Tùy chọn `loginAlert`: `NotifyApi.Security` gửi thông báo loại SECURITY ("Bảo mật") tới mọi Quản trị khi khóa đăng nhập do sai nhiều lần (theo IP / tài khoản / tài khoản+IP) hoặc đăng nhập thành công từ địa chỉ ngoài chưa dùng trong 90 ngày; chống trùng 30 phút, chạy nền. `LoginThrottle.Seed()` lúc khởi động đọc "Đăng nhập thất bại" trong AuditLog để giữ đếm qua lần khởi động lại. (4) Tùy chọn `pwBlockWeak`: chặn mật khẩu chứa tên đăng nhập, 1 ký tự lặp, dãy liên tiếp, 40 mật khẩu phổ biến (chỉ khi đặt / đổi). HDSD thêm mục bảo mật.
- **Kiểm tra:** MSBuild 0 lỗi; mes-reviewer không lỗi chặn; MES_THU 8099: tạo user mật khẩu `abc12345`/`aaaaaaaa`/`12345678`/chứa tên → 400, mạnh → OK; 6 lần sai → 429 + 1 thông báo SECURITY tới 2 Quản trị; đăng nhập HTTP từ 100.111.198.54 → 403 + AuditLog "Đăng nhập bị chặn"; ChuTrinh users,notify,syscfg 0 lỗi × 3 cỡ. Chưa thử Seed (máy chủ thử chạy /nojobs).
- **Lưu ý:** router đang SNAT truy cập Internet thành 192.168.71.1 → gói 2/3 với truy cập Internet chỉ có tác dụng khi router giữ IP nguồn hoặc đóng chuyển cổng (việc của anh Sơn, gói 1 chưa làm).
- **ĐÃ CÀI 09/12/2026 14:04** (chỉ Web). Sao lưu: `C:\InjectionMES\Backup\2026-12-09i_bao_mat_dang_nhap_20261209_140446`. Quay lại: khôi phục từ Backup hoặc tắt 3 tùy chọn trong Cài đặt hệ thống → Bảo mật.

---
## 2026-12-09h_cai_dat_chu_dai – Nâng giới hạn ô chữ Cài đặt hệ thống lên 4000 ký tự
- **Lý do:** Cài đặt hệ thống báo "Từ khóa nhận ra lý do từ ghi chú: quá dài" khi bấm Lưu (mặc định `dtOtherKeywords` ~1.100 ký tự > giới hạn 200) → không lưu được bất kỳ cài đặt nào.
- **Sửa:** `src/MesWeb/SystemSettings.cs` dòng 57 `t.Length > 200` → `t.Length > 4000` (cột `WebSetting.Value` là nvarchar(max)).
- **Kiểm tra:** ChuTrinh -Build MesWeb -Trang syscfg ĐẠT 0 lỗi (1 trang × 3 cỡ); POST `/api/system/settings` với giá trị text 1.399 ký tự lưu được trên 8099.
- **ĐÃ CÀI 09/12/2026 12:30** (chỉ Web; không SQL, không Collector). Sao lưu: `C:\InjectionMES\Backup\2026-12-09h_cai_dat_chu_dai_20261209_123049`. Quay lại: khôi phục từ Backup trên hoặc `git revert` commit gói.

---
## 2026-12-09i – MES Agent tự đóng task theo dõi khi máy chạy ổn định (không đóng gói, sửa thẳng worker)
- **Lý do:** anh Sơn 09/12: task theo dõi trong Trợ lý AI không tự đóng. Tra DB: 10 task NEW, 0 task từng tự đóng; 4/10 không có timer FOLLOWUP_CHECK, 5/10 hết timer; task A-08 đã RESOLVED lúc 14:39 ngày 08/12 bị mở lại lúc 17:48 khi LLM upsert_task.
- **Thay đổi:** `agent/watcher.py` thêm `_sweep_auto_resolve_tasks` (0 token, mỗi vòng quét): đóng TASK_SNAPSHOT đang mở khi máy chạy (Status=1, dữ liệu ≤ 5 phút) liên tục ≥ `task_resolve_stable_min` (mặc định 60 phút, `agent/config.py`) và task không cập nhật trong 60 phút; file `tasks/<id>.md` đổi `open` → `monitoring`, ghi nhật ký ngày. `agent/db.py`: `publish_outbox` không còn đổi RESOLVED → NEW khi cập nhật task; thêm `open_task_snapshots`, `resolve_task_snapshot_by_id`.
- **Kiểm tra:** chạy thử vòng quét trên DB MES chặn ghi → 4/10 task sẽ đóng (A-23, A-25, A-08, B-06); khởi động lại `InjectionMES_AgentWorker` 11:38 → log đóng đúng 4 task, không lỗi.
- **ĐÃ CÀI 09/12 11:38** (chỉ MesAgent Python; không SQL, không Web, không Collector). Quay lại: `git revert` commit này rồi khởi động lại lịch `InjectionMES_AgentWorker`.

---

## 2026-12-09h – 2026-12-09g_kakao_qc_tai_len – Laptop đẩy log KakaoTalk QC lên server, Agent tự tạo báo cáo QC theo ngày
- **Lý do:** nhận log KakaoTalk nhóm QC từ laptop qua API có khóa riêng (`kakaoUploadKey`) vào `D:\MES_KakaoQC\inbox`; MES Agent tự tạo JSON/MD theo ngày sản xuất.
- **Thay đổi:** (1) MesWeb: API ẩn danh `POST /api/qc-kakao/upload` bảo vệ bằng khóa `X-Upload-Key` (cài đặt "Khóa tải log KakaoTalk QC lên server", ≥ 24 ký tự, trống = tắt), chỉ nhận `KakaoTalk_*.txt` ≤ 50 MB, giới hạn 5 lần sai / 10 phút / IP (429), giữ 7 file mới nhất; thư mục `kakaoInboxDir` mặc định `D:\MES_KakaoQC\inbox`; nhật ký Cài đặt hệ thống ghi "(đã đổi)" thay cho giá trị khóa. (2) MES Agent worker: khối `qc_extract` chạy `src/MesAgent/kakao_qc_extract.py` (script của anh Sơn) khi có file mới → `D:\MES_KakaoQC\out\YYYY-MM-DD\QC_*.json/.md` + `_data\*.csv`; lần đầu `--all`, sau đó `--days max(3, số ngày từ ngày cuối)`; bỏ khung 02:00–03:30. Có hiệu lực khi worker khởi động lại. (3) `CongCu/KakaoQC`: `kakao_export.ps1` (gốc), `GuiKakaoLenServer.ps1` (gửi HTTPS, thử lại khi lỗi mạng/5xx, mã thoát 10/11/12), `ChayHangNgay.bat`, `HUONG_DAN.md` (Task Scheduler 08:05).
- **Kiểm tra:** MES_THU 8099: POST upload 403 thiếu X-MES / sai khóa, 400 tên sai, 200 đúng + file giống bản gốc, 429 sau 5 lần sai; khóa không lọt AuditLog; `ChayKiemTra --trang=syscfg` 1 trang × 3 cỡ – 0 lỗi.
- **ĐÃ CÀI 09/12 11:28** (chỉ Web; không SQL, không Collector; không đụng worker/config Agent). Backup: `C:\InjectionMES\Backup\2026-12-09g_kakao_qc_tai_len_20261209_112757`.

---
## 2026-12-09g – View Grafana vw_DowntimePending24h cùng luật tự nối (gói `2026-12-09f_ly_do_tu_noi_tre_grafana`)
- **Lý do:** view Grafana `vw_DowntimePending24h` (TV xưởng) dùng cùng luật web gói 2026-12-09e: đoạn chưa có lý do nằm sau đoạn đã có lý do trong cùng lần dừng không tính chưa có lý do (`usp_InheritStopReason` tự nối ≤ 20 giây) – hết máy hiện rồi mất trên TV.
- **Thay đổi:** `Database\92_LyDoDungTuNoiTre.sql` (CREATE OR ALTER VIEW `dbo.vw_DowntimePending24h` thêm `PrevHasReason`, GRANT `mes_app`/`mes_grafana`); `Database\THU_TU_CAI_DAT.txt` thêm 92.
- **Kiểm tra:** MES_THU + `99_SelfTest` đạt; sau cài trên MES: view chứa `PrevHasReason` = moi, `SELECT COUNT(*)` chạy không lỗi (5 dòng).
- **ĐÃ CÀI 09/12 10:05** (chỉ SQL 92; không Web, không Collector). Không tạo Backup (gói chỉ SQL) – view cũ = bản trong `Database/91_LyDoDungDoanMo.sql`.

---
## 2026-12-09f – Lý do dừng: đoạn sau đoạn đã có lý do được tự nối, không hiện rồi mất (gói `2026-12-09e_ly_do_tu_noi_tre`)
- **Lý do:** máy đang dừng đã có lý do (tự nối) không còn hiện rồi mất trong danh sách cần nhập. Đoạn chưa có lý do nằm sau đoạn đã có lý do trong cùng lần dừng không tính "chưa có lý do" vì `usp_InheritStopReason` sẽ tự nối (trễ ≤ 20 giây). Ví dụ B-02 sáng 09/12 bật/tắt EMERGENCY liên tục.
- **Thay đổi:** `src\MesWeb\Api.cs` – `DtGroupSql` thêm cột `PrevHasReason` (MAX có lý do của các đoạn trước trong cùng lần dừng), `NoReason` bỏ qua đoạn có `PrevHasReason = 1`; ảnh hưởng chung trang Nhập lý do dừng, số đếm badge, Notify, DowntimeAuto. Chưa đổi view `vw_DowntimePending24h` (SQL 91, Grafana).
- **Kiểm tra:** `ChuTrinh -Trang downtime` 1 trang × 3 cỡ – 0 lỗi.
- **ĐÃ CÀI 09/12 10:01** (chỉ Web; không SQL, không Collector). Backup: `C:\InjectionMES\Backup\2026-12-09e_ly_do_tu_noi_tre_20261209_100149`.

---
## 2026-12-09e – Lý do dừng: đoạn đang mở không tính "chưa có lý do", mã gộp lấy mã dài nhất (gói `2026-12-09d_ly_do_doan_mo`)
- **Lỗi:** trang Lý do dừng hiện "Nhiều lý do (còn 1 lần chưa có)" và bắt nhập lại dù đã gán lý do — do đoạn dừng mới Collector vừa sinh (ReasonCode NULL) chưa được timer tự nối (60 s) mà vẫn bị đếm NoReason. Máy chớp trạng thái liên tục (A21) gần như lúc nào cũng có đoạn như vậy.
- **Lỗi phụ:** mã của lần dừng lấy MIN(ReasonCode) theo chữ cái → lần dừng KHONGKH 7 giờ + KHAC 7 phút hiện KHAC.
- **Sửa:** `src/MesWeb/Api.cs` DtGroupSql — thêm IsOpen (đoạn cuối máy), CTE k0 (RcSec, GrpHasReason), NoReason bỏ đoạn đang mở khi lần dừng đã có lý do; ReasonCode = mã có tổng giây lớn nhất (RR = 1). `Database/91_LyDoDungDoanMo.sql`: vw_DowntimePending24h cùng luật NoReason.
- **Kiểm:** MES_THU 3 trang (downtime, machine, oee) × 3 cỡ 0 lỗi; ca giả đoạn đang mở NoReason 1 → 0; DB MES (SELECT) từ 06:00: 38 lần dừng, NoReason>0 vẫn 4, chỉ đổi mã A21 + máy 9 KHAC → KHONGKH; tốc độ 216 → 209 ms.
- **ĐÃ CÀI 09/12 09:48** (Web + SQL 91; không Collector). Quay lại: `Backup\2026-12-09d_ly_do_doan_mo_20261209_094837\Web`.

---
## 2026-12-09d – Lý do dừng: gán đúng thay cho Lý do khác (gói 2026-12-09c_ly_do_khac_gan_dung)
- **Lý do:** phân tích 03–09/12: các đoạn gán KHAC có ghi chú gần hết thuộc mã có sẵn ("stop 5h"/"hết kh"/"đủ kế hoạch" = Không có KHSX bị tính nhầm dừng ngoài kế hoạch ~1.485 phút; "vệ sinh khuôn", "đứt gét", "test khuôn", "chỉnh robot", "jic khoan gết"…); gợi ý cũ chỉ khớp tên chip, không bắt viết tắt và bỏ qua mã không có chip.
- **Nội dung:** (1) `app.js`: hàm dùng chung `dtNorm` + `dtGuessReasons` (luật từ khóa khớp nguyên từ theo cài đặt mới `dtOtherKeywords` → khớp tên chip cấp 2 → danh sách tĩnh `dtOtherSuggest`); chip gợi ý hiện khi chọn Khác hoặc chưa chọn mã mà đã gõ ghi chú, gợi ý được cả mã không có chip (KHONGKH); `dtAssign` hỏi lại "Chuyển / Giữ Khác" khi lưu Khác mà ghi chú giống lý do có sẵn (cả gán từng lần và hàng loạt). (2) `SysSettings.cs` + `SYS_DEF`: cài đặt `dtOtherKeywords` (MÃ[:Tên cấp 2]=từ1|từ2;…), mặc định gồm viết tắt thực tế; tẩy nòng / làm sạch trục vít / chấm đen / lỏng màu → Chất lượng (anh Sơn 09/12: nguyên nhân chấm đen, lỏng màu). (3) `Api.cs` tự nối: không cắt cụt đuôi (LEFT 41 + " (tự nối)"), nhận diện dòng tự nối bằng "% (tự nối%" — trước đây tên dài bị cắt đuôi rồi nối lặp. (4) SQL `90_LyDoKhacGanDung.sql`: thêm chip MAYHONG "Máy phụ trợ (nước nóng / bơm mỡ / băng tải)", CHATLUONG "Tẩy nòng / Làm sạch trục vít"; dọn UpdatedBy bị lặp/cắt cụt "(tự nối)" (661 dòng), giữ nguyên "(tự gán thay khuôn)". (5) `huongdan.html` + kịch bản `LyDoKhacGoiY.mjs`.
- **Cài:** 09/12/2026 08:55 (Web + SQL 90 lên MES; Collector không cài). Backup: `C:\InjectionMES\Backup\2026-12-09c_ly_do_khac_gan_dung_20261209_085454`.
- **Kiểm tra:** ChuTrinh ĐẠT – MES_THU downtime/machine/oee/settings × 3 cỡ: 4 trang × 3 cỡ – 0 lỗi; kịch bản gợi ý + kiểm từ khóa (stop 5h→KHONGKH, jic khoan gết→MAYHONG, đứt gét→KHUON, tét khuôn→THUKHUON, tẩy nòng…→CHATLUONG, đã xử lý xong→không gợi ý) đạt; review mes-reviewer. Sau cài trên MES: 2 chip mới có (MAYHONG 80, CHATLUONG 55), dòng UpdatedBy lặp "(tự nối) (tự…" = 0, web trả 200.
- **Dữ liệu:** 09/12 09:00 chuyển 115 đoạn KHAC có ghi chú (08–09/12) bằng SqlClient trong 1 giao dịch: 107 → `KHONGKH` ("stop 5h", "hết kh", "đủ kế hoạch", 1.485 phút), 6 → `CHATLUONG` · "Tẩy nòng / Làm sạch trục vít", 2 → `KHUON` · "Đổi màu / Vệ sinh nòng" ("phòi nhựa"); giữ KHAC "đã xử lý xong"; chạy lại `usp_CalcOee` 08–09/12. Các đoạn KHAC không ghi chú (2.707, chủ yếu trước 02/12) giữ nguyên.
- **Quay lại:** `git revert` commit; SQL 90 chỉ thêm chip (tắt Active nếu không cần) và chuẩn hóa chuỗi UpdatedBy.

---
## 2026-12-09c – Rút gọn trang Cài đặt hệ thống (gói 2026-12-09b_he_thong_rut_gon)
- **Lý do:** Rút gọn trang Cài đặt hệ thống: thêm nút Nâng cao (ẩn thông số kỹ thuật, vẫn hiện khi tìm kiếm / Đã đổi), gộp 31 cặp/bộ thông số liên quan (vàng/đỏ, mục tiêu SMED, Chủ nhật, khóa đăng nhập…) vào 1 dòng; mặc định 61 dòng thay 175. Không đổi khóa / giá trị. Phân tích trước: 175 tùy chọn, chỉ 10 từng được chỉnh trên MES.
- **Nội dung:** Web (JS/CSS/HDSD). `SYS_ADV` + `sysIsAdv` (khóa nâng cao, localStorage nhớ bật/tắt), `SYS_ROWS` (dòng gộp, link mặc định trả cả các ô, Đã đổi = OR), CSS `.syssubs/.syssub/.sysctrl.wide/.sysscope.s-adv`, HDSD thêm tip Cài đặt hệ thống.
- **Cài:** 09/12/2026 08:22 (chỉ Web, không SQL/Collector). Backup: `C:\InjectionMES\Backup\2026-12-09b_he_thong_rut_gon_20261209_082225`.
- **Kiểm tra:** ChuTrinh ĐẠT – KiemTra syscfg,users,audit: 3 trang × 3 cỡ – 0 lỗi; kịch bản `CongCu/MayChuThu/KichBan/HeThong_RutGon.mjs` (61 dòng mặc định, 143 khi bật Nâng cao, không cuộn ngang 1366/375).
- **Còn tồn:** `moldNightFromHour=5` / `moldNightDeadlineHour=7` và `moldOcrTimeoutSec=5` đang lưu lạ trên MES – chờ anh Sơn quyết.
- **Quay lại:** chép Web từ Backup vào `Web\` (dừng MesWeb trước), hoặc `git revert`.

---
## 2026-12-09b – MES Agent tự kiểm lỗi của chính nó (bước 1) (gói 2026-12-09a_agent_tu_kiem)
- **Lý do:** anh Sơn 09/12: Agent tự theo dõi thông báo / log của chính nó để phát hiện lỗi (như cảnh báo PARAM_DIFF lặp sáng 09/12 chỉ được phát hiện khi người nhìn thấy); về sau Claude Code tự đề xuất sửa, Quản trị đồng ý mới cài. Kế hoạch: `TaiLieu/KE_HOACH_AGENT_TU_SUA.md` (bước 1/3).
- **Nội dung:** SQL `89_AgentTuSua.sql`: `BugReport` thêm `Source` (web|agent), `Signature`, `Evidence`, `HitCount`, `LastSeenAt`, `FixPlan`, `FixBranch`, `FixFilesHash`, `InstalledAt`, `InstalledCommit`; trạng thái mới `ChoCai`, `DongYCai`, `DaCai`, `HoanTac`; thủ tục `usp_AgentReportIssue` (chống trùng theo chữ ký trong DB, không mở lại hồ sơ bị Từ chối trong 7 ngày), GRANT `mes_agent_ro`. MesAgent `agent/self_audit.py` (mới) + `watcher.py`: mỗi 30 phút (0 token) quét 3 luật — DUP_ALERT (cảnh báo cùng máy, cùng loại, cùng nội dung cách nhau ≤ 60 phút), LOG_ERROR (cùng lỗi WARNING/ERROR lặp ≥ 5 lần/giờ, kèm traceback), STUCK_EVENT (sự kiện chờ > 30 phút) → Báo lỗi tiêu đề `[Agent] …` kèm hồ sơ. Cài đặt hệ thống nhóm Trợ lý AI: `agentSelfAuditEnabled` (bật), `agentSelfAuditIntervalMin` (30), `agentSelfAuditLogRepeat` (5), `agentSelfAuditAutoDismiss` (tắt) — đồng bộ sang config Agent. `BugReport.cs`: nhãn trạng thái mới, file duyệt `BaoLoi\DaDuyet\BL-<Id>.md` có mục "Hồ sơ của Agent". Bài thử `src/MesAgent/scripts/test_self_audit.py` (MES_THU).
- **Cài:** 09/12/2026 07:35 (SQL 89 lên MES trước, rồi MesWeb). Backup: `C:\InjectionMES\Backup6-12-09a_agent_tu_kiem_20261209_073533`.
- **Kiểm tra:** ChuTrinh ĐẠT (Build MesWeb, SelfTest MES_THU, KiemTra bugs,syscfg: 2 trang × 3 cỡ – 0 lỗi); `99_SelfTest.sql` chạy trên MES thật sau cài: đạt (dòng "Agent tự kiểm (SQL 89)" đúng); SQL 89 chạy 2 lần trên MES_THU đạt; test_self_audit đạt (kể cả mô phỏng khởi động lại, tự đóng trùng chỉ khi bản gốc còn mở, 2 đợt cách 3 giờ không bị coi là trùng); review mes-reviewer 2 lượt, đã sửa rủi ro báo nhầm trùng; chạy thử chỉ đọc trên MES thật: 1 hồ sơ (PARAM_DIFF A-23 sáng 09/12 — lỗi đã sửa ở 2026-12-09a).
- **Cách dùng bước 1:** hồ sơ `[Agent]` hiện ở Trợ giúp → Báo lỗi / góp ý; Quản trị Duyệt → Claude xử lý bằng `/xu-ly-bao-loi` như báo lỗi thường.
- **Quay lại:** chép MesWeb.exe từ Backup, `git revert` commit; cột / thủ tục SQL mới để nguyên (không ảnh hưởng chức năng cũ).

---
## 2026-12-09a – MES Agent: chống cảnh báo lặp (PARAM_DIFF + các khóa chống trùng khác)
- **Lý do:** anh Sơn 09/12: A-23 có 3 cảnh báo "chạy lại với thông số khác bản trước sự cố" gần giống nhau (05:04/05:19/05:34). Nguyên nhân: khóa chống trùng PARAM_DIFF dùng giờ bắt đầu đợt chỉnh, mà view `vw_AgentParamChangeRecent` chỉ lấy 6 giờ trượt → lần chỉnh đầu rơi ra ngoài thì khóa đổi, báo lại. 7 ngày có 6/18 cảnh báo PARAM_DIFF lặp kiểu này (A-23 ×3, A-05 ×2, A-07 ×1). Lỗi kèm: hai lần dừng-chỉnh cách nhau bởi một đoạn chạy sản xuất bị gộp làm một đợt (A-05 08/12).
- **Nội dung:** `src/MesAgent/agent/db.py` thêm `last_outbox_created_at()` (giờ tạo cảnh báo gần nhất cùng loại của máy, bất kể trạng thái). `watcher.py`: PARAM_DIFF bỏ khỏi đợt mọi lần chỉnh trước cảnh báo đã phát (lưu trong DB, không mất khi khởi động lại), khóa `PARAM_DIFF|máy|giờ kết thúc đợt`, ghi chú khi đợt có thể bị cắt đầu; tham số `param_diff_lookback_h` (24, tối thiểu 8). Khóa khác: `ESC` theo EventId cửa sổ 12h → 48h; `MSTOP`, `PCHN`, `ESC:INTERMITTENT_STOP`, `IO_CLUSTER` bỏ ngăn theo giờ/2h/4h (dùng cửa sổ trượt, không nhân đôi qua mốc giờ); `IO_SINGLE` theo mốc bắt đầu mất kết nối, 4h. Bài thử phát lại `src/MesAgent/scripts/test_dedup_replay.py` + dữ liệu thật 07–09/12 (`fixtures/dedup_replay_0812.json`), quét mô phỏng 15 phút/lần, có mô phỏng khởi động lại.
- **Kiểm tra:** bài thử phát lại: code cũ tái hiện đúng lỗi (A-23 05:00/05:15, A-07, A-08, A-11, A-12 lặp); code mới 18 cảnh báo / 9 máy, 0 lặp, đạt cả khi khởi động lại mỗi 3 lượt. Review `mes-reviewer` không lỗi. Khởi động lại task `InjectionMES_AgentWorker` 09/12 07:05, log không lỗi.
- **Dữ liệu:** đóng 3 cảnh báo trùng 10087–10089 (DISMISSED, AckBy=claude) theo lệnh anh Sơn.
- **Quay lại:** `git revert` commit này rồi khởi động lại task `InjectionMES_AgentWorker`.

---
## 2026-12-08k – Tổ đang làm ca theo nhân viên online MES + cột / lọc Tổ trong báo cáo (gói 2026-12-08k_to_theo_online)
- **Lý do:** anh Sơn 08/12: nhận ra tổ đang thực sự làm ca bằng số nhân viên của tổ đang online MES (lịch chuyển ca có lúc lệch thực tế), mỗi tổ 1 trưởng ca; có công tắc bật/tắt trong Cài đặt; Tổ phải hiện trong các báo cáo OEE, lý do dừng máy.
- **Nội dung:** SQL `88_ToTheoOnline.sql`: bảng `ShiftCrewOnline` (đếm theo ca × tổ: Samples, UserSamples, PeakUsers); `fn_CrewOfShift` ưu tiên tổ có nhiều lượt online nhất trong ca và đạt tối thiểu `crewOnlineMinUsers` người (hòa / chưa đạt / công tắc tắt → theo lịch), trả thêm `CrewSource` (`online` / `lich`); `vw_OeeShiftCrew` thêm `CrewSource`; hàm mới `fn_ShiftOfTime(@Ts)` (thời điểm → ca). Cài đặt hệ thống: `crewOnlineAuto`, `crewOnlineMinutes` (15), `crewOnlineMinUsers` (2). `src/MesWeb/CrewOnline.cs` (mới): mỗi 5 phút đếm nhân viên online theo tổ (phiên có thao tác trong N phút, không tính trước giờ vào ca; `Employee.UserName` nối `AppUser`). `Auth.cs`: `Session.LastSeen`, `Sessions.OnlineUserIds`. `Api.cs`: `/api/crew/current` thêm trưởng ca, nguồn, số online; cột + lọc `crew` ở `/api/oee`, `/api/downtime`, `/api/downtime/groups`, `/api/downtime/unassigned`, `DowntimeLog.cs` `/api/downtime/log`; lọc `crew` ở `Analysis.cs` `/api/analysis/stops`; lookup `crews`. `app.js`: cột + lọc Tổ ở #oee (bảng ca, chi tiết máy, CSV), #downtime (nhập, chưa gán, nhật ký), #analysis tab Dừng máy; dòng "Ca hiện tại" ở Lịch chuyển ca. `huongdan.html`: mục tự nhận tổ. Grafana (đã lên TV ngay khi sửa file): `00-so-do-xuong.json` ô PIC = tên trưởng ca tổ đang làm; `02-oee.json` panel OEE từng ca thêm cột Tổ.
- **Kiểm tra:** MES_THU: fn chọn tổ đúng 5 trường hợp (lịch / online / dưới ngưỡng / hòa / tắt công tắc), `fn_ShiftOfTime` đúng ranh giới 07:59:59.6 / 08:00; API lọc tổ đúng, < 260 ms; ChayKiemTra oee, downtime, analysis, catalog 4 trang × 3 cỡ 0 lỗi; kịch bản `CongCu/MayChuThu/KichBan/ToTheoOnline.mjs`. Review Hydrogen 3 lượt, đã sửa: kẹp giờ vào ca, `@Ts datetime2(3)`, panel Grafana chạy được trước khi cài 88, cột Tổ bảng ca OEE. **ĐÃ CÀI 08/12 22:45.** Quay lại: `Backup\2026-12-08k_to_theo_online_20261208_224456\Web`.
- **Lưu ý vận hành:** nhân viên phải có "Tài khoản MES" mới được đếm; tài khoản treo TV / kiosk KHÔNG gắn vào Nhân viên (bị tính online cả ngày).
- **Sửa dữ liệu kèm (anh Sơn duyệt 08/12 22:4x):** 104 dòng `DowntimeReasonLog` (52 `UserName` + 52 `Note`, 03–08/12) bị lỗi font do script chép bù / phân loại lại ghi chữ UTF-8 đọc như cp1252 (file .ps1 / .sql không BOM) – đã khôi phục bằng giải mã từng cụm byte, kiểm sửa nhầm = 0, SELECT lại chữ đúng.

---
## 2026-12-08j – Lý do dừng: "cùng lần dừng" chép cả ghi chú (gói 2026-12-08j_dung_chep_ghi_chu)
- **Lý do:** khi một lần dừng kéo dài thành nhiều bản ghi, luật tự động "cùng lần dừng" (`DowntimeAuto.cs`) chỉ chép mã lý do sang bản ghi sau, không chép ghi chú → các bản ghi sau trống ghi chú (ví dụ 306 bản ghi KHAC ~13.800 phút ngày 21/11–08/12), thống kê / Agent / phân loại lại theo ghi chú bị thiếu.
- **Nội dung:** `src/MesWeb/DowntimeAuto.cs` – khi gán theo "cùng lần dừng", UPDATE thêm `Note = ISNULL(Note, ghi chú mới nhất cùng mã trong lần dừng)` và `ReasonL2Json` tương tự (chỉ điền khi đang trống, không ghi đè). Thủ tục SQL `usp_InheritStopReason` vốn đã chép ghi chú, không đổi.
- **Dữ liệu (cùng ngày, anh Sơn duyệt):** phân loại lại theo ghi chú 3.887 bản ghi KHAC (1.362 đổi mã KHONGKH/THUKHUON/VATLIEU/KHUON/MAYHONG/NHANSU/KHUONKH/CHATLUONG; 2.525 "chạy đóng tay" A-02 đổi trạng thái Lỗi → Chạy) và chép mã cho 306 bản ghi cùng lần dừng; ghi `DowntimeReasonLog`; tính lại OEE 21/11–08/12. Backup: bảng `dbo.Bk_StatusEvent_KHAC_20261208`, `dbo.Bk_StatusEvent_KHAC_20261208b`.
- **Kiểm tra:** MSBuild Release đạt; KiemTra downtime 1 trang × 3 cỡ 0 lỗi; thử câu UPDATE trên MES_THU (bản ghi sau nhận mã + ghi chú + cấp 2, ROLLBACK).
- **Cài:** 2026-12-08 20:56:44, Backup `C:\InjectionMES\Backup\2026-12-08j_dung_chep_ghi_chu_20261208_205636`; sau cài MesWeb Running, HTTP 8080 = 200, log Web không có lỗi "Lý do dừng tự động: lỗi".
- **Quay lại:** chép lại MesWeb.exe từ Backup, `git revert` commit này.

## 2026-12-08i – MES Agent: hồ sơ máy/khuôn tự sinh + Trợ lý AI tra sâu hơn
- **Lý do:** trước đây Agent chỉ có dữ liệu 24–48 giờ và chưa có hồ sơ tổng hợp theo máy/khuôn nên khi hỏi đáp hoặc bàn giao ca khó tra lịch sử dài ngày hay nguyên nhân lặp lại.
- **Nội dung:** (1) `src/MesAgent/agent/profiles.py` (`save_daily_snapshot`, `build_profiles`, `run_profiles`): tự chụp `notes/metrics/YYYY-MM-DD.json` hằng ngày (lọc đúng `ShiftDate == day_iso`, khóa cửa sổ tương đối chỉ lưu ở ngày hôm nay / ghi `null` ở hôm qua nếu chưa có, `downtime_24h` limit 500 kèm cờ `downtime_24h_truncated`, ghi `saved_at`, ghi trong `mem.lock()`, xóa ảnh > 45 ngày) và tổng hợp bằng Python (0 token, khử trùng downtime/alarm/OEE-phế theo `ShiftDate` ưu tiên snapshot mới nhất, làm tròn số thực 1–2 chữ số, ghi rõ tạm tính tới `HH:MM` và cảnh báo nếu bị cắt 500 dòng) ra `wiki/profiles/machines/*.md`, `wiki/profiles/molds/*.md` (≤ 8 KB, xóa hồ sơ cũ > 60 ngày) và `wiki/profiles/_TONG_HOP.md` (≤ 6 KB); (2) `worker.py` + `agent/config.py` + `config.example.json`: chạy `run_profiles` lúc khởi động và mỗi 6 giờ (`profiles.interval_sec = 21600`, bỏ qua khung 02:00–03:30), giữ `_touch_heartbeat` và log thời gian chạy; (3) `dreaming_job.py`: gọi `run_profiles` trước snapshot staging, bổ sung 4 khóa mới lên đầu `daily_metrics.json` (OEE/phế/khuôn ≥ 90% PM/QC 24h) để không bị cắt khi cắt chuỗi 24.000 ký tự, loại `wiki/profiles/` khỏi phép đo tăng 20% và cấm Dreaming sửa `wiki/profiles/`, thêm con trỏ vào `INDEX.md`; (4) `agent/chat.py`, `agent/tools.py`, `agent/db.py`: nạp `_TONG_HOP.md` + `feedback_live.md` vào prompt chat, nâng `chat.max_turns` mặc định 10, mở `param_changes_recent`/`alarm_last`/`cond_diff`, thêm `group_by="machine_day"` (`oee_daily`), `group_by="day"` (`reject_summary`) và `scope="overdue"` (`production_orders`), nâng trần trả SQL lên 150 dòng kèm `truncated` + `note`, thêm tool `list_memory_files` và `agent_history` (`read_outbox_history`, không trả `AckBy`); (5) `agent/runner.py`: bổ sung phế phẩm, KHSX trễ/đang chạy (lọc đúng `DueDate < hôm nay`, `Produced < PlanQty`, loại `Done`/`Removed` trước khi cắt top 15), khuôn ≥ 90% PM, QC 12h và top 5 máy tệ nhất vào `handover_bundle`; (6) `scripts/run_test_e2e.py` (ca 11) + `src/MesWeb/wwwroot/huongdan.html`.
- **Cách dùng:** mở nút **Hỏi Trợ lý AI** để hỏi lịch sử tới 30 ngày của máy/khuôn (tích lũy dần từ 08/12/2026), ví dụ *"Máy A-05 tháng này hay dừng vì gì?"* hoặc *"Khuôn X236 hay lỗi gì?"*.
- **Kiểm tra:** py_compile đạt; E2E MES Agent 11/11 (55 kiểm) trên MES_THU; review độc lập 2 lượt đạt (SQL tham số hóa, không lộ AckBy, guardrail dreaming); chạy thử `run_profiles` chỉ-đọc trên số liệu thật → 37 hồ sơ máy, 102 hồ sơ khuôn, `_TONG_HOP.md` 4 KB, 1,8 giây.
- **Cài:** 08/12/2026 20:33:11 – THÀNH CÔNG, Backup: `C:\InjectionMES\Backup6-12-08i_agent_ho_so_20261208_203303`. Sau cài: tác vụ `InjectionMES_AgentWorker` Running (đã End/Run), log worker có ChatWorker khởi động + "Đã cập nhật hồ sơ máy/khuôn trong 2.36s: 37 máy, 102 khuôn", không Traceback; `_TONG_HOP.md` 4031 byte; huongdan.html HTTP 200.
- **Áp dụng:** khởi động lại tác vụ `InjectionMES_AgentWorker` (không Web/Collector/SQL).
- **Quay lại:** `git revert` commit này và khởi động lại worker (hoặc đặt `"profiles": {"enabled": false}` trong `config.json`).

---
## 2026-12-08h – Bảo mật trước khi mở Internet (gói `2026-12-08h_bao_mat_internet`)
- **Trạng thái:** ĐÃ CÀI 08/12/2026 17:28:19 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08h_bao_mat_internet_20261208_172811`. Chỉ Web (C#), không SQL, không Collector.
- **Nội dung:**
  - Siết bảo mật MesWeb trước khi mở cổng 443 ra Internet: `/api/setup` chỉ từ localhost; chống dò mật khẩu theo IP và theo tài khoản (ngoài LAN), giới hạn đoán cookie ghi nhớ.
  - Đổi mật khẩu / đổi vai trò / khóa tài khoản thì hủy phiên cũ; HSTS khi truy cập bằng tên miền HTTPS, CSP chặt hơn; giới hạn 64 KB cho API ẩn danh.
  - Chặn gọi URL nội bộ ở sao lưu Internet + OCR, tắt redirect; chặn thêm đuôi file nguy hiểm khi tải lên.
  - Bổ sung kiểm quyền Sửa/Xóa (điều kiện chuẩn, xóa KHSX, khuôn); ẩn IP máy / lỗi kỹ thuật / đường dẫn máy chủ với vai trò thấp; nhật ký Agent chỉ Kỹ sư trở lên.
  - Cấu hình máy chủ đã làm tay 08/12: bật Windows Firewall cả 3 hồ sơ (chặn mặc định chiều vào), RDP chỉ LocalSubnet (+Tailscale), cổng 443 cho mọi nơi để NAT từ router, tắt dịch vụ SQL Browser + luật 1433/1434, tắt luật thừa (Wireless Display, Solitaire, Remote Assistance); sao lưu firewall ở `RiengTu\` (không commit).
  - Grafana: `custom.ini` thêm allow_sign_up/allow_org_create = false, [security] disable_gravatar + cookie_samesite strict, tắt external snapshots + public dashboards; datasource `editable: false`; đã khởi động lại Grafana; `CaiGrafana.ps1` / `CaiSoDoXuong.ps1` cập nhật tương ứng. Grafana KHÔNG mở ra Internet.
- **Đã kiểm:** build 0 lỗi; ChayKiemTra toàn bộ 31 trang × 3 cỡ 0 lỗi; API 8099: CSP có base-uri/object-src/form-action, không HSTS trên http, URL % hỏng → 404 (không 500), login body 100 KB → 413, sai mật khẩu lần 6 → 429, /api/setup từ IP LAN → 403.
- **Quay lại:** cài lại bản trong Backup trên hoặc `git revert` commit gói này; firewall: `netsh advfirewall import` file sao lưu trong `RiengTu\`.

---
## 2026-12-08g – Danh mục chia 4 nhóm tab (gói `2026-12-08g_danh_muc_nhom`)
- **Trạng thái:** ĐÃ CÀI 08/12/2026 16:45:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08g_danh_muc_nhom_20261208_164541`. Chỉ Web (JS), không SQL, không Collector.
- **Nội dung:** Danh mục quá nhiều tab (18) → hàng nút nhóm (Máy & khuôn · Ca & nhân sự · Dừng máy & chất lượng · Thông số) + hàng tab con chỉ hiện tab của nhóm đang chọn; ẩn tab "Lý do lệch số đếm" trên web (bảng `ShotDiffReason` giữ nguyên, không xóa bảng nào); liên kết `#catalog?tab=…` mở đúng nhóm. File: `src/MesWeb/wwwroot/app.js` (`pageCatalog`).
- **Đã kiểm:** ChayKiemTra catalog 0 lỗi ở 1366/375 trên MES_THU; bấm thử chuyển nhóm/tab/deep link đạt.
- **Quay lại:** cài lại bản trong Backup trên hoặc `git revert` commit gói này.
- Lưu ý: mục "2026-12-08g – Andon TV" bên dưới không phải gói (cùng chữ g, chỉ trùng tên).
---
## 2026-12-08f – Tổ / kíp & Lịch chuyển ca (gói `2026-12-08f_to_kip`)
- **Trạng thái:** ĐÃ CÀI 08/12/2026 16:30:54 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08f_to_kip_20261208_163046`. Có SQL (`Database\87_ToKip.sql`), không Collector.
- **Nội dung:** 2 tổ luân phiên 2 tuần ngày / 2 tuần đêm. SQL 87_ToKip.sql: bảng Crew, Employee, CrewRoster, hàm fn_CrewOfShift, view vw_OeeShiftCrew, GRANT. Danh mục thêm tab Tổ / kíp, Nhân viên, Lịch chuyển ca (dòng trạng thái ca hiện tại + đổi ca dự kiến). Cài đặt hệ thống thêm `crewRotateDays` (mặc định 14, 0 = không tự đổi). Hoãn/kéo dài = thêm dòng lịch. HDSD có mục mới. API `/api/crew/current`.
- **Đã kiểm tra:** build 0 lỗi, SelfTest MES_THU đạt, ChayKiemTra catalog 0 lỗi 3 cỡ; SQL 87 chạy lặp không lỗi; sau cài OBJECT_ID CrewRoster / fn_CrewOfShift / vw_OeeShiftCrew đều khác NULL.

---
## 2026-12-08g – Andon TV: thêm cột Model, Item vào bảng Tiến độ theo mã hàng
- **Trạng thái:** ĐÃ ÁP DỤNG 08/12/2026 (ghi thẳng `Grafana/dashboards/05-andon-tv.json`, TV tự nạp; không gói, không SQL).
- **Lý do:** anh Sơn yêu cầu – mã hàng dài khó nhận biết trên TV.
- **Nội dung:** `CongCu/TaoDashboardAndon.ps1` (`$sqlTienDo`): thêm cột `Model`, `Item` sau `Mã hàng`, lấy từ `dbo.PlanShift` (ngày ca mới nhất), thiếu thì `dbo.PlanWeekPo`; không có thì `—`. Đã xem trước trên Grafana thử 3099 (1920×1080).
- **Quay lại:** `git revert` commit này rồi chạy lại `TaoDashboardAndon.ps1 -Out Grafana/dashboards/05-andon-tv.json`.

---
## 2026-12-08f – Lý do dừng: gợi ý chuyển mã khi chọn Khác, tự gán Dừng ngắn < 60 giây
- **Trạng thái:** ĐÃ CÀI 08/12/2026 15:45 (gói `2026-12-08e_ly_do_khac_goi_y`, chỉ Web; thử downtime/machine/oee/settings 0 lỗi). Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08e_ly_do_khac_goi_y_20261208_154452`.
- **Lý do:** giảm tỉ lệ gán `KHAC` khi người dùng gõ ghi chú trùng mục cấp 2 đã có của mã khác, đồng thời cho phép tự gán `DUNGNGAN` cả với các lần dừng chớp nhoáng < 60 giây.
- **Nội dung:** (1) `src/InjectionCollector/Core/SysSettings.cs` + `src/MesWeb/DowntimeAuto.cs`: thêm cài đặt `dtShortMinSec` (mặc định `0` giây, nhóm Lý do dừng) thay mức cố định `60` giây ở luật 4 tự gán `DUNGNGAN`; thêm cài đặt `dtOtherSuggest` (`ui=true`, mặc định 7 cặp `MÃ:Tên cấp 2`); (2) `src/MesWeb/wwwroot/app.js` (`SYS_DEF`, `dtQuick`) + `app.css` (`.dtq-sug`, `.dtq-sugchip`): khi chọn `KHAC`, hiện tối đa 8 chip gợi ý (ưu tiên mục cấp 2 khớp không dấu theo ghi chú đang gõ ≥ 3 ký tự, tiếp theo danh sách `dtOtherSuggest` còn Active) để bấm chuyển sang đúng mã + chọn sẵn cấp 2 và giữ nguyên ghi chú; (3) `src/MesWeb/wwwroot/huongdan.html`: bổ sung hướng dẫn chọn Khác gợi ý chuyển mã, tự gán Dừng ngắn < 1 phút và vị trí chỉnh `dtShortMinSec` / `dtOtherSuggest`.
- **Quay lại:** `git revert` commit này hoặc chỉnh `dtShortMinSec` = `60` và xóa trống `dtOtherSuggest` trong Cài đặt hệ thống.

---
## 2026-12-08e – Agent AI: nhập log Kakao QC-INJ làm dữ liệu chất lượng
- **Lý do:** bổ sung lịch sử kiểm tra chất lượng PQC (lỗi phát sinh theo máy, model, item, cavity) từ nhóm KakaoTalk `QC-INJ` để Trợ lý AI và Live Agent tra cứu khi phân tích sự cố / trả lời hỏi đáp.
- **Nội dung:** (1) `src/MesAgent/agent/qc_kakao.py` (`parse_kakao`, `import_files`, `query`) phân tích tệp `KakaoTalk_*.txt` (UTF-8), ẩn danh hoàn toàn (không lưu tên người gửi hay `@nhắc tên`), chuẩn hóa mã máy (`A3`→`A-03`, `B1+4`→`B-01`, `B-04`), gộp `qc/pqc_records.jsonl` không trùng theo SHA-1 và sinh tóm tắt `qc/machines/*.md`, `qc/models/*.md`, `qc/_TONG_HOP.md`; (2) `worker.py` tự kiểm tra `qc_import.inbox_dir` (mặc định `D:\MES_NhanFile`, chu kỳ 600 giây) và có CLI `src/MesAgent/import_qc_kakao.py`; (3) tool `qc_history` cấp cho cả Live Agent và Chat hỏi đáp; (4) `runner.py` nạp sẵn `machine_qc` theo máy.
- **Chuẩn hóa vòng 2:** gắn thẻ lỗi chuẩn hóa `defect_tags` (26 thẻ lỗi chính + `khác`) để gom nhóm tóm tắt theo `model · item · thẻ (cav)` và `top_defects`; lọc mã máy hợp lệ theo `wiki/machines/*.md` (mặc định `A-01..A-25`, `B-01..B-14`), mã ngoài tập chỉ giữ `machine_raw` và trả `count: 0` khi truy vấn.
- **Cách dùng:** tải tệp xuất lịch sử KakaoTalk (`KakaoTalk_*.txt`) lên máy chủ qua trang **Tải file lên server** (`D:\MES_NhanFile`), Agent tự động nạp trong ≤ 10 phút; hoặc chạy tay `python import_qc_kakao.py --config <config.json> [--inbox D:\MES_NhanFile] [--force]`.
- **Kiểm tra:** `py_compile` đạt; import log 08/07–08/12/2026 = 4.256 phiếu (~1 s, chạy lại không trùng, không còn `@tên`, chỉ 110 phiếu thẻ `khác`); `qc_history` thử qua ChatToolExecutor (lọc model/lỗi không dấu, tham số sai kiểu, mã máy rác A92); đã nạp vào `memory_thu` và `memory` thật.
- **Áp dụng:** 08/12/2026 13:50 khởi động lại tác vụ `InjectionMES_AgentWorker` (không Web/Collector/SQL).
- **Quay lại:** `git revert` commit này và đặt `"qc_import": {"enabled": false}` trong `config.json` (thư mục `memory/qc/` giữ nguyên không ảnh hưởng luồng khác).

---
## 2026-12-08 (d) – Log Web: ghi nhật ký bị từ chối quyền, bỏ log ngắt kết nối, deadlock tự nối lý do dừng, OCR JSON hỏng (gói `2026-12-08d_log_web_tu_choi_quyen`)
- **Cài:** 08/12/2026 12:41 (`Web\MesWeb.exe`; không SQL, không Collector). Backup: `C:\InjectionMES\Backup\2026-12-08d_log_web_tu_choi_quyen_20261208_124132`.
- **Nội dung:** rà log Web + nhật ký thao tác 08/12: (1) bị từ chối quyền (VPN/4G, Phân quyền, vai trò thấp) giờ ghi AuditLog "Bị từ chối quyền", chống lặp 10 phút/người/API; (2) bỏ ghi log khi máy khách tự ngắt kết nối (HttpListenerException ~100 dòng rác/tuần); (3) job tự nối lý do dừng bị deadlock (SQL 1205) → chạy lại ở lần gọi kế tiếp, không chờ 20 s; (4) OCR: Gemini trả JSON hỏng → thử cặp key/model khác, hết cặp thì báo 502 "AI trả kết quả không đọc được – bấm Đọc lại OCR hoặc nhập tay" thay vì lỗi 500.
- **File:** `src/MesWeb/WebServer.cs` (AuditDenied, catch ngoài cùng), `src/MesWeb/Api.cs` (DtInherit), `src/MesWeb/MoldTagOcr.cs` (RecognizeLogged).
- **Đã kiểm:** ChuTrinh trên MES_THU: build MesWeb, KiemTra downtime, moldcounter, users, overview × 3 cỡ – 0 lỗi; Viewer gọi `/api/backup/settings` 2 lần → 403, AuditLog ghi 1 dòng "Bị từ chối quyền".
- **Ghi chú:** lỗi KHSX thiếu quyền ALTER TABLE trên PlanShiftChange ngày 07/12 (750 dòng) đã hết nhờ SqlBulkCopyOptions.CheckConstraints, nhập 08/12 bình thường. Còn tồn: báo cáo shot UIL tự tạo lỗi thiếu cột ngày (anh Sơn hoãn).
- **Quay lại:** chép `Web\MesWeb.exe` từ thư mục Backup trên (dừng/chạy lại MesWeb).

---
## 2026-12-08 (c) – Trợ lý AI: cảnh báo tự đóng khi máy ổn định, hết báo lặp alarm cũ, nút Đã xử lý / Đóng task (gói `2026-12-08c_canh_bao_ai_tu_dong`)
- **Cài:** 08/12/2026 10:36 (`Web\MesWeb.exe`, `Web\wwwroot\app.js`, `huongdan.html`; không SQL, không Collector; MesAgent chạy thẳng từ `src\MesAgent` nên Claude chính khởi động lại tác vụ `InjectionMES_AgentWorker`). Backup: `C:\InjectionMES\Backup\2026-12-08c_canh_bao_ai_tu_dong_20261208_103553`.
- **Vấn đề:** 11 cảnh báo "Mới" tồn đọng dù 6 máy đã chạy ổn; B-05 bị báo lại alarm POWER đã kết thúc từ 07/12 10:59 (dedup theo ngày + cửa sổ 24 h); không có nút "Đã xử lý", task không đóng được trên web.
- **Sửa MesAgent** (`src/MesAgent/agent/watcher.py`, `db.py`, `runner.py`, `config.py`): dedup alarm theo LastAt, bỏ qua alarm đã kết thúc > `alert_alarm_stale_min` (120 phút); `_sweep_auto_resolve` tự đóng: STOP_ESCALATION chạy ≥ 15 phút, CRITICAL_ALARM hết alarm + chạy ≥ 30 phút, pin PLC không tái diễn 48 giờ, MICRO_STOP_CLUSTER/PARAM_CHURN/PARAM_DIFF chạy ≥ 60 phút (máy coi là chạy chỉ khi LastUpdate ≤ 5 phút); xử lý 0-token sự kiện web ALERT_RESOLVED / TASK_CLOSE (chuyển task vào tasks/archive).
- **Sửa Web:** `AgentApi.cs` (OutboxAck thêm RESOLVED + ghi AgentEventInbox ALERT_RESOLVED, API mới POST /api/agent/task/close, chặn bấm trùng 409), `Access.cs` RouteMap, `SysSettings.cs` 5 ngưỡng `alert_*` (chỉnh ở Cài đặt → Trợ lý AI), `SystemSettings.cs` đồng bộ key `alert_*` + `condStableShots` sang `MesAgent\config.json` (sửa lỗi cũ condStableShots không đồng bộ), `app.js` nút Đã xem / Đã xử lý / Đóng task, bỏ nút Ẩn, `huongdan.html`.
- **Kiểm tra:** MES_THU 7 tình huống tự đóng/giữ lại đạt; API đạt; giao diện 1366/375 đạt; ChuTrinh handover,settings: 2 trang × 3 cỡ 0 lỗi; MesWeb RUNNING sau cài.
- **Kế hoạch:** `TaiLieu\KE_HOACH_CANH_BAO_AI.md`.
- **Quay lại:** chép lại `MesWeb.exe`/wwwroot từ Backup và `git revert` commit này, khởi động lại worker MES Agent.

---
## 2026-12-08 – Dọn dẹp: gom gói tháng 12 (01–07) vào LuuTru, xóa Backup cũ, thu gọn chỉ dẫn Claude (không phải gói cài)
- **Lý do:** anh Sơn yêu cầu dọn project, thu gọn chỉ dẫn lạc hậu và các file backup / update đi kèm.
- **Đã làm:** gom 99 gói đã cài `CapNhat\2026-12-01a…2026-12-07n` → `LuuTru\GoiCapNhat_2026-12\` (chỉ giữ LyDo, DA_CAI, SQL: 226 file, 0,7 MB; bỏ bản sao exe/js/css/html ~200 MB – vẫn còn trong lịch sử git); giữ gói 08a/08b. Xóa 91 thư mục `Backup\<gói>_*` trước 06/12 (~190 MB; giữ 28 thư mục 06–08/12) và `bin\Debug` (18,6 MB). Thu gọn `CLAUDE.md`, `TaiLieu\TIEP_TUC.md` (51 → 8 KB), skill `giao-hydrogen` / `dong-goi-cai-dat` / `mes-sql-expert` (commit c747c88).
- **Không đụng:** dịch vụ, DB, `Web\`, `Collector\`, `D:\MES_Backup`, `Data\`, `bin\ThuWeb` / `ThuData`, `MesAgent\`.
- **Quay lại:** file gói cũ lấy từ git (`git show c747c88:CapNhat/<gói>/<file>`); `CapNhatTatCa.ps1` tự bỏ qua thư mục gói rỗng khi máy khác kéo bản mới.

---
## 2026-12-08 (b) – Shot khuôn: % PM theo số bộ đếm khuôn + Trợ lý AI chỉ hỏi về MES (gói `2026-12-08b_pm_theo_bo_dem`)
- **Cài:** 08/12/2026 08:05 (`Database\86_PmTheoBoDem.sql`, `Web\MesWeb.exe`, `huongdan.html`; không Collector; đã khởi động lại worker MES Agent, ChatWorker chạy lại không lỗi). Backup: `C:\InjectionMES\Backup\2026-12-08b_pm_theo_bo_dem_20261208_080525`
- **Lý do:** anh Sơn yêu cầu % PM khuôn tính theo số thực tế trên bộ đếm khuôn; chỉ dùng shot máy khi chưa có lần đọc có ảnh và đã xác nhận (SM-X526B #9 trước báo 139% do cộng shot máy, bộ đếm chỉ ~93%). Kèm giới hạn Trợ lý AI chỉ hỏi đáp về MES/sản xuất của xưởng.
- **Nội dung:** `vw_MoldShotStatus`: `ShotsSinceMaint` = chuỗi hiệu số bộ đếm giữa các lần đọc hợp lệ (có số, OK/Đã xác nhận, có ảnh; IsReset = đếm lại từ 0) + shot máy cho đoạn trước lần đọc đầu, sau lần đọc cuối, đoạn số giảm, và đoạn tăng vô lý (> số giây ÷ `moldCounterMinCycleSec`); thêm cột `PmCounterShots`, `PmMachineShots`, `PmBadSegments`. SysSettings: cài đặt mới `moldCounterMinCycleSec` (mặc định 10 giây). `99_SelfTest.sql`: 3 ca kiểm PM bộ đếm. `huongdan.html`: giải thích cách tính % PM. MES Agent: prompt hỏi đáp chỉ trả lời về MES/sản xuất (câu ngoài phạm vi từ chối, không tra dữ liệu); đổi tỉ lệ MaintPct/OEE sang %.
- **Kiểm tra:** SQL 86 trên MES_THU; 99_SelfTest tất cả đúng (3 ca PM mới); MES_THU: khuôn 32 (69.245→450.341 trong 9 ngày) và 173 (+313k trong 2,5 h) bị chặn → 3,5% / 20,9% thay vì 1274% / 1066%; 0 khuôn > 200%; AI thử 4 câu ngoài phạm vi đều từ chối (~100 token, không gọi tool); KiemTra 4 trang × 3 cỡ 0 lỗi. Sau cài (MES): 258 khuôn, 0 khuôn MaintPct > 2 (tỉ lệ); khuôn 32 = 0,05 / 135 = 1,24 / 173 = 0,21 / 184 = 0,93; view trả tức thì; web 8080 trả 200; ChatWorker khởi động lại 08:05:48, 0 lỗi vòng lặp.
- **Quay lại:** chạy lại phần `CREATE OR ALTER VIEW vw_MoldShotStatus` trong `Database\65_ThaoShotKhongCong.sql`; prompt AI: `git revert`.

---
## 2026-12-08 (a) – Trợ lý AI: hỏi đáp trên web (gói `2026-12-08a_agent_hoi_dap`)
- **Cài:** 08/12/2026 07:49 (`Database\85_AgentHoiDap.sql`, `Web\MesWeb.exe`, `Web\wwwroot\app.js`, `app.css`, `huongdan.html`; không Collector; đã khởi động lại worker MES Agent). Backup: `C:\InjectionMES\Backup\2026-12-08a_agent_hoi_dap_20261208_074947`.
- **Lý do:** anh Sơn yêu cầu hỏi đáp trực tiếp với Trợ lý AI MES; chốt: nút nổi mọi trang, quyền mặc định Tổ trưởng trở lên chỉnh được trong Cài đặt hệ thống, thêm truy vấn mới, trần token riêng.
- **Nội dung:** SQL 85: bảng `dbo.AgentChat` + 6 view chỉ-đọc `vw_Agent*` (OEE ngày, phế phẩm, lệnh SX, KHSX ca/tuần, bộ đếm khuôn, khuôn trên máy), GRANT `mes_app`, `mes_agent_ro`. MesWeb: API `/api/agent/ask`, `/api/agent/chat`, `/api/agent/chat/threads`; cài đặt `agentChatMinRole` (Supervisor), `agentChatDailyTokens` (300000/ngày, 0 = tắt), `agentChatPerUserDaily` (30). Giao diện: nút nổi + khung chat, mục hướng dẫn "Hỏi Trợ lý AI". MES Agent: luồng ChatWorker riêng (poll 2 s, chỉ 2 tool đọc, ngân sách token `chatusage_YYYYMMDD.json`), 6 truy vấn mới; `oee_daily` group_by machine xếp hạng thấp nhất trước.
- **Kiểm tra:** MSBuild Release|x86 đạt; node --check đạt; SQL 85 chạy 2 lần trên MES_THU; E2E MES Agent 10/10; KiemTra 31 trang × 3 cỡ 0 lỗi; kịch bản HoiDap_AI đạt; thử thật Haiku trên MES_THU câu "Máy nào OEE thấp nhất 7 ngày qua?" đúng (B-01 8,32%, ~7k token); sau cài: MesWeb Running, HTTP 8080 = 200, bảng AgentChat + 6 view tồn tại trên MES, worker khởi động lại 07:50 có "ChatWorker đã khởi động", không có "Lỗi vòng lặp ChatWorker".
- **Quay lại:** đặt `agentChatDailyTokens` = 0 để tắt hỏi đáp ngay (không cần cài lại); hoặc chép lại MesWeb.exe/wwwroot từ Backup và `git revert` commit này rồi khởi động lại worker. Bảng/view mới để nguyên không ảnh hưởng.

## 2026-12-07 (n) – Trợ lý AI: bỏ sai số đọc khi so thông số chạy lại (gói `2026-12-07n_agent_condiff_saiso`)
- **Cài:** 07/12/2026 23:08 (`Database\84_AgentThongSoKhuon.sql`; không Web/Collector, không cần khởi động lại dịch vụ/worker). Backup: `C:\InjectionMES\Backup�6-12-07n_agent_condiff_saiso_20261207_230854`.
- **Lý do:** sau cài gói m, A-07 bị cảnh báo PARAM_DIFF vì EjectStartPos/MoldOpenFull 412 → 411.98 (sai số đọc/làm tròn của máy).
- **Nội dung:** `Database\84_AgentThongSoKhuon.sql`: `fn_AgentCondDiff` coi là khác khi lệch > 0.01 VÀ > 0.1% giá trị bản cũ (`0.001 * ABS(pv.Value)`); CREATE OR ALTER idempotent.
- **Kiểm tra:** SQL chạy trên MES_THU; E2E MES Agent 9/9 đạt; `99_SelfTest.sql` MES_THU đạt; KiemTra settings 1 trang x 3 cỡ 0 lỗi; sau cài: hàm trên MES có điều kiện mới, quyền SELECT `mes_agent_ro` còn, `fn_AgentCondDiff(N'A-07', '2026-12-07 20:05')` trả 0 dòng.
- **Quay lại:** chạy lại script `84_AgentThongSoKhuon.sql` bản trước từ commit `dae2c9d` (`git show dae2c9d:Database/84_AgentThongSoKhuon.sql`).

## 2026-12-07 (m) – Trợ lý AI: cảnh báo chỉnh thông số theo ngữ cảnh + sửa Check sheet báo nhầm phiếu chờ gửi (gói `2026-12-07m_agent_thongso_checksheet`)
- **Cài:** 07/12/2026 23:04 (`Database\84_AgentThongSoKhuon.sql`, `Web\MesWeb.exe`, `Web\wwwroot\app.js`; không cài Collector; đã khởi động lại worker MES Agent). Backup: `C:\InjectionMES\Backup\2026-12-07m_agent_thongso_checksheet_20261207_230403`.
- **Lý do:** (1) A-22 tối 07/12 dừng lỗi EMERGENCY, thợ dò thông số (94 lần đổi, 0 shot) nhưng AI báo "chỉnh thông số dồn dập 47 lần/2h" – đếm tổng dòng nhật ký `ParamChange`, không phân biệt máy chạy/dừng; phiên bản điều kiện đúc (`MoldCondition`, 20 shot ổn định) vốn không lưu. (2) Check sheet: phiếu gửi xong (toast "Đã lưu.") nhưng khung "1 phiếu chờ gửi" không vẽ lại; bấm "Gửi ngay" với hàng đợi rỗng báo "Chưa gửi được (kiểm tra mạng)".
- **Nội dung:** SQL 84: view `vw_AgentParamChangeRecent` (từng lần đổi 6h + số shot 15 phút trước + phút từ lắp khuôn), hàm `fn_AgentCondDiff` (thông số hiện tại khác phiên bản điều kiện đúc gần nhất trước đợt chỉnh; chỉ so thông số có ở cả 2 bên; bỏ qua nếu đổi khuôn sau đợt chỉnh), GRANT `mes_agent_ro`/`mes_app`. Agent (`watcher.py`): tách đợt chỉnh (cách < 5 phút), đang chạy ≥ 4 đợt/2h mới tạo PARAM_CHURN; chỉnh lúc dừng không cảnh báo, đưa vào bản giao ca (`param_adjust_while_stopped`); chạy lại ≥ 20 shot thì so phiên bản, khác → cảnh báo 0-token `PARAM_DIFF`. `SysSettings.cs`: thêm `agentParamBurstGapMin` 5, `agentParamBurstThreshold` 4, `agentParamRunShots15` 3; đổi mô tả `agentParamChurnThreshold` (chỉ để AI tra cứu); `AgentApi.cs` đồng bộ thêm khóa + `cond_stable_shots`. `app.js`: vẽ lại khung phiếu chờ sau khi gửi xong; "Gửi ngay" khi hàng đợi rỗng báo "Không còn phiếu chờ gửi.".
- **Kiểm tra:** MSBuild 0 lỗi; node --check OK; py_compile OK; E2E MES Agent trên MES_THU 9/9; `99_SelfTest.sql` MES_THU "TẤT CẢ ĐỀU ĐÚNG"; KiemTra settings + checksheet 3 cỡ 0 lỗi; sau cài: 4 dịch vụ Running, HTTP 8080 = 200, DB MES có view + hàm, quyền SELECT cho `mes_agent_ro`/`mes_app`; worker Agent khởi động lại, log không Traceback.
- **Quay lại:** Web/app.js chép Backup vào `Web`; Agent `git checkout aeb1ce8 -- src/MesAgent` + khởi động lại tác vụ `InjectionMES_AgentWorker`; view/hàm mới để lại vô hại (hoặc `DROP VIEW dbo.vw_AgentParamChangeRecent; DROP FUNCTION dbo.fn_AgentCondDiff`).

## 2026-12-07 (l) – MES Agent “Always ON”: giao ca đúng giờ, tự hồi phục, giảm token (gói `2026-12-07l_agent_always_on`)
- **Cài:** 07/12/2026 22:27 (`Web\MesWeb.exe`; không SQL; đã khởi động lại worker MES Agent). Backup: `C:\InjectionMES\Backup6-12-07l_agent_always_on_20261207_222725`.
- **Lý do:** đối chiếu bài "Trợ lý AI MES" với dữ liệu 06–07/12: giao ca 07:45/19:45 cửa sổ 10 phút nên chỉ 1 lần tự động/2 ngày; worker im lặng 06:02–09:15 không tự hồi phục; FOLLOWUP_CHECK gọi LLM tốn ~738k token, 25/26 cảnh báo bị bỏ qua, A-08 6 cảnh báo/2 h; ~2,15 triệu token/ngày, ~24k/lượt, không cache; ghi chú ca không được đọc; KakaoText 765 ký tự.
- **Nội dung:** Đợt 1 – giao ca 07:50/19:50 có bù trễ 180 phút (`watcher.py`), watchdog 15 phút + khóa worker (`worker.py`), tự đưa lại sự kiện lỗi chạm trần token khi sang ngày / tăng trần, khi chạm trần vẫn xử lý giao ca + loại 0-token, gọi API thử lại 5/15/45 s (`llm.py`). Đợt 2 – prompt caching + effort thấp cho lượt live, FOLLOWUP_CHECK 0-token (≥3 shot/15 phút → monitoring; vẫn dừng → gộp 1 cảnh báo/máy, hẹn 30/60/120 phút, tối đa 3/24 h, bỏ qua dừng có kế hoạch), gộp cảnh báo mở theo máy + loại, ngữ cảnh theo loại sự kiện, "Sửa sai AI" ghi ngay `instructions/feedback_live.md` (0-token; Dreaming gộp/dọn 3 ngày). Đợt 3 – bản giao ca có OEE/A/P/Q bình quân theo giờ KH, số máy chạy/dừng KH/mất kết nối, ghi chú ca (SHIFT_NOTE ≤ 300 ký tự), KakaoText ≤ 750 ký tự. `SysSettings.cs`: mặc định `agentHandoverTimes` 07:50,19:50. Mẫu `memory/instructions/shift_handover.md` cập nhật (repo memory riêng).
- **Kiểm tra:** py_compile; E2E `src\MesAgent\scripts
un_test_e2e.py` trên MES_THU (mock) 8/8 đạt; MSBuild 0 lỗi; KiemTra settings 1 trang × 3 cỡ 0 lỗi; sau cài: 4 dịch vụ Running, HTTP 8080 = 200, worker Agent khởi động lại (kết quả log ghi trong báo cáo phiên).
- **Quay lại:** Web: chép Backup vào `Web`; Agent: `git checkout 98a2153 -- src/MesAgent` rồi khởi động lại tác vụ `InjectionMES_AgentWorker`.

## 2026-12-07 (k) – Sửa lỗi tìm ra khi review các gói 07/12 (gói `2026-12-07k_sua_sau_review_0712`)
- **Cài:** 07/12/2026 21:44 (`Web\MesWeb.exe` + `Collector\InjectionCollector.exe`; không SQL; đã khởi động lại worker MES Agent để nạp Python). Backup: `C:\InjectionMES\Backup\2026-12-07k_sua_sau_review_0712_20261207_214403`.
- **Nội dung:** `Api.cs` (hoàn tác SMED khi xóa MoldChange dùng mẫu LIKE `[[]MC#id]%`; xóa người dùng DELETE trước rồi mới gỡ phiên/mã ghi nhớ); `PlanShift.cs` (chụp `ProducedAtChange` trước khi xóa KH cũ, lỗi chụp chỉ log); `PlanChanges.cs` (trạng thái Đang chạy / Hồi tố, không tính KPI phản ứng, bọc ngoặc WHERE, log thay catch rỗng); `ModbusIoDriver.cs` (xóa thời gian pha cũ khi reset, giữ CycleTime chờ gắn shot); `MachineRunner.cs` (sàn poll 50 ms chỉ ModbusIO, log chạy tay tối đa 1 dòng/máy/10 phút); MES Agent `runner.py`/`tools.py`/`db.py`/`worker.py` (FOLLOWUP_CHECK chỉ tự đóng khi ≥3 shot/15 phút, hẹn lại khi cooldown, tối đa 3 lần/24h, chống spam ALERT theo máy + tiền tố dedup_key, cooldown nạp nóng).
- **Kiểm tra:** MSBuild 0 lỗi; KiemTra trang analysis, users, molds 3 cỡ 0 lỗi; py_compile OK; sau cài 4 dịch vụ Running, HTTP 8080 = 200, log Collector/Web không lỗi mới, worker Agent chạy lại không Traceback.
- **Quay lại:** dừng `MesWeb` / `InjectionCollector`, chép `Backup\…` vào `Web` / `Collector`.

## 2026-12-07 (j) – Sửa lỗi KHSX không cập nhật: bulk copy PlanShiftChange thiếu quyền ALTER (gói `2026-12-07j_sua_khsx_bulk_check`)
- **Cài:** 07/12/2026 20:35 (`Web\MesWeb.exe`; không SQL, không đổi `app.js`/`app.css`, không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup6-12-07j_sua_khsx_bulk_check_20261207_203546\Web`.
- **Lý do:** từ 07/12 13:32 MesWeb log mỗi 10 s `KHSX: Lỗi đọc file: Bulk copy failed … ALTER TABLE permission on table dbo.PlanShiftChange` (602 lần/ngày); cả giao dịch đọc KHSX bị hoàn tác nên KHSX không cập nhật khi file đổi.
- **Nội dung:** `src\MesWeb\PlanShift.cs` (~dòng 1069): `SqlBulkCopyOptions.Default` → `CheckConstraints` (bảng có CHECK `CK_PlanShiftChange_Type`, SQL 79; bulk copy không hint đòi ALTER TABLE mà `mes_app` không có).
- **Kiểm tra:** thử trên `MES_THU` (EXECUTE AS USER mes_app, rollback): Default → lỗi y hệt, CheckConstraints → ghi được; MSBuild 0 lỗi; KiemTra trang analysis 3 cỡ 0 lỗi; sau cài 20:35:54 KHSX đọc thành công (Rev #751), không còn lỗi `PlanShiftChange`.
- **Quay lại:** chép `Backup\…\Web` vào `Web` (dừng `MesWeb` trước).

---
## 2026-12-07 (i) – Kiểm soát chặt chẽ SMED Giai đoạn 1 + 2 & sửa 4 lỗi phân quyền Nhập liệu (gói `2026-12-07i_smed_kiem_soat_va_quyen_nhap`)
- **Cài:** 07/12/2026 14:46 (`Database\83_SmedKiemSoat.sql`, `Web\MesWeb.exe`, `Web\wwwroot\app.js`, `Web\wwwroot\app.css`; không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-07i_smed_kiem_soat_va_quyen_nhap_20261207_144635\Web`.
- **Lý do:** (1) siết chặt đo đạc, quy trình ghi nhận và phân tích quản trị thời gian thay khuôn (SMED) theo cỡ máy sát thực tế KTV thay xong mới bấm lắp khuôn; (2) sửa 4 lỗi phân quyền `canCreate`/`canEdit` tương tự lỗi Shot/PM phát hiện qua kiểm toán toàn hệ thống.
- **Nội dung:**
  - `Database\83_SmedKiemSoat.sql` (+ `THU_TU_CAI_DAT.txt`): thêm `dbo.Machine.ClampTon`, thêm `ChangeType`, `Technician`, `BackdateReason`, `OverReason/OverNote/OverBy/OverAt`, `AutoReasonApplied` vào `dbo.MoldChange`, bổ sung 6 mục lý do cấp 2 thay khuôn vào `dbo.StopReasonL2`.
  - `src\InjectionCollector\Core\SysSettings.cs` & `SystemSettings.cs`: thêm 23 cài đặt động SMED (cửa sổ đo `-180p/+60p`, số shot ổn định `10`, giữ ổn định `5p`, định mức 3 cỡ máy `≤100T / 101–220T / >220T`, tự gán lý do dừng, ngưỡng lùi giờ & chốt chặn máy đang chạy).
  - `src\MesWeb\Api.cs` & `Access.cs`: thêm cột `ClampTon` ở Danh mục Máy, `GET /api/moldchanges/techs`, chốt chặn máy đang chạy (`409 RUNNING_GUARD`) & ghi lùi giờ, tự động gán lý do dừng `KHUONKH`/`KHUON` theo 6 quy tắc chặt (không ghi đè lý do đã có, không nuốt dừng > 4h, hoàn tác sạch theo dấu `[MC#id]` khi xóa).
  - `src\MesWeb\Analysis.cs`: bỏ N+1 query (gộp `Shot`, `StatusEvent`, `Shift`, `Reject`), trừ dừng ngoài khuôn khỏi `StopMin`, siết `StableShot`, gắn cờ `Ghi trễ` / `Dính chờ KH`, định mức theo `ClampTon`, đối chiếu Phế khởi động, thêm `POST /api/analysis/changeovers/{id}/explain` và `summary` (Median, `% Đạt`, xu hướng, KTV/Ca/Cỡ máy/Pareto vượt chuẩn).
  - `src\MesWeb\wwwroot\app.js`, `app.css` & `MoldCondition.cs`: nâng cấp UI Thay khuôn & Phân tích SMED (KPI Median/`% Đạt`, biểu đồ xu hướng + Pareto, nút Giải trình ca đỏ, 4 tab tổng hợp, xuất Excel); sửa 4 lỗi `canCreate`/`canEdit` ở Điều kiện đúc (`Lưu bộ hiện tại`), Bàn giao ca (`Sửa sai`), Quét QR xác nhận (`canEdit('catalog')`) và Check sheet (`Không áp dụng`).
- **Kiểm tra:** `node --check` 0 lỗi, MSBuild `Release|x86` 0 lỗi, `83_SmedKiemSoat.sql` PARSEONLY 0 lỗi, `99_SelfTest.sql` đạt `TẤT CẢ ĐỀU ĐÚNG`.

---
## 2026-12-07 (h) – Sửa phân quyền nút Đọc kiểm tra (Shot) & Ghi PM khi quét QR khuôn (gói `2026-12-07h_sua_quyen_nhap_shot_pm`)
- **Cài:** 07/12/2026 14:26 (`Web\wwwroot\app.js`, không đổi SQL / `MesWeb.exe` / không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-07h_sua_quyen_nhap_shot_pm_20261207_142616\Web`.
- **Lý do:** tài khoản Kỹ thuật viên chỉ có quyền **Nhập** (`Create`) ở chức năng *Shot khuôn* (không có quyền **Sửa/Xóa**) khi chụp QR khuôn bị ẩn 2 nút *Đọc kiểm tra* và *Ghi PM* (chỉ hiện mỗi nút *Đóng*), đồng thời ẩn tab *Nhập liệu* và dải *Khuôn chờ nhập số*.
- **Nội dung:**
  - `src\MesWeb\wwwroot\app.js` (`pageMoldShot`): tách riêng `create = canCreate('moldshot')` cho tab *Nhập liệu*, dải *Khuôn chờ nhập số*, chọn sẵn khuôn khi quét QR / từ *Hoạt động máy* và 2 nút *Đọc kiểm tra* / *Ghi PM* trong hộp thoại chi tiết khuôn; giữ nguyên `edit = canEdit('moldshot')` cho nút *Xác nhận* / *Xóa*; đồng bộ nút *Gán/Đổi mã QR* theo `canEdit('catalog')` khớp với `Access.cs`.
- **Kiểm tra:** `node --check src\MesWeb\wwwroot\app.js` đạt (0 lỗi), rà soát `git diff` gọn 6 vị trí trong `pageMoldShot`.
- **Quay lại:** `git checkout` bản `app.js` trước đó hoặc chép từ `Backup\`.

---
## 2026-12-07 (g) – Sửa UI/UX trang Trợ lý AI & bổ sung đổi userid, xóa người dùng (gói `2026-12-07g_agent_ux_user_del`)
- **Cài:** 07/12/2026 13:23 (`Database\82_QuyenXoaNguoiDung.sql`, `Web\MesWeb.exe`, `Web\wwwroot\app.js`, khung PWA mã `43c63cc6`; không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-07g_agent_ux_user_del_20261207_132345\Web`.
- **Lý do:** (1) trên trang Trợ lý AI (`#handover`), khi bấm *Sửa sai* trên thẻ cảnh báo, thẻ không biến mất ngay mà phải chờ Worker chạy nền và tới lượt web tự tải lại sau 60 giây; các nút *Xác nhận* / *Ẩn* / *Tạo lại* chưa khóa chống bấm đúp và chưa phản hồi tức thì; (2) bổ sung chức năng đổi tên đăng nhập (`UserName` / userid) và xóa tài khoản trên trang *Người dùng*.
- **Nội dung:**
  - `src\MesWeb\AgentApi.cs` & `src\MesWeb\wwwroot\app.js`: trong `Feedback`, đóng ngay thẻ `Kind = 'ALERT'` sang `DISMISSED` (`AckBy`, `AckAt`, `UpdatedAt`) và trả cờ `dismissed`; trên giao diện gỡ ngay thẻ cảnh báo, giảm số đếm/badge và báo toast tức thì khi bấm *Sửa sai* / *Ẩn*, cập nhật ngay khi bấm *Xác nhận* kèm khóa nút chống bấm đúp; nút *Tạo lại* biên bản giao ca tự theo dõi mỗi 4 giây cho tới khi có bản nháp mới; reset form Ghi chú ca sau khi gửi và thêm trạng thái bận cho nút Làm mới.
  - `Database\82_QuyenXoaNguoiDung.sql` (+ `THU_TU_CAI_DAT.txt`): cấp quyền `DELETE` trên `dbo.AppUser` cho `mes_app` (các bảng `LoginToken`, `PushSubscription`, `NotificationUser` đã có `ON DELETE CASCADE`).
  - `src\MesWeb\Api.cs`, `Access.cs`, `Auth.cs`, `app.js`: mở khóa đổi `UserName` trong `SaveUser` (kiểm tra 1–50 ký tự, chống trùng, chặn khóa/hạ quyền Admin hoạt động cuối cùng, thu hồi phiên nếu đổi của người khác hoặc đồng bộ phiên nếu tự đổi); thêm `DELETE /api/users/{id}` (`DeleteUser`, chặn tự xóa chính mình và Admin hoạt động cuối cùng); thêm `Access.RenameOrRemoveUser` đồng bộ phân quyền riêng theo tên; thêm nút *Xóa* kèm hộp thoại xác nhận `confirmDlg` ở cả bản máy tính và điện thoại.
- **Kiểm tra:** `node --check` 0 lỗi, MSBuild `Release|x86` 0 lỗi, chạy `82_QuyenXoaNguoiDung.sql` OK, `99_SelfTest.sql` đạt `TẤT CẢ ĐỀU ĐÚNG`. Sau cài production: `THÀNH CÔNG`, `DA_CAI.txt: có`, dịch vụ `MesWeb` đang `Running`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-07 (f) – Moxa E2210 đo thời gian chu kỳ & các pha ép từ DI0/DI3/DI4/DI5 (gói `2026-12-07f_moxa_tag_chu_ky`)
- **Cài:** 07/12/2026 13:00 (`Database\81_MoxaTagChuKy.sql`, `Collector\InjectionCollector.exe`; không đổi Web). Backup: `C:\InjectionMES\Backup\2026-12-07f_moxa_tag_chu_ky_20261207_130008\Collector`.
- **Lý do:** đo chi tiết chu kỳ, thời gian phun, giữ áp/nén, lấy nhựa, làm nguội và mở khuôn cho các máy dùng Moxa ioLogik E2210.
- **Nội dung:**
  - `src\InjectionCollector\Drivers\ModbusIoDriver.cs`: bổ sung 4 kênh `InjectInput` (`DI0`), `HoldPressInput` (`DI3`), `ChargeInput` (`DI4`), `MoldOpenInput` (`DI5`); dùng đồng hồ monotonic (`Stopwatch`) đo `InjTime_s` (tách riêng phun thuần khi `DI0` lồng với `DI3`), `HoldTime_s`, `FillHoldTime_s`, `ChargeTime_s`, `CoolTime` (hết nén → mở khuôn), `MoldOpenTime_s`, `CycleTime_s`; tự reset mốc đo khi máy chuyển chế độ tay hoặc mất kết nối.
  - `src\InjectionCollector\MachineRunner.cs`: hạ sàn `PollIntervalMs` từ `200 ms` xuống `50 ms`.
  - `Database\81_MoxaTagChuKy.sql` + `THU_TU_CAI_DAT.txt`: cập nhật mẫu `MOXA-E2210` (bỏ `RunInput`, thêm 4 tag mới + `PollIntervalMs: 100` mặc định, chỉnh trực tiếp ở *Danh mục → Mẫu cấu hình máy*) và thêm nhãn `HoldTime_s` vào `dbo.ParamLabel`.
- **Kiểm tra:** đo sóng thực tế trên `A-18`, MSBuild `Release|x86` 0 lỗi, thử `81_MoxaTagChuKy.sql` trong `ROLLBACK` đạt, `99_SelfTest.sql` đạt `TẤT CẢ ĐỀU ĐÚNG`.

---
## 2026-12-07 (e) – Moxa / Modbus chỉ tính shot khi máy đang Auto (gói `2026-12-07e_moxa_shot_chi_auto`)
- **Cài:** 07/12/2026 11:22 (`Collector\InjectionCollector.exe`, `Web\MesWeb.exe`; không SQL / không đổi giao diện JS/CSS). Backup: `C:\InjectionMES\Backup\2026-12-07e_moxa_shot_chi_auto_20261207_112217\`.
- **Lý do:** bộ đếm phần cứng trên module Moxa ioLogik E2210 tăng cả khi máy đang chạy tay / chỉnh khuôn (tín hiệu `AutoInput` tắt), gây đếm thừa shot vào sản lượng và OEE.
- **Nội dung:**
  - `src\InjectionCollector\Core\SysSettings.cs`: thêm tùy chọn cài đặt động `modbusShotAutoOnly` (mặc định `true`) trong nhóm *Thu thập dữ liệu máy* để Quản trị bật/tắt trên web (có thể ghi đè từng mẫu bằng `ShotOnlyInAuto` trong `ConfigJson`).
  - `src\InjectionCollector\Core\Common.cs`, `Drivers\ModbusIoDriver.cs`, `MachineRunner.cs`: thêm cờ `Reading.IgnoreShots`; khi bật lọc và `AutoMode == false` (chỉ áp dụng máy có khai `AutoInput`, giữ nguyên `AutoActiveLow` & `AutoHoldSec`) thì không ghi `dbo.Shot` và không đổi `LastShotTime`, nhưng vẫn cập nhật mốc `_lastCounter` và đồng bộ ngay `MachineLive.ShotCount` để khi bật lại Auto hoặc khởi động lại Collector không bị cộng dồn xung chạy tay (hỗ trợ cả `Counter` 16/32-bit và `Edge`).
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi. Sau cài production: `THÀNH CÔNG`, khớp SHA-256 cả `InjectionCollector.exe` & `MesWeb.exe`, 4 dịch vụ `Running`, `HTTP 8080: 200`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` và `C:\InjectionMES\Collector` (dừng 2 dịch vụ `MesWeb` và `InjectionCollector` trước).

---
## 2026-12-07 (b) – Chuyển các ô cài đặt cố định / danh mục sang select box & chip chọn (gói `2026-12-07b_caidat_selectbox`)
- **Cài:** 07/12/2026 08:50 (`Web\wwwroot\app.js`, `Web\wwwroot\app.css`, khung PWA mã `4fcfd9d0`; không SQL / không thay `MesWeb.exe` / không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-07b_caidat_selectbox_20261207_085043\Web`.
- **Lý do:** giảm sai sót gõ tay cho Quản trị khi chỉnh các cài đặt có tập giá trị cố định hoặc chọn từ danh mục Lý do dừng.
- **Nội dung:**
  - `src\MesWeb\wwwroot\app.js` & `app.css`: đổi `moldOcrEngine`, `moldOcrMediaRes`, `dtShortReason` sang `<select>`; đổi `moldOcrModel` sang `<select>` kèm tùy chọn *Khác (nhập tay)…* (đồng bộ cả trong hộp thoại *Cài đặt khóa OCR*); đổi `dtStickyReasons` sang nhóm chip chọn nhiều lấy động từ danh mục Lý do dừng; căn chỉnh mobile full-width.
- **Kiểm tra:** `node --check` 0 lỗi, Playwright trang `settings × 3 cỡ – 0 lỗi`. Sau cài production: `THÀNH CÔNG`, `DA_CAI.txt: có`, 4 dịch vụ `Running`, `HTTP 8080: 200`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-07 (a) – Tách 3 hiệu suất OEE, chuẩn hóa 3 cụm lý do dừng & xử lý bật máy sớm sau đêm nghỉ (gói `2026-12-07a_oee_lydodung_batmaysom`)
- **Cài:** 07/12/2026 08:09 (`Database\77_ChuanHoaNhomLyDoDung.sql`, `Database\78_BatMaySomSauDemNghi.sql`, `Web\MesWeb.exe`, `Web\wwwroot\app.js`, `Web\wwwroot\app.css`, khung PWA mã `216778a9`; không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-07a_oee_lydodung_batmaysom_20261207_080950\Web`.
- **Lý do:** (1) hiển thị rõ 3 chỉ số hiệu suất (*HS thời gian · HS tính năng · HS tổng hợp* kèm *Chất lượng*); (2) gom nhóm lý do dừng theo thực tế xưởng để giảm tỷ lệ `KHAC` và áp dụng chính sách OEE mới (`THUKHUON` không trừ OEE, `KHUONKH` trừ HS thời gian); (3) tránh tính OEE tăng ca đêm Chủ nhật khi máy chỉ bật chạy sớm `05:00–08:00` sáng Thứ 2.
- **Nội dung:**
  - `src\MesWeb\wwwroot\app.js` & `app.css`: thêm dải 4 thẻ KPI tổng hợp giai đoạn ở `#oee`, đổi nhãn cột & CSV & Phiếu in A4 sang `HS thời gian` / `HS tính năng` / `Chất lượng` / `HS tổng hợp`, bổ sung dòng phụ `TG …% · TN …%` ở `#overview`, đồng bộ `#shothour`; gom `reasonPad` thành 3 cụm màu (*Có kế hoạch · Không trừ OEE* / *Kỹ thuật & Khuôn · Trừ HS thời gian* / *Vận hành & Khác · Trừ HS thời gian*) và mở rộng chip cấp 2 `DT_L2` cho 7 mã.
  - `Database\77_ChuanHoaNhomLyDoDung.sql` (+ `THU_TU_CAI_DAT.txt`): thêm mã `THUKHUON` (`IsPlanned = 1`), chuyển `KHUONKH` sang `IsPlanned = 0`, chuẩn hóa tên 8 mã hiện có (giữ nguyên `Code` bảo toàn lịch sử).
  - `Database\78_BatMaySomSauDemNghi.sql` & `src\InjectionCollector\Core\SysSettings.cs`: thêm cài đặt động `holidayWarmupHours` (mặc định `3` giờ, `0 = tắt`) và `THUKHUON` vào `dtStickyReasons`; cập nhật `usp_CalcOeeShift` để máy chỉ chạy trong khung bật sớm `[ShiftEnd - holidayWarmupHours, ShiftEnd)` của đêm nghỉ trước ca ngày làm việc sẽ không tính OEE đêm nghỉ (`OEE = NULL`), chuyển `Shots`/`TotalParts` sang ca ngày kế tiếp, và OEE ca ngày chỉ tính trong đúng khung ca ngày.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi, `node --check` 0 lỗi, `99_SelfTest.sql` đạt, SQL `77` & `78` idempotent 2 lần trên `MES_THU`, Playwright `5 trang × 3 cỡ – 0 lỗi`. Sau cài production: `THÀNH CÔNG`, khớp SHA-256 `Web\MesWeb.exe`, 4 dịch vụ `Running`, `HTTP 8080: 200`, đã chạy `usp_CalcOeeShift '2026-12-06', '2026-12-07'` xác minh `A-01, A-05, A-06, A-08` đêm `06/12` về `OEE = NULL` và sản lượng cộng đúng sang sáng `07/12`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (j) – Tự động gán `Không có KHSX` cho lần dừng xả nhựa trước ngày nghỉ (gói `2026-12-06j_tu_gan_xa_nhua_truoc_nghi`)
- **Cài:** 06/12/2026 22:12 (`Web\MesWeb.exe`; không SQL / không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-06j_tu_gan_xa_nhua_truoc_nghi_20261206_221229\Web`.
- **Lý do:** cuối ca đêm Thứ 7 (07:00–08:00 sáng Chủ nhật) hoặc trước ngày Lễ, công nhân dừng máy sớm để xả nhựa trục vít rồi nghỉ xuyên ngày nghỉ; trước đây bị lọt luật `dtAutoCalendar` (chỉ bắt lần dừng trọn 100% trong giờ nghỉ) khiến treo đỏ suốt ngày nghỉ.
- **Nội dung:**
  - `src\InjectionCollector\Core\SysSettings.cs`: thêm tùy chọn cài đặt động `dtAutoPreHolidayMin` (mặc định `60` phút, `0 = tắt`) trong nhóm *Lý do dừng*.
  - `src\MesWeb\DowntimeAuto.cs`: thêm luật `2a` — nếu lần dừng bắt đầu trước mốc nghỉ không quá `dtAutoPreHolidayMin` phút (`WorkingSeconds > 0 && <= N phút`) và kéo dài sang thời gian nghỉ theo Lịch sản xuất từ `30` phút trở lên → tự động gán `KHONGKH` (`Tự động: xả nhựa trước lịch nghỉ`) và tự tính lại OEE.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi. Sau cài production: `THÀNH CÔNG`, khớp SHA-256 `Web\MesWeb.exe`, 4 dịch vụ `Running`, `HTTP 8080: 200`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (i) – Xóa sạch và gộp gọn dòng trên tab Lịch sử nhập lý do dừng (gói `2026-12-06i_gon_lich_su_dung`)
- **Cài:** 06/12/2026 22:06 (`Database\76_QuyenXoaLichSuDung.sql`, `Web\MesWeb.exe`; không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-06i_gon_lich_su_dung_20261206_220637\Web`.
- **Lý do:** khi bấm **Xóa** lý do dừng ở tab *Lịch sử nhập*, xóa luôn các dòng của lần dừng đó khỏi danh sách (tránh hiện cả dòng `(Đã xóa)` lẫn dòng cũ); khi bấm **Sửa**, thay thế gọn thành 1 dòng mới duy nhất; vết kiểm toán vẫn lưu đầy đủ trong `dbo.AuditLog`.
- **Nội dung:**
  - `Database\76_QuyenXoaLichSuDung.sql` (+ `THU_TU_CAI_DAT.txt`): cấp quyền `DELETE` trên `dbo.DowntimeReasonLog` cho `mes_app` và dọn sạch các dòng `NewReason = ''` rỗng cùng dòng cũ tương ứng.
  - `src\MesWeb\DowntimeLog.cs` & `Api.cs`: thêm `DeleteForEventsTx` gọi trong cùng giao dịch của `ClearReason` và `SetReason`; lọc `ISNULL(l.NewReason, '') <> ''` trong `DowntimeLog.Query`.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi, `76_QuyenXoaLichSuDung.sql` idempotent 2 lần trên `MES_THU`, kiểm thử thực tế trên `MES_THU` (`8099`) xác nhận Sửa thay thế gọn (`371 → 366`) và Xóa biến mất sạch (`366 → 365`). Sau cài production: `THÀNH CÔNG`, khớp SHA-256 `Web\MesWeb.exe`, 4 dịch vụ `Running`, `HTTP 8080: 200`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (h) – Bổ sung Sửa và Xóa (gỡ) lý do dừng đã gán trên Lịch sử nhập & popup chọn lý do (gói `2026-12-06h_sua_xoa_lich_su_dung`)
- **Cài:** 06/12/2026 21:49 (`Web\MesWeb.exe`, `Web\wwwroot\app.js`, khung PWA mã `12f100a9`; không SQL / không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-06h_sua_xoa_lich_su_dung_20261206_214940\Web`.
- **Lý do:** cho phép người có quyền **Được sửa / xóa** của trang Lý do dừng máy sửa hoặc xóa (gỡ về trống) lý do đã gán ngay tại tab *Lịch sử nhập* và trong popup sửa `dtQuick`, tự động tính lại OEE và vẫn giữ vết kiểm toán.
- **Nội dung:**
  - `src\MesWeb\Access.cs`, `DowntimeLog.cs`, `Api.cs`: thêm `POST /api/downtime/clear` (bắt buộc quyền `Edit` ở cả `Access.RouteMap` lẫn `Access.RequireEdit`); mở rộng `SetReason` & `ClearReason` nhận trực tiếp `logId` từ `dbo.DowntimeReasonLog` (truy ngược đúng các `StatusEvent.Id` theo `MachineId` + `[StartTime, EndTime)`); ghi vết xóa lý do (`NewReason = ''`) trong `DowntimeReasonLog` + `AuditLog` và tự gọi `AnalysisApi.RecalcOee`.
  - `src\MesWeb\wwwroot\app.js`: thêm nút **Sửa** và **Xóa** (với tài khoản có `canEdit('downtime')`) ở tab *Lịch sử nhập* (desktop + mobile) và nút **Xóa lý do** trong chân popup `dtQuick`; hiển thị nhãn `(Đã xóa)` và nhóm lọc *Đã xóa lý do* trong lịch sử.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi, `node --check` 0 lỗi, kiểm thử thực tế trên `MES_THU` (`8099`) cả 2 luồng Xóa (`cleared: 1`, ghi vết `New=''`) và Sửa lại từ `logId` (`HTTP 200`), Playwright trang `downtime × 3 cỡ – 0 lỗi`. Sau cài production: `THÀNH CÔNG`, khớp SHA-256 `Web\MesWeb.exe`, 4 dịch vụ `Running`, `HTTP 8080: 200`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (g) – Thêm bộ OCR Claude Vision API (Anthropic) cho bộ đếm shot khuôn & tag khuôn (gói `2026-12-06g_ocr_claude_api`)
- **Cài:** 06/12/2026 20:43 (`Web\MesWeb.exe`, `Web\wwwroot\app.js`, khung PWA mã `6473252c`; không SQL / không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-06g_ocr_claude_api_20261206_204310\Web`.
- **Lý do:** bổ sung tùy chọn dùng Claude Vision API (Anthropic, mặc định `claude-sonnet-5-5`) song song với Gemini trong Cài đặt OCR để Quản trị có thể chuyển đổi chủ động khi cần.
- **Nội dung:**
  - `src\MesWeb\MoldTagOcr.cs`: thêm `ClaudeOcrProvider` (`engine = "claude"`, gọi `https://api.anthropic.com/v1/messages`, mặc định `claude-sonnet-5-5`, không gửi `temperature`, `max_tokens = 1024`); tách API key theo hãng (`sk-ant-...` cho Claude, còn lại cho Gemini) trong `MoldOcrKey`; tự dùng sẵn biến môi trường `MES_AGENT_LLM_API_KEY` trên server khi chưa nhập key Claude riêng; tích hợp đếm token/chi phí tháng & xử lý mã lỗi Anthropic (`401`/`404`/`429`/`529`).
  - `src\InjectionCollector\Core\SysSettings.cs` & `src\MesWeb\wwwroot\app.js`: bổ sung lựa chọn `Claude Vision API (Anthropic – chính xác cao)` trong hộp thoại *Cài đặt khóa OCR*, tự gợi ý `claude-sonnet-5-5` khi chuyển sang Claude, gắn nhãn hãng cho từng key và hiển thị trạng thái `Key server (MES_AGENT)`.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi, `node --check` 0 lỗi, kiểm thử thực tế trên `MES_THU` (`8099`) đọc ảnh bộ đếm thật chính xác 100% + benchmark 3 model Claude (`haiku-5-5`, `sonnet-5-5`, `opus-5-5`) trên 15 ảnh khó, Playwright **3 trang × 3 cỡ – 0 lỗi**. Sau cài production: `THÀNH CÔNG`, khớp SHA-256 `Web\MesWeb.exe`, 4 dịch vụ `Running`, `HTTP 8080: 200`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (f) – Tách riêng quyền Nhập (thêm mới) với quyền Sửa / Xóa (đi chung) (gói `2026-12-06f_tach_quyen_nhap_sua_xoa`)
- **Cài:** 06/12/2026 19:59 (`Web\MesWeb.exe`, `Web\wwwroot\app.js`, khung PWA mã `6fdcf6f5`; không SQL / không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-06f_tach_quyen_nhap_sua_xoa_20261206_195944\Web`.
- **Lý do:** cho phép Quản trị cấp riêng quyền **Nhập mới** (ghi nhận dữ liệu xưởng) mà không cho **Sửa / Xóa** bản ghi đã lưu; quyền Sửa và Xóa đi chung và tự động bao hàm Nhập & Xem.
- **Nội dung:**
  - `src\MesWeb\` (`Access.cs`, `WebServer.cs`, `Api.cs`, `Plan.cs`, `CheckSheet.cs`): nâng phân quyền từ 2 cấp lên 3 cấp (`View` → `Create` → `Edit/Delete`), tương thích ngược 100% cấu hình `WebSetting ('Access')` cũ (mặc định `Create = Edit` khi chưa tách); phân tách `RouteMap` cho API nhập mới vs sửa/xóa và bổ sung `Access.RequireEdit` trong 4 API lưỡng tính (`SetReason`, `CatalogSave`, `Plan.Save`, `CheckSheet.SaveSlot`).
  - `src\MesWeb\wwwroot\app.js`: thêm hàm `canCreate(id)`, tách bảng **Phân quyền & tính năng** (`#access` cả desktop, thẻ mobile và hộp thoại cấp riêng theo người dùng) thành 3 nhóm **Được xem** · **Được nhập** · **Được sửa / xóa** tự liên kết 3 chiều; tách nút Nhập mới (`canCreate`) vs Sửa/Xóa (`canEdit`) trên các trang nghiệp vụ.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi, `node --check` 0 lỗi, `99_SelfTest.sql` đạt, Playwright **31 trang × 3 cỡ màn hình – 0 lỗi**. Sau cài production: `THÀNH CÔNG`, `DA_CAI.txt: có`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (e) – Thêm vai trò Nhân viên văn phòng (`Office`) vào phân quyền người dùng & thông báo (gói `2026-12-06e_vai_tro_van_phong`)
- **Cài:** 06/12/2026 19:46 (`Database\75_VaiTroVanPhong.sql`, `Web\MesWeb.exe`, `Web\wwwroot\app.js`, khung PWA mã `1195d842`; không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-06e_vai_tro_van_phong_20261206_194622\Web`.
- **Lý do:** tách riêng nhóm phân quyền cho nhân viên văn phòng (Kế hoạch & Báo cáo) để xem toàn bộ báo cáo/OEE/tiến độ/giao ca AI và nhập KHSX + tạo Báo cáo shot khách hàng mà không đụng thao tác kỹ thuật/máy móc.
- **Nội dung:**
  - `Database\75_VaiTroVanPhong.sql` (+ `THU_TU_CAI_DAT.txt`): mở rộng `CK_AppUser_Role` trên `dbo.AppUser` cho phép `'Office'`; bổ sung 1 lần quyền mặc định cho `'Office'` vào `dbo.WebSetting ('Access')` (14 trang Xem + 3 trang Sửa `progress`, `shotreport`, `bugs`, gắn `officeInit: true`, giữ nguyên toàn bộ cấu hình cũ của 4 vai trò kia).
  - `src\MesWeb\` (`Auth.cs`, `Api.cs`, `Access.cs`, `AgentApi.cs`): thêm `Role.Office` kèm `Sessions.LevelOf` giữ tương thích mức `level` 0..3; khai báo quyền mặc định `OfficeView`/`OfficeEdit` trong `Access.Pages`; ánh xạ `OFFICE` trong `AgentApi`.
  - `src\MesWeb\wwwroot\app.js`: bổ sung `Office: 'Văn phòng'` vào `ROLES`, trang Người dùng (`#users`), bảng Phân quyền (`#access` cả desktop & thẻ mobile) và cài đặt Thông báo (`#notify`, mặc định chưa bật).
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi, `node --check` 0 lỗi, `99_SelfTest.sql` đạt, `75_VaiTroVanPhong.sql` idempotent 2 lần + chèn thử `Office` thành công trên `MES_THU`, Playwright **31 trang × 3 cỡ màn hình – 0 lỗi**. Sau cài production: `THÀNH CÔNG`, `DA_CAI.txt: có`, đã xác minh `CK_AppUser_Role` & `WebSetting ('Access')` khớp 100%.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (d) – Xử lý dừng máy báo sơ bộ 5p rồi kéo dài > 2h (2 lớp) & 5 kịch bản leo thang (gói `2026-12-06d_leo_thang_dung_lau`)
- **Cài:** 06/12/2026 18:30 (`Database\74_AgentMes_LeoThang.sql`, `Web\MesWeb.exe`, `Web\wwwroot\app.js`, `app.css`, khung PWA mã `d98fc939`; không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-06d_leo_thang_dung_lau_20261206_183022\Web`.
- **Lý do:** khóa kẽ hở kỹ thuật bấm nhanh 1 chạm lúc mới dừng 5p nhưng thực tế máy nằm im > 2h không bị nhắc bổ sung chi tiết/tiến độ, cùng các biến thể tương tự (`RESOLVED` nhưng vẫn dừng, `KHUONKH` quá 2h, sự cố quên lãng > 2–4h, dừng "nhấp nhả" ngắt quãng).
- **Nội dung:**
  - Lớp 1 (`src\MesWeb\Api.cs`, `app.js`, `app.css`): tính cờ `NeedDetail` cho sự cố/`KHAC` $\ge 30$ phút thiếu chi tiết cấp 2/ghi chú hoặc `DUNGNGAN` $\ge 15$ phút; giữ hiện trong lọc chưa xong & badge đếm với nút cam `· Bổ sung` / `Đổi lý do`; chặn chọn `DUNGNGAN` khi tổng dừng $\ge 15$ phút.
  - Lớp 2 (`Database\74_AgentMes_LeoThang.sql` + `THU_TU_CAI_DAT.txt` + `src\MesAgent\`): tạo view chỉ-đọc `dbo.vw_AgentEscalations` và bộ quét `_scan_escalations` leo thang `WARN` (60p) → `HIGH` (120p + Web Push) cho 5 loại (`DETAIL_MISSING_LONG`, `RESOLVED_STILL_STOPPED`, `STALE_INCIDENT`, `PLANNED_MOLD_OVERRUN`, `INTERMITTENT_STOP`), kèm chốt chống báo giả khi nghỉ xưởng hàng loạt ($\ge 15$ máy) hoặc xả nhựa tan ca; nạp sẵn vào bản giao ca. Bổ sung `USE MES;` chuẩn `CAP_NHAT.bat` cho `73_AgentMes_NangCao.sql` và `74_AgentMes_LeoThang.sql`.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi, `node --check` 0 lỗi, `py_compile` 0 lỗi, `99_SelfTest.sql` đạt, SQL 74 idempotent 2 lần + pass đủ 5/5 kịch bản leo thang trên `MES_THU`, Playwright **31 trang × 3 cỡ màn hình – 0 lỗi**. Sau cài production: `THÀNH CÔNG`, `DA_CAI.txt: có`, `mes_agent_ro` đọc `vw_AgentEscalations` OK.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (c) – Nâng cấp Always-on MES Agent: lọc lỗi PLC nghiêm trọng, cảnh báo chỉnh thông số dồn dập, Web Push & tự dọn thẻ cũ (gói `2026-12-06c_agent_alarm_param_push`)
- **Cài:** 06/12/2026 17:23 (`Database\73_AgentMes_NangCao.sql`, `Web\MesWeb.exe`; không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-06c_agent_alarm_param_push_20261206_1723*\Web`.
- **Lý do:** tận dụng dữ liệu `AlarmLog` & `ParamChange` để phát hiện sớm lỗi PLC nghiêm trọng (pin yếu `BATTERY_LOW`, mất pha, overtravel) và máy bị chỉnh thông số dồn dập bất thường; đẩy thông báo Web Push thẳng về điện thoại khi có bản giao ca / cảnh báo khẩn `HIGH`; đồng thời tự đóng thẻ cũ khi có bản mới hoặc khi admin *Sửa sai AI*.
- **Nội dung:**
  - `Database\73_AgentMes_NangCao.sql` (+ `THU_TU_CAI_DAT.txt`): tạo 2 view chỉ-đọc `vw_AgentCriticalAlarms` (bỏ nhiễu `EMERGENCY`) và `vw_AgentParamChurn2h` (loại trừ máy vừa thay khuôn 45 phút), cấp `GRANT SELECT` cho `mes_agent_ro`, `mes_app`, `mes_grafana`.
  - `src\MesWeb\Notify.cs`: thêm 2 loại thông báo nhóm *"Trợ lý AI"* (`AGENT_HANDOVER`, `AGENT_ALERT`) chạy trên vòng lặp Web Push nền 30 giây.
  - `C:\mes_agent\` (`db.py`, `tools.py`, `watcher.py`, `runner.py`, `config.json`, `instructions\live_policy.md`, `alert_policy.md`): tự động `DISMISSED` bản giao ca cũ cùng ca & thẻ `ALERT` cũ khi có `AGENT_FEEDBACK`, thêm quy ước xả nhựa trục vít tan ca, thêm watcher quét `CRITICAL_ALARM` & `PARAM_CHURN` (ngưỡng `25` lần/2h).
  - Tài liệu: thêm `TaiLieu\GIOI_THIEU_TRO_LY_AI_MES.md` (giới thiệu thực tế cho xưởng, không viết code) và `TaiLieu\LO_TRINH_NANG_CAP_AGENT_MES.md` (lộ trình 4 mục giai đoạn sau).
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi, `py_compile` 0 lỗi, `99_SelfTest.sql` đạt, `73_AgentMes_NangCao.sql` idempotent 2 lần trên `MES_THU`, Python test trên `MES_THU` pass 100%. Sau cài production: 4 dịch vụ Windows `Running`, Web HTTP `200`, `InjectionMES_AgentWorker` `Running` và tự bắt ngay 1 lỗi PLC trên máy `A-17`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (b) – Tinh gọn giao diện #handover (3 tab mobile, icon micro) & rút gọn nội dung giao ca AI (gói `2026-12-06b_gon_giao_dien_handover`)
- **Cài:** 06/12/2026 15:22 (`Web\wwwroot\app.js`, `app.css`, khung PWA mã `b07e2cab`; không SQL / Collector / MesWeb.exe). Backup: `C:\InjectionMES\Backup\2026-12-06b_gon_giao_dien_handover_20261206_152229\Web`.
- **Lý do:** làm gọn màn hình `#handover` trên điện thoại (tránh cuộn dài 4 khối), sửa nút Micro hiện đúng icon micro và rút gọn nội dung bản nháp giao ca + làm sạch định dạng cảnh báo.
- **Nội dung:** `app.js` + `app.css`: nhúng đường dẫn SVG `microphone` vào `TI`; chuyển `#handover` trên màn nhỏ (`<= 960px`) sang 3 tab (`Giao ca` / `Cảnh báo` / `Ghi chú`), bỏ thanh `bar` thừa, gom nút Copy/Tạo lại/Sửa sai về 1 hàng gọn, ẩn dropdown khi chỉ có 1 bản và làm sạch ký tự `\n`/`**`/lặp mã máy; phía `C:\mes_agent\`: cập nhật `instructions/shift_handover.md`, `runner.py` (nhận diện Chủ nhật/ngày nghỉ), `tools.py` (`_clean_display_text`) và dùng `claude-haiku-4-5-20251001` cho tạo nháp nhanh ~10–15s.
- **Kiểm tra:** `node --check app.js` 0 lỗi; Playwright trên `MES_THU` (`handover,downtime` × 5 cỡ màn hình): **0 lỗi**. Sau cài: `THÀNH CÔNG`, `DA_CAI.txt: có`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước).

---
## 2026-12-06 (a) – Hạ tầng Always-on MES Agent, Lý do dừng cấp 2 & Trang Bàn giao ca AI (`#handover`) (gói `2026-12-06a_always_on_mes_agent`)
- **Cài:** 06/12/2026 14:48 (`Database\72_AgentMes.sql`, `Web\MesWeb.exe`, `Web\wwwroot\app.js`, `app.css`, khung PWA mã `b6965fc5`; không dừng `InjectionCollector`). Backup: `C:\InjectionMES\Backup\2026-12-06a_always_on_mes_agent_20261206_144825\Web`.
- **Lý do:** triển khai Always-on MES Agent (File-based Memory 4 tầng + Dreaming `02:30` sáng + Event Inbox/Timers/Outbox) tách biệt an toàn với dữ liệu sản xuất, giúp theo dõi sự cố dài, đối chiếu shot sau xử lý và tự xuất bản nháp bàn giao ca kèm Copy 1 chạm sang KakaoTalk.
- **Nội dung:**
  - `Database\72_AgentMes.sql` (+ `THU_TU_CAI_DAT.txt`, `MatKhau.mau.txt`): thêm 2 cột NULLable `ReasonL2Json`, `WorkflowStatus` vào `dbo.StatusEvent` & `dbo.DowntimeReasonLog`; tạo 3 bảng `AgentEventInbox`, `AgentTimer`, `AgentOutbox`, 6 view chỉ-đọc `vw_Agent*`, thủ tục `usp_AgentCleanup` (90 ngày) và cấp quyền cho `mes_app`, `mes_grafana`, `mes_agent_ro`.
  - `src\MesWeb\` (`AgentApi.cs`, `Api.cs`, `DowntimeLog.cs`, `Access.cs`, `Program.cs`, `SysSettings.cs`): mở rộng `SetReason`/danh sách lý do dừng hỗ trợ chi tiết cấp 2, 5 trạng thái xử lý, ràng buộc dừng sự cố $\ge 30$ phút (`dtDetailMinMinutes`) và đẩy sự kiện an toàn vào `AgentEventInbox`; thêm 6 API `/api/agent/*` và phân quyền trang `handover`.
  - `src\MesWeb\wwwroot\` (`app.js`, `app.css`): nâng cấp popup Chọn lý do dừng (thao tác 1–2 chạm thông minh, chip cấp 2 cho `MAYHONG`/`CHATLUONG`/`KHUON`, 5 chip trạng thái độc lập, nút Micro Web Speech API khi HTTPS) và thêm trang `#handover` (bản nháp giao ca + Copy KakaoTalk, ghi chú ca, cảnh báo/Task, sửa sai AI, lối tắt từ `#oee`).
  - Dịch vụ nền độc lập tại `C:\mes_agent\`: tạo SQL login chỉ-đọc `mes_agent_ro` (bị chặn lỗi `229` khi chạm bảng sản xuất), bộ nhớ `C:\mes_agent\memory\` (37 máy + Git cục bộ), đăng ký Windows Task Scheduler `InjectionMES_AgentWorker` (chạy nền) và `InjectionMES_AgentDreaming` (`02:30` sáng).
- **Kiểm tra:** `72_AgentMes.sql` idempotent 2 lần trên `MES_THU`, `99_SelfTest.sql` đạt, MSBuild `Release|x86` 0 lỗi, `node --check` 0 lỗi, Playwright 4 trang × 5 cỡ màn hình trên `MES_THU` đạt **0 lỗi**, E2E Agent đạt **7/7 ca**. Sau cài production: `THÀNH CÔNG`, `DA_CAI.txt: có`. *(Chưa cập nhật mục `#guide` HDSD — sẽ bổ sung sau khi xưởng dùng thử mẫu bản nháp giao ca thực tế.)*
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ `MesWeb` trước); dừng/gỡ 2 tác vụ `InjectionMES_AgentWorker` & `InjectionMES_AgentDreaming` nếu cần tắt Agent (không ảnh hưởng `InjectionCollector` / `MesWeb`).

---
## 2026-12-04 (l) – Sửa lỗi hiển thị mobile #shothour & API chi tiết ca #oee (gói `2026-12-04l_sua_mobile_shothour_oee`)
- **Cài:** 04/12/2026 12:50 (`Web\MesWeb.exe`, `Web\wwwroot\app.js`, `app.css`, khung PWA mã `901a8c04`). Backup: `C:\InjectionMES\Backup\2026-12-04l_sua_mobile_shothour_oee_20261204_125022\Web`.
- **Lý do:** khắc phục lỗi cột `Máy` trên `#shothour` mobile phình rộng `1.081px` che toàn bộ cột số giờ (do `table.grid tfoot { display: block }` đè lên `table.grid.keept`) và lỗi `400` ở `GET /api/oee/shift-detail` (gọi nhầm `NeedInt` đọc body thay vì `QInt` đọc query).
- **Nội dung:** `app.css`: thu hẹp rule `tfoot` mobile sang `table.grid:not(.keept) tfoot`, giữ `table.grid.keept tfoot { display: table-footer-group }`, chia `.oeesum .anakpi` trên mobile thành 2 cột không cắt số; `app.js`: rút gọn chữ cột đầu dòng tổng `#shothour` thành `Tổng`; `Api.cs`: đổi `c.NeedInt("shiftId")` → `c.QInt("shiftId")`, thêm cận dưới `DATEADD(day, -7, @a)` trên `StatusEvent` và làm tròn `PlanQty` thành số nguyên.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi; `node --check app.js` đạt; xác minh ảnh chụp mobile `375×812` trên `MES_THU`: cột `Máy` về `41px`, hiện đủ các cột giờ có màu, `/api/oee/shift-detail` trả `200 OK` đầy đủ Khuôn/Cav/KH ca/tóm tắt ca. Sau cài: `THÀNH CÔNG`, `DA_CAI.txt: có`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-04 (k) – OEE theo ca (#oee): Phiếu sản lượng ca, Tóm tắt ca & In A4 (gói `2026-12-04k_oee_phieu_san_luong_ca`)
- **Cài:** 04/12/2026 12:33 (`Web\MesWeb.exe`, `Web\wwwroot\app.js`, `app.css`, khung PWA mã `0da31984`; không SQL / Collector). Backup: `C:\InjectionMES\Backup\2026-12-04k_oee_phieu_san_luong_ca_20261204_123315\Web`.
- **Lý do:** nâng cấp trực tiếp màn chi tiết ca trên `#oee` thay thế Phiếu sản lượng ca giấy (`#12`) và phục vụ họp giao ban/tóm tắt ca (`#8`) mà không thêm trang mới.
- **Nội dung:** `src/MesWeb/Api.cs`: mở rộng `/api/oee` trả thêm `MachineId/ShiftId/ShiftStart/ShiftEnd` và thêm `GET /api/oee/shift-detail` (dùng chung quyền `oee`) trả về khuôn chạy chính trong ca (`ShotHour` → fallback `MoldChange`), cavity, KH ca ước theo máy (`PlanItemMold`/`PlanShift`), số lần thay khuôn, top 5 lý do dừng, số lần dừng ≥ 5 phút chưa nhập lý do và Check sheet NG/thiếu trong ngày; `app.js` + `app.css`: bổ sung dải Tóm tắt ca (5 thẻ KPI + top dừng ca), cột Khuôn/Cav/KH ca/Đạt KH + dòng tổng cuối ca, nút `CSV ca` và nút `In A4 Phiếu ca` (`#oeeprint` A4 ngang kèm 3 ô ký tên Tổ trưởng / Kỹ thuật-QC / Quản đốc).
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi; `node --check app.js` đạt; `ChayKiemTra.bat --trang=oee,shothour` trên `MES_THU`: **2 trang × 3 cỡ (`1366×768`, `768×1024`, `375×812`) – 0 lỗi**. Sau cài: `THÀNH CÔNG`, `DA_CAI.txt: có`. (Chưa sửa HDSD; có thể bổ sung mục In A4 phiếu sản lượng ca khi anh Sơn chốt mẫu in thực tế.)
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-04 (j) – Shot theo giờ (#shothour): lọc Cả ngày/Ca 1/Ca 2, gạt Shot/Sản phẩm & dòng tổng tfoot (gói `2026-12-04j_shothour_ca_san_luong`)
- **Cài:** 04/12/2026 12:28 (`Web\wwwroot\app.js`, `app.css`, khung PWA mã `c95c70f7`; không SQL / Collector / MesWeb.exe). Backup: `C:\InjectionMES\Backup\2026-12-04j_shothour_ca_san_luong_20261204_122836\Web`.
- **Lý do:** giúp tổ trưởng xem nhanh sản lượng từng giờ theo từng ca của cả 37 máy ngay trên màn `#shothour` sẵn có.
- **Nội dung:** `app.js` + `app.css`: thêm cụm lọc nhanh `Cả ngày / Ca 1 / Ca 2` (cắt theo khung giờ ca `L.shifts` ngay phía trình duyệt), nút gạt hiển thị ô ma trận `Shot | Sản phẩm`, cột `Tổng SP`, dòng tổng `tfoot` theo từng giờ và toàn xưởng; đồng bộ bảng chi tiết từng máy và xuất CSV theo đúng ca đang lọc.
- **Kiểm tra:** `node --check app.js` đạt; `ChayKiemTra.bat --trang=shothour` trên `MES_THU`: **1 trang × 3 cỡ – 0 lỗi**. Sau cài: `THÀNH CÔNG`, `DA_CAI.txt: có`.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-04 (i) – Giao diện UI-2: báo mất mạng, trạng thái Đang lưu, toast mobile, modal xác nhận & tìm khuôn SP lỗi (gói `2026-12-04i_ui2_offline_busy_toast_modal_rejects`)
- **Cài:** 04/12/2026 11:45 (`Web\wwwroot\app.js`, `app.css`, khung PWA mã `799ebe9a`; không SQL / Collector / MesWeb.exe). Backup: `C:\InjectionMES\Backup\2026-12-04i_ui2_offline_busy_toast_modal_rejects_20261204_114532\Web`.
- **Lý do:** nâng trải nghiệm tương tác ngoài xưởng sau đợt rà soát UI/UX (Gói UI-2).
- **Nội dung:** `app.css` + `app.js`: thêm chip `.netoff` báo mất mạng toàn cục trên `.header` (tự bật/tắt theo sự kiện `online`/`offline` và kết quả `api()`); thêm helper `setBusy()` hiện `Đang lưu…`/`Đang gửi…` kèm spinner cho `dialog()`, `pageMolds`, `pageRejects`, `pageBugs`; cho chạm toast để tắt ngay + đẩy toast lên trên cùng trên mobile (`≤ 760px`) để không che thanh đáy `.csfoot`/bàn phím ảo; chuẩn hóa `dialog()` (nút `✕` góc phải, phím `Esc` gắn `document`, `aria-modal`) và thêm modal xác nhận chuẩn `confirmDlg()` thay `window.confirm()` cho 5 điểm xóa/tháo khuôn ngoài xưởng (`pageBugs`, `pageMolds`, `pageMoldShot`, `pageRejects`, `pageCatalog`); thêm ô tìm khuôn nhanh `moldQ` ở `pageRejects` (`#rejects`).
- **Kiểm tra:** `node --check app.js` đạt; `ChayKiemTra.bat` trên `MES_THU`: **30 trang × 3 cỡ (`1366×768`, `768×1024`, `375×812`) – 0 lỗi**. Sau cài: `THÀNH CÔNG`, `DA_CAI.txt: có`. Không đổi quy trình nghiệp vụ → không cần sửa HDSD.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-04 (h) – Giao diện UI-1: sửa xung đột CSS, tăng tương phản, vùng chạm mobile & nút Quay lại #machine (gói `2026-12-04h_ui1_css_touch_tuong_phan`)
- **Cài:** 04/12/2026 11:41 (`Web\wwwroot\app.js`, `app.css`, khung PWA mã `448b7faf`; không SQL / Collector / MesWeb.exe). Backup: `C:\InjectionMES\Backup\2026-12-04h_ui1_css_touch_tuong_phan_20261204_114107\Web`.
- **Lý do:** khắc phục lỗi ghi đè CSS và cải thiện khả năng đọc/chạm ngoài xưởng (Gói UI-1).
- **Nội dung:** `app.css` + `app.js`: tách `.moldtagdlg` (chụp tag khuôn) khỏi `.tagdlg` (bảng tag cấu hình máy 1200px) và `.pgbar` (Tiến độ SX) khỏi `.pbar` (Shot khuôn); nâng tương phản `--run` (`#15803d`), `--idle` (`#b45309`), `.sysnavc`, `.cschip.future`/`.cscell.na`/`.syskey`; nâng cỡ chữ tối thiểu mobile và vùng chạm nút ngoài xưởng (`.csx` `34px`, `.acts .btn`, `.dchip`, `.waitchip`, `.rjctl .btn`/`.rjnum`, `.acc-mchk`); hiện tên tài khoản trên tablet `761–820px`; thêm nút `Quay lại` ở trang chi tiết máy `#machine`, mũi tên mở rộng dòng mobile (`hasm-exp`) và `title` đầy đủ tên khuôn trên `.tile .line` / `.mmain b`.
- **Kiểm tra:** `node --check app.js` đạt; `ChayKiemTra.bat` trên `MES_THU`: **30 trang × 3 cỡ (`1366×768`, `768×1024`, `375×812`) – 0 lỗi**. Sau cài: `THÀNH CÔNG`, `DA_CAI.txt: có`. Không đổi quy trình nghiệp vụ → không cần sửa HDSD.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-04 (g) – InjectionCollector: chống trùng COMMIT, gộp Live/ParamCurrent theo máy & giảm áp CollectorLog (gói `2026-12-04g_collector_toi_uu_db`)
- **Cài:** 04/12/2026 10:34 (chỉ `Collector\InjectionCollector.exe`, không SQL / Web / wwwroot). Backup: `C:\InjectionMES\Backup\2026-12-04g_collector_toi_uu_db_20261204_103417\Collector`.
- **Lý do:** hoàn thiện tối ưu sâu `InjectionCollector` (`A1.4`, `A1.6`, `A1.7` – Nhóm 2).
- **Nội dung:** `src/InjectionCollector/Core/Db.cs`: thêm `IF NOT EXISTS` (seek theo `MachineId` + `Ts`/`StartTime`) cho `EnqueueShot`, `EnqueueStatus`, `EnqueueParamChange`, `EnqueueAlarmStart` để chống ghi trùng lô 200 dòng khi đứt mạng đúng khoảnh khắc `COMMIT`; tách `EnqueueLive` và `EnqueueParamCurrent` sang 2 từ điển gộp theo `MachineId` (`_latestLive`, `_latestParam`) giới hạn mỗi máy tối đa 1 bản mới nhất trong RAM (chống OOM tiến trình x86 khi SQL mất lâu); bỏ qua ghi `CollectorLog` vào SQL khi hàng đợi ≥ 5.000 lệnh (vẫn ghi file đĩa).
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi. Sau cài: 4 dịch vụ (`MSSQL$SQLEXPRESS01`, `InjectionCollector`, `MesWeb`, `Grafana`) đều `Running`, Web HTTP `200`, `DA_CAI.txt: có`. Không đổi giao diện → không cần sửa HDSD.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Collector` (dừng dịch vụ `InjectionCollector` trước).

---
## 2026-12-04 (f) – SQL & Grafana: view vw_DowntimePending24h đồng bộ panel Grafana 01 & thêm SelfTest Check sheet (gói `2026-12-04f_sql_view_ly_do_dung_grafana`)
- **Cài:** 04/12/2026 10:31 (chỉ SQL `71_ViewLyDoDungChuaNhap.sql` + provisioning `Grafana\dashboards\01-tong-quan-xuong.json`, không dừng dịch vụ Collector/Web).
- **Lý do:** hoàn thiện rà soát SQL/Grafana (`B2.3`, `B7`).
- **Nội dung:** `Database/71_ViewLyDoDungChuaNhap.sql` (thêm vào `THU_TU_CAI_DAT.txt`): tạo view `dbo.vw_DowntimePending24h` đọc ngưỡng `minMinutes`, `runSec`, `dtIncludeOffline` từ `dbo.WebSetting` và gộp lần dừng theo đúng `DtGroupSql`, cấp `GRANT SELECT` cho `mes_app` và `mes_grafana`; `Grafana/dashboards/01-tong-quan-xuong.json` đổi panel id=4 truy vấn `dbo.vw_DowntimePending24h`; `Database/99_SelfTest.sql` bổ sung ca test Check sheet (`vw_CsSlotFlat`/`vw_CsResultFlat`/`vw_CsActionFlat`) và `vw_DowntimePending24h`; cập nhật bảng trạng thái trong `TaiLieu/RA_SOAT_COLLECTOR_SQL_2026-12.md`.
- **Kiểm tra:** `71_ViewLyDoDungChuaNhap.sql` (UTF-8 1 BOM) + `99_SelfTest.sql` trên `MES_THU`: 100% đạt (`TẤT CẢ ĐỀU ĐÚNG`); kiểm JSON `01-tong-quan-xuong.json` hợp lệ. Sau cài production: `THÀNH CÔNG`, `DA_CAI.txt: có`. Không đổi thao tác Web → không cần sửa HDSD.
- **Quay lại:** `DROP VIEW dbo.vw_DowntimePending24h` và khôi phục `Grafana/dashboards/01-tong-quan-xuong.json` từ git.

---
## 2026-12-04 (e) – MesWeb & UI: helper parse int trả 400, tách ItemShots khỏi /api/overview & giao dịch Setup/KHSX (gói `2026-12-04e_web_parse_overview_tx`)
- **Cài:** 04/12/2026 10:28 (`Web\MesWeb.exe`, `Web\wwwroot\app.js` + khung PWA mã `0633bda1`; không SQL / Collector). Backup: `C:\InjectionMES\Backup\2026-12-04e_web_parse_overview_tx_20261204_102806\Web`.
- **Lý do:** hoàn thiện rà soát MesWeb & hiệu năng (`D2.7`, `B6.1`, `D3.5` còn lại).
- **Nội dung:** `WebServer.cs` thêm `Ctx.ParseInt`/`RInt`/`NeedInt`/`SInt` trả HTTP `400` thay `500` và thay toàn bộ `int.Parse` từ input ở `Api.cs`, `CheckSheet.cs`, `MoldShot.cs`, `Notify.cs`, `Qr.cs`, `ShotReport.cs`; `Api.cs` + `app.js` tách cột `ItemShots` khỏi `/api/overview` chung (37 máy/10s) và chỉ truy vấn riêng 1 máy khi gọi `?machine=` ở màn chi tiết máy; `Api.cs` (`Setup`) và `Plan.cs` (đồng bộ Excel KHSX) bọc `Sql.Tx` + `tx.AppLock`.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi; `node --check app.js` đạt; `ChayKiemTra.bat --trang=overview,lookup,catalog,checksheet,moldshot,progress` trên `MES_THU`: 6 trang × 3 cỡ – 0 lỗi. Sau cài: `THÀNH CÔNG`, `DA_CAI.txt: có`. Không đổi thao tác người dùng → không cần sửa HDSD.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-04 (d) – Web backend: stream file lớn, chống zip bomb Excel, trần 90s OCR & quyền CsAction (gói `2026-12-04d_web_stream_on_dinh`)
- **Cài:** 04/12/2026 09:50 (chỉ `Web\MesWeb.exe`, không SQL / Collector / wwwroot). Backup: `C:\InjectionMES\Backup\2026-12-04d_web_stream_on_dinh_20261204_095056\Web`.
- **Lý do:** hoàn thiện rà soát Web (`D2.3`, `D4.8`, `D4.9`, tối ưu LOH – Gói B3).
- **Nội dung:** `WebServer.cs` bổ sung `FileResult` stream trực tiếp từ đĩa ra `OutputStream` cho `FileInbox.cs` (tới 1 GB), `Backup.cs` (`.7z`), `ShotReport.cs` (UIL ~90 MB); `Xlsx.cs` giới hạn giải nén tối đa 250 MB / 5.000 entries chống zip bomb; `MoldTagOcr.cs` đặt trần 90s cho vòng lặp xoay vòng `key × model`; `WorkCalendar.cs` không cache snapshot thiếu ngày nghỉ khi lỗi DB; `Sql.cs` ghi log có giới hạn tần suất khi `AuditLog` lỗi; `CheckSheet.cs` kiểm tra `Role >= Supervisor` và `TryParse` ở `ActionUpdate`.
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi; `ChayKiemTra.bat --trang=overview,upload,backup,shotreport,checksheet,moldshot` trên `MES_THU`: 6 trang × 3 cỡ – 0 lỗi. Sau cài: 4 dịch vụ `Running`, Web HTTP `200`. Không đổi giao diện → không cần sửa HDSD.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-04 (c) – Web backend: chống phiên/Audit trùng khi khôi phục ghi nhớ & bọc giao dịch Reject/CheckSheet/PlanRun (gói `2026-12-04c_web_phien_giao_dich`)
- **Cài:** 04/12/2026 09:39 (chỉ `Web\MesWeb.exe`, không SQL / Collector / wwwroot). Backup: `C:\InjectionMES\Backup\2026-12-04c_web_phien_giao_dich_20261204_093924\Web`.
- **Lý do:** hoàn thiện rà soát Web (`D3.5`, `D4.4` – Gói B2).
- **Nội dung:** `src/MesWeb/Auth.cs`: khóa theo `TokenHash` và tái dùng phiên vừa khôi phục trong 5s ở `RememberTokens.Restore` (tránh 6–8 request song song sau restart tạo nhiều phiên RAM & ghi `AuditLog` trùng). Bọc `Sql.Tx` + `tx.AppLock` cho `Analysis.AddRejects` (kiểm tra tổng lỗi trong transaction, tự xóa ảnh nếu rollback), `CheckSheet.AdminSave`/`AddVersion`/`AdminCopy` (chống trùng `MAX(Ver)+1`) và `PlanRun.Save` (chống trùng dòng `MachineItemRun`).
- **Kiểm tra:** MSBuild `Release|x86` 0 lỗi; `ChayKiemTra.bat --trang=overview,rejects,checksheet,checksheetcfg,analysis` trên `MES_THU`: 5 trang × 3 cỡ – 0 lỗi. Sau cài: 4 dịch vụ `Running`, Web HTTP `200`. Không đổi giao diện → không cần sửa HDSD.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-04 (b) – SQL: khóa sp_getapplock trong usp_CalcOee/usp_CalcShotHour & tự nối > 30 ngày (gói `2026-12-04b_sql_applock_oee_tu_noi`)
- **Cài:** 04/12/2026 09:35 (chỉ SQL `70_ApplockOeeVaTuNoi.sql`, không dừng dịch vụ Collector/Web).
- **Lý do:** hoàn thiện rà soát SQL (`B4.2` + ghi nhận sau review `W1–W3` về việc `InjectionCollector` gọi `usp_CalcOee` không qua khóa `CalcOee` của `MesWeb`).
- **Nội dung:** `Database/70_ApplockOeeVaTuNoi.sql` (thêm vào `THU_TU_CAI_DAT.txt`): đặt `sp_getapplock ('CalcOee', Exclusive, Session, 30s)` tái nhập được trực tiếp trong `usp_CalcOee` và `usp_CalcShotHour` (bọc `TRY/CATCH` giải phóng khóa an toàn, bỏ `RETURN` sớm giữa `TRY`); sửa `usp_InheritStopReason` giữ dòng neo `IsAnchor = 1` tại/trước `@cutMax` để không đứt chuỗi khi máy dừng > 30 ngày. Bổ sung 2 ca test vào `Database/99_SelfTest.sql`.
- **Kiểm tra:** chạy `70_ApplockOeeVaTuNoi.sql` + `99_SelfTest.sql` trên `MES_THU`: 100% đạt (`TẤT CẢ ĐỀU ĐÚNG`). Sau cài production: `DA_CAI.txt` THÀNH CÔNG. Không đổi giao diện → không cần sửa HDSD.
- **Quay lại:** chạy lại `Database/67_DonDuLieuVaTuNoi.sql` và `Database/69_HieuNangTinhOee.sql`.

---
## 2026-12-04 (a) – Giao diện & PWA: sw.js timeout 4s, Check sheet offline toàn app, PageContext chống chồng request (gói `2026-12-04a_pwa_pagecontext`)
- **Cài:** 04/12/2026 09:31 (chỉ `Web\wwwroot\*`, không SQL / Collector / `MesWeb.exe`; mã phiên bản `6e68e52c`). Backup: `C:\InjectionMES\Backup\2026-12-04a_pwa_pagecontext_20261204_093104\Web`.
- **Lý do:** rà soát giao diện & PWA 03/12 (`TaiLieu/RA_SOAT_COLLECTOR_SQL_2026-12.md` PHẦN E, gói U1–U2).
- **Nội dung:** `sw.js`: chỉ cache `SHELL`, timeout mạng 4s chống treo trắng Wi-Fi yếu, fallback `/index.html` đúng `navigate`, chuẩn hóa URL thông báo; `DongGoi.ps1` thêm `-Shell` tự thay `__VER__` bằng SHA-256 ngắn của `app.js`+`app.css`; `app.js`: thêm `PageContext` + `pollLoop` (hủy request khi rời trang/đổi lọc, không gọi chồng, nghỉ khi ẩn màn hình), `closeFloating()` đóng overlay/camera khi chuyển hash, `stopShellTimers()` dọn đủ timer + `BADGE` + `_csFlagsCache` khi đăng xuất/401, xóa `isStandalone()` trùng, đưa hàng đợi Check sheet offline lên `shell()` + lưu ảnh nháp vào IndexedDB.
- **Kiểm tra:** `node --check` `app.js` & `sw.js` đạt; `ChayKiemTra.bat` trên `MES_THU` (8099): **30 trang × 3 cỡ – 0 lỗi**. Không đổi thao tác người dùng → không cần sửa HDSD.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-03 (s) – Web backend: phân quyền, giao dịch khuôn / lý do dừng, tính lại OEE nền, GET chỉ đọc (gói `2026-12-03p_web_phan_quyen_giao_dich`)
- **Cài:** 03/12/2026 23:51 (chỉ `Web\MesWeb.exe`, không SQL / Collector / wwwroot). Backup: `C:\InjectionMES\Backup\2026-12-03p_web_phan_quyen_giao_dich_20261203_235132\Web`.
- **Lý do:** rà soát Web 03/12 (`TaiLieu/RA_SOAT_COLLECTOR_SQL_2026-12.md` PHẦN D, gói W1–W3).
- **Nội dung:** phân quyền đủ route (runitem, OCR bộ đếm, ảnh bộ đếm, ocr-config, overview/plan); `Access.RouteMap` có cú pháp `a|b` và cột `R` (chỉ GET), khớp tiền tố theo đoạn; `dataset` + `ocr-key` không map (MinRole Admin). `local_cmd` OCR chỉ đọc lệnh từ file máy chủ `Config\ocr_local_cmd.txt` cạnh MesWeb.exe nếu dùng (production đang dùng gemini). Lỗi 500 chỉ trả mã tra log. Web Push chỉ nhận dịch vụ push. Lắp/tháo khuôn + gán lý do dừng chạy trong giao dịch (`Sql.Tx` / `SqlTx` / `AppLock`), khóa `mold:machine:<id>` đổi thành `mold:<id>` (không còn 1 khuôn lắp 2 máy). Tính lại OEE: hàng đợi 1 luồng + `sp_getapplock 'CalcOee'` (Collector chưa dùng khóa này – ghi nhận). GET không chạy SP nặng. Giới hạn việc nặng đồng thời: OCR 2 / Excel make 1 / sao lưu-tính lại 1 (quá thì 429). Dừng dịch vụ dọn timer + tiến trình con. Thông báo giờ yên lặng gửi bản tin đầu đúng. (22 file `src/MesWeb/*.cs` + csproj, +570/−111 dòng.)
- **Kiểm tra:** MES_THU: 403 đúng, 2 request lắp khuôn song song chỉ 1 thành công, GET 20–280 ms, lỗi SQL chỉ hiện mã. Sau cài: MesWeb + InjectionCollector Running, GET trang chủ 200, /api/shothour và /api/downtime/unassigned 401 khi chưa đăng nhập (đúng). CHƯA chạy thật: FirstSend, push song song, 429, StopJobs/KillTree.
- **Quay lại:** chép Backup trên vào `C:\InjectionMES\Web` (dừng dịch vụ MesWeb trước).

---
## 2026-12-03 (r) – SQL: tăng tốc usp_CalcOee + SelfTest mở rộng (gói `2026-12-03o_sql_hieu_nang_oee`)
**Lý do**: usp_CalcOee chậm (OUTER APPLY từng shot).
**Nội dung**: `Database/69_HieuNangTinhOee.sql`: bảng tạm khoảng khuôn thay OUTER APPLY từng shot (~2,4 lần), OPTION (RECOMPILE) câu đọc Shot/StatusEvent; kết quả giống hệt 68 (so EXCEPT 14 ngày = 0 dòng). `99_SelfTest.sql` thêm: ShotHour = OeeShift, chặn tính lại ngày đã dọn, thay/tháo khuôn giữa ca, vw_MoldShotStatus tháo shot, fn_PlanShiftProgress khuôn chung / MachineItemRun / PoOnly.
**Cách cập nhật**: gói SQL, cài 03/12/2026 23:47 (CapNhat nogit).
**Kiểm tra**: MES_THU chạy 69 + 99_SelfTest = "TẤT CẢ ĐỀU ĐÚNG". Sau cài: modify_date usp_CalcOee 23:47:55.167, usp_CalcShotHour 23:47:55.177; chạy hôm nay usp_CalcOee 0,61 s, usp_CalcShotHour 0,93 s; dịch vụ InjectionCollector + MesWeb Running.
**Quay lại**: chạy lại `Database/68_OeeThieuKhuonTangCa.sql` (bản procedure cũ); Backup gói: `C:\InjectionMES\Backup\2026-12-03o_sql_hieu_nang_oee_20261203_234755\`.

---
## 2026-12-03 (q) – Collector: nạp lại cấu hình, Modbus/EM63/FANUC, Sumitomo (gói `2026-12-03n_collector_sumitomo_modbus`)
**Lý do**: rà soát Collector 03/12 (`TaiLieu/RA_SOAT_COLLECTOR_SQL_2026-12.md` A2.3, A2.6, A3.1–A3.3, A3.6, A4.1–A4.8).
**Nội dung** (`src/InjectionCollector`): TakeOver chép _emgShots/_emgSinceShot/_doorSince/_paramsJson/_alarmText/_setLast/_activeAlarms; Sync Join ngoài lock + không thêm runner khi đang dừng; FocasDriver báo "ALARM" khi EMERGENCY + alm≠0 không đọc được nội dung; _emgSinceShot hạn max(600 s, 10×chu kỳ); Modbus: máy mới tính ExtraShots, bộ đếm về 0 không Warn, đóng TcpClient khi lỗi connect, kiểm MBAP (TID/Protocol/FC/độ dài; Unit ID lệch chỉ Warn), SeedCounter 16-bit; Em63: StopCheck, STOPREP ≤ 3 s, retry File.Move, SlowRefreshed khi COLLECT.DAT đổi; Sumitomo: KeepAlive 30/5 s, Station quản lý 8504/8505, 8504 timeout 60 s, SumitomoServer.Stop()/_shutdown không ACK khi dừng, Reading.MorePending đọc shot dồn 50 ms, giờ máy (offset 0x1A) chỉ cho shot dồn hợp lệ không lùi, _pollMs cập nhật khi Configure; drainExtra giữ nguyên.
**Cách cập nhật**: gói Collector, cài 03/12/2026 23:43 (dừng/khởi động lại dịch vụ InjectionCollector).
**Kiểm tra**: build Release|x86 0 lỗi; review `mes-reviewer` (không lỗi chặn). CHƯA thử trên máy Sumitomo/Moxa thật trước khi cài → theo dõi log 1–2 ngày (mục "CẦN KIỂM" của review). Sau cài: dịch vụ Running; MachineLive 37 máy, máy không lỗi 28 trước → 28 sau.
**Quay lại**: chép `C:\InjectionMES\Backup\2026-12-03n_collector_sumitomo_modbus_20261203_234336\Collector` vào `C:\InjectionMES\Collector` (dừng dịch vụ InjectionCollector trước).

---
## 2026-12-03 (p) – Grafana lệch múi giờ 7 h (06 Truyền thông, 04 Check sheet, cột giờ bảng 02/03) + công cụ kiểm thử (không gói)
**Lý do**: rà soát 03/12 (`TaiLieu/RA_SOAT_COLLECTOR_SQL_2026-12.md` B2.1, B2.2, E5): 06/04 dùng thẳng `$__timeFilter` trên cột giờ VN → mất 7 giờ dữ liệu mới nhất; cột giờ trong bảng hiển thị lệch +7 h.
**Nội dung**: `CongCu/TaoDashboardTruyenThong.ps1`, `TaoDashboardCheckSheet.ps1` (thêm `-Out`): lọc `fn_ToLocal($__timeFrom/To())`, trục `fn_ToUtc(..) AS time` → sinh lại `06-truyen-thong.json`, `04-check-sheet.json`. Sửa tay `03-chi-tiet-may.json` (cột Bắt đầu/Kết thúc/Thời gian qua `fn_ToUtc`), `02-oee.json` (cột Ngày dạng chuỗi). Công cụ: KiemTra.mjs cổng CDP động; KiemTraGiaoDien.js bắt `unhandledrejection`, chờ theo fetch; ChuTrinh.ps1 tìm MSBuild qua vswhere, `node --check sw.js`, chạy 99_SelfTest trên MES_THU khi `-Sql`; MayChuThu.ps1 cảnh báo exe cũ hơn mã nguồn.
**Cách cập nhật**: Grafana provisioning tự nạp sau 60 s (đã lên 03/12 tối). Công cụ dùng trực tiếp.
**Kiểm tra**: Grafana thử 3099: 06 "Last 6 hours" trước = dữ liệu cũ hơn 7 h, sau = điểm cuối đúng giờ hiện tại; 04 truy vấn chạy, chưa có mục NG để so. KiemTra.mjs 2 tiến trình song song 0 lỗi; ChuTrinh `-Sql` SelfTest MES_THU đạt.
**Quay lại**: `git checkout <commit trước> -- Grafana/dashboards/0[2346]*.json CongCu/TaoDashboard{TruyenThong,CheckSheet}.ps1 CongCu/ChuTrinh.ps1 CongCu/KiemTraGiaoDien.js CongCu/MayChuThu/KiemTra.mjs CongCu/MayChuThu/MayChuThu.ps1`.

---
## 2026-12-03 (o) – SQL: dọn dữ liệu an toàn + OEE thiếu khuôn / tăng ca ngày nghỉ (gói `2026-12-03m_sql_don_du_lieu_oee`)
**Lý do**: rà soát SQL 03/12 (`TaiLieu/RA_SOAT_COLLECTOR_SQL_2026-12.md` B1, B3, B4, B5); anh Sơn quyết B3.1 = P tính trên shot có khuôn, B3.2 = ngày nghỉ tăng ca chỉ tính giờ có chạy.
**Nội dung**:
- `67`: `usp_InheritStopReason` dùng `LEFT(UpdatedBy,41)+' (tự nối)'`; `usp_PurgeOldData` xóa Sample/StatusEvent/AlarmLog theo từng máy, CollectorLog chia lô, tỉa `Shot.Params` theo mốc `dbo.PurgeMark` (lát 7 ngày, ≤ 120 lát/máy/đêm; muốn tỉa lại toàn bộ thì `DELETE dbo.PurgeMark`), dọn DowntimeReasonLog theo keepEventDays, Notification chưa xử lý > 2 × keepNotifyDays (NotificationUser cascade); nén PAGE 6 bảng.
- `68`: `usp_CalcOee` / `usp_CalcShotHour` – StdRunSec quy đổi theo shot có khuôn (StdRunSec × Shots / MoldShots), P NULL chỉ khi không có shot nào có khuôn; ngày nghỉ IsActivePlan: PlannedSec = tổng giờ có chạy (khớp ShotHour); CalcOee lọc Enabled = 1 OR có dữ liệu.
- `THU_TU_CAI_DAT.txt`: thêm 44–48, 67, 68; 50 vào ghi chú chạy riêng. `99_SelfTest.sql`: thêm test tự nối 50 ký tự, purge + mốc, thiếu khuôn, CN tăng ca (test CN cũ đổi kỳ vọng 43200 → 7200).
**Cách cập nhật**: gói SQL, đã cài 03/12/2026 23:31 (anh Sơn duyệt). Backup: `C:\InjectionMES\Backup\2026-12-03m_sql_don_du_lieu_oee_20261203_233118`.
**Kiểm tra**: MES_THU: 67, 68 chạy 2 lần PASS, 99_SelfTest TẤT CẢ ĐỀU ĐÚNG. MES thật: 4 SP có modify_date mới, dbo.PurgeMark có, 6 bảng nén PAGE; tính lại 14 ngày: CalcOee 6,1 s, CalcShotHour 5,3 s; ca OeeShift có Performance NULL nhưng Shots > 0: 20 → 14; MesWeb, InjectionCollector Running, log Collector 2 phút không lỗi SQL.
**Quay lại**: chạy lại bản SP trong 63/64/52 + `DROP TABLE dbo.PurgeMark`.

---
## 2026-12-03 (n) – Collector: an toàn ghi DB (gói `2026-12-03l_ghi_db_an_toan`)
**Lý do**: rà soát Collector 03/12 (`TaiLieu/RA_SOAT_COLLECTOR_SQL_2026-12.md`, mục A1/A2).
**Nội dung**: `Core/Db.cs` – `IsDataError`: ngoại lệ không phải SQL và không phải lỗi kết nối khi kết nối còn sống = lỗi dữ liệu, bỏ đúng lệnh đó (trước: thử lại 5 s mãi mãi); thêm 8623, 8628 vào lỗi tạm; `Num`/`NumF`: NaN/±Infinity → NULL; `EnqueueLive` `important:false`; `WriterLoop` khi dừng mà SQL lỗi thử lại 1 s tới 20 s rồi mới bỏ (log số lệnh bỏ). `CollectorHost.Stop`: dừng cả máy trong `_stopping`, Join tổng hạn 20 s, `StopWriter` 25 s. `Program.OnStop`: `RequestAdditionalTime(60000)`. `MachineRunner`: không `EnqueueAlarmEnd` khi nạp lại cấu hình (`_handedOver`); `CommFlush` khi thoát; `TrackSetpoints` bỏ Infinity. `csproj`: bỏ dòng Compile `SysSettings.cs` trùng.
**Cách cập nhật**: gói Collector (CAP_NHAT nogit), đã cài 03/12/2026 23:20 (anh Sơn duyệt). Backup: `C:\InjectionMES\Backup\2026-12-03l_ghi_db_an_toan_20261203_231959\Collector`.
**Kiểm tra**: MSBuild Release|x86 0 lỗi; dịch vụ InjectionCollector Running sau cài; log sau khởi động không có lỗi mới (chỉ cảnh báo mất kết nối máy sẵn có: Moxa 7 máy, A-24...); `MachineLive` 37/37 máy cập nhật trong 2 phút. CHƯA thử tình huống dừng dịch vụ khi SQL đang lỗi; theo dõi log "Bỏ 1 lệnh ghi lỗi".
**Quay lại**: cài lại `Backup\` của gói / `git checkout <commit trước> -- 5 file src/InjectionCollector` + build.

## 2026-12-03 (m) – Collector: driver ModbusIO đọc Moxa ioLogik E2214 cho 7 máy A-15…A-18, B-12…B-14 (gói `2026-12-03k_moxa_e2214`)
**Lý do**: 7 máy đúc cũ lắp module Moxa ioLogik E2214 (6 DI + 6 relay, Modbus TCP 502, mỗi máy 1 module, IP = IP máy trong MES) để đếm shot, biết Chạy / Dừng / Lỗi; mẫu Focas cũ của 7 máy kết nối lỗi, 0 shot.
**Nội dung**: `Drivers/ModbusIoDriver.cs` – `ModbusTcpClient.WriteCoil` (FC05); khóa ConfigJson mới (mặc định giữ hành vi cũ): `CounterChannel` (bộ đếm FC04 tại 2n/2n+1), `AutoActiveLow`, `RunInput` (lưu thông số bơm chạy), `AlarmHoldSec` / `AutoHoldSec` (giữ tín hiệu khi đèn tháp nhấp nháy), `CheckMoxaSetup` (khi kết nối đọc holding 0x0024+n / 0x004E+n, chưa Counter / chưa Start → WARN log; lỗi mạng → ngắt kết nối sạch); `SetOutput(ch,on)` để dành điều khiển relay (chưa gọi). Sơ đồ đấu chuẩn DI0 = xung kết thúc chu kỳ (Counter) · DI1 = Tự động · DI2 = Lỗi · DI3 = bơm chạy. `TaiLieu/README.md` mục 4.3: sơ đồ đấu, bảng địa chỉ Modbus, ConfigJson mẫu, các bước cài module (IP mặc định 192.168.127.254, DI0 Counter, Filter 100, Save on power failure, Start).
**Cách cập nhật**: gói Collector (CAP_NHAT nogit), đã cài 03/12/2026 14:36 (anh Sơn duyệt). Backup: `C:\InjectionMES\Backup\2026-12-03k_moxa_e2214_20261203_143652\Collector`. Sau đó tạo mẫu `MOXA-E2214` (Protocol ModbusIO) và gán 7 máy.
**Kiểm tra**: MSBuild Release|x86 0 lỗi; chạy driver thật với bộ giả lập E2214 (Python): bộ đếm > 65535 đúng thứ tự word, đèn nhấp nháy giữ ổn định, relay FC05 bật/tắt, exception Modbus không lệch gói, cảnh báo khi kênh chưa Counter. CHƯA thử với module thật (module chưa cài, đang IP xuất xưởng) – địa chỉ theo manual E2200 bản 2012, cần đối chiếu khi module đầu tiên lên mạng.
**Quay lại**: cài lại `Backup\` của gói / `git checkout <commit trước> -- src/InjectionCollector/Drivers/ModbusIoDriver.cs` + build; đổi 7 máy về mẫu cũ (NIIGATA-TEST / HAITIAN-TEST).

---
## 2026-12-03 (l) – Grafana "5. Andon TV" gọn cho TV xưởng: 2 ô trên nền tối chữ màu theo nhịp, LỖI = 0 nền tối, bảng mã hàng xếp mã có KH ca trước, cột `Bao lâu` (sửa `CongCu/TaoDashboardAndon.ps1`, không gói)
**Lý do**: góp ý màn hình Andon từ xa: ô PO tuần nền đỏ chiếm 1/4 màn hình lấn ô LỖI; bảng tiến độ đầu toàn mã chưa gán máy 0 %; cột phút thô khó đọc.
**Nội dung**: canvas trên (h 7→6): nền `#1f2937`, số % và viền 6 px màu theo nhịp (đỏ < 75 / cam 75–90 / xanh ≥ 90, xám = chưa đủ dữ liệu), chữ cỡ 34/88/40 tách dòng. Ô `LỖI` = 0 nền `#2C3235`, ≥ 1 đỏ (giống ô Alarm sơ đồ xưởng). Bảng "Tiến độ theo mã hàng": mã có KH ca lên trước, xếp theo nhịp ca thấp nhất; mã chỉ có PO tuần dồn cuối. Bảng "Máy cần chú ý": `TOP 11`, cột `Bao lâu` (24' / 5h05 / 6 ngày) thay `Phút`. Hai bảng y=10, h=17.
**Cách cập nhật**: chạy `CongCu\TaoDashboardAndon.ps1` → ghi `Grafana\dashboards\05-andon-tv.json`, Grafana tự nạp sau 60 s. Kiosk: `http://<IP>:3000/d/mes-andon?orgId=1&kiosk` + F11.
**Kiểm tra**: xem trước Grafana thử 3099 với số liệu thật 1920×1080 (anh Sơn duyệt ảnh 2 vòng); 9 panel, uid `mes-andon`; truy vấn bảng < 110 ms. Chưa thấy dạng `N ngày` trên số liệu thật (lúc thử không có máy mất kết nối trong 11 dòng đầu).
**Quay lại**: `git checkout <commit trước> -- Grafana/dashboards/05-andon-tv.json CongCu/TaoDashboardAndon.ps1`.

## 2026-12-03 (k) – Grafana "0. Sơ đồ xưởng" gọn cho TV xưởng: thẻ máy 4 dòng, đỏ chỉ cho Alarm, bảng chú ý xếp lại, ô giờ + ca (sửa `CongCu/TaoDashboardSoDo.ps1`, không gói)
**Lý do**: góp ý TV xưởng nhìn từ 5 m: thẻ máy quá nhiều chữ, màu đỏ/cam của tiến độ làm loãng ô Alarm, bảng chú ý bị máy mất kết nối nhiều ngày chiếm hết.
**Nội dung**: thẻ máy chỉ còn mã máy (22) · trạng thái + thời gian (16) · mã khuôn (14) · hộp `Ca %` (18) – bỏ tên SP, SL/KH ca, PO %, SL/PO, P %; hộp `Ca %` nền tối, chữ sáng theo tiến độ (cam sáng < 75 / vàng chanh 75–90 / xanh lá sáng ≥ 90, xám = chưa KH). Ô Tiến độ ca / PO tuần / OEE ca nền tối chữ màu. Ô KPI `Alarm` = 0 nền tối, ≥ 1 mới đỏ. Bảng "Máy cần chú ý" (id 10): Alarm → Dừng lâu nhất → Mất kết nối, cột `Bao lâu` (45' / 2h10 / 6 ngày) thay `Từ lúc`, cao h=16. Panel mới id 17: thứ + ngày + giờ + ca (`dbo.Shift`). Thanh "LỐI ĐI KHU B" w=18.
**Cách cập nhật**: chạy `CongCu\TaoDashboardSoDo.ps1` → ghi `Grafana\dashboards\00-so-do-xuong.json`, Grafana tự nạp sau 60 s (TV không cần F5). Kiosk: `http://<IP>:3000/d/mes-floor?orgId=1&kiosk` + F11.
**Kiểm tra**: xem trước Grafana thử 3099 với số liệu thật 1920×1080; script chạy lại 2 lần không trùng panel (15 panel, uid `mes-floor`); truy vấn panel < 120 ms.
**Quay lại**: `git checkout <commit trước> -- Grafana/dashboards/00-so-do-xuong.json CongCu/TaoDashboardSoDo.ps1`.

## 2026-12-03 (j) – Báo cáo shot Samkwang lưu bản cũ vào thư mục BanCu trước mỗi lần ghi đè file tháng (gói `2026-12-03j_samkwang_luu_ban_cu`)
**Nội dung**: `ShotReport.cs` `Generate` – nhánh Monthly: bản cũ chép sang `yyyy-MM\BanCu\KB shot Samkwang MM.yyyy (dd.MM.yyyy luc HHmm).xlsx` (dd.MM.yyyy = ngày trong `ngay.txt` của file cũ, HHmm = giờ ghi file cũ), xóa `.bak` cũ; `Clean` xóa file trong BanCu có LastWriteTime cũ hơn `shotReportKeepDays` (mặc định 90 ngày), không xóa file tháng chính. Danh sách API chỉ hiện file tháng.
**Kiểm tra**: MSBuild Release|x86; tạo báo cáo 2 lần trên MES_THU → bản cũ vào `2026-12\BanCu`, `.bak` bị xóa; KiemTra trang shotreport 3 cỡ 0 lỗi. Chưa kiểm thật phần tự xóa (chưa có bản đủ cũ).
**ĐÃ CÀI 03/12 11:48** (chỉ MesWeb.exe, anh Sơn duyệt) – sao lưu `C:\InjectionMES\Backup\2026-12-03j_samkwang_luu_ban_cu_20261203_114823`.

## 2026-12-03 (i) – Chặn "Bộ đếm về 0" khi số không giảm; dòng về 0 chờ Quản trị xác nhận (gói `2026-12-03i_chan_ve0_admin_xacnhan`)
**Sự cố**: sáng 03/12 hai lần đọc (J41011 08:11 = 61.601; J46657 08:08 = 16.536) bị tích nhầm "về 0" dù số tăng → báo cáo Samkwang 03/12 cộng nối 59.681 + 61.601 = 121.282. Đã sửa dữ liệu (IsReset = 0, Id 247 / 250, ghi chú Note) theo anh Sơn duyệt.
**Nội dung**:
- `MoldShot.cs` `Evaluate`: reset mà số ≥ lần đọc trước → 400; reset → Status Pending, Reason "Bộ đếm về 0"; AddReading không tự hạ Pending→OK khi reset; PlanChange bỏ cờ reset ở các nhánh không có số. `Confirm`: dòng IsReset chỉ Quản trị (403 nếu không).
- `ShotReport.cs`: LoadTracks bỏ lần đọc về 0 chưa Confirmed và mọi lần đọc sau nó (giữ số cũ) + lưu ý "Bộ đếm về 0 lúc … chờ Quản trị xác nhận – giữ số cũ" (Samkwang/Seowon/UIL); Track.Cum chỉ reset khi số nhỏ hơn số thô lần trước.
- `app.js`: kiểm trước khi gửi (đọc kiểm tra, sửa/nhập tay, thay khuôn tháo/lắp) bằng resetErrMsg; nút Xác nhận dòng về 0 chỉ Quản trị, người khác thấy "chờ Quản trị"; tiêu đề hộp "Quản trị xác nhận bộ đếm về 0"; toast "Đã ghi bộ đếm về 0, chờ Quản trị xác nhận."; `huongdan.html` cập nhật.
**Kiểm tra**: MSBuild OK, node --check OK; MES_THU: API chặn / Pending / Quản trị xác nhận / báo cáo; ChayKiemTra moldshot,shotreport 0 lỗi (2 trang × 3 cỡ). Chưa thử: Trưởng ca bị 403 (MES_THU chỉ có tài khoản Quản trị). Không SQL, không Collector.
**ĐÃ CÀI 03/12 11:37** – Sao lưu: `C:\InjectionMES\Backup\2026-12-03i_chan_ve0_admin_xacnhan_20261203_113709`.
**Quay lại**: chép `Backup\...\Web` vào `C:\InjectionMES\Web` (dừng MesWeb trước).

## 2026-12-03 (i) – Grafana "5. Andon TV": bố cục FullHD tiến độ ca + PO tuần (không gói, Grafana tự nạp)
**Lý do**: anh Sơn cần TV Andon 1920×1080 thể hiện tiến độ sản xuất theo KH ca và PO tuần.
**Nội dung** (`CongCu/TaoDashboardAndon.ps1` → `Grafana/dashboards/05-andon-tv.json`, uid `mes-andon` giữ nguyên, tổng h = 27 không cuộn):
- Tầng 1 (h=7): canvas 2 khối lớn **TIẾN ĐỘ CA** (Σ SL ca / Σ KH ca) và **PO TUẦN** (Σ min(SL tuần, PO) / Σ PO), nền màu theo nhịp so với thời gian đã trôi (xanh ≥ 90 %, vàng 75–90 %, đỏ < 75 %, xám = không có số / PlanNowSnap cũ > 10 phút) – cùng SQL với ô trên trang 0.
- Tầng 2 (h=4): 6 ô Đang chạy · Dừng · Lỗi · Mất kết nối · OEE ca · Khuôn quá hạn PM. Bỏ ô Shot ca.
- Tầng 3 (h=16): bảng **TIẾN ĐỘ THEO MÃ HÀNG** (mã có KH ca hoặc PO tuần: Mã hàng, Máy đang lắp khuôn, Ca SL/KH, % ca, Tuần SL/PO, % tuần; ô % tô màu theo nhịp, mã chậm nhất lên đầu) + bảng **MÁY CẦN CHÚ Ý** (giữ như cũ).
**Kiểm tra**: JSON hợp lệ, targets là mảng; truy vấn bảng mã hàng trên MES 46 ms; xem trước Grafana thử 3099 số liệu thật, anh Sơn duyệt ảnh. **ĐÃ GHI 03/12 11:30** – Grafana tự nạp ≤ 60 s, TV không cần F5.
**Quay lại**: `git show HEAD~1:Grafana/dashboards/05-andon-tv.json > Grafana/dashboards/05-andon-tv.json` (bản trước, commit trước lần này).

## 2026-12-03 (h) – Báo cáo shot Samkwang lưu 1 file / tháng (gói `2026-12-03h_samkwang_file_thang`)
**Lý do**: file cũ tích lũy 130+ sheet ~30 MB; nay mỗi tháng 1 file < 1 MB.
**Nội dung**:
- Samkwang lưu `<ShotReportDir>\Samkwang\yyyy-MM\KB shot Samkwang MM.yyyy.xlsx` + `ngay.txt` (ngày lớn nhất đã tạo); mỗi lần tạo ngày D thêm/thay sheet `SHOT MM (DD)` trong file tháng, ghi an toàn qua .tmp, bản cũ → .bak.
- File tháng chỉ giữ sheet SHOT của tháng (`XlsxPkg.RemoveSheets` mới trong `Xlsx.cs`: xóa sheet + rels + content types + drawing/media/printerSettings không còn tham chiếu, đánh lại localSheetId definedNames, activeTab). Ngày 1 lấy Shot hôm qua từ sheet cuối file tháng trước.
- File gốc: ưu tiên file tháng của D; Goc nạp lên mới hơn vẫn thắng. Tạo lại ngày cũ → lưu ý "Đã có sheet các ngày sau – các sheet đó không tự tính lại".
- Tự tạo: bỏ qua khi file tháng đã tạo sau giờ chốt và ngay.txt ≥ hôm nay. Dọn: giữ thư mục tháng lâu dài; thư mục ngày cũ vẫn xóa theo shotReportKeepDays. Seowon / UIL không đổi.
- File: `src/MesWeb/ShotReport.cs`, `src/MesWeb/Xlsx.cs`, `src/MesWeb/wwwroot/huongdan.html`. Không SQL, không Collector.
**Kiểm tra**: MSBuild Release|x86; KiemTra trang shotreport 3 cỡ 0 lỗi; 29,6 MB (130 sheet) → 0,54 MB (3 sheet), 16 ảnh bộ đếm đúng, Excel mở không sửa file. **ĐÃ CÀI 03/12 11:14** (Web + Hdsd, anh Sơn duyệt) – sao lưu `C:\InjectionMES\Backup\2026-12-03h_samkwang_file_thang_20261203_111434`.
**Lưu ý**: lần tự tạo đầu tiên trên bản thật: 04/12 sau 08:05, gốc = file 2026-12-03 → file tháng 12 gồm sheet 01–04/12.
**Quay lại**: chép `Backup\2026-12-03h_samkwang_file_thang_20261203_111434\Web` vào `Web` (dừng MesWeb trước).

## 2026-12-03 (f, g) – Grafana "0. Sơ đồ xưởng": thẻ máy hiện khuôn, item, tiến độ ca + PO tuần; ô Tiến độ ca / PO tuần (gói `2026-12-03f_sodo_kehoach_po`, `2026-12-03g_sodo_po_dumaHang`)
**Lý do**: anh Sơn cần thấy trên TV xưởng từng máy đang chạy khuôn / item nào, tiến độ kế hoạch ca và PO tuần; bỏ ô Shot ca / Shot 60'.
**Nội dung**:
- Trang 0 (uid `mes-floor`) nay **sinh bằng script** `CongCu/TaoDashboardSoDo.ps1` (tham số `-In`, `-Out`; không sửa JSON tay, chỉnh tay trên UI Grafana sẽ mất khi chạy lại). 6 khu thẻ máy đổi từ `stat` sang `canvas`, giữ vị trí / kích thước, bỏ chữ "KHU A/B" trên đầu khu.
- Mỗi thẻ: mã máy · trạng thái · Model #số khuôn · item (cắt 13 ký tự) · chip `Ca x%` + SL/KH ca của mã hàng · chip `PO x%` + SL tuần/PO tuần · P %. Màu chip theo tiến độ so với thời gian đã trôi (xanh ≥ 90 %, vàng 75–90 %, đỏ < 75 %, xám = không KH/PO). Bỏ Shot/h.
- Thanh trên: ô "Shot ca / Shot 60'" thay bằng 2 ô canvas **Tiến độ ca** (Σ SL ca / Σ KH ca) và **PO tuần** (Σ min(SL tuần, PO) / Σ PO), nền màu theo tiến độ thời gian.
- SQL `66_PlanNowSnap.sql`: bảng `dbo.PlanNowSnap` (1 dòng / mã: KH ca, SL ca, SL tuần, PO tuần, ShiftFrac, WeekFrac); GRANT `mes_app` (ghi) / `mes_grafana` (đọc). MesWeb `PlanSnap.cs` (job 60 s, `Program.cs`) tính bằng `PlanWeek.Days` (giống trang KHSX, kể cả mã chỉ có PO tự chia KH) rồi ghi đè trong 1 transaction; Grafana chỉ đọc dòng cập nhật ≤ 10 phút.
- Gói g: vẫn ghi mã có PO tuần dù ca này không có KH / chưa sản xuất (`PlanWeek.Days` bỏ các dòng đó → trước thiếu 11 mã, thẻ hiện `PO —`).
- Công cụ mới `CongCu/Grafana/ThuGrafana.ps1 -Dir <thư mục JSON>` – Grafana thử cổng 3099 (Windows auth, không mật khẩu, không đụng dịch vụ Grafana); `-Lenh dung` để tắt. Tài liệu `.claude/skills/sua-giao-dien/references/GRAFANA.md`.
**Cách cập nhật**: `DongGoi.ps1 -Web -Sql 66_PlanNowSnap.sql -Cai` (gói f), `-Web -Cai` (gói g); JSON trang 0 ghi bằng `TaoDashboardSoDo.ps1` (Grafana tự nạp ≤ 60 s, version 9 → 10).
**Kiểm tra**: MSBuild Release|x86; SQL 66 chạy 2 lần trên MES_THU; mỗi truy vấn panel < 5 ms; Grafana thử 1920×1080 + Grafana thật 1920×1080 (ảnh gửi anh Sơn); `PlanNowSnap` 29 mã, Σ PO 1.632.973 khớp `PlanWeekPo`; `mes_grafana` đọc được. **ĐÃ CÀI 03/12 11:01 + 11:03** (anh Sơn duyệt) – sao lưu `Backup\2026-12-03f_sodo_kehoach_po_20261203_110118`, `Backup\2026-12-03g_sodo_po_dumaHang_20261203_110351`; bản JSON trang 0 cũ: `git show 50d710a:Grafana/dashboards/00-so-do-xuong.json`.
**Quay lại**: chép bản JSON cũ vào `Grafana\dashboards\00-so-do-xuong.json`; cài lại MesWeb từ thư mục sao lưu gói f (bảng `PlanNowSnap` để nguyên vô hại).

## 2026-12-03 (e) – Shot khuôn: tab Lịch sử PM (gói `2026-12-03e_lichsu_pm_khuon`)
**Lý do**: anh Sơn cần xem lịch sử PM khuôn riêng, cạnh Lịch sử nhập shot.
**Nội dung**:
- Tab mới "🔧 Lịch sử PM" trên trang Shot khuôn (`#moldshot?tab=pm`) sau tab Lịch sử nhập; API `GET /api/moldshot/pmlog?days=` và `/api/moldshot/pmlogxlsx?days=` (`MoldShot.cs` PmLog/PmLogXlsx, quyền Viewer).
- Cột: Ngày PM, Khuôn, Máy, Số bộ đếm, Shot giữa 2 lần PM (cùng logic ShotsSinceMaint của `vw_MoldShotStatus`; lần PM đầu tính từ lần đầu có dữ liệu), % chu kỳ (đỏ ≥ 100%, vàng ≥ 90%), Người ghi, Ghi chú, Ảnh.
- Lọc 30 ngày / 3 tháng / 1 năm / 1500 ngày (mặc định 1 năm), ô tìm, xuất Excel kèm ảnh bộ đếm. HDSD `huongdan.html` thêm 1 câu. Không đổi schema DB.
- File: `src/MesWeb/MoldShot.cs`, `src/MesWeb/wwwroot/app.js`, `src/MesWeb/wwwroot/huongdan.html`.
**Cách cập nhật**: CAP_NHAT nogit (gói Web/Js/Hdsd). **Kiểm tra**: MSBuild Release|x86, node --check, kịch bản `LichSu_PM.mjs` + KiemTra trang moldshot 3 cỡ màn hình 0 lỗi, API pmlog/pmlogxlsx trên MES_THU. **ĐÃ CÀI 03/12 09:32** (Web, anh Sơn duyệt) – sao lưu `C:\InjectionMES\Backup\2026-12-03e_lichsu_pm_khuon_20261203_093202`.
**Quay lại**: cài lại gói 2026-12-03d.

## 2026-12-03 (d) – Shot khuôn: huy hiệu số trên chip lọc; Xuất Excel Lịch sử nhập (gói `2026-12-03d_shotkhuon_chip_xuatexcel`)
**Lý do**: chip lọc tab Danh sách hiện số khuôn khớp; xuất Excel lịch sử nhập shot đủ cột + ảnh.
**Nội dung**:
- Tab Danh sách: mỗi chip (Quá hạn PM, Sắp đến hạn, Chờ nhập số, Chờ xác nhận, Đang lắp, Chưa có QR) có huy hiệu đỏ số khuôn khớp (ẩn khi 0).
- Tab Lịch sử nhập: nút "Xuất Excel" tải .xlsx một sheet (`GET /api/moldshot/logxlsx`, `XlsxWriter.cs` mới) 26 cột (người nhập, giờ nhập hệ thống, người xác nhận…) + ảnh đã cắt nhúng trong ô (trần 80 MB ảnh, TOP 3000 dòng).
- File: `src/MesWeb/wwwroot/app.js`, `src/MesWeb/MoldShot.cs`, `src/MesWeb/XlsxWriter.cs`, `src/MesWeb/MesWeb.csproj`.
**Kiểm tra**: MES_THU build, node --check, trang moldshot 3 cỡ 0 lỗi; API xlsx hợp lệ (chưa mở bằng Excel thật). **ĐÃ CÀI 03/12 08:56** (Web, anh Sơn duyệt) – sao lưu `C:\InjectionMES\Backup\2026-12-03d_shotkhuon_chip_xuatexcel_20261203_085645`.
**Còn lại**: mở thử file xlsx bằng Excel thật.

## 2026-12-03 (c) – Sắp over shot ở Tổng quan (không bắt chụp); ca đêm chỉ bắt chụp lại khi chạy >= 100 shot; nút Lịch sử nhập shot (gói `2026-12-03c_overshot_cadem`)
**Lý do**: Sắp over shot hiện ô riêng trên Tổng quan (không bắt chụp, vẫn đẩy điện thoại); ca đêm chỉ bắt chụp lại khi máy chạy >= `moldNightMinShots` (100) shot từ lần chụp có ảnh gần nhất; nút Lịch sử nhập shot trên thẻ máy.
**Nội dung**:
- Shot khuôn – "Sắp over shot": khuôn đạt >= ngưỡng % MOLD_DAY (90%) của `moldReadLimitShots` (4.000) kể từ lần chụp gần nhất KHÔNG còn bị bắt chụp bộ đếm (không vào needread / ô Chưa chụp shot / badge Shot khuôn / cờ thẻ máy); hiện ô "Sắp over shot" trên Tổng quan (API mới `GET /api/moldcounter/overshot`); thông báo MOLD_DAY vẫn đẩy, đổi chữ "Khuôn {khuon} sắp over shot".
- Ca đêm theo số shot: `NightMissingMolds` tính shot từ lần đọc có ảnh gần nhất (hoặc Khuôn tháo shot / Shot hỏng; chưa có -> giờ lắp) đến min(giờ chốt, hiện tại); chỉ yêu cầu / tạo dòng Thiếu số khi >= `moldNightMinShots` (Cài đặt hệ thống mới, mặc định 100). Máy chưa có tín hiệu shot dùng ước tính StdCycleSec. Áp cho MOLD_NIGHT, MOLD_NIGHT_SOON, needread.
- `Notify.cs`: chữ mặc định cũ đã lưu trong WebSetting Notify của MOLD_DAY / MOLD_NIGHT / MOLD_NIGHT_SOON tự thay bằng chữ mới (chữ người dùng tự sửa vẫn giữ).
- Hoạt động máy: nút "Lịch sử nhập shot" (khi máy có khuôn, người có quyền sửa moldshot) -> `#moldshot?machine=<id>&hist=1` mở hộp thoại lịch sử đọc bộ đếm khuôn đang lắp.
- Collector cài lại vì `SysSettings.cs` thêm khóa `moldNightMinShots`.
- File: `src/MesWeb/MoldShot.cs`, `src/MesWeb/Notify.cs`, `src/InjectionCollector/Core/SysSettings.cs`, `src/MesWeb/wwwroot/app.js`, `src/MesWeb/wwwroot/huongdan.html`.
**Kiểm tra**: MES_THU build, node --check, trang overview/machine/moldshot/notify/syscfg 3 cỡ 0 lỗi. **ĐÃ CÀI 03/12 08:01** (Web + Collector + HDSD, anh Sơn duyệt) – sao lưu `C:\InjectionMES\Backup\2026-12-03c_overshot_cadem_20261203_080131`.
**Còn lại**: không.

## 2026-12-03 (b) – Cài Collector: giờ chốt ca đêm mặc định 05:00 (gói `2026-12-03b_collector_giochot_5h`)
**Lý do**: gói 2026-12-03a đã cài Web + SQL nhưng chưa cài Collector nên mặc định `moldNightDeadlineHour` 08 -> 05 (SysSettings.cs) chưa có hiệu lực.
**Nội dung**: chỉ `InjectionCollector.exe` build mới (không Web, không SQL).
**Kiểm tra**: build Release x86 đạt; dịch vụ InjectionCollector + MesWeb Running; có shot mới sau khởi động. **ĐÃ CÀI 03/12 07:08** (anh Sơn duyệt dừng Collector, ~10 s) – sao lưu `C:\InjectionMES\Backup\2026-12-03b_collector_giochot_5h_20261203_070845`.
**Còn lại**: không.

## 2026-12-03 (a) – Khuôn tháo shot / Shot hỏng không cộng shot; giờ chốt ca đêm 05:00 (gói `2026-12-03a_thaoshot_khongcong`)
**Lý do**: khuôn có dòng MoldCounter 'Khuôn tháo shot' / 'Shot hỏng' coi như bộ đếm không tăng.
**Nội dung**: `MoldShot.cs` (AddReading, PlanUnmount, ReadDueMolds không cộng 'dự kiến' / không báo 'Chưa chụp shot' tới khi có số đọc thật hoặc lắp lại khuôn); SQL `65_ThaoShotKhongCong.sql` (vw_MoldShotStatus.EstValue); `moldNightDeadlineHour` mặc định 08 -> 05 (chỉnh ở Hệ thống → Cài đặt → Khuôn); HDSD.
**Kiểm tra**: MES_THU build, node --check, trang moldshot/overview/molds 3 cỡ 0 lỗi; SQL 65 đạt. **ĐÃ CÀI 03/12 07:07** (Web + SQL + HDSD) – sao lưu `C:\InjectionMES\Backup6-12-03a_thaoshot_khongcong_20261203_070657`.
**Còn lại**: Collector CHƯA cài (mặc định 08->05 trong SysSettings.cs chỉ hiệu lực khi cài Collector, cần anh Sơn duyệt dừng dịch vụ) – tạm chỉnh tay ở Cài đặt → Khuôn.

## 2026-12-02 (y) – Tem QR: thêm lựa chọn tải ảnh PNG (gói `2026-12-02y_tem_qr_tai_png`)
**Lý do**: iPrint&Label không có trong bảng Chia sẻ của điện thoại (app không nhận ảnh qua Share).
**Nội dung**: `app.js` – hộp In tem QR thêm máy in "Máy in nhãn 36 mm – tải ảnh PNG" (tải thẳng ảnh, không mở Chia sẻ); mở ảnh từ trong iPrint&Label.
**Kiểm tra**: MES_THU catalog 3 cỡ 0 lỗi, TemQr_BangNhan đạt. **ĐÃ CÀI 02/12 23:34.**
**Còn lại**: chưa thử in thật trên điện thoại.

## 2026-12-02 (x) – In tem QR máy in nhãn 36 mm qua iPrint&Label (gói `2026-12-02x_tem_qr_bang_nhan`)
**Lý do**: In tem QR Danh mục (Khuôn / Máy) thêm chế độ "Máy in nhãn 36 mm (iPrint&Label)": tạo ảnh tem ngang (QR trái, chữ phải) rồi mở Chia sẻ của điện thoại sang app Brother iPrint&Label (máy PT-E850TKW); không chia sẻ được thì tải ảnh PNG về. Mặc định chế độ này khi màn hình ≤ 900px; máy tính vẫn in A4 như cũ.
**Nội dung**: `app.js` – hàm mới `tapeLabel`, `shareTape`, `downloadFiles`; hộp `printQr` thêm ô "Máy in".
**Kiểm tra**: MES_THU `KichBan/TemQr_BangNhan.mjs` 295/295 tem jsQR đọc lại đúng; catalog 3 cỡ 0 lỗi JS. **ĐÃ CÀI 02/12 23:24** – sao lưu `C:\InjectionMES\Backup\2026-12-02x_tem_qr_bang_nhan_20261202_232432`.
**Còn lại**: chưa thử in thật trên điện thoại + iPrint&Label (nhận ảnh qua Chia sẻ, nhiều tem cùng lúc, vừa băng 36 mm). Web Share file cần HTTPS – trang http://IP sẽ rơi về tải ảnh.


## 2026-12-02 (w) – Hộp Đọc kiểm tra / Ghi PM khuôn: chụp bộ đếm trước, không bật bàn phím (gói `2026-12-02w_hop_chup_bo_dem`)
**Lý do**: anh Sơn yêu cầu – trên điện thoại mở hộp là bàn phím số bật che màn hình, nút chụp bộ đếm nhỏ nằm dưới; thao tác thật là chụp trước, số tự điền.
**Nội dung**: app.js – `dialog()` thêm tùy chọn `noFocus` (mặc định giữ nguyên); hộp trong `pageMoldShot` (addReading): không tự focus, thứ tự mới Chụp bộ đếm → Số đếm shot → Quét QR khuôn → Lúc / Bộ đếm về 0 / Ghi chú; khuôn không bộ đếm giữ bố cục cũ. app.css – `.cpick-hero` (nút chụp rộng hết hộp, cao 56 px). Không SQL / Collector.
**Kiểm tra**: MES_THU kịch bản `KichBan/ShotKhuon_HopChup.mjs` (375×812 + 1366×768: không ô nào được focus, nút chụp trên ô số, cao 56 px, 0 lỗi JS); ChayKiemTra 5 trang liên quan × 2 cỡ 0 lỗi; anh Sơn duyệt ảnh. **ĐÃ CÀI 02/12 22:49**. Quay lại: `Backup\2026-12-02w_hop_chup_bo_dem_20261202_224852\Web`. Máy đang mở cần F5.

## 2026-12-02 (v) – Trang Người dùng thu gọn trên điện thoại (gói `2026-12-02v_thu_gon_nguoi_dung`)
**Lý do**: anh Sơn yêu cầu trang Người dùng trên điện thoại hiển thị thu gọn như tab Lịch sử thay khuôn, chạm vào mới hiện chi tiết.
**Nội dung**: `app.js` – `pageUsers` `draw`: màn ≤ 760 px gọi `grid(..., { mobile })` không `onRow` + cột cuối nút `Sửa` (chỉ hiện khi mở chi tiết); `mline` = họ tên / tên đăng nhập · vai trò · VPN · đăng nhập gần nhất, badge `Đã khóa` (`--alarm`) / `Chờ đổi MK` (`--idle`). Máy tính giữ nguyên (bấm dòng mở hộp sửa). Không sửa `grid()`. Kịch bản mới `CongCu/MayChuThu/KichBan/NguoiDung_ThuGon.mjs`.
**Kiểm tra**: `node --check`; MES_THU kịch bản đạt (dòng 52 px thay 188 px, chạm mở + Sửa mở hộp, 1366 không đổi, 0 lỗi JS); `ChayKiemTra --trang=users` 3 cỡ 0 lỗi; ảnh trước / sau anh Sơn duyệt. **ĐÃ CÀI 02/12 22:32**. Quay lại: `Backup\2026-12-02v_thu_gon_nguoi_dung_20261202_223203\Web`. Màn hình đang mở cần F5.

## 2026-12-02 (u) – Chip chọn nhanh ngày cho trang Shot theo giờ (gói `2026-12-02u_chip_ngay_shot_gio`)
**Lý do**: anh Sơn yêu cầu thêm chip ngày giống trang OEE theo ca vào trang Shot theo giờ.
**Nội dung**: `app.js` – `dateChips(from, to, onPick)` cho phép `to = null` (trang 1 ô ngày: chỉ 3 chip Hôm nay / Hôm qua / Hôm kia; so khớp `.on`, gán, nghe sự kiện chỉ trên `from`); trang 2 ô ngày giữ nguyên. `pageShotHour` thêm `dateChips(day, null, load)` cuối `.bar.anabar`, sau khi tải tự điền ngày thì phát `input` để tô chip. `CongCu/MayChuThu/KichBan/ChipNgay.mjs` thêm #shothour (3 chip, bấm Hôm qua → đúng ngày, 1 lần gọi `/api/shothour`).
**Kiểm tra**: `node --check`; MES_THU `ChipNgay.mjs` đạt ở 1366 / 375 (các trang cũ không đổi); 29 trang × 3 cỡ 0 lỗi; ảnh trước / sau gửi anh Sơn. **ĐÃ CÀI 02/12 21:56** (phiên Claude có quyền Admin). Quay lại: `Backup\2026-12-02u_chip_ngay_shot_gio_20261202_215606\Web`. Màn hình đang mở cần F5.

## 2026-12-02 (t) – Sửa dừng ngắn tự động gán cho lần dừng dài (gói `2026-12-02t_sua_dung_ngan_dai`)
**Lý do**: anh Sơn hỏi vì sao A-14 có "Dừng ngắn (tự động)" 363 / 637 phút. Lần dừng ngắn bị luật 4 gán `DUNGNGAN` trước khi máy chạy lại đủ `runSec`; khi máy dừng tiếp và gộp vào cùng lần dừng dài, luật 0 và `usp_InheritStopReason` chép tiếp `DUNGNGAN` cho cả đoạn dài hàng trăm phút.
**Nội dung**:
- `src\MesWeb\DowntimeAuto.cs` (`RunCore`): luật 4 thêm điều kiện `(now - en).TotalSeconds >= run` để chỉ gán `DUNGNGAN` khi lần dừng đã chốt; mở rộng truy vấn lấy thêm nhóm `Reasons = 1`, `ReasonCode = @short`, `StopSec >= @minSec` và đặt kiểm tra trước luật 0 để gỡ `ReasonCode = NULL` cho các đoạn `UpdatedBy LIKE N'Tự động%'` rồi `continue` (giữ nguyên đoạn người dùng tự chọn); nhóm có `DUNGNGAN` người dùng tự chọn không gỡ (`NOT EXISTS`) mà để luật 0 nối tiếp – tránh vòng gán/gỡ mỗi phút.
**Kiểm tra**: MSBuild 0 lỗi; MES_THU (dữ liệu tới 02/12 17:08): A-14 gỡ đủ 18 đoạn từ 02:41, gọi lại sau 60 s không gán lại; toàn bộ 789 đoạn / 27 máy (18/11–02/12) được gỡ, không đụng DUNGNGAN người dùng chọn; danh sách nhắc ca hiện tại +2 lần dừng; OEE không đổi. 29 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 02/12 21:27** (anh Sơn chạy `CAP_NHAT.bat`). Bản thật: 21:27:48 gỡ dừng ngắn sai ở 800 đoạn, A-14 từ 02:40 không còn `DUNGNGAN`.

---

## 2026-12-02 (s) – Đổi chữ "bảo dưỡng khuôn" thành "PM khuôn" trên giao diện (gói `2026-12-02s_pm_khuon_may_chu`; app.js + huongdan.html đã cài cùng gói r)
**Lý do**: anh Sơn yêu cầu – xưởng gọi bảo dưỡng định kỳ khuôn là PM.
**Nội dung**: chỉ đổi chữ hiển thị: app.js (trang Shot khuôn, tổng quan, cài đặt), huongdan.html mục 7, Notify.cs (tên + tiêu đề MOLD_DUE / MOLD_OVER), Api.cs / MoldTagOcr.cs (Chu kỳ PM), MoldShot.cs (nhật ký "PM khuôn"), Access.cs, SysSettings.cs. Không đổi logic, không SQL.
**Kiểm tra**: MSBuild xanh, node --check đạt; MES_THU 29 trang × 1366 + 768 0 lỗi, 5 trang liên quan × 375 0 lỗi, kịch bản `KichBan/PM_Khuon_Chu.mjs` (trang Shot khuôn không còn "bảo dưỡng"). TV Andon: ô "KHUÔN QUÁ HẠN PM" (05-andon-tv.json + TaoDashboardAndon.ps1). **ĐÃ CÀI 02/12 20:15**. Quay lại: `Backup\2026-12-02s_pm_khuon_may_chu_20261202_201527\Web`. Tiêu đề MOLD_DUE / MOLD_OVER đã lưu trong Hệ thống → Thông báo vẫn là chữ cũ (sửa tay).

---

## 2026-12-02 (r) – Tự đăng ký + nhắc bật thông báo 1 chạm (gói `2026-12-02r_nhac_bat_thong_bao`)
**Lý do**: 16/17 tài khoản Kỹ thuật chưa bật thông báo trên điện thoại do chỉ bật được qua 🔔 → "Bật / tắt trên máy này". Cần tự đăng ký khi máy đã cho phép và tự mở hộp nhắc bật 1 chạm khi mở app.
**Nội dung**:
- `src\MesWeb\wwwroot\app.js`: tách `pushSubscribe(silent)` từ `enablePush()`; `syncPushSub()` trả về Promise, tự gọi `pushSubscribe(true)` + `refreshBell()` khi máy đã cho phép nhưng chưa có subscription hoặc khác khóa VAPID; `shell()` nối `refreshBell().then(syncPushSub).then(pushNudge)` (bắt lỗi im lặng); thêm `pushNudge()` kiểm tra `state.user`, `role !== 'Viewer'`, `NOTI.me.installed && NOTI.me.push`, chưa có subscription, bỏ qua máy tính khi `subs > 0`, tôn trọng hoãn `mes.pushNudgeUntil`, không chồng `.overlay`, mở sau ~1,5 s; cập nhật `noticeDialog(opt)` hỗ trợ `opt.nudge` (tiêu đề `🔔 Bật thông báo MES`, nút `Để sau` hoãn 20 giờ, bật xong tự đóng + toast).
- `src\MesWeb\wwwroot\huongdan.html`: bổ sung hướng dẫn tự nhắc bật thông báo và tự đăng ký tại mục Bật thông báo trên điện thoại.
- `CongCu\MayChuThu\KichBan\ThongBao_NhacBat.mjs`: kịch bản kiểm tra ở 1366×768 và 375×812.
**Kiểm tra**: MES_THU kịch bản `ThongBao_NhacBat.mjs` 1366×768 + 375×812 đạt (hiện hộp, "Để sau" hoãn 20 giờ, tải lại không hiện); 29 trang × 3 cỡ 0 lỗi. Chưa thử bấm "Cho phép" trên điện thoại thật. **ĐÃ CÀI 02/12 20:14**. Quay lại: `Backup\2026-12-02r_nhac_bat_thong_bao_20261202_201356\Web`.

---

## 2026-12-02 (q) – Ước tính shot cho máy chưa kết nối + gộp ô Thiếu số vào Chưa chụp shot (gói `2026-12-02q_uoc_tinh_shot_gop_o`)
**Lý do**: Các máy chưa kết nối MES (`dbo.MachineLive.ShotCount IS NULL`, không có dòng `dbo.Shot`) không bao giờ kích hoạt cảnh báo "Chưa chụp shot" (`MOLD_DAY`, `/api/moldcounter/needread`, `summary`).
**Nội dung**:
- `src\MesWeb\MoldShot.cs`: `ReadDueMolds` tách máy chưa kết nối (`NOT EXISTS (SELECT 1 FROM dbo.MachineLive ml WHERE ml.MachineId = i.MachineId AND ml.ShotCount IS NOT NULL)`) để ước tính shot theo `FLOOR(DATEDIFF(second, đầu, cuối) / md.StdCycleSec)` (làm tròn xuống, `StdCycleSec` NULL hoặc `<= 0` → 0), bổ sung cột `EstShots`; `NeedReadItem` / `NeedReadItems` / `NeedRead` thêm `est: true` khi `EstShots > 0`; `DetectMoldDay` thêm biến `{uoc_tinh}`.
- `src\MesWeb\Notify.cs`: cập nhật `Defs` mã `MOLD_DAY` thêm biến `{uoc_tinh}` và `Body` mặc định chứa `{uoc_tinh}`.
- `src\MesWeb\wwwroot\app.js`: `pageOverview` → `nrLabel(x)` nối ` – ước tính` sau phần trăm với mục `kind !== 'night'` có `x.est`.
- `src\MesWeb\wwwroot\huongdan.html`: bổ sung 1 câu giải thích cơ chế ước tính shot cho máy chưa kết nối MES tại mục Thông báo shot khuôn.
- Gộp ô "Thiếu số shot" vào "Chưa chụp shot" trên Tổng quan: `MoldShot.cs` (`NeedReadItem`/`NeedReadItems`/`NeedRead`) bổ sung khuôn đang lắp có `MissingCount > 0` với `Kind = "night"` và `missing: true`; `app.js` (`pageOverview` → `drawExtras`, `nrLabel`) bỏ ô "Thiếu số shot", dùng `s.EntryMolds` cho ô "Chưa chụp shot", thêm dòng tooltip số khuôn Thiếu số và điều hướng `?only=miss` khi cần; cập nhật `huongdan.html`.
**Kiểm tra**: MSBuild 0 lỗi, `node --check` OK; SQL `ReadDueMolds` mới chạy chỉ đọc trên MES 113 ms – khuôn 275 trên A-17 (lắp 14:54, chu kỳ 26 s) = 568 shot ước tính (đúng 14.760 s ÷ 26), máy đã kết nối `EstShots = 0`; MES_THU summary 532 ms, Tổng quan chỉ còn ô "Chưa chụp shot", `VD_TongQuan.mjs` 3 cỡ 0 tràn; ChayKiemTra 29 trang × 3 cỡ 0 lỗi. Không đổi DB, không dừng InjectionCollector. **ĐÃ CÀI 02/12 19:10**. Quay lại: `Backup\2026-12-02q_uoc_tinh_shot_gop_o_20261202_191010\Web`.

---

## 2026-12-02 (p) – Sửa 3 lỗi shot khuôn: Thiếu số ca đêm, số đỏ menu, lắp/tháo đóng Thiếu số (gói `2026-12-02p_sua_loi_shot_khuon`)
**Lý do**: (A1) `DetectNightLate` kiểm tra trùng bằng `Note LIKE '%[NIGHT@yyyyMMdd]%'` bị T-SQL hiểu `[...]` là lớp ký tự nên bỏ sót tạo dòng `Missing`; (A2) số đỏ menu `Shot khuôn` và ô `Shot chờ duyệt` cộng lệch đơn vị (số khuôn + số dòng) và thiếu khuôn `needread`; (A3) lắp/tháo khuôn có số đọc không tự đóng dòng `Missing` trước đó của khuôn.
**Nội dung**:
- `src\MesWeb\MoldShot.cs`: (A1) đổi `DetectNightLate` sang `CHARINDEX(@n, Note) > 0` với `@n = tag` (đã rà toàn bộ 37 file `src\MesWeb\*.cs`, không còn chỗ nào khác dùng `LIKE` với chuỗi chứa `[`); (A2) tách `NeedReadItems()` dùng chung cho `NeedRead` và `Summary` (`GET /api/moldcounter/summary`), giữ nguyên 4 cột cũ (`Due`, `Overdue`, `Pending`, `Missing`) và bổ sung `PendingMolds`, `NeedRead`, `EntryMolds`, `ActionMolds` tính theo số khuôn duy nhất; (A3) tách helper `CloseMissing(moldId, t, note, user)` dùng chung cho `AddReading` và `Commit` (tự đóng dòng `Missing` có `ReadAt <= p.ReadAt` khi lắp/tháo có số đọc hoặc skip `Khuôn tháo shot` / `Shot hỏng`).
- `src\MesWeb\wwwroot\app.js`: (A2) `refreshMsBadge` hiển thị `ActionMolds` / `EntryMolds` / `PendingMolds` theo đúng số khuôn (có fallback về công thức cũ khi thiếu `ActionMolds`); `drawExtras` đổi ô `Shot chờ duyệt` sang `PendingMolds` (fallback `Pending`, tooltip `Khuôn có số đếm chờ xác nhận`); `pageOverview` gọi thêm `refreshMsBadge()` sau khi nhận `/api/moldcounter/needread`.
**Kiểm tra**: MSBuild 0 lỗi, `node --check` OK; MES_THU `/api/moldcounter/summary` 516 ms trả `ActionMolds = NeedRead = 13`, số đỏ menu Shot khuôn = 13 khớp ô "Chưa chụp shot"; kịch bản `TongQuan_ShotKhuon.mjs` + `canh_bao_shot_24h.mjs` 0 lỗi JS; ChayKiemTra 29 trang × 3 cỡ 0 lỗi. Claude tự sửa: tách `applyMsBadge(r)` để Tổng quan cập nhật số đỏ menu từ summary vừa lấy (bỏ lệnh gọi summary thừa sau needread). Bản thật: 18:49:37 tạo đủ 13 dòng "Thiếu số" cho 13 khuôn ca đêm chưa nhập (trước chỉ 3/17). Không đổi DB, không dừng InjectionCollector. **ĐÃ CÀI 02/12 18:48**. Quay lại: `Backup\2026-12-02p_sua_loi_shot_khuon_20261202_184832\Web`.

## 2026-12-02 (o) – Tổng quan: cảnh báo khuôn chưa cập nhật shot + ô tóm tắt bằng nhau (gói `2026-12-02o_tong_quan_shot_khuon`)
**Lý do**: anh Sơn yêu cầu hiển thị trực tiếp cảnh báo khuôn chưa cập nhật shot ngay trên trang chủ `#overview` kèm nút/cờ đỏ trên từng ô máy để vận hành nhận biết và bấm mở thẳng đúng khuôn ở màn Shot khuôn.
**Nội dung**:
- `src\MesWeb\MoldShot.cs`: tách truy vấn của `DetectMoldDay` thành helper `ReadDueMolds(thrPct, limit, now)` (giữ nguyên hành vi `DetectMoldDay`), thêm API `GET /api/moldcounter/needread` (`Role.Viewer`, dùng chung `ReadDueMolds` và `NightMissingMolds` trong cửa sổ nhắc ca đêm, gộp khuôn trùng thành `kind = "shot"` + `night: true`, không phụ thuộc `rule.On`).
- `src\MesWeb\wwwroot\app.js`, `src\MesWeb\wwwroot\app.css` (`pageOverview`): gọi `/api/moldcounter/needread` cùng chu kỳ làm mới summary; ô tóm tắt `.sbox.xbox` "Chưa chụp shot" (đỏ, đứng đầu các ô phụ, 1 khuôn → `#moldshot?mold=<id>`, nhiều → `#moldshot`, `title` = danh sách khuôn); nhãn `.msflag` "Shot" nền `--alarm` tuyệt đối góc phải dưới `.tile` (không đổi chiều cao ô, `hasms` chừa chỗ cho `.csflags`, MutationObserver vẽ lại khi ô dựng lại). Theo góp ý anh Sơn sau khi xem ảnh: bỏ banner đầu trang; mọi `.sbox` cùng kích thước (lưới `auto-fill, minmax(150px, 1fr)`); tiêu đề rút gọn: OEE ca, Tiến độ ca, Chưa chụp shot, Việc check sheet, Sắp bảo dưỡng, Quá hạn bảo dưỡng, Thiếu số shot, Shot chờ duyệt (`sbox(..., tip)` → tooltip tên đầy đủ cũ).
- `src\MesWeb\wwwroot\huongdan.html`, `CongCu\MayChuThu\KichBan\TongQuan_ShotKhuon.mjs`: cập nhật mục Tổng quan xưởng; kịch bản 3 cỡ màn hình gán 3 khuôn giả, đo ô "Chưa chụp shot", nhãn trong ô, chiều cao ô, ô tóm tắt bằng nhau (`ev()` của ThuTay chỉ nhận CHUỖI → bọc hàm `'(' + fn + ')()'`).
**Kiểm tra**: MSBuild 0 lỗi, `node --check` OK; `/api/moldcounter/needread` trên MES_THU ~350 ms; kịch bản `TongQuan_ShotKhuon.mjs` 1366/1280/375: ô tóm tắt bằng nhau, 3 nhãn trong ô, chiều cao ô không đổi, không tràn / cuộn ngang, 0 lỗi JS; ChayKiemTra 29 trang × 3 cỡ 0 lỗi; anh Sơn duyệt ảnh. Claude tự sửa: `h()` nhận con dạng mảng (banner lượt 1), kịch bản `ev()`. Không đổi DB, không dừng InjectionCollector. **ĐÃ CÀI 02/12 18:05**. Quay lại: `Backup\2026-12-02o_tong_quan_shot_khuon_20261202_180540\Web`.

## 2026-12-02 (n) – Tỉa thông số shot cũ còn 1/30 + giữ mẫu mỗi phút 90 ngày (gói `2026-12-02n_tia_thong_so_shot_cu`)
**Lý do**: `dbo.Shot.Params` (đặc biệt máy Sumitomo ~1,5 KB/shot, ~15 MB/ngày, chiếm ~92% dung lượng `Params`) và `dbo.Sample` tăng nhanh khiến DB lớn (~12 GB ước tính); cần tỉa thông số shot cũ hơn 90 ngày còn 1/30 và giảm giữ mẫu mỗi phút từ 180 → 90 ngày để DB ổn định (~4,5 GB ước tính) mà vẫn giữ nguyên dòng `Shot`, bộ đếm khuôn, `OeeShift` và `ShotHour`.
**Nội dung**:
- `src\InjectionCollector\Core\SysSettings.cs` (nhóm `GKeep`): giảm mặc định `keepSampleDays` `180` → `90` ngày; thêm `keepShotParamsDays` (mặc định `90`, min `7`, max `3650` ngày) và `shotParamsEvery` (mặc định `30`, min `1`, max `1000` shot).
- `Database\64_TiaThongSoShotCu.sql`, `Database\THU_TU_CAI_DAT.txt`: cập nhật `dbo.usp_PurgeOldData` mặc định `keepSampleDays = 90`, thêm bước đặt `Params = NULL` cho shot cũ hơn `keepShotParamsDays` (cửa sổ 30 ngày, phân nhóm theo `ShotCount / @ParamEvery` từng máy, bỏ qua dòng `DATALENGTH(Params) <= 200` của FANUC, không xóa dòng `Shot`), và mỗi Chủ nhật chạy `ALTER INDEX ALL ON dbo.Shot REORGANIZE` trong `TRY/CATCH`.
**Kiểm tra**: MES_THU (lùi thời gian shot Sumitomo 20 ngày, hạn giữ đủ thông số 7 ngày): 43.681 shot có thông số lớn → giữ 1.463 (1/30), số dòng shot (276.969) và tổng ShotDelta (277.645) không đổi, bảng Shot sau REORGANIZE còn 23 MB (trước 86 MB), chạy lần 2 không tỉa thêm; Hydrogen rà mọi chỗ đọc Shot.Params – không lỗi với NULL, biểu đồ > 90 ngày chỉ thưa 1/30; ChayKiemTra 29 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 02/12 17:18** (thủ tục mới trong MES, web 200, Collector ghi shot bình thường). Lần tỉa thật đầu tiên khi có shot cũ hơn 90 ngày (~15/02/2027). Quay lại: `Backup\2026-12-02n_tia_thong_so_shot_cu_20261202_171848\Web`.

## 2026-12-02 (m) – Cảnh báo shot khuôn từ lần chụp gần nhất + nhắc trước giờ chốt ca đêm (gói `2026-12-02m_shot_tu_lan_chup`)
**Lý do**: anh Sơn chốt nghiệp vụ mới: giữa 2 lần chụp bộ đếm khuôn không vượt quá giới hạn shot (mặc định 4.000, nhắc từ 90% = 3.600) tính từ lần chụp có số + ảnh gần nhất (không giới hạn 24 giờ); đồng thời nhắc trước giờ chốt shot ca đêm và sửa lỗi làm tròn `datetime2(0)` trong `ISNULL(i.EndTime, @t)` ở `DetectMoldDay` khi phần ms của `@t` < 500 làm sự cố tự đóng rồi mở lại (gửi lặp).
**Nội dung**:
- `src\InjectionCollector\Core\SysSettings.cs`: thêm `moldReadLimitShots` (nhóm `Khuôn & điều kiện đúc`, mặc định `4000`, min `100`, max `1000000`).
- `src\MesWeb\Notify.cs`, `src\MesWeb\MoldShot.cs`: đổi `MOLD_DAY` ("Khuôn sắp vượt shot chưa chụp", `Thr = 90` `% giới hạn`, validate `1–100`, gửi `Supervisor` + `Engineer` + `Admin`, `RepeatMin = 0`); `DetectMoldDay` tính tổng `ShotDelta` qua `dbo.vw_MoldInterval` từ lần đọc có số + ảnh gần nhất (`Status <> 'Missing'`, hoặc `MountedSince`), sửa so sánh `i.EndTime IS NOT NULL AND i.EndTime < @t`, `EventKey = "MR@" + moldId + "@" + yyyyMMddHHmmss`; thêm `MOLD_NIGHT_SOON` ("Sắp đến giờ chốt shot ca đêm", `Thr = 60` phút trước giờ chốt, `DetectNightSoon` dùng chung `NightWindow` / `NightMissingMolds` với `DetectNightLate`, không ghi dòng `Missing`, `EventKey = "NS" + moldId + "@" + yyyyMMdd`).
- `src\MesWeb\wwwroot\huongdan.html`, `CongCu\MayChuThu\KichBan\canh_bao_shot_24h.mjs`: cập nhật mục Thông báo khuôn trong hướng dẫn và kịch bản kiểm tra 2 quy tắc trên `#notify`.
**Kiểm tra**: MSBuild Release|x86 0 lỗi, `node --check` OK; SQL mới chạy thử chỉ đọc trên MES ~100 ms (9 khuôn ≥ 90%, X526 #9 = 5.537 shot từ lúc lắp 01/12 09:26); MES_THU kịch bản `canh_bao_shot_24h.mjs` 0 lỗi JS, ChayKiemTra 29 trang × 3 cỡ 0 lỗi. Claude tự sửa 1 dòng `app.js` (`NOTI_SAMPLE` thêm `gioi_han`, `tu_luc`, `tu_gio`). Không đổi schema DB, không dừng InjectionCollector. **ĐÃ CÀI 02/12 17:06**. Quay lại: `Backup\2026-12-02m_shot_tu_lan_chup_20261202_170610\Web`.

## 2026-12-02 – Grafana: màu trạng thái theo MES + bố cục TV Andon giữa xưởng (không đóng gói – Grafana tự nạp file)
**Lý do**: anh Sơn duyệt đợt 1 (#11 sắp lắp TV giữa xưởng, xem xa 5–15 m) + gói B thống nhất màu Grafana ↔ MES Web.
**Nội dung**:
- `Grafana/dashboards/03-chi-tiet-may.json`: trước khi sửa, thay bằng bản đang chạy (anh chỉnh tay trên Grafana 25/11) để không mất chỉnh sửa.
- `00-so-do-xuong.json`, `01-tong-quan-xuong.json`, `03-chi-tiet-may.json`: màu trạng thái máy Chạy `#16a34a` · Dừng `#d97706` · Lỗi `#dc2626` · Mất kết nối `#6b7280` (thay `#1F9D3A`/`green`, `#F2A91B`/`yellow`, `#E02F44`/`red`, `#7A7A7A`/`#8e8e8e`). Màu OEE / ngưỡng khác giữ nguyên. Chữ `ALARM` ở sơ đồ là dữ liệu từ SQL (`vw_FloorStatus`) – chưa đổi.
- `CongCu/TaoDashboardAndon.ps1` (+ tham số `-Out`) → `05-andon-tv.json`: còn 8 panel – 4 ô trạng thái to (h 8), OEE ca / Shot ca / Khuôn quá hạn BD (h 6, xanh khi 0, đỏ khi > 0), bảng Máy cần chú ý toàn chiều ngang (h 13); bỏ Sản lượng theo giờ, Check sheet (2 panel), NG 24 h, Khuôn chờ nhập shot; `editable: false`, bỏ menu liên kết.
- Skill `sua-giao-dien`: `CHUAN_THI_GIAC.md` mục 4, `GRAFANA.md`.
**Kiểm tra**: JSON hợp lệ; script sinh ra trùng file; Grafana tự nạp sau ≤ 60 s (API thấy màu mới 16:39, TV 16:5x); chụp kiosk 1920×1080 TV + Sơ đồ xưởng đúng màu. Sao lưu bản đang chạy trước khi sửa: `Grafana/BanXuat/TruocGoiB_20261202/` (7 file, xuất từ API). Quay lại: `git checkout <commit trước> -- Grafana/dashboards/<file>` (Grafana tự nạp lại).

## 2026-12-02 (l) – Cảnh báo khuôn vượt shot / 24 giờ (gói `2026-12-02l_canh_bao_shot_24h`)
**Lý do**: quy định xưởng giới hạn mỗi khuôn tối đa 4.000 shot / 24 giờ, vượt ngưỡng phải tháo bộ đếm; cần MES tự nhắc kỹ thuật khuôn theo cửa sổ trượt 24 giờ gần nhất.
**Nội dung**:
- `src\MesWeb\Notify.cs`, `src\MesWeb\MoldShot.cs`: thêm quy tắc `MOLD_DAY` ("Khuôn vượt shot / 24 giờ", nhóm `Khuôn`, ngưỡng mặc định `4000` shot, gửi `Engineer` + `Admin`, `RepeatMin = 0`) và hàm `DetectMoldDay` cộng `ShotDelta` qua `dbo.vw_MoldInterval` trên mọi máy trong 24 giờ gần nhất (`Active = 1`, `NoCounter = 0`, `HAVING > @thr`), `EventKey = "M24H@" + moldId + "@" + yyyyMMdd` theo ngày sản xuất, lọc `rule.Machines` nếu có chọn máy.
- `src\MesWeb\wwwroot\app.js`, `src\MesWeb\wwwroot\huongdan.html`: thêm `shot_24h: '4.250'`, `nguong: '4.000'` vào `NOTI_SAMPLE` để xem trước tin và bổ sung mô tả ở mục Thông báo trong `huongdan.html`.
- `CongCu\MayChuThu\KichBan\canh_bao_shot_24h.mjs`: kịch bản kiểm tra trang `#notify` trên máy chủ thử.
**Kiểm tra**: MSBuild 0 lỗi; Hydrogen review đạt; MES_THU hộp cài đặt + xem trước tin đúng, 29 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 02/12 16:33** – 16:34 tạo ngay cảnh báo khuôn ID 184 (4.242 shot / 24 h, đang lắp A-01). Quay lại: `Backup\2026-12-02l_canh_bao_shot_24h_20261202_163303\Web` (không đổi DB).

## 2026-12-02 (k) – Chặn tính lại OEE / shot theo giờ cho ngày đã dọn dữ liệu (gói `2026-12-02k_chan_tinh_lai_ngay_da_don`)
**Lý do**: `dbo.usp_PurgeOldData` xóa dữ liệu chi tiết (`Shot` / `StatusEvent`) cũ hơn `keepShotDays` / `keepEventDays` (mặc định 730, tối thiểu 30 ngày), nên nếu người dùng hoặc hệ thống gọi `usp_CalcShotHour` / `usp_CalcOee` tính lại ngày cũ hơn hạn giữ thì số tổng hợp đúng trong `ShotHour` / `OeeShift` bị ghi đè bằng 0; đồng thời chuyển dữ liệu và file sao lưu tạm của `MES_THU` sang ổ `D:` để tránh đầy ổ `C:`.
**Nội dung**:
- `Database\63_ChanTinhLaiNgayDaDon.sql`, `Database\THU_TU_CAI_DAT.txt`: cập nhật `dbo.usp_CalcOee` và `dbo.usp_CalcShotHour` đọc `keepShotDays` / `keepEventDays` từ `WebSetting 'System'` (mặc định 730, tối thiểu 30), chặn và cắt cận dưới trước `@keepFrom = DATEADD(day, 1 - @keepDays, CAST(@now AS date))`.
- `CongCu\MayChuThu\MayChuThu.ps1`, `CongCu\MayChuThu\README.md`: dùng `$ThuDbDir = 'D:\MES_THU_Data'` cho file dữ liệu `MES_THU.mdf` / `MES_THU_log.ldf` và bản sao lưu tạm `MES_THU_copy_tmp.bak`, cấp quyền `icacls` cho `NT Service\MSSQL$SQLEXPRESS01` và xóa file tạm bằng `master.sys.xp_delete_file` sau khi `RESTORE` thành công.
**Kiểm tra**: MES_THU – tái hiện lỗi trước khi sửa (xóa Shot/StatusEvent 25/11 rồi tính lại: 17.449 → 6.039 shot); sau SQL 63 với hạn giữ 30 ngày: dòng tổng hợp giả 10/10 (ngoài hạn) giữ nguyên 999, tính lại 25/11 (trong hạn) giữ đúng 17.449, gọi mặc định chạy bình thường; MES_THU đã khôi phục lại trên `D:\MES_THU_Data` (file cũ trên C: + bản tạm 297 MB đã xóa); ChayKiemTra 29 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 02/12 16:31** (chỉ SQL, không thay exe, không dừng Collector).

## 2026-12-02 (j) – Giảm dung lượng sao lưu (gói `2026-12-02j_giam_dung_luong_sao_luu`)
**Lý do**: thư mục sao lưu `D:\MES_Backup` mỗi ngày giữ cả `.bak` (275 MB, SQL Express không hỗ trợ nén) và `.7z` (21,5 MB, nhỏ hơn ~13 lần) trong 30 ngày, tăng ~50 MB/ngày.
**Nội dung**:
- **PA1** (`src\InjectionCollector\Core\SysSettings.cs`, `src\MesWeb\Backup.cs`): thêm cài đặt hệ thống `backupKeepBak` (nhóm Lưu trữ dữ liệu, mặc định `2`, min `1`, max `30` bản); `BackupApi.DoBackup()` kiểm tra file `.7z` bằng `7z t -y -p...` sau khi nén; `BackupApi.Clean()` giữ `backupKeepBak` file `MES_2*.bak` mới nhất và chỉ xóa `.bak` cũ hơn khi đã có `.7z` cùng tên hợp lệ (`Length > 0`, `LastWriteTime >= .bak`). Giữ nguyên luật cũ 30 ngày và `Database\backup_database.bat`.
- **PA2** (`Database\62_NenDuLieuBangLon.sql`, `Database\THU_TU_CAI_DAT.txt`): nén dữ liệu `DATA_COMPRESSION = PAGE` (idempotent, dynamic SQL với `QUOTENAME`, in MB trước/sau) cho các bảng `Shot`, `Sample`, `CommStat`, `SysStat`.
**Kiểm tra**: build 0 lỗi; `Clean()` thử 8/8 trường hợp đúng (thư mục tạm); `7z t` đúng mật khẩu mã 0, sai mã 2; SQL 62 trên MES_THU 2 lần (lần 2 bỏ qua), bản sao lưu MES_THU 297 → 218 MB (−27%); ChayKiemTra 29 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 02/12 15:58** (bản thật: Shot 113 → 85 MB, Sample 76 → 51 MB, CommStat 38 → 8 MB, SysStat 0,7 → 0,3 MB; Collector ghi shot bình thường sau cài). Quay lại: `Backup\2026-12-02j_giam_dung_luong_sao_luu_20261202_155827\Web` (nén PAGE không cần quay lại – muốn bỏ: `ALTER INDEX ALL … REBUILD WITH (DATA_COMPRESSION = NONE)`).

## 2026-12-02 (i) – Giảm log đóng/mở cổng 8504/8505 Sumitomo (gói `2026-12-02i_giam_log_sumitomo`)
**Lý do**: anh Sơn hỏi vì sao log Collector toàn "đóng kết nối" – ~40.000 dòng/ngày (65% log) là máy Sumitomo tự đóng/mở lại kênh điều kiện ép 8504/8505 mỗi 30 s (vô hại, shot đi 8501, sự kiện đi 8502).
**Nội dung**: `SumitomoDriver.cs` – `Session()`: 8504/8505 "máy đóng kết nối" không ghi từng lần, không gán `LastError`, đếm theo `Station.DtpCloseCount` và ghi 1 dòng tóm tắt / máy / 60 phút; `DtpIn()`: "đã kết nối cổng yêu cầu 8505" chỉ ghi lần đầu. Lỗi khác (8501/8502, gửi danh sách mã cột, lỗi socket) ghi như cũ. `TaiLieu/Sumitomo_iii.md` mục 12 thêm ghi chú.
**Kiểm tra**: MSBuild Release|x86 0 lỗi; MES_THU 29 trang × 3 cỡ 0 lỗi (máy chủ thử không có máy Sumitomo – xác nhận bằng log sau khi cài). **ĐÃ CÀI 02/12 14:51** (anh Sơn chạy `CAP_NHAT.bat` Run as administrator). Sau cài 4 phút: 0 dòng đóng kết nối 8504/8505 (trước ~28 dòng/phút); 8501 chỉ 2 lần ngắt ngay sau khởi động lại, tự nối lại. Quay lại: `Backup\2026-12-02i_giam_log_sumitomo_20261202_145141\Collector`.

## 2026-12-02 (h) – Chuẩn hóa màu CSS – gói A web MES (gói `2026-12-02h_chuan_hoa_mau`)
**Lý do**: anh Sơn duyệt chuẩn hóa màu (skill `sua-giao-dien`): 448 mã màu viết thẳng / 93 màu khác nhau trong app.css + 57 trong app.js làm màu lệch dần, đổi màu không hết chỗ.
**Nội dung**: `app.css` – `:root` từ 11 lên 43 biến (`--surface --head --hover --line-soft --faint --ink-2/3 --accent-* --warn-* --err-* --ok-* --orange-* --nomold --shadow`), ~360 chỗ thành `var(--…)`, màu hiếm gộp về biến gần nhất; giữ nguyên `.fanuc` / `.sumi`, camera QR, chữ ký, `@media print`. `app.js` – màu trạng thái / style → `var(--…)`, canvas biểu đồ dùng helper mới `cssv('--…')` (không đặt tên `cv` – trùng biến canvas), bảng màu series biểu đồ giữ mã; sửa `var(--border)` / `var(--muted)` chưa khai báo (huy hiệu Nghỉ xưởng / Miễn phí mất nền). Công cụ thử mới: `CongCu/MayChuThu/KichBan/MauDump.mjs` + `SoSanhMau.mjs` (so màu computed từng phần tử, 78 trang/tab).
**Kiểm tra**: MES_THU 29 trang × 3 cỡ 0 lỗi; so màu trước/sau 198 phần tử lệch nhẹ (đúng các màu gộp), nhiễu nền 10 ô Shot theo giờ; review Hydrogen không lỗi; anh Sơn duyệt ảnh trước/sau. **ĐÃ CÀI 02/12 14:15** (anh Sơn chạy `CAP_NHAT.bat` Run as administrator – phiên Claude không có quyền Admin). Quay lại: `Backup\2026-12-02h_chuan_hoa_mau_20261202_141519\Web`. Màn hình đang mở ở xưởng cần F5.

## 2026-12-02 (g) – Số đỏ Shot khuôn (gói `2026-12-02g_so_do_shot_khuon`)
**Lý do**: anh Sơn (ảnh điện thoại 12:50): có khuôn chờ nhập số shot nhưng không có số đỏ như Lý do dừng.
**Nội dung** (`app.js` Hydrogen viết; `MoldShot.cs` Claude sửa 1 dòng): `refreshMsBadge()` gọi `/api/moldcounter/summary` → `setBadge('moldshot', chờ nhập + chờ xác nhận)`, tab trong trang `ms:entry` (Nhập liệu) / `ms:hist` (Danh sách); timer 2 phút như Lý do dừng (chỉ khi có quyền sửa Shot khuôn); gọi lại ngay sau ghi / xác nhận / xóa lần đọc. `entryTabs(…, badges)` thêm tham số gắn số đỏ vào tab. API summary: `Missing` = số KHUÔN chờ nhập (trước là tổng số lần lắp/tháo thiếu số – 1 khuôn có thể tính 2), khớp khung "Khuôn chờ nhập số shot (N)" và ô Tổng quan. Thay khuôn: chưa có số đỏ (cần API mới).
**Kiểm tra**: kịch bản `KichBan\SoDo_ShotKhuon.mjs` (MES_THU sao từ MES 02/12 sáng): số đỏ 3 = khung 3 khuôn, 1366 / 375 không lỗi JS; 29 trang × 3 cỡ 0 lỗi; anh Sơn duyệt ảnh. **ĐÃ CÀI 02/12 13:12**. Quay lại: `Backup\2026-12-02g_so_do_shot_khuon_20261202_131227\Web`.

## 2026-12-02 (f) – Chip chọn nhanh khoảng ngày (gói `2026-12-02f_chip_ngay_qr_khuon`)
**Lý do**: anh Sơn (ảnh Phân tích sản xuất → Theo khuôn): khung lọc Từ ngày / Đến ngày thêm chip tìm nhanh hôm kia, hôm qua, hôm nay, 7 ngày…
**Nội dung** (`app.js`, `app.css`; Hydrogen viết): helper `dateChips(from, to, onPick)` – chip Hôm nay · Hôm qua · Hôm kia · 7 ngày · 30 ngày · Tháng này; bấm → điền 2 ô ngày + tải lại 1 lần (`onPick` hoặc 1 sự kiện change trên ô Đến ngày); chip khớp khoảng ngày hiện tại sáng `on`. `listPage` thêm `barTail`. Gắn ở: Thay đổi thông số (theo máy, theo khuôn), Cảnh báo máy, OEE theo ca, Chưa gán lý do theo ca, Sản phẩm lỗi, Phân tích sản xuất, Báo cáo check sheet, Ảnh check sheet. Trang chỉ có Từ ngày: không gắn. CSS `.datechips` / `.dchip`, điện thoại 1 hàng vuốt ngang. Gói này mang lại cả bản sửa tem QR của gói (e) (đã cài trước).
**Kiểm tra**: kịch bản `KichBan\ChipNgay.mjs` 1366 / 375 – chip điền đúng ngày, số lần gọi API khi bấm chip bằng nút Tải, không cuộn ngang trang, không lỗi JS; 29 trang × 3 cỡ 0 lỗi; anh Sơn duyệt ảnh. **ĐÃ CÀI 02/12 12:27**. Quay lại: `Backup\2026-12-02f_chip_ngay_qr_khuon_20261202_122714\Web`.

## 2026-12-02 (e) – Sửa tem QR khuôn mã dài không ra ảnh (gói `2026-12-02e_sua_tem_qr_ma_dai`)
**Lý do**: anh Sơn: xuất Excel danh sách khuôn – các khuôn mới thêm không có ảnh mã QR.
**Chẩn đoán**: `QRGEN.make` (app.js) dùng biến `dx`/`dy` chưa khai báo ở vòng vẽ mẫu căn chỉnh (alignment) – chỉ chạy khi QR phiên bản ≥ 2 (nội dung > ~14 byte). Chế độ `'use strict'` → lỗi "dy is not defined", hàm xuất Excel nuốt lỗi → ô trống. Bị 13 / 258 khuôn: khuôn để trống mã tài sản lúc thêm (hệ thống tự lấy mã khuôn dài, vd `SM-A166-KEY RUBBER MOIL#1`) và vài mã dạng `302LV-09351/302SB09072`. Nút In tem QR cũng lỗi y như vậy.
**Nội dung** (Claude sửa 1 dòng): khai báo `var dy`, `var dx` trong vòng alignment.
**Kiểm tra**: kịch bản `KichBan\QrKhuon_Excel.mjs` (MES_THU sao lại từ MES 02/12): 258 / 258 khuôn tạo được ảnh (trước 245); `KichBan\QrKhuon_Doc.mjs` đọc lại bằng jsQR 258 / 258 đúng mã; 29 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 02/12 11:41**. Quay lại: `Backup\2026-12-02e_sua_tem_qr_ma_dai_20261202_114156\Web`.

## 2026-12-02 (d) – Shot theo giờ: dòng Tổng ngày dưới bảng chi tiết (gói `2026-12-02d_shot_gio_tong_ngay`)
**Lý do**: anh Sơn: bảng shot theo giờ chi tiết của máy thêm 1 dòng total cả ngày ở dưới.
**Nội dung** (`app.js`, `app.css`; Hydrogen viết, Claude sửa 1 dòng CSS): `grid()` thêm tùy chọn chung `opts.foot` → `<tfoot><tr class="gridfoot">` (không bị sắp xếp; điện thoại thêm mline cuối). `pageShotHour.showDetail`: dòng **Tổng ngày** – Σ shot, sản phẩm, phút chạy / dừng / lỗi / mất KN; chu kỳ TB có trọng số theo shot; chu kỳ chuẩn nếu các giờ giống nhau; "N khuôn" nếu nhiều khuôn; A = ΣRun/ΣPlanned, P trọng số theo RunSec, A×P. CSS: dòng tổng đậm, nền xám, `position: sticky; bottom: 0` (luôn thấy ở đáy bảng).
**Kiểm tra**: kịch bản `KichBan\ShotGio_Tong.mjs` ngày 01/12 A-01: Tổng 2.533 shot = Σ từng giờ, A 97,2%; sắp xếp cột → dòng tổng vẫn cuối; 1366 / 1280 / 375 không cuộn ngang, không lỗi JS; 29 trang × 3 cỡ 0 lỗi; anh Sơn duyệt ảnh. **ĐÃ CÀI 02/12 11:14**. Quay lại: `Backup\2026-12-02d_shot_gio_tong_ngay_20261202_111441\Web`.

## 2026-12-02 (c) – Form thay khuôn gọn, số shot to ở lịch sử nhập, lý do Khác bắt buộc ghi chú (gói `2026-12-02c_form_thay_khuon_gon`)
**Lý do**: anh Sơn (ảnh điện thoại 07:11–07:12): lịch sử nhập shot bị cắt mất số shot, không so được với ảnh; form Nhập liệu thay khuôn dài – Máy và Khuôn cùng 1 dòng, 1 nút QR chung; lý do dừng Khác phải bắt buộc ghi chú.
**Nội dung** (`app.js`, `app.css`, `Api.cs`; Hydrogen viết, Claude sửa ≤ 5 dòng): `pageMolds` Nhập liệu: hàng `[Máy][Khuôn][QR]` (`.mform-r1`), ô tìm khuôn + số khuôn ngay dưới, hàng Thao tác + Từ lúc; 1 nút QR – mã máy → chọn máy, mã khuôn → chọn khuôn (đang Tháo khuôn: chọn máy đang lắp khuôn đó). `pageMoldShot` Lịch sử nhập: dòng điện thoại `.mslog` – số shot 18px đậm đầu dòng, "OCR n" nếu lệch, tên khuôn cắt "…". `dtAssign` + `Api.SetReason`: mã `KHAC` không ghi chú → báo lỗi 400 "Lý do Khác: bắt buộc nhập ghi chú.".
**Kiểm tra**: kịch bản `KichBan\ThayKhuon_Form.mjs` 1366 / 1280 / 375 – Máy + Khuôn + QR cùng hàng, không cuộn ngang, không lỗi JS; API KHAC không ghi chú → 400, có ghi chú → ok; 29 trang × 3 cỡ 0 lỗi; anh Sơn duyệt ảnh. **ĐÃ CÀI 02/12 07:44**. Quay lại: `Backup\2026-12-02c_form_thay_khuon_gon_20261202_074444\Web`.

## 2026-12-02 (b) – Tiến độ vào Phân tích sản xuất, Ghép khuôn vào Danh mục, bỏ Danh sách KHSX (gói `2026-12-02b_tien_do_vao_phan_tich`)
**Lý do**: anh Sơn: cho mục Tiến độ SX vào Phân tích sản xuất, tab Ghép khuôn vào Danh mục, bỏ tab KHSX vì đã đọc file định kỳ; cột PO tuần bỏ chữ "thiếu" cho ô còn 3 dòng.
**Nội dung** (`app.js`, `app.css`, `huongdan.html`; Hydrogen viết, Claude sửa 1 dòng): `pageAnalysis` thêm tab đầu **Tiến độ** (`progressDay`, ẩn thanh lọc chung, dừng timer khi đổi tab; chỉ hiện khi có quyền trang progress). `pageCatalog(page, params)` thêm tab cuối **Ghép khuôn** (`progressMatch`, `?tab=planmatch&q=`). Trang `progress` ẩn khỏi menu, `#progress` → `#analysis?tab=prog`. Xóa `pageProgress`, `progressList`, `planEdit`, `planTemplate`. Quyền giữ nguyên theo trang progress (không đổi C#). CSS `.anaout.anaprog`. Cột PO tuần: số thiếu màu đỏ không chữ (title "Còn thiếu").
**Kiểm tra**: kịch bản `KichBan\TienDo_Menu.mjs` 1366 / 1280 / 375 – không cuộn ngang trang, chuyển tab đúng, `#progress` chuyển hướng đúng, không lỗi JS; 29 trang × 3 cỡ 0 lỗi; anh Sơn duyệt ảnh. **ĐÃ CÀI 02/12 07:15**. Quay lại: `Backup\2026-12-02b_tien_do_vao_phan_tich_20261202_071529\Web`.

## 2026-12-02 (a) – Shot khuôn: tab Danh sách dạng thẻ chip (gói `2026-12-02a_shot_khuon_danh_sach`)
**Lý do**: anh Sơn: sửa tab "Danh sách & lịch sử" theo mẫu trang lịch sử, đổi tên thành "Danh sách"; giữ ô tìm khuôn như cũ; chữ trong nút thanh công cụ chưa thẳng hàng.
**Nội dung** (`app.js`, `app.css`; Hydrogen viết 2 lượt + review `GiaoViec hoi`, Claude sửa ≤ 5 dòng): tab đổi tên **Danh sách**, dùng `navSearchPage`: chip Quá hạn BD / Sắp đến hạn / Chờ nhập số / Chờ xác nhận / Đang lắp / Chưa có QR (từ khóa ẩn Chờ xử lý / Cần bảo dưỡng cho link Tổng quan `?only=wait|warn`), nhóm trái theo mức bảo dưỡng, bảng 13 cột → 5; điện thoại 2 dòng / khuôn. `navSearchPage` thêm `afterQ` (nút QR cùng hàng ô tìm, bọc `.sysqwrap`). Nút Dataset OCR đổi sang `btn()`; CSS `.sysbar .btn` inline-flex căn giữa, không xuống dòng.
**Kiểm tra**: MES_THU sao lại từ MES (COPY_ONLY) 01/12 23:07; kịch bản `KichBan\ShotKhuon_DanhSach.mjs` 1366 / 1280 / 375 – chip đúng (Đang lắp 26), link only=wait/warn đúng, không lỗi JS; Cài đặt hệ thống / Tiến độ không vỡ; 30 trang × 3 cỡ 0 lỗi; anh Sơn duyệt ảnh. **ĐÃ CÀI 02/12 06:53**. Quay lại: `Backup\2026-12-02a_shot_khuon_danh_sach_20261202_065316\Web`.

## 2026-12-01 (t) – Các trang lịch sử dạng thẻ chip (gói `2026-12-01t_lich_su_kieu_chip`)
**Lý do**: anh Sơn: lịch sử nhập lý do dừng lọc bỏ lý do tự động gán; làm dạng thẻ chip như Cài đặt hệ thống; áp cho lịch sử Thay khuôn / Shot khuôn; lấy Lịch sử nhập shot khuôn làm mẫu (ô khoảng thời gian · Tải lại · Xuất CSV); bỏ ô tìm (chip thay), ngày cùng hàng trên điện thoại.
**Nội dung** (chỉ `app.js`, Hydrogen viết 6 lượt + review bằng `GiaoViec hoi`, Claude sửa ≤ 5 dòng 3 chỗ): `navSearchPage` thêm `noSearch`. `dtLogTab` (Lý do dừng → Lịch sử nhập): chip Nhập tay (mặc định) / Tự động, nhóm trái theo lý do, bảng 6 cột (Thời gian dừng, Lý do cũ → mới gộp). `pageMolds` Lịch sử thay khuôn: navSearchPage, chip Lắp / Tháo / Đang lắp, nhóm trái theo máy, 16 cột → 5 + Xóa; tab Nhập liệu giữ nguyên. `pageMoldShot` logTab: ẩn ô tìm, 12 cột → 5 + Xóa. Cả 3 trang: ô khoảng thời gian (Hôm nay / 7 ngày / 31 ngày / 3 tháng / 1 năm, mặc định 7 ngày) · Tải lại · Xuất CSV; bỏ chọn máy / QR / ô ngày. Review bắt 3 lỗi đã sửa: rò listener qrpick, CSV xuất nhầm khi lọc 0 dòng, lọc QR khuôn bị ẩn.
**Kiểm tra**: kịch bản `CongCu\MayChuThu\KichBan\LichSu_Khuon.mjs`, `LyDoDung_LichSu.mjs`, `ThayKhuon_Chip.mjs` ở 1366 / 1280 / 375 – không cuộn ngang, chip lọc đúng; 30 trang × 3 cỡ 0 lỗi; anh Sơn duyệt ảnh. **ĐÃ CÀI 01/12 22:45** (lần đầu dùng `CongCu\DongGoi.ps1 -Cai`). Quay lại: `Backup\2026-12-01t_lich_su_kieu_chip_20261201_224525\Web`.

## 2026-12-01 (s) – Máy chạy ngoài KH ca + tự ghép khuôn cùng loại (gói `2026-12-01s_ngoai_kh_ca_ghep_khuon_cung_loai`)
**Lý do**: anh Sơn (ảnh điện thoại 20:02): A-01 chạy SM-X526B BRACKET_FRONT #9 không hiện SX / KH ca; cần biết cả trường hợp máy chạy mã không có KH ca mà PO tuần chưa đạt.
**Chẩn đoán**: khuôn #9 (MoldId 184, lắp A-01 lúc 09:26) CHƯA ghép mã – admin ghép tay #2 #3 #4 #8 #10 #11 với GH98-50004A nhưng sót #9 (mã có KH cả 2 ca ngày 01/12).
**Nội dung** (không đổi DB, Claude tự sửa): `PlanMatch.AutoMatch` thêm bước ghép khuôn chưa ghép, cùng Model + Item (bỏ dấu cách / _ / -) với khuôn đã ghép → cùng mã (Source auto, "Tự ghép (cùng Model + Item)"; bỏ qua mã đánh dấu Không phải hàng đúc); chạy mỗi lần đọc KHSX. Thử đọc-chỉ trên MES: đúng 1 cặp (#9 → GH98-50004A). `PlanNow` InPlan = có KH đúng ca hiện tại (trước đây có PO tuần cũng tính). `app.js`: máy chạy mã không có KH ca → nhãn cam **Ngoài KH ca** + % so với công suất 1 ca; dòng PO tuần thêm "thiếu N" khi PO chưa đạt; ô Tiến độ KH ca chỉ tính máy đúng KH.
**Kiểm tra**: 30 trang × 3 cỡ 0 lỗi; thẻ A-11 (MES_THU, ngoài KH ca đêm) nhãn vừa ô 1280 / 375. **ĐÃ CÀI 01/12 20:15** – log 20:15:16 "tự ghép 1 cặp", PlanItemMold có 184 → GH98-50004A. Quay lại: `Backup\2026-12-01s_ngoai_kh_ca_ghep_khuon_cung_loai_20261201_201507\Web` (+ xóa dòng PlanItemMold MoldId 184 nếu cần).

## 2026-12-01 (r) – Lý do dừng: tab Chưa gán theo ca + tab Lịch sử nhập (gói `2026-12-01r_nhat_ky_ly_do_dung`)
**Lý do**: anh Sơn: "Chưa gán lý do dừng theo ca" thành tab con của Nhập liệu lý do dừng; thêm tab lịch sử nhập lý do dừng. Anh duyệt phương án thêm bảng nhật ký.
**Nội dung**: `Database\61_NhatKyLyDoDung.sql` – bảng `dbo.DowntimeReasonLog` (Ts, UserName, Source manual/auto, MachineId, StartTime, EndTime, StopSec, Events, OldReason, OldMixed, NewReason, Note) + GRANT. `DowntimeLog.cs` (mới) ghi 1 dòng / máy mỗi lần gán, TRƯỚC câu UPDATE (lấy lý do cũ); gán lại y hệt thì bỏ qua; gọi ở `Api.SetReason` (tay) và `DowntimeAuto` (tự động); không ghi phần "tự nối". API `GET /api/downtime/log` (machine, from, to, source; TOP 5000). `app.js`: trang Lý do dừng 3 tab (Nhập lý do dừng · Chưa gán theo ca – chỉ hiện khi có quyền trang dtshift · Lịch sử nhập); trang `dtshift` ẩn khỏi menu, `#dtshift` chuyển sang `#downtime?tab=shift`. `huongdan.html` mục Lý do dừng.
**Kiểm tra**: MES_THU – gán 3 sự kiện → 2 dòng (A-04, A-14); gán lại y hệt → không ghi; đổi BAOTRI → CHATLUONG → ghi lý do cũ; 1366 / 375 không cuộn ngang; 30 trang × 3 cỡ 0 lỗi (bớt 1 trang vì dtshift không còn trên menu). **ĐÃ CÀI 01/12 19:21** – bảng nằm đúng DB MES. Nhật ký chỉ có từ lúc cài. Quay lại: `Backup\2026-12-01r_nhat_ky_ly_do_dung_20261201_192117\Web` (bảng để nguyên vô hại).

## 2026-12-01 (q) – Nhập shot: ảnh vùng số OCR ngay trên ô nhập (gói `2026-12-01q_anh_ocr_tren_o_nhap_shot`)
**Lý do**: anh Sơn (ảnh chụp điện thoại): hộp Đọc kiểm tra bộ đếm – bàn phím che ảnh vùng số OCR nằm cuối hộp, không đối chiếu được khi gõ số.
**Nội dung** (chỉ `app.js`, Claude tự sửa): `pick.anaEl` (ảnh vùng số + kết quả OCR + Khoanh vùng số / Đọc lại OCR) đặt trước ô "Số đếm shot" trong hộp Đọc kiểm tra / Ghi bảo dưỡng và trước ô số đếm khi lắp / tháo khuôn; focus ô nhập → `scrollIntoView` ảnh lên đầu.
**Kiểm tra**: 375 × 420 (giả lập bàn phím mở): ảnh 94–236 px, ô nhập 275–317 px – cùng thấy; 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 01/12 18:56**. Quay lại: `Backup\2026-12-01q_anh_ocr_tren_o_nhap_shot_20261201_185635\Web`.

## 2026-12-01 (p) – Thẻ máy: SX / KH ca cùng cỡ chữ + % (gói `2026-12-01p_sx_kh_ca_phan_tram`)
**Lý do**: anh Sơn: ô kế hoạch và thực tế thêm %, kế hoạch to như thực tế.
**Nội dung** (chỉ giao diện, Claude tự sửa): ô `.cplan` nhãn "SX / KH ca <%>" (% tô xanh / cam theo thời gian ca), số "đã SX / KH" cùng cỡ 15 px (điện thoại 12,5 px, ô chiếm cả dòng); nhãn các ô trên thẻ không xuống dòng. Số dài nhất "18.288 / 21.600" vừa ô ở 1366 / 1280 / 375, thẻ 140 px / 106 px.
**Kiểm tra**: 31 trang × 3 cỡ 0 lỗi; 0 Edge / 0 thư mục tạm sót. **ĐÃ CÀI 01/12 18:42**. Quay lại: `Backup\2026-12-01p_sx_kh_ca_phan_tram_20261201_184250\Web`.

## 2026-12-01 (o) – Tổng quan: bỏ Shot item, máy chạy chưa có khuôn màu tím (gói `2026-12-01o_bo_shot_item_may_chua_khuon`)
**Lý do**: anh Sơn: bỏ mục Shot item; máy nào không có khuôn mà chạy thì báo màu khác.
**Nội dung** (chỉ `app.js` + `huongdan.html`, Claude tự sửa): thẻ máy còn 3 ô KH ca · Chu kỳ · OEE; trạng thái Chạy mà `MoldCode` trống → thanh tiêu đề tím `var(--nomold, #7c3aed)` + title "Máy đang chạy nhưng chưa khai báo khuôn". Màn Hoạt động máy vẫn giữ Shot item.
**Kiểm tra**: 8099 – A-09, A-10 (chạy, chưa khai báo khuôn) màu tím; thẻ 140 px / 106 px; 31 trang × 3 cỡ 0 lỗi; 0 Edge / 0 thư mục tạm sót. **ĐÃ CÀI 01/12 18:29**. Quay lại: `Backup\2026-12-01o_bo_shot_item_may_chua_khuon_20261201_182947\Web`.

## 2026-12-01 (n) – Đã SX / KH ca hiển thị theo từng máy, dạng số lượng (gói `2026-12-01n_sx_kh_ca_tung_may`)
**Lý do**: anh Sơn: đã SX / KH cần ở mỗi máy (không phải ô chung), hiển thị số lượng chứ không phải %.
**Nội dung** (không đổi DB, Claude tự sửa): thẻ máy ô `.cplan` – nhãn "KH <KH ca của máy>", số lớn = đã SX của máy trong ca (xanh ≥ 90% thời gian ca đã trôi, cam = chậm; rê chuột xem mã + %); dòng cuối "PO tuần lũy kế/PO" của mã đang chạy; bỏ ô chung "Đã SX / PO tuần" (ô "Tiến độ KH ca" giữ). CSS `.tile .cells .cplan { flex: 1.1 }` + nowrap – đã đo số dài nhất (KH 21.600 / 18.288): thẻ 140 px ở 1366 và 1280, 106 px ở 375, không nhãn nào xuống dòng.
**Kèm**: `KiemTra.mjs` tắt mọi msedge theo tên profile (taskkill /T theo PID vẫn sót 8 tiến trình/lần) – chạy xong 0 Edge, 0 thư mục `mesthu-*`.
**Kiểm tra**: 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 01/12 17:30**. Quay lại: `Backup\2026-12-01n_sx_kh_ca_tung_may_20261201_173007\Web`.

## 2026-12-01 (m) – Tổng quan: Đã SX / PO tuần (gói `2026-12-01m_tong_quan_po_tuan`)
**Lý do**: anh Sơn yêu cầu Tổng quan xưởng hiển thị thêm đã sản xuất / PO tuần, không phá vỡ bố cục.
**Nội dung** (không đổi DB, Claude tự sửa ~30 dòng): `PlanWeek.Days(from, to, cumOut)` trả lũy kế tuần; `/api/overview/plan` thêm `PoWeek`, `WeekProd` theo máy và `poWeek`, `weekProd` toàn xưởng (Σ min(lũy kế, PO)). `app.js`: ô tổng **Đã SX / PO tuần** (%, rê chuột xem số); dòng cuối thẻ máy (Chạy / Dừng) đầu dòng "PO tuần lũy kế / PO". Chiều cao thẻ không đổi (140 px / 106 px), không cuộn ngang.
**Kèm**: `CongCu\MayChuThu\KiemTra.mjs` tắt Edge bằng `taskkill /T` + xóa profile có thử lại (trước đó sót 424 tiến trình Edge ~19,8 GB RAM, 60 thư mục `mesthu-*` 22 GB – đã dọn, ổ C từ 11,6 lên 36,4 GB trống).
**Kiểm tra**: 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 01/12 16:24**. Quay lại: `Backup\2026-12-01m_tong_quan_po_tuan_20261201_162404\Web`.

## 2026-12-01 (l) – Lọc mã Injection, Tiến độ ca, KH ca trên Tổng quan (gói `2026-12-01l_tien_do_ca_loc_injection`)
**Lý do**: anh Sơn: chỉ mã có cột Công đoạn chứa Injection là hàng của xưởng; trang Tiến độ thêm tiến độ ca, bỏ thanh cuộn ngang; Tổng quan hiện tiến độ máy theo ca, bỏ số shot ca.
**Nội dung** (không đổi DB): `PlanShift.cs` lọc cột "Công đoạn" (trống → giữ; không chứa "injection" → bỏ cả KH ca và PO) – file hiện tại bỏ 100 mã (Spindle / Spindle In), PO tuần còn 29 mã (4 mã U71X là Spindle). `PlanNow.cs` (mới) – `GET /api/overview/plan`: ca hiện tại (WorkCalendar), mỗi máy: mã đang chạy (khai báo Mã chạy → 1 ứng viên → mã có KH ca lớn nhất, Estimated khi đoán), Capa = 1 day working ÷ 2, Parts = shot × cavity khuôn đang lắp trong ca, `elapsed`. `app.js`: Tổng quan – ô **KH ca** (%) thay Shot ca (xanh khi ≥ 90% thời gian ca đã trôi), ô tổng **Tiến độ KH ca** thay Shot ca hiện tại; Tiến độ → Theo ngày – cột Tiến độ ca (chỉ ngày của ca hiện tại) + Tiến độ ngày, gộp Sản phẩm (Item / Model · Màu), mỗi ca "TT / KH", PO tuần "Lũy kế / PO + thiếu" (class `.pgday` trong app.css). `huongdan.html` mục 4, 14.
**Kiểm tra**: 8099 – bảng Tiến độ không cuộn ngang ở 1366 và 1280; 31 trang × 3 cỡ 0 lỗi; câu SQL PlanNow chạy đọc-chỉ trên MES ca ngày 01/12 (B-01 18.288 / 21.600, B-04 7.232 / 11.108). **ĐÃ CÀI 01/12 15:40**. Quay lại: `Backup\2026-12-01l_tien_do_ca_loc_injection_20261201_153956\Web`.

## 2026-12-01 (k) – PO tuần (cột PO WEEK SHORT) + Đạt KH ở OEE theo ca (gói `2026-12-01k_po_tuan_dat_kh`)
**Lý do**: anh Sơn yêu cầu đưa cột PO WEEK SHORT (sheet Lệnh SX, ô GQ6 – tổng PO tuần Thứ 7 → Thứ 6, công thức INDEX từ DELIVERY PLAN) vào kế hoạch + lượng hàng 1 ca để tính OEE. Anh chọn: giữ KH ca từ ma trận máy + thêm PO tuần; thêm chỉ số Đạt KH (không đổi công thức OEE); duyệt schema.
**Nội dung**: `Database\60_PoTuan.sql` – bảng `dbo.PlanWeekPo (WeekStart Thứ 7, ItemCode, PoQty, …)`; `fn_PlanShiftProgress` thêm dòng ảo cho mã có PO ở ca không xếp máy (PlanQty 0, để cộng lũy kế) và cột `PoOnly` (cả tuần chưa xếp máy), `WeekStart`, `PoWeek`; ShiftWin lấy từ `dbo.Shift` Active. `PlanShift.cs` đọc cột PO (tuần = Thứ 7 ≤ hôm nay lúc đọc). `PlanWeek.cs` (mới): lũy kế tuần, Còn thiếu PO, KH ca tự chia = CEILING(PO còn thiếu ÷ số ca làm việc còn lại trong tuần theo `WorkCalendar`) cho mã PoOnly; API `GET /api/oee/plan`. `app.js`: Tiến độ → Theo ngày thêm PO tuần / Lũy kế tuần / Còn thiếu PO (≈ cho KH tự chia); OEE theo ca thêm KH ca, TT theo KH, Đạt KH. `huongdan.html` mục 13, 14.
**Kiểm tra**: MES_THU + 8099 (33 mã PO, U71X tự chia 1.965 / 2.246 đúng công thức), 31 trang × 3 cỡ 0 lỗi, bấm tay Tiến độ + OEE. Bản thật: log 15:10:09 "PO tuần 33 mã"; ca ngày 28/11 TT theo KH 82.582 / KH 102.586. **ĐÃ CÀI 01/12 15:10**. Quay lại: `Backup\2026-12-01k_po_tuan_dat_kh_20261201_151000\Web` (bảng PlanWeekPo để nguyên vô hại; hàm cũ ở `59_MaDangChay.sql`).
**Giới hạn**: tuần lấy theo ngày đọc file – file chưa cập nhật PO tuần mới vào sáng Thứ 7 thì PO tuần cũ ghi tạm vào tuần mới tới lần lưu file kế tiếp. Mã PoOnly dùng chung khuôn với mã có KH chỉ được tính sản lượng khi khai báo Mã chạy.

## 2026-12-01 (j) – AI OCR: giảm token ảnh (mediaResolution medium), model mặc định lite (gói `2026-12-01j_ocr_giam_token_anh`)
**Lý do**: anh Sơn yêu cầu tối ưu thêm chi phí gọi API và hỏi phương án OCR local.
**Đo 14 ảnh bộ đếm thật (8099)**: 3-flash·high (đang dùng) đúng 12/14, 1.403 token vào, 2,0 s · 3-flash·medium 13/14, 830 tok · 3-flash·low 12/14, 567 tok · lite·high 12/14 · **lite·medium 14/14, 830 tok, 1,5 s** · lite·low 12/14. Windows OCR (offline, có sẵn) trên ảnh cắt vùng số: đúng 3/14 – không dùng một mình được.
**Nội dung** (không đổi DB): `MoldTagOcr.cs` gửi `generationConfig.mediaResolution` theo `moldOcrMediaRes` (mặc định `medium`, −41% token vào); mặc định `moldOcrModel` = `gemini-3.1-flash-lite-preview`, dự phòng `gemini-3-flash-preview,gemini-3.1-flash-lite-preview,gemini-3.8-flash`; `huongdan.html` mục 7. Kiểm tra 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 01/12 14:24**. Bản thật đang ghi đè model = `gemini-3-flash-preview` trong Cài đặt OCR (giữ nguyên tới khi Quản trị đổi). Quay lại: `Backup\2026-12-01j_ocr_giam_token_anh_20261201_142444\Web`.

## 2026-12-01 (i) – AI OCR: đánh dấu API key trả phí, theo dõi chi phí + trần chi tiêu tháng (gói `2026-12-01i_ocr_key_tra_phi_chi_phi`)
**Lý do**: anh Sơn đã bật thanh toán cho API key Gemini; chọn 2 chức năng: đánh dấu key trả phí, theo dõi chi phí + trần chi tiêu.
**Nội dung** (không đổi DB): `MoldTagOcr.cs` – `OcrKey.Paid`; cặp của key trả phí xếp trước, không áp hạn mức ngày / chừa / lượt mỗi phút; đọc `usageMetadata` (prompt + candidates + thoughts token) → ước tính USD theo `moldOcrPriceIn` (0,5) / `moldOcrPriceOut` (3) USD / 1 triệu token, cộng theo tháng giờ Pacific trong WebSetting `OcrUsage`; tổng tháng ≥ `moldOcrBudgetUsd` (5 USD, 0 = không giới hạn) → bỏ key trả phí, chỉ dùng key miễn phí tới tháng sau; tích "trả phí" thì xóa dấu hết hạn mức hôm nay của key. `app.js` hộp **Cài đặt khóa OCR**: ô "Đã bật thanh toán", nhãn Trả phí / Miễn phí, lượt + chi phí từng key, dòng chi phí tháng / hôm nay / token (đỏ khi chạm trần); `huongdan.html` mục 7.
**Kiểm tra (8099)**: đánh dấu trả phí → OCR đọc 186.221 bằng model chính 3,2 s, 1.367 + 62 token ≈ 0,0009 USD/ảnh, cộng đúng vào chi phí tháng / hôm nay; bỏ đánh dấu OK; 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 01/12 13:57**. Quay lại: `Backup\2026-12-01i_ocr_key_tra_phi_chi_phi_20261201_135706\Web`.
**Việc của Quản trị**: bản thật chưa đánh dấu key nào là trả phí – vào Cài đặt khóa OCR tích "Đã bật thanh toán" cho key đã bật billing.

## 2026-12-01 (h) – AI OCR: xoay vòng key × model theo hạn mức, nhiều API key (gói `2026-12-01h_ocr_xoay_vong_nhieu_key`)
**Lý do**: anh Sơn không bật thanh toán Gemini; yêu cầu tự đổi model lần lượt khi gần hết hạn mức và cho thêm nhiều API key để hoán đổi.
**Nội dung** (không đổi DB – dùng dbo.WebSetting): `MoldTagOcr.cs` – nhiều key (WebSetting `MoldOcrKey` DPAPI, JSON danh sách, key cũ tự thành "Key 1"); lớp `OcrQuota` đếm lượt mỗi key × model theo ngày giờ Pacific (lưu `OcrUsage`, khởi động lại không mất), thứ tự: model chính trên từng key → model dự phòng; còn ≤ `moldOcrReserve` (2) thì chuyển cặp, đủ `moldOcrRpm` (5)/phút thì tạm dùng cặp khác, hết mọi cặp mới dùng phần chừa; Google 429 theo ngày → khóa cặp tới 0h Pacific, theo phút → nghỉ 60 s; key hỏng (400/403) → nghỉ 10 phút; model 404 → bỏ hôm nay; 503/502/mất kết nối → nghỉ 60 s, thử cặp khác; model không nhận `thinkingLevel minimal` → gửi lại `low`. SysSettings `moldOcrDailyLimit` (20), `moldOcrReserve` (2), `moldOcrRpm` (5); dự phòng mặc định `gemini-3.1-flash-lite-preview,gemini-3.8-flash` (`gemini-2.5-flash` Google báo 404 "no longer available to new users"). `app.js` hộp **Cài đặt khóa OCR**: danh sách key (nhãn + 4 ký tự cuối, lượt đã dùng hôm nay từng model), Thêm / Xóa key; `huongdan.html` mục 7.
**Kiểm tra (8099, hạn mức thử 2 / chừa 1)**: lượt 1 model chính → lượt 2 tự sang lite; key giả → 3 cặp "nghỉ"; thêm key trùng bị chặn; xóa key OK; 2.5-flash 404 → bỏ qua; 3.8-flash 503 / mất kết nối → nghỉ, dùng phần chừa của model chính, đọc được; 31 trang × 3 cỡ 0 lỗi; hộp cài đặt hiển thị đúng. **ĐÃ CÀI 01/12 13:37**. Quay lại: `Backup\2026-12-01h_ocr_xoay_vong_nhieu_key_20261201_133731\Web`.
**Lưu ý**: hạn mức Google tính theo **project**, không theo key – nhiều key trong cùng 1 project dùng chung hạn mức. Gom nhiều project miễn phí để vượt hạn mức có thể trái điều khoản Google API (nguy cơ khóa key).

## 2026-12-01 (g) – AI OCR bộ đếm: model dự phòng khi hết hạn mức, log thời gian, cảnh báo số đáng ngờ (gói `2026-12-01g_ocr_du_phong_canh_bao_so`)
**Lý do**: anh Sơn yêu cầu kiểm tra AI OCR shot khuôn (thời gian phản hồi, vài số phải sửa). Kết quả 30/11–01/12: 14 lần OCR, đúng 11, sai 3 (#146 6.748 → 67.489 và #158 18.622 → 186.221 bỏ chữ số cuối; #139 ảnh LCD mờ 69.413 → 69.919) – cả 3 công nhân sửa trước khi ghi, DB không có số sai. Từ 07:10 01/12 Google trả 429: `generate_content_free_tier_requests, limit: 20, model: gemini-3-flash` (gói miễn phí 20 lượt/ngày/model, hồi lúc 0h Pacific ≈ 15:00 VN) → công nhân phải nhập tay.
**Nội dung** (không đổi DB): `MoldTagOcr.cs` `RecognizeLogged` – 429 → thử lần lượt `moldOcrFallbackModels` (mặc định `gemini-3.1-flash-lite-preview,gemini-2.5-flash`, model vừa 429 bỏ qua 60 s), log `web_*.log` mỗi lần OCR (ms, model, lỗi 429 đầy đủ), hết cả → 429 "AI đọc ảnh đã hết hạn mức…"; prompt bắt đọc đủ mọi chữ số (kể cả bánh số cuối đang lăn); `gemini-2.5-flash` tắt suy luận; API OCR nhận `moldId` → cảnh báo `warn` khi thiếu chữ số (`moldOcrDigits`, mặc định 7), nhỏ hơn số đọc trước, hoặc lệch ước tính quá ngưỡng `moldDevShots`/`moldDevPct`; `app.js` có cảnh báo thì không tự điền, hiện thời gian đọc + model; `huongdan.html` mục 7.
**Kiểm tra**: MSBuild cả solution 0 lỗi, `node --check` OK; 31 trang × 3 cỡ 0 lỗi; 8099: model chính 429 → dự phòng lite đọc 5 ảnh 1,9–4,1 s, đọc đúng 2 ảnh trước bị mất số (67.489, 186.221); bấm thử chụp ảnh → hiện "AI đọc … – nghi sai … · 3.2 giây", không tự điền; áp 3 quy tắc lên 14 lần OCR thật: bắt cả 3 lần sai, chỉ cảnh báo thêm #141 (bộ đếm khuôn SM-X526B #8 đứng yên – cũng đang chờ xác nhận). **ĐÃ CÀI 01/12 12:27**. Quay lại: `Backup\2026-12-01g_ocr_du_phong_canh_bao_so_20261201_122707\Web`.
**Còn lại**: hạn mức miễn phí vẫn nhỏ (20 lượt/ngày/model × 3 model) – nên bật thanh toán (Tier 1) cho project Google AI Studio của key và đặt hạn mức chi tiêu.

## 2026-12-01 (f) – Shot khuôn: tab "Lịch sử nhập" (ảnh, thời gian, người nhập, số shot, nhập tay / AI OCR) (gói `2026-12-01f_lich_su_nhap_shot_khuon`)
**Lý do**: anh Sơn yêu cầu trang lưu lịch sử nhập shot khuôn kèm ảnh, thời gian, người nhập, số shot, nhập tay hay AI tự OCR. Anh Sơn chọn: tab thứ 3 trong Shot khuôn, nguồn nhập 3 loại, có nút Xóa, hiện mọi dòng (lọc được).
**Nội dung** (không đổi DB): `MoldShot.cs` API `GET /api/moldshot/log?days=N` (mọi khuôn, ≤ 3000 dòng; nguồn tính từ `Geo.ocrValue` mà OCR đã lưu từ 30/11: `ai` = giữ nguyên số AI, `ai_edit` = AI đọc X → người sửa Y, `manual` = nhập tay, `none` = không có số); `app.js` `entryTabs` nhận tab phụ, trang Shot khuôn thêm tab **🕘 Lịch sử nhập** (ảnh thu nhỏ bấm phóng to kèm ảnh cắt vùng số, cột trái lọc theo nguồn, chip AI OCR / Nhập tay / Có ảnh / Chờ xác nhận, Hôm nay…1 năm, Xuất CSV, Xóa theo quyền như lịch sử từng khuôn; `#moldshot?tab=log` mở thẳng tab); `huongdan.html` mục 7.
**Kiểm tra**: MSBuild 0 lỗi, `node --check` OK; 31 trang × 3 cỡ 0 lỗi; bấm thử tay trên 8099: tab hiện 108 lần / 7 ngày, lọc nguồn, Xóa 1 lần đọc → 107 và tự tải lại, cỡ điện thoại hiện dòng tóm tắt + ảnh. Câu SQL chạy trên `MES` thật phân loại đúng (vd #152 = AI OCR). **ĐÃ CÀI 01/12 11:39**. Quay lại: `Backup\2026-12-01f_lich_su_nhap_shot_khuon_20261201_113928\Web`.

## 2026-12-01 (e) – Hướng dẫn mục 14: đọc KHSX ngay khi lưu + định kỳ 5 phút (gói `2026-12-01e_huong_dan_doc_lai_khsx`)
**Nội dung**: `huongdan.html` mục 14. **ĐÃ CÀI 01/12**, kiểm tra 31 trang × 3 cỡ 0 lỗi (chạy bù ngay sau khi cài).

## 2026-12-01 (d) – Đọc lại file KHSX định kỳ (gói `2026-12-01d_doc_lai_khsx_dinh_ky`)
**Lý do**: anh Sơn yêu cầu MES đọc lại file KHSX theo thời gian (vd 5 phút). **Nội dung**: `SysSettings` thêm `khsxReloadMin` (nhóm Kế hoạch sản xuất, mặc định 5 phút, 0 = tắt); `Plan.cs` bộ hẹn giờ 10 giây: file đổi → đọc ngay, quá N phút kể từ lần đọc trước → đọc lại toàn bộ + tự ghép khuôn; đọc lại không đổi kết quả thì không ghi log. **Kiểm tra**: `/api/system/settings` có khoá mới; 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 01/12**. Quay lại: cài lại `MesWeb.exe` gói 12-01c. **Tỉ lệ ghép khuôn lúc này**: 66/73 mã (6 tự động, 60 admin ghép tay), 24/24 mã có KH từ hôm nay đã ghép; 7 mã chưa ghép đều là RUBBER FOOT / RUBBER POSITION / BRACKET X526 chỉ có KH đã qua; 32 khuôn ghép từ 2 mã trở lên.

## 2026-12-01 (c) – 1 khuôn chạy nhiều mã / nhiều màu: khai báo mã đang chạy, chia sản lượng không đếm trùng (gói `2026-12-01c_ma_dang_chay_khuon_nhieu_ma`)
**Lý do**: khuôn ghép nhiều mã (vd khuôn 207, 209: cùng item, màu GRAY / GREEN) thì shot bị cộng cho mọi mã ở Tiến độ sản xuất. Anh Sơn chọn **cách C** + duyệt schema: có khai báo mã đang chạy thì tính theo khai báo, chưa khai báo thì chia theo tỉ lệ KH các mã trong ca (dấu ≈); khai báo ở cả tab Theo ngày và sau khi ghi lắp khuôn; quyền Tổ trưởng trở lên.
**Nội dung**: `Database\59_MaDangChay.sql` (bảng `dbo.MachineItemRun`, `fn_PlanShiftProgress` thêm cột `Estimated`, `SharedMold`); `PlanRun.cs` API `/api/runitem`; `app.js` nút **Mã chạy** (cả điện thoại), dấu ≈, hỏi mã sau khi lắp khuôn ghép nhiều mã; `huongdan.html` mục 14.
**Kiểm tra (MES_THU)**: khuôn không dùng chung – kết quả cũ/mới trùng khớp 30/30 dòng; khuôn dùng chung chưa khai báo 3689 + 923 = 4612 (chia theo KH 6063 : 1516); có khai báo → đúng mã, tổng vẫn 4612, Estimated = 0; SQL 59 chạy 2 lần không lỗi; `99_SelfTest` TẤT CẢ ĐỀU ĐÚNG; 31 trang × 3 cỡ 0 lỗi; bấm thử Mã chạy → Lưu → mở lại thấy khai báo → Xóa. Lần cài đầu lỗi vì file SQL có 2 BOM (chưa thay gì), đã sửa. **ĐÃ CÀI 01/12 09:48, THÀNH CÔNG**. Quay lại: `Backup\2026-12-01a_ma_dang_chay_khuon_nhieu_ma_20261201_094831\Web` (hàm SQL cũ ở `58_KeHoachTheoCa.sql`).

## 2026-12-01 (b) – Cài đặt hệ thống: số tem sau mã tài sản trên QR khuôn (gói `2026-12-01b_cai_dat_so_tem_qr_khuon`)
**Nội dung**: `SysSettings` thêm `qrMoldSuffix` (nhóm Khuôn & điều kiện đúc, mặc định `01,02,…,09`, ghi `0` = tắt); `Qr.cs` FindMold đọc danh sách này thay cho "01…09" cố định. **Kiểm tra**: máy chủ thử J3668802 → MAIN#1, J3668810 không khớp, `/api/system/settings` có khoá mới; 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 01/12**. Quay lại: cài lại `MesWeb.exe` gói 12-01a.

## 2026-12-01 (a) – QR khuôn nhận số tem 01…09, trả lại mã tài sản J cho 4 khuôn (gói `2026-12-01a_qr_khuon_so_tem`)
**Lý do**: quét QR J4099701 báo chưa gán. Nguyên nhân: 27/11 và 30/11 quét nhầm tem CSC (mã khuôn của khách) rồi bấm thay, mã J của 4 khuôn bị ghi đè. **Dữ liệu (anh Sơn duyệt 01/12)**: trả lại AssetCode MAIN#3 J40997, MAIN#5 J40999, COVER_SUB UB CONN#4 J41023, S948U COVER_S-PEN#14 J31654 (có AuditLog). **Code**: `Qr.cs` FindMold bỏ 2 số cuối "01"…"09" khi không khớp nguyên mã. **Kiểm tra**: máy chủ thử J3668801/02 → MAIN#1, J3668810 không khớp; 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 01/12**. Quay lại: chép `MesWeb.exe` gói trước.

## 2026-11-30 (w) – Hướng dẫn mục 14 Tiến độ sản xuất theo KHSX Lệnh SX (gói `2026-11-30w_huong_dan_khsx_lenh_sx`)
**Nội dung**: `huongdan.html` mục 14: thư mục chia sẻ `\mes-server\KHSX`, nhóm ghi `MES_KHSX_Ghi`, công thức KH ca, tab Theo ngày / Ghép khuôn / Danh sách KHSX. **ĐÃ CÀI 30/11 22:24, THÀNH CÔNG** (kiểm tra guide + progress 3 cỡ 0 lỗi).

## 2026-11-30 (v) – KHSX đọc sheet Lệnh SX từ thư mục chia sẻ, tiến độ theo ngày / ca, ghép mã hàng ↔ khuôn (gói `2026-11-30v_khsx_lenh_sx_theo_ca`)
**Lý do**: Anh Sơn gửi file mẫu `Kế hoạch 2026 V1.xlsx`; yêu cầu thư mục share để cập nhật KHSX liên tục, MES đọc liên tục. Anh duyệt: nguồn sheet **Lệnh SX** (KH ca = 1 day working ÷ 2 × số máy ở ô ca), so **theo từng ngày**, tự ghép Code ↔ khuôn theo Vendor/Model/Item, mã chưa chắc thì **hiện để xác nhận**, đọc **file mới nhất** trong thư mục, chỉ **tài khoản cụ thể** được sửa.
**Server**: thư mục `D:\MES_KHSX`, share `KHSX` (Everyone đọc, nhóm cục bộ `MES_KHSX_Ghi` + Administrators sửa), chép sẵn file mẫu; cài đặt hệ thống `khsxFile = D:\MES_KHSX`.
**Nội dung**: SQL `58_KeHoachTheoCa` (bảng `PlanShift`, `PlanItemMold`, hàm `fn_PlanShiftProgress(@d)`); `PlanShift.cs` (đọc luồng XmlReader sheet Lệnh SX ±45 ngày, bỏ cột "Thực tế sản xuất", mã lặp cộng dồn, ghi bằng SqlBulkCopy trong transaction); `PlanMatch.cs` (tự ghép, gợi ý, API `/api/plan/shift`, `/api/plan/match`); `Plan.cs` (thư mục → file .xlsx mới nhất, ưu tiên Lệnh SX); `app.js` trang Tiến độ 3 tab. Hydrogen viết SQL/2 file C#/2 phần UI (chạy nền, 69–158 s/lượt); Claude tự sửa phần nối `Plan.cs`, ngưỡng gợi ý, icon, cột Item.
**Đã kiểm tra** (MES_THU 8099): đọc file thật 0,3 s → 1119 dòng KH ca, 73 mã; tự ghép 6 mã đúng; số thực tế ca đêm 28/11 mã 410000370 = 4612 khớp truy vấn SQL độc lập; luồng Ghép → tab Ghép khuôn → hộp thoại → Lưu đúng (đã hoàn tác dữ liệu thử); SQL 58 chạy 2 lần; `99_SelfTest` TẤT CẢ ĐỀU ĐÚNG; `KiemTra.mjs` 31 trang × 3 cỡ 0 lỗi. **ĐÃ CÀI 30/11 22:21, THÀNH CÔNG** – bản thật đọc lúc 22:22:45: 1119 dòng, 73 mã, tự ghép 6 mã.
**Còn lại**: 67 mã cần xác nhận ghép khuôn ở tab Ghép khuôn; tạo tài khoản Windows cho người sửa KHSX và thêm vào nhóm `MES_KHSX_Ghi` (anh tự đặt mật khẩu).

## 2026-11-30 (u) – OEE theo ca: nút quay lại hết 2 mũi tên (gói `2026-11-30u_oee_nut_quay_lai`)
**Nội dung**: `app.js` `pageOee` – nhãn '← Tất cả ca' → 'Tất cả ca'. Hydrogen sửa ở chế độ chạy nền (`CongCu\Hydrogen\GiaoViec.bat`, model medium, 27 giây – lượt thử công cụ tăng tốc giao việc).
**Đã kiểm tra**: `node --check` đạt; `KiemTra.mjs --trang=oee` 3 cỡ 0 lỗi (chạy **sau** khi cài do lệnh kiểm tra trước khi cài gọi sai đường dẫn – đã ghi bài học vào skill). **ĐÃ CÀI 30/11 21:31, THÀNH CÔNG** (sao lưu `Backup\2026-11-30u_oee_nut_quay_lai_20261130_213119`).

## 2026-11-30 (t) – Trang Phân quyền & tính năng xem được trên điện thoại (gói `2026-11-30t_phan_quyen_dien_thoai`)
**Lý do**: Trên điện thoại bảng phân quyền thành một cột ô tích không có tên vai trò – không đọc được.
**Nội dung**: `app.js` – `pageAccess` thêm `drawCards` (≤ 760px: mỗi chức năng 1 thẻ, công tắc Bật/Tắt, ô tích Xem / Nhập-sửa ghi tên vai trò, Cấp riêng); `app.css` – `.acc-m`, `.acc-t`, `.acc-card`… Máy tính / máy tính bảng giữ bảng cũ.
**Đã kiểm tra** (máy chủ thử 8099): `KiemTra.mjs` 31 trang × 3 cỡ 0 lỗi; thử tay 375×812 tích/bỏ Xem, Sửa tự tích Xem, bỏ Xem tự bỏ Sửa, tắt chức năng khóa ô tích, hộp cấp quyền theo người. **ĐÃ CÀI 30/11 21:18, THÀNH CÔNG** (tự cài: chỉ Web; sao lưu `Backup\2026-11-30t_phan_quyen_dien_thoai_20261130_211802`).

## 2026-11-30 (s) – Cập nhật Hướng dẫn sử dụng: lý do dừng tự gán, báo cáo chưa gán theo ca, Tiến độ sản xuất (gói `2026-11-30s_huong_dan_ly_do_dung_tien_do`)
**Nội dung**: `src\MesWeb\wwwroot\huongdan.html` – mục 5 (ngưỡng 15 phút, số đỏ theo ca hiện tại, các quy tắc tự gán, mục con *Báo cáo chưa gán lý do theo ca* kèm 2 ảnh), mục 9 (5 → 15 phút), mục mới 14 *Tiến độ sản xuất (KHSX)*.
**Đã kiểm tra**: `KiemTra.mjs --trang=guide` 3 cỡ 0 lỗi, ảnh hiển thị đúng. **ĐÃ CÀI 30/11, THÀNH CÔNG** (tự cài: chỉ Web; sao lưu `Backup/2026-11-30s_huong_dan_ly_do_dung_tien_do_20261130_210245`).

## 2026-11-30 (r) – Dừng ≥ 24 giờ tự gán Không có KHSX; chỉ nhắc lý do của ca hiện tại; báo cáo chưa gán lý do theo ca (gói `2026-11-30r_ly_do_dung_theo_ca`)
**Lý do**: Anh Sơn duyệt quy tắc dừng liên tục ≥ 24 giờ → Không có KHSX; lần dừng chưa gán của ca trước không hiện cho ca sau; cần báo cáo các lần chưa gán theo ca.
**Nội dung**: `DowntimeAuto.cs` – quy tắc `dtAutoLongHours` (24 giờ) và 'cùng lần dừng' (lần dừng đã có đúng 1 lý do → đoạn còn trống nhận cùng lý do); `Api.cs` – `DtShiftFrom()` (cài đặt `dtPendingShiftOnly`), lọc số đỏ / danh sách chưa có lý do theo ca hiện tại, tách `DtGroupsQuery`, API `GET /api/downtime/unassigned`; `WorkCalendar.ShiftOf`; `Access.cs` – trang `dtshift`; `app.js` – trang *Chưa gán lý do theo ca* (Nhập liệu sản xuất), icon Tiến độ đổi `list-check`.
**Đã kiểm tra** (máy chủ thử `MES_THU` 8099): số lần chưa gán 8 ngày 86 → 72 (dừng ≥ 24 giờ 10 → 1); `KiemTra.mjs` 31 trang × 3 cỡ 0 lỗi; thử tay 1366 và 375: tổng theo ca, chi tiết, gán lý do → tự cập nhật; trang Lý do dừng chỉ còn lần dừng của ca hiện tại. **ĐÃ CÀI 30/11 20:51, THÀNH CÔNG** (tự cài: chỉ Web) – lần chạy đầu tự gán 392 sự kiện.
**Quay lại**: khôi phục `Web\` từ `Backup\2026-11-30r_ly_do_dung_theo_ca_20261130_205151`.

## 2026-11-30 (q) – Tự gán lý do dừng (giảm số lần nhập) + trang Tiến độ sản xuất (KHSX từ Excel mỗi 10 giây) (gói `2026-11-30q_ly_do_dung_tu_dong_tien_do_sx`)
**Lý do**: Máy không có KHSX / không chạy shot vẫn bị bắt nhập lý do dừng; cần xem số hàng đã chạy so với KHSX.
**Nội dung**: SQL `56_LyDoDungTuDong` (lý do DUNGNGAN, ngưỡng hỏi 15 phút), `57_KeHoachSanXuat` (bảng `ProductionPlan`, view `vw_PlanProgress`); `src\MesWeb\DowntimeAuto.cs` (mỗi 60s: kéo dài KHONGKH/BAOTRI/KHUONKH tới khi có shot; trọn trong lịch nghỉ → KHONGKH; không shot ±12h → KHONGKH; dừng < 15 phút → DUNGNGAN; không ghi đè lý do người nhập); `src\MesWeb\Plan.cs` (`/api/plan/*`, đọc file Excel `khsxFile` mỗi 10s); trang *Tiến độ sản xuất*; 7 cài đặt mới trong `SysSettings`.
**Đã kiểm tra** (máy chủ thử `MES_THU` 8099): dữ liệu 7 ngày số lần nhập tay 152 → 85; đọc file Excel mẫu (tiêu đề dòng 3, máy sai, SL sai, mã lặp, dòng xóa → Removed) đúng; 8 nghiệp vụ save/delete đúng; `99_SelfTest.sql` đạt; `ChayKiemTra.bat` 30 trang × 3 cỡ 0 lỗi (sau khi sửa thêm cuộn Shot theo giờ 768px). **ĐÃ CÀI 30/11 20:27, THÀNH CÔNG** – lần chạy đầu tự gán 2849 sự kiện tồn đọng.
**Quay lại**: khôi phục `Web\` từ `Backup\2026-11-30q_ly_do_dung_tu_dong_tien_do_sx_20261130_202732` (bảng/view mới để nguyên không ảnh hưởng).

## 2026-11-30 (p) – Shot theo giờ trên điện thoại: bảng tự cuộn trong khung, thanh cuộn ngang luôn thấy (gói `2026-11-30p_shot_theo_gio_cuon_dien_thoai`)
**Lý do**: Bộ kiểm tra giao diện mới (`CongCu\MayChuThu\ChayKiemTra.bat`) chạy toàn bộ 29 trang × 3 cỡ phát hiện lỗi **có từ trước**: *Shot theo giờ* ở 375×812 – bảng 37 máy × 24 giờ cao hơn màn hình, thanh cuộn ngang nằm tận đáy bảng (quy tắc giới hạn chiều cao 26/11 chỉ áp cho màn ≥ 761px).
**Nội dung**: `src\MesWeb\wwwroot\app.css` – thêm `@media (max-width: 760px) { .shmat .tablewrap { max-height: calc(100vh - 230px); } }`.
**Đã kiểm tra** (máy chủ thử `MES_THU` cổng 8099): `ChayKiemTra.bat --trang=shothour --anh` 3 cỡ 0 lỗi; thử tay qua Edge headless ở 375×812: khung bảng 582px vừa trong vùng cuộn 663px, vuốt ngang/dọc được, dòng giờ dính trên và cột máy dính trái, thanh cuộn ngang hiện; hồi quy nhóm Hiệu suất + Tổng quan (5 trang × 3 cỡ) 0 lỗi. **ĐÃ CÀI 30/11 18:34, THÀNH CÔNG** (tự cài: chỉ Web; sao lưu `Backup\2026-11-30p_shot_theo_gio_cuon_dien_thoai_20261130_183436`).
**Quay lại**: khôi phục `Web\wwwroot\app.css` từ `Backup\`.

## 2026-11-30 (o) – Sửa thanh cuộn ngang bảng Máy đúc bị khuất (Giám sát truyền thông) (gói `2026-11-30o_sua_cuon_ngang_truyen_thong`)
**Lý do**: Kiểm tra giao diện tự động trên **máy chủ thử** (`MES_THU` khôi phục từ `MES_20261130_0200.bak`, web thử `bin\ThuWeb` cổng `8099` `/nojobs`, tài khoản thử `claude_thu` chỉ có trong `MES_THU`) cho 12 trang đã đổi ở gói k–n, 3 cỡ 1366×768 / 768×1024 / 375×812: chỉ 1 lỗi – *Truyền thông → Máy đúc* ở 1366×768 thanh cuộn ngang bảng máy khuất dưới màn hình (quy tắc CSS cũ chỉ áp cho `.commbox > .tablewrap`).
**Nội dung**: `src\MesWeb\wwwroot\app.css` – thêm bộ chọn `.commbox .syscfg > .tablewrap` vào quy tắc giới hạn chiều cao (min-width 761px).
**Đã kiểm tra**: chạy lại `KiemTraGiaoDien.js` – 12 trang × 3 cỡ: **0 lỗi**; xem tay OEE theo ca (bấm ca → từng máy → Tất cả ca), Sao lưu (tìm "giu ngay" lọc 2/16 dòng), Menu & tiêu đề. **ĐÃ CÀI 30/11 17:52, THÀNH CÔNG** (tự cài: gói chỉ Web; sao lưu `Backup\2026-11-30o_sua_cuon_ngang_truyen_thong_20261130_175227`).
**Quay lại**: khôi phục `Web\wwwroot\app.css` từ `Backup\`.

## 2026-11-30 (n) – Nhóm Hệ thống theo mẫu Cài đặt hệ thống, đợt 3: Sao lưu, VPN, Menu & tiêu đề, Mẫu check sheet (gói `2026-11-30n_he_thong_khung_tim_kiem_dot3`)
**Lý do**: Hoàn tất chuẩn hoá nhóm Hệ thống (sau gói l, m). Các trang đợt này chủ yếu là biểu mẫu chia phần nên cột trái là **các phần của biểu mẫu**, tìm kiếm lọc **từng dòng cài đặt** – đúng kiểu trang *Cài đặt hệ thống*.
**Nội dung** (`src\MesWeb\wwwroot\app.js`, chỉ `Web\wwwroot\app.js`, không đổi C# / SQL / API / CSS):
- Thêm `sectionNav(page, o)` (sec = `{id, label, icon, el, items:[{els, text()}]}`; `o.st` giữ ô tìm + phần đang chọn qua các lần vẽ lại) và `bkFormSections(form, icons)` (tách `.bkform` theo `h3.bksec`, mỗi cặp label/`.bkrow` là 1 dòng; chuỗi tìm gồm chữ + placeholder + giá trị ô nhập, **không lấy ô mật khẩu**).
- `pageBackup`: tab *Cài đặt* = 4 phần (Lịch / Bản trên server / Mã hóa / Nơi lưu ngoài), 3 nút lên thanh trên, đổi loại nơi lưu thì lọc lại; tab *Lịch sử* = `navSearchPage` nhóm theo loại chạy; tab *Khôi phục* = 2 phần.
- `pageVpn`: phần Loại VPN và tài khoản / Kết quả kiểm tra (khi có) / Thiết bị trong mạng; 5 nút lên thanh trên.
- `pageMenuCfg`: mỗi nhóm menu là 1 phần, tìm lọc theo tên trang / tên ngắn; giữ vị trí cuộn + con trỏ khi bấm ▲▼ (scroller bắt đầu từ khung phải).
- `pageCheckSheetCfg`: danh sách mẫu nhóm theo đối tượng; chip Đang bật / Đang tắt / Có phiếu; trình soạn mẫu giữ nguyên.
- Code do Gemini 4 Hydrogen viết qua 6 đặc tả nhỏ; Claude review, thêm lại class `mcfg` cho khung Menu (giữ khoảng cách các nhóm).
**Đã kiểm tra**: `node --check` OK; Node + DOM giả lập: `sectionNav`/`bkFormSections` 8/8 (tách phần, lọc dòng theo chữ và giá trị ô nhập, không lộ mật khẩu, chọn phần, vẽ lại giữ trạng thái, ô trống), `navSearchPage` 9/9. Chưa xem trên trình duyệt. **ĐÃ CÀI 30/11 17:22, THÀNH CÔNG** (tự cài theo chỉ thị: gói chỉ Web, không SQL / Collector; sao lưu `Backup\2026-11-30n_he_thong_khung_tim_kiem_dot3_20261130_172247`).
**Quay lại**: khôi phục `Web\wwwroot\app.js` từ `Backup\`.

## 2026-11-30 (m) – Nhóm Hệ thống theo mẫu Cài đặt hệ thống, đợt 2: Thông báo, Giám sát truyền thông, Tải file (gói `2026-11-30m_he_thong_khung_tim_kiem_dot2`)
**Lý do**: Tiếp đợt 1 (gói l): áp dụng khung `navSearchPage` (tìm kiếm + chip nhanh + cột mục trái có số đếm) cho 3 trang tiếp theo của nhóm Hệ thống.
**Nội dung** (`src\MesWeb\wwwroot\app.js`, chỉ `Web\wwwroot\app.js`, không đổi C# / SQL / API / CSS):
- `navSearchPage`: thêm `o.before` (phần tử chèn giữa hàng chip và khung chính).
- `pageUpload`: nhóm Ảnh / File nén / Tài liệu / Khác (`upKind`); chip jpg / zip / pdf / xlsx; vùng kéo thả + hàng đợi tải lên đặt qua `before`; giữ nguyên tải lên, Xem / Tải về / Xóa.
- `pageNotify`: tab *Cài đặt* nhóm theo `d.group` (chip Đang bật / Đang tắt / Khẩn / Nhắc lại; giữ ô tìm khi lưu xong vẽ lại; bỏ dòng chữ hướng dẫn); tab *Nhật ký gửi* nhóm theo loại (chip Chưa hết / Lỗi gửi / Gửi thử, CSV các dòng đang hiện); tab *Thiết bị đã bật* nhóm theo vai trò (chip Android / iPhone / Windows / Lỗi).
- `pageComm`: tab *Máy đúc* nhóm theo sức khỏe (Kém / mất kết nối – Chú ý – Tốt); khung dựng 1 lần, tự làm mới 30 giây chỉ gọi `setRows` → giữ ô tìm, nhóm đang chọn, vị trí cuộn; phản hồi cũ về muộn sau khi đổi tab bị bỏ qua. Tab *Mất kết nối* nhóm theo máy (chip Đang mất / Từ 30 phút; Excel xuất các dòng đang hiện). Tab *Máy chủ* giữ nguyên.
- Code do Gemini 4 Hydrogen viết qua 5 đặc tả nhỏ; Claude review, đổi chip "Đang" → "Chưa hết" ở Nhật ký gửi (tránh khớp tiêu đề có chữ "đang").
**Đã kiểm tra**: `node --check` OK; kiểm thử logic `navSearchPage` Node + DOM giả lập 9/9 đạt (thêm 2 ca: `setRows` khi tự làm mới giữ nhóm đang chọn và ô tìm). Chưa xem trên trình duyệt. **ĐÃ CÀI 30/11 17:11, THÀNH CÔNG** (`CAP_NHAT.bat nogit`, sao lưu `Backup\2026-11-30m_he_thong_khung_tim_kiem_dot2_20261130_171139`, Web 200, `/app.js` phục vụ bản mới, MesWeb + InjectionCollector Running).
**Quay lại**: khôi phục `Web\wwwroot\app.js` từ `Backup\`.

## 2026-11-30 (l) – Nhóm Hệ thống theo mẫu Cài đặt hệ thống, đợt 1: Người dùng, Phân quyền, Nhật ký (gói `2026-11-30l_he_thong_khung_tim_kiem_dot1`)
**Lý do**: Anh Sơn yêu cầu các trang còn lại lấy giao diện trang *Cài đặt hệ thống* làm mẫu; ưu tiên nhóm Hệ thống, giữ **cột mục bên trái** và **tìm kiếm + chip nhanh**. Làm theo đợt, 2–3 trang / gói.
**Nội dung**:
- Frontend (`src\MesWeb\wwwroot\app.js`, chỉ `Web\wwwroot\app.js`, không đổi C# / SQL / API / CSS – dùng lại class `sysbar`, `sysqchips`, `syshchip`, `syslayout`, `sysnav`, `syscfg`):
  - Thêm `navSearchPage(page, o)`: khung dùng chung (`tools`, `chips`, `groups`, `groupOf`, `text`, `draw`) → trả `{ q, box, setRows, redraw }`. Tìm không dấu (`words`/`hasWords`), số đếm nhóm `khớp/tổng`, nhóm 0 kết quả mờ đi, gõ tìm khi nhóm đang chọn không còn kết quả thì về *Tất cả mục*, không khớp gì → nút *Hiện tất cả*.
  - `pageUsers`: nhóm theo vai trò; chip Đã khóa / Chờ đổi mật khẩu / VPN / Chưa đăng nhập (sửa: tài khoản không VPN không còn chữ "vpn" trong chuỗi tìm).
  - `pageAccess`: nhóm theo `HUBS` (mục menu); chip Đang tắt / Cấp riêng; lọc chỉ ẩn dòng, nút Lưu vẫn gửi toàn bộ chức năng.
  - `pageAudit`: bỏ `listPage`, nhóm theo `Action`; tìm kiếm phía trình duyệt trên tối đa 5000 dòng từ ngày đã chọn; CSV xuất các dòng đang hiện.
  - Code do Gemini 4 Hydrogen viết theo 3 đặc tả nhỏ; Claude review, bỏ 3 chip vô nghĩa ở Phân quyền (Chỉ xem / Kỹ thuật / Tổ trưởng khớp gần mọi dòng).
**Đã kiểm tra**: `node --check` OK; kiểm thử logic `navSearchPage` bằng Node + DOM giả lập 7/7 đạt (lọc chip, đếm nhóm, chọn nhóm, tự về Tất cả, ô trống). Chưa xem trên trình duyệt. **ĐÃ CÀI 30/11 16:47, THÀNH CÔNG** (`CAP_NHAT.bat nogit`, sao lưu `Backup\2026-11-30l_he_thong_khung_tim_kiem_dot1_20261130_164721`, Web 200, `/app.js` phục vụ bản mới, MesWeb Running).
**Quay lại**: khôi phục `Web\wwwroot\app.js` từ `Backup\`.

## 2026-11-30 (k) – Trang OEE theo ca: tổng hợp cả ca, bấm vào mới hiện từng máy (gói `2026-11-30k_oee_tong_hop_theo_ca`)
**Lý do**: Trang OEE theo ca liệt kê từng máy × ca nên khó nhìn tổng thể; cần xem OEE cả xưởng theo ca trước, khi cần mới đi vào chi tiết từng máy.
**Nội dung**:
- Frontend (`src\MesWeb\wwwroot\app.js`, chỉ `Web\wwwroot\app.js`, không đổi C# / SQL / API):
  - Thêm `groupOeeByShift`: gộp dữ liệu `/api/oee` theo ngày + ca; A = Σ `RunSec` / Σ `PlannedSec`, P = trung bình `Performance` trọng số `RunSec`, Q = (Σ sản phẩm – Σ lỗi) / Σ sản phẩm, OEE = A × P × Q (giống ô *OEE ca hiện tại* ở Tổng quan).
  - `pageOee` dùng `render` của `listPage`: bảng tổng hợp có cột *Số máy*; bấm 1 dòng → bảng từng máy của ca, nút **← Tất cả ca**; CSV vẫn xuất chi tiết từng máy.
  - Code do Gemini 4 Hydrogen (agy) viết theo đặc tả, Claude review.
**Đã kiểm tra**: `node --check` `app.js` OK; review diff (chỉ đổi `pageOee` + hàm mới). Chưa chạy `CongCu\KiemTraGiaoDien.js` trên `MES_THU` cổng `8099`. **ĐÃ CÀI 30/11 16:35, THÀNH CÔNG** (`CAP_NHAT.bat nogit`, sao lưu `Backup\2026-11-30k_oee_tong_hop_theo_ca_20261130_163501`, Web 200, `/app.js` phục vụ bản mới, MesWeb Running).
**Quay lại**: khôi phục `Web\wwwroot\app.js` từ `Backup\`.

## 2026-11-30 (j) – Tối ưu tốc độ phản hồi Gemini OCR (thu gọn bản sao gửi API + `thinkingLevel: minimal` + tắt `Expect100Continue`) (gói `2026-11-30j_toi_uu_toc_do_ocr`)
**Lý do**: Phản hồi API Gemini trước đây mất ~4–6,5 giây do gửi ảnh nguyên cỡ `1600 px` (`233 KB`) và model Gemini 3 mặc định bật suy luận (`thinking`).
**Nội dung**:
- C# (`src\MesWeb\MoldTagOcr.cs`, chỉ `Web\MesWeb.exe`, không đổi DB / Frontend):
  - Thêm `ShrinkJpegForApi` (tách helper `EncodeJpeg` dùng chung): tự thu gọn bản sao gửi OCR (`900 px` 80% cho bộ đếm shot, `1024 px` 82% cho tag khuôn) trong khi vẫn giữ nguyên ảnh gốc `1600 px` để cắt ảnh `_so.jpg` sắc nét.
  - Cấu hình `thinkingConfig: { thinkingLevel: "minimal" }` cho dòng Gemini 3, `maxOutputTokens: 320` và tắt `Expect100Continue` trong `HttpPostJson`.
**Đã kiểm tra**: MSBuild `Release|x86` 0 error; kiểm thử sống trên `MES_THU` cổng `8099` với ảnh `1600 px`: thời gian `POST /api/moldcounter/ocr` giảm xuống `2.920 ms` (từ `6.534 ms`), đọc đúng `280423`, cắt vùng số `hasCrop: true`, `GET /api/moldcounter/dataset` đạt 66 dòng; `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. **ĐÃ CÀI 30/11 15:41, THÀNH CÔNG** (sao lưu `Backup\2026-11-30j_toi_uu_toc_do_ocr_20261130_154054`, Web 200, 4 dịch vụ Running).
**Quay lại**: khôi phục `MesWeb.exe` từ `Backup\`.

## 2026-11-30 (i) – OCR tự đọc số & tự cắt vùng số bộ đếm shot khuôn + xuất Dataset train model offline (gói `2026-11-30i_ocr_shot_counter_dataset`)
**Lý do**: Khi chụp ảnh bộ đếm shot khuôn (cả bộ đếm cơ PROGRESSIVE/PRACTICABLE lẫn LCD ShotLine/Samsung) ở *Thay khuôn* và *Shot khuôn*, cần tự động đọc số điền vào ô nhập, tự cắt ảnh vùng số bằng API và lưu lại cả ảnh gốc, ảnh cắt `_so.jpg` (giữ vĩnh viễn), tọa độ `box` và nhãn giá trị chuẩn `CounterValue` để sau này xuất dữ liệu train model OCR offline.
**Nội dung**:
- C# (`src\MesWeb\MoldTagOcr.cs`, không đổi DB — tái sử dụng các cột `PhotoFile`, `CropFile`, `CounterValue`, `Geo` của `dbo.MoldCounter`):
  - Thêm `POST /api/moldcounter/ocr` (`Role.Supervisor`): gọi bộ OCR đang cấu hình (`gemini` mặc định `gemini-3-flash-preview`, `openai_compat`, `local_cmd`, `winocr`) đọc số bộ đếm và tọa độ khung số `box [ymin, xmin, ymax, xmax]`, tự cắt ảnh vùng số bằng `System.Drawing` (nới lề nhẹ, rộng chuẩn ≤ 384 px, JPEG 92%) và đóng gói `Geo` JSON (`{"src":"api","engine":...,"box":[...],"ocrValue":...,"ocrRaw":...}`).
  - Thêm `GET /api/moldcounter/dataset` (`Role.Admin`): xuất file CSV (UTF-8 BOM, chống CSV injection) toàn bộ mẫu đã có nhãn `CounterValue` + `CropFile` (`_so.jpg`) + `PhotoFile` + `PhotoRoot` + `Geo` để train model offline.
- Frontend (`src\MesWeb\wwwroot\app.js`):
  - Nâng cấp `photoPicker` dùng chung cho *Thay khuôn* và *Shot khuôn*: tự gọi `/api/moldcounter/ocr` sau khi chụp, hiển thị ngay ảnh vùng số đã cắt, tự điền số vào ô `Số đếm shot` để đối chiếu/xác nhận, thêm nút `↻ Đọc lại OCR` (không cản trở nhập tay khi mất mạng).
  - Thêm nút **Dataset OCR (CSV)** (chỉ `Admin`) trên thanh lịch sử trang *Shot khuôn*.
**Đã kiểm tra**: `node --check` `app.js` OK; MSBuild `Release|x86` 0 error; kiểm thử sống trên `MES_THU` cổng `8099`: `Viewer` bị `403`, gọi thật Gemini OCR trên ảnh bộ đếm cơ `IMG_20261127_113647.jpg` đọc chính xác `280423` (`0280423`), tự cắt đúng khung dãy số (đã kiểm tra trực quan ảnh cắt), `GET /api/moldcounter/dataset` trả `200 text/csv` UTF-8 BOM (66 dòng); `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. **ĐÃ CÀI 30/11 15:29, THÀNH CÔNG** (sao lưu `Backup\2026-11-30i_ocr_shot_counter_dataset_20261130_152935`, Web 200, 4 dịch vụ Running).
**Quay lại**: khôi phục `MesWeb.exe`, `app.js` từ `Backup\`.

## 2026-11-30 (h) – Chống trùng khuôn chuẩn hóa, khóa `/api/qr/assign` theo rule Danh mục & phân quyền theo từng tên người dùng (gói `2026-11-30h_chong_trung_khuon_tag`)
**Lý do**: (1) Phát sinh trùng khuôn `SM-F971U BTM #4` (`#131` vs `#253`) do khác dấu `_`/khoảng trắng và do `POST /api/qr/assign` cho phép `Engineer` ghi đè `AssetCode` khuôn ngoài rule `Danh mục`; (2) Cần bổ sung cấp quyền riêng theo từng tên người dùng bên cạnh vai trò chung.
**Nội dung**:
- C# (`src\MesWeb\MoldTagOcr.cs`, `Api.cs`, `Access.cs`, `WebServer.cs`, không đổi DB):
  - Chuẩn hóa `NormKey` (bỏ hoa/thường, `_`, `-`, khoảng trắng, `#` ở `MoldNo`) trong `FindExistingMold`, `TagSave` và `PrepareMold` để tự khớp khuôn sẵn có và chặn cứng `409` khi tạo trùng.
  - Gắn `POST /api/qr/assign` vào `Access.RouteMap` của `catalog` (mọi thao tác sửa thông tin khuôn đều tuân thủ 100% rule `Danh mục`).
  - Bổ sung phân quyền theo tên người dùng (`viewUsers` / `editUsers`) trong `Access.cs` và `WebServer.cs` (lưu tương thích ngược trong `WebSetting 'Access'`).
- Frontend (`src\MesWeb\wwwroot\app.js`, `app.css`):
  - Cập nhật `canView` / `canEdit` nhận `viewUsers` / `editUsers`; `assignQr` chặn ngay nếu không có quyền sửa `catalog`.
  - Trang **Phân quyền & tính năng (`#access`)**: thêm cột **Cấp riêng theo người dùng** (chip `👁`/`✎` + nút `+ Người` chọn từng tài khoản theo tên đăng nhập / họ tên, tích `Sửa` tự tích `Xem`) và hỗ trợ tìm kiếm theo tên người dùng.
**Đã kiểm tra**: `node --check` `app.js` OK; MSBuild `Release|x86` 0 error; thử sống trên `MES_THU` cổng `8099`: chặn trùng `409` ở cả `/api/molds/tag-save` và `/api/catalog/mold`; `Engineer` không có quyền sửa `catalog` bị `403` ở `/api/qr/assign`; cấp riêng `editUsers` cho `_test_eng1` cho phép đúng `_test_eng1` trong khi `_test_eng2` vẫn `403`; `KiemTraGiaoDien.js` trên 5 cỡ màn hình cho `#access` + hộp thoại `+ Người` đạt `0` lỗi; `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. **ĐÃ CÀI 30/11 14:51, THÀNH CÔNG** (sao lưu `Backup\2026-11-30h_chong_trung_khuon_tag_20261130_145128`, Web 200, 4 dịch vụ Running).
**Quay lại**: khôi phục `MesWeb.exe`, `app.js`, `app.css` từ `Backup\`.

## 2026-11-30 (g) – Tách nút Chụp ảnh (Camera) / Chọn ảnh, sửa lỗi kẹt cuộn hộp thoại tag khuôn & trả trang Tải file về gọn sạch (gói `2026-11-30g_camera_va_scroll_tag_khuon`)
**Lý do**: (1) Trang *Tải file lên server* (`#upload`) chỉ cần thuần tải file, không cần nút *Chụp ảnh tag khuôn* / *Đọc tag*; (2) Nút chụp ảnh trong *Danh mục → Khuôn* cần mở thẳng camera sau trên điện thoại (`capture="environment"`) thay vì chỉ mở trình chọn file; (3) Hộp thoại `.tagdlg` bị kẹt cuộn do quy tắc `.overlay .dialog > * { flex: none; }` đè độ ưu tiên `.taggrid`.
**Nội dung**:
- Frontend (`src\MesWeb\wwwroot\app.js`, `src\MesWeb\wwwroot\app.css`, không đổi C# / SQL):
  - Gỡ nút *Chụp ảnh tag khuôn* và *Đọc tag* khỏi `#upload` (giữ nguyên giao diện thẻ card mobile và *Cài đặt khóa OCR* trong *Hệ thống → Cài đặt hệ thống*).
  - Trong hộp thoại `openMoldTagDialog`: tách 2 nút **Chụp ảnh (Camera)** (`<input type="file" accept="image/*" capture="environment">`) và **Chọn ảnh có sẵn** (`<input type="file" accept="image/*">`).
  - Chuẩn hóa cấu trúc `.tagdlg` và `.ocrdlg` sang `<h3>` + `<div class="body">` (cuộn mượt toàn thân `-webkit-overflow-scrolling: touch`) + `<div class="foot">` (cố định nút chân).
**Đã kiểm tra**: `node --check` `app.js`/`sw.js` OK; chạy kiểm thử tự động qua Edge headless trên `MES_THU` cổng `8099` ở cả **6 cỡ màn hình** (`1024×768`, `1366×650`, `1920×1080`, `768×1024`, `375×812`, `360×800`) xác nhận `#upload` không còn nút tag, `.tagdlg` có `capture="environment"`, `.body` cuộn được (`scrollTop > 0`), `.foot` hiện trọn trong màn hình, `0` lỗi JS/layout và đã kiểm tra trực quan ảnh chụp mobile `375×812`; `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. **ĐÃ CÀI 30/11 13:52, THÀNH CÔNG** (sao lưu `Backup\2026-11-30g_camera_va_scroll_tag_khuon_20261130_135231`, Web 200, 4 dịch vụ Running).
**Quay lại**: khôi phục `app.js`, `app.css` từ `Backup\`.

## 2026-11-30 (f) – Đưa nút Chụp ảnh tag khuôn vào trang Tải file, chuyển Cài đặt OCR sang Hệ thống & tối ưu giao diện điện thoại (gói `2026-11-30f_mobile_ui_va_ocr_he_thong`)
**Lý do**: (1) Trên trang *Tải file lên server* (`#upload`) cần có luôn nút **Chụp ảnh tag khuôn** và nút **Đọc tag** trực tiếp trên từng ảnh đã tải lên; (2) Phần **Cài đặt OCR (Khóa API DPAPI)** thuộc nhóm quản trị hệ thống nên chuyển khỏi *Danh mục → Khuôn* sang *Hệ thống → Cài đặt hệ thống*; (3) Giao diện điện thoại (`360–375px`) cần xử lý dứt điểm lỗi tràn viền ở hộp thoại tag khuôn / OCR và danh sách file tải lên.
**Nội dung**:
- Frontend (`src\MesWeb\wwwroot\app.js`, `src\MesWeb\wwwroot\app.css`, không đổi C# / SQL):
  - Tách `openMoldTagDialog` và `openMoldOcrCfgDialog` dùng chung; thêm nút **Chụp ảnh tag khuôn** vào thanh công cụ `#upload` và nút **Đọc tag** trên từng dòng ảnh đã tải lên (nạp sẵn ảnh từ server và tự chạy OCR ngay).
  - Chuyển **Cài đặt khóa OCR (DPAPI)** vào **Hệ thống → Cài đặt hệ thống** (`#syscfg`, nhóm *Khuôn & điều kiện đúc*, thêm chip gợi ý `OCR`), bỏ khỏi thanh nút *Danh mục → Khuôn*.
  - Tối ưu mobile (`<= 760px`): chuyển bảng file `#upload` sang dạng thẻ card xếp dọc (ảnh + tên/dung lượng/giờ + hàng nút thao tác `flex-wrap`), khóa `max-width: calc(100vw - 16px)` và `min-width: 0` cho `.tagdlg` / `.ocrdlg` / `.sysbar`, chừa khoảng đáy `calc(100dvh - 88px)` tránh thanh điều hướng dưới.
**Đã kiểm tra**: `node --check` `app.js`/`sw.js` OK; chạy `KiemTraGiaoDien.js` qua Edge headless trên `MES_THU` cổng `8099` ở cả **6 cỡ màn hình** (`1024×768`, `1366×650`, `1920×1080`, `768×1024`, `375×812`, `360×800`) cho `#upload`, `.tagdlg`, `#syscfg` (chip OCR), `.ocrdlg`, `#catalog` (Khuôn) đạt `0` lỗi và đã kiểm tra trực quan 4 ảnh chụp màn hình `375×812`; `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. **ĐÃ CÀI 30/11 13:43, THÀNH CÔNG** (sao lưu `Backup\2026-11-30f_mobile_ui_va_ocr_he_thong_20261130_134317`, Web 200, 4 dịch vụ Running).
**Quay lại**: khôi phục `app.js`, `app.css` từ `Backup\`.

## 2026-11-30 (e) – Tinh gọn thuộc tính khuôn (bỏ 4 cột thừa) & đổi mặc định model Gemini sang `gemini-3-flash-preview` (gói `2026-11-30e_gon_cot_khuon_va_model_gemini`)
**Lý do**: (1) Xưởng không cần lưu 4 cột *Vật liệu nhựa* (`Material`), *Nhà chế tạo* (`Maker`), *Loại khuôn* (`MoldType`) và *Edition / Cav.* (`EditionCav` vì đã tách thành `MoldNo` + `Cavity` có sẵn); (2) Google ngừng cho tài khoản mới gọi `gemini-2.5-flash` (trả `404`), model đang chạy ổn định trên tài khoản là `gemini-3-flash-preview` (và `gemini-3.1-flash-lite-preview`).
**Nội dung**:
- SQL (`Database\55_GonCotTagKhuon.sql`, đăng ký `THU_TU_CAI_DAT.txt`): idempotent, `DROP COLUMN` 4 cột `Material`, `Maker`, `MoldType`, `EditionCav` khỏi `dbo.Mold` (giữ lại 5 cột thiết yếu `MadeDate`, `WeightKg`, `SizeMm`, `PartCode`, `TagPhoto`); đồng thời tự cập nhật `moldOcrModel` trong `WebSetting 'System'` từ `gemini-3.8-flash` / `gemini-2.5-flash` về `gemini-3-flash-preview`.
- C# (`SysSettings.cs`, `Api.cs`, `MoldTagOcr.cs`) & Frontend (`app.js`): bỏ 4 trường thừa khỏi bảng danh mục, API và hộp thoại `Chụp ảnh tag khuôn` (vẫn đọc mục `Edition / Cav.` trên ảnh tem để tách `MoldNo` & `Cavity` tự động); đặt mặc định `moldOcrModel = "gemini-3-flash-preview"`.
**Đã kiểm tra**: `node --check` `app.js`/`sw.js` OK; MSBuild `Release|x86` 0 error; thử sống cô lập trên `MES_THU` + `bin\ThuWeb` cổng `8099`: SQL 54 + 55 chạy 2 lần idempotent OK, **gọi thử thật Gemini Vision API (`gemini-3-flash-preview`)** bằng khóa DPAPI trên ảnh `IMG_20261130_111416.jpg` bóc tách chính xác 100% (`SM-A186B`, `CASE REAR(5.0~6.9")`, `MoldNo=16`, `Cavity=2`, `J47419`, `2026/11`, `936 kg`, `400.0 x 550.0 x 575.2`, `GH61-22733A016`); `tag-save` thêm mới + cập nhật + `tag-photo` + `/api/catalog/mold` xác nhận còn đúng 5 cột mới (4 cột thừa đã bỏ); `KiemTraGiaoDien.js` trên 5 cỡ màn hình đạt `0` lỗi; `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. Đã dọn sạch `MES_THU`, `bin\ThuWeb`, `bin\ThuPhotos`. **ĐÃ CÀI 30/11 13:21, THÀNH CÔNG** (sao lưu `Backup\2026-11-30e_gon_cot_khuon_va_model_gemini_20261130_132107`, SQL 55 OK, Web 200, 4 dịch vụ Running).
**Quay lại**: khôi phục `MesWeb.exe`, `InjectionCollector.exe`, `app.js` từ `Backup\` (chạy lại `54_KhuonTagOcr.sql` nếu muốn tạo lại 4 cột đã xóa).

## 2026-11-30 (d) – Thêm / cập nhật khuôn bằng chụp ảnh tag khuôn & mở rộng 9 thuộc tính khuôn (gói `2026-11-30d_khuon_tag_ocr`)
**Lý do**: Xưởng có nhiều tem khuôn kim loại tiêu chuẩn Samsung Electronics (gồm Model Name, Part Name, Asset No., Edition/Cav., Material, Date(Y/M), Weight, Size(mm), Maker, Code No. / Type). Cần bổ sung đủ các thuộc tính còn thiếu vào bảng `dbo.Mold` và cho phép chụp/chọn ảnh tag khuôn để tự động nhận dạng, thêm khuôn mới hoặc cập nhật bổ sung thông tin cho khuôn sẵn có (ưu tiên Gemini Vision API và có kiến trúc mở chuyển sang bộ OCR offline chạy trên server sau này).
**Nội dung**:
- SQL (`Database\54_KhuonTagOcr.sql`, đăng ký `THU_TU_CAI_DAT.txt`): idempotent, thêm 9 cột `NULL` vào `dbo.Mold` (`Material`, `MadeDate`, `WeightKg`, `SizeMm`, `Maker`, `PartCode`, `MoldType`, `EditionCav`, `TagPhoto`).
- C# (`src\MesWeb\MoldTagOcr.cs`, `Api.cs`, `Access.cs`, `Program.cs`, `MesWeb.csproj`, `src\InjectionCollector\Core\SysSettings.cs`):
  - Thêm `MoldTagOcrApi` theo kiến trúc mở `IMoldTagOcrProvider` gồm 4 bộ nhận dạng: `gemini` (Gemini Vision API mặc định), `openai_compat` (Ollama / LM Studio / vLLM chạy offline nội bộ), `local_cmd` (script OCR offline trên server), `winocr` (Windows.Media.Ocr tích hợp sẵn).
  - API Key mã hóa bằng DPAPI (`LocalMachine`) lưu ở `WebSetting 'MoldOcrKey'`, chỉ `Role.Admin` được cấu hình qua `POST /api/molds/ocr-key`, không bao giờ trả lại key về trình duyệt.
  - Endpoints: `GET /api/molds/ocr-config`, `POST /api/molds/ocr-key`, `POST /api/molds/tag-scan` (tự tách `MoldNo`/`Cavity` từ `Edition/Cav.`, tự đối chiếu khuôn sẵn có theo `AssetCode` / `Model+Item+MoldNo` / `Code`), `POST /api/molds/tag-save` (thêm mới hoặc cập nhật + lưu ảnh qua `PhotoStore.Save("TagKhuon", ...)` + `AuditLog`), `GET /api/molds/tag-photo/{id}`.
  - Thêm 4 cài đặt động vào `SysSettings.Defs` (`moldOcrEngine`, `moldOcrModel`, `moldOcrEndpoint`, `moldOcrTimeoutSec`); mở rộng danh mục `mold` trong `Api.cs` kèm kiểm tra `HasMoldTagCols()` tương thích ngược.
- Frontend (`src\MesWeb\wwwroot\app.js`, `src\MesWeb\wwwroot\app.css`):
  - Tab **Danh mục → Khuôn**: thêm nút **Chụp ảnh tag khuôn** (hộp thoại `moldTagDialog` thu gọn JPEG client-side 1400px, chọn nhanh bộ OCR, tự nhận diện chế độ *Thêm khuôn mới* hay *Cập nhật khuôn sẵn có*, chỉnh sửa/lưu), nút **Cài đặt OCR** (chỉ Admin), và cột **Ảnh tag** (bấm *Xem ảnh* mở phóng to).
**Đã kiểm tra**: `node --check` `app.js`/`sw.js` OK; MSBuild `Release|x86` 0 error; thử sống cô lập trên `MES_THU` + `bin\ThuWeb` cổng `8099` + `bin\ThuPhotos`: `54_KhuonTagOcr.sql` chạy 2 lần idempotent OK, phân quyền Viewer/Engineer/Admin đúng, lưu/xóa API Key DPAPI không lộ secret, `winocr` offline tách đúng `MadeDate`/`SizeMm`/`Cavity`/`MoldNo` trên ảnh thật `IMG_20261127_113647.jpg`, `tag-save` thêm mới + cập nhật + lưu ảnh JPEG + `tag-photo/{id}` + `/api/catalog/mold` đủ 9 cột mới; `KiemTraGiaoDien.js` qua Edge headless trên 5 cỡ màn hình (`1024×768`, `1366×650`, `1920×1080`, `768×1024`, `375×812`) cho cả `#catalog` tab Khuôn lẫn hộp thoại `.tagdlg` đạt `0` lỗi; `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. Đã dọn sạch `MES_THU`, `bin\ThuWeb`, `bin\ThuPhotos`. **ĐÃ CÀI 30/11 12:49, THÀNH CÔNG** (sao lưu `Backup\2026-11-30d_khuon_tag_ocr_20261130_124941`, SQL 54 OK, Web 200, 4 dịch vụ Running).
**Quay lại**: khôi phục `MesWeb.exe`, `InjectionCollector.exe`, `app.js`, `app.css` từ `Backup\` (9 cột `NULL` trên `dbo.Mold` an toàn giữ nguyên).

## 2026-11-30 (c) – Chức năng Quản trị tải file từ điện thoại / máy trạm lên server (gói `2026-11-30c_tai_file_len_server`)
**Lý do**: Quản trị viên (`Admin`) cần gửi nhanh ảnh chụp, file nén (`.zip`, `.7z`) hoặc tài liệu từ điện thoại / máy trạm về lưu trữ trên máy chủ MES và quản lý trực tiếp trên web.
**Nội dung**:
- C# (`src\MesWeb\FileInbox.cs`, `MesWeb.csproj`, `Program.cs`, `src\InjectionCollector\Core\SysSettings.cs`):
  - Thêm `FileInboxApi` (mọi endpoint bắt buộc `Role.Admin` + CSRF `X-MES: 1` với `POST`/`DELETE`): `GET /api/upload/files`, `POST /api/upload/file?name=...` (`MapRaw` ghi stream an toàn qua file tạm `.up`, tự thêm hậu tố ngày giờ nếu trùng tên, chống path traversal, chặn đuôi thực thi/script như `.exe`, `.bat`, `.ps1`, `.vbs`, `.js`…, ghi `AuditLog`), `GET /api/upload/file?name=...[&view=1]`, `DELETE /api/upload/file?name=...`.
  - Thêm 3 cấu hình động trong `SysSettings.Defs` (nhóm *Chung & hiển thị*): `uploadDir` (để trống tự chọn `E:\MES_NhanFile → D:\MES_NhanFile → ..\Data\NhanFile`), `uploadMaxMB` (mặc định `200`, `1–1024 MB`), `uploadAllowedExt` (tùy chọn giới hạn danh sách đuôi cho phép). Không đổi database / SQL.
- Frontend (`src\MesWeb\wwwroot\app.js`, `src\MesWeb\wwwroot\app.css`):
  - Đăng ký trang `upload` (*Tải file lên server*, chỉ `ADMIN_PAGES`, biểu tượng `cloud-upload`) vào nhóm *Hệ thống* (`h_sys`) và *Tổng quan hệ thống* (`#syshome`).
  - Màn hình `pageUpload`: chọn nhiều file / kéo thả, tải tuần tự qua `XMLHttpRequest` có thanh tiến trình `%` từng file, hiển thị đường dẫn lưu & dung lượng, ô tìm kiếm nhiều từ, xem thumbnail + phóng to ảnh (`.photoview`), tải về, xóa kèm hộp thoại xác nhận, responsive cho điện thoại và máy tính.
**Đã kiểm tra**: `node --check` `app.js`/`sw.js` OK; MSBuild `Release|x86` 0 error; thử sống cô lập trên bản sao `MES_THU` + `bin\ThuWeb` cổng `8099` (`uploadDir` trỏ `bin\ThuInbox`): non-Admin (`Viewer`) bị `403`, thiếu `X-MES` bị `403`, chặn `.exe/.bat/.ps1` trả `400`, tải PNG/ZIP + trùng tên tự thêm hậu tố + path traversal sạch + `view=1` ảnh + tải nhị phân khớp byte + xóa OK, kiểm tra tìm kiếm & phóng to ảnh & thấy đủ 3 cài đặt mới trong `#syscfg`; `KiemTraGiaoDien.js` qua Edge headless trên 5 cỡ màn hình (`1024×768`, `1366×650`, `1920×1080`, `768×1024`, `375×812`) đạt `0` lỗi; `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. Đã xóa sạch `MES_THU`, `bin\ThuWeb` và `bin\ThuInbox`. **CHƯA CÀI – đã đóng gói, chờ anh Sơn duyệt chạy `CAP_NHAT.bat`.**
**Quay lại**: khôi phục `MesWeb.exe`, `InjectionCollector.exe`, `app.js`, `app.css` từ `Backup\`.

## 2026-11-30 (b) – Giao diện Tổng quan Hệ thống trực quan & tìm kiếm mọi thông tin liên quan (gói `2026-11-30b_tong_quan_he_thong_tim_kiem`)
**Lý do**: Nhóm *Hệ thống* có nhiều trang quản trị nhưng trước đây bấm vào chỉ mở thẳng trang *Người dùng* với thanh thẻ ngang phía trên, chưa có màn hình tổng quan trực quan; đồng thời ô tìm kiếm trong *Cài đặt hệ thống*, *Người dùng* và *Phân quyền* cần tìm được theo mọi thông tin liên quan (giá trị hiện tại, mặc định, đơn vị, từ khóa đồng nghĩa, vai trò, trạng thái).
**Nội dung**:
- Frontend (`src\MesWeb\wwwroot\app.js`, `src\MesWeb\wwwroot\app.css`):
  - Thêm trang **Tổng quan hệ thống** (`#syshome`, chỉ Quản trị) làm trang đầu nhóm `h_sys`: chia thẻ trực quan theo 3 mảng (*Quản lý truy cập & bảo mật*, *Cấu hình vận hành & giao diện*, *Giám sát, cảnh báo & dữ liệu*) kèm chip lối tắt nhảy thẳng tới từng chuyên mục cài đặt (`#syscfg?grp=...`), và ô tìm kiếm hợp nhất tìm đồng thời trên **Chức năng Hệ thống**, **80 tùy chọn Cài đặt hệ thống** (cả giá trị + đơn vị viết liền như `85%`, từ đồng nghĩa như `tailscale`, `smed`, `khsx`...) và **Tài khoản người dùng** (bấm vào nhảy thẳng `#syscfg?q=...` hoặc `#users?q=...`).
  - Nâng cấp `pageSysCfg`: nhận `?grp=` / `?q=`, bổ sung thanh chip gợi ý tìm nhanh (`Chủ nhật`, `OEE`, `Mất kết nối`, `Bảo dưỡng`, `Sao lưu`, `VPN`, `Mật khẩu`, `Ổ đĩa`), chỉ mục tìm kiếm gồm cả giá trị hiện tại, mặc định, đơn vị viết liền, trạng thái `đã đổi` và từ khóa đồng nghĩa (`SYS_KEY_ALIAS`).
  - Thêm ô tìm kiếm nhiều từ không dấu trong **Người dùng** (`#users`: tên đăng nhập, họ tên, vai trò, VPN, trạng thái) và **Phân quyền & tính năng** (`#access`: tên chức năng, quyền xem/sửa, mô tả).
- Không đổi C# / SQL.
**Đã kiểm tra**: `node --check` `app.js`/`sw.js` OK; thử sống trên bản sao `MES_THU` + `bin\ThuWeb` cổng `8099`: `FUNC_CHECK` đạt toàn bộ (`cards=8` theo cấu hình Menu hiện tại, tìm `85%` ra cài đặt, tìm `__testadmin` ra user, `#syscfg?q=tailscale` lọc đúng 2 mục, tìm `#users` & `#access` đúng); kiểm giao diện `KiemTraGiaoDien.js` trên 5 cỡ màn hình (`1024×768`, `1366×650`, `1920×1080`, `768×1024`, `375×812`) đạt `0` lỗi trên cả `#syshome`, `#syscfg`, `#users`, `#access`; `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. Đã xóa sạch `MES_THU` và `bin\ThuWeb`. **ĐÃ CÀI 30/11 07:35, THÀNH CÔNG** (sao lưu `Backup\2026-11-30b_tong_quan_he_thong_tim_kiem_20261130_073522`, Web 200, 4 dịch vụ Running).
**Quay lại**: khôi phục `app.js`, `app.css` từ `Backup\`.

## 2026-11-30 (a) – Giao diện Cài đặt hệ thống theo 10 chuyên mục, tìm kiếm nhiều từ & giải thích chi tiết (gói `2026-11-30a_cai_dat_he_thong_theo_muc`)
**Lý do**: Trang *Hệ thống → Cài đặt hệ thống* có 80 tuỳ chọn nhưng trước đây chỉ gộp trong 6 nhóm (nhóm *Ngưỡng & chỉ tiêu* và *Truyền thông & máy chủ* quá dài tới 24 mục mỗi nhóm), nhiều mục thiếu giải thích `Hint`, và tìm kiếm chưa hỗ trợ tìm nhiều từ không dấu.
**Nội dung**:
- C# (`src\InjectionCollector\Core\SysSettings.cs`): sắp xếp lại 80 tuỳ chọn thành **10 chuyên mục nghiệp vụ** (*Chung & hiển thị*, *Thu thập dữ liệu máy*, *OEE & hiệu suất*, *Lịch sản xuất & ngày nghỉ*, *Lý do dừng*, *Khuôn & điều kiện đúc*, *Lưu trữ dữ liệu*, *Ngưỡng màu – Truyền thông máy đúc*, *Ngưỡng màu – Máy chủ*, *Đăng nhập & bảo mật*); bổ sung đầy đủ giải thích `Hint` dễ hiểu cho toàn bộ 80/80 tuỳ chọn, làm rõ nhãn trước đây bắt đầu bằng `"…"` (giữ nguyên 100% tên khoá, giá trị mặc định, min/max và cờ `Ui`/`Applies`).
- Frontend (`src\MesWeb\wwwroot\app.js`, `src\MesWeb\wwwroot\app.css`): làm mới `pageSysCfg` với thanh chọn chuyên mục (cột trái có icon & đếm số lượng trên máy tính, dải cuộn ngang trên tablet/điện thoại), mô tả ngắn cho từng chuyên mục, thẻ hiển thị phạm vi áp dụng (`Web` / `Collector` / `SQL`) và mã khoá trên từng dòng cài đặt, tìm kiếm nhiều từ không dấu (`words`/`hasWords` trên tên, giải thích, nhóm, mã khoá; tự mở rộng sang *Tất cả mục* khi gõ từ khoá), nút lọc nhanh **Đã đổi (N)** và tô nổi bật các dòng đã chỉnh khỏi mặc định. Không đổi DB / SQL.
**Đã kiểm tra**: MSBuild `Release|x86` 0 error; `node --check` `app.js`/`sw.js` OK; thử sống trên bản sao `MES_THU` + `bin\ThuWeb` cổng `8099`: xác nhận 10 chuyên mục, 80/80 tuỳ chọn đều có giải thích và thẻ phạm vi (`noHint=0`, `noScope=0`), lọc theo mục, tìm kiếm `"chu nhat oee"` tự chuyển sang *Tất cả mục* và lọc đúng, lọc **Đã đổi** hoạt động chính xác; kiểm giao diện `KiemTraGiaoDien.js` qua Edge headless trên 5 cỡ màn hình (`1024×768`, `1366×650`, `1920×1080`, `768×1024`, `375×812`) đạt `0` lỗi; `99_SelfTest.sql` (tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`. Đã xóa sạch `MES_THU` và `bin\ThuWeb`. **ĐÃ CÀI 30/11 06:59, THÀNH CÔNG** (sao lưu `Backup\2026-11-30a_cai_dat_he_thong_theo_muc_20261130_065951`, Web 200, 4 dịch vụ Running).
**Quay lại**: khôi phục `MesWeb.exe`, `InjectionCollector.exe`, `app.js`, `app.css` từ `Backup\`.

## 2026-11-29 (c) – Lịch sản xuất & xử lý OEE ngày Chủ nhật / ngày Lễ cùng cài đặt biên (gói `2026-11-29c_lich_san_xuat_oee_chu_nhat`)
**Lý do**: Xưởng dừng máy sau khi hết Ca đêm Thứ 7 (`20:00 T7 → 08:00 CN`), thỉnh thoảng mới đi làm Chủ nhật (cả ngày, 1 ca hoặc tăng ca lẻ vài máy). Trước đây hệ thống chưa có lịch ngày nghỉ nên mọi Chủ nhật đều tính đủ `24h` kế hoạch cho tất cả máy chưa gán `KHONGKH` (VD Chủ nhật 29/11 phát sinh `348h` kế hoạch ảo `OEE = 0%` Ca ngày và `58,4h` Ca đêm), làm tụt OEE tuần/tháng trên Web & Grafana, tô đỏ Shot theo giờ và gây cảnh báo dừng lâu / mất kết nối / thiếu shot ca đêm sáng Thứ 2.
**Nội dung**:
- SQL (`Database\53_LichSanXuat_OeeChuNhat.sql`, đăng ký `THU_TU_CAI_DAT.txt`, bổ sung 4 kịch bản tự kiểm trong `99_SelfTest.sql`): tạo bảng `dbo.WorkCalendar` (`WorkDate`, `ShiftId` NULL = cả ngày, `IsWorking`, `Note`, `UpdatedBy`, `UpdatedAt` + unique index `UX_WorkCalendar_Date_Shift` + quyền cho `mes_app`); cập nhật `dbo.usp_CalcOee` & `dbo.usp_CalcShotHour` theo thứ tự ưu tiên `WorkCalendar theo ca → WorkCalendar cả ngày → mặc định nghỉ Chủ nhật` (dùng `DATEDIFF(day, '19000107', d) % 7 = 0` bất biến `@@DATEFIRST`, không ảnh hưởng Ca đêm Thứ 7 kết thúc 08:00 CN); máy chạy lố dưới biên tăng ca lẻ giữ `PlannedSec = 0, OEE = NULL` (vẫn giữ đủ `Shots`/`Parts`); máy tăng ca lẻ đạt biên tự tính OEE riêng; tính lại OEE ca & Shot theo giờ 14 ngày gần nhất.
- C# (`SysSettings.cs`, `WorkCalendar.cs`, `MesWeb.csproj`, `Api.cs`, `SystemSettings.cs`, `Notify.cs`, `MoldShot.cs`, `CheckSheet.cs`): thêm 8 cài đặt biên trên trang *Hệ thống → Cài đặt hệ thống* (`sundayDayOff`, `sundayNightOff`, `holidayAutoOvertime`, `holidayOtMinMin` = 15 phút, `holidayOtMinShots` = 20 shot, `holidayOtHourMinMin` = 10 phút, `holidaySkipNotify`, `holidayRecalcDays` = 14 ngày); thêm danh mục `workcalendar` (hỗ trợ kiểu `date`, chặn trùng 409, tự tính lại OEE ngay khi thêm/sửa/xóa/nhập hoặc đổi cài đặt ngày nghỉ); lọc bỏ thời gian nghỉ khỏi số đỏ Lý do dừng (`DowntimePending`/`DowntimeGroups`), cảnh báo `STOP_LONG`/`OFFLINE` (giữ `ALARM`), chốt shot ca đêm `MOLD_NIGHT` sáng Thứ 2 và `CHECK_DUE`/`CHECK_LATE`.
- Frontend (`src\MesWeb\wwwroot\app.js`): thêm tab **Lịch sản xuất** trong trang *Danh mục* (chọn ngày, dropdown chọn ca `Cả ngày` hoặc từng ca, huy hiệu `Có KHSX` / `Nghỉ xưởng`, hiển thị ngày kèm thứ, nhập/xuất Excel hỗ trợ ngày). Không cần sửa Grafana JSON vì cả 4 dashboard đã dùng trọng số theo `PlannedSec`.
**Đã kiểm tra**: MSBuild `Release|x86` 0 error; `node --check` `app.js`/`sw.js` OK; khôi phục `D:\MES_Backup\MES_20261129_0200.bak` sang `MES_THU`, chạy SQL 53 2 lần liên tiếp (idempotent) OK, `99_SelfTest.sql` (cả trên `MES_THU` lẫn tương thích ngược trên `MES` thật, tự `ROLLBACK`) đạt `TẤT CẢ ĐỀU ĐÚNG`, Chủ nhật 22/11 & 29/11 trên `MES_THU` về `PlanH = 0, AvgOee = NULL` trong khi Ca đêm Thứ 7 giữ nguyên; kiểm thử sống `bin\ThuWeb` cổng `8099` bằng `mes_app`: 9/9 bài kiểm API đạt 100% (`SYS_NEW_KEYS=8/8`, thêm/xóa lịch & đổi `sundayDayOff` tự tính lại OEE tức thì, chặn trùng `409`); kiểm giao diện Edge headless `KiemTraGiaoDien.js` trên 5 cỡ màn hình (`1024×768`, `1366×650`, `1920×1080`, `768×1024`, `375×812`) 0 lỗi trên mọi trang/hộp thoại đã sửa. Đã xóa sạch `MES_THU` và `bin\ThuWeb`. **ĐÃ CÀI 29/11 22:31, THÀNH CÔNG** (sao lưu `Backup\2026-11-29c_lich_san_xuat_oee_chu_nhat_20261129_223128`, Web 200, 4 dịch vụ Running, Chủ nhật 22/11 & 29/11 về `PlanH = 0, OEE = NULL`, Ca đêm Thứ 7 28/11 giữ `51,9%`, `99_SelfTest.sql` trên MES thật đạt `TẤT CẢ ĐỀU ĐÚNG`).
**Quay lại**: khôi phục `MesWeb.exe`, `InjectionCollector.exe`, `app.js` từ `Backup\` và chạy lại `52_SuaOeeVaLyDoDung.sql`.

## 2026-11-29 (b) – Sửa toàn diện logic Lý do dừng máy & tính OEE ca/giờ (gói `2026-11-29b_sua_oee_ly_do_dung`)
**Lý do**: Kiểm tra logic lý do dừng & OEE ca (đặc biệt kịch bản dừng `KHONGKH` — Không có KHSX) phát hiện 5 lỗ hổng + 2 lỗi ẩn khi đối chiếu trên bản sao DB thật `MES_THU`: (1) trừ kép giờ nghỉ ca (`BreakSec`) với dừng có kế hoạch (`PlannedStopSec`) trong `usp_CalcOee` & `usp_CalcShotHour`; (2) máy tắt nguồn / mất kết nối (`Status = 0`) khi `KHONGKH` không gán/tự nối được lý do khiến 40 ca máy dừng `KHONGKH` cả ca (25–29/11) bị tính OEE = 0%; (3) tự nối lý do (`DtInherit`) chỉ chạy khi mở web và đứt sau 36 giờ, đồng thời khi chạy lặp dễ tự nối nhầm qua máy chạy bán tự động nếu chỉ kiểm 1 đoạn chạy đơn; (4) gán lý do hôm nay/hôm qua chậm tới 5 phút mới cập nhật OEE và sự kiện kéo dài nhiều ngày dùng `MAX(StartTime)` bị sót ngày giữa; (5) Web Tổng quan & Grafana Andon TV dùng `AVG(OEE)` khác Grafana trọng số, Grafana chưa kẹp `P <= 1`, bảng OEE chưa hiện cột `Dừng có KH (h)`; (6) `usp_CalcOee` khi tính lại ngày cũ sinh dòng OEE = 0% giả cho máy mới bật sau ngày đó.
**Nội dung**:
- SQL (`Database\52_SuaOeeVaLyDoDung.sql`, đăng ký `THU_TU_CAI_DAT.txt`, đồng bộ `02_Oee_Views.sql`, `09_MoldMount.sql`, `34_ShotTheoGio_KhachHang.sql`, bổ sung test `99_SelfTest.sql`): thêm `dbo.usp_InheritStopReason` (cửa sổ `dtInheritMaxDays`, hỗ trợ `Status = 0`, chỉ lấy mốc sự kiện gán tay thật + ngắt tự nối khi thời gian chạy tích lũy `>= @RunSec`, không lặp `(tự nối)`, cấp `GRANT EXECUTE` cho `mes_app`); `usp_CalcOee` & `usp_CalcShotHour` tự gọi `usp_InheritStopReason`, trừ phần giao `ShiftBreak` khỏi `PlannedStopSec`, và thêm `HAVING COUNT(iv.MachineId) > 0`; `vw_MachineOverview` thêm `PlannedSec/PlannedStopSec/RunSec/StdRunSec/RejectParts`; `vw_Downtime` gồm cả `Status = 0` đã gán lý do; tính lại OEE + ShotHour 7 ngày gần nhất.
- C# (`SysSettings.cs`, `Api.cs`, `Analysis.cs`, `Notify.cs`, `ShotHour.cs`): thêm 2 tùy chọn `dtIncludeOffline` (mặc định `true`), `dtInheritMaxDays` (mặc định `30`); gộp & gán lý do hỗ trợ `Status IN (0, 2, 3)` kèm cột `OffMinutes`; `SetReason` & `CatalogSave` (khi đổi `StopReason.IsPlanned`) tính đúng `[MIN(StartTime), MAX(EndTime)]` qua `OUTER APPLY`; `RecalcOee` tính lại tức thì cả OEE ca & ShotHour; `Notify.cs` gọi `DtInherit` trước `STOP_LONG` và bỏ qua cảnh báo `OFFLINE` cho máy tắt nguồn đã gán lý do `IsPlanned = 1`.
- Frontend (`src\MesWeb\wwwroot\app.js`): Tổng quan tính OEE trọng số giống Grafana; OEE theo ca thêm cột `Dừng có KH (h)`; Lý do dừng hiển thị phút Tắt máy / Mất KN.
- Grafana (`00-so-do-xuong.json`, `01-tong-quan-xuong.json`, `02-oee.json`, `05-andon-tv.json`): kẹp `A/P/Q <= 1`, đồng bộ `05-andon-tv.json` sang trọng số, thêm cột `Dừng KH (h)` trong `02-oee.json`.
**Đã kiểm tra**: `node --check` `app.js`/`sw.js` OK; 4 JSON Grafana hợp lệ; MSBuild `Release|x86` 0 error; sao chép DB `MES` thật sang `MES_THU` (`WITH COPY_ONLY`), chạy `52_SuaOeeVaLyDoDung.sql` 2 lần liên tiếp OK (idempotent), `99_SelfTest.sql` (gồm 3 test case mới) `TẤT CẢ ĐỀU ĐÚNG`, 40 ca `KHONGKH` cả ca bị 0% OEE ngày 25–29/11 về đúng `0` ca (`OEE = NULL`), giữ nguyên số dòng máy các ngày cũ (23/11: 12 dòng, 54,0%); kiểm thử sống `bin\ThuWeb` cổng `8099` kết nối `MES_THU` bằng `mes_app`: API E2E đạt 100% (gán `KHONGKH` cho máy `A-06` Offline 79,7 phút → OEE đổi `0% → NULL` ngay trong 1,8s, cảnh báo `OFFLINE` = 0), kiểm giao diện Edge headless `KiemTraGiaoDien.js` trên 5 cỡ màn hình (`1024×768`, `1366×650`, `1920×1080`, `768×1024`, `375×812`) 0 lỗi trên các trang đã sửa. Đã xóa sạch `MES_THU` và `bin\ThuWeb`. **ĐÃ CÀI 29/11 21:54, THÀNH CÔNG** (sao lưu `Backup\2026-11-29b_sua_oee_ly_do_dung_20261129_215427`, Web 200, 4 dịch vụ Running, 4 dashboard Grafana đã nạp, `99_SelfTest.sql` trên MES thật đạt `TẤT CẢ ĐỀU ĐÚNG`).
**Quay lại**: khôi phục `MesWeb.exe`, `InjectionCollector.exe`, `app.js`, 4 file Grafana từ `Backup\` và chạy lại `02_Oee_Views.sql`, `09_MoldMount.sql`, `34_ShotTheoGio_KhachHang.sql` bản trước.

## 2026-11-29 (a) – Sửa các vấn đề giao diện (6 cỡ màn hình) & lỗi HEAD 404 (gói `2026-11-29a_sua_giao_dien_head404`)
**Lý do**: Kiểm thử giao diện toàn hệ thống trên 6 kích thước màn hình (`1920×1080`, `1366×768`, `1366×650`, `1024×768`, `768×1024`, `375×812`) phát hiện thanh `.hubbar` khuất tab đang chọn, 13 ô `input[type=search]` mất style chuẩn, nhiều ô nhập mobile `<16px` gây iOS auto-zoom, màn hình FANUC bị cắt cột phải ở `1366px`, icon `'photo'` rơi về `circle-dot`, và `HEAD /ca.cer` 404 làm `WebServer.cs` ném ngoại lệ ghi thân phản hồi.
**Nội dung**: `WebServer.cs` (chỉ ghi thân 404 khi `GET`, đặt `ContentLength64`); `app.js` (`.hubbar` `scrollIntoView`, ẩn `.plist` khi mở màn hình FANUC/Sumitomo, gom `.lquick`, nhúng 6 icon menu & `photo` vào `TI`, bỏ `<span>` bọc ô tìm `syscfg`, ẩn nút `Bỏ ảnh` khi chưa chọn ảnh, lược chữ hướng dẫn thừa & tên nội bộ ở Báo lỗi / Lý do dừng / Menu & tiêu đề, ẩn thanh lọc trống Check sheet); `app.css` (style `input[type=search/email/tel/url]`, `font-size: 16px` mobile cho toàn bộ ô nhập gồm `.anabar` và `.csdlg`, `100dvh` cho `.csdlg`, checkbox dialog cùng hàng mobile, `padding-bottom: 28px`, dọn CSS trùng/thừa); `sw.js` (`mes-shell-v3` thêm `tabler-icons.json`, `jsQR.js`); đồng bộ 4 icon PWA. Không SQL, không Collector.
**Đã kiểm tra**: `node --check` `app.js`/`sw.js` OK; MSBuild Release x86 OK (0 error); `99_SelfTest.sql` OK (ROLLBACK); bản thử `MES_THU` cổng `8099` trên 6 cỡ màn hình: 0 lỗi server (`HEAD /ca.cer` sạch), 0 lỗi JS/toast, 0 cảnh báo bố cục, FANUC `1366×650` `fscrollOverflow=0`.
**Quay lại**: `MesWeb.exe`, `app.js`, `app.css`, `sw.js` cũ từ `Backup\`.

## 2026-11-27 (l) – Màn hình Sumitomo ở Tra cứu thông số → Giá trị hiện tại (gói `2026-11-27l_man_hinh_sumitomo_tra_cuu`)
**Lý do**: anh Sơn 27/11: màn hình Sumitomo phải nằm đúng chỗ màn hình FANUC (Thông số máy → Tra cứu thông số → Giá trị hiện tại), giao diện Sumitomo.
**Nội dung**: app.js – `isSumiSet` / `sumiScreen(d, onTab)` dựng kiểu `fanucScreen` (đầu: hãng / khuôn / máy; Z-INJ. / TEMP. / CLAMP / TẤT CẢ THÔNG SỐ; ô đổi 24 giờ tô cam + giá trị cũ khi rê chuột; bảng shot gần nhất). `isFanucSet` thêm `!TempH301` (sau 27k máy Sumitomo bị vẽ nhầm giao diện FANUC). Bỏ khung ở trang Hoạt động máy. app.css thêm `.slogo` `.slegend` `.sbottom` `.chg`.
**Đã kiểm tra**: MesWeb thử (localhost:18080, MES_THU, dữ liệu B-09 thật; tài khoản thử đã xoá): B-09 giao diện Sumitomo, TẤT CẢ THÔNG SỐ ↔ quay lại, A-01 vẫn FANUC, không lỗi JS. ĐÃ CÀI 27/11 (web 200).
**Quay lại**: app.js / app.css cũ từ `Backup\`.

## 2026-11-27 (k) – Sumitomo: tên chung FANUC, bỏ chữ Nhật, gửi danh sách mã mọi máy, màn hình máy trên web (gói `2026-11-27k_sumitomo_ten_fanuc_man_hinh`)
**Lý do**: anh Sơn 27/11 (ảnh Z-INJ / SET UP / CLAMP / TEMP máy 40-4132): cập nhật data cho mọi máy Sumitomo III, bỏ chữ Nhật, tên khớp FANUC cùng nghĩa; web hiện giá trị hiện tại giống màn hình dưới máy.
**Nội dung**: SQL 48 (sinh bởi `Scripts\TaoSql48_SumitomoTenFanuc.py`): 92 tag dựng lại, 50 cài đặt đổi sang tên FANUC (HoldPress1, InjSpeed1, CoolTime, TempN1…) + 9 tên riêng, đổi tên ParamCurrent / ParamChange, xoá nhãn Set…, `PushItemList: true`. app.js `sumiScreen()` + app.css `.sumi`: trang Hoạt động máy có "Màn hình máy" 3 tab Z-INJ. / TEMP. / CLAMP, làm mới 10 s, điện thoại tab ở trên. Chi tiết `TaiLieu\Sumitomo_iii.md` mục 13.
**Đã kiểm tra**: MES_THU 2 lần (lần 2 không đổi, 0 ký tự Nhật); MesWeb thử (localhost:18080, MES_THU, dữ liệu B-09 thật, tài khoản thử đã xoá): 3 tab đúng giá trị, máy tính + điện thoại, không lỗi JS mới. ĐÃ CÀI 15:45; 15:46 B-06/B-07/B-08/B-10 nhận danh sách 88 mã; xoá 50 dòng Set… Collector cũ ghi lại trong lúc chưa nạp mẫu.
**Quay lại**: app.js / app.css cũ từ `Backup\`; tên thông số: chạy SQL ngược (đổi tên lại) – không khuyến khích.

## 2026-11-27 (j) – Sumitomo: chỉnh theo dữ liệu thật B-09 (gói `2026-11-27j_sumitomo_chinh_nhan`)
**Lý do**: B-09 nhận danh sách 88 mã lúc 13:51; đối chiếu màn hình Z-INJ: cài đặt khớp, lực kẹp máy gửi kN.
**Nội dung**: SQL 47 – P306 Scale 0.101972 (tf) + đổi giá trị kN đã ghi (> 1000); tên tốc độ / vị trí phun theo cột 1st–4th, V-P; ghi chú T320. Collector: cảnh báo "danh sách vẫn khác" chỉ sau 2 phút (trước báo nhầm vì máy gửi lại danh sách sau 0.4 s).
**Đã kiểm tra**: MES_THU chạy 2 lần; ĐÃ CÀI 13:54 – lực kẹp B-09 388.1 / 386.2 tf. Chi tiết `TaiLieu\Sumitomo_iii.md` mục 12.

## 2026-11-27 (i) – Sumitomo: lưu danh sách mã cột (gói `2026-11-27i_sumitomo_luu_danh_sach_ma`)
**Lý do**: cài 27h (13:47) khởi động lại Collector → 4 máy Sumitomo không gửi lại danh sách mã cột (máy chỉ gửi lúc kết nối lần đầu sau khi bật máy) → shot bị giữ, không ghi 13:47–13:51 (mất ~4 phút shot của B-06/B-08/B-09/B-10). Lỗi có từ driver 26m, lần đầu lộ ra vì trước đó Collector chưa khởi động lại khi máy Sumitomo đang chạy.
**Nội dung**: `SumitomoServer` lưu danh sách mỗi máy vào `Collector\SumitomoItems.txt` khi máy báo loại 5, `Register` nạp lại khi khởi động. File được nạp sẵn danh sách 4 máy từ nhật ký.
**Đã kiểm tra**: ĐÃ CÀI 13:51 – 4 máy dùng danh sách đã lưu, ghi shot ngay; B-09 nhận danh sách mới 88 mã (máy trả OK, gửi lại loại 5), shot có đủ giá trị mới.
**Quay lại**: Collector cũ từ `Backup\`.

## 2026-11-27 (h) – Máy Sumitomo: khai báo thêm 72 mã dữ liệu (gói `2026-11-27h_sumitomo_them_ma`)
**Lý do**: anh Sơn 27/11 gửi bảng mã SSDPM.h (8481 mã) + danh sách cần lấy thêm (`Sumitomo_ConfigJson_v2.json`) – lưu ở `TaiLieu\Sumitomo_BangMa\`.
**Nội dung**: SQL 45 nối thêm 72 tag vào mẫu SUMITOMO-III (22 đo thực tế Kind Process, 50 cài đặt Kind Setpoint; mã đã có thì bỏ qua) + 72 tên ParamLabel; áp suất Scale 10.19716 → kgf/cm². Collector (`SumitomoDriver`): tag Setpoint → `Reading.Setpoints` → giá trị hiện tại + lịch sử thay đổi thông số, không vào Shot.Params. Chi tiết `TaiLieu\Sumitomo_iii.md` mục 10.
**Gửi danh sách mã xuống máy** (anh Sơn đồng ý 27/11, thử B-09): dịch ngược pIjCom.exe / CsDtpModCli.dll (máy gửi) → khung 0x13 trên 8505, loại 5, `X,mã1,…,` – `TaiLieu\Sumitomo_iii.md` mục 11. SQL 46: mẫu thêm `ItemList` (88 mã) + `PushItemList: ["B-09"]`. Collector `DtpIn` / `SendItemList`: gửi 1 lần khi danh sách máy khác, lỗi 60 phút thử lại, không gửi điều kiện ép. `FakeSumi.cs`: `--cong-goc`, giả lập loại 5.
**Đã kiểm tra**: SQL 45/46 chạy 2 lần trên MES_THU (lần 2 không đổi); Collector thử (MES_THU, cổng 18501–18505) ↔ FakeSumi: gửi danh sách 1 lần, máy giả trả OK, báo lại danh sách 100 ô mới, shot giải mã đúng ô (TempH303 117, HoldPressPeak 122×10.197, SetCoolTime 160…), 50 Setpoint vào ParamCurrent, shot không lẫn Setpoint; MES_THU đã trả lại như cũ. ĐÃ CÀI 13:47; thử thật B-09: xem gói (i), (j).
**Quay lại**: Collector cũ từ `Backup\`; tag thừa không hại (máy không gửi thì không có giá trị).

## 2026-11-27 (g) – Chốt nghĩa mã cột máy Sumitomo theo màn hình B-09 (gói `2026-11-27g_sumitomo_chot_ma_cot`)
**Lý do**: anh Sơn 27/11 gửi ảnh màn hình Z-INJ + TEMP máy B-09 (12:47 giờ máy), yêu cầu khớp dữ liệu.
**Kết quả**: khớp với shot 2145454 / 2145455 – S302 (`ChargeEnd_mm`) là **vị trí chuyển V-P**, S301 là **vị trí bắt đầu phun**, P300 máy gửi MPa (212.03 = 2162 kgf/cm²) → **lưu kgf/cm²** (Scale 10.19716 trong mẫu + đổi dữ liệu cũ Shot / Sample / ParamCurrent của máy Sumitomo, chỉ giá trị ≤ 400), H307 là **nước họng liệu (Water)**, H301/302/304/305 = vùng 1/2/4/5; vùng 3, áp giữ, lực kẹp máy không gửi. Chi tiết: `TaiLieu\Sumitomo_iii.md` mục 5b.
**Nội dung**: `Database\44_SumitomoChotMaCot.sql` – đổi nhãn + nhóm (ParamLabel, chỉ mẫu SUMITOMO-III dùng các tên này) và mô tả / đơn vị Tags trong mẫu SUMITOMO-III (`JSON_MODIFY '$.Tags'`, giữ SyncPollMs…). Không đổi tên thông số → dữ liệu cũ giữ nguyên.
**Đã kiểm tra** (MES_THU): chạy 2 lần (lần 2 không đổi gì), JSON hợp lệ, Unicode đúng, 212.03 → 2162.1 (ghi số dạng thường, không e+003). **Chưa cài** trên MES.
**Quay lại**: nhãn sửa ở Danh mục → Tên thông số; áp phun: bỏ "Scale" trong mẫu SUMITOMO-III và chia dữ liệu cho 10.19716.

## 2026-11-27 (f) – Trang Lý do dừng mở nhanh (gói `2026-11-27f_ly_do_dung_tai_nhanh`)
**Lý do**: Nhập liệu → Lý do dừng mỗi lần mở phải đợi tải rất lâu.
**Nguyên nhân** (đo trên DB MES thật 27/11): (1) truy vấn lần dừng đã gộp `/api/downtime/groups` (`Api.DtGroupSql` + 2 truy vấn con `SELECT TOP 1 … FROM k` lấy lỗi máy / ghi chú cho MỖI lần dừng) – SQL Server tính lại cả chuỗi CTE LEAD / SUM OVER trên StatusEvent cho từng dòng: thực tế trên web trung bình 1 933 ms, tối đa 3 753 ms (DMV, 26 lần); đo tay 15,7 s (2 ngày, mọi lần dừng, 253 dòng), 78 s (9 ngày, 664 dòng). (2) Tự nối lý do `DtInherit` (chạy khi mở trang / số đỏ menu, CROSS APPLY TOP 1 trên CTE): trung bình 961 ms, tối đa 1 660 ms (78 lần); khi nhiều sự kiện chưa có lý do (thử 1 342 dòng) 48 s. (3) app.js gọi `/pending` xong mới tải bảng → 3 lần gọi nối tiếp.
**Nội dung**: `DtGroupSql` tính sẵn `a.AlarmText` (ROW_NUMBER theo Sec giảm dần) và `a.Note` (mới nhất) trong 1 lượt, `Ids` có thứ tự (`WITHIN GROUP`); `DowntimeGroups` + thông báo STOP_LONG (Notify.cs) dùng cột mới. `DtInherit`: "lý do của sự kiện có lý do gần nhất trước nó" = đếm dồn `COUNT(ReasonCode) OVER` + `MAX OVER (PARTITION BY máy, lần dừng, C)`. `/api/downtime` (Từng sự kiện): lọc StatusEvent theo ngày trước khi tính LEAD (không qua view `vw_StatusInterval` – view tính LEAD trên cả bảng). app.js: lần đầu tải bảng + tóm tắt song song, không gửi `minMinutes` (server dùng ngưỡng Quản trị đặt). Không SQL, không Collector.
**Sau sửa**: groups 74 ms (2 ngày) / 180 ms (9 ngày) / 10 ms (1 máy); DtInherit 40 ms; Từng sự kiện 50 → 26 ms. So từng dòng bản cũ ↔ mới (bảng tạm, EXCEPT 2 chiều): 0 khác (trừ thứ tự chuỗi Ids và giờ kết thúc lần đang dừng). Rà các trang khác qua DMV: mọi truy vấn còn lại < 220 ms (OEE ca 212 ms, Phân tích 179 ms, Tổng quan 18 ms) – không cùng lỗi. Build OK, `node --check` OK. **Chưa đo**: thời gian API đầu-cuối qua trình duyệt (cần đăng nhập) – sau khi cài xem `KiemTra.sql` (DMV).
**Quay lại**: MesWeb.exe + app.js cũ từ `Backup\`.

## 2026-11-27 (e) – File cài chứng chỉ cho máy tính Windows (gói `2026-11-27e_chung_chi_may_tinh`)
**Lý do**: anh Sơn 27/11: máy tính nội bộ mở https MES bằng Chrome báo `NET::ERR_CERT_AUTHORITY_INVALID` – máy chưa tin chứng chỉ gốc InjectionMES Local CA (trước đây chỉ có hướng dẫn cho điện thoại).
**Nội dung**: `Scripts\TaoBatChungChi.ps1` sinh `Web\wwwroot\CaiChungChi_MES.bat` (UTF-8 không BOM, CRLF) chứa sẵn chứng chỉ gốc base64 → tự xin quyền quản trị (UAC) rồi `certutil -addstore Root`; từ chối UAC thì `certutil -user -addstore Root` (tài khoản hiện tại). `CaiHttps.ps1` gọi script này sau khi xuất ca.cer (đổi CA thì file .bat tự theo) và chép thêm `KetQua\CaiChungChi_MES.bat`. MesWeb: thêm đuôi `.bat` (application/octet-stream) vào danh sách file tĩnh. Trang Cài app Bước 1: nút "Tải file cài chứng chỉ cho máy tính" (máy tính: hiện đầu; điện thoại: hiện cuối); huongdan.html thêm dòng xử lý lỗi.
**Đã kiểm tra**: chứng chỉ nhúng trong .bat giải mã ra đúng từng byte `ca.cer` (thumbprint 525A7D7F…BF06, hết hạn 18/11/2036); app.js `node --check` OK; build MesWeb OK. **Chưa thử**: chạy file .bat trên máy tính thật (Claude không được phép thêm chứng chỉ vào kho trên server).
**Quay lại**: MesWeb.exe + app.js + huongdan.html cũ từ `Backup\`; file .bat để lại không hại.

## 2026-11-27 (d) – Địa chỉ VPN trên trang Cài app (gói `2026-11-27d_dia_chi_vpn_cai_app`)
**Lý do**: anh Sơn: app đang ghi địa chỉ 192.168.70.250, ngoài công ty không vào được; VPN Tailscale của server là 100.111.198.54. **Nội dung**: tuỳ chọn mới `vpnIp` (Cài đặt hệ thống → Chung), trang Cài app hiện cả địa chỉ Wi-Fi công ty và địa chỉ VPN. Không SQL. **Sửa thêm**: trang Menu & tiêu đề – ▲▼ không còn nhảy lên đầu trang (vẽ lại giữ vị trí cuộn, giữ con trỏ ở nút vừa bấm; thử: cuộn 700, bấm ▼ 2 lần, cuộn giữ ~650–700). **Đã cài** 27/11 08:28 (THÀNH CÔNG). **Đã làm sau đó**: chạy lại `Scripts\CaiHttps.ps1` – chứng chỉ server thêm 100.111.198.54, MesWeb khởi động lại, https://100.111.198.54:8443 / https://192.168.70.250:8443 / http://100.111.198.54:8080 đều 200. (Trước đó: chứng chỉ hiện chỉ ghi IP 192.168.70.250 / 192.168.10.10 nên `https://100.111.198.54:8443` bị cảnh báo – cần chạy lại `Scripts\CaiHttps.ps1` (cấp lại chứng chỉ server cùng CA, tự thêm 100.x; khởi động lại MesWeb ~10 giây).

## 2026-11-27 (c) – Menu & tiêu đề sửa / tạo trên web (gói `2026-11-27c_menu_tieu_de`)
**Lý do**: anh Sơn 27/11: tên tiêu đề, danh mục nằm trong mục nào, sắp xếp… phải sửa và tạo được trên hệ thống. Anh chọn: đổi tên + biểu tượng, sắp xếp + chuyển trang giữa các nhóm, tạo nhóm menu mới (không làm trang liên kết ngoài).
**Nội dung**: trang **Hệ thống → Menu & tiêu đề** (`pageMenuCfg`, `MenuLayout.cs`, `/api/menu`): lưu `WebSetting 'Menu'` = bố cục nhóm (id, tên, biểu tượng, danh sách trang, cờ custom) + ghi đè tên / tên ngắn / biểu tượng của trang. `applyMenu()` trong app.js ghép lên `PAGES` / `HUBS` lúc đăng nhập (`MENU_DEF` giữ mặc định trong code): trang mới của bản cập nhật sau tự về nhóm mặc định, nhóm mới của code tự thêm. Nhóm tự tạo (mã `c_…`) hiện tên nhóm ngay cả khi chỉ có 1 trang, xoá được (trang chuyển về nhóm đầu); nhóm có sẵn chỉ đổi tên. Máy chủ chỉ kiểm tra ký tự / độ dài. Menu điện thoại + 3 nút dưới cùng theo tên / biểu tượng mới. Không có SQL mới.
**Đã kiểm tra** (MesWeb thử + MES_THU): đổi tên nhóm / trang / biểu tượng, tạo nhóm "Bảo trì" chuyển trang Truyền thông vào, menu máy tính + menu điện thoại hiện đúng, mã nhóm sai bị 400, Trả về mặc định xoá hết; giao diện trang chỉnh ở máy tính + điện thoại.
**Đã cài** 27/11 07:10 (THÀNH CÔNG): web 200, 3 dịch vụ chạy, file khớp bản build.
**Quay lại**: Trả về mặc định ngay trong trang, hoặc MesWeb.exe + app.js cũ từ `Backup\`.

## 2026-11-27 (b) – VPN: tài khoản được dùng VPN (gói `2026-11-27b_vpn_tai_khoan`)
**Lý do**: anh Sơn 27/11 muốn vào MES bằng 4G; chọn VPN, có tuỳ chọn ai được dùng VPN trong trang tài khoản. Chọn Tailscale + cờ trên tài khoản (không mở cổng router).
**Nội dung**: `AppUser.VpnAccess` (SQL 43; Quản trị hiện có = 1, còn lại 0); `NetZone.IsLan` (192.168/16, 10/8, 172.16/12, loopback, link-local, IPv6 nội bộ + "Dải mạng nội bộ thêm"); `NetZone.Blocked` kiểm tra khi đăng nhập (sau khi mật khẩu đúng), khi khôi phục từ "ghi nhớ đăng nhập" và ở MỌI yêu cầu API (phiên bị cắt nếu đổi sang mạng ngoài). Cài đặt hệ thống: `vpnRestrict` (mặc định bật), `lanExtra`. Trang Người dùng: ô "Cho dùng VPN" + cột VPN; nhật ký ghi thay đổi và "Đăng nhập bị chặn". Trang **Hệ thống → VPN truy cập từ ngoài** (`Vpn.cs`, `pageVpn`): loại VPN (hiện Tailscale), tài khoản, khoá xác thực `tskey-…` (DPAPI, WebSetting 'Vpn'), Kết nối (`tailscale up --unattended`, khoá qua file tạm xoá ngay; không có khoá thì trả link đăng nhập), Ngắt, Đăng xuất VPN, Thử kết nối (7 mục), bảng thiết bị trong mạng VPN. Hướng dẫn cài Tailscale: `TaiLieu\HUONG_DAN_VPN_TAILSCALE.md`.
**Đã kiểm tra** (MES_THU + MesWeb thử): phân loại 12 địa chỉ (LAN / 100.x / 8.8.8.8 / IPv6 / sai định dạng) đúng; `/api/users` trả VpnAccess; lưu tick bật / tắt đúng DB + nhật ký; đăng nhập sai vẫn 401; trang VPN: đọc trạng thái, Thử kết nối (server đã cài Tailscale 1.104.7, chưa đăng nhập → 4 mục Đạt / 3 Chưa đạt đúng), Kết nối trả link đăng nhập, khoá sai định dạng bị từ chối, giao diện máy tính + điện thoại. **Chưa thử**: kết nối thật có khoá xác thực, truy cập qua Tailscale / 4G.
**Đã cài** 27/11 06:51 (THÀNH CÔNG; lần đầu SQL 43 thiếu `USE MES` nên dừng trước khi thay file – đã sửa và cài lại): cột VpnAccess (admin = 1), web 200, 3 dịch vụ chạy.
**Quay lại**: MesWeb.exe cũ từ `Backup\`; cột VpnAccess để lại không hại.

## 2026-11-27 (a) – Cài đặt hệ thống trên web + rà giao diện (gói `2026-11-27a_cai_dat_he_thong`)
**Lý do**: anh Sơn 26/11: (1) kiểm tra lại toàn bộ giao diện, xử lý lỗi hiển thị; (2) mọi mục tuỳ chọn để Quản trị cài trên giao diện, không sửa code chỉ để thêm / đổi tuỳ chọn – áp dụng mọi tính năng. Anh chọn đưa lên cả 4 nhóm + 3 danh mục + sửa 2 chỗ lệch / trùng.
**Rà giao diện** (công cụ `CongCu\KiemTraGiaoDien.js` mở rộng: mọi trang × mọi tab × 3 cỡ 1366×768 / 768×1024 / 375×812, kèm lỗi JS + thông báo lỗi): sửa thanh cuộn ngang bị khuất ở Shot theo giờ, Mẫu check sheet, Sao lưu → Lịch sử, Truyền thông → Máy đúc (bảng tự lấp chỗ còn lại / giới hạn cao chỉ trên máy tính); nút lý do dừng trên điện thoại xuống 2 dòng thay vì cắt chữ. Phát hiện + sửa: Phân tích → Lỗi đúc lỗi SQL (GROUP BY truy vấn con) sau khi đổi loại phế; đổi mã ghi nhớ đăng nhập (gói 26p) làm mất đăng nhập nếu phản hồi mang mã mới bị mất → mã cũ còn 1 ngày, sau 2 phút vẫn gửi mã cũ thì cấp lại.
**Nội dung**:
- `SysSettings` (`src\InjectionCollector\Core\SysSettings.cs`, MesWeb liên kết): khai báo ~60 tuỳ chọn (nhóm, nhãn, mặc định, giới hạn, đơn vị), lưu `WebSetting 'System'` (chỉ khoá đã đổi), đọc lại mỗi 60 giây. Trang **Hệ thống → Cài đặt hệ thống** (`pageSysCfg`) tự vẽ từ khai báo; `/api/system/ui` gửi ngưỡng hiển thị cho trình duyệt (`sysv()`).
- Collector: cửa sổ Chạy (hệ số / tối thiểu / chưa chuẩn), mở cửa lấy hàng (× chu kỳ / chưa chuẩn), tự nhận máy mở cửa (số lần / giờ), MaxShotJump, bù shot (tối đa / hệ số chu kỳ), ghi Mất kết nối khi dịch vụ ngừng, chu kỳ OEE, giữ log – theo cài đặt.
- MesWeb: giờ phiên, ngày ghi nhớ (0 = tắt), khoá sai mật khẩu (lần / phút / thời gian khoá), độ dài + chữ & số mật khẩu, lệch số đếm khuôn (shot / %), giữ ảnh (năm), giám sát (ngày), log (ngày), thông báo (ngày), báo cáo khách (ngày), sao lưu quá hạn (giờ). Bỏ báo "ổ < 10 %" trùng với loại "Ổ đĩa máy chủ sắp đầy".
- SQL 42: `usp_PurgeOldData` đọc thời hạn từ cài đặt (backup_database.bat bỏ `@KeepShotDays = 730`); `vw_MoldShotStatus` Sắp hạn / Quá hạn theo đúng ngưỡng thông báo MOLD_DUE / MOLD_OVER + chu kỳ BD mặc định theo cài đặt; danh mục `ParamGroup` / `ParamLabel` (124 tên từ app.js) / `RejectKind` (bỏ CK Kind IN (0,1); Phân tích dùng cờ IsStartup).
- Web: màu OEE, thay khuôn, chu kỳ chậm, sức khoẻ truyền thông / máy chủ, sao lưu, tự làm mới Tổng quan, IP server trang Cài app theo cài đặt; tên / nhóm thông số và nút loại phế theo danh mục.
**Đã kiểm tra** (MES_THU + MesWeb thử :8091 + Collector thử): SQL 42 chạy 2 lần; view khuôn đổi cấp BD khi đổi chu kỳ mặc định, thủ tục dọn in đúng thời hạn từ cài đặt (trong giao dịch, hoàn tác); lưu cài đặt: chặn ngoài giới hạn / số lẻ / OEE vàng > xanh, ô trống = mặc định, `/api/system/ui` cập nhật ngay, nhật ký ghi thay đổi; Collector đọc cài đặt, 17 máy chạy, bù shot; rà giao diện lại 3 cỡ: 0 lỗi. Chưa thử: nhập SP lỗi qua web (trang SP lỗi đang tắt ở MES_THU), khoá đăng nhập thực tế.
**Đã cài** 27/11 06:30 (THÀNH CÔNG): SQL 42 (124 tên thông số, 7 nhóm, 2 loại phế, bỏ CK), web 200, Collector 30 máy chạy lại, không lỗi.
**Quay lại**: Web / Collector cũ từ `Backup\`; SQL 42 để lại không hại (bản cũ dùng mặc định cũ).

## 2026-11-26 (u) – Sao lưu: thông báo hiện đúng kết quả lần vừa chạy (gói `2026-11-26u_thong_bao_sao_luu`)
**Lý do**: anh Sơn bấm Thử kết nối trên server – thử thành công (BackupRun #3–5 CloudOk = 1) nhưng thông báo lại hiện lỗi của lần sao lưu cũ ("Dừng giữa chừng") nên tưởng chưa được.
**Nội dung**: app.js `pageBackup`: chạy xong thì lấy đúng dòng BackupRun vừa chạy (`runId`) để báo: "Thử kết nối: … → đường dẫn" hoặc "Sao lưu ngay: LỖI – …".
**Đã kiểm tra** (bản thử :8091): bấm Thử kết nối → "Thử kết nối: Kết nối thư mục … được (đã xóa file thử). → …".

## 2026-11-26 (t) – Sao lưu Drive iNET: sửa lỗi địa chỉ có "/drive" (gói `2026-11-26t_sua_dia_chi_drive`)
**Lý do**: anh Sơn 26/11 sao lưu trên server báo "config.json dòng 1: Giá trị không hợp lệ" – ô Địa chỉ nhập `https://mail.kbtech.biz/drive` → lệnh đăng nhập gửi tới `/drive/api/user/login` nhận về trang web (không phải JSON).
**Nội dung**: `InetDriveTarget.Origin()` chỉ lấy `https://máy` (bỏ /drive, /my-files, dấu / cuối; thiếu https:// thì thêm) – khi tạo kết nối và khi lưu cài đặt; trả lời không phải JSON → báo "kiểm tra Địa chỉ"; MesWeb khởi động đánh dấu lần sao lưu dở dang (EndAt trống) là lỗi "Dừng giữa chừng".
**Đã kiểm tra** (bản thử :8091): `https://mail.kbtech.biz/drive`, `mail.kbtech.biz/`, `…/drive/my-files` đều lưu thành `https://mail.kbtech.biz`; thử kết nối với tài khoản giả gọi đúng lệnh đăng nhập (báo sai tài khoản, không còn lỗi JSON).
**Quay lại**: Web cũ từ `Backup\`.

## 2026-11-26 (s) – Sao lưu lên Drive iNET (mail.kbtech.biz) (gói `2026-11-26s_drive_inet`)
**Lý do**: anh Sơn 26/11: thử đăng nhập Drive iNET để hoàn thiện loại nơi lưu Drive iNET của trang Sao lưu dữ liệu.
**Cách làm**: anh đăng nhập mail.kbtech.biz trong trình duyệt của Claude (Claude không gõ mật khẩu); Claude ghi lại các lệnh trang Drive gọi (chỉ trong thư mục thử `MES_ThuNghiem`, đã xóa hẳn sau khi thử, không đụng file khác).
**Nội dung**: `InetDriveTarget` (`src\MesWeb\Backup.cs`): đăng nhập `/api/user/login` (account, password, fingerPrintId cố định theo máy) → cookie `onemail-session`, hết phiên (401) tự đăng nhập lại; tài khoản bật 2 lớp → báo rõ. Liệt kê `user-fm-list` (page_size 50, lật trang). Tải lên ≤ 200 MB: `user-fm-fast-upload-file` → PUT S3 → xác nhận `upload_custom`, rồi so kích thước. Xóa bản cũ: chuyển thùng rác → xóa hẳn đúng file. Web: bỏ dòng "chưa hoàn thiện".
**Đã kiểm tra** (MesWeb thử :8091 + tài khoản Drive thật anh nhập trên trang): Thử kết nối OK; Sao lưu ngay → `MES_ThuNghiem/2026/MES_20261126_2318.7z` 4,9 MB, liệt kê đúng; 35 bản giả 01/09–05/10 + sao lưu lần nữa → xóa đúng 5 bản (02–06/09), còn 32 (30 ngày + đầu tháng 9 / 11), thùng rác Drive trống (xóa hẳn). Lỗi page_size 500 (Drive chỉ nhận ≤ 50) phát hiện khi thử – đã sửa. Đã xóa tài khoản / mật khẩu khỏi MES_THU.
**Đã cài** 26/11 23:21 (THÀNH CÔNG), web 200.
**Quay lại**: Web cũ từ `Backup\`.

## 2026-11-26 (r) – Trang "Sao lưu dữ liệu" trên web (gói `2026-11-26r_trang_sao_luu`)
**Lý do**: anh Sơn 26/11: làm tính năng sao lưu DB trên giao diện web – chọn loại cloud, tài khoản / mật khẩu cloud, mật khẩu mã hóa và các tùy chọn khác (`PHUONG_AN_SAO_LUU_CLOUD.md`).
**Nội dung**:
- SQL 41: bảng `BackupRun` (lịch sử). Cài đặt ở `WebSetting 'Backup'`.
- `src\MesWeb\Backup.cs`: lịch (mặc định TẮT; lịch Auto dùng lại .bak của tác vụ 02:00 nếu có trong 2 giờ, chạy `usp_PurgeOldData`), `BACKUP … COMPRESSION, CHECKSUM` + `RESTORE VERIFYONLY` bằng tài khoản Windows của dịch vụ (SYSTEM), 7z AES-256 `-mhe=on` (+ file cấu hình tùy chọn), chép thư mục thứ 2 (+ ảnh mới), `ICloudTarget`: Thư mục / NAS (đăng nhập ổ mạng `WNetAddConnection2`), Email SMTP, Drive iNET (chưa xong – báo lỗi rõ), giữ N ngày + N bản đầu tháng, thử lại N lần cách 10 phút; Thử kết nối (tải lên + xóa file nhỏ); Khôi phục thử vào `MES_KIEMTRA_SAOLUU` rồi xóa; tải về chỉ .7z. Mật khẩu DPAPI LocalMachine, API không trả mật khẩu; nhật ký thao tác ghi thay đổi (không có mật khẩu). Thông báo *Sự cố hệ thống MES*: lần sao lưu lỗi, nơi lưu ngoài quá 26 giờ.
- Web: Hệ thống → **Sao lưu dữ liệu** (Quản trị), 3 tab Cài đặt / Lịch sử / Khôi phục, gọn trên điện thoại.
**Đã kiểm tra** (MesWeb thử :8091, MES_THU): thử kết nối thư mục OK; sao lưu ngay: .bak 53,5 MB → .7z 4,9 MB, chép + lên "nơi lưu ngoài" (thư mục tạm) OK; .7z sai mật khẩu không mở được (cả tên file); khôi phục thử từ .7z: 38 máy, 191 khuôn, 59 037 shot, 18 người dùng, DB tạm đã xóa; giữ bản: 87 file → 32 (30 ngày + đầu tháng 9, 10); lỗi NAS không thấy máy, SMTP sai tên, Drive iNET, mật khẩu nhập lại không khớp đều báo rõ; mật khẩu trong DB dạng `dp:…`; điện thoại không tràn ngang. Chưa thử: lịch Auto (bản thử chạy /nojobs), email gửi thật, NAS thật.
**Đã cài** 26/11 23:06 (THÀNH CÔNG): BackupRun có trên MES, web 200, API trang mới trả 401 khi chưa đăng nhập (đúng).
**Quay lại**: Web cũ từ `Backup\` (bảng BackupRun để lại không hại).

## 2026-11-26 (q) – Collector không bỏ dữ liệu khi SQL Server cắt kết nối (gói `2026-11-26q_collector_giu_lenh_khi_mat_ket_noi`)
**Lý do**: lúc cài 26p, SQL 40 cắt kết nối (`WITH ROLLBACK IMMEDIATE`) → Collector coi "The connection is broken and recovery is not possible" là lỗi dữ liệu, bỏ 11 497 lệnh ghi (mất 2 shot A-01, A-25). Anh Sơn: sửa rồi push và cài.
**Nội dung**: `Core\Db.cs IsDataError`: lỗi "connection is broken" → mất kết nối tạm (giữ lệnh, thử lại sau 5 giây); lỗi còn nghi → `Alive()` (SELECT 1, chờ 5 giây): SQL không trả lời = mất kết nối, chỉ bỏ lệnh hỏng khi SQL vẫn trả lời.
**Đã kiểm tra**: Collector thử → MES_THU, cắt kết nối 2 lần: 0 lệnh bị bỏ, ghi tiếp; shot đủ (13 / 13).
**Quay lại**: `Collector\InjectionCollector.exe` cũ từ `Backup\`.

## 2026-11-26 (p) – Sức khỏe hệ thống (sao lưu), DB chịu tải + dọn dữ liệu cũ, bảo mật web (gói `2026-11-26p_suc_khoe_rcsi_bao_mat`)
**Lý do**: anh Sơn 26/11: rà soát hạng mục nâng cấp → làm hạng mục 2 (sức khỏe hệ thống), 3 (RCSI + dọn theo lô), 4 (bảo mật web). Hạng mục 1 (sao lưu lên cloud Drive mail.kbtech.biz): chỉ lập phương án `PHUONG_AN_SAO_LUU_CLOUD.md`.
**Nội dung**:
- Web – Giám sát truyền thông → Máy chủ: ô **Sao lưu gần nhất** (file `MES_*.bak` mới nhất trên các ổ cố định, `<ổ>\MES_Backup`; đỏ khi quá 26 giờ), ổ dữ liệu ghi đúng tên ổ chứa ảnh (server: D:, trước ghi nhầm "E"); thông báo SYS_DISK cũng đúng tên ổ. Thông báo **Sự cố hệ thống MES** báo thêm "Sao lưu dữ liệu quá hạn" (quá 26 giờ không có bản mới).
- SQL 40: bật `READ_COMMITTED_SNAPSHOT` (cắt kết nối vài giây, Collector / web tự nối lại); `usp_PurgeOldData` xóa theo lô 4 000 dòng + thời hạn giữ (anh chốt): StatusEvent / AlarmLog / AuditLog 2 năm (StatusEvent giữ lần cuối trước mốc của mỗi máy), Notification đã hết sự cố 90 ngày, LoginToken hết hạn; ParamChange giữ mãi. Chạy 02:00 cùng sao lưu.
- Bảo mật: vào bằng HTTPS → cookie `__Secure-mes_sid` / `__Secure-mes_rem` có cờ Secure (HTTP giữ tên cũ – dùng xen kẽ http / https không đè nhau; đăng xuất xóa cả 2); KHÔNG ép HTTP → HTTPS (anh chốt). Mã ghi nhớ đăng nhập đổi mới mỗi lần tự đăng nhập (mã cũ còn 2 phút cho yêu cầu song song; chỉ 1 yêu cầu được đổi). `api()` chờ tối đa 60 s (180 s khi gửi ảnh lớn) rồi báo "Không kết nối…" (nháp ngoại tuyến xử lý như mất mạng). Xuất CSV: ô bắt đầu bằng `= + - @` (không phải số) thêm `'` – chặn công thức Excel.
**Đã kiểm tra**: MesWeb thử (MES_THU, :8091): tab Máy chủ hiện "Ổ D:" + sao lưu 26/11 02:00 (46,5 MB); khởi động lại → 4 yêu cầu song song chỉ tạo 1 mã ghi nhớ mới, mã cũ còn 2 phút; lọc CSV giữ `-0.03`, chặn `=1+2`, `@SUM`, `+84…`. SQL 40 trên MES_THU (anh cho phép 26/11): chạy 2 lần OK (lần 2 "đã bật sẵn"), RCSI bật; thử dọn với thời hạn 3 ngày / 1 ngày trong giao dịch rồi hoàn tác: StatusEvent 13 260 → 6 248, AlarmLog 5 840 → 2 957 (cảnh báo đang mở giữ), AuditLog 451 → 131, Notification 2 927 → 92 (NotificationUser 41 171 → 1 310 theo), không máy nào mất trạng thái đầu kỳ; lô 4 000 dòng: 0,7 s; thời hạn thật (2 năm) 27 ms. HTTPS chưa thử (bản thử chỉ có HTTP).
**Đã cài** 26/11 22:44 (THÀNH CÔNG): RCSI bật trên MES, web 200, Collector ghi lại ngay. Phát hiện: lúc ngắt kết nối Collector bỏ 11 497 lệnh ghi (lỗi "connection is broken…" bị coi là lỗi dữ liệu) – mất 2 shot (A-01, A-25), dữ liệu mẫu đủ.
**Quay lại**: Web cũ từ `Backup\`; RCSI để bật không hại (tắt: `ALTER DATABASE MES SET READ_COMMITTED_SNAPSHOT OFF WITH ROLLBACK IMMEDIATE`); thủ tục dọn bản cũ ở `05_Upgrade_v2.sql`.

## 2026-11-26 (o) – Kho ảnh dùng chung: một quy tắc thư mục / tên cho mọi loại ảnh (gói `2026-11-26o_kho_anh_chung`)
**Lý do**: anh Sơn 26/11: thư mục ảnh bộ đếm shot và ảnh check sheet không đồng bộ tên / đường dẫn; sửa để sau này lưu ảnh ở mục mới không cần sửa code. Anh chọn gốc `D:\MES_Anh` + tên mục đầy đủ.
**Nội dung**:
- `PhotoStore` (MesWeb): mọi ảnh = `<Root>\<Mục>\yyyy\MM\<tiền tố>_yyyyMMdd_HHmmss_<6 ký tự>.jpg`. Root = `AnhDir` trong config; chưa ghi = `MES_Anh` cùng chỗ với `PhotoDir` cũ (server: `D:\MES_Anh`). Mục: `BoDemShot`, `CheckSheet`, `XuLyBatThuong`, `LoiDuc`. Hàm chung `Save(mục, …)` / `Read` / `Send` / `Write` / `Delete` (chặn đường dẫn ra ngoài Root) + dọn ảnh quá hạn mọi mục (`PhotoKeepYears`). Mục mới: chỉ gọi `PhotoStore.Save("TenMuc", …)`.
- `PhotoStore.MigrateOld()` lúc MesWeb khởi động: chuyển ảnh cũ (`D:\MES_AnhBoDem\yyyy\MM`, `CS\…`, `Loi\…`) sang mục mới (giữ tên file), sửa đường dẫn trong `MoldCounter.PhotoFile/CropFile`, `CsPhoto.FileName` (SlotKey 'ACT' → XuLyBatThuong), `Reject.PhotoFile`; thư mục cũ rỗng thì xóa. Chạy lại không đổi gì.
- Bỏ `MoldShotApi.PhotoDir`; MoldShot / CheckSheet / Analysis / ShotReport / CommMonitor dùng PhotoStore. Script `CaiServerMoi`, `ChuyenDuLieuSangODCung`, `XuatChuyenMay`, `CongCu\XuatDuLieuOCR` dùng `AnhDir` / `MES_Anh` (nhận cả thư mục cũ).
**Đã kiểm tra**: MesWeb thử (MES_THU) + bản sao ảnh: chuyển 36 file / sửa 37 đường dẫn đúng mục, ảnh không còn vẫn sửa đường dẫn, file lạ giữ lại ở thư mục cũ; đọc ảnh cũ / ảnh vùng số qua API 200; lưu số đếm mới → `BoDemShot\2026\11\K29_K_…jpg` + `_so.jpg`.
**Đã cài** 26/11 22:11 (THÀNH CÔNG): chuyển 43 ảnh sang `D:\MES_Anh` (BoDemShot 42, CheckSheet 1), sửa 43 đường dẫn; `D:\MES_AnhBoDem` còn 2 file thử không có trong DB (giữ lại).
**Quay lại**: cài lại `Web\MesWeb.exe` cũ từ `Backup\` VÀ chuyển ảnh về cách cũ (đường dẫn trong DB đã đổi) – nên sửa tiếp thay vì quay lại.

## 2026-11-26 (n) – Gọn danh mục Máy: bỏ mục trùng Mẫu cấu hình / không dùng (gói `2026-11-26n_gon_danh_muc_may`)
**Lý do**: anh Sơn 26/11: setup máy vẫn còn chọn Giao thức giống trong mẫu – bỏ đi, kiểm tra và bỏ các mục trùng / không dùng (anh chọn bỏ cả 4 mục).
**Nội dung**:
- SQL 39: bỏ `Machine.Protocol` (giao thức = của mẫu; máy không mẫu = không đọc), `Machine.PollIntervalMs` (mọi máy 1000 – nay là khóa `PollIntervalMs` trong mẫu, mặc định 1000), `Machine.ConfigJson` (Cấu hình riêng, 0/37 máy dùng – máy nào còn thì tự tạo mẫu `RIENG-<mã>`), `MachineTemplate.Active` (không dùng). 7 máy 'None' (A-15..A-18, B-12..B-14) bỏ mẫu ROBOSHOT gán nhầm. Giá trị cũ → `MachineConfigBackup` (Note "SQL 39: …"). `fn_MachineConfig` = mẫu + `ScrewDiameter`.
- Collector `Db.LoadMachines`: JOIN mẫu, giao thức của mẫu, chu kỳ đọc từ cấu hình.
- Web: form Máy bỏ Giao thức / Chu kỳ đọc / Cấu hình riêng; bật thu thập phải có mẫu, mẫu Focas/SumitomoIII/ModbusIO cần IP. Form Mẫu bỏ Đang dùng. `99_SelfTest.sql`, README mục 4 sửa theo.
**Đã kiểm tra**: MES_THU: SQL 39 chạy 2 lần, nhánh cấu hình riêng (tạo RIENG-A-03, Port 8194) + chu kỳ 500 ms (ghi vào mẫu); Collector thử nạp 17/17 máy có mẫu, D32 A-01/A-02 đúng; web lưu / báo lỗi đúng.
**Đã cài**: 26/11/2026 19:39 – THÀNH CÔNG (SQL 39 OK, còn 0 cột cũ; Collector chạy 30 máy, A-01/A-02 D32; web 200).
**Quay lại**: bản cũ không chạy với DB đã bỏ cột – thêm lại cột từ `MachineConfigBackup` rồi cài bản cũ từ `Backup\`.

## 2026-11-26 (m) – Giao thức mới SumitomoIII: đọc máy ép SUMITOMO (gói `2026-11-26m_giao_thuc_sumitomo`)
**Lý do**: anh Sơn 26/11: tạo giao thức riêng cho máy Sumitomo theo bàn giao 21/11 (`TaiLieu\Sumitomo_iii.md`, `TaiLieu\Sumitomo_ConfigJson.json`).
**Nội dung**:
- Collector: `Drivers\SumitomoDriver.cs` – `SumitomoServer` (1 server chung, 4 cổng 8501/8502/8504/8505, mở khi có máy SumitomoIII đầu tiên), phân máy theo IP nguồn; 8501 hỏi shot `SyncPollMs` → hàng đợi trong bộ nhớ → ACK; 8502 ACK, loại 5 = danh sách mã cột, loại 9/11/4/6 ghi log khi đổi; 8504 upload OK / download FFFC (chỉ đọc); IP lạ / máy tắt: đóng kết nối không ACK (15 s sau khi bộ đọc dừng). `SumitomoDriver.Read()` trả 1 shot / lần (cũ nhất trước), map theo `Code`, `Reading.ShotTime` = lúc nhận. `MachineRunner`: `CreateDriver` "sumitomoiii"; shot dùng `r.ShotTime` nếu có (không lùi trước shot cũ, không vượt hiện tại); Sumitomo chờ kết nối lại 5 s (không giãn tới 60 s).
- SQL 38: `CK_Machine_Protocol` thêm 'SumitomoIII'; mẫu `SUMITOMO-III` (20 tag theo bản đồ 21/11).
- Web: Protocol SumitomoIII (Máy + Mẫu); `CheckTags` trùng mã cột; máy Sumitomo bật thu thập phải có IP + mẫu; `tagEditor` bộ cột Sumitomo (Mã cột, Đơn vị, Mô tả); `PLABELS` thông số Sumitomo.
- `Scripts\CapNhat.ps1` bước 2c: `TuongLua.txt` trong gói → mở cổng TCP vào (LocalSubnet). Gói 26m mở 8501,8502,8504,8505.
- `CongCu\SumitomoGiaLap\FakeSumi.cs`: máy giả lập (build: `csc -out:FakeSumi.exe FakeSumi.cs`; chạy `FakeSumi.exe [IP máy chủ] --giay 60 --shot 6 --dem 2139422`).
**Đã kiểm tra**: Collector thử trên MES_THU + FakeSumi: handshake 4 cổng, ACK đúng, 12/12 shot ghi đúng giá trị + thời điểm (2 s/shot), máy ngắt kết nối vẫn ghi hết shot đã nhận, IP lạ bị từ chối; web: bảng tag Sumitomo, các kiểm tra lưu. CHƯA thử máy thật, chưa thêm máy Sumitomo nào vào MES.
**Quay lại**: tắt thu thập các máy SumitomoIII (Collector đóng cổng ở lần khởi động sau) hoặc cài lại Collector cũ từ `Backup\`.

## 2026-11-26 (l) – Mẫu cấu hình dùng chung cho máy đúc + cột Đường kính trục vít (gói `2026-11-26l_mau_cau_hinh_may`)
**Lý do**: anh Sơn 26/11: giải thích / tối ưu JSON cấu hình máy → chốt làm mẫu dùng chung, đường kính trục vít thành 1 cột nhập. 37 máy đang giữ 37 bản ConfigJson ~14,5 KB giống hệt nhau (105 tag), chỉ khác ScrewDiameter.
**Nội dung**:
- SQL 37: `dbo.MachineTemplate` (Code, Name, Protocol, ConfigJson, Note, Active); `Machine.TemplateCode` (FK) + `Machine.ScrewDiameter` decimal(5,1) 10–200; `dbo.fn_MachineConfig(MachineId)` = mẫu + cấu hình riêng (khóa cấp 1 ghi đè) + ScrewDiameter (cột); máy không mẫu, không đường kính → trả nguyên ConfigJson. Chuyển đổi 1 lần: mẫu `ROBOSHOT-S2000I` từ cấu hình phổ biến nhất (bỏ ScrewDiameter, CycleTimeTag/AutoModeTag/AlarmTag rỗng, Blocks []); máy giống mẫu → gán mẫu, ConfigJson = NULL; bản cũ ở `dbo.MachineConfigBackup`.
- Collector `Db.LoadMachines`: đọc `dbo.fn_MachineConfig(MachineId)`; lỗi 4121/208/207 (DB chưa có SQL 37) → đọc ConfigJson như cũ.
- Web `Api.cs`: danh mục `machinetemplate`; Machine thêm cột Mẫu cấu hình (select lấy từ DB – `Col.From`), Đường kính trục vít, ConfigJson đổi nhãn "Cấu hình riêng"; `CheckTags` (trùng tên / trùng địa chỉ PMC), kiểm tra đường kính, FANUC bật thu thập phải có mẫu, mẫu không ghi ScrewDiameter, giao thức mẫu = máy. `app.js`: tab "Mẫu cấu hình máy", `tagEditor` (nút "Bảng tag": sửa tag dạng bảng, tô đỏ trùng, ghi lại JSON mỗi tag 1 dòng, giữ khóa lạ), select không bắt buộc có "(không chọn)".
**Cách cập nhật**: `CAP_NHAT.bat` (Database\37 + Web + Collector).
**Đã kiểm tra**: MES_THU: 37/37 máy chuyển sang mẫu; cấu hình sau ghép giống cấu hình cũ ở cả 37 máy (so từng khóa / tag), cả sau khi mở Bảng tag rồi Lưu; các lỗi nhập đều bị chặn đúng; xóa mẫu đang dùng bị chặn. Collector chỉ build.
**Quay lại**: `UPDATE m SET ConfigJson = b.ConfigJson FROM dbo.Machine m JOIN dbo.MachineConfigBackup b ON b.MachineId = m.MachineId` rồi cài lại Collector cũ (Backup\).

## 2026-11-26 (k) – Máy mở cửa lấy hàng: cửa mở tối đa 1 chu kỳ chuẩn vẫn tính Chạy (gói `2026-11-26k_mo_cua_toi_da_chu_ky`)
**Lý do**: anh Sơn 26/11: thời gian dừng mở cửa tối đa bằng chu kỳ chuẩn; chốt: quá 1 chu kỳ → cả lần mở cửa là Dừng (từ lúc mở), khuôn chưa có chu kỳ chuẩn → 60 s.
**Nội dung**: `MachineRunner`: `_doorSince` (lúc EMERGENCY bật), máy `doorLike` (tự nhận biết): mở <= `_stdCycle ?? 60` s → `doorRun` (giữ Chạy nếu đang Chạy), quá → `doorIdle` Dừng "MỞ CỬA", `at` = `_doorSince`. Máy chưa nhận biết giữ logic 26j.
**Cách cập nhật**: `CAP_NHAT.bat` (Collector\InjectionCollector.exe).
**Đã kiểm tra**: build x86; số liệu 6 h: A-11 chu kỳ chuẩn 55 s, mở cửa TB 15 s (10/312 lần > 45 s); A-02 28 s / TB 10 s. Chưa thử máy thật.

## 2026-11-26 (j) – EMERGENCY khi vẫn ra shot không tính Lỗi; lý do dừng tự nối (gói `2026-11-26j_emergency_ly_do_tu_noi`)
**Lý do**: anh Sơn 26/11: A-11 gán "Không có KHSX" rồi 2 phút sau lại báo chưa có lý do.
**Nguyên nhân**: A-11 LỖI "EMERGENCY" ~37 s / CHẠY ~10 s lặp liên tục nhưng vẫn ra shot (1 / ~48 s); mỗi LỖI mới là sự kiện dừng mới chưa có lý do. 24 h qua: A-02 1 874 lần EMERGENCY, A-11 996, A-04 108, A-08 73, A-07 57 – giờ chạy / OEE bị tính thấp.
**Nội dung**: `MachineRunner.Process`: `emgOnly` (cờ emergency, không alarm thật) + còn shot trong cửa sổ chạy → bỏ cờ lỗi (Chạy); hết shot → Lỗi tính lùi từ shot cuối + 1 chu kỳ. `Api.DtInherit(run)`: UPDATE sự kiện dừng chưa có lý do nhận lý do / ghi chú của sự kiện có lý do gần nhất trước nó trong cùng lần dừng (DtGroupSql), `UpdatedBy` "… (tự nối)", `RecalcOee`; gọi trong `DowntimeGroups` / `DowntimePending`, tối đa 1 lần / 20 s, 36 h gần nhất.
**Bổ sung (anh Sơn: A-11 mở cửa lấy hàng bằng tay, mỗi lần mở cửa báo EMERGENCY; không muốn tùy chọn từng máy)**: `MachineRunner` tự nhận biết máy mở cửa – hàng đợi `_emgShots` (shot ra sau 1 lần EMERGENCY), >= 5 lần / 2 giờ → `doorLike`: hết shot mà EMERGENCY = Dừng, AlarmText "MỞ CỬA"; máy khác = Lỗi. Đã gỡ tùy chọn `EmergencyIsDoor` và SQL 37 (commit 4f1a758) trước khi cài.
**Cách cập nhật**: `CAP_NHAT.bat` (Web\MesWeb.exe + Collector\InjectionCollector.exe).
**Đã kiểm tra**: MES_THU qua MesWeb 8091: tự nối đúng (sự kiện sau nhận, sự kiện trước không đổi). Collector chỉ build – chưa thử máy thật. Dữ liệu cũ không sửa.

## 2026-11-26 (i) – Điện thoại: tìm kiếm gọn, QR cạnh ô tìm / ô chọn (gói `2026-11-26i_tim_kiem_gon`)
**Lý do**: anh Sơn 26/11: thu gọn khu vực tìm kiếm khuôn (và các khu vực tìm kiếm khác) trên điện thoại, nút QR cạnh ô tìm / ô chọn.
**Nội dung**: `app.css` (≤ 760 px): `.bar > input/select:has(+ .btn.qr)` cùng hàng với nút QR (chỉ icon, trừ `.qrprint`), `.cstgt` (check sheet) sắp [tìm][QR] / [chọn], `.tabs` 1 hàng cuộn ngang, `.bar.anabar` lưới 6 cột (2–3 nút / hàng), `.afc` hàng ô tích, bảng `hasm` có ô chọn (`td.selc`). `app.js`: Lý do dừng dùng `barClass: 'anabar'` + `mobile` (1 dòng / lần dừng, nút Chọn lý do); Điều kiện đúc theo khuôn đổi thứ tự Tìm → QR → Chọn; In tem QR lớp `qrprint`; ô chọn trong `grid()` lớp `selc`.
**Cách cập nhật**: `CAP_NHAT.bat`, tải lại app.
**Đã kiểm tra**: bản thử 8091 / MES_THU 375 px các trang Thay khuôn, Shot khuôn, Lý do dừng, Danh mục, Điều kiện đúc, Check sheet; máy tính 1300 px.

## 2026-11-26 (h) – Check sheet: điền gọn, trình soạn mẫu đơn giản, hết nhảy lên đầu (gói `2026-11-26h_check_sheet_gon`)
**Lý do**: anh Sơn 26/11: tối ưu điền hằng ngày; đơn giản hóa tạo mẫu, sửa lỗi bị kéo lên đầu khi thao tác, kiểm soát lỗi.
**Nội dung**: `keepScroll(el, fn)` (giữ scrollTop mọi khung cuộn chứa el, bỏ tiêu điểm trước khi dựng lại – nguyên nhân nhảy: nút vừa bấm bị xóa). Trình soạn (`pageCheckSheetCfg.edit`): `redraw()`, 3 phần, `.cshdr`, hạng mục `.csie` (nút icon, `.csseg`, bộ ký hiệu `symKind`, "Chi tiết" gập `OPEN`), `slotPreset('day'|'shift')`, `validate()` + `showErrs()` (BAD đánh dấu), hỏi khi đóng lúc `dirty`, Esc. Điền (`pageCheckSheet`): `S.prog` tiến độ, `gotoMissing()` (kiểm tra thiếu trước khi lưu), ký hiệu có nhãn, `.cscam`, `.csbody{overflow:visible}` trên điện thoại để `.csfoot` dính đáy, khung "Cần làm" gập. Icon mới: copy, chevron-down/right, list-check.
**Cách cập nhật**: `CAP_NHAT.bat`, tải lại app.
**Đã kiểm tra**: bản thử 8091 / MES_THU (bật tạm 3 mẫu, đã trả lại; mẫu thử đã xóa): trình soạn ↑↓ bấm thật không nhảy, kiểm tra lỗi, tạo mẫu "theo ca"; điền Tất cả OK giữ vị trí, thiếu → tô đỏ không gửi, đủ → lưu; 375 px + 1400 px.

## 2026-11-26 (g) – Số đỏ trên menu chỉ đúng mục (gói `2026-11-26g_so_do_dung_muc`)
**Lý do**: anh Sơn 26/11: số đỏ ở menu nhưng bấm vào không biết ở mục nào.
**Nội dung**: `app.js`: `BADGE` + `setBadge(id, n, chú thích)` / `badgeEl(id)` (id = trang, `hub:<nhóm>` = tổng trang con, `cs:fill` / `cs:act` = tab Check sheet); gắn ở menu nhóm, thẻ trang con (`route()`), thanh dưới, Menu điện thoại, tab Check sheet; bỏ `state.dtBadge/csBadge`. Check sheet: khung `.cstodo` "Cần làm" gom theo mẫu, nút từng máy mở `#checksheet?template=&target=&date=`. `CheckSheet.cs` `Summary`: thêm `lateList` (mẫu, đối tượng, targetId, ngày, cột, hạn) và `moldList`; `DetectLate` thêm biến `target_id`, `date`.
**Cách cập nhật**: `CAP_NHAT.bat`, tải lại app.
**Đã kiểm tra**: bản thử 8091 / MES_THU (bật tạm 2 mẫu rồi tắt lại): 21 = 12 + 9, bấm nút mở đúng mẫu + máy; "Lý do dừng 13" trên thẻ trang con; máy tính + 375 px.

## 2026-11-26 (f) – OEE theo ca, Shot theo giờ: gọn trên điện thoại (gói `2026-11-26f_oee_shot_gio_dien_thoai`)
**Lý do**: anh Sơn 26/11: 2 trang phải kéo xuống nhiều trên điện thoại.
**Nội dung**: `grid()` thêm `opts.mobile(r)` (≤ 760 px: 1 dòng tóm tắt `mline()`, chạm dòng `tr.open` mở đủ cột; máy tính ẩn ô `.mrow`), `oeeBadge()`; `listPage` thêm `o.barClass`. OEE theo ca: dòng tóm tắt + bộ lọc `.anabar`. Shot theo giờ: bảng ma trận lớp `.keept` (điện thoại vẫn là bảng, cuộn ngang, cột Máy dính), chú giải `.shleg`, chi tiết từng giờ dòng tóm tắt. OEE theo ca từ ~39 500 px còn ~6 500 px (108 ca).
**Cách cập nhật**: `CAP_NHAT.bat`, tải lại app.
**Đã kiểm tra**: bản thử 8091 / MES_THU ở 375 px (tóm tắt, chạm mở, ma trận cuộn ngang, chi tiết A-02) và máy tính 1024 px.

## 2026-11-26 (e) – Phân tích sản xuất: tối ưu điện thoại (gói `2026-11-26e_phan_tich_dien_thoai`)
**Lý do**: anh Sơn 26/11: kiểm tra và tối ưu giao diện điện thoại các mục trong Phân tích sản xuất.
**Nội dung**: `app.js` `pageAnalysis`: tab `.anatabs` có icon, bộ lọc `.anabar` (ô `.af` / `.afm` / `.afb`), `parBars` thêm `x.head` (số chính, chỉ hiện trên điện thoại). `app.css` (≤ 760 px, chỉ trong `.anaout` / `.anatabs` / `.anabar`): tab 4 ô, bộ lọc 2 cột, KPI 3 cột (4 ô → 2 × 2), Pareto gọn, bảng → thẻ lưới 3 cột (cột đầu là tiêu đề, ô trống ẩn). Máy tính không đổi bố cục.
**Cách cập nhật**: `CAP_NHAT.bat`, tải lại app.
**Đã kiểm tra**: bản thử 8091 / MES_THU ở 375 px cả 4 tab (Dừng máy, Theo khuôn, Thay khuôn, Lỗi đúc – chưa có dữ liệu lỗi) và máy tính 1024 px.

## 2026-11-26 (d) – Danh mục tự sửa: icon lý do dừng / lỗi đúc, lý do lệch số đếm, ghi chú nhanh (gói `2026-11-26d_danh_muc_tuy_chon`)
**Lý do**: anh Sơn 26/11: các nội dung tùy chọn (lý do dừng…) thêm / xóa / chọn icon trên web, không sửa code; hạng mục tương tự cũng vậy.
**Nội dung**: `Database\36_DanhMucTuyChon.sql`: `StopReason` + `Icon`, `SortOrder`, `Active` (điền icon / thứ tự cho 9 lý do có sẵn); `DefectType` + `Icon`; bảng mới `ShotDiffReason` (5 lý do lệch số đếm cũ trong app.js), `DowntimeNote` (5 ghi chú nhanh); quyền mes_app. `MesWeb.exe` (`Api.cs`): kiểu cột danh mục `icon` (kiểm tra tên Tabler), danh mục `shotreason`, `dtnote`; `/api/lookups` trả `icon`, chỉ lý do `Active`, thêm `shotReasons`, `dtNotes` (chưa cài SQL 36 thì như cũ – `OptionsInstalled()`); xóa dòng đang được dùng → nhắc bỏ tích "Đang dùng". Web: `tiIcon()` tải lười `tabler-icons.json` (1138 icon, ~320 KB, chỉ khi mở bảng chọn / gặp icon chưa nhúng), `iconPick()` (tìm tiếng Việt qua `TI_VI` + tag tiếng Anh), `iconInput()` cho biểu mẫu + sửa nhiều dòng, `iconCell()` trong bảng; lý do dừng lấy icon từ danh mục; ghi chú nhanh từ danh mục (nút xanh) + ghi chú gần đây; `shotReasons()`; icon trên ô lỗi đúc; thêm dòng mới: "Có kế hoạch" / "Không có bộ đếm" mặc định không tích. `Scripts\TaoIconTabler.py` tạo cả khối icon trong app.js và `tabler-icons.json`.
**Cách cập nhật**: `CAP_NHAT.bat` (Run as administrator), rồi Ctrl+F5. Gói 26a/b/c chưa cài cũng đã thay app.js / app.css / huongdan.html bản mới.
**Đã kiểm tra**: SQL 36 chạy 2 lần trên `MES_THU` (khôi phục từ `D:\MES_Backup\MES_20261126_0200.bak`); MesWeb mới cổng 8091 `/nojobs` nối MES_THU: lookups, Danh mục (thêm lý do có icon, icon sai bị từ chối), bảng chọn icon, trang Lý do dừng (gán thật → `StatusEvent` đúng mã + ghi chú), Sản phẩm lỗi có icon, Shot khuôn lấy lý do từ danh mục. **Chưa** cài lên DB / dịch vụ thật.

## 2026-11-26 (c) – Icon Tabler cho toàn MES, chọn lý do dừng nhanh (gói `2026-11-26c_icon_tabler_ly_do_dung`)
**Lý do**: anh Sơn 26/11: (1) nhập lý do dừng cho kỹ thuật viên chọn / điền nhanh; (2) icon của MES lấy từ Tabler Icons, hợp với từng chức năng.
**Nội dung**: `app.js`: khối `TI` (62 icon Tabler 3.19.0, sinh bằng `Scripts\TaoIconTabler.py`), `tiIcon()`, `setBtn()` (nút có ký tự / emoji cũ ở đầu tự đổi sang icon theo `GLYPH_TI`), `btn(text, onclick, cls, icon)`; `PAGES` / `HUBS` / `MOBILE_TABS` dùng tên icon Tabler. Lý do dừng: `reasonCell` (nút Chọn lý do ở từng dòng, cột Lý do đưa lên sau Phút dừng), `dtQuick` (bảng chọn – bấm là lưu), `reasonPad` (nút lý do có icon theo mã `DT_ICON` hoặc đoán theo tên, gợi ý xếp đầu, hay dùng xếp trước – `localStorage mes.dtUse`), `dtNoteBox` (ghi chú gần đây – `mes.dtNotes`), `dtAssign`; khung "Gán cùng lý do" chỉ hiện khi đã tích dòng. `grid()`: bấm vào phần tử trong nút (icon) không tích dòng. `app.css`: `svg.ti`, `.rpad/.rchip`, `.dtbulk`, `.dtq` (điện thoại: trượt từ dưới). `huongdan.html`: mục 5 viết lại bước 4–7 (ảnh minh họa vẫn là giao diện cũ).
**Cách cập nhật**: chỉ web – `Web\wwwroot` đã chép (có hiệu lực ngay, Ctrl+F5).
**Đã kiểm tra**: `http://localhost:8080` với API giả lập (không có tài khoản thử): chọn nhanh 1 lần (gửi đúng ids / mã / ghi chú), gán nhiều lần, gợi ý, ghi chú gần đây, lý do hay dùng xếp đầu; máy tính + điện thoại 375 px; menu bên, thẻ trang con, thanh dưới, Menu ô có icon. **Chưa thử** gán thật khi đăng nhập (API không đổi).

## 2026-11-26 (b) – Biểu tượng QR mới (gói `2026-11-26b_bieu_tuong_qr`)
**Lý do**: anh Sơn 26/11: biểu tượng QR (▦ / ▣) xấu, lấy icon trên internet.
**Nội dung**: icon "qrcode" của Tabler Icons (MIT, tabler.io/icons, @tabler/icons 3.19.0) nhúng vào `app.css` thành lớp `.qri` (CSS mask, đổi màu theo chữ, không tải internet khi chạy). `qrIcon()` tự thêm icon và bỏ ký tự ▦ cũ; nút "Quét QR" ở thanh dưới điện thoại dùng icon trắng trong vòng xanh; `huongdan.html` đổi theo.
**Cách cập nhật**: chỉ web – `Web\wwwroot` đã chép (có hiệu lực ngay, Ctrl+F5).
**Đã kiểm tra**: trên `http://localhost:8080`: nút trắng (icon xanh), nút xanh (icon trắng), nút Quét QR thanh dưới. **Chưa xem** trên điện thoại thật.

## 2026-11-26 (a) – Camera check sheet: bỏ khung ngắm, chạm màn hình để chụp (gói `2026-11-26a_camera_check_sheet`)
**Lý do**: anh Sơn 26/11: (1) chụp ảnh check sheet không cần khung như chụp bộ đếm shot; (2) nút Chụp ở dưới cùng, xa tay.
**Nội dung**: `app.js`: `cameraLive` thêm `opts.noGuide` (ẩn khung ngắm; dùng cho ảnh hạng mục và ảnh sau xử lý của check sheet); màn chụp ảnh (không phải quét QR) chạm vào khung hình là chụp, nút Chụp vẫn giữ; dòng hướng dẫn thêm "chạm màn hình để chụp".
**Cách cập nhật**: chỉ web – `Web\wwwroot\app.js` đã chép (MesWeb phục vụ file tĩnh nên có hiệu lực ngay, Ctrl+F5); gói để `CAP_NHAT.bat` cài lại cho đồng bộ.
**Đã kiểm tra**: trên `http://localhost:8080` với luồng camera giả: check sheet không có khung, chạm khung hình → trả ảnh JPEG, đóng camera; chụp bộ đếm vẫn có khung, chạm cũng chụp. **Chưa thử** trên điện thoại thật.

## 2026-11-25 (f) – Tên cột gọn, cột Khách hàng, menu gom nhóm, Shot theo giờ (gói `2026-11-25f_menu_gon_shot_theo_gio`)
**Lý do**: anh Sơn 25/11: (1) tên cột trên MES bỏ phần trong ngoặc, ghi chú cách nhập chỉ để ở file mẫu; (2) cột *Sản phẩm* của danh mục khuôn đổi thành *Khách hàng*; (3) gom chức năng cho thanh menu đơn giản; (4) lưu shot theo giờ để quản lý OEE sâu hơn.
**Nội dung**: `Database_ShotTheoGio_KhachHang.sql`: bảng `ShotHour` (máy × giờ: shot, sản phẩm, giây chạy / dừng / lỗi / mất KN, giờ nghỉ, dừng có kế hoạch, tổng chu kỳ, khuôn chính), thủ tục `usp_CalcShotHour` (tối đa 62 ngày / lần), view `vw_ShotHour` (A, P), quyền mes_app / mes_grafana, tính lại toàn bộ dữ liệu cũ; `Mold.ProductName` bỏ " | Asset …" (chỉ khi đã có AssetCode). `MesWeb.exe`: `ShotHour.cs` (`GET /api/shothour?date=&machine=&days=`, tự tính 3 giờ gần nhất mỗi 5 phút, mỗi giờ tính lại 2 ngày), chức năng `shothour` (Access), danh mục có `hint` / `aliases` (tên cột ngắn, ghi chú riêng, tên cũ vẫn nhập được), tham số `/nojobs` để chạy thử song song không chạy việc nền. `app.js` / `app.css`: `HUBS` (8 mục thanh bên, thẻ trang con `.hubbar`, Menu điện thoại nhóm theo mục), `shortLabel()` trong `grid()`, file mẫu danh mục ghi chú trong ngoặc, trang **Shot theo giờ**.
**Cách cập nhật**: `CAP_NHAT.bat` (Run as administrator), rồi Ctrl+F5 trên web.
**Đã kiểm tra**: SQL 34 chạy trên MES (0,8 s; 2 460 giờ; tổng shot theo giờ 48 853 = bảng Shot; 24/11 khớp OEE ca; 0 khuôn còn "| Asset"); build MesWeb; bản thử cổng 8091 `/nojobs`: menu mới, thẻ trang con, Shot theo giờ với dữ liệu thật 25/11 (giả lập API vì không có tài khoản thử), chi tiết từng giờ, Menu điện thoại 375 px, nhập Excel tiêu đề mới / có ghi chú / tên cũ. **Chưa thử** khi đăng nhập thật: `/api/shothour`, `/api/catalog/*` – xem sau khi cài.
**Quay lại**: chép `MesWeb.exe` + `wwwroot` từ `Backup\` của lần cài này; bảng `ShotHour` để lại không ảnh hưởng. Tên khách cũ: `ProductName` cũ = khách + " | Asset " + AssetCode.
## 2026-11-24 (f) – Bộ chuyển máy chủ: 1 file xuất gói (máy cũ) + 1 file cài trọn gói (máy mới)
**Lý do**: anh Sơn 24/11: chuẩn bị đổi PC server – cần file setup từ phần mềm tới dữ liệu, ở server mới chỉ chạy 1 file .bat là xong.
**Nội dung**: `CHUYEN_MAY_1_XUAT_GOI.bat` → `Scripts\XuatChuyenMay.ps1` (máy cũ): sao lưu `MES.bak` COPY_ONLY + RESTORE VERIFYONLY, chép chương trình (kèm git, MatKhau.txt; bỏ .claude, bin, Backup, log), ảnh `E:\MES_AnhBoDem`, báo cáo `E:\MES_BaoCaoShot`, Grafana (`grafana.db`, `custom.ini`), chứng chỉ gốc HTTPS (.pfx + mật khẩu ngẫu nhiên), bộ cài offline SQL 2025 Express (`C:\SQL2025\Express_ENU`), Git, Grafana .msi, `ThongTin.txt` (IP, múi giờ, cổng web); tùy chọn chuyển chính thức = dừng + đặt Thủ công 2 dịch vụ máy cũ. Gói có `CAI_DAT_SERVER_MOI.bat` (mẫu `Scripts\ChuyenMay_CAI_DAT_SERVER_MOI.bat`) → `Scripts\CaiServerMoi.ps1` (máy mới, không hỏi): kiểm tra .NET 4.8 / IP, tắt ngủ, múi giờ, chép chương trình, cài SQL Express SQLEXPRESS01 + Git im lặng, chép dữ liệu (không có ổ E: → `C:\MES_Data`, `C:\MES_Backup` + PhotoDir / ShotReportDir trong cấu hình), nạp CA cũ, gọi `CaiDatMayChuMoi.ps1 -Db KhoiPhuc -Grafana Y|N`, nạp Grafana cũ, trả cổng web như máy cũ (thử, lỗi thì giữ 8080/8443), tác vụ cập nhật mẫu virus, kiểm tra cuối. `backup_database.bat`, `CaiSaoLuu.ps1`: không có ổ E: → `C:\MES_Backup`. `CaiDatMayChuMoi.ps1`: thiếu ổ E: chỉ còn là ghi chú. `HUONG_DAN_CAI_DAT.md` mục đầu.
**Cách dùng**: máy cũ chạy `CHUYEN_MAY_1_XUAT_GOI.bat` → chép thư mục gói sang máy mới → chạy `CAI_DAT_SERVER_MOI.bat` (Run as administrator) → tắt máy cũ, đặt IP như máy cũ.
**Đã kiểm tra**: xuất gói thật (chế độ thử, máy cũ vẫn chạy) → `E:\MES_ChuyenMay\MES_ChuyenMay_20261124_2243` 1,8 GB, THÀNH CÔNG; `MES.bak` khôi phục vào MES_THU: 46 254 shot = đúng số trên MES, 6 máy, 15 tài khoản, khóa thông báo VAPID có; .pfx nạp lại được (cùng thumbprint, có khóa riêng); đọc múi giờ / cổng web từ ThongTin.txt; ghi PhotoDir / UrlPrefix vào bản sao cấu hình; 3 script PowerShell không lỗi cú pháp. Sửa khi thử: bản Express không sao lưu nén được; múi giờ có dấu cách. **Chưa thử trên máy trắng thật** (máy chủ không có Hyper-V / Sandbox): cài SQL im lặng, cài Git, cả luồng `CAI_DAT_SERVER_MOI.bat` – thử khi có PC mới (chạy lại được nhiều lần).
**Quay lại**: không đổi gì trên máy chủ đang chạy (chỉ thêm file); xóa gói trong `E:\MES_ChuyenMay` khi không cần.
## 2026-11-25 (e) – Collector không mất shot (gói `2026-11-25e_collector_khong_mat_shot`)
**Lý do**: anh Sơn 24/11: sửa tiếp phần Collector theo rà soát code (`BAO_CAO_RA_SOAT_CODE_2026-11-24.md` mục 2A).
**Nội dung**: chỉ `Collector\InjectionCollector.exe` (không đổi CSDL). `Db.cs`: lỗi SQL tạm (-2, 1205, 1222, mạng…) giữ lô ghi lại thay vì bỏ. `MachineRunner.cs`: bù shot sau gián đoạn khi bước nhảy ≤ thời gian ÷ max(5 s, 0,8 × chu kỳ chuẩn) (≤ 20 000, dòng bù không có chu kỳ, nhật ký "bù N shot"); Dừng tính từ shot cuối + 1 chu kỳ chuẩn; dừng dịch vụ ghi Mất kết nối; `TakeOver` khi đổi cấu hình. `CollectorHost.cs`: chờ luồng cũ dừng hẳn mới chạy luồng mới. `FocasDriver.cs`: EW_BUSY / EW_RESET không tách dải vĩnh viễn; chỉ tắt đọc nội dung cảnh báo khi EW_FUNC / EW_NOOPT. `ModbusIoDriver.cs`: bộ đếm 16 bit quay vòng. `MiniJson`: giới hạn độ sâu.
**Cách cập nhật**: `CAP_NHAT.bat` (dịch vụ InjectionCollector khởi động lại vài giây; các máy ghi Mất kết nối trong lúc đó).
**Đã kiểm tra**: máy giả lập Modbus TCP + Collector mới chạy trên MES_THU (6 máy thật tắt trong bản sao) – 7 kịch bản đạt: chạy, Dừng lùi đúng giờ (shot cuối + 5 s), mất kết nối 75 s bù 12 shot, dừng dịch vụ ghi Mất kết nối, chạy lại sau 2 giờ bù 800 shot, bước nhảy vô lý bị bỏ, khóa bảng Shot 45 s → 41/41 shot liên tục không trùng, đổi cấu hình không trùng shot, 16 bit qua 65535. Chưa thử FOCAS báo bận trên máy thật.
**Quay lại**: chép `InjectionCollector.exe` từ `Backup\` của lần cài này vào `Collector\`, khởi động lại dịch vụ InjectionCollector.
## 2026-11-25 (d) – Nhập lỗi đúc nhanh + Phân tích sản xuất (gói `2026-11-25d_loi_duc_phan_tich`)
**Lý do**: anh Sơn 24/11: làm A1–A3 của nhóm 7 (`KE_HOACH_MO_RONG.md`). Số liệu thật: 30 ngày 0 dòng sản phẩm lỗi (trang SP lỗi tắt) → Q luôn 100 %, OEE ảo cao.
**Nội dung**: `Database\33_LoiDucPhanTich.sql` (bảng `DefectType` 13 lỗi đúc; `Reject` thêm `MoldId`, `Kind` 0 lỗi / 1 phế khởi động, `PhotoFile`), `MesWeb.exe` (`Analysis.cs`: `/api/rejects` nhập nhiều loại lỗi một lần theo khuôn + ảnh có dấu, `/api/analysis/defects|stops|molds|changeovers`; Danh mục → Loại lỗi đúc; chức năng `analysis`), `app.js` / `app.css` / `huongdan.html`: trang **Sản phẩm lỗi** mới (ô bấm từng loại lỗi, −1 / +10, kiểu Lỗi / Phế khởi động, khuôn đang lắp tự điền, ảnh lỗi, lịch sử lọc ngày / máy + ảnh), trang **Phân tích sản xuất** 4 tab (Lỗi đúc: Pareto + PPM theo khuôn / máy; Dừng máy: Pareto lý do theo giờ; Theo khuôn: chu kỳ thực, giờ mất do chạy chậm, P, Q; Thay khuôn: dừng thay / chỉnh máy / shot chỉnh máy tự tính từ shot) + Xuất Excel; hướng dẫn mục 13 + PDF. Gói 25c chép kèm app.js / app.css / huongdan.html mới. OEE: thủ tục không đổi (Q đã trừ mọi dòng Reject).
**Cách cập nhật**: `CAP_NHAT.bat` (Run as administrator) → Ctrl+F5 trên web → Quản trị → Phân quyền & tính năng: **bật Sản phẩm lỗi**.
**Đã kiểm tra** (MES_THU, web thử 8099): lưu 2 loại lỗi một lần + phế khởi động có ảnh (dấu ngày giờ đúng), khuôn tự nhận đúng khuôn lắp, chặn tổng lỗi vượt số sản phẩm ca; `usp_CalcOee` → Q A-04 ca đêm 23/11 = 99,31 %; 4 API phân tích trên dữ liệu thật (14 lần lắp khuôn / 30 ngày); 4 tab + Xuất Excel; script 33 chạy lại 2 lần không lỗi; KiemTraGiaoDien toàn bộ trang ở 1366×650, trang mới ở 375×812, 768×1024, 1024×768, 1920×1080 không lỗi. Chưa thử: camera điện thoại thật.
**Kèm sửa lỗi rà soát code** (`BAO_CAO_RA_SOAT_CODE_2026-11-24.md`, mục 1 – 25 lỗi): JSON lồng sâu làm sập web (giới hạn độ sâu 64), đọc thân yêu cầu có giới hạn, listener luôn nhận tiếp, khóa đăng nhập tính trước khi kiểm mật khẩu + hết hạn 15 phút, đổi mật khẩu xóa phiên khác, `/api/comm/system` chỉ Kỹ sư, khoảng ngày tra cứu ≤ 1 năm / lần dừng ≤ 93 ngày, Thông báo lưu được khi ngưỡng CHECK_LATE = 0, tính lại OEE ca cũ (`AnalysisApi.RecalcOee`), báo cáo shot tự tạo lại nếu tạo tay trước giờ chốt + chống chồng, Font GDI+ giải phóng, giao diện chống gửi 2 lần (hộp thoại Enter, Lưu cột, Lưu mẫu), bỏ kết quả tải cũ (listPage, check sheet, Tra cứu), phiếu ngoại tuyến không tự đè (nút Gửi đè), ô số nhận dấu âm. Đã thử trên MES_THU: JSON sâu → 400 và web còn chạy, chunked 9 MB → 413, 7 lần sai song song → khóa, Tổ trưởng gọi tab Máy chủ → 403, nhập / xóa lỗi ca 20/11 → Q 75 % / 100 %. Phần Collector + CSDL chưa sửa (mục 2 báo cáo).
**Quay lại**: chép `MesWeb.exe`, `app.js`, `app.css`, `huongdan.html` từ `Backup\` của lần cài này; cột / bảng mới để nguyên không ảnh hưởng bản cũ.
## 2026-11-25 (c) – Mẫu check sheet: form Excel chung + xem trước khi soạn (gói `2026-11-25c_mau_check_sheet_form_excel`)
**Lý do**: anh Sơn 24/11: một form chung cho toàn bộ check sheet; tạo mới bằng cách tải form về, điền rồi upload lên; hoặc khởi tạo ngay trên MES và xem trước cùng lúc.
**Nội dung**: chỉ `Web\wwwroot\app.js`, `app.css`, `huongdan.html` (không đổi CSDL / MesWeb.exe). Quản trị → Mẫu check sheet: *Tải form Excel* (`Form_CheckSheet.xlsx` – sheet Thông tin / Cột / Hạng mục / Hướng dẫn, ô chọn sẵn), *Tạo từ Excel*, nút *Excel* trên từng mẫu. Màn soạn: *Tải Excel*, *Nạp từ Excel* (đổ vào màn soạn, báo dòng sai, chỉ lưu khi bấm Lưu = phiên bản mới), khung **Xem trước** Tờ giấy / Điện thoại cập nhật khi gõ; màn ≤ 1100 px chuyển Soạn / Xem trước. Bộ ghi xlsx thêm nhiều sheet + ô chọn; bộ đọc đọc mọi sheet. Hướng dẫn mục 11 + PDF cập nhật.
**Cách cập nhật**: `CAP_NHAT.bat` (Run as administrator) → Ctrl+F5 trên web.
**Đã kiểm tra** (MES_THU, web thử 8099): xuất → đọc lại cả 14 mẫu khớp 100%; file mở bằng Excel thật, sửa + lưu bằng Excel rồi nạp lại đúng (giờ Excel đổi thành số vẫn đọc đúng); tạo mẫu từ file + lưu qua máy chủ; báo lỗi máy không có / kiểu sai / ký hiệu dài; nạp đè mẫu đã có phiếu giữ nguyên Đối tượng + báo; KiemTraGiaoDien toàn bộ trang ở 1366×650 và 375×812 không lỗi, màn soạn ở đủ 5 cỡ không lỗi.
**Quay lại**: chép `app.js`, `app.css`, `huongdan.html` từ `Backup\` của lần cài này vào `Web\wwwroot`.

## 2026-11-25 (b) – Giám sát truyền thông máy đúc và máy chủ (gói `2026-11-25b_giam_sat_truyen_thong`)
**Lý do**: anh Sơn 23/11 tối: thêm giám sát truyền thông máy đúc + server, thống kê độ trễ, mất kết nối, tốc độ phản hồi (Spec Kit: `specs\005-giam-sat-truyen-thong`).
- `Database\32_GiamSatTruyenThong.sql`: bảng CommStat (theo máy, theo phút) và SysStat (máy chủ, theo phút) + 3 view cho Grafana.
- `Collector\InjectionCollector.exe`: đo thời gian đọc / kết nối từng máy, ghi mỗi phút (**dịch vụ InjectionCollector khởi động lại vài giây**).
- `Web\MesWeb.exe` + app.js/css + huongdan.html: trang Giám sát truyền thông (3 tab), ping máy + lấy mẫu máy chủ mỗi phút, 3 thông báo mới (chậm: TB 5 phút > 1000 ms; chập chờn: ≥ 3 lần / 60 phút; ổ đĩa: < 20 GB), hướng dẫn mục 12. Grafana: `06-truyen-thong.json`.
- Thử trên bản sao DB (MES_THU): API, giao diện 5 cỡ, thông báo. **Quyền (chỉnh 23/11 tối)**: Tổ trưởng trở lên xem tab Máy đúc + Mất kết nối; tab Máy chủ chỉ Kỹ sư trở lên; Người xem không vào; Quản trị chỉnh lại ở Phân quyền & tính năng. Cột độ trễ thật chỉ có sau khi Collector mới chạy trên server.
- Lưu ý: ổ C còn khoảng 22,7 GB, gần ngưỡng cảnh báo 20 GB. Quay lại: cài lại gói trước; bảng mới không ảnh hưởng chỗ khác.

## 2026-11-24 (c) – Grafana: dashboard Andon TV, playlist tự xoay, hướng dẫn kiosk (không đổi MES, không đổi DB)
**Lý do**: anh Sơn 23/11 tối hỏi mục 8 (Andon trong MES) so với Grafana → chốt dùng Grafana cho màn hình TV (không làm riêng trong MES), làm 3 việc: dashboard Andon, playlist tự xoay, link kiosk.
**Nội dung**: `Grafana\dashboards\05-andon-tv.json` (12 panel, sinh bởi `CongCu\TaoDashboardAndon.ps1`; 10 giây; chữ lớn); `Scripts\TaoPlaylistGrafana.ps1` (tạo / cập nhật playlist "TV xưởng" qua API Grafana, hỏi mật khẩu admin, không lưu); `HUONG_DAN_TV.md` (địa chỉ kiosk, Chrome toàn màn hình, tự mở khi bật máy); `KE_HOACH_MO_RONG.md` (mục 8 chuyển sang Grafana).
**Đã kiểm tra**: Grafana trên server đang chạy, đã nạp "4. Check sheet"; 12 câu SQL của Andon chạy đúng trên DB thật (3 chạy, 2 dừng, 1 mất kết nối, OEE 58,1%, 355 shot ca…). **Sau cập nhật 23/11 20:3x**: Grafana đã nạp "5. Andon TV" (12 panel, làm mới 10 giây) và cả 12 câu SQL chạy đúng qua Grafana bằng tài khoản chỉ đọc. **Chưa**: nhìn dashboard trên TV thật, chạy `TaoPlaylistGrafana.ps1` (cần mật khẩu admin Grafana), thử trên TV thật.
**Cách cập nhật**: chạy `CAP_NHAT.bat` (kéo git; không có gói mới nên không khởi động lại dịch vụ).

---

## 2026-11-25 (a) – Check sheet: việc cần xử lý, nhắc trước giờ, sau thay khuôn, thư viện ảnh NG, nháp ngoại tuyến, view Grafana (gói `2026-11-25a_check_sheet_viec_mo_rong`)
**Lý do**: anh Sơn 23/11 tối: "làm hết các hạng mục từ 1–6" trong danh sách hướng mở rộng (Nhóm 5 `KE_HOACH_MO_RONG.md`). Spec Kit: `specs\004-checksheet-actions\`.
**Nội dung**: `Database\30_CheckSheetViec.sql` (bảng `CsAction`), `31_CheckSheetViews.sql` (3 view cho Grafana), `29_CheckSheetMau.sql` (thêm mẫu `CS_SAUTHAYKHUON`, nạp TẮT); `MesWeb.exe` – việc cần xử lý (tự tạo từ NG, nhận / giao / xong + ảnh sau / hủy / mở lại, tự hủy khi sửa thành OK), cờ theo máy (`machine-flags`), thư viện ảnh (`photos`, ảnh nhỏ `?w=`), mẫu kiểu *sau thay khuôn* (`trigger: moldchange`), thông báo `CHECK_DUE` + `CHECK_MOLD`, `summary` thêm số việc / máy chưa kiểm; `app.js` / `app.css` – tab *Việc cần xử lý* và *Ảnh*, chấm 🛠 / ⏳ trên ô máy Tổng quan + ô *Check sheet cần xử lý*, banner ở Hoạt động máy, hàng chờ + nháp ngoại tuyến (IndexedDB), ô *Kiểu điền* trong trình dựng mẫu; `Grafana\dashboards\04-check-sheet.json`.
**Tài liệu**: Hướng dẫn mục 11 (HTML + PDF, 3 ảnh mới), `TINH_NANG.md`, `KE_HOACH_MO_RONG.md` (6 mục đánh [x]).
**Đã kiểm tra** (MES_THU + web thử): API đủ luồng việc (nhận / giao 403 với Tổ trưởng / xong thiếu ghi chú bị chặn / tự hủy khi sửa OK / mở lại), thư viện ảnh (ảnh nhỏ 4 KB so với 76 KB), sau thay khuôn (cờ 6 máy → điền → còn 5), 3 thông báo mới được tạo (CHECK_DUE, CHECK_MOLD, CHECK_NG), 3 view trả dữ liệu, mất mạng giả lập (chặn fetch) → xếp hàng → gửi lại thành công, rà giao diện 5 cỡ (tab mới + Tổng quan): không lỗi. **Chưa**: Grafana nạp dashboard (chưa mở Grafana), camera thật khi chụp ảnh sau xử lý, mất mạng thật trên điện thoại, push thật.
**Lưu ý**: chạy `30_CheckSheetViec.sql` bằng sqlcmd cần `SET QUOTED_IDENTIFIER ON` (đã có trong script). Trang tải lần đầu cần có mạng (nháp ngoại tuyến chỉ giữ phiếu, không mở trang khi chưa nạp).
**Trạng thái**: ĐÃ CÀI trên server 23/11/2026 20:14 (THÀNH CÔNG; 2 dịch vụ Running, web 200, API 401 khi chưa đăng nhập, MesWeb.exe khớp bản build; DB có CsAction + 3 view + 14 mẫu, tất cả mẫu đang tắt).

---

## 2026-11-24 (b) – Check sheet: số đỏ cảnh báo trên menu + xuất Excel báo cáo (gói `2026-11-24b_check_sheet_so_do_xuat_bao_cao`)
**Lý do**: anh Sơn 23/11 tối: "cài ngay, đề xuất thêm hướng mở rộng và update thêm các tính năng hiện có". Cập nhật Check sheet: người dùng thấy ngay việc cần làm mà không phải mở trang; báo cáo xuất được Excel. Hướng mở rộng mới ghi ở `KE_HOACH_MO_RONG.md` (Nhóm 5).
**Nội dung**: `MesWeb.exe` – API chỉ đọc `/api/checksheet/summary` (số mẫu quá hạn chưa điền + số mục NG chưa xác nhận 24 giờ); `app.js` – huy hiệu đỏ cạnh mục Check sheet (menu máy tính, thanh dưới, bảng Menu điện thoại; 2 phút / lần), nút **Xuất Excel** ở 3 báo cáo. Không đổi DB.
**Tài liệu**: Hướng dẫn mục 11 (HTML + PDF), `TINH_NANG.md`, `KE_HOACH_MO_RONG.md`.
**Đã kiểm tra** (MES_THU + web thử): API trả đúng (0 quá hạn, 3 NG theo dữ liệu mẫu); huy hiệu hiện "3" trên menu; file Excel báo cáo đọc lại bằng ACE đúng. **Chưa**: Excel thật, điện thoại thật.
**Trạng thái**: ĐÃ CÀI trên server 23/11/2026 19:22 (THÀNH CÔNG; 2 dịch vụ Running, web 200, API summary 401 khi chưa đăng nhập, MesWeb.exe khớp bản build).

---

## 2026-11-24 (a) – Check sheet giai đoạn 2: xuất Excel, in A4, báo cáo đúng giờ / Pareto NG / xu hướng số đo (gói `2026-11-24a_check_sheet_bao_cao`)
**Lý do**: anh Sơn 23/11: kiểm tra các tính năng có thể mở rộng và triển khai thêm → chọn Check sheet giai đoạn 2: xuất Excel + in A4 đúng dáng tờ giấy; thống kê điền đúng giờ theo ca / người; Pareto hạng mục NG; biểu đồ xu hướng số đo (thay trang TREND CTQ đã bỏ). Spec Kit: `specs\003-checksheet-reports\`.
**Nội dung**: `MesWeb.exe` – 3 API chỉ đọc `/api/checksheet/stats/compliance|pareto|trend`, bảng tháng trả thêm ký hiệu; `app.js` / `app.css` – nút **Xuất Excel** (file .xlsx tạo ngay trên trình duyệt: gộp ô, màu, cố định cột + dòng tiêu đề, in ngang), nút **In A4** (khổ A4 ngang + chỗ ký), tab **Báo cáo**; sửa dòng nhóm trong bảng tháng và khung cuộn trên điện thoại; mở phiếu tự chọn đúng cột đang đến giờ (mẫu theo giờ). Không đổi DB.
**Cách tính**: *Điền đúng giờ* – cột đã đến hạn mới tính; đúng hạn = điền trước hạn + thời gian cho phép; bù = điền sau đó; bỏ trống = quá hạn bù (hết ngày làm việc kế tiếp) mà chưa điền; không tính cột trước khi mẫu tồn tại (trừ ngày đã có phiếu) và cột Không áp dụng. *Xu hướng* – thời điểm đo = ngày làm việc + giờ của cột (không lấy giờ nhập, vì điền bù sẽ lệch).
**Tài liệu**: Hướng dẫn mục 11 (HTML + PDF, 2 ảnh mới + ảnh bảng tháng chụp lại), `TINH_NANG.md`.
**Đã kiểm tra** (MES_THU + web thử): 3 API đúng số liệu mẫu; file .xlsx đọc lại bằng bộ đọc Access (ACE) đúng nội dung, XML hợp lệ; bản in dựng đúng A4 ngang; rà giao diện 5 cỡ tab Bảng tháng / Báo cáo (3 báo cáo): không lỗi. **Chưa**: mở file .xlsx bằng Microsoft Excel thật (Excel tự động hóa trên server không phản hồi), in thật ra giấy, camera \/ push thật.
**Quay lại**: bản cũ trong `Backup\` (CAP_NHAT.bat tạo).
**Trạng thái**: ĐÃ CÀI trên server 23/11/2026 19:19 (THÀNH CÔNG; 2 dịch vụ Running, web 200, MesWeb.exe khớp bản build).

---

## 2026-11-23 (b) – Check sheet điện tử: mẫu tùy chỉnh, ảnh theo hạng mục, bảng tháng, xác nhận, thông báo (gói `2026-11-23b_check_sheet_dien_tu`)
**Lý do**: anh Sơn 23/11: check sheet điện tử (file mẫu 23 trang tính: 3D5S, kiểm tra thiết bị hằng ngày, nhiệt độ bracket…), tạo nhiều loại tùy chỉnh giống trang Thông báo, hạng mục nào cần thì chụp ảnh. Làm theo Spec Kit: `specs\002-electronic-checksheet\` (spec, plan, data-model, quickstart, review, tasks).
**Nội dung**: `Database\28_CheckSheet.sql` (7 bảng Cs*); `MesWeb.exe` – `CheckSheet.cs` (API người dùng + quản trị, phiên bản mẫu bất biến, lưu cột nguyên tử, ảnh tải riêng có dấu qua `PhotoStore.cs`, xác nhận / khóa / mở khóa, bảng tháng, thông báo `CHECK_NG` / `CHECK_LATE`); `app.js` / `app.css` – trang **Check sheet** (điền phiếu + Bảng tháng) và **Quản trị → Mẫu check sheet**; chức năng `checksheet` trong Phân quyền.
**Quyết định**: mỗi mẫu tự chọn vai trò điền (Tổ trưởng / Kỹ thuật / Quản trị) và xác nhận; xác nhận từng cột; điền trễ đến hết ngày hôm sau ("bù"), quá nữa ghi lý do; ca đêm sau nửa đêm thuộc ngày hôm trước; ≤ 24 cột, ≤ 120 hạng mục, ≤ 3 ảnh / hạng mục.
**Mẫu có sẵn** (`29_CheckSheetMau.sql`, sinh bởi `CongCuTaoMauCheckSheet.ps1`): 13 mẫu rà soát từ file Excel (đã sửa chính tả, bỏ mục trùng / thừa, thêm mục cần thiết; chi tiết `specs-electronic-checksheetmau-co-san.md`), nạp ở trạng thái TẮT; tối đa 24 cột mỗi mẫu; thông báo quá hạn gộp theo mẫu + đối tượng + ngày.
**Tài liệu**: đã cập nhật Hướng dẫn mục 11 (HTML + PDF + 4 ảnh mới), `TINH_NANG.md`. Xuất Excel theo mẫu giấy để giai đoạn sau.
**Đã kiểm tra** (MES_THU + web thử 8099): API đủ luồng (thiếu ảnh, NG, số sai kiểu, xung đột, khóa / mở khóa, không áp dụng, điền bù, sửa mẫu → phiên bản mới, chặn đổi loại đối tượng / xóa mẫu có phiếu), giao diện trên 5 cỡ không lỗi, thông báo được tạo, ảnh có dấu, ảnh bộ đếm khuôn vẫn lưu đúng. **Chưa**: camera thật trên điện thoại, push thật, QR máy trong trang, dữ liệu nhiều tháng.
**Quay lại**: bản `MesWeb.exe` / web cũ trong `Backup\` (CAP_NHAT.bat tạo); các bảng Cs* không ảnh hưởng chức năng cũ nếu để nguyên.
**Trạng thái**: ĐÃ CÀI trên server 23/11/2026 18:42 (THÀNH CÔNG; MesWeb + InjectionCollector Running, web 200, API check sheet 401 khi chưa đăng nhập, MesWeb.exe khớp bản build, 7 bảng Cs* + 13 mẫu nạp tắt). Chưa thử camera / push thật trên điện thoại.

---

## 2026-11-23 (a) – Đóng dấu ngày giờ lên ảnh bộ đếm làm bằng chứng (gói `2026-11-23a_dau_ngay_gio_anh`)
**Lý do**: anh Sơn 23/11: ảnh chụp shot và ảnh tải lên sau này đều phải có ngày giờ kiểu time mark làm bằng chứng. Làm theo Spec Kit: `specs\001-photo-timestamp-watermark\` (spec, plan, tasks, quickstart).
**Nội dung**: `MesWeb.exe` – `PhotoStamp.cs` (GDI+) + `SavePhoto` đóng dấu 1 lần: `dd/MM/yyyy HH:mm:ss · Họ tên · Máy … · Khuôn …` ở góc dưới trái (giờ máy chủ; thiếu máy/khuôn thì bỏ). Ảnh cũ giữ nguyên; ảnh cắt vùng số `_so.jpg` không dấu; đóng dấu lỗi → lưu ảnh gốc + ghi nhật ký. Không SQL, không đổi giao diện.
**Tài liệu**: đã cập nhật Hướng dẫn (HTML + PDF), `TINH_NANG.md`.
**Đã kiểm tra**: build Release; thử trên MES_THU + web 8099 với ảnh sáng / tối / dọc / nhỏ, khuôn không gắn máy, ảnh không phải JPEG – đạt. **Chưa**: thử trên điện thoại thật, rà giao diện 5 cỡ (không đổi giao diện).
**Quay lại**: bản cũ trong `Backup\` (do CAP_NHAT.bat tạo).
**Trạng thái**: ĐÃ CÀI trên server 23/11/2026 17:12 (THÀNH CÔNG; MesWeb + InjectionCollector Running, web 200, MesWeb.exe khớp bản build). Chưa thử chụp ảnh thật trên điện thoại sau cài.

---

## 2026-11-21 (d) – Báo cáo shot khuôn gửi khách hàng (Samkwang / Seowon / UIL) (gói `2026-11-21d_bao_cao_shot_khach_hang`)
**Lý do**: anh Sơn 21/11: khách yêu cầu báo cáo shot counter hằng ngày theo mẫu của khách (`Data\Mold Counter Form`) – giữ nguyên format, MES tạo mỗi ngày. Anh đồng ý phương án A1–A8: cả 3 khách; điền vào chính file khách; số = lần đọc bộ đếm có ảnh tới giờ chốt (mặc định 08:00), không có số đọc thì giữ số hôm trước; phần cộng trước bộ đếm tự tính lần đầu từ file khách; nút tải + tự tạo mỗi ngày; chưa gửi email; Tổ trưởng trở lên tạo / tải, Quản trị nạp file gốc + cài đặt.
- `Database\27_BaoCaoShotKhachHang.sql` (thêm vào `THU_TU_CAI_DAT.txt`): `Mold.ShotOffset`, `Mold.ShotOffsetAt`.
- `Xlsx.cs` (mới): sửa gói .xlsx có sẵn (System.IO.Compression + XDocument), ô / công thức / giá trị lưu sẵn, quan hệ, content type, `fullCalcOnLoad` + bỏ calcChain.
- `ShotReport.cs` (mới): 3 mẫu – Samkwang (chép sheet hôm trước → `SHOT MM (DD)`, O ← I cũ, I mới giữ kiểu công thức của khách, ảnh `CropFile` vào NOTE, Maint → G/H, tính sẵn J/N/K/D1–D3/NOW), Seowon (ô Shot ngày = `<số>-<cột trước><dòng cộng dồn>`, chuỗi cộng dồn / Shot PM, sang tháng tự thêm sheet + hiện cột ngày), UIL (cột Counter ngày D cho Location = KB, sửa chuỗi từng dòng của sheet 88 MB). Phần cộng trước: tìm số hạng trong ô Shot hiện tại cũ ≤ số đọc (chênh ≤ 100 000), số đọc *Bộ đếm đã thay / về 0* cộng dồn tiếp; không khớp → Lưu ý + nút nhập tay. File gốc ngày D = file mới nhất (đã tạo / nạp) có ngày ≤ D. Tự tạo sau giờ chốt + 5 phút, giữ 90 ngày. API `/api/shotreport/*` (chức năng `shotreport` ở Phân quyền), `/api/shotreport-admin/*` (Quản trị). `WebServer.MapRaw` (thân là file, ≤ 200 MB), `RawResult.FileName` (Content-Disposition).
- `app.js` / `app.css`: trang **Báo cáo shot khách hàng** (`pageShotReport`, `.srres/.srfiles`). `CongCu\KiemTraGiaoDien.js` thêm trang `shotreport`.
- Hướng dẫn: mục 10 mới + ảnh `24_bao_cao_shot_kh.jpg`; `TaoFileGuiDi.ps1`, PDF in lại. `TINH_NANG.md`: trang mới, quy tắc, thư mục lưu.
- **Kiểm tra**: MES_THU (bản sao MES 21/11 14:10, SQL 27 chạy 2 lần) + web 8099: nạp 3 file mẫu; tự tạo 21/11 chạy đúng; tạo 22/11: Samkwang sheet mới, J18480 tự nhận phần cộng trước 198 850; số đọc thử chỉ trong MES_THU: J18481 `=383150+1035` (N = 1000, ảnh NOTE), J18487 bảo dưỡng → G/H, J18603 không khớp → Lưu ý; Seowon `AH5 = 84500-AG6` (472) + cộng dồn đúng; UIL J42677 cột YR + công thức Day. Kiểm cấu trúc 3 file (XML, quan hệ, content type, sheetId, tên vùng, 1 sheet được chọn): đạt. **Chưa mở bằng Excel** (Excel trên server không chạy qua tự động hóa, kể cả với file gốc) → chờ anh Sơn mở file thử. `__runAudit` 5 cỡ + trang mới có Lưu ý dài: 0 lỗi.
- **Quay lại**: chép `Web` trong `Backup\` của lần cài (2 cột mới của Mold để lại – vô hại).

## 2026-11-21 (c) – Menu điện thoại gọn + bỏ ghi chú giải thích trên giao diện + hướng dẫn mới (gói `2026-11-21c_menu_dien_thoai_bo_ghi_chu`)
**Lý do**: anh Sơn 21/11: thu gọn Menu cho điện thoại (Android / iOS); ghi chú không cần thiết bỏ khỏi giao diện, chỉ để trong TINH_NANG.md và hướng dẫn; từ nay mỗi lần đổi tính năng / giao diện phải sửa luôn hướng dẫn. Anh chọn: 5 nút, QR giữa; Menu bảng ô trượt từ dưới; giữ số liệu / lỗi / cảnh báo sự cố.
- `app.js`: `PAGES` thêm `short` + `icon`; `MOBILE_TABS` = Tổng quan, Lý do dừng, Shot khuôn (+ Quét QR giữa, Menu); `shellBuild` dựng `.sheet` (ô theo nhóm, dòng tài khoản), `toggleSheet` (vuốt xuống / vùng tối / Esc / chọn ô), `logout()` dùng chung, `state.closeSheet`. Bỏ ~25 ghi chú giải thích (danh sách trong LyDo.txt của gói).
- `app.css`: điện thoại ẩn `.side` + nút ☰ tiêu đề; `.qrnav` nút tròn nổi; `.sheet/.sgrid/.suser`.
- Hướng dẫn: `HuongDan.html` sửa mục 1, 2, 3, 4, 7, 8, 9; ảnh chụp lại bằng công cụ mới `CongCu\ChupAnhHuongDan.ps1` (Chrome headless CDP, 390×844 → 600×1298, chụp trên bản thử); ảnh cũ thay thanh tiêu đề + thanh dưới (ghép System.Drawing). PDF: công cụ mới `CongCu\InPdfHuongDan.ps1` (CDP printToPDF A4, có nền) → 14 trang.
- `TINH_NANG.md`: mục 3 (thanh dưới, Menu mới) + "Quy tắc / ý nghĩa trên màn hình" (nội dung các ghi chú đã bỏ).
- **Kiểm tra**: MES_THU + web 8099: `__runAudit` mọi trang 5 cỡ: 0 lỗi, không lỗi JS; Menu mở / chọn ô / tự đóng (ô ≥ 76 px); Quản trị + Tổ trưởng. Chấm số trên ảnh hướng dẫn kiểm bằng ảnh ghép. Chưa thử điện thoại thật.
- **Quay lại**: chép `Web` trong `Backup\` của lần cài.

## 2026-11-21 (b) – Shot khuôn "chờ nhập số shot" bấm ra danh sách + Tổng quan bấm máy → Hoạt động máy (gói `2026-11-21b_shot_cho_nhap_may_tong_quan`)
**Lý do**: anh Sơn: (1) bấm mục khuôn "đang chờ" nhập số shot không ra danh sách khuôn; (2) Tổng quan bấm máy phải ra màn chi tiết máy như quét QR tem máy, có sẵn thay khuôn / nhập shot / lý do dừng… cho máy đó.
**Nguyên nhân (1)**: ô "Số đếm khuôn chờ xác nhận" ở Tổng quan chỉ đặt `#moldshot` → mở tab Nhập liệu (không có bảng, không lọc). Ngoài ra số đọc "Thiếu số" (lắp/tháo không nhập số) chỉ hết khi trưởng ca bấm Xác nhận – nhập số đọc kiểm tra sau đó vẫn không đóng (server: khuôn 180 thiếu số 20/11 09:14, đã nhập số 21/11 09:18 vẫn chờ).
- `app.js`: Tổng quan tách ô "Khuôn chờ nhập số shot" (Missing) / "Số đếm khuôn chờ xác nhận" (Pending), bấm → `#moldshot?only=miss|pend|warn` (tab Danh sách, lọc sẵn). Shot khuôn: bộ lọc `miss` / `pend` / `wait`; lọc chờ nhập bấm khuôn → `enterFor()` (tab Nhập liệu, chọn sẵn khuôn); dải vàng `.waitbar` "Khuôn chờ nhập số shot (n)" ở tab Nhập liệu; `#moldshot?machine=<id>` chọn khuôn đang lắp trên máy. `entryTabs()` trả thêm `show('in'|'hist')`. Tổng quan bấm ô máy → `#machine?id=` (trước: Tra cứu). Hoạt động máy: nút Thay khuôn / Nhập shot khuôn / Lý do dừng / SP lỗi (nếu bật + có quyền) / Tra cứu. `pageRejects` nhận `?machine=`.
- `app.css`: `.waitbar`, `.waitchip`; nút Hoạt động máy trên điện thoại 2 cột.
- `MoldShot.cs` (`AddReading`): ghi Check có số / Maint → các dòng Missing trước đó của khuôn chuyển Confirmed ("Tự đóng: …"); trả `closedMissing`.
- `Database\26_DongThieuSoDaNhap.sql` (mới, dọn dữ liệu cũ 1 lần – không thêm vào `THU_TU_CAI_DAT.txt`): đóng Missing đã có số đọc Check/Maint sau đó.
- **Kiểm tra**: MES_THU (bản sao lưu 21/11 02:00 + chép 3 số đọc 21/11 từ MES) + web 8099: bấm ô chờ → bảng ra đúng khuôn; bấm khuôn → Nhập liệu chọn sẵn; ghi số qua API → `closedMissing=1`, ô chờ biến mất; Tổng quan bấm A-02 → Hoạt động máy; Nhập shot khuôn chọn sẵn khuôn đang lắp A-02; Thay khuôn / Lý do dừng chọn sẵn A-02; SQL 26 chạy 2 lần (1 → 0 dòng). `__runAudit` + Hoạt động máy + Shot khuôn (lọc / máy / dải chờ) ở 1024×768, 1366×650, 1920×1080, 768×1024, 375×812: 0 lỗi. Đã xóa MES_THU + web thử.
- **Quay lại**: chép `Web` trong `Backup\` của lần cài (dòng đã tự đóng giữ Confirmed – vô hại; muốn mở lại: `UPDATE dbo.MoldCounter SET Status='Missing' WHERE ConfirmNote LIKE N'Tự đóng%'`).

## 2026-11-21 (a) – Ghi nhớ đăng nhập: mở app không phải đăng nhập lại (gói `2026-11-21a_ghi_nho_dang_nhap`)
**Lý do**: anh Sơn: "lưu mật khẩu khi đăng nhập để không phải đăng nhập lại mỗi lần mở app". Nguyên nhân cũ: phiên chỉ nằm trong bộ nhớ MesWeb (cài gói / khởi động lại = đăng xuất hết) + quá 12 giờ không dùng là hết phiên; ô mật khẩu `autocomplete=new-password` nên trình duyệt không đề nghị lưu. Anh chốt: ghi nhớ + cho lưu mật khẩu, 30 ngày, ô tích sẵn.
- `Database\25_GhiNhoDangNhap.sql` (mới, thêm vào `THU_TU_CAI_DAT.txt`): bảng `dbo.LoginToken` (TokenHash SHA-256, UserId, Client, UserAgent, LastUsed, ExpiresAt) + quyền mes_app. Không lưu mật khẩu.
- `Auth.cs`: `RememberTokens` (Create / Restore / Remove / RemoveUser; bảng chưa có thì bỏ qua, ghi log). `WebServer.cs`: cookie `mes_rem` (HttpOnly, SameSite=Strict, 30 ngày); không có phiên mà có `mes_rem` → `Restore` tạo phiên mới, gia hạn mã; mã sai/hết hạn → xóa cookie. `Ctx.SetCookie` → `SetCookies` (nhiều cookie, cả kết quả ảnh).
- `Api.cs`: Login nhận `remember`; Logout xóa mã của máy đó; tự đổi mật khẩu xóa mã các máy khác; quản trị khóa / đặt lại mật khẩu xóa mọi mã của người đó.
- `app.js` / `app.css`: ô "Ghi nhớ đăng nhập" (tích sẵn, nhớ lựa chọn + tên đăng nhập lần trước trong localStorage); `dialog` có `opts.form` (khung `<form>`), trường `autocomplete`, `check` (ô tích đứng trước chữ). Màn đăng nhập và Đổi mật khẩu dùng `username` / `current-password` / `new-password`.
- **Kiểm tra**: MES_THU (bản sao lưu 21/11 02:00) + web 8099: 16/16 bài thử API (ghi nhớ, mất phiên tự vào, không tích, mã giả, khóa tài khoản, đăng xuất, đổi mật khẩu, sai mật khẩu); khởi động lại web thử thật → mở lại vẫn vào thẳng; `__audit` màn đăng nhập + Đổi mật khẩu 5 cỡ: 0 lỗi. Đã xóa MES_THU + web thử. Chưa thử trên điện thoại thật.
- **Quay lại**: chép `Web` trong `Backup\` của lần cài (bảng `LoginToken` để nguyên không ảnh hưởng).

## 2026-11-20 (a) – Hướng dẫn sử dụng bằng hình cho kỹ thuật viên, có trong app (gói `2026-11-20a_huong_dan_trong_app`)
**Lý do**: anh Sơn cần file hướng dẫn bằng hình cho kỹ thuật viên từ lần đầu đăng nhập → cài app → nhập liệu hằng ngày, và đưa vào app.
- `HuongDan\HUONG_DAN_KY_THUAT_VIEN.html` (1 file, ảnh nhúng – gửi Zalo / in): 10 phần, 17 ảnh màn hình điện thoại có chấm đỏ đánh số. Nguồn `HuongDan\KyThuatVien\HuongDan.html` + `anh\*.jpg`; `TaoFileGuiDi.ps1` tạo file gửi đi + chép `huongdan.html` vào `src\MesWeb\wwwroot` và `Web\wwwroot`. Ảnh chụp trên MES_THU + gói r bằng Chrome headless (CDP từ PowerShell), 390×844.
- `app.js`: trang `guide` (menu ĐIỆN THOẠI → Hướng dẫn sử dụng, level 0, không có trong `Access.Pages` → mọi người xem); link ở màn đăng nhập → `guideOverlay()`. Không dùng iframe vì `X-Frame-Options: DENY` – `guideInto()` tải file, hiện trong Shadow DOM (`:root`→`:host`, `body`→`.gbody`), chặn link `#mục` để không đổi trang app. `MesWeb.csproj`: thêm `wwwroot\huongdan.html`. `CongCu\KiemTraGiaoDien.js`: thêm trang guide. CSS hướng dẫn dùng `@container` để không tràn khi hiện cạnh menu.
- **Trang Cài app** (pageInstall viết lại theo yêu cầu anh Sơn): Bước 1 chứng chỉ → Bước 2 mở HTTPS → Bước 3 cài app; http → Bước 3 khóa; https mà service worker lỗi SSL (bỏ qua cảnh báo chứng chỉ) → báo chưa tin chứng chỉ, khóa; không có /ca.cer → không khóa. Thử: HTTP thật + 3 trạng thái còn lại giả lập (eval lại hàm với giá trị thay), rà 5 cỡ 0 lỗi. Hướng dẫn phần 2 + HUONG_DAN_KY_THUAT_VIEN.pdf (13 trang) sửa theo.
- **Gói `2026-11-20b_cai_app_theo_buoc`** (20a đã cài 11:04 trước khi có phần này) – **trang Cài app** (`pageInstall` viết lại theo yêu cầu anh Sơn): Bước 1 chứng chỉ → Bước 2 mở HTTPS → Bước 3 cài app; http → Bước 3 khóa 🔒; https mà service worker lỗi SSL (bỏ qua cảnh báo chứng chỉ) → báo chưa tin chứng chỉ, khóa; không có `/ca.cer` → không khóa. Thử: HTTP thật + 3 trạng thái còn lại giả lập (eval lại hàm với giá trị thay), rà 5 cỡ 0 lỗi. Hướng dẫn phần 2 + `HUONG_DAN_KY_THUAT_VIEN.pdf` (13 trang) sửa theo.
- **Kiểm tra**: MES_THU + web 8099: link đăng nhập mở / Đóng; 17 ảnh; mục lục cuộn, giữ `#guide`; `__audit` trang guide 5 cỡ + `__runAudit` mọi trang 375×812 và 1024×768: 0 lỗi. Đã xóa MES_THU, web thử.
- **Quay lại**: chép `Web` trong `Backup\` của lần cài; hoặc xóa `Web\wwwroot\huongdan.html` (trang Hướng dẫn báo không tải được, phần khác không ảnh hưởng).

## 2026-11-19 (r) – Thông báo đẩy trên app MES, đợt 1 (gói `2026-11-19r_thong_bao_day`, công tắc push TẮT)
**Lý do**: anh Sơn chốt dùng thông báo trên app MES (không KakaoTalk); Quản trị chỉnh loại / nội dung / khi nào / gửi cho ai; "làm luôn nhưng chưa bật push, mai anh bật và test thực tế"; xưởng dùng cả Android và iPhone.
- `Database\24_ThongBao.sql` (mới, thêm vào `THU_TU_CAI_DAT.txt`): `PushSubscription`, `Notification`, `NotificationUser` + quyền mes_app.
- `WebPush.cs` (mới): VAPID ES256 (`ECDsa`), mã hóa aes128gcm RFC 8291 (ECDH qua `DeriveKeyFromHmac` = HKDF-Extract, AES-GCM tự ghép AES-ECB + GHASH), gửi `HttpWebRequest` TLS 1.2; `MesWeb.exe /pushtest` = kiểm bộ số RFC 8291 phụ lục A + JWT.
- `Notify.cs` (mới): 6 loại (STOP_LONG dùng `Api.DtGroupSql` gộp lần dừng; ALARM / OFFLINE theo `MachineLive`; MOLD_DUE / MOLD_OVER theo `vw_MoldShotStatus`; SYSTEM: Collector ngừng ghi, ổ đĩa < 10%); `Timer` 30 giây; 1 sự cố = 1 dòng (EventKey), nhắc lại theo `repeatMin/repeatMax`, tự `ResolvedAt`; giờ yên lặng; xóa thông báo > 90 ngày. API `/api/notify/me|read|subscribe|unsubscribe|test` (mọi người), `/settings|log|subs` (Quản trị). Cài đặt `WebSetting` 'Notify', khóa 'NotifyVapid'.
- `app.js`: chuông 🔔 (`refreshBell` 60 giây), `bellDialog`, `noticeDialog` (bật / tắt / gửi thử, hướng dẫn iPhone), `syncPushSub` (mở app gửi lại đăng ký, `silent` không ghi nhật ký), trang `pageNotify` (3 tab, hộp thoại sửa loại: vai trò, từng người, máy, nhắc lại, khẩn, giờ yên lặng, mẫu tin + chèn biến + xem trước). `sw.js`: `push` / `notificationclick` (cache v2). `app.css`: `.bellbtn`, `.noti`, `.chks`, `.notipv`…
- `Api.cs`: `DtCfg`, `DtGroupSql` → internal (dùng chung). `CongCu\KiemTraGiaoDien.js`: thêm trang notify.
- **Kiểm tra**: `/pushtest` ĐÚNG; MES_THU + web 8099: thông báo dừng lâu / lỗi / mất kết nối / khuôn (ngưỡng 10%) / Collector ngừng ghi đúng; tắt loại → ResolvedAt; Liên hệ sai bị chặn 400; gửi thật tới Google (410), Apple (400 BadDeviceToken khi Liên hệ thật, 403 BadJwtToken với `.invalid`), Mozilla (404) bằng đăng ký giả → chữ ký được chấp nhận, đăng ký hết hạn tự xóa; chuông / hộp thoại / trang Thông báo + `__runAudit` 5 cỡ: 0 lỗi. Chưa thử điện thoại thật (trình duyệt thử chặn quyền thông báo).
- **Quay lại**: chép `Web` trong `Backup\` của lần cài; bảng mới để lại không ảnh hưởng.

## 2026-11-19 (q) – Lý do dừng: gộp lần dừng, chỉ hỏi lần dừng dài, gợi ý, số đỏ (gói `2026-11-19q_ly_do_dung_gop`, đã cài 19/11 23:06)
**Lý do**: 7 ngày chỉ 17 / ~1 400 lần dừng/lỗi có lý do (≈1%). Anh Sơn: "tiến hành luôn, tự triển khai thêm logic hợp lý, giải thích vào md" → `PHUONG_AN_LY_DO_DUNG.md`.
- `Api.cs`: `DtGroupSql` (CTE: LEAD lấy EndTime trên `StatusEvent` từ @f−12h, đánh số nhóm bằng SUM các đoạn Chạy ≥ runSec, gộp Dừng/Lỗi, `STRING_AGG` Ids); `GET /api/downtime/groups`, `GET /api/downtime/pending`, `POST /api/downtime/settings` (Quản trị; `WebSetting` Name `Downtime`); `SetReason` cập nhật theo lô 1 000 id bằng `STRING_SPLIT` (tối đa 20 000), nhật ký ghi số lần dừng + số sự kiện.
- `app.js`: `pageDowntime` viết lại (bảng gộp mặc định, ô *Từng sự kiện* = bảng cũ, dòng tóm tắt, cột Gợi ý tự điền ô Lý do, nút ⚙ Ngưỡng, Xuất CSV theo bảng đang xem); `refreshDtBadge` + số đỏ trong `shellBuild` (2 phút/lần). `app.css`: `.navcount`, `.dtsum`.
- **Kiểm tra**: MES_THU + web 8099 (bản build mới): 41 lần dài thay ~1 400 dòng; gán 1 lần gộp → 3 `StatusEvent` đổi lý do, `AuditLog` đúng, số đỏ 16→15; gợi ý KHONGKH tự điền; ngưỡng 10 phút lưu / giá trị 0 bị chặn 400 / trả về 5; `__audit` trang Lý do dừng (cả 2 chế độ) + `__runAudit` mọi trang ở 5 cỡ: 0 lỗi. Đã xóa MES_THU, web thử.
- **Quay lại**: chép `Web` trong `Backup\` của lần cài (MesWeb.exe + wwwroot). Ngưỡng đã lưu (nếu có) nằm ở `WebSetting` – bản cũ bỏ qua.

## 2026-11-19 (p) – Hộp thoại: tiêu đề + nút luôn hiện, chỉ phần thân cuộn (gói `2026-11-19p_hop_thoai_nut_co_dinh`, đã cài 19/11)
**Lý do**: ảnh điện thoại anh Sơn sau gói (o): lịch sử Shot khuôn phải kéo xuống cuối mới thấy nút, thông tin khuôn trôi mất khi cuộn.
- `app.css`: `.overlay .dialog` = flex dọc; con `flex: none`, riêng `> .body` co lại và `overflow: auto` → tiêu đề, `.err`, `.foot` luôn hiện (mọi hộp thoại nổi; trang đăng nhập `.loginwrap` không đổi). `.foot` có kẻ trên. `.dialog > .note` có lề 18px.
- `app.js` (`history()` trong Shot khuôn): dòng thông tin khuôn tách khỏi `.body` thành `sub` nằm giữa tiêu đề và thân.
- **Kiểm tra**: MES_THU + web 8099: 375×812 cuộn thân tới cuối (1479/556 px) – tiêu đề, thông tin, 4 nút đứng yên; hộp thoại "Đọc kiểm tra" chồng lên: Hủy/Lưu trong màn hình; `__audit` hộp thoại + `__runAudit` mọi trang/tab ở 5 cỡ: 0 lỗi. Đã xóa MES_THU, web thử, .bak.
- **Quay lại**: chép `app.css`, `app.js` trong `Backup\` của lần cài.

## 2026-11-19 (o) – Hộp thoại trên điện thoại: bảng thẻ tràn, đè phần dưới (gói `2026-11-19o_sua_hop_thoai_dien_thoai`, đã cài 19/11 15:02)
**Lý do**: ảnh điện thoại anh Sơn – Shot khuôn → lịch sử khuôn J27789: thẻ "Các lần đọc bộ đếm" đè lên "Các lần lắp khuôn".
- Nguyên nhân: `.dialog .tablewrap { max-height: 40vh }` (gói shot khuôn 18/11) nằm sau khối `@media (max-width: 760px)` nên vẫn áp dụng trên điện thoại, nơi `.tablewrap` là `overflow: visible` (bảng → thẻ) → thẻ tràn khỏi khung 40vh.
- `app.css`: trong `@media (max-width: 760px)` cuối file thêm `.dialog .tablewrap { max-height: none; }` – mọi hộp thoại có bảng.
- `CongCu\KiemTraGiaoDien.js`: kiểm mới "Tràn dọc đè phần dưới" (`overflow-y: visible` + `max-height` + `scrollHeight > clientHeight`).
- **Kiểm tra**: bản sao DB `MES_THU` + web cổng 8099 (tài khoản thử tạo riêng trong MES_THU): bản cũ 375×812 tái hiện đúng ảnh, công cụ báo 2 lỗi; bản sửa: tiêu đề "Các lần lắp khuôn" nằm dưới bảng 1 (1086 < 1098 px), công cụ 0 lỗi; `__runAudit` mọi trang/tab + hộp thoại lịch sử ở 5 cỡ: 0 lỗi. Đã xóa MES_THU, web thử, file .bak thử (còn thư mục rỗng `E:\MES_Thu`).
- **Quay lại**: chép `app.css` trong `Backup\` của lần cài.

## 2026-11-19 (n) – Chép CapNhatTatCa.ps1 mới vào server; tạo 10 tài khoản Kỹ thuật (không có gói – dữ liệu DB)
- C:\InjectionMES\Scripts\CapNhatTatCa.ps1 = bản mục (m) (hash git khớp GitHub `2420d17` → CAP_NHAT coi là "đã đúng bản mới"; bản cũ lưu ở scratchpad phiên Claude). Từ giờ chạy CAP_NHAT.bat không xóa MatKhau.txt.
- Anh Sơn gửi danh sách 13 nhân viên kỹ thuật, mật khẩu mặc định do anh đặt (không ghi ở đây). Đã có sẵn `tuynh.inj`, `dai.inj`, `trung.inj` (giữ nguyên, không đặt lại mật khẩu). Tạo mới 10 tài khoản vai trò **Engineer**, `MustChangePassword = 1` (bắt đổi mật khẩu lần đầu), băm PBKDF2 giống `Passwords.Create` (salt 16 byte, 100 000 vòng, 32 byte), 1 giao dịch, ghi AuditLog "Tạo người dùng" (Computer = "INJ-MES-SERVER (Claude)"):
  `phuongnv.inj` Nguyễn Văn Phương · `khanh.inj` Đào Đức Khánh · `tien.inj` Nguyễn Viết Tiến · `hieu.inj` Nguyễn Đức Hiếu · `thanh.inj` Trần Đức Thành · `dat.inj` Lê Bá Đạt · `phuongnt.inj` Nguyễn Thế Phương · `quang.inj` Trương Tuấn Quang · `duong.inj` Dương Văn Đương · `huong.inj` Mùng Văn Hưởng.
- **Kiểm tra**: `POST /api/login` (web thật :8080) `huong.inj` + mật khẩu mặc định → 200, `mustChange: true`; `phuongnt.inj` + mật khẩu sai → 401. (Lần thử để lại LastLogin của huong.inj và 1 dòng "Đăng nhập thất bại" của phuongnt.inj.)
- **Quay lại**: Quản trị → Người dùng: khóa / xóa tài khoản.

## 2026-11-19 (m) – MatKhau.txt ra khỏi git: CAP_NHAT không bao giờ xóa / ghi đè MatKhau.txt; file mẫu; bộ cài máy mới (không có gói – chỉ script)
**Lý do**: đánh giá dự án 19/11: `MatKhau.txt` (3 mật khẩu) nằm trong git. Nếu gỡ nó khỏi git ngay thì `CapNhatTatCa.ps1` bản cũ sẽ **xóa file trên server** (file bị gỡ trong bản mới → `Remove-Item`) → dịch vụ hỏng khi khởi động lại. Anh Sơn chốt làm đợt 1 trước.
- `Scripts\CapNhatTatCa.ps1`: thêm `$KeepLocal = @('MatKhau.txt')`. File trong danh sách đã có trên server thì: không tính là xung đột khi server sửa khác GitHub, không ghi đè khi GitHub đổi, không xóa khi GitHub gỡ khỏi git (ghi "Giữ nguyên file riêng của server: …" vào kết quả).
- **Kiểm tra**: repo giả lập (origin + bản "server" có MatKhau.txt sửa riêng) – 3 lần chạy `CapNhatTatCa.ps1 -Root <giả lập> -SkipInstall`: GitHub sửa MatKhau.txt → giữ bản server, file khác cập nhật; GitHub gỡ MatKhau.txt khỏi git → file server còn nguyên; lần cập nhật thường sau đó → vẫn còn. Chưa chạy trên server thật.
- **Đợt 2 bị đẩy lên**: 13:03 anh Sơn đã xóa `MatKhau.txt` trên GitHub (commit `4bab38c`). `CapNhatTatCa.ps1` CŨ trên server sẽ xóa file khi kéo bản đó → Claude đã sao lưu `C:\InjectionMES\MatKhau.txt` → `E:\MES_Backup\MatKhau\MatKhau_20261119.txt` (so hash khớp) và làm luôn đợt 2:
  - MỚI `MatKhau.mau.txt` (3 dòng để trống → script nào cũng dừng nếu chưa điền, không cài nhầm mật khẩu mẫu); `.gitignore` thêm `MatKhau.txt`.
  - `Scripts\CaiDatMayChuMoi.ps1`: chưa có `MatKhau.txt` → tạo từ mẫu rồi dừng, nhắc chép từ máy cũ / điền. Lỗi bắt được khi thử: `$MkFile` và `$mkFile` là CÙNG biến trong PowerShell → điều kiện viết lại theo đường dẫn. Đã chạy đúng đoạn mã của script trên thư mục tạm: lần 1 tạo từ mẫu + dừng, lần 2 "thiếu dòng COLLECTOR", điền 3 mật khẩu thử → "đủ 3 mật khẩu hợp lệ". Cú pháp 2 script: 0 lỗi.
  - `HUONG_DAN_CAI_DAT.md`, `README.md`: MatKhau.txt không nằm trong git, mẫu + nơi sao lưu.
- **Cài**: TRƯỚC khi chạy `CAP_NHAT.bat`, `Scripts\CapNhatTatCa.ps1` trên server phải là bản mới (bản cũ đang chạy sẽ xóa MatKhau.txt). Nếu lỡ mất: chép `E:\MES_Backup\MatKhau\MatKhau_20261119.txt` về `C:\InjectionMES\MatKhau.txt`. Sau đó **nên đổi 3 mật khẩu** (`doi_mat_khau.bat`) – bản cũ vẫn còn trong lịch sử git.
- **Quay lại**: `git revert` commit này.

## 2026-11-19 (l) – Tổng hợp tính năng; gom gói cập nhật; bộ cài máy chủ mới (không có gói – chỉ tài liệu + script)
**Lý do**: anh Sơn: "tổng hợp lại các tính năng và thu gọn lại các bản cập nhật, sắp xếp lại các script để setup lại lên máy chủ mới khi cần".
- MỚI `TINH_NANG.md` (mọi tính năng theo trang / điện thoại / QR / lưu trữ / thu thập FANUC) và `HUONG_DAN_CAI_DAT.md` (cài máy chủ mới từng bước, sơ đồ thư mục, bảng công cụ). `README.md` thêm dòng trỏ sang 2 file này.
- MỚI `CAI_DAT_MAY_CHU_MOI.bat` → `Scripts\CaiDatMayChuMoi.ps1`: kiểm tra môi trường → DB `MES` (đã có: nâng cấp; chưa có: **khôi phục từ .bak** hoặc **tạo mới** + tùy chọn nạp 185 khuôn) → chạy `Database\THU_TU_CAI_DAT.txt` → gắn lại tài khoản SQL (DB từ máy khác) → SuaSQL2025 (Mixed + TCP 14330) → tạo / khởi động 2 dịch vụ chạy thẳng từ `Collector\`, `Web\` + tường lửa 80/8080 → HTTPS, sao lưu, Grafana (hỏi) → đánh dấu gói CapNhat đã cài → kiểm tra dịch vụ, web, 99_SelfTest. Chạy lại được.
- MỚI `Database\THU_TU_CAI_DAT.txt`: thứ tự 22 script (`*` luôn chạy, `moi` = 11 + 22 nạp khuôn khi tạo DB mới; bỏ 13_GopKhuon). `install_database.bat` đọc file này (trước chỉ chạy 01…09, 12, 14).
- Gom 33 gói đã cài `CapNhat\2026-11-*` → `LuuTru\GoiCapNhat_2026-11\` (bỏ bản sao exe/js/css trong gói, còn 184 KB: LyDo + SQL + DA_CAI). `CapNhat.ps1`: thư mục gói rỗng → đánh dấu BỎ QUA; `CapNhatTatCa.ps1`: dọn thư mục gói chỉ còn DA_CAI.txt (máy khác kéo bản mới còn sót thư mục trống).
- Sắp xếp công cụ: `CongCu\LuuTru\` = LAM_SACH, LAM_SACH_2, KIEM_TRA_NGHI_VAN, QUET_HE_THONG, TOI_UU_SERVER (xử lý sự cố 18/11 / gỡ phần mềm riêng máy này – không dùng cho máy mới, đã sửa đường dẫn); `Scripts\LuuTru\` = các .ps1 tương ứng + open_sql_firewall, chan_doan_sql, setup_backup_task, setup_grafana (thay bằng CaiSaoLuu / CaiGrafana), HoanTac_GopKhuon.sql.
- **Kiểm tra**: danh sách script chạy 2 lần liên tiếp trên DB trống (bản sao script đổi tên DB + tài khoản SQL thử) OK; cấu trúc bảng / view / thủ tục / chỉ mục trùng khớp MES thật (chỉ khác bảng MoldMerge của 13_GopKhuon); 99_SelfTest TẤT CẢ ĐỀU ĐÚNG. `CaiDatMayChuMoi.ps1 -ChiDb` thử chế độ Tạo mới (186 khuôn) và Khôi phục từ .bak (185 khuôn, 17 659 shot) OK; phần dịch vụ / SQL / HTTPS chưa chạy thử (sẽ khởi động lại dịch vụ đang chạy). DB + tài khoản thử đã xóa.
- **Lưu ý**: `MatKhau.txt` đang có trong repo GitHub (từ commit đầu) – repo phải để riêng tư.
## 2026-11-19 (k) – Shot khuôn vào nhóm NHẬP LIỆU + 2 tab (gói `2026-11-19k_shot_khuon_nhap_lieu`, đã cài)
- `app.js`: PAGES `moldshot` chuyển sau `molds`; `pageMoldShot` dùng `entryTabs`: tab Nhập liệu = ô tìm khuôn + `qrFindBtn` (`presetQr` tự xác nhận) + chọn loại Check/Maint + `counterBox` + ghi chú → `POST /api/moldshot/reading`. Đã thử trên bản sao: ghi 123.456 có ảnh, QrVerified = 1.

## 2026-11-19 (j) – Quét QR nhanh + QR ở mọi ô tìm khuôn / máy + màn Hoạt động máy (gói `2026-11-19j_quet_qr_nhanh`, đã cài)
- `app.js`: `quickScan()` (thanh dưới: QR khuôn → `#moldshot?mold=<id>` mở lịch sử khuôn; QR máy → `#machine?id=<id>`), `pageMachine` (trang ẩn khỏi menu, `hidden: true`), `mfield(select)` = ô Máy + nút QR, `qrFindBtn(input, 'mold'|'machine', after)`; `machineQrBtn` phát sự kiện `qrpick` → `listPage` tự tải. `pageDowntime` / `pageMolds` nhận `?machine=`. `Api.cs`: `GET /api/machine/activity?machine=&hours=`. Đã thử trên bản sao (khung 375 px) bằng camera giả lập.

## 2026-11-19 (i) – Tem QR khuôn (gói `2026-11-19i_tem_qr_khuon`, đã cài)
- `app.js`: `QRSPEC` (machine: mã máy; mold: mã tài sản) dùng chung cho `exportAll` / `printQr`; `machineLabel(code, name, px, name2)` thêm dòng phụ (khách hàng). File làm sẵn `TemQR\TemQR_Khuon_20261119.xlsx` + `.pdf` (184 khuôn đang dùng, sinh bằng Chrome headless từ dữ liệu MES – chỉ đọc). Đã thử: jsQR đọc ngược đúng, `/api/qr/resolve` ra đúng khuôn, Excel thật mở được 184 ảnh.

## 2026-11-19 (h) – QR máy ở Lý do dừng; tách nhập liệu / lịch sử (gói `2026-11-19h_tach_nhap_lieu_lich_su`, đã cài)
- `app.js`: `machineQrBtn(select)` (Lý do dừng, Sản phẩm lỗi; Lý do dừng đổi máy là tự tải); `entryTabs(page, canIn, title)` + `listPage({lazy})`: tab Nhập liệu / Lịch sử ở Thay khuôn và Sản phẩm lỗi, lịch sử chỉ tải khi mở tab. Đã thử trên bản sao (khung 375 px).

## 2026-11-19 (g) – iPhone không thấy khung quét QR (gói `2026-11-19g_khung_quet_ios`, đã cài 19/11 11:07)
- `app.css`: khung ngắm `z-index:2` + `translate3d` (Safari vẽ video đè khung), bỏ `inset`/`aspect-ratio` (iOS cũ), bóng tối 100vmax. `app.js`: `webkit-playsinline`; trang HTTP → iPhone không có camera trực tiếp (app camera không có khung) → nhắc 1 lần/phiên mở `https://<server>:8443`. Chưa thử trên iPhone thật (Chromium hiển thị khung đúng).

## 2026-11-19 (f) – Ô nhập số chỉ nhận số + bàn phím số trên điện thoại; tối giản thao tác nhập liệu (gói `2026-11-19f_o_nhap_so_toi_gian`, đã cài 19/11 11:01)
- `app.js`: bộ nhập `numInput(kind)` (`count` = số đếm shot, chia nhóm 1.234.567 · `int` · `num` nhận , hoặc .): `type=text` + `inputmode` numeric/decimal + `pattern=[0-9]*`, lọc ký tự lạ khi gõ / dán, giữ vị trí con trỏ, chạm vào = chọn hết. `dialog()` hỗ trợ kiểu `count/int/num` và gửi đi chỉ chữ số (`numVal`). Áp cho: ô số đếm Thay khuôn, Đọc kiểm tra / Ghi bảo dưỡng (**lỗi cũ: ô chữ**), mọi ô int/num Danh mục (thêm, sửa, sửa nhiều dòng), Số lỗi, Dừng từ (phút).
- Tối giản: chụp bộ đếm xong tự focus ô số; quét QR máy xong tự mở quét tem khuôn; "Từ lúc" lấy giờ lúc bấm Ghi nếu chưa sửa tay; **lỗi cũ**: trang Thay khuôn mở ra đã chọn sẵn khuôn đầu danh sách → nay trống; Sản phẩm lỗi tự chọn ca + ngày ca (`curShift`, ca qua nửa đêm → ngày hôm trước), nhớ máy (localStorage `mes.rejMachine`), Enter = Lưu.
- `Api.cs`: lookups `shifts` thêm `s`/`e` (giờ bắt đầu / kết thúc 'HH:mm').
- Đã thử trên bản sao `MES_THU` (khung điện thoại 375 px): gõ "ab12x3456" → 123.456; chèn giữa số giữ con trỏ; Danh mục khuôn lưu cavity / chu kỳ "30,5" → 30.50 / bảo dưỡng 60000 đúng; ca 03:00 ngày 19 → Ca đêm ngày 18.
**Quay lại**: chép `Backup\2026-11-19f_o_nhap_so_toi_gian_…\Web` vào `Web\` (dừng MesWeb trước).
## 2026-11-19 (e) – Lưu ảnh bộ đếm làm dữ liệu huấn luyện đọc số; tem QR máy đúc trong Excel + In tem QR (gói `2026-11-19e_du_lieu_ocr_tem_qr_may`, CHỜ anh chạy CAP_NHAT.bat)

**Lý do**: anh Sơn: "lưu ảnh bộ đếm để lấy dữ liệu training model offline"; "thêm cột dữ liệu mã QR của máy đúc trong dữ liệu excel, có thể xuất excel ra và in dán lên máy đúc".

**Thay đổi**:
- `Database\23_DuLieuOcr.sql`: `MoldCounter` thêm `CounterSerial`, `CropFile`, `Glare`, `Sharp`, `Geo`; index serial; view `vw_OcrDataset` (nhãn = `CounterValue`, `NhanTinCay` = OK/Confirmed). **Đã lỡ chạy lên MES thật lúc thử (script có `USE MES`)** – chỉ thêm cột trống / view, chạy lại không đổi gì; web cũ không dùng các cột này.
- app.js (`analyzeCounter`, `findQRs`, `pickSensorQr`, `cropLcd`, `lcdQuality`, `manualCrop`, `ocrBody`): sau khi chụp tìm tem QR bộ đếm (chữ bắt đầu "CSC"), cắt + nắn thẳng vùng số theo tem (đơn vị cạnh QR: ngang -3.2…-0.1, dọc -0.8…1.1 – bao cả ShotLine Mold Sensor và Samsung Digital Shot Counter), đo lóa (> 2 % điểm trắng → nhắc chụp lại) / độ nét; nút "✎ Khoanh vùng số" (chạm 2 góc) cho bộ đếm cơ không có tem. `photoPicker(onChange, assetFn)` có `anaEl`, `ocr()`; gửi `crop/serial/glare/sharp/geo` (tiền tố `old`/`new` ở Thay khuôn).
- `MoldShot.cs`: `ReadOcr` lưu `<ảnh>_so.jpg` (≤ 512 KB, JPEG) + ghi cột (Insert trả `SCOPE_IDENTITY`); dọn ảnh 3 năm bỏ qua `_so.jpg`; `/api/moldcounter/photo/{id}?crop=1`; lịch sử trả `HasCrop`, `CounterSerial`, `Glare`. Lỗi phân tích / thiếu dữ liệu không bao giờ chặn việc ghi số.
- `CongCu\XuatDuLieuOCR.ps1` + `XUAT_DU_LIEU_OCR.bat`: xuất `E:\MES_DuLieuOCR\DuLieuOCR_<ngày giờ>\` (`anh\`, `vungso\`, `nhan.csv`, `DOC_TOI.txt`); tham số `-TuNgay`, `-Db`, `-AnhDir`.
- Tem QR máy: bộ tạo QR `QRGEN` (byte, mức M, phiên bản 1–6) + `machineLabel`; `makeXlsx(…, opts)` chèn ảnh PNG vào ô (`images`, `rowHeights`); Danh mục → Máy: Excel thêm cột "Nội dung QR" + "Tem QR (in dán lên máy)" (nhập lại thì bỏ qua 2 cột này – `QR_COLS`), nút "▦ In tem QR" (cỡ 4/5/6/8 cm, số tem/máy; in bằng `body.printing` + `@media print`).

**Kiểm tra** (bản sao CSDL sáng 19/11 `MES_THU` + MesWeb bản thử 8099, thư mục ảnh riêng `E:\MES_Thu\Anh`; đã xóa hết):
- 6 ảnh thật (18–19/11): 3 bộ đếm có tem QR (ShotLine ×2, Samsung DSC ×1) tự cắt đúng màn số; 2 bộ đếm cơ (PRACTICABLE, PROGRESSIVE) báo không có tem → khoanh tay ra ảnh cắt 384×208; 1 ảnh lóa / tem nhỏ → nhắc chụp lại. Thời gian phân tích 0,5–1,6 s (máy chủ).
- Đọc kiểm tra + Thay khuôn (khuôn tháo ra + lắp vào): DB có serial, CropFile, Glare, Sharp, Geo; file `_so.jpg` ~11 KB. SQL 23 chạy 2 lần không lỗi. Công cụ xuất: 5 mẫu, 3 ảnh vùng số, `nhan.csv` đúng.
- Bộ tạo QR: 22 chuỗi (1–99 ký tự, tiếng Việt, đường link) tạo rồi jsQR đọc lại đúng 22/22. Excel thật (16.0) mở file mẫu: ảnh tem ở ô D2, 90×128 pt. In tem: 19 máy × 2 = 38 tem 50 mm. `/api/qr/resolve?text=A-01` → máy A-01. Khổ điện thoại 375 px không tràn.
- CHƯA thử: chụp thật bằng điện thoại, in thật ra giấy, Excel bản đầy đủ 19 máy mở bằng Excel (chỉ kiểm cấu trúc XML).

**Quay lại**: chép `Backup\2026-11-19e_du_lieu_ocr_tem_qr_may_…\Web` vào `Web\` (dừng MesWeb trước). Cột SQL mới để nguyên không hại.

---

## 2026-11-19 (d) – Tem QR khuôn = mã tài sản + "01" vẫn nhận đúng khuôn; nút hộp thoại không tràn trên điện thoại (gói `2026-11-19d_qr_duoi_01`, đã cài)

**Lý do**: anh Sơn gửi ảnh điện thoại (Shot khuôn → hộp lịch sử khuôn): hàng nút cuối hộp thoại bị cắt mất nút "Đổi mã QR". Tem QR trên khuôn: có cái đúng mã tài sản, có cái = mã tài sản + "01" (VD tài sản J4321 → QR J432101).

**Thay đổi**:
- `Qr.cs` `FindMold`: khớp nguyên mã (cả chuỗi / đoạn link / từng cụm) trước; không thấy thì thử từng mã bỏ "01" ở cuối (mã ≥ 5 ký tự). Mọi chỗ quét QR khuôn đều qua hàm này (Thay khuôn, xác nhận khung bộ đếm `Verify`, Shot khuôn). Không đổi dữ liệu `Mold.AssetCode`.
- `app.css`: `.dialog .foot` thêm `flex-wrap: wrap`; điện thoại: nút chia 2 cột, cao 42 px.
- `CapNhatTatCa.ps1` cài gói mới nhất TRƯỚC rồi mới tới gói cũ → khi có nhiều gói chờ phải chép file mới nhất vào mọi gói chờ (lần này 19b, 19c đã cài lúc 07:56 nên không cần).

**Kiểm tra**: bản sao CSDL sáng 19/11 + MesWeb bản thử 8099: `/api/qr/resolve` J44252, J4425201, "J44252 01", link `?id=J4425201` → khuôn SM-F971U / COVER_SUB UB CONN #5; J1677501, R245927701 → đúng khuôn; J442520, XYZ01 → chưa gán (đúng). Hộp lịch sử khuôn khổ 375 px: 4 nút 2 hàng trong khung, `CongCu\KiemTraGiaoDien.js` không báo lỗi. Đã xóa DB / bản thử. CHƯA thử quét tem thật.

**Quay lại**: chép `Backup\2026-11-19d_qr_duoi_01_…\Web` vào `Web\` (dừng dịch vụ MesWeb trước).

---

## 2026-11-19 (c) – Ô tìm kiếm tìm theo mọi thông tin của mục (gói `2026-11-19c_tim_kiem_moi_thong_tin`, đã cài 19/11 07:56)

**Lý do**: anh Sơn: các ô tìm kiếm phải tìm theo toàn bộ thông tin của mục liên quan, vd. tìm khuôn theo model, item, mã tài sản, tên khách hàng trong 1 ô.

**Thay đổi** (`MesWeb.exe` + `app.js`, không đổi SQL):
- Cách tìm chung: nhiều từ cách nhau dấu cách, không dấu (đ = d), không phân biệt hoa/thường, dòng phải có đủ các từ ở bất kỳ thông tin nào. JS: `words()`, `hasWords()`, `moldText()` (tên, mã, model, item, #số, sản phẩm/khách hàng, mã tài sản), `MOLD_Q`. Máy chủ: `Sql.Words(q, args, cột…)` → `REPLACE(CONCAT(…) COLLATE Latin1_General_CI_AI, 'đ','d') LIKE @w0 …` (có thoát `% _ [`).
- `/api/lookups` (molds) và `/api/cond/molds` trả thêm Code, Model, Item, MoldNo, ProductName, AssetCode. `/api/moldchanges?q=` tìm khuôn + máy + ghi chú + người nhập, trả thêm AssetCode. `/api/audit?q=` thêm cột Computer. `/api/cond/changes` nhận `names=` (tên thông số từ nhãn tiếng Việt).
- Trang: Thay khuôn (ô Tìm khuôn + lịch sử), Danh mục (THÊM ô tìm mọi cột cho mọi bảng; dòng đã tích bị lọc ẩn thì bỏ chọn), Shot khuôn, Điều kiện đúc (tab theo khuôn; tab lịch sử thêm ô Tìm khuôn, ô thông số tìm bằng tên tiếng Việt), Nhật ký thao tác.

**Kiểm tra**: bản sao CSDL sáng 19/11 (`MES_THU`, đã xóa) + MesWeb bản thử cổng 8099: "seowon pogo" → đúng khuôn (API lịch sử + Danh mục 10/185), "J16775" → 1 khuôn theo mã tài sản, "samkwang #7 rear" ở Thay khuôn → 2/184, "dang nhap" ở Nhật ký → "Đăng nhập", "100%_" → không lỗi, rỗng; "thoi gian giu" ở lịch sử thông số A-03 → chỉ Thời gian giữ áp 1/2; Danh mục: lọc ẩn dòng đã tích → bỏ chọn. Khổ điện thoại 375 px không tràn ngang. CHƯA thử trên điện thoại thật.

**Quay lại**: chép `Backup\2026-11-19c_tim_kiem_moi_thong_tin_…\Web` vào `Web\` (dừng dịch vụ MesWeb trước).

---

## 2026-11-19 (b) – Sửa thanh cuộn ngang bị tụt xuống cuối trang; rà lỗi giao diện mọi trang (gói `2026-11-19b_sua_thanh_cuon`, đã cài 19/11 07:56)

**Lý do**: anh Sơn: thanh cuộn ngang của bảng không dính trên trang, phải kéo xuống tận cùng mới thấy; kiểm tra toàn bộ, không để lỗi giao diện kiểu này tồn tại.

**Nguyên nhân + sửa** (chỉ `app.js` / `app.css`):
- Danh mục (lỗi do gói 19a của em): sau khi tải lại, `body.style.minHeight = ''` xóa luôn `min-height:0` của khung → bảng giãn hết chiều cao, `.page` cuộn, thanh cuộn ngang nằm cuối bảng. Nay trả về `'0'`.
- Cỡ tablet 761–820 px (menu nằm trên, `.shell` dạng cột): `.main` thiếu `min-height:0` → bị nội dung kéo dài → OEE, Shot khuôn, Thay khuôn, Danh mục, Thay đổi thông số đều tụt thanh cuộn ngang. Thêm `min-height:0` cho `.main` (mọi cỡ màn hình).
- `.split > .grow` (Thay đổi thông số) và cột phải của Tra cứu thiếu `min-height:0` → thêm.
- Điện thoại: màn hình FANUC (rộng cố định 980 px) để trong `.fscroll`, giới hạn `max-height: 100dvh - 170px` → cuộn 2 chiều trong khung, thanh cuộn ngang thấy được khi cuộn tới.
- Hộp "Sửa nhiều dòng" trên điện thoại: ô "Đổi" + tên cột cùng hàng, ô nhập xuống dòng.

**Kiểm tra**: bản sao CSDL thật + MesWeb bản thử cổng 8099; script rà tự động (chỉ ở bản thử) đi qua 25 trang/tab, kiểm: phần tử cuộn ngang mà cao hơn vùng nhìn thấy (không bao giờ thấy thanh cuộn ngang), cả trang / khung trang tràn ngang, nút / ô nhập tràn khỏi màn hình. Kết quả trước sửa: 1024×768 lỗi Danh mục sau khi lưu; tablet 768×1024 lỗi 8 trang/tab; điện thoại lỗi Tra cứu – Giá trị hiện tại. Sau sửa: 1024×768, 1366×650, 1920×1080, 768×1024, 375×812 – 0 lỗi; Danh mục sau khi lưu: bảng cuộn trong khung (463 px), giữ vị trí dọc 1500 / ngang 300; hộp lịch sử Shot khuôn và hộp Sửa nhiều dòng trên điện thoại không tràn. Chưa kiểm tra trên điện thoại thật.

**Quay lại**: chép `Backup\2026-11-19b_sua_thanh_cuon_…\Web\wwwroot` vào `Web\wwwroot\`.

---

## 2026-11-19 (a) – Danh mục: giữ vị trí sau khi sửa / xóa; chọn nhiều dòng để Sửa / Sao chép / Xóa (gói `2026-11-19a_danh_muc_chon_nhieu`, đã cài – lỗi thanh cuộn ngang sửa ở gói 19b)

**Lý do**: anh Sơn: sửa, xóa ở Danh mục thì danh sách tự trôi về đầu, không giữ ở chỗ vừa thao tác; muốn làm kiểu Ecount ERP – ô tích ở đầu dòng, nút sửa / xóa / sao chép nhiều mục cùng lúc.

**Thay đổi** (chỉ `app.js` / `app.css`, không đổi MesWeb.exe / SQL):
- Nguyên nhân trôi: tải lại xóa bảng → khung cuộn (`.page`) co lại → vị trí về 0. Nay nhớ vị trí cuộn (`.page`, bảng, cửa sổ) + giữ chiều cao trong lúc vẽ lại rồi trả về; giữ các dòng đang chọn (theo khóa); dòng vừa sửa / thêm tô vàng (`tr.flash`).
- `grid()`: thêm `preselect`, `onSelect`, `clearSel()` (dùng chung cho mọi bảng có ô chọn).
- Danh mục: ô chọn đầu dòng + chọn tất cả; thanh nút dính trên cùng (`.catbar`): Thêm mới / Sửa / Sao chép / Xóa / Bỏ chọn / "Đã chọn N dòng". Sửa nhiều dòng: hộp có ô "Đổi" từng cột, chỉ ghi cột được tích (gửi lại đủ giá trị của từng dòng qua `POST /api/catalog/{bảng}` như sửa 1 dòng → vẫn qua mọi kiểm tra của server); bỏ các cột riêng từng dòng (mã, Số #, IP, mã tài sản). Sao chép nhiều dòng: lần lượt từng hộp "Thêm từ bản sao" (1/N…, "Lưu & tiếp", Hủy = dừng). Xóa nhiều dòng: xác nhận 1 lần, lỗi từng dòng báo riêng.

**Kiểm tra**: bản sao CSDL thật (`MES_THU`, đã xóa) + MesWeb bản thử cổng 8099: Khuôn – cuộn xuống 3000 px, sửa 3 khuôn đổi "Chu kỳ bảo dưỡng" = 60 000 → chỉ cột đó đổi, vẫn ở 3000 px, 3 dòng tô vàng, vẫn chọn; sửa 1 dòng (bấm vào dòng) ở 2000 px → giữ 2000 px; sao chép 2 khuôn (Số # 99) → 2 hộp lần lượt, thêm 2 khuôn; xóa 2 khuôn đó → giữ vị trí, bỏ chọn; xóa 2 khuôn đã có lịch sử → báo lỗi từng dòng, không xóa. Khổ điện thoại: thanh nút dính dưới tiêu đề (~120 px). CHƯA thử trên điện thoại thật.

**Quay lại**: chép `Backup\2026-11-19a_danh_muc_chon_nhieu_…\Web\wwwroot` vào `Web\wwwroot\`.

---

## 2026-11-18 (ad) – Nạp mã tài sản (mã QR) cho mọi khuôn từ số Asset (gói `2026-11-18q_nap_ma_tai_san`, đã cài)

**Lý do**: anh Sơn: mã QR trên khuôn chính là số Asset → cập nhật tất cả dữ liệu.

**Thay đổi**: `Database/22_NapMaTaiSan.sql` (mới): `Mold.AssetCode` = số Asset đang nằm trong ô Sản phẩm (`<Khách> | Asset <số>`, nạp từ danh sách khuôn – `11_DanhSachKhuon.sql`). Ô Sản phẩm **giữ nguyên**, vì `13_GopKhuon.sql` nhận khuôn trong danh sách nhờ chữ `| Asset` – bỏ đi thì chạy lại 13 sẽ gộp nhầm. Không ghi đè mã đã gán tay; số trùng / số đã thuộc khuôn khác → không gán, in danh sách. Chạy lại được.

**Kiểm tra**: bản sao CSDL thật lúc 21:xx 18/11 (`BACKUP … COPY_ONLY` → `MES_THU`, đã xóa): gán 184 khuôn, lần chạy thứ 2 gán 0; không có số trùng / sai dạng; đối chiếu `Data\LuuTru\DanhSachKhuon_DaNap.csv` theo mã khuôn: 184/184 khớp. Dòng CSV `SM-X236B-BRACKET_MAIN CAM#1/R2567617` không còn trong MES (khuôn #174 bị xóa ở Danh mục 18/11 13:55 bởi admin) → không thêm lại. Còn 2 khuôn đang dùng chưa có số Asset: `F971-REAR MAIN BTM#2` (khuôn nhập tay, danh sách không có #2), `EF-BX620 2ND-POGO LOWER#1` (nhập tay; có thể trùng với `EF-BX620-BRACKET_POGO LOWER 2ND#1` – J16775) → quét tem để gán hoặc nhập ở Danh mục → Khuôn. 7 khuôn cũ đã gộp (ngừng dùng) không cần mã.

**Quay lại**: `UPDATE dbo.Mold SET AssetCode = NULL` (chỉ cột mã tài sản, không đụng gì khác).

---

## 2026-11-18 (ac) – Quét QR khuôn / máy đúc; camera có khung ngắm (gói `2026-11-18p_qr_khuon_may`, đã cài)

**Lý do**: anh Sơn: khuôn có tem QR mã tài sản (VD R2679BD8), máy đúc có tem QR mã máy (A-01…) → quét để chọn / xác nhận khuôn, máy; chụp bộ đếm và quét QR có khung ở giữa cho dễ ngắm. Có khuôn không có tem QR hoặc không có bộ đếm → QR không bắt buộc ở đâu cả, vẫn chọn tay như cũ.

**Thay đổi**
- `Database/21_MaTaiSan.sql` (mới): `Mold.AssetCode nvarchar(30)` (viết HOA; không trùng do MesWeb kiểm tra – không dùng filtered index vì bắt QUOTED_IDENTIFIER ON cho mọi script sqlcmd sửa dbo.Mold); `MoldCounter.QrVerified bit`.
- `src/MesWeb/Qr.cs` (mới): `GET /api/qr/resolve?text=&want=mold|machine` – tìm khuôn theo mã tài sản (hoặc mã khuôn), máy theo mã máy (không phân biệt hoa thường, bỏ qua `-`/khoảng trắng); QR là link thì lấy đoạn cuối đường dẫn / tham số; chưa gán thì trả mã gợi ý. `POST /api/qr/assign` (Tổ trưởng): gán mã cho khuôn – trùng khuôn khác bị chặn, đổi mã cũ phải xác nhận. `Verify()`: QR gửi kèm số đếm phải đúng khuôn, sai → lỗi 400.
- `MoldShot.cs`: nhận `oldQr`/`newQr` (Thay khuôn), `qr` (Đọc kiểm tra / Bảo dưỡng) → `QrVerified = 1`; khuôn không có bộ đếm lắp vào có quét QR thì vẫn ghi 1 dòng; Expect trả `asset`; Shot khuôn trả `AssetCode`, lịch sử trả `QrVerified`. `Api.cs`: Danh mục Khuôn thêm "Mã tài sản" (chuẩn hóa + chặn trùng).
- `app.js`/`app.css` + `wwwroot/jsQR.js` (jsQR 1.4.0, Apache-2.0, tải từ cdn.jsdelivr.net, anh Sơn đồng ý): camera trong trang khi mở HTTPS – khung vuông (QR, tự nhận, rung khi đọc được) / khung chữ nhật 5:2 (bộ đếm, bấm Chụp), nút đèn flash nếu máy hỗ trợ, nút chuyển sang app camera; HTTP / không mở được camera → app camera điện thoại, QR đọc từ ảnh (cả ảnh rồi phần giữa phóng to, thử QR đảo màu). Giải mã: BarcodeDetector (Chrome Android) hoặc jsQR. Thay khuôn: "QR máy", "QR khuôn" (chọn khuôn + khung "Khuôn lắp vào" tự ✓), "Quét QR khuôn" trong mỗi khung số đếm (sai khuôn báo đỏ; chưa có mã → hỏi gán). Shot khuôn: "QR khuôn" mở lịch sử, cột "Mã QR", lọc "Chưa có mã QR", "Gán / Đổi mã QR", cột QR ✓ trong lịch sử. Khuôn không có bộ đếm: ẩn ô số / reset, ẩn "Đọc kiểm tra". Đổi khuôn trong khung số đếm thì bỏ số + ảnh của khuôn trước (trước đây ảnh khuôn cũ còn lại).

**Kiểm tra**: MSBuild Release OK. DB thử `MES_THU` (bản sao lưu 18/11 02:00, đã xóa sau khi thử): SQL 20 + 21 chạy 2 lần OK. API: `a01` → máy A-01; mã chưa gán → gợi ý mã (cả dạng link); gán R2679BD8 cho khuôn 1 → tra ra khuôn 1; gán trùng / đổi mã không xác nhận / mã sai dạng bị chặn; tháo khuôn với QR khuôn khác → 400, QR đúng → `QrVerified = 1`; khuôn không có bộ đếm lắp không ảnh / không QR → không có dòng số đếm. Giao diện (trình duyệt trên server, camera giả bằng canvas, giải mã QR giả): khung vuông / chữ nhật hiện đúng cả khổ điện thoại, chụp ra ảnh, "QR khuôn" chọn khuôn + tự ✓, quét sai khuôn báo đỏ, lưu lắp khuôn → `QrVerified = 1`; Shot khuôn: gán mã cho khuôn không có bộ đếm, ghi bảo dưỡng có QR. **CHƯA thử camera + tem QR thật trên điện thoại** (server không có camera; jsQR chỉ thử tải được, chưa giải mã ảnh QR thật).

**Quay lại**: chép `Backup\2026-11-18p_qr_khuon_may_…\Web` vào `Web\` (dừng MesWeb trước). Cột mới để lại không ảnh hưởng bản cũ.

---

## 2026-11-18 (ab) – Shot khuôn: số đếm bộ đếm khuôn + ảnh khi lắp / tháo, lịch sử, cảnh báo bảo dưỡng (gói `2026-11-18o_shot_khuon`, đã cài 18/11 20:08)

**Lý do**: anh Sơn: lưu shot của mỗi khuôn khi hạ / lên khuôn bằng ảnh chụp bộ đếm của kỹ thuật, có lịch sử và cảnh báo. Phương án + các điểm anh chốt: `PHUONG_AN_SHOT_KHUON.md` (mục 9). Làm trực tiếp trên server.

**Thay đổi**
- `Database/20_ShotKhuon.sql` (mới): `dbo.MoldCounter` (Kind Mount/Unmount/Check/Maint, MoldChangeId = dòng thay khuôn tạo ra, IntervalId = lần lắp, CounterValue, IsReset, MachineShots, ExpectedValue, Deviation, Status OK/Pending/Confirmed/Missing, Reason, PhotoFile, xác nhận); `Mold.NoCounter`, `Mold.MaintIntervalShots` (NULL = 50 000); `vw_MoldShotInterval` (UsedShots = lớn hơn của shot máy và chênh số đếm khuôn); `vw_MoldShotStatus` (EstValue, ShotsSinceMaint từ lần bảo dưỡng – chưa có thì từ lần đầu có dữ liệu, MaintLevel 0/1 ≥ 90 %/2 ≥ 100 %).
- `src/MesWeb/MoldShot.cs` (mới): kiểm tra + lưu số đếm khi thay khuôn (khuôn tháo ra có bộ đếm: bắt buộc số + ảnh; khuôn lắp vào: tùy, không nhập → Missing); số lùi bị chặn trừ khi "Bộ đếm đã thay / về 0"; lệch > 2 % và > 50 shot (tháo) hoặc > 50 so với lần đọc trước (lắp) → Pending. API `GET /api/moldshot`, `/api/moldshot/{id}/history`, `POST /api/moldshot/reading` (Check/Maint), `POST /api/moldshot/confirm/{id}`, `DELETE /api/moldshot/reading/{id}`; dùng chung `GET /api/moldcounter/expect|photo/{id}|summary`. Ảnh JPEG lưu `PhotoDir` (mặc định `E:\MES_AnhBoDem\yyyy\MM\`), xem qua API có đăng nhập; tự xóa ảnh quá `PhotoKeepYears` (3) năm.
- `Api.cs`: AddMoldChange gọi PlanChange → ghi MoldChange → ghi số đếm (lỗi thì xóa lại cả hai + ảnh); DeleteMoldChange bỏ số đọc đi kèm; Danh mục Khuôn thêm 2 cột. `WebServer.cs`: `RawResult` (trả ảnh), MaxBody 8 MB. `Access.cs`: chức năng `moldshot` (xem: Chỉ xem, ghi: Tổ trưởng). `Program.cs`: dọn ảnh mỗi ngày.
- `app.js`/`app.css`: Thay khuôn có khung "Khuôn tháo ra" / "Khuôn lắp vào" (số dự kiến, ô số, 📷 Chụp bộ đếm – camera sau, thu nhỏ 1600 px JPEG 0.85, đọc bằng FileReader vì CSP chặn blob:), hỏi lý do khi lệch (có "Giai đoạn đầu MP – tháo bộ đếm"); trang mới **THEO DÕI → Shot khuôn** (lọc, thanh % chu kỳ, lịch sử + ảnh, Đọc kiểm tra, Ghi bảo dưỡng, Xác nhận, Xóa); Tổng quan thêm ô khuôn quá hạn / sắp đến hạn / chờ xác nhận; `dialog` có `onCancel`.

**Kiểm tra**: MSBuild Release OK. Khôi phục bản sao lưu 18/11 02:00 thành DB `MES_THU` (đã xóa sau khi thử): script chạy 2 lần OK; view đúng (khuôn 1: 969 + 1 195 shot). MesWeb bản thử cổng 8099 trỏ `MES_THU`: Thay khuôn A-04 tháo F971 #8 / lắp X236 #4 với ảnh giả → 2 dòng MoldCounter + 2 file ảnh; thiếu ảnh / số lùi / ảnh không phải JPEG bị chặn; đọc lệch → Pending, Tổng quan đếm 2, xác nhận → Confirmed; ảnh trả 200 image/jpeg, chưa đăng nhập 401; trang Shot khuôn + hộp lịch sử + khổ điện thoại hiển thị đúng. CHƯA thử chụp ảnh thật bằng điện thoại.

**Quay lại**: chép `Backup\2026-11-18o_shot_khuon_…\Web` vào `Web\` (dừng MesWeb trước). Bảng / cột mới để lại không ảnh hưởng bản cũ.

---

## 2026-11-18 (aa) – Sắp xếp theo cột; Phân quyền & bật/tắt chức năng; bộ lọc Tra cứu; tiếng Việt mọi trang (gói `2026-11-18n_phan_quyen_sap_xep`, CHỜ anh chạy CAP_NHAT.bat)

**Lý do**: anh Sơn: (1) bảng cho sắp xếp theo từng cột; (2) ẩn/hiện chức năng theo quyền, Quản trị có menu phân quyền + bật/tắt chức năng không dùng; (3) Tra cứu thông số thêm bộ lọc; (4) "Bộ thông số" vẫn hiện mã tag – đồng nhất tiếng Việt.

**Thay đổi**
- `Database/19_PhanQuyen.sql` (mới): bảng `dbo.WebSetting(Name, Value, UpdatedAt, UpdatedBy)` + quyền mes_app. Dòng `Access` = JSON `{pages:{id:{on,view[],edit[]}}}`.
- `src/MesWeb/Access.cs` (mới): danh sách chức năng + quyền mặc định (= quyền cũ); `RouteMap` gắn API với chức năng (params/series→lookup, params/at→changes, cond/*, alarms, oee, downtime, moldchanges ghi→molds, rejects, catalog/*); `Allowed`: chức năng tắt → chặn mọi người; Quản trị luôn được; GET cần Xem, lệnh ghi cần Sửa. API dùng chung (lookups, overview, params/list, params/changes, molds/mounted, moldchanges GET) giữ quyền gốc. Chưa có bảng → mặc định. Nhớ cấu hình 15 s.
- `WebServer.cs`: API gắn chức năng kiểm tra theo `Access.Allowed` thay cho MinRole. `Api.cs`: `GET/POST /api/access`; `params/changes` nhận `names` (danh sách mã, `STRING_SPLIT`) để tìm theo tên tiếng Việt.
- `app.js`/`app.css`: `grid` sắp xếp khi bấm tiêu đề cột (tăng → giảm → bỏ; ô trống cuối; so tiếng Việt có số; nhớ theo bảng trong `SORTS`; `c.sortBy`); `canView/canEdit` từ `/api/access` ẩn menu, thanh nhập liệu và nút Xóa ở Lý do dừng / Thay khuôn / Sản phẩm lỗi / Danh mục / Điều kiện đúc; trang **Phân quyền & tính năng** (Quản trị; bảng Bật / Được xem / Được nhập-sửa theo vai trò, Lưu, Hủy, Trả về mặc định). Tra cứu: lọc nhóm, loại, "chỉ đã chọn", "Chọn hết (đang lọc)", ô "Theo khuôn" (đặt Từ–Đến theo lần lắp khuôn), Bảng dữ liệu "chỉ dòng có thay đổi", Giá trị hiện tại theo bộ lọc; CSS nhóm trong danh sách (trước đây thiếu). Bộ thông số tại 1 thời điểm: Nhóm + tên tiếng Việt; lịch sử thay đổi: bảng đếm tiếng Việt, ô tìm theo tên tiếng Việt; Điều kiện đúc: bỏ cột Mã.
- Gói j/k/l/m chưa cài: thay app.js + app.css bằng bản này.

**Kiểm tra**: MSBuild MesWeb Release OK; `19_PhanQuyen.sql` chạy 2 lần trên tempdb OK; `node --check`; máy chủ giả (node, dữ liệu mẫu) + trình duyệt: lọc nhóm Giữ áp + Chọn hết + Tải → bảng 3 cột tiếng Việt, áp số nguyên, sắp xếp ▲; Giá trị hiện tại lọc 3/12; lịch sử thay đổi tìm "ap giu"; bộ thông số Nhóm/tên VN; tìm khuôn "m105 it" → 1/300; Phân quyền: tắt OEE + cho Chỉ xem xem Thay khuôn → vai trò Chỉ xem không thấy OEE, Thay khuôn không có thanh nhập/nút Xóa. CHƯA chạy với SQL thật (lưu phân quyền vào WebSetting, kiểm tra chặn API ở server).

---

## 2026-11-18 (z) – Làm tròn áp suất / % về số nguyên; Tra cứu thông số tiếng Việt; Thay khuôn có ô tìm khuôn (gói `2026-11-18m_lam_tron_tra_cuu`, CHỜ anh chạy CAP_NHAT.bat)

**Lý do**: anh Sơn: (1) áp suất chỉ có số nguyên – làm tròn; (2) giá trị % cũng làm tròn số nguyên; (3) Tra cứu thông số hiện tên tiếng Việt, mã tag ẩn nhưng vẫn tìm được; (4) Thay khuôn phải tìm và chọn khuôn nhanh khi có rất nhiều khuôn.

**Thay đổi**
- `src/InjectionCollector/Drivers/FocasDriver.cs`: `FocasItem.Round` (-1 = không làm tròn). Tag áp suất mặc định `Round` 0 (lưu số nguyên sau khi bù trục vít); tag có `"Round": n` trong ConfigJson làm tròn n số lẻ (AwayFromZero). Collector build lại (`Collector\` + gói m).
- `Database/18_LamTron.sql` (mới, gói m): thêm `"Round": 0` cho tag EjectForceMax / EjectForceMax2 mọi máy FANUC; mẫu 03/06/14/15 đã có sẵn. Collector cũ bỏ qua khóa này nên thứ tự cài không quan trọng.
- `app.js` (src, `Web\`, gói m; gói j/k/l chưa cài cũng thay bằng bản này): `pDec/pnum` – tên chứa `Press` hoặc bắt đầu `EjectForce` hiện số nguyên ở mọi bảng (cột `pv: true`), biểu đồ, màn hình FANUC (lực đẩy 0 số lẻ); `sameVal(a, b, name)` so số nguyên cho các thông số này (không báo lệch 1099,9 / 1100 ở Điều kiện đúc). Tra cứu thông số: danh sách theo nhóm + tên tiếng Việt (`pInfo`), tìm bỏ dấu (`fold`) theo tên/mã/nhóm, tên tiếng Việt trên biểu đồ, bảng, thống kê, CSV, Giá trị hiện tại (thêm cột Nhóm); nhãn `ShotCount`. Thay đổi thông số: cột Thông số tiếng Việt. Thay khuôn: ô "Tìm khuôn" (nhiều từ, không dấu) lọc lại danh sách, hiện "n / tổng khuôn", Enter chuyển sang danh sách; ban đầu không chọn sẵn khuôn nào (trước đây chọn sẵn khuôn đầu tiên).

**Kiểm tra**: MSBuild Release x86 OK; `FocasItem.Apply` (PowerShell 32-bit nạp exe): áp raw 6188000 ×1.265625 → 1391 (không làm tròn 1391.37), lực đẩy raw 58326 → 11. `18_LamTron.sql` chạy thử tempdb: lần 1 thêm 2 tag, lần 2 → 0. `node --check app.js` OK, thử hàm `fold/pnum/sameVal` bằng node. CHƯA mở web thật (trên server).

**Lưu ý**: trang Thay đổi thông số sẽ có 1 lần đổi cho mỗi thông số áp suất đang có số lẻ (vd 1099.9 → 1100) do làm tròn.

---

## 2026-11-18 (y) – Bổ sung đơn vị: lực kẹp = Ton, gia tốc user = mm/s², bật/tắt đùn 1/0 (gói `2026-11-18l_don_vi`, CHỜ anh chạy CAP_NHAT.bat)

**Lý do**: anh Sơn trả lời các giá trị chưa có đơn vị: gia tốc user D296 = mm/s²; lực kẹp D1218 = Ton (ô trên màn hình FANUC web đang ghi "giây" – sai); D398 bật/tắt đùn 1 = Bật, 0 = Tắt; số bước / số shot để trống đơn vị; D1155 giữ trong FanucMatcher để dò, chưa đưa vào MES.

**Thay đổi**: `app.js` (src, `Web\`, gói l; app.js trong gói j/k chưa cài cũng thay bằng bản này): lực kẹp `Ton`, gia tốc user `mm/s²`, nhãn bảng thông số. `src/FanucMatcher/DiaChi.csv`: ClampForce Ton, InjAccel mm/s2 (hệ số 1 – chưa so giá trị màn hình), RecOnOff ánh xạ `0=Tắt;1=Bật`. Không đổi database / giá trị.

**Kiểm tra**: `node --check app.js` OK.

---

## 2026-11-18 (x) – "Dừng trước phun" T66: hệ số đúng ×0.0001 (raw 1000 = 0.1 s) (gói `2026-11-18k_t66_0_1s`, CHỜ anh chạy CAP_NHAT.bat)

**Lý do**: anh Sơn xác nhận trên màn hình máy: T66 raw 1000 = **0.1 s** (đơn vị 0.1 ms). Mục (v) ×0.001 (1 s) là sai. Lúc sửa máy .11 không kết nối được (EW_SOCKET) nên chưa đọc lại.

**Thay đổi**
- Tag InjDelay T66 `"Scale": 0.0001` trong `03_SeedData.sql`, `06_Update_FanucConfig.sql`, `14_TrucVit_DiaChiMoi.sql`.
- `Database/17_T66_0_1s.sql` (mới, gói k): tag InjDelay T66 có Scale 0.008 hoặc 0.001 → 0.0001; chạy lại không đổi gì.
- `app.js` (src, `Web\` đang chạy, gói k, và gói j – để gói j nếu chưa cài không trả web về bản cũ): ô Dừng trước phun 2 số lẻ.
- `src/FanucMatcher/DiaChi.csv`: Hệ số 0.0001, 2 số lẻ.

**Kiểm tra**: 17 chạy thử trên tempdb (Scale 0.008 → sửa, 0.001 → sửa, 0.0001 → giữ; chạy lần 2 → 0). `node --check app.js` OK. CHƯA đọc lại máy thật.

**Cách cập nhật**: chuột phải `CAP_NHAT.bat` → Run as administrator (tự kéo GitHub + cài k rồi j nếu j chưa cài). Trang Thay đổi thông số sẽ có 1 lần Dừng trước phun đổi sang 0.1 do sửa hệ số.

---

## 2026-11-18 (w) – CAP_NHAT.bat chạy 1 lần: kéo GitHub + cài mọi gói (CHỜ anh làm bước khởi động 1 lần)

**Lý do**: anh Sơn muốn chạy 1 file bat là xong. Trước đây phải `git stash`/`git pull`/`git stash pop` bằng tay rồi chạy CAP_NHAT.bat nhiều lần; `git stash` toàn bộ đã trả `Web\wwwroot\app.js` về bản cũ (mục v / sự cố 18/11).

**Thay đổi**
- `CAP_NHAT.bat`: tự xin quyền Admin, gọi `Scripts\CapNhatTatCa.ps1` (cả khối lệnh đọc 1 lần nên git cập nhật chính file bat cũng không sao).
- `Scripts\CapNhatTatCa.ps1` (mới):
  1. `git fetch`; nếu server lệch nhánh/có commit riêng → DỪNG. Chỉ xử lý file thay đổi giữa bản cũ và bản mới: file nhật ký (`LICH_SU_CAP_NHAT.md`, `KetQua\*`) cất riêng rồi ghép lại (không ghép được → lấy bản GitHub, dòng cũ còn trong `git stash list`); file chương trình đã đổi trên server mà giống hệt bản mới (vd exe đang chạy) → giữ nguyên, không ghi lại; khác cả bản cũ lẫn bản mới → DỪNG, báo danh sách, không đổi gì. Không dùng `git pull`/`git stash` toàn bộ/`reset --hard`.
  2. Gọi `Scripts\CapNhat.ps1 -Pkg <gói>` cho từng gói chưa có `DA_CAI.txt`, mới nhất trước; gói lỗi (SQL lỗi / DA_CAI ghi "CÓ LỖI") → dừng. Gộp kết quả từng gói vào `KetQua\CapNhat_TatCa_ketqua.txt`.
- `.gitignore`: bỏ qua `KetQua/CapNhat_TatCa_ketqua.txt`.

**Kiểm tra** (bản clone giả lập server trong thư mục tạm): HEAD cũ 78558a7 + exe mới + dòng "Đã cài" thêm + KetQua sửa → cập nhật lên 0687234, ghi 19 file, giữ exe, LICH_SU có cả mục mới lẫn dòng "Đã cài"; chạy lại → "Đã là bản mới nhất"; app.js sửa tay → DỪNG, không đổi gì; vòng cài với CapNhat.ps1 giả: cài j → i → h → g, gói lỗi thì dừng. CHƯA chạy trên server thật (Admin, git trên server).

**Khởi động 1 lần trên server** (server đang có CAP_NHAT.bat cũ): PowerShell (Admin):
`cd C:\InjectionMES; git fetch origin; git checkout origin/master -- CAP_NHAT.bat Scripts/CapNhatTatCa.ps1`
rồi chuột phải `CAP_NHAT.bat` → Run as administrator. Từ lần sau chỉ cần chạy CAP_NHAT.bat.

---

## 2026-11-18 (v) – [SAI, xem mục x: đúng là ×0.0001] Sửa hệ số "Dừng trước phun" T66 ×0.008 → ×0.001 (gói `2026-11-18j_t66_dung_truoc_phun`, CHỜ anh chạy CAP_NHAT.bat)

**Lý do**: anh Sơn so màn hình máy .11: T66 lưu **ms** (raw 1000 = 1.000 s); bản trước ra 8,00 s. Anh xác nhận **D284 lỗi áp phun có bù trục vít là đúng** (không sửa).

**Thay đổi**
- Tag InjDelay T66: `"Scale": 0.001` trong `03_SeedData.sql`, `06_Update_FanucConfig.sql`, `14_TrucVit_DiaChiMoi.sql` (gói g đã cài – giữ nguyên bản trong gói).
- `Database/16_T66_DungTruocPhun.sql` (mới, trong gói j): tag InjDelay ở T66 có Scale 0.008 → thay bằng định nghĩa đúng; chạy lại không đổi gì.
- `src/MesWeb/wwwroot/app.js` + `Web/wwwroot/app.js` (bản đang chạy) + gói j: ô Dừng trước phun 3 số lẻ.
- `src/FanucMatcher/DiaChi.csv`: Hệ số 0.001, 3 số lẻ.

**Kiểm tra**: 16 chạy thử trên tempdb (tag cũ → sửa, tag khác địa chỉ → giữ, chạy lần 2 → 0); driver collector đọc thật máy .11 → InjDelay = 1 (s). `node --check app.js` OK.

**Cách cập nhật** (trên server): `git pull origin master` – nếu báo vướng `LICH_SU_CAP_NHAT.md` thì `git stash push LICH_SU_CAP_NHAT.md` trước (KHÔNG stash cả thư mục). Rồi chạy `CAP_NHAT.bat` (Run as administrator). Trang Thay đổi thông số sẽ có 1 lần Dừng trước phun 8 → 1 do sửa hệ số.

---

## 2026-11-18 (u) – Sửa công thức Lực đẩy MAX D3068 / D3070 (gói `2026-11-18i_luc_day`, CHỜ anh chạy CAP_NHAT.bat)

**Lý do**: anh Sơn đổi lực đẩy MAX trên máy .11 sang 11 % → FanucMatcher ghi D3068 = D3070: 58982 → 58326, app hiện 89,0 %. Máy lưu **phần còn lại** (100 % − giá trị cài): % = 100 − raw × 100 / 65536 (10 % = 58982, 11 % = 58326). Mục (t) ghi 90 % là sai.

**Thay đổi**
- Tag EjectForceMax / EjectForceMax2: `"Scale": -0.00152587890625, "Offset": 100` trong `03_SeedData.sql`, `06_Update_FanucConfig.sql`, `14_TrucVit_DiaChiMoi.sql` (cả bản trong gói g – gói g chưa cài thì cài luôn công thức đúng).
- `Database/15_LucDay_DaoNguoc.sql` (mới, gói `2026-11-18i_luc_day`): máy nào đã có 2 tag này mà chưa có Offset (đã cài gói g bản đầu) → thay bằng định nghĩa đúng; chạy lại không đổi gì.
- `src/FanucMatcher/DiaChi.csv` (+ bin\Release): Hệ số -0.00152587890625, Offset 100.

**Kiểm tra**: 15 chạy thử trên tempdb (máy có tag cũ → sửa 2, máy chưa có tag → 0, chạy lần 2 → 0). Driver collector + cấu hình mới đọc thật máy .11 → EjectForceMax = 10,0 (anh đã trả máy về 10 %).

**Cách cập nhật**: `git pull` trên server rồi chạy `CAP_NHAT.bat` (Run as administrator) đến khi báo không còn gói mới. Thứ tự giữa gói i và h/g không quan trọng; h phải trước g (CAP_NHAT tự lấy gói mới nhất trước: i → h → g). Nếu gói g đã cài, trang Thay đổi thông số sẽ có 1 lần đổi lực đẩy 90 → 10 do sửa công thức.

---

## 2026-11-18 (t) – Bù áp suất theo đường kính trục vít + 17 địa chỉ PMC mới + app FanucMatcher (2 gói: `2026-11-18h_truc_vit_buoc1_collector` rồi `2026-11-18g_truc_vit_buoc2_db_web`, CHỜ anh chạy CAP_NHAT.bat 2 lần)

**Lý do**: máy 192.168.10.11 (S-2000i 250B) trục vít **D32**, các máy khác D36 ⇒ áp suất đọc thấp hơn máy 0,790 = (32/36)² (áp giữ 869 / máy 1100). Phần bù làm sáng 18/11 nằm ở bản cũ, bản InjectionMES trên server (thư mục này) chưa có. Anh Sơn gửi thêm địa chỉ mới và yêu cầu app đối chiếu dữ liệu kiểu màn hình FANUC, chỉ FOCAS2, không database.

**Thay đổi**
- `src/InjectionCollector/Drivers/FocasDriver.cs`: `ScrewDiameter` / `PressRefDiameter` trong ConfigJson, `FocasItem.Factor` = (36/D)² cho tag áp suất (`"Press": true`, hoặc Offset -1302.25063, hoặc Unit chứa kgf); kiểu dữ liệu mới `UWord` (Word không dấu). `MachineRunner.cs`: log đường kính + hệ số khi khởi động máy.
- `Database/03_SeedData.sql`, `06_Update_FanucConfig.sql`: mẫu cấu hình 105 tag, `ScrewDiameter` 36; `MoldOpenFull` D1164 → R884 (cùng giá trị).
- `Database/14_TrucVit_DiaChiMoi.sql` (mới, thêm vào `install_database.bat`): mọi máy Focas – ScrewDiameter 36 nếu chưa có, máy IP .11 (192.168.10.11 / 192.168.1.11) = 32 (bảng `@ds`), PressRefDiameter 36, MoldOpenFull → R884, thêm 17 tag nếu chưa có tên; in bảng máy / D / số tag.
- Tag mới (Kind Setpoint): InjPAlarmMode D130 Byte (2 bật/0 tắt), InjPressAlarm D284 (áp), InjDelay T66 ×0.008, MoldCloseSteps D1152 Byte, MoldOpenSteps D1154 Byte, EjectMode D1184 Byte, EjectStartMode D1188 Byte, EjectStartPos D1164 ×0.001, EjectForceMax D3068 / EjectForceMax2 D3070 UWord ×100/65536 (%), HeatScrewOn D5500, HeatSyncMode D5862, HeatNozzleOn D5518, HeatN1On D5548, HeatN2On D5558, HeatN3On D5568, HeatHopperOn D5608.
- `src/MesWeb/wwwroot/app.js`: màn hình FANUC hiện lỗi áp phun, dừng trước phun, số bước đóng/mở, chế độ/vị trí bắt đầu/lực đẩy pin, bật/tắt nhiệt từng vùng + nhiệt trục vít/đồng bộ; nhãn tiếng Việt cho bảng thông số.
- **App mới `src/FanucMatcher/`** (WinForms .NET 4.7 x86, FOCAS chỉ đọc, không DB, không nằm trong InjectionMES.sln – build riêng bằng `build.bat`): màn hình kiểu FANUC theo nhóm, bảng địa chỉ sửa được lưu `DiaChi.csv` (108 dòng mặc định), cột Giá trị máy để so ✓/✗, hiện B/W/L/hex cùng địa chỉ, ô trục vít D, log `Log\ThayDoi_*.csv`, `TheoShot_*.csv`, `SoKhop_*.csv`.

**Kiểm tra**
- Build MSBuild VS (InjectionCollector, FanucMatcher) không lỗi/cảnh báo; `node --check app.js` OK.
- `14_TrucVit_DiaChiMoi.sql` chạy thử trên **tempdb** của SQL Express máy anh (bảng Machine giả 4 máy, rồi xóa): máy .35 → D36 + 17 tag (105), máy .11 → D32, máy đã có D40 + InjDelay → giữ D40, thêm 16; chạy lần 2 không đổi gì. CHƯA chạy trên DB MES thật.
- **Đọc thật máy 192.168.10.11 (chỉ đọc, 18/11 chiều)**: driver mới + cấu hình 105 tag + D32 → 105 giá trị trong 14 lần gọi FOCAS (đọc dải ≤200 byte chạy được trên máy thật). Áp giữ 1/2 = 1099,9 (máy 1100), áp trước đùn 100,0, D130 = 2 (bật), D1152 = 5, D1154 Word 261 → Byte 5, D1188 = 6 (mở hết), D1164 = R884 = 380 mm, D3068 = D3070 = 0xE666 → 90,0 %, nhiệt VP/N1/N2/N3/phễu đều = 3, D5500 = 0, D5862 = 1, T66 raw 1000 → 8,00 s.
- CHƯA so trên màn hình máy (cập nhật: T66 = ms – mục (v); D284 bù trục vít đúng): D1155 = 1 (byte cao D1154, chưa rõ nghĩa), D284 có cần bù trục vít không (đang bù như mọi áp suất: 2553,9; không bù 2017,9).

**Cách cập nhật**: chép 2 gói sang `C:\InjectionMES\CapNhat\`, chuột phải `CAP_NHAT.bat` → Run as administrator **2 lần**: lần 1 cài gói h (exe collector mới – CAP_NHAT lấy gói mới nhất trước), lần 2 cài gói g (SQL + web). Phải theo thứ tự này vì collector cũ không hiểu kiểu `UWord` trong ConfigJson mới (báo cấu hình sai → máy Mất kết nối). Sau lần 2 chờ 1 phút xem `KetQua\CapNhat_ketqua.txt` (bảng KiemTra: máy .11 D32, 105 tag; giá trị tag mới). Lưu ý: trang Thay đổi thông số máy .11 sẽ có 1 lần đổi áp suất 869 → 1100 (do sửa quy đổi).

**Quay lại**: bản cũ InjectionCollector.exe / app.js trong `Backup\<tên gói>_<giờ>\`. Nếu trả exe cũ SAU khi đã chạy bước 2 thì phải xóa 2 tag EjectForceMax / EjectForceMax2 (kiểu `UWord`) khỏi ConfigJson, nếu không collector cũ báo cấu hình sai. Exe mới chạy được với ConfigJson cũ.

---

## 2026-11-18 (s) – Dọn dẹp C:\InjectionMES bản 2 (CHỜ anh chạy DON_DEP.bat)

**Lý do**: anh Sơn yêu cầu làm sạch, dọn dẹp lại thư mục server. Sau đợt dọn 17/11 (mục 2026-11-17 e) đã có thêm 7 gói cập nhật, 6 bản sao lưu, 3 file `MesWeb.exe.config.bak_*`, ~20 file kết quả công cụ bảo mật/tối ưu, file của gói hoãn; `bin\Release\Web\MesWeb.exe.config` còn bản cũ (chưa có HTTPS/cổng 80) → `install_service.bat` sẽ cài lại cấu hình cũ.

**Thay đổi**: `Scripts\DonDep.ps1` viết lại (bản 2), `DON_DEP.bat` giữ nguyên. Liệt kê trước, gõ Y mới làm:
- XÓA: Web\ / Collector\ / Grafana\ trong gói CapNhat đã cài (giữ LyDo, DA_CAI, *.sql); Backup giữ 2 lần gần nhất + lần gần nhất có Web / Collector / Grafana, bỏ thư mục rỗng; log > 60 ngày; *.tmp, Thumbs.db, ~$*.
- CHUYỂN: `Web\MesWeb.exe.config.bak_*` → `Backup\CauHinh_Web\`; kết quả công cụ (Port, NghiVan, LamSach, Cong80, Https, QuetHeThong, ToiUu2…) → `KetQua\LuuTru\` (giữ CapNhat_ketqua, DonDep_ketqua, ToiUu2_KhoiPhuc.ps1, InjectionMES-CA.cer); `Data\DanhSachKhuon_DaNap.csv`, `Data\TongHop_Khuon_DienCavityCycle.xlsx` (gói hoãn c) → `Data\LuuTru\`.
- ĐỒNG BỘ `bin\Release` = bản đang chạy (thêm MesWeb.exe.config, InjectionCollector.exe.config, dll).
- Kiểm tra sau: dịch vụ MesWeb / InjectionCollector / Grafana, web :8080, dung lượng trước/sau; thêm dòng "Đã dọn dẹp" vào file này.
- Không đụng: MatKhau.txt, Web\ + Collector\ đang chạy, Database, Scripts, CongCu, src, Grafana (gồm BanXuat), Data còn lại (kể cả `danh sách khuôn .zip`).

**Kiểm tra**: rà tay cú pháp (ngoặc cân, không có biến trùng tên khác hoa/thường). CHƯA chạy trên Windows.

**Quay lại**: file chuyển nằm trong các thư mục `LuuTru` / `Backup\CauHinh_Web` – chép lại chỗ cũ nếu cần. File đã xóa là bản sao (gói đã cài / sao lưu cũ) – bản đang chạy không bị đụng.

---

## 2026-11-18 (r) – Gộp 13 khuôn nhập tay cũ vào khuôn danh sách mới (gói `2026-11-18f_gop_khuon`, ĐÃ CÀI 12:53 THÀNH CÔNG – gộp 10/13)

**Lý do**: gói nạp khuôn (mục q) đã cài 10:48: thêm 185 khuôn, cập nhật 0 → 13 khuôn anh nhập tay trước đó (khách trống, vd `X236-BRK CAM#1`) không khớp tên khuôn mới (`SM-X236B-BRACKET_MAIN CAM#1`) → 1 khuôn thật có 2 mã, lịch sử lắp khuôn + điều kiện đúc nằm ở mã cũ, cavity/cycle chuẩn nằm ở mã mới. Anh Sơn chọn gộp.

**Thêm mới**
- `CapNhat\2026-11-18f_gop_khuon\Database\13_GopKhuon.sql`:
  - Bảng mới `dbo.MoldMerge` (khuôn cũ/mới, ProductName + Active cũ, Cavity/Cycle khuôn mới trước khi gộp, danh sách Id MoldChange + MoldCondition đã chuyển, AUTO/MANUAL, UndoneAt).
  - Ghép TỰ ĐỘNG khi: cùng Số # (bỏ `#`, khoảng trắng); Model cũ bỏ `SM-`/`-` nằm trong Model mới (≥3 ký tự, vd X236 ~ SM-X236B); mọi từ của Item cũ có trong Item mới (`_ - ( )` = khoảng trắng; BRK/BRKT = BRACKET; BOTTOM = BTM); nhiều ứng viên → lấy khuôn thừa ít từ nhất, vẫn hòa → không ghép; khuôn mới đã có lịch sử lắp / điều kiện đúc riêng → bỏ qua (tránh 1 khuôn 2 máy). Ghép TAY: điền `@manual` (mã cũ, mã mới) – dùng cho gói sau.
  - Gộp trong 1 transaction: chuyển `MoldChange.MoldId`, `MoldCondition.MoldId` sang khuôn mới; khuôn mới đang tạm Cavity 1 / Cycle 30 s mà khuôn cũ khác → lấy của khuôn cũ; khuôn cũ `Active = 0`, ProductName `ĐÃ GỘP → <mã mới>` (không xóa). Có bảng khác tham chiếu dbo.Mold → dừng (RAISERROR) chưa gộp.
  - In: danh sách GỘP, BỎ QUA, CHƯA GỘP (kèm ứng viên) vào `KetQua\CapNhat_ketqua.txt`.
- `KiemTra.sql`: khuôn đã gộp, khuôn cũ còn lại, khuôn đang lắp từng máy (Cavity/Cycle/Shot item), khuôn lắp trùng 2 máy (X236 A-04/A-05).
- `Scripts\HoanTac_GopKhuon.sql`: hoàn tác (trả MoldChange/MoldCondition, Active/ProductName khuôn cũ, Cavity/Cycle khuôn mới; ghi UndoneAt); `@OldCode` để hoàn tác 1 khuôn.
- Không thêm vào `install_database.bat` (chỉ là chuyển dữ liệu; cài mới không có khuôn cũ).

**Kiểm tra**: sqlglot (T-SQL) đọc được các câu lệnh; mô phỏng luật ghép bằng Python trên 185 khuôn: X236 BRK CAM #1 → SM-X236B-BRACKET_MAIN CAM#1 (không lẫn #1/R2567617), F971 REAR MAIN BTM #4/#8 → SM-F971U-…#4/#8, BX620 POGO LOWER #1 → EF-BX620-BRACKET_POGO LOWER#1 (không lấy LOWER 2ND), DX625 POGO #1 → hòa LOWER/UPPER → không ghép. CHƯA chạy SQL thật (không có SQL Server trong sandbox) – 13 khuôn cũ thật chưa biết tên → xem kết quả.

**Chưa xử lý**: dòng lắp trùng X236-BRK CAM#1 trên A-04 + A-05 (dữ liệu cũ) – KiemTra sẽ in, anh xác nhận máy đúng rồi sửa ở trang Thay khuôn.

**Kết quả 12:53**: gộp 10 khuôn (X236-BRK CAM#1/#3/#4 → SM-X236B-BRACKET_MAIN CAM#…; F971-REAR MAIN BTM#1,3–8 → SM-F971U-BRACKET_REAR MAIN BTM#…), chuyển 6 lần thay khuôn + 5 phiên bản điều kiện đúc. Chưa gộp 3: `X236-BRK CAM#2`, `F971-REAR MAIN BTM#2` (danh sách mới không có Số # 2), `EF-BX620 2ND-POGO LOWER#1` (Model ghi "EF-BX620 2ND" – nhiều khả năng là `EF-BX620-BRACKET_POGO LOWER 2ND#1`, đang lắp trên A-03 → chờ anh xác nhận để ghép tay). Còn dòng lắp trùng SM-X236B-BRACKET_MAIN CAM#1: A-04 (Id 3, 17/11 13:54–22:25) và A-05 (Id 4, từ 17/11 17:21).

**Quay lại**: chạy `Scripts\HoanTac_GopKhuon.sql` bằng sqlcmd (lệnh ở đầu file). Bảng MoldMerge để lại không ảnh hưởng.

---

## 2026-11-18 (q) – Nạp khuôn + Cavity / Cycle chuẩn từ Kế hoạch 2026 V1 (gói `2026-11-18d_nap_khuon`, ĐÃ CÀI 10:48 THÀNH CÔNG – thêm 185, tổng 198 khuôn)

**Lý do**: anh Sơn yêu cầu lấy cavity + cycle time chuẩn từ `Data\Kế hoạch 2026 V1.xlsx`, điền cho danh sách khuôn và cập nhật database; chỉ dùng các sheet đang hiện của `danh sách khuôn .xlsx` (bỏ sheet ẩn).

**Dữ liệu**
- Khuôn: 3 sheet đang hiện `SEOWON 2026` (78), `SAMKWANG.` (99), `UIL` (8) = **185 khuôn** (bỏ trùng ASSET NO + SỐ #).
- Cavity/Cycle: sheet `Tổng hợp Sản xuất` + `Lệnh SX` của kế hoạch, công đoạn Injection*. Ghép tay theo Model (bỏ SM-/hậu tố, vd `F966` = SM-F966U) + Item (vd `HOME KEY BRK TOP` = `KEY BRACKET_HOME TOP`) → **131 khuôn có số liệu**; 54 khuôn không có trong kế hoạch → tạm Cavity 1 / Cycle 30 s (ô đỏ trong file).
- Khác màu khác cycle: EF-BX620 POGO UPPER (32/36 → 36), EF-DX625 CASE FRONT UK/US (34/42 → 42). SM-F741U BRACKET_DAMPER cavity 32 theo kế hoạch – cần kiểm tra.

**Thêm mới**
- `CapNhat\2026-11-18d_nap_khuon\Database\11_DanhSachKhuon.sql`: khuôn chưa có (Code / Model+Item+Số #) → INSERT (Code `Model-Item#Số`, ProductName `Khách | Asset`); khuôn đã có cùng Model+Item+Số # và có số liệu kế hoạch → UPDATE Cavity, StdCycleSec. `KiemTra.sql`, `LyDo.txt`.
- `Data\TongHop_Khuon_CavityCycle_KeHoach.xlsx`: bảng đối chiếu (cột O = Model/Item trong kế hoạch).
- Gói `2026-11-18c_danh_sach_khuon` (423 khuôn gồm sheet ẩn) đã hoãn bằng DA_CAI.txt – không dùng.

**Kiểm tra**: sqlglot parse; kiểm tra trùng mã, độ dài cột. CHƯA chạy SQL thật.

**Lần chạy 1 (10:46) LỖI** – Msg 1046 "Subqueries are not allowed in this context": `PRINT` có `(SELECT COUNT(*) …)` (T-SQL không cho truy vấn con trong PRINT) → lỗi biên dịch, cả batch không chạy, DB chưa đổi. Sửa `11_DanhSachKhuon.sql`: đếm vào biến `@n`, `@total` trước rồi PRINT. Gói chưa có DA_CAI → anh chạy lại CAP_NHAT.bat. **Quy tắc T-SQL**: không đặt truy vấn con trong PRINT/DECLARE…= (dùng SELECT @x = …).

**Quay lại**: `DELETE dbo.Mold WHERE ProductName LIKE N'%| Asset %' AND MoldId NOT IN (SELECT MoldId FROM dbo.MoldChange WHERE MoldId IS NOT NULL)` (sao lưu DB trước).

---

## 2026-11-18 (p) – ĐIỀU KIỆN ĐÚC theo khuôn + số máy (gói `2026-11-18e_dieu_kien_duc`, ĐÃ CÀI 10:33 THÀNH CÔNG – đã tự lưu A-02…A-05)

**Lý do**: anh Sơn yêu cầu thêm tính năng lưu trữ thông số thiết bị, điều kiện đúc theo khuôn và lịch sử thay đổi theo khuôn và số máy. Đã hỏi, anh chọn: **tự động lưu + kỹ sư duyệt chuẩn**; lưu theo **cặp khuôn + số máy**; thông số = **thông số cài đặt đọc từ máy** (Kind = Setpoint, ~90 thông số qua FOCAS).

**Thêm / thay đổi**
- MỚI `Database\12_MoldCondition.sql` (số 11 để dành cho gói nạp danh sách khuôn): bảng `MoldCondition` (Id, MoldId, MachineId, Ts, ValidFrom, Source MOUNT/CHANGE/MANUAL, ParamCount, ChangedCount, IsStd, StdBy, StdAt, Note, CreatedBy), `MoldConditionValue` (ConditionId, ParamName, Value; xóa theo phiên bản), thủ tục `usp_MoldConditionSnapshot @MachineId, @Force, @User, @Note`. Tự lưu khi: máy đang lắp khuôn, thông số cập nhật trong 5 phút, không đổi thông số trong 2 phút, đã ra ≥ 3 shot từ lúc lắp khuôn / lần đổi cuối, và bộ thông số khác phiên bản gần nhất của cặp khuôn + máy (nhiều lần đổi liền nhau gom thành 1 phiên bản). Quyền mes_app: EXECUTE thủ tục, UPDATE (IsStd, StdBy, StdAt, Note) – không sửa được giá trị đã lưu.
- MỚI `src\MesWeb\MoldCondition.cs`: API `GET /api/cond/molds|list|detail|compare|check|checkmachine|changes`, `POST /api/cond/snapshot|std|note` (Kỹ thuật trở lên; ghi Nhật ký thao tác); Timer 60 giây gọi thủ tục, ghi log `Điều kiện đúc: tự lưu …` vào `Web\Logs`. `Program.cs` đăng ký API + bật Timer; `MesWeb.csproj` thêm file.
- `wwwroot\app.js`: trang mới **THEO DÕI → Điều kiện đúc** (`pageCond`), nhãn tiếng Việt + nhóm cho các thông số FANUC (`PLABELS`):
  1. *Hiện tại so với chuẩn*: máy đang lắp khuôn, có chuẩn chưa, số thông số lệch chuẩn; chi tiết Hiện tại / Chuẩn / Lệch / Bản mới nhất; nút **Lưu bộ hiện tại…** (kèm tùy chọn đặt làm chuẩn).
  2. *Điều kiện đúc theo khuôn*: chọn khuôn (ô lọc) + máy → danh sách phiên bản; xem bộ thông số so với bản trước / chuẩn / hiện tại; **Đặt làm chuẩn / Bỏ chuẩn**, Ghi chú, Xuất CSV; **So sánh các máy** (mỗi máy bản chuẩn hoặc mới nhất).
  3. *Lịch sử thay đổi theo khuôn / máy*: ParamChange + khuôn đang lắp lúc đổi, lọc khuôn / máy / ngày / tên thông số, tổng theo máy + khuôn.
- `Database\install_database.bat`: thêm 12_MoldCondition.sql.

**Kiểm tra**: build Mono 0 lỗi (MesWeb.exe 107520 byte; bản gốc build lại = 88576 byte giống exe đang chạy); harness Mono gọi 10 API với QueryOverride, 12 câu SQL qua sqlglot (T-SQL) không lỗi cú pháp; Playwright + máy chủ giả: 3 tab trên desktop 1500px và điện thoại 390px không lỗi JS. **CHƯA**: chạy SQL thật / thủ tục trên SQL Server, tự lưu với máy thật. Nhãn tiếng Việt suy ra từ tên tag – cần đối chiếu.

**Quay lại**: chép `Backup\2026-11-18e_dieu_kien_duc_<giờ>\Web\*` về `Web\` (dừng MesWeb trước). Bảng mới để lại không ảnh hưởng; muốn xóa: `DROP PROCEDURE dbo.usp_MoldConditionSnapshot; DROP TABLE dbo.MoldConditionValue; DROP TABLE dbo.MoldCondition;`.

---

## 2026-11-18 (o) – Nạp danh sách khuôn từ Data\danh sách khuôn .xlsx (gói `2026-11-18c_danh_sach_khuon`, HOÃN – thay bằng gói d, mục q)

**Lý do**: anh Sơn yêu cầu cập nhật database với danh sách khuôn trong `C:\InjectionMES\Data`.

**Cách xử lý file** (anh chọn: gộp tất cả, bỏ trùng; giữ nguyên khuôn cũ): 16 sheet (AGU, SAMKWANG, SEOWON, SILICON, UIL + các bản (2)/(3), Sheet2) = 1125 dòng → bỏ trùng theo ASSET NO + SỐ #, tên lấy theo sheet mới nhất → **423 khuôn** (SEOWON 218, SAMKWANG 126, SILICON 37, AGU 23, UIL 19). Sheet `AGU.` bị đảo cột Asset/Số # → đã đổi lại. Chuẩn hóa tên Item cùng Model (`DECO FRONT CARDLE` → `DECO_FRONT CRADLE`, `KEY BRACKET POW` → `KEY BRACKET_POW`…). 6 khuôn khác Asset nhưng trùng Model/Item/Số # → Số # thêm `/Asset` (vd `SM-X236B-BRACKET_MAIN CAM#1/R2567617`). Khuôn không có Số # → Số # = Asset.

**Thêm mới**
- `CapNhat\2026-11-18c_danh_sach_khuon\Database\11_DanhSachKhuon.sql`: INSERT dbo.Mold chỉ khi chưa có Code và chưa có Model+Item+Số #; Code = `Model-Item#Số`; ProductName = `Khách | Asset xxx`; Cavity = 1; **StdCycleSec = 30 (tạm)**; vị trí "Trả ngày…" → Active = 0 (84 khuôn). Chạy lại được.
- `KiemTra.sql`: số khuôn theo khách. `Data\DanhSachKhuon_DaNap.csv`: danh sách đã nạp (kèm số shot, vị trí, sheet nguồn) để anh soát.

**Kiểm tra**: script Python kiểm tra không trùng Code / Model+Item+Số #, độ dài cột (Model/Item ≤50, Số # ≤10, Code ≤100). CHƯA chạy SQL thật.

**Lưu ý**: khuôn anh nhập tay trước (vd `X236-BRK CAM#1`) giữ nguyên → có thể trùng thực tế với khuôn mới; cần sửa chu kỳ chuẩn + cavity thật trong Danh mục → Khuôn để OEE đúng.

**Quay lại**: `DELETE dbo.Mold WHERE ProductName LIKE N'%| Asset %' AND MoldId NOT IN (SELECT MoldId FROM dbo.MoldChange WHERE MoldId IS NOT NULL)` (sao lưu DB trước).

---

## 2026-11-18 (n) – Tối ưu server đợt 2: gỡ phần mềm thừa, tắt dịch vụ/khởi động/tác vụ, Grafana chỉ nạp MSSQL (ĐÃ CHẠY 10:21 – không lỗi; FortiClient/FPSensor/Nmap/Npcap chưa gỡ được do không thấy trình gỡ)

**Lý do**: kết quả `KetQua\QuetHeThong_ketqua.txt` (09:29): RAM 6,9/11,7 GB; 13 plugin datasource Grafana không dùng chạy thành 13 tiến trình (~283 MB); `WinUsbDisplay` ngốn ~1600 s CPU dù máy không có màn hình USB; còn dịch vụ cập nhật nền, NVIDIA (máy chỉ có Intel UHD 610), FortiClient mở cổng 999, MSMQ mở 1801/2103/2105/2107, OneDriveSetup/Edge tự chạy. Instance SQL2019/BARTENDER không còn. Anh Sơn chọn **gỡ hết** FortiClient, đầu đọc vân tay, máy in EPSON L1800, Nmap/Npcap; giữ Claude (tự tắt app khi xong).

**Thêm mới**
- `Scripts\ToiUuServer2.ps1` + `CongCu\TOI_UU_SERVER.bat`:
  0) đo RAM + HTTP (MES :80/:8080, IIS bảo vệ :8090, Grafana) trước khi sửa; tạo điểm khôi phục.
  1) gỡ FortiClient (msiexec /qn), FPSensor (DpHost/iZHost), Nmap, Npcap; gỡ máy in + driver EPSON (bật Spooler tạm rồi trả lại Disabled); không gỡ được thì tắt dịch vụ.
  2) Disabled: Foxit/Google/Edge update, wuauserv (đang bị trả về Manual), NVIDIA container, Intel HDCP/HECI/CUI/DAL, SQL CEIP, WIA, CDP, push notification, bàn phím cảm ứng, SSDP/Function Discovery, PCA, chẩn đoán (DPS/WDI), MSMQ, Net.Tcp Port Sharing.
  3) bỏ khởi động: OneDriveSetup (mọi tài khoản dịch vụ), Edge AutoLaunch, flvga_tray, Windows Usb Display; chính sách Edge không chạy nền; tắt Cortana/Bing trong tìm kiếm.
  4) tắt tác vụ: OneDrive, Edge update, PlatformExperiencesHelper, Google updater/PEH, Lightshot updater, RSS feed, EPSON, npcapwatchdog.
  5) Grafana `custom.ini` thêm `[plugins] disable_plugins = …` (chỉ giữ MSSQL); kiểm tra health + sơ đồ xưởng + plugin MSSQL, lỗi thì trả lại custom.ini cũ.
  6) kiểm tra lại HTTP, 13 dịch vụ quan trọng, số máy đang gửi dữ liệu; web bảo vệ :8090 hỏng sau khi tắt MSMQ thì tự bật lại MSMQ.
- Giữ: SQLEXPRESS (Wise Eye + SecurityRegisterInOutVendor) + SQLBrowser, IIS, MISA/UniKey/EvnSigner/LocalServiceControl, UltraViewer, RDP, Defender, Claude, Audio/Themes.

**Thay đổi**: `Scripts\CaiSoDoXuong.ps1` ghi lại custom.ini có kèm mục `[plugins]` (chạy lại không làm mất tối ưu).

**Kiểm tra**: chưa chạy trên máy thật – xem `KetQua\ToiUu2_ketqua.txt`.

**Quay lại**: `KetQua\ToiUu2_KhoiPhuc.ps1` (Run as administrator: trả kiểu khởi động dịch vụ, tác vụ, mục Run, custom.ini) hoặc System Restore "Truoc ToiUu2 …". Phần mềm đã gỡ phải cài lại tay.

---

## 2026-11-18 (m) – Sơ đồ xưởng: QUAY LẠI giao diện ô màu cũ, BỎ khuôn + shot item, giữ bố cục máy (gói `2026-11-18b_so_do_bo_khuon`, CHỜ anh chạy CAP_NHAT.bat)

**Lý do**: sau khi cài gói `2026-11-18_so_do_khuon` (mục k, đã cài 09:27 thành công), anh Sơn muốn quay lại giao diện như cũ, bỏ khuôn và shot item, chỉ giữ layout các máy anh đã sửa.

**Thay đổi**
- `Grafana\dashboards\00-so-do-xuong.json` (version 3): chuyển nguyên file anh xuất (`Grafana\BanXuat\0. Sơ đồ xưởng-1794967721690.json`) sang định dạng v1 – các ô KHU A/B là ô stat màu như cũ, truy vấn SQL và tùy chọn hiển thị giống hệt file anh xuất (đã so từng ô). Bỏ bảng "Khuôn đang chạy & shot item" (id 16), bỏ cột Khuôn ở "Máy cần chú ý". 13 ô.
- `Database\10_FloorMold.sql` (ghi đè bản mục k): xóa view `vw_FloorCell`, trả `vw_FloorStatus` về đúng như `07_FloorMap.sql` (không còn JOIN vw_MachineOverview → nhẹ hơn).
- `Scripts\CaiSoDoXuong.ps1`, `Database\install_database.bat`: trả về như trước mục k (install_database vẫn thêm 07_FloorMap.sql, không có 10). Giữ bước Grafana mới trong `Scripts\CapNhat.ps1`.

**Kiểm tra**: JSON hợp lệ, so khớp SQL/tùy chọn từng ô với file xuất; sqlglot phân tích view. CHƯA chạy SQL thật – xem `KetQua\CapNhat_ketqua.txt`.

**Quay lại** (nếu muốn hiện lại khuôn/shot): chép `Backup\2026-11-18b_so_do_bo_khuon_<giờ>\Grafana\*` về `Grafana\`, chạy lại bản 10_FloorMold.sql của mục k (bản sao ở `E:\Claude\OUTPUTS\Lay du lieu may duc Roboshot\so_do_khuon_20261118\`).

---

## 2026-11-18 (l) – Công cụ quét hệ thống để tối ưu server (CHỜ anh chạy CongCu\QUET_HE_THONG.bat)

**Lý do**: anh Sơn yêu cầu quét các chương trình khởi động, ứng dụng và dịch vụ đang chạy để tắt bớt, máy chỉ làm server thu thập dữ liệu. Đợt tối ưu 17/11 (`E:\Claude\OUTPUTS\Roboshot_MES\ToiUu_Server`) làm trước khi cài MES và trước vụ mã độc 18/11 → cần quét lại trạng thái hiện tại. Từ nay công cụ đặt trong `C:\InjectionMES`.

**Thêm mới**
- `Scripts\QuetHeThong.ps1` (CHỈ ĐỌC): tiến trình theo RAM (kèm dịch vụ trong từng tiến trình), dịch vụ (hãng + chữ ký số), khởi động cùng Windows (Run/Startup, trạng thái bật/tắt trong Task Manager), tác vụ lập lịch ngoài `\Microsoft\`, ứng dụng Win32 + app Store, từng bản SQL Server (database, dung lượng, lần đọc/ghi gần nhất, chương trình đang kết nối, max server memory), IIS (site/app pool/log), cổng đang mở + kết nối ra ngoài, tính năng Windows, màn hình/thiết bị; mục 11 gom mọi file **không có chữ ký số** đang chạy hoặc tự khởi động.
- `CongCu\QUET_HE_THONG.bat`: tự xin quyền Administrator rồi chạy script trên.
- Kết quả: `KetQua\QuetHeThong_ketqua.txt` + CSV chi tiết trong `KetQua\QuetHeThong\` (mỗi lần quét ghi đè).

**Kiểm tra**: chưa chạy trên máy thật. **Quay lại**: không cần (không thay đổi hệ thống).

---

## 2026-11-18 (k) – Sơ đồ xưởng Grafana: bố cục mới + khuôn đang chạy + shot item (gói `2026-11-18_so_do_khuon`, CHỜ anh chạy CAP_NHAT.bat)

**Lý do**: anh Sơn sửa bố cục "0. Sơ đồ xưởng" trên Grafana và xuất file `Grafana\dashboards\0. Sơ đồ xưởng-1794967721690.json` (định dạng v2 của Grafana 13: A01–A07 / A08–A11 / A12–A18 / A21–A25, B01–B11 / B12–B14, bỏ A19–A20, bỏ ô chú thích). Yêu cầu: cập nhật dashboard theo file mới, thêm khuôn đang chạy và số shot item của từng máy.

**Thay đổi / thêm**
- MỚI `Database\10_FloorMold.sql`: `vw_FloorStatus` giữ cột cũ + `MoldCode, MoldModel, MoldItem, MoldNo, MoldStart, MoldText, ItemShots, ShiftShots` (LEFT JOIN `vw_MachineOverview`); `MoldText` = `Item #Số` (chưa khai Item → mã khuôn). View mới `vw_FloorCell`: 3 dòng/máy, `Cell = <mã màu>|<chữ>` (1 "A04 CHẠY" / 2 khuôn / 3 "966 shot"); mã màu 1/2/3/0, khác → 9.
- `Grafana\dashboards\00-so-do-xuong.json` (uid `mes-floor`, version 2): chuyển bố cục mới v2 → v1 (giữ vị trí/kích thước từng ô). 6 ô khu A/B đổi stat → **bảng 3 dòng không tiêu đề**, SQL PIVOT trên `vw_FloorCell` (vị trí chưa có máy hiện "A08 CHƯA CÀI"); ánh xạ regex `1\|(.*)` → màu + chữ `$1` để tô màu cả cột theo trạng thái. "Máy cần chú ý" thêm cột Khuôn. Ô mới id 16 "Khuôn đang chạy & shot item" (x5 y22 w19 h5): Máy, Trạng thái, Model, Item, Số #, Mã khuôn, Lắp lúc, Shot item, Shot ca.
- `Scripts\CapNhat.ps1`: thêm bước **2b Grafana** – gói có `Grafana\` thì sao lưu + chép vào `C:\InjectionMES\Grafana`, chuyển file .json không đúng mẫu `NN-ten.json` trong `Grafana\dashboards` ra `Grafana\BanXuat\` (file xuất tay v2 nằm trong thư mục provisioning có thể bị nạp trùng), khởi động lại Grafana, kiểm tra `/api/dashboards/uid/<uid>`.
- `Scripts\CaiSoDoXuong.ps1`: sau 07 chạy thêm 10_FloorMold.sql (chạy lại 07 sẽ không làm hỏng sơ đồ). `Database\install_database.bat`: thêm 07_FloorMap.sql và 10_FloorMold.sql.

**Kiểm tra**: sqlglot phân tích cú pháp T-SQL của view và 14 truy vấn panel; JSON hợp lệ. **CHƯA**: chạy SQL thật, hiển thị thật trên Grafana 13 (chiều cao 3 dòng trong ô cao 5, màu chữ trên nền cam) – xem `KetQua\CapNhat_ketqua.txt` và màn hình TV sau khi cài.

**Quay lại**: chép `Backup\2026-11-18_so_do_khuon_<giờ>\Grafana\*` vào `C:\InjectionMES\Grafana` rồi khởi động lại Grafana (view mới không ảnh hưởng dashboard cũ). File xuất của anh còn ở `Grafana\BanXuat\`.

---

## 2026-11-18 (j) – Kết quả MES_CONG_80 lần 1 (lỗi) + sửa script

**Kết quả** (`KetQua\Cong80_ketqua.txt` 09:05)
- Trang `/login` ở cổng 80 = site IIS **Default Web Site**, thư mục `C:\WebSecurityRegisterInOut`, tiêu đề "Security | Log in" (phần mềm đăng ký ra/vào của bảo vệ).
- Đã làm được: site này chuyển sang **cổng 8090** (`http://192.168.70.250:8090` trả lời 200 "Security | Log in"); mở tường lửa 8090 và 80 trong mạng nội bộ.
- **Lỗi**: MES chưa nhận cổng 80 – `MesWeb.exe.config` không đổi (vẫn `http://+:8080/;https://+:8443/`, MES vẫn chạy bình thường ở 8080/8443). Nguyên nhân: trong script biến `$r` (kết quả kiểm tra web) ghi đè biến `$R` (thư mục `C:\InjectionMES`) vì PowerShell không phân biệt chữ hoa/thường → đường dẫn file cấu hình sai. Cùng lý do: bản sao lưu `applicationHost.config` KHÔNG được tạo (IIS tự lưu lịch sử cấu hình ở `C:\inetpub\history`), dòng ghi lịch sử tự động không được ghi.

**Sửa**
- `Scripts\MesCong80.ps1`: biến thư mục gốc đổi thành `$Root`, kết quả web đổi thành `$resp`; dừng nếu không thấy file cấu hình. Chạy lại an toàn: site IIS đã ở 8090 nên chỉ còn bước cho MES nhận cổng 80.
- `Scripts\CaiHttps.ps1`: cùng lỗi ở bước 5 (chỉ làm thiếu dòng log + dòng lịch sử) → đổi `$r` thành `$resp`.
- Rà các script khác: `LamSach.ps1` cũng dính (chỉ làm thiếu dòng lịch sử cuối, các bước làm sạch không ảnh hưởng).

**Cách làm tiếp**: chạy lại `CongCu\MES_CONG_80.bat` → Y.

**Quay lại**: IIS về cổng 80: `C:\Windows\System32\inetsrv\appcmd.exe set site "Default Web Site" /bindings:http/*:80:` (sau khi bỏ cổng 80 khỏi UrlPrefix của MesWeb).

---

## 2026-11-18 (i) – Vào http://192.168.70.250 tự mở MES

**Lý do**: anh Sơn: gõ IP server (cổng 80) tự chuyển sang trang `/login` không phải của MES; muốn địa chỉ này mở thẳng MES. Cổng 80 đang do IIS giữ (dịch vụ W3SVC).

**Thêm mới**: `CongCu\MES_CONG_80.bat` + `Scripts\MesCong80.ps1` → `KetQua\Cong80_ketqua.txt`:
1. Liệt kê ai đang trả lời cổng 80 (trang chuyển tới đâu), các site/ứng dụng IIS, địa chỉ http.sys đang nghe – chỉ xem.
2. Gõ Y: sao lưu cấu hình IIS (`KetQua\applicationHost_<giờ>.config.bak`) → site IIS đang ở cổng 80 chuyển sang **cổng 8090** (trang /login cũ vẫn vào được: `http://192.168.70.250:8090`, mở tường lửa nội bộ) → `MesWeb.exe.config` thêm `http://+:80/` (bản cũ `.bak_<giờ>`), luật tường lửa `InjectionMES Web 80` (LocalSubnet) → khởi động lại MesWeb → kiểm tra :80, :8080, :8090.

**Sau khi chạy**: MES mở bằng `http://192.168.70.250` (vẫn dùng được `:8080` và `https://192.168.70.250:8443`).

**Quay lại**: chép `Web\MesWeb.exe.config.bak_<giờ>` thành `MesWeb.exe.config`, khởi động lại MesWeb; IIS: chép file `.config.bak` về `C:\Windows\System32\inetsrv\config\applicationHost.config`.

---

## 2026-11-18 (h) – Kết quả làm sạch bước 1 + script làm sạch bước 2

**Kết quả `CongCu\LAM_SACH.bat`** (08:44, `KetQua\LamSach_ketqua.txt`)
- Sao lưu DB: `C:\MES_SaoLuu\MES_20261118_084446.bak` (10.2 MB).
- Diệt tiến trình: sqhost.exe (2), smcard.exe (Tor), **rdpcIip.exe (2), msdtc.exe trong C:\Windows\dell** (đang chạy ngầm).
- Xóa dịch vụ giả `SmartCard`, `UPlugPlay`; xóa `C:\Windows\sqhost.exe`, `C:\Windows\dell` (mẫu nén ở `C:\CachLy\`).
- Tường lửa đã BẬT cả 3 hồ sơ; cổng 89, 5053 đã đóng; không còn kết nối Tor; dịch vụ MES chạy bình thường; Defender đang quét toàn bộ chạy nền.
- Còn sót (chưa ký, cùng đợt): `C:\Windows\rdpcIip.exe` (31/07), `C:\Windows\ssldata2_old.dll` (31/07), `C:\Windows\mshlpda32.dll`, `7z.exe`, `7z.dll` (25/03).
- Không phải mã độc: `SysWOW64\dp*.dll, zk*.dll, FPCom.dll, fpslib*.dll, match*.dll…` + `C:\Windows\dpdrv` (14/07) = thư viện máy chấm công vân tay ZKTeco; `C:\Windows\SQL9_KB960089_ENU` = bản vá SQL 2005.
- Tài khoản: chỉ có `Administrator` (đổi mật khẩu 17/11 13:07); không thấy tài khoản `Huong-NguyenThi` dù còn hồ sơ người dùng → cần anh Sơn xác nhận.

**Thêm mới**: `CongCu\LAM_SACH_2.bat` + `Scripts\LamSach2.ps1` → `KetQua\LamSach2_ketqua.txt`: tìm chương trình đang nạp + registry trỏ tới 5 file còn sót (chỉ báo, không xóa registry), nén mẫu vào `C:\CachLy\`, xóa file (bị khóa thì xóa khi khởi động lại), liệt kê `PCHEALTH`, `SHELLNEW`, `dpdrv`, trạng thái tường lửa/Defender/tái nhiễm.

**Lưu ý**: có phiên làm việc khác cùng ghi file này (mục g) – mỗi lần ghi phải đọc bản mới nhất trước.

---

## 2026-11-18 (g) – Công cụ kiểm tra cổng HTTPS 8443

**Lý do**: anh Sơn báo cổng HTTPS 8443 chưa mở. Claude đọc kết quả có sẵn: phía server đều đúng (MesWeb nghe `http://+:8080/;https://+:8443/`, http.sys nghe 8443, chứng chỉ gắn `0.0.0.0:8443`, luật tường lửa "InjectionMES Web 8443" LocalSubnet, `https://localhost:8443/` → 200) nhưng mới chỉ thử bằng localhost, chưa thử qua IP thật.

**Thêm mới** (chỉ đọc, không thay đổi gì): `CongCu\KIEM_TRA_HTTPS.bat` + `Scripts\KiemTraHttps.ps1` → `KetQua\KiemTraHttps_ketqua.txt`: dịch vụ + UrlPrefix + log MesWeb; http.sys (URL đăng ký, iplisten, sslcert, chứng chỉ còn/hết hạn/SAN có đủ IP); cổng LISTEN; tường lửa (profile, luật MES, luật chặn, FortiClient); thử TCP + bắt tay TLS + GET qua **từng IP** của server; log HTTPERR của http.sys và các máy đã kết nối tới 8443; kết luận tự động.

**Cách chạy**: chuột phải `CongCu\KIEM_TRA_HTTPS.bat` → Run as administrator. Quay lại: xóa 2 file trên.

**Kết quả 08:47**: phía server ĐÚNG – MesWeb đăng ký `HTTPS://+:8443/`, chứng chỉ CN=EHS-PC-001 (SAN có 192.168.10.10 + 192.168.70.250, có khóa riêng, hết hạn 26/01/2029), TCP + bắt tay TLS 1.2 qua cả 3 địa chỉ thành công; HTTP 8080 qua 2 IP → 200; tường lửa có luật 8443. HTTPERR trống, không có kết nối 8443 nào từ máy khác.

**Sửa công cụ (08:50)**: bước GET báo "unexpected error occurred on a send" là lỗi của chính công cụ (scriptblock `ServerCertificateValidationCallback` chạy ở luồng không có runspace), không phải lỗi server – `CaiHttps.ps1` GET không dùng callback vẫn được 200. Đã bỏ callback trong `Scripts\KiemTraHttps.ps1`.

---

## 2026-11-18 (f) – Script làm sạch server sau xâm nhập

**Lý do**: anh Sơn yêu cầu làm sạch máy (Claude đã khuyến nghị cài lại Windows là an toàn nhất; anh chọn làm sạch tại chỗ).

**Thêm mới**: `CongCu\LAM_SACH.bat` + `Scripts\LamSach.ps1` (gõ Y mới chạy) → `KetQua\LamSach_ketqua.txt`:
1. Sao lưu database MES (COPY_ONLY, CHECKSUM) → `C:\MES_SaoLuu\MES_<giờ>.bak`.
2. Tắt tự chạy + diệt tiến trình mã độc (sqhost, smcard, miWalk, rdpcIip, windrlver, svhost, mọi chương trình trong `C:\Windows\dell`).
3. Xóa dịch vụ giả `UPlugPlay`, `SmartCard` và mọi dịch vụ trỏ vào file mã độc (không đụng dịch vụ thật PlugPlay, SCardSvr).
4. Xóa tự khởi động liên quan: Run/RunOnce (máy + từng người dùng), tác vụ hẹn giờ, WMI, cửa hậu màn hình đăng nhập (IFEO sethc/utilman/osk…).
5. Nén mẫu mã độc + danh sách SHA256 vào `C:\CachLy\` cho IT, rồi xóa `C:\Windows\sqhost.exe` và thư mục `C:\Windows\dell`.
6. Báo cáo (không xóa): file chương trình chưa ký tạo từ 01/03/2026 trong thư mục hệ thống, thư mục mới trong C:\Windows, tài khoản Windows / nhóm Administrators / Remote Desktop Users, kết nối Tor còn sót.
7. Tường lửa: chặn cổng 89 và các địa chỉ Tor đã thấy; HỎI trước khi bật hồ sơ Private/Public (thêm luật nội bộ cho SQL chấm công 1433/1434, Paradise HRM 6900/7900; MES 8080/8443/3000, RDP, chia sẻ file đã có luật).
8. Defender: cập nhật mẫu, quét nhanh, chạy nền quét toàn bộ.
9. Kiểm tra lại cổng 89/5053, thư mục mã độc, dịch vụ MES.

**Lưu ý**: làm sạch tay không bảo đảm hết cửa hậu → sau đó khởi động lại, chạy lại `KIEM_TRA_NGHI_VAN.bat`, đổi mọi mật khẩu từ máy khác, báo IT; nên cài lại Windows khi có thể.

**Quay lại**: không áp dụng (xóa mã độc). Tắt tường lửa khẩn cấp: `Set-NetFirewallProfile -Profile Private,Public -Enabled False`.

---

## 2026-11-18 (e) – ⚠ XÁC NHẬN SERVER BỊ XÂM NHẬP (kết quả KetQua\NghiVan_ketqua.txt 08:36)

**Bằng chứng**
- `SmartCard` = `C:\Windows\dell\smcard.exe --nt-service -f c:\windows\dell\torrc` → chương trình **Tor** đổi tên (thư mục có `torrc`, `cached-microdesc-consensus`, `tor-gencert.exe`), đang kết nối ra 164.132.64.24:9200, 91.214.191.60:443, 192.42.116.57:443 – cửa hậu cho người ngoài truy cập ngược vào máy.
- `UPlugPlay` = `C:\Windows\sqhost.exe Dcomsvc` (+ tiến trình `-watchdog`), không chữ ký số, giả "Microsoft Corporation", nghe TCP 89 + ~23 cổng UDP.
- `C:\Windows\dell`: `netwalker`, `walker.ini`, `walker_updater.cmd`, `miWalk.exe`, `miWalk32.exe` (trùng tên mã độc tống tiền NetWalker), `rdpcIip.exe` (giả rdpclip.exe), `msdtc.exe`, `svhost.exe`, `windrlver.exe`, `install.cmd`, `*.7z`, `Desktop.dat`, `Npgsql*.dll`, `Mono.Security*.dll`, bản đồ mạng đã quét `net192.168.70.250.map`, `net192.168.70.27.map`, `net192.168.10.10.map` (mạng máy đúc), `net192.168.1.83.map`.
- File từ 25/03/2026 (7-Zip), 24/07 (sqhost.exe), 15/09 (smcard.exe), 30/10. Defender + FortiClient bật nhưng không phát hiện; Defender chưa từng quét toàn bộ.
- Bình thường: DNS FortiGuard 96.45.45.45/46, hosts sạch, không proxy; `LocalServiceControl.exe` ký Hikvision (phần mềm camera).

**Đánh giá**: máy bị chiếm quyền cao nhất ít nhất từ 03/2026, có cửa hậu Tor, đã quét mạng văn phòng + mạng máy đúc → nguy cơ mã hóa tống tiền và lây lan.

---

## 2026-11-18 (d) – Kết quả kiểm tra cổng + công cụ kiểm tra chương trình nghi vấn

**Lý do**
Kết quả `KetQua\Port_ketqua.txt` (18/11 08:32) cho thấy server mở nhiều cổng không thuộc MES, có 2 chương trình rất đáng ngờ, tường lửa Windows bị tắt ở mạng Private/Public.

**Phát hiện chính**
- Nghi phần mềm độc hại: dịch vụ `UPlugPlay` chạy `C:\Windows\sqhost.exe` nghe cổng **89** mọi card mạng; dịch vụ `SmartCard` chạy `C:\Windows\dell\smcard.exe` (127.0.0.1:5053). Tên giả dịch vụ Windows (thật là PlugPlay, SCardSvr); Windows/Dell không đặt file ở các chỗ này.
- Tường lửa: chỉ bật hồ sơ Domain; **Private (Wi-Fi văn phòng) và Public (mạng máy đúc) đang TẮT** → mọi cổng đều vào được từ 2 mạng.
- Không thuộc MES: IIS (80/443), SQL Server 2005 chấm công (1433 + SQL Browser 1434, mọi card mạng), Remote Desktop 3389, MSMQ (1801, 2103, 2105, 2107), Paradise HRM (luật 6900/7900), FortiClient (999), luật `SMEUDP22019`, chương trình cá nhân (BlueStacks, Zalo, MobaXterm X server, iVMS-4200, BarTender).
- Không có: chuyển hướng cổng portproxy, NAT, định tuyến.
- Cổng MES: 8080, 8443, 3000 (đã có luật LocalSubnet), SQL MES 14330 (chỉ dùng nội bộ).

**Thêm mới** (CHỈ ĐỌC): `CongCu\KIEM_TRA_NGHI_VAN.bat` + `Scripts\KiemTra_NghiVan.ps1` → `KetQua\NghiVan_ketqua.txt`: cấu hình dịch vụ, chữ ký số, SHA256, ngày tạo file nghi vấn, tiến trình cha + kết nối ra ngoài, mục tự khởi động, DNS/hosts/proxy, trạng thái diệt virus.

**Chưa thay đổi gì trên server.** Đóng cổng / bật tường lửa / gỡ chương trình chờ anh Sơn quyết định.

---

## 2026-11-18 (c) – Công cụ kiểm tra cổng mạng đang mở

**Lý do**
Anh Sơn thấy server có điều hướng cổng không phục vụ MES, cần biết server đang mở những cổng nào.

**Thêm mới** (CHỈ ĐỌC, không thay đổi cấu hình): `CongCu\KIEM_TRA_PORT.bat` + `Scripts\KiemTra_Port.ps1` → `KetQua\Port_ketqua.txt`: card mạng/IP, cổng TCP/UDP đang nghe kèm chương trình + dịch vụ, chuyển hướng cổng (`netsh portproxy`), NAT / định tuyến / chia sẻ Internet, địa chỉ web đăng ký với Windows (http.sys), luật tường lửa cho phép vào, các kết nối đang mở từ máy khác.

---

## 2026-11-18 (b) – IP server cố định 192.168.70.250

**Lý do**
Anh Sơn đã đặt IP cố định cho server trong mạng văn phòng: **192.168.70.250** (trước đây 192.168.70.27, cấp động). Sửa mọi chỗ ghi địa chỉ server.

**Nội dung thay đổi**
- `src\MesWeb\wwwroot\app.js` (và bản trong gói `CapNhat\2026-11-18_app_dien_thoai`): trang *Cài app lên điện thoại* hiện địa chỉ chuẩn `http://192.168.70.250:8080` / `https://192.168.70.250:8443`, nhắc cài app từ địa chỉ chuẩn (app ghi nhớ địa chỉ lúc cài).
- `Scripts\CaiHttps.ps1`: cảnh báo nếu server chưa có IP 192.168.70.250 (chứng chỉ HTTPS phải ghi đúng IP).
- `Scripts\CaiSoDoXuong.ps1`: địa chỉ TV văn phòng `http://192.168.70.250:3000/d/mes-floor?orgId=1&kiosk`.
- `Scripts\install_service.bat`, `README.md`: địa chỉ truy cập `http://192.168.70.250:8080`; IP tĩnh server: văn phòng 192.168.70.250, mạng máy đúc 192.168.10.10.
- Không phải sửa: kết nối SQL (`.\SQLEXPRESS01`), Grafana (`localhost`), tường lửa (theo mạng nội bộ), IP các máy đúc (192.168.10.x).

**Việc cần làm tay**: TV sơ đồ xưởng và các trình duyệt đã lưu địa chỉ cũ 192.168.70.27 → đổi sang 192.168.70.250.

**Cách cập nhật**: nằm trong gói `2026-11-18_app_dien_thoai` (chưa cài) → chạy `C:\InjectionMES\CAP_NHAT.bat`, rồi `CongCu\CAI_HTTPS.bat` (sau khi IP mới đã có hiệu lực).

---

## 2026-11-18 – Cài app MES lên điện thoại Android / iPhone để nhập liệu

**Lý do**
Anh Sơn yêu cầu cài được app lên Android và iOS để nhập liệu cho MES. Đã chọn: **web-app cài từ trình duyệt** (không qua CH Play / App Store, server cập nhật thì app tự mới); màn hình cần: Tổng quan xưởng, Nhập lý do dừng, Thay / tháo khuôn, Nhập sản phẩm lỗi.

**Nội dung thay đổi / thêm**
- Giao diện điện thoại (màn hình rộng ≤ 760 px): thanh tiêu đề tối + nút ☰ mở menu trượt; **thanh 5 nút dưới cùng**: Tổng quan · Lý do dừng · Thay khuôn · SP lỗi · Menu (chỉ hiện trang tài khoản được phép); ô nhập/nút to (chữ 16 px, iPhone không tự phóng to); bảng hiển thị thành **thẻ** từng dòng; trang Lý do dừng **bấm vào thẻ để đánh dấu**; hộp thoại, Tra cứu thông số xếp dọc. Giao diện máy tính giữ nguyên.
- Trang mới **"Cài app lên điện thoại"** (menu ĐIỆN THOẠI, mọi vai trò): hướng dẫn iPhone (Safari → Chia sẻ → Thêm vào MH chính), Android (Chrome → ⋮ → Cài đặt ứng dụng; có nút "Cài app ngay" khi Chrome cho phép), tải chứng chỉ HTTPS.
- Web-app: `manifest.webmanifest` (tên MES, biểu tượng, toàn màn hình), `sw.js` (khi dùng HTTPS: lưu giao diện để mở nhanh, API luôn hỏi server), biểu tượng `icon-192/512.png`, `icon-maskable-512.png`, `apple-touch-icon.png`; `index.html` thêm thẻ meta cho iOS/Android.
- `src\MesWeb\WebServer.cs`: phục vụ `.webmanifest`, `.cer`; `UrlPrefix` nhận nhiều địa chỉ cách nhau `;`; cookie đăng nhập giữ 30 ngày (đóng/mở app không phải đăng nhập lại; phiên vẫn hết hạn sau 12 giờ không dùng).
- MỚI `CongCu\CAI_HTTPS.bat` + `Scripts\CaiHttps.ps1`: tạo chứng chỉ gốc *InjectionMES Local CA* (10 năm) + chứng chỉ server (800 ngày, ghi tên máy + các IP), gắn cổng **8443**, mở tường lửa nội bộ, sửa `MesWeb.exe.config` (`http://+:8080/;https://+:8443/`, có bản .bak), xuất `Web\wwwroot\ca.cer` cho điện thoại tải; kết quả `KetQua\Https_ketqua.txt`. Chạy lại khi đổi IP server hoặc trước khi chứng chỉ server hết hạn.

**Vì sao cần HTTPS**: iPhone cài được ngay qua HTTP (chạy toàn màn hình). Android qua HTTP chỉ tạo lối tắt mở trong Chrome; muốn chạy như app thật phải dùng địa chỉ HTTPS và cài chứng chỉ gốc 1 lần trên mỗi điện thoại.

**Kiểm tra**: build Mono 0 lỗi; giao diện chạy thử với trình duyệt giả lập iPhone 13 (Tổng quan, Lý do dừng, Thay khuôn, SP lỗi, Cài app, menu) và máy tính (không đổi). Chưa: trên điện thoại thật, script HTTPS trên Windows.

**Cách cập nhật**: (1) `C:\InjectionMES\CAP_NHAT.bat` (gói `2026-11-18_app_dien_thoai`); (2) nếu dùng Android: `C:\InjectionMES\CongCu\CAI_HTTPS.bat`.

**Quay lại bản cũ**: dừng MesWeb, chép `Backup\2026-11-18_app_dien_thoai_<giờ>\Web\*` vào `Web\`; nếu đã bật HTTPS: trả `Web\MesWeb.exe.config` từ file `.bak_…`, chạy lại MesWeb.

---

## 2026-11-17 (e) – Dọn dẹp thư mục C:\InjectionMES

**Lý do**
Anh Sơn yêu cầu làm sạch thư mục C:\InjectionMES (nhiều file kết quả, công cụ chạy 1 lần, bản sao lưu, nhật ký cài đặt 46 MB nằm ở thư mục gốc; `bin\Release` còn bản 13/11 – chạy `install_service.bat` sẽ cài lại bản cũ).

**Bố cục mới**
- Thư mục gốc chỉ còn: `CAP_NHAT.bat`, `DON_DEP.bat`, `LICH_SU_CAP_NHAT.md`, `MatKhau.txt`, `README.md`, `InjectionMES.sln` + các thư mục.
- `KetQua\` (MỚI): mọi file kết quả của script (`CapNhat_ketqua.txt`, `Grafana_ketqua.txt`, `SaoLuu_ketqua.txt`, `SoDoXuong_ketqua.txt`, `SuaSQL_ketqua.txt`, `KiemTra_MoiTruong.txt`, `KiemTra_Server_DB.txt`, `DonDep_ketqua.txt`).
- `CongCu\` (MỚI): các .bat cài đặt/kiểm tra 1 lần `CAI_GRAFANA`, `CAI_SAO_LUU`, `CAI_SO_DO_XUONG`, `KIEM_TRA_MOI_TRUONG`, `KIEM_TRA_SERVER_DB` (đường dẫn đã sửa trỏ `..\Scripts\`).
- `Backup\`: giữ 2 lần cập nhật gần nhất. `CapNhat\<gói đã cài>\`: giữ LyDo.txt, DA_CAI.txt, *.sql; bỏ file chương trình (bản đang chạy ở Web\, Collector\; bản cũ ở Backup\).
- `bin\Release\` = bản đang chạy.

**Nội dung thay đổi / thêm**
- MỚI `DON_DEP.bat` + `Scripts\DonDep.ps1`: liệt kê những gì sẽ xóa / chuyển (kèm dung lượng), **gõ Y mới thực hiện**; xóa `Grafana_msi.log`, `Web\MesWeb_old.exe`, file chương trình trong gói đã cài, bản sao lưu cũ (giữ 2), các .bat công cụ ở thư mục gốc; chuyển file kết quả vào `KetQua\`; cập nhật `bin\Release`; ghi `KetQua\DonDep_ketqua.txt`.
- `Scripts\CapNhat.ps1`: kết quả ghi `KetQua\CapNhat_ketqua.txt`; sau khi thay chương trình tự cập nhật `bin\Release`. `CAP_NHAT.bat`: sửa đường dẫn kết quả.
- `Scripts\CaiGrafana.ps1`, `CaiSaoLuu.ps1`, `CaiSoDoXuong.ps1`, `KiemTra_MoiTruong.ps1`, `KiemTra_Server_DB.ps1`, `SuaSQL2025.ps1`: ghi kết quả vào `KetQua\`.
- Không đụng tới: MatKhau.txt, Database\, src\, Grafana\, dịch vụ đang chạy, Logs, database.

**Cách thực hiện**: chuột phải `C:\InjectionMES\DON_DEP.bat` → Run as administrator → xem danh sách → gõ `Y` → Enter.

**Quay lại**: file đã xóa không khôi phục được (đều là bản thừa: nhật ký cài, bản sao lưu cũ, bản chương trình đã có ở chỗ khác). Đường dẫn script cũ: các .bat công cụ nay ở `CongCu\`.

---

## 2026-11-17 (d) – Giá trị hiện tại kiểu màn hình FANUC ROBOSHOT

**Lý do**
Anh Sơn yêu cầu: bảng *Giá trị hiện tại* của trang Tra cứu thông số, với máy Fanuc, hiển thị giống màn hình data trên máy (theo ảnh màn hình PHUN/LẤY NHỰA, NHIỆT ĐỘ, KHUÔN/PIN ĐẨY của máy S-2000i 300B).

**Nội dung thay đổi / thêm**
- Tra cứu thông số → tab *Giá trị hiện tại*: máy có bộ thông số ROBOSHOT tự hiện màn hình kiểu FANUC: đầu màn hình (model máy, khuôn Model / Item #Số, ngày giờ), các trang **PHUN – LẤY NHỰA** (Phun: số bước, gia tốc, áp phun MAX, tốc độ phun theo bước, điểm đổi phun, kiểu chuyển đổi + vị trí V-P; Ép: áp + thời gian từng bước, trước đùn; TG phun MAX, T.độ ép MAX; Đùn tay, áp hồi, tốc độ quay; Đùn: áp hồi, tốc độ quay, vị trí chuyển đổi theo bước, lượng đùn, xả áp, tốc độ xả áp, làm lạnh), **NHIỆT ĐỘ** (VP, N1, N2, N3, KD cài đặt), **KHUÔN – PIN ĐẨY** (Đóng: vị trí, bảo vệ, chạm K, thời gian bảo vệ, TG mở, lực kẹp; Mở: vị trí mở hết, 3/2/1; Pin đẩy: độ trễ, thời gian đợi lùi/tiến), **TẤT CẢ THÔNG SỐ** (bảng cũ); cột **HIỆN TẠI** (trạng thái, bộ đếm shot, TG chu kỳ, chu kỳ chuẩn, Shot ca, Shot item, OEE) và **bảng 30 shot gần nhất** (số shot, thời điểm, chu kỳ).
- Ô có viền cam = thông số vừa đổi trong 24 giờ (rê chuột xem giá trị cũ → mới, thời điểm); ô xám "—" = máy không cung cấp qua FOCAS (nhiệt độ thực, tốc độ đóng/mở khuôn, vị trí/tốc độ pin đẩy, giá trị đo từng shot như áp đỉnh, đệm…). Rê chuột trên ô để xem tên tag. Tự làm mới 15 giây.
- File: `src\MesWeb\wwwroot\app.js` (`isFanucSet`, `fanucScreen`, `pageLookup`), `app.css`; `src\MesWeb\Api.cs` (API `GET /api/shots/recent`); `Web\MesWeb.exe` build lại.
- `Scripts\CapNhat.ps1`: đặt mã UTF-8 cho kết quả sqlcmd (dòng thông báo có dấu trong `CapNhat_ketqua.txt` trước đây bị lỗi chữ "?").

**Cần đối chiếu trên máy**: một số ô gán theo suy luận từ ảnh: Vị trí chuyển đổi đùn (RecPos / RecSwitchPos), Lực/moment kẹp (ClampForce), thời gian đợi pin đẩy (EjectFwdTime / EjectRetWait), mã Gia tốc / Kiểu chuyển đổi / Bật-tắt đùn (hiện mã số). Áp suất trên máy 250B cần kiểm tra hệ số.

**Kiểm tra**: build Mono 0 lỗi; giao diện chạy thử bằng trình duyệt với giá trị lấy từ ảnh màn hình máy. Chưa: với dữ liệu thật.

**Cách cập nhật**: chạy `C:\InjectionMES\CAP_NHAT.bat` (gói `2026-11-17d_man_hinh_fanuc`, không đổi database).

**Quay lại bản cũ**: dừng MesWeb, chép `C:\InjectionMES\Backup\2026-11-17d_man_hinh_fanuc_<giờ>\Web\*` vào `Web\`, chạy lại MesWeb.

---

## 2026-11-17 (c) – Tháo khuôn · chống lắp trùng khuôn · lọc lịch sử thay khuôn · kiểm tra logic nhập liệu

**Lý do**
Anh Sơn yêu cầu: (1) chức năng tháo khuôn khi không lắp khuôn mới; (2) khi thay khuôn kiểm tra khuôn có đang lắp ở máy khác không, không cho lắp trùng / sai logic, và kiểm tra logic dạng này ở các mục khác; (3) tìm lịch sử thay khuôn theo máy.

**Trang Thay khuôn**
- Thao tác: **Lắp khuôn (thay khuôn)** hoặc **Tháo khuôn (không lắp khuôn mới)**. Hiện khuôn máy đang lắp; danh sách khuôn ghi rõ `[đang lắp A-xx]`.
- Lịch sử: lọc theo **máy**, khuôn (mã / model / item / sản phẩm), từ ngày – đến ngày; có cột Thao tác, Từ lúc, **Đến lúc**, Số giờ; tối đa 5.000 dòng; xuất CSV.
- Khi LẮP bị từ chối nếu: khuôn đang lắp (hoặc đã lắp trùng thời gian) trên máy khác → phải ghi Tháo khuôn ở máy kia trước; khuôn đã đang lắp trên chính máy đó; khuôn ngừng sử dụng; thời điểm ở tương lai; máy đã có 1 lần lắp/tháo đúng thời điểm đó; lần ghi kế tiếp cũng là chính khuôn này.
- Khi THÁO bị từ chối nếu: lúc đó máy không lắp khuôn nào; lần ghi kế tiếp cũng là tháo.
- Khi XÓA 1 dòng bị từ chối nếu xóa xong khuôn lắp trước đó sẽ bị tính là vẫn lắp tiếp, trùng với máy khác.
- Shot item đếm lại cả khi tháo khuôn rồi lắp lại.

**Kiểm tra logic các mục khác**
- Danh mục Máy: IP đúng dạng; máy Focas/ModbusIO bật thu thập phải có IP; 2 máy đang bật thu thập không được cùng IP.
- Danh mục Khuôn: không cho đặt "ngừng sử dụng" khi khuôn đang lắp trên máy.
- Danh mục Ca: giờ bắt đầu ≠ kết thúc; các ca đang dùng không chồng giờ nhau (tính cả ca qua đêm); đổi giờ ca không được để giờ nghỉ nằm ngoài ca.
- Danh mục Giờ nghỉ: ca phải tồn tại; giờ nghỉ nằm trong giờ ca; không chồng với giờ nghỉ khác của cùng ca.
- Sản phẩm lỗi: ca chưa bắt đầu thì chưa nhập được; tổng lỗi (cộng các lần đã nhập) không vượt số sản phẩm máy làm ra trong ca (shot × cavity).
- Nhập nhiều dòng từ file cũng áp dụng các kiểm tra trên (dòng sai → LỖI).
- Người dùng: đã có sẵn (không tự hạ quyền / tự khóa chính mình).

**Nội dung thay đổi / thêm**
- `Database\09_MoldMount.sql` (MỚI): `MoldChange.MoldId` cho phép NULL (= tháo khuôn; tạm bỏ rồi tạo lại khóa ngoại + index); index `IX_MoldChange_Mold`; view `vw_MoldInterval`; `vw_MachineOverview` (tháo khuôn → Shot item đếm lại); in ra các khuôn đang bị lắp trùng trong dữ liệu cũ. `install_database.bat` thêm 09 (và sửa lại xuống dòng CRLF).
- `src\MesWeb\Api.cs`: `MoldChanges` (lọc), `/api/molds/mounted`, `CheckMoldChange`, `CheckMoldFree`, `DeleteMoldChange`, `CheckReject`, `Validate` (Máy/Khuôn/Ca/Giờ nghỉ).
- `src\MesWeb\wwwroot\app.js`, `app.css`: trang Thay khuôn mới.
- `src\InjectionCollector\Core\Db.cs` + `Collector\InjectionCollector.exe`: chu kỳ chuẩn = trống khi máy đã tháo khuôn (trước đây lấy nhầm khuôn cũ để xét trạng thái Chạy/Dừng). Dịch vụ thu thập dừng vài giây khi cập nhật.

**Kiểm tra**
Đã: build Mono 0 lỗi (Web + Collector x86); giao diện Thay khuôn chạy thử với dữ liệu giả. Chưa: các câu SQL kiểm tra trên SQL Server thật – xem `CapNhat_ketqua.txt`.

**Cách cập nhật**: chạy `C:\InjectionMES\CAP_NHAT.bat` (gói `2026-11-17c_thao_khuon`).

**Quay lại bản cũ**: dừng MesWeb và InjectionCollector, chép `C:\InjectionMES\Backup\2026-11-17c_thao_khuon_<giờ>\Web\*` vào `Web\`, `...\Collector\*` vào `Collector\`, chạy lại 2 dịch vụ. Cột MoldId cho phép trống không ảnh hưởng bản cũ (trừ dòng "tháo khuôn" bản cũ sẽ không hiển thị).

---

## 2026-11-17 (b) – Danh mục: Sao chép, Nhập nhiều dòng (Excel / CSV / dán), File mẫu, Xuất Excel

**Lý do**
Anh Sơn yêu cầu tạo mới các danh mục bằng cách copy hạng mục đã có hoặc tải từ file lên – có đủ 3 cách (file Excel, CSV, copy-dán từ Excel), tải file mẫu từ web về điền rồi tải lên. Khi thêm mới: dòng trùng thì bỏ qua (không sửa, không thêm); sửa là chức năng riêng.

**Nội dung thay đổi / thêm** (trang *Danh mục*, mọi bảng: Máy, Khuôn, Ca, Giờ nghỉ, Lý do dừng)
- Mỗi dòng có nút **Sửa** · **Sao chép** · **Xóa** (bấm vào dòng vẫn mở Sửa).
- **Sao chép**: mở form thêm mới đã điền sẵn giá trị dòng cũ; tự xóa trống ô mã (Khuôn: Số # và Mã khuôn; Máy: Mã máy, IP và tắt "Bật thu thập"; Lý do dừng: Mã; Ca: Tên ca).
- **Nhập nhiều dòng (Excel/CSV/dán)**: chọn file .xlsx hoặc .csv, hoặc dán vùng ô copy từ Excel → xem trước → Thêm. Nhận cột theo tiêu đề của file mẫu (bỏ dấu *), báo cột không nhận ra; dán không có tiêu đề thì đọc theo thứ tự cột file mẫu. Ô Đúng/Sai: 1/0, x, có. Giờ trong Excel tự đổi thành HH:mm. Tối đa 2.000 dòng/lần.
- **Chỉ thêm mới**: trùng mã với dòng đã có hoặc trùng dòng trước trong cùng file → *Bỏ qua (trùng)*; dòng sai dữ liệu → *LỖI* kèm lý do; các dòng khác vẫn được thêm. Mã trùng theo: Máy = Mã máy; Khuôn = Mã khuôn và bộ Model + Item + Số #; Ca = Tên ca; Giờ nghỉ = Mã ca + Giờ bắt đầu; Lý do dừng = Mã. Ghi Nhật ký thao tác "Nhập danh mục từ file".
- **Tải file mẫu** (.xlsx, dòng tiêu đề, cột * bắt buộc) và **Xuất ra Excel** (toàn bộ danh mục, cùng định dạng – sửa/thêm dòng rồi tải lên lại được, dòng đã có tự bỏ qua).
- File: `src\MesWeb\Api.cs` (API `POST /api/catalog/{bảng}/import`, `CatalogImport`, danh sách cột khóa `Unique` từng bảng), `src\MesWeb\wwwroot\app.js` (đọc/ghi .xlsx không cần thư viện, đọc CSV/dán, hộp nhập, nút dòng), `app.css`; `Web\MesWeb.exe` build lại.

**Kiểm tra**
Đã: build Mono 0 lỗi; thử logic nhập (tự tạo mã khuôn, bỏ "#", trùng → bỏ qua, thiếu cột/sai số/sai giờ → lỗi riêng dòng); trình duyệt: tải file mẫu và xuất Excel mở được bằng thư viện Excel, đọc file .xlsx tạo bằng Excel-lib, dán dữ liệu có dấu ngoặc kép, sao chép dòng. Chưa: trên server thật với SQL Server.

**Cách cập nhật**: chạy `C:\InjectionMES\CAP_NHAT.bat` (gói `2026-11-17b_danhmuc_nhap`, không đổi database).

**Quay lại bản cũ**: dừng MesWeb, chép `C:\InjectionMES\Backup\2026-11-17b_danhmuc_nhap_<giờ>\Web\*` vào `C:\InjectionMES\Web\`, chạy lại MesWeb.

---

## 2026-11-17 – Khuôn quản lý theo Model / Item / Số # + "Shot item" trên Tổng quan xưởng

**Lý do**
Anh Sơn yêu cầu: cạnh *Shot ca* thêm số shot tính từ khi thay khuôn sang item khác. Khuôn quản lý theo Model, Item, số # khuôn; khuôn cùng Model + Item làm cùng mặt hàng, số # phân biệt các khuôn của cùng item.

**Quy tắc đếm Shot item**
- Thay sang khuôn có Model/Item KHÁC → đếm lại từ 0 (tính từ thời điểm thay khuôn ghi ở trang *Thay khuôn*).
- Thay sang khuôn khác số # nhưng cùng Model + Item → KHÔNG đếm lại.
- Khuôn cũ chưa khai Model/Item: mỗi khuôn coi là 1 item riêng.

**Nội dung thay đổi / thêm**
- `Database\08_MoldItem.sql` (MỚI): bảng `Mold` thêm `Model`, `Item`, `MoldNo` (số #), cột tính `ItemKey`; `Code` dài tối đa 100; index `IX_Shot_Machine_Ts`; view `vw_MachineOverview` thêm `MoldModel, MoldItem, MoldNo, MoldStart, ItemStart, ItemShots` (giữ nguyên cột cũ cho Grafana).
- `Database\install_database.bat`: chạy thêm `08_MoldItem.sql`.
- `src\MesWeb\Api.cs`: API tổng quan trả thêm cột item; danh sách thay khuôn có Model/Item/Số #; danh mục Khuôn: nhập Model, Item, Số # (bắt buộc), Mã khuôn để trống thì tự tạo `Model-Item#Số`, báo lỗi nếu trùng bộ Model + Item + Số #; danh sách chọn khuôn hiện `Model / Item #Số – sản phẩm (chu kỳ)`.
- `src\MesWeb\wwwroot\app.js`, `app.css`: ô **Shot item** cạnh Shot ca (rê chuột xem thời điểm bắt đầu item); dòng khuôn hiện `Model / Item #Số`; trang Thay khuôn thêm cột Model, Item, Số #.
- `MesWeb.exe` build lại (đã gồm sửa lỗi Chu kỳ shot – thay cho `MesWeb_new.exe`/`CAP_NHAT_WEB.bat`, script tự xóa 2 file tạm này).
- MỚI: `CAP_NHAT.bat` + `Scripts\CapNhat.ps1` – cập nhật tự động dùng cho mọi lần sau.

**Kiểm tra**
Đã: build Mono 0 lỗi; giao diện Tổng quan chạy thử bằng trình duyệt với dữ liệu giả (không lỗi JS). Chưa: script SQL trên SQL Server thật, script cập nhật trên Windows – xem `CapNhat_ketqua.txt` sau khi chạy.

**Sau khi cài**
Danh mục → Khuôn: điền Model, Item, Số # cho các khuôn đang có. Trang Thay khuôn: ghi nhận khuôn đang chạy trên từng máy (nếu chưa có).

**Quay lại bản cũ**
Dừng MesWeb, chép `C:\InjectionMES\Backup\2026-11-17_khuon_item_<giờ>\Web\*` vào `C:\InjectionMES\Web\`, chạy lại MesWeb. Các cột mới trong database không ảnh hưởng bản cũ.

---

## 2026-11-17 – Sửa lỗi biểu đồ/bảng "Chu kỳ shot (s)" trống trên MesWeb

**Lý do**
Trang *Tra cứu thông số* không hiện biểu đồ và bảng dữ liệu chu kỳ. Server đọc tham số URL bằng `Request.QueryString`, trên Windows/.NET Framework giải mã chữ có dấu theo mã ANSI → tên "Chu kỳ shot (s)" bị sai → không lấy được dữ liệu. Lỗi cũng ảnh hưởng ô tìm kiếm có dấu ở trang *Thay đổi thông số*.

**Nội dung thay đổi**
- `src\MesWeb\WebServer.cs`: hàm `Ctx.Q` tự đọc `RawUrl` và giải mã UTF-8 (`WebUtility.UrlDecode`).
- `Web\MesWeb.exe`: build lại từ mã đã sửa (bản mới tạm đặt là `Web\MesWeb_new.exe`).

**Thêm mới**
- `CAP_NHAT_WEB.bat`: tự dừng dịch vụ MesWeb → lưu bản cũ thành `MesWeb_old.exe` → thay bản mới → khởi động lại → in trạng thái.

**Cách cập nhật**
Chuột phải `C:\InjectionMES\CAP_NHAT_WEB.bat` → *Run as administrator* → thấy `STATE : 4 RUNNING`.

**Kiểm tra**
Đã: build 0 lỗi; thử đọc tham số có dấu đúng (môi trường Mono). Chưa: chạy trên Windows thật – sau khi cập nhật mở web → Tra cứu thông số → tích "Chu kỳ shot (s)" → Tải dữ liệu.

**Quay lại bản cũ**
Dừng MesWeb (`sc stop MesWeb`), đổi `Web\MesWeb_old.exe` thành `MesWeb.exe`, khởi động lại (`sc start MesWeb`).

> **Đã cài gói 2026-11-17_khuon_item** lúc 2026-11-17 22:05:26 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-17_khuon_item_20261117_220519`

> **Đã cài gói 2026-11-17b_danhmuc_nhap** lúc 2026-11-17 22:17:25 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-17b_danhmuc_nhap_20261117_221719`

> **Đã cài gói 2026-11-17c_thao_khuon** lúc 2026-11-17 22:32:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-17c_thao_khuon_20261117_223201`

> **Đã cài gói 2026-11-17d_man_hinh_fanuc** lúc 2026-11-17 22:51:11 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-17d_man_hinh_fanuc_20261117_225104`

> **Đã dọn dẹp C:\InjectionMES** lúc 2026-11-17 22:59:27 – THÀNH CÔNG (giải phóng khoảng 45.4 MB).

> **MES nhận cổng 80** lúc 2026-11-18 09:11:03 – xem KetQua\Cong80_ketqua.txt.

> **Đã cài gói 2026-11-18_so_do_khuon** lúc 2026-11-18 09:27:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18_so_do_khuon_20261118_092329`

> **Đã quét hệ thống** lúc 2026-11-18 09:32:35 – xem KetQua\QuetHeThong_ketqua.txt.

> **Đã cài gói 2026-11-18b_so_do_bo_khuon** lúc 2026-11-18 09:36:57 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18b_so_do_bo_khuon_20261118_093307`

> **Đã chạy tối ưu server đợt 2** lúc 2026-11-18 10:23:50 – KHÔNG LỖI, RAM 6.5 → 6.27 GB – xem KetQua\ToiUu2_ketqua.txt.

> **Đã cài gói 2026-11-18e_dieu_kien_duc** lúc 2026-11-18 10:33:06 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18e_dieu_kien_duc_20261118_103259`

> **Đã cài gói 2026-11-18d_nap_khuon** lúc 2026-11-18 10:48:27 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18d_nap_khuon_20261118_104826`

> **Đã cài gói 2026-11-18f_gop_khuon** lúc 2026-11-18 12:53:21 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18f_gop_khuon_20261118_125320`

> **Đã dọn dẹp C:\InjectionMES (bản 2)** lúc 2026-11-18 13:06:59 – THÀNH CÔNG (xóa 1 MB, chuyển 20 mục vào LuuTru).

> **Đã cài gói 2026-11-18j_t66_dung_truoc_phun** lúc 2026-11-18 15:39:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18j_t66_dung_truoc_phun_20261118_153941`

> **Đã cài gói 2026-11-18l_don_vi** lúc 2026-11-18 15:46:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18l_don_vi_20261118_154643`

> **Đã cài gói 2026-11-18k_t66_0_1s** lúc 2026-11-18 15:46:57 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18k_t66_0_1s_20261118_154650`

> **Đã cài gói 2026-11-18m_lam_tron_tra_cuu** lúc 2026-11-18 16:23:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18m_lam_tron_tra_cuu_20261118_162301`

> **Đã cài gói 2026-11-18n_phan_quyen_sap_xep** lúc 2026-11-18 16:50:50 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18n_phan_quyen_sap_xep_20261118_165043`

> **Đã cài gói 2026-11-18o_shot_khuon** lúc 2026-11-18 20:08:19 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18o_shot_khuon_20261118_200812`

> **Đã cài gói 2026-11-18p_qr_khuon_may** lúc 2026-11-18 21:02:31 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18p_qr_khuon_may_20261118_210224`

> **Đã cài gói 2026-11-18q_nap_ma_tai_san** lúc 2026-11-18 21:09:06 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-18q_nap_ma_tai_san_20261118_210905`

> **Đã cài gói 2026-11-19a_danh_muc_chon_nhieu** lúc 2026-11-18 21:29:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19a_danh_muc_chon_nhieu_20261118_212908`

> **Đã cài gói 2026-11-19c_tim_kiem_moi_thong_tin** lúc 2026-11-19 07:56:16 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19c_tim_kiem_moi_thong_tin_20261119_075602`

> **Đã cài gói 2026-11-19b_sua_thanh_cuon** lúc 2026-11-19 07:56:23 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19b_sua_thanh_cuon_20261119_075617`

> **Đã cài gói 2026-11-19d_qr_duoi_01** lúc 2026-11-19 08:24:09 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19d_qr_duoi_01_20261119_082315`

> **Đã cài gói 2026-11-19e_du_lieu_ocr_tem_qr_may** lúc 2026-11-19 09:15:36 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19e_du_lieu_ocr_tem_qr_may_20261119_091451`

> **Đã cài gói 2026-11-19f_o_nhap_so_toi_gian** lúc 2026-11-19 11:01:55 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19f_o_nhap_so_toi_gian_20261119_110138`

> **Đã cài gói 2026-11-19g_khung_quet_ios** lúc 2026-11-19 11:07:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19g_khung_quet_ios_20261119_110742`

> **Đã cài gói 2026-11-19h_tach_nhap_lieu_lich_su** lúc 2026-11-19 11:14:58 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19h_tach_nhap_lieu_lich_su_20261119_111441`

> **Đã cài gói 2026-11-19i_tem_qr_khuon** lúc 2026-11-19 11:21:08 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19i_tem_qr_khuon_20261119_112101`

> **Đã cài gói 2026-11-19j_quet_qr_nhanh** lúc 2026-11-19 11:46:08 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19j_quet_qr_nhanh_20261119_114601`

> **Đã cài gói 2026-11-19k_shot_khuon_nhap_lieu** lúc 2026-11-19 12:26:29 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19k_shot_khuon_nhap_lieu_20261119_122559`

> **Đã cài gói 2026-11-19o_sua_hop_thoai_dien_thoai** lúc 2026-11-19 15:03:04 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19o_sua_hop_thoai_dien_thoai_20261119_150257`

> **Đã cài gói 2026-11-19p_hop_thoai_nut_co_dinh** lúc 2026-11-19 15:21:54 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19p_hop_thoai_nut_co_dinh_20261119_152147`

> **Đã cài gói 2026-11-19q_ly_do_dung_gop** lúc 2026-11-19 23:06:43 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19q_ly_do_dung_gop_20261119_230636`

> **Đã cài gói 2026-11-20a_huong_dan_trong_app** lúc 2026-11-20 11:04:38 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-20a_huong_dan_trong_app_20261120_110421`

> **Đã cài gói 2026-11-19r_thong_bao_day** lúc 2026-11-20 11:05:01 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-19r_thong_bao_day_20261120_110439`

> **Đã cài gói 2026-11-20b_cai_app_theo_buoc** lúc 2026-11-20 20:05:51 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-20b_cai_app_theo_buoc_20261120_200544`

> **Đã cài gói 2026-11-21a_ghi_nho_dang_nhap** lúc 2026-11-21 09:27:28 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-21a_ghi_nho_dang_nhap_20261121_092721`

> **Đã cài gói 2026-11-21b_shot_cho_nhap_may_tong_quan** lúc 2026-11-21 10:14:47 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-21b_shot_cho_nhap_may_tong_quan_20261121_101440`

> **Đã cài gói 2026-11-21c_menu_dien_thoai_bo_ghi_chu** lúc 2026-11-21 13:13:25 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-21c_menu_dien_thoai_bo_ghi_chu_20261121_131318`

> **Đã cài gói 2026-11-21d_bao_cao_shot_khach_hang** lúc 2026-11-21 15:02:33 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-21d_bao_cao_shot_khach_hang_20261121_150226`

> **Đã cài gói 2026-11-23a_dau_ngay_gio_anh** lúc 2026-11-23 17:12:56 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-23a_dau_ngay_gio_anh_20261123_171249`

> **Đã cài gói 2026-11-23b_check_sheet_dien_tu** lúc 2026-11-23 18:42:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-23b_check_sheet_dien_tu_20261123_184241`

> **Đã cài gói 2026-11-24a_check_sheet_bao_cao** lúc 2026-11-23 19:19:14 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-24a_check_sheet_bao_cao_20261123_191907`

> **Đã cài gói 2026-11-24b_check_sheet_so_do_xuat_bao_cao** lúc 2026-11-23 19:22:23 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-24b_check_sheet_so_do_xuat_bao_cao_20261123_192216`

> **Đã cài gói 2026-11-25a_check_sheet_viec_mo_rong** lúc 2026-11-23 20:14:27 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-25a_check_sheet_viec_mo_rong_20261123_201420`

> **Đã cài gói 2026-11-25b_giam_sat_truyen_thong** lúc 2026-11-23 21:50:30 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-25b_giam_sat_truyen_thong_20261123_215011`

> **Đã cài gói 2026-11-25d_loi_duc_phan_tich** lúc 2026-11-24 14:07:07 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-25d_loi_duc_phan_tich_20261124_140659`

> **Đã cài gói 2026-11-25c_mau_check_sheet_form_excel** lúc 2026-11-24 14:07:14 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-25c_mau_check_sheet_form_excel_20261124_140707`

> **Đã cài gói 2026-11-25e_collector_khong_mat_shot** lúc 2026-11-24 14:27:28 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-25e_collector_khong_mat_shot_20261124_142721`

> **Dọn dẹp 24/11/2026:** 19 gói đã cài (19o → 25e) chuyển vào `LuuTru\GoiCapNhat_2026-11\` (chỉ giữ LyDo.txt, DA_CAI.txt, KiemTra.sql, Database\*.sql); bỏ file chương trình trong gói (~40 MB) và các bản sao lưu `Backup\` trước 23/11.

> **Đã bật HTTPS cổng 8443** lúc 2026-11-25 08:31:45 – chứng chỉ server hết hạn 02/02/2029.

> **Đã bật HTTPS cổng 8443** lúc 2026-11-25 09:51:27 – chứng chỉ server hết hạn 02/02/2029.

> **Đã cài gói 2026-11-25f_menu_gon_shot_theo_gio** lúc 2026-11-25 13:02:45 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-25f_menu_gon_shot_theo_gio_20261125_130233`

> **Đã cài gói 2026-11-26d_danh_muc_tuy_chon** lúc 2026-11-26 12:47:43 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26d_danh_muc_tuy_chon_20261126_124730`

> **Đã cài gói 2026-11-26c_icon_tabler_ly_do_dung** lúc 2026-11-26 12:47:51 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26c_icon_tabler_ly_do_dung_20261126_124744`

> **Đã cài gói 2026-11-26b_bieu_tuong_qr** lúc 2026-11-26 12:47:59 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26b_bieu_tuong_qr_20261126_124752`

> **Đã cài gói 2026-11-26a_camera_check_sheet** lúc 2026-11-26 12:48:07 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26a_camera_check_sheet_20261126_124759`

> **Đã cài gói 2026-11-26e_phan_tich_dien_thoai** lúc 2026-11-26 12:59:50 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26e_phan_tich_dien_thoai_20261126_125939`

> **Đã cài gói 2026-11-26f_oee_shot_gio_dien_thoai** lúc 2026-11-26 13:06:17 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26f_oee_shot_gio_dien_thoai_20261126_130606`

> **Đã cài gói 2026-11-26g_so_do_dung_muc** lúc 2026-11-26 13:30:45 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26g_so_do_dung_muc_20261126_133033`

> **Đã cài gói 2026-11-26h_check_sheet_gon** lúc 2026-11-26 13:50:16 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26h_check_sheet_gon_20261126_135004`

> **Đã cài gói 2026-11-26i_tim_kiem_gon** lúc 2026-11-26 14:05:22 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26i_tim_kiem_gon_20261126_140510`

> **Đã cài gói 2026-11-26j_emergency_ly_do_tu_noi** lúc 2026-11-26 14:21:17 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26j_emergency_ly_do_tu_noi_20261126_142058`

> **Đã cài gói 2026-11-26k_mo_cua_toi_da_chu_ky** lúc 2026-11-26 14:33:27 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26k_mo_cua_toi_da_chu_ky_20261126_143320`

> **Đã cài gói 2026-11-26l_mau_cau_hinh_may** lúc 2026-11-26 14:53:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26l_mau_cau_hinh_may_20261126_145319`

> **Đã cài gói 2026-11-26m_giao_thuc_sumitomo** lúc 2026-11-26 15:16:02 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26m_giao_thuc_sumitomo_20261126_151542`

> **Đã cài gói 2026-11-26n_gon_danh_muc_may** lúc 2026-11-26 19:39:51 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26n_gon_danh_muc_may_20261126_193931`

> **Đã cài gói 2026-11-26o_kho_anh_chung** lúc 2026-11-26 22:11:31 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26o_kho_anh_chung_20261126_221117`

> **Đã cài gói 2026-11-26p_suc_khoe_rcsi_bao_mat** lúc 2026-11-26 22:44:05 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26p_suc_khoe_rcsi_bao_mat_20261126_224350`

> **Đã cài gói 2026-11-26q_collector_giu_lenh_khi_mat_ket_noi** lúc 2026-11-26 22:50:00 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26q_collector_giu_lenh_khi_mat_ket_noi_20261126_224953`

> **Đã cài gói 2026-11-26r_trang_sao_luu** lúc 2026-11-26 23:06:53 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26r_trang_sao_luu_20261126_230641`

> **Đã cài gói 2026-11-26s_drive_inet** lúc 2026-11-26 23:21:41 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26s_drive_inet_20261126_232128`

> **Đã cài gói 2026-11-26t_sua_dia_chi_drive** lúc 2026-11-26 23:25:53 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26t_sua_dia_chi_drive_20261126_232545`

> **Đã cài gói 2026-11-26u_thong_bao_sao_luu** lúc 2026-11-26 23:29:10 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-26u_thong_bao_sao_luu_20261126_232858`

> **Đã cài gói 2026-11-27a_cai_dat_he_thong** lúc 2026-11-27 06:31:01 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27a_cai_dat_he_thong_20261127_063041`

> **Đã cài gói 2026-11-27b_vpn_tai_khoan** lúc 2026-11-27 06:51:40 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27b_vpn_tai_khoan_20261127_065127`

> **Đã cài gói 2026-11-27c_menu_tieu_de** lúc 2026-11-27 07:10:13 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27c_menu_tieu_de_20261127_071000`

> **Đã cài gói 2026-11-27d_dia_chi_vpn_cai_app** lúc 2026-11-27 08:28:08 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27d_dia_chi_vpn_cai_app_20261127_082756`

> **Đã bật HTTPS cổng 8443** lúc 2026-11-27 08:28:28 – chứng chỉ server hết hạn 04/02/2029.

> **Đã cài gói 2026-11-27e_chung_chi_may_tinh** lúc 2026-11-27 08:39:03 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27e_chung_chi_may_tinh_20261127_083851`

> **Đã cài gói 2026-11-27f_ly_do_dung_tai_nhanh** lúc 2026-11-27 08:59:20 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27f_ly_do_dung_tai_nhanh_20261127_085908`

> **Đã cài gói 2026-11-27g_sumitomo_chot_ma_cot** lúc 2026-11-27 12:55:04 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27g_sumitomo_chot_ma_cot_20261127_125503`

> **Đã cài gói 2026-11-27h_sumitomo_them_ma** lúc 2026-11-27 13:47:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27h_sumitomo_them_ma_20261127_134731`

> **Đã cài gói 2026-11-27i_sumitomo_luu_danh_sach_ma** lúc 2026-11-27 13:51:09 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27i_sumitomo_luu_danh_sach_ma_20261127_135101`

> **Đã cài gói 2026-11-27j_sumitomo_chinh_nhan** lúc 2026-11-27 13:54:12 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27j_sumitomo_chinh_nhan_20261127_135403`

> **Đã cài gói 2026-11-27k_sumitomo_ten_fanuc_man_hinh** lúc 2026-11-27 15:45:28 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27k_sumitomo_ten_fanuc_man_hinh_20261127_154516`

> **Đã cài gói 2026-11-27l_man_hinh_sumitomo_tra_cuu** lúc 2026-11-27 15:53:13 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27l_man_hinh_sumitomo_tra_cuu_20261127_155306`

> **Đã cài gói 2026-11-27m_bao_loi** lúc 2026-11-27 23:32:48 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27m_bao_loi_20261127_233240`

> **Đã cài gói 2026-11-27n_pin_thap_khong_phai_loi** lúc 2026-11-27 23:48:00 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-27n_pin_thap_khong_phai_loi_20261127_234751`

> **Đã cài gói 2026-11-28a_dieu_kien_duc_on_dinh** lúc 2026-11-28 07:35:27 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-28a_dieu_kien_duc_on_dinh_20261128_073507`

> **Đã cài gói 2026-11-28b_khuon_nguoi_them_ma_tai_san** lúc 2026-11-28 10:00:16 – CÓ LỖI – xem CapNhat_ketqua.txt. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-28b_khuon_nguoi_them_ma_tai_san_20261128_100003`

> **Đã cài gói 2026-11-28b_khuon_nguoi_them_ma_tai_san** lúc 2026-11-28 10:03:48 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-28b_khuon_nguoi_them_ma_tai_san_20261128_100335`

> **Đã cài gói 2026-11-28f_khuon_thao_shot_shot_hong** lúc 2026-11-28 14:00:22 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-28f_khuon_thao_shot_shot_hong_20261128_140010`

> **Đã cài gói 2026-11-28e_chot_shot_khuon_ca_dem** lúc 2026-11-28 14:00:31 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-28e_chot_shot_khuon_ca_dem_20261128_140023`

> **Đã cài gói 2026-11-28d_chan_doan_sumitomo_b06** lúc 2026-11-28 14:00:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-28d_chan_doan_sumitomo_b06_20261128_140031`

> **Đã cài gói 2026-11-28g_cai_lai_28f** lúc 2026-11-28 14:02:40 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-28g_cai_lai_28f_20261128_140228`

> **Đã cài gói 2026-11-29a_sua_giao_dien_head404** lúc 2026-11-29 20:53:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-29a_sua_giao_dien_head404_20261129_205335`

> **Đã cài gói 2026-11-29b_sua_oee_ly_do_dung** lúc 2026-11-29 21:55:16 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-29b_sua_oee_ly_do_dung_20261129_215427`

> **Đã cài gói 2026-11-29c_lich_san_xuat_oee_chu_nhat** lúc 2026-11-29 22:31:50 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-29c_lich_san_xuat_oee_chu_nhat_20261129_223128`

> **Đã cài gói 2026-11-30a_cai_dat_he_thong_theo_muc** lúc 2026-11-30 07:00:06 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30a_cai_dat_he_thong_theo_muc_20261130_065951`

> **Đã cài gói 2026-11-30b_tong_quan_he_thong_tim_kiem** lúc 2026-11-30 07:35:29 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30b_tong_quan_he_thong_tim_kiem_20261130_073522`

> **Đã cài gói 2026-11-30c_tai_file_len_server** lúc 2026-11-30 12:26:54 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30c_tai_file_len_server_20261130_122635`

> **Đã cài gói 2026-11-30d_khuon_tag_ocr** lúc 2026-11-30 12:49:56 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30d_khuon_tag_ocr_20261130_124941`

> **Đã cài gói 2026-11-30e_gon_cot_khuon_va_model_gemini** lúc 2026-11-30 13:21:22 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30e_gon_cot_khuon_va_model_gemini_20261130_132107`

> **Đã cài gói 2026-11-30f_mobile_ui_va_ocr_he_thong** lúc 2026-11-30 13:43:29 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30f_mobile_ui_va_ocr_he_thong_20261130_134317`

> **Đã cài gói 2026-11-30g_camera_va_scroll_tag_khuon** lúc 2026-11-30 13:52:43 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30g_camera_va_scroll_tag_khuon_20261130_135231`

> **Đã cài gói 2026-11-30h_chong_trung_khuon_tag** lúc 2026-11-30 14:51:36 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30h_chong_trung_khuon_tag_20261130_145128`

> **Đã cài gói 2026-11-30i_ocr_shot_counter_dataset** lúc 2026-11-30 15:29:47 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30i_ocr_shot_counter_dataset_20261130_152935`

> **Đã cài gói 2026-11-30j_toi_uu_toc_do_ocr** lúc 2026-11-30 15:41:06 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30j_toi_uu_toc_do_ocr_20261130_154054`

> **Đã cài gói 2026-11-30k_oee_tong_hop_theo_ca** lúc 2026-11-30 16:35:13 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30k_oee_tong_hop_theo_ca_20261130_163501`

> **Đã cài gói 2026-11-30l_he_thong_khung_tim_kiem_dot1** lúc 2026-11-30 16:47:33 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30l_he_thong_khung_tim_kiem_dot1_20261130_164721`

> **Đã cài gói 2026-11-30m_he_thong_khung_tim_kiem_dot2** lúc 2026-11-30 17:11:50 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30m_he_thong_khung_tim_kiem_dot2_20261130_171139`

> **Đã cài gói 2026-11-30n_he_thong_khung_tim_kiem_dot3** lúc 2026-11-30 17:22:59 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30n_he_thong_khung_tim_kiem_dot3_20261130_172247`

> **Đã cài gói 2026-11-30o_sua_cuon_ngang_truyen_thong** lúc 2026-11-30 17:52:38 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30o_sua_cuon_ngang_truyen_thong_20261130_175227`

> **Đã cài gói 2026-11-30p_shot_theo_gio_cuon_dien_thoai** lúc 2026-11-30 18:34:44 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30p_shot_theo_gio_cuon_dien_thoai_20261130_183436`

> **Đã cài gói 2026-11-30q_ly_do_dung_tu_dong_tien_do_sx** lúc 2026-11-30 20:27:44 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30q_ly_do_dung_tu_dong_tien_do_sx_20261130_202732`

> **Đã cài gói 2026-11-30r_ly_do_dung_theo_ca** lúc 2026-11-30 20:51:59 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30r_ly_do_dung_theo_ca_20261130_205151`

> **Đã cài gói 2026-11-30s_huong_dan_ly_do_dung_tien_do** lúc 2026-11-30 21:02:53 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30s_huong_dan_ly_do_dung_tien_do_20261130_210245`

> **Đã cài gói 2026-11-30t_phan_quyen_dien_thoai** lúc 2026-11-30 21:18:10 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30t_phan_quyen_dien_thoai_20261130_211802`

> **Đã cài gói 2026-11-30u_oee_nut_quay_lai** lúc 2026-11-30 21:31:27 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30u_oee_nut_quay_lai_20261130_213119`

> **Đã cài gói 2026-11-30v_khsx_lenh_sx_theo_ca** lúc 2026-11-30 22:21:45 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30v_khsx_lenh_sx_theo_ca_20261130_222136`

> **Đã cài gói 2026-11-30w_huong_dan_khsx_lenh_sx** lúc 2026-11-30 22:24:20 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-11-30w_huong_dan_khsx_lenh_sx_20261130_222413`

> **Đã cài gói 2026-12-01a_qr_khuon_so_tem** lúc 2026-12-01 07:46:27 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01a_qr_khuon_so_tem_20261201_074618`

> **Đã cài gói 2026-12-01b_cai_dat_so_tem_qr_khuon** lúc 2026-12-01 08:05:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01b_cai_dat_so_tem_qr_khuon_20261201_080506`

> **Đã cài gói 2026-12-01a_ma_dang_chay_khuon_nhieu_ma** lúc 2026-12-01 09:48:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01a_ma_dang_chay_khuon_nhieu_ma_20261201_094831`

> **Đã cài gói 2026-12-01d_doc_lai_khsx_dinh_ky** lúc 2026-12-01 10:48:08 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01d_doc_lai_khsx_dinh_ky_20261201_104759`

> **Đã cài gói 2026-12-01e_huong_dan_doc_lai_khsx** lúc 2026-12-01 10:48:46 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01e_huong_dan_doc_lai_khsx_20261201_104839`

> **Đã cài gói 2026-12-01f_lich_su_nhap_shot_khuon** lúc 2026-12-01 11:39:36 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01f_lich_su_nhap_shot_khuon_20261201_113928`

> **Đã cài gói 2026-12-01g_ocr_du_phong_canh_bao_so** lúc 2026-12-01 12:27:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01g_ocr_du_phong_canh_bao_so_20261201_122707`

> **Đã cài gói 2026-12-01h_ocr_xoay_vong_nhieu_key** lúc 2026-12-01 13:37:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01h_ocr_xoay_vong_nhieu_key_20261201_133731`

> **Đã cài gói 2026-12-01i_ocr_key_tra_phi_chi_phi** lúc 2026-12-01 13:57:14 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01i_ocr_key_tra_phi_chi_phi_20261201_135706`

> **Đã cài gói 2026-12-01j_ocr_giam_token_anh** lúc 2026-12-01 14:24:52 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01j_ocr_giam_token_anh_20261201_142444`

> **Đã cài gói 2026-12-01k_po_tuan_dat_kh** lúc 2026-12-01 15:10:09 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01k_po_tuan_dat_kh_20261201_151000`

> **Đã cài gói 2026-12-01l_tien_do_ca_loc_injection** lúc 2026-12-01 15:40:04 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01l_tien_do_ca_loc_injection_20261201_153956`

> **Đã cài gói 2026-12-01m_tong_quan_po_tuan** lúc 2026-12-01 16:24:16 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01m_tong_quan_po_tuan_20261201_162404`

> **Đã cài gói 2026-12-01n_sx_kh_ca_tung_may** lúc 2026-12-01 17:30:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01n_sx_kh_ca_tung_may_20261201_173007`

> **Đã cài gói 2026-12-01o_bo_shot_item_may_chua_khuon** lúc 2026-12-01 18:29:55 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01o_bo_shot_item_may_chua_khuon_20261201_182947`

> **Đã cài gói 2026-12-01p_sx_kh_ca_phan_tram** lúc 2026-12-01 18:43:01 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01p_sx_kh_ca_phan_tram_20261201_184250`

> **Đã cài gói 2026-12-01q_anh_ocr_tren_o_nhap_shot** lúc 2026-12-01 18:56:46 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01q_anh_ocr_tren_o_nhap_shot_20261201_185635`

> **Đã cài gói 2026-12-01r_nhat_ky_ly_do_dung** lúc 2026-12-01 19:21:29 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01r_nhat_ky_ly_do_dung_20261201_192117`

> **Đã cài gói 2026-12-01s_ngoai_kh_ca_ghep_khuon_cung_loai** lúc 2026-12-01 20:15:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01s_ngoai_kh_ca_ghep_khuon_cung_loai_20261201_201507`

> **Đã cài gói 2026-12-01t_lich_su_kieu_chip** lúc 2026-12-01 22:45:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-01t_lich_su_kieu_chip_20261201_224525`

> **Đã cài gói 2026-12-02a_shot_khuon_danh_sach** lúc 2026-12-02 06:53:30 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02a_shot_khuon_danh_sach_20261202_065316`

> **Đã cài gói 2026-12-02b_tien_do_vao_phan_tich** lúc 2026-12-02 07:15:36 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02b_tien_do_vao_phan_tich_20261202_071529`

> **Đã cài gói 2026-12-02c_form_thay_khuon_gon** lúc 2026-12-02 07:44:56 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02c_form_thay_khuon_gon_20261202_074444`

> **Đã cài gói 2026-12-02d_shot_gio_tong_ngay** lúc 2026-12-02 11:14:52 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02d_shot_gio_tong_ngay_20261202_111441`

> **Đã cài gói 2026-12-02e_sua_tem_qr_ma_dai** lúc 2026-12-02 11:42:07 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02e_sua_tem_qr_ma_dai_20261202_114156`

> **Đã cài gói 2026-12-02f_chip_ngay_qr_khuon** lúc 2026-12-02 12:27:26 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02f_chip_ngay_qr_khuon_20261202_122714`

> **Đã cài gói 2026-12-02g_so_do_shot_khuon** lúc 2026-12-02 13:12:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02g_so_do_shot_khuon_20261202_131227`

> **Đã cài gói 2026-12-02h_chuan_hoa_mau** lúc 2026-12-02 14:15:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02h_chuan_hoa_mau_20261202_141519`

> **Đã cài gói 2026-12-02i_giam_log_sumitomo** lúc 2026-12-02 14:51:48 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02i_giam_log_sumitomo_20261202_145141`

> **Đã cài gói 2026-12-02j_giam_dung_luong_sao_luu** lúc 2026-12-02 15:58:46 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02j_giam_dung_luong_sao_luu_20261202_155827`

> **Đã cài gói 2026-12-02k_chan_tinh_lai_ngay_da_don** lúc 2026-12-02 16:31:28 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02k_chan_tinh_lai_ngay_da_don_20261202_163127`

> **Đã cài gói 2026-12-02l_canh_bao_shot_24h** lúc 2026-12-02 16:33:16 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02l_canh_bao_shot_24h_20261202_163303`

> **Đã cài gói 2026-12-02m_shot_tu_lan_chup** lúc 2026-12-02 17:06:23 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02m_shot_tu_lan_chup_20261202_170610`

> **Đã cài gói 2026-12-02n_tia_thong_so_shot_cu** lúc 2026-12-02 17:19:00 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02n_tia_thong_so_shot_cu_20261202_171848`

> **Đã cài gói 2026-12-02o_tong_quan_shot_khuon** lúc 2026-12-02 18:05:52 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02o_tong_quan_shot_khuon_20261202_180540`

> **Đã cài gói 2026-12-02p_sua_loi_shot_khuon** lúc 2026-12-02 18:48:44 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02p_sua_loi_shot_khuon_20261202_184832`

> **Đã cài gói 2026-12-02q_uoc_tinh_shot_gop_o** lúc 2026-12-02 19:10:22 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02q_uoc_tinh_shot_gop_o_20261202_191010`

> **Đã cài gói 2026-12-02r_nhac_bat_thong_bao** lúc 2026-12-02 20:14:05 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02r_nhac_bat_thong_bao_20261202_201356`

> **Đã cài gói 2026-12-02s_pm_khuon_may_chu** lúc 2026-12-02 20:15:35 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02s_pm_khuon_may_chu_20261202_201527`

> **Đã cài gói 2026-12-02t_sua_dung_ngan_dai** lúc 2026-12-02 21:27:26 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02t_sua_dung_ngan_dai_20261202_212714`

> **Đã cài gói 2026-12-02u_chip_ngay_shot_gio** lúc 2026-12-02 21:56:17 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02u_chip_ngay_shot_gio_20261202_215606`

> **Đã cài gói 2026-12-02v_thu_gon_nguoi_dung** lúc 2026-12-02 22:32:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02v_thu_gon_nguoi_dung_20261202_223203`

> **Đã cài gói 2026-12-02w_hop_chup_bo_dem** lúc 2026-12-02 22:49:00 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02w_hop_chup_bo_dem_20261202_224852`

> **Đã cài gói 2026-12-02x_tem_qr_bang_nhan** lúc 2026-12-02 23:24:40 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02x_tem_qr_bang_nhan_20261202_232432`

> **Đã cài gói 2026-12-02y_tem_qr_tai_png** lúc 2026-12-02 23:34:46 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-02y_tem_qr_tai_png_20261202_233438`

> **Đã cài gói 2026-12-03a_thaoshot_khongcong** lúc 2026-12-03 07:07:05 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03a_thaoshot_khongcong_20261203_070657`

> **Đã cài gói 2026-12-03b_collector_giochot_5h** lúc 2026-12-03 07:08:53 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03b_collector_giochot_5h_20261203_070845`

> **Đã cài gói 2026-12-03c_overshot_cadem** lúc 2026-12-03 08:01:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03c_overshot_cadem_20261203_080131`

> **Đã cài gói 2026-12-03d_shotkhuon_chip_xuatexcel** lúc 2026-12-03 08:56:53 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03d_shotkhuon_chip_xuatexcel_20261203_085645`

> **Đã cài gói 2026-12-03e_lichsu_pm_khuon** lúc 2026-12-03 09:32:10 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03e_lichsu_pm_khuon_20261203_093202`

> **Đã cài gói 2026-12-03f_sodo_kehoach_po** lúc 2026-12-03 11:01:26 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03f_sodo_kehoach_po_20261203_110118`

> **Đã cài gói 2026-12-03g_sodo_po_dumaHang** lúc 2026-12-03 11:03:59 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03g_sodo_po_dumaHang_20261203_110351`

> **Đã cài gói 2026-12-03h_samkwang_file_thang** lúc 2026-12-03 11:14:42 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03h_samkwang_file_thang_20261203_111434`

> **Đã cài gói 2026-12-03i_chan_ve0_admin_xacnhan** lúc 2026-12-03 11:37:17 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03i_chan_ve0_admin_xacnhan_20261203_113709`

> **Đã cài gói 2026-12-03j_samkwang_luu_ban_cu** lúc 2026-12-03 11:48:31 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03j_samkwang_luu_ban_cu_20261203_114823`

> **Đã cài gói 2026-12-03k_moxa_e2214** lúc 2026-12-03 14:36:59 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03k_moxa_e2214_20261203_143652`

> **Đã cài gói 2026-12-03l_ghi_db_an_toan** lúc 2026-12-03 23:20:07 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03l_ghi_db_an_toan_20261203_231959`

> **Đã cài gói 2026-12-03m_sql_don_du_lieu_oee** lúc 2026-12-03 23:31:19 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03m_sql_don_du_lieu_oee_20261203_233118`

> **Đã cài gói 2026-12-03n_collector_sumitomo_modbus** lúc 2026-12-03 23:43:46 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03n_collector_sumitomo_modbus_20261203_234336`

> **Đã cài gói 2026-12-03o_sql_hieu_nang_oee** lúc 2026-12-03 23:47:55 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03o_sql_hieu_nang_oee_20261203_234755`

> **Đã cài gói 2026-12-03p_web_phan_quyen_giao_dich** lúc 2026-12-03 23:51:41 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-03p_web_phan_quyen_giao_dich_20261203_235132`

> **Đã cài gói 2026-12-04a_pwa_pagecontext** lúc 2026-12-04 09:31:15 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04a_pwa_pagecontext_20261204_093104`

> **Đã cài gói 2026-12-04b_sql_applock_oee_tu_noi** lúc 2026-12-04 09:35:27 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04b_sql_applock_oee_tu_noi_20261204_093527`

> **Đã cài gói 2026-12-04c_web_phien_giao_dich** lúc 2026-12-04 09:39:32 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04c_web_phien_giao_dich_20261204_093924`

> **Đã cài gói 2026-12-04d_web_stream_on_dinh** lúc 2026-12-04 09:51:04 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04d_web_stream_on_dinh_20261204_095056`

> **Đã cài gói 2026-12-04e_web_parse_overview_tx** lúc 2026-12-04 10:28:14 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04e_web_parse_overview_tx_20261204_102806`

> **Đã cài gói 2026-12-04f_sql_view_ly_do_dung_grafana** lúc 2026-12-04 10:31:09 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04f_sql_view_ly_do_dung_grafana_20261204_103108`

> **Đã cài gói 2026-12-04g_collector_toi_uu_db** lúc 2026-12-04 10:34:25 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04g_collector_toi_uu_db_20261204_103417`

> **Đã cài gói 2026-12-04h_ui1_css_touch_tuong_phan** lúc 2026-12-04 11:41:14 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04h_ui1_css_touch_tuong_phan_20261204_114107`

> **Đã cài gói 2026-12-04i_ui2_offline_busy_toast_modal_rejects** lúc 2026-12-04 11:45:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04i_ui2_offline_busy_toast_modal_rejects_20261204_114532`

> **Đã cài gói 2026-12-04j_shothour_ca_san_luong** lúc 2026-12-04 12:28:43 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04j_shothour_ca_san_luong_20261204_122836`

> **Đã cài gói 2026-12-04k_oee_phieu_san_luong_ca** lúc 2026-12-04 12:33:23 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04k_oee_phieu_san_luong_ca_20261204_123315`

> **Đã cài gói 2026-12-04l_sua_mobile_shothour_oee** lúc 2026-12-04 12:50:30 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-04l_sua_mobile_shothour_oee_20261204_125022`

> **Đã cài gói 2026-12-06a_always_on_mes_agent** lúc 2026-12-06 14:48:35 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06a_always_on_mes_agent_20261206_144825`

> **Đã cài gói 2026-12-06b_gon_giao_dien_handover** lúc 2026-12-06 15:22:37 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06b_gon_giao_dien_handover_20261206_152229`

> **Đã cài gói 2026-12-06d_leo_thang_dung_lau** lúc 2026-12-06 18:30:30 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06d_leo_thang_dung_lau_20261206_183022`

> **Đã cài gói 2026-12-06e_vai_tro_van_phong** lúc 2026-12-06 19:46:30 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06e_vai_tro_van_phong_20261206_194622`

> **Đã cài gói 2026-12-06f_tach_quyen_nhap_sua_xoa** lúc 2026-12-06 19:59:56 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06f_tach_quyen_nhap_sua_xoa_20261206_195944`

> **Đã cài gói 2026-12-06g_ocr_claude_api** lúc 2026-12-06 20:42:29 – CÓ LỖI – xem CapNhat_ketqua.txt. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06g_ocr_claude_api_20261206_204216`

> **Đã cài gói 2026-12-06g_ocr_claude_api** lúc 2026-12-06 20:43:18 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06g_ocr_claude_api_20261206_204310`

> **Đã cài gói 2026-12-06h_sua_xoa_lich_su_dung** lúc 2026-12-06 21:49:48 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06h_sua_xoa_lich_su_dung_20261206_214940`

> **Đã cài gói 2026-12-06i_gon_lich_su_dung** lúc 2026-12-06 22:06:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06i_gon_lich_su_dung_20261206_220637`

> **Đã cài gói 2026-12-06j_tu_gan_xa_nhua_truoc_nghi** lúc 2026-12-06 22:12:41 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-06j_tu_gan_xa_nhua_truoc_nghi_20261206_221229`

> **Đã cài gói 2026-12-07a_oee_lydodung_batmaysom** lúc 2026-12-07 08:10:03 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07a_oee_lydodung_batmaysom_20261207_080950`

> **Đã cài gói 2026-12-07b_caidat_selectbox** lúc 2026-12-07 08:50:50 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07b_caidat_selectbox_20261207_085043`

> **Đã cài gói 2026-12-07c_agent_settings_log_fix** lúc 2026-12-07 09:14:52 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07c_agent_settings_log_fix_20261207_091440`

> **Đã cài gói 2026-12-07d_lich_su_khsx_oee** lúc 2026-12-07 10:24:47 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07d_lich_su_khsx_oee_20261207_102435`

> **Đã cài gói 2026-12-07e_moxa_shot_chi_auto** lúc 2026-12-07 11:22:36 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07e_moxa_shot_chi_auto_20261207_112217`

> **Đã cài gói 2026-12-07f_sua_thong_bao_trung** lúc 2026-12-07 12:10:12 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07f_sua_thong_bao_trung_20261207_121000`

> **Đã cài gói 2026-12-07f_moxa_tag_chu_ky** lúc 2026-12-07 13:00:16 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07f_moxa_tag_chu_ky_20261207_130008`

> **Đã cài gói 2026-12-07g_agent_ux_user_del** lúc 2026-12-07 13:23:57 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07g_agent_ux_user_del_20261207_132345`

> **Đã cài gói 2026-12-07h_sua_quyen_nhap_shot_pm** lúc 2026-12-07 14:26:27 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07h_sua_quyen_nhap_shot_pm_20261207_142616`

> **Đã cài gói 2026-12-07i_smed_kiem_soat_va_quyen_nhap** lúc 2026-12-07 14:46:02 – CÓ LỖI – xem CapNhat_ketqua.txt. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07i_smed_kiem_soat_va_quyen_nhap_20261207_144549`

> **Đã cài gói 2026-12-07i_smed_kiem_soat_va_quyen_nhap** lúc 2026-12-07 14:46:43 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07i_smed_kiem_soat_va_quyen_nhap_20261207_144635`

> **Đã cài gói 2026-12-07j_sua_khsx_bulk_check** lúc 2026-12-07 20:35:55 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07j_sua_khsx_bulk_check_20261207_203546`

> **Đã cài gói 2026-12-07k_sua_sau_review_0712** lúc 2026-12-07 21:44:18 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07k_sua_sau_review_0712_20261207_214403`

> **Đã cài gói 2026-12-07l_agent_always_on** lúc 2026-12-07 22:27:33 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07l_agent_always_on_20261207_222725`

> **Đã cài gói 2026-12-07m_agent_thongso_checksheet** lúc 2026-12-07 23:04:11 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07m_agent_thongso_checksheet_20261207_230403`

> **Đã cài gói 2026-12-07n_agent_condiff_saiso** lúc 2026-12-07 23:08:55 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-07n_agent_condiff_saiso_20261207_230854`

> **Đã cài gói 2026-12-08a_agent_hoi_dap** lúc 2026-12-08 07:49:56 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08a_agent_hoi_dap_20261208_074947`

> **Đã cài gói 2026-12-08b_pm_theo_bo_dem** lúc 2026-12-08 08:05:33 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08b_pm_theo_bo_dem_20261208_080525`

> **Đã cài gói 2026-12-08c_canh_bao_ai_tu_dong** lúc 2026-12-08 10:36:01 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08c_canh_bao_ai_tu_dong_20261208_103553`

> **Đã cài gói 2026-12-08d_log_web_tu_choi_quyen** lúc 2026-12-08 12:41:40 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08d_log_web_tu_choi_quyen_20261208_124132`

> **Đã cài gói 2026-12-08e_ly_do_khac_goi_y** lúc 2026-12-08 15:45:01 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08e_ly_do_khac_goi_y_20261208_154452`

> **Đã cài gói 2026-12-08f_to_kip** lúc 2026-12-08 16:30:54 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08f_to_kip_20261208_163046`

> **Đã cài gói 2026-12-08g_danh_muc_nhom** lúc 2026-12-08 16:45:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08g_danh_muc_nhom_20261208_164541`

> **Đã cài gói 2026-12-08h_bao_mat_internet** lúc 2026-12-08 17:28:19 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08h_bao_mat_internet_20261208_172811`

> **Đã cài gói 2026-12-08i_agent_ho_so** lúc 2026-12-08 20:33:11 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08i_agent_ho_so_20261208_203303`

> **Đã cài gói 2026-12-08j_dung_chep_ghi_chu** lúc 2026-12-08 20:56:44 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08j_dung_chep_ghi_chu_20261208_205636`

> **Đã cài gói 2026-12-08k_to_theo_online** lúc 2026-12-08 22:45:08 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-08k_to_theo_online_20261208_224456`

> **Đã cài gói 2026-12-09a_agent_tu_kiem** lúc 2026-12-09 07:35:41 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09a_agent_tu_kiem_20261209_073533`

> **Đã cài gói 2026-12-09b_he_thong_rut_gon** lúc 2026-12-09 08:22:32 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09b_he_thong_rut_gon_20261209_082225`

> **Đã cài gói 2026-12-09c_ly_do_khac_gan_dung** lúc 2026-12-09 08:55:02 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09c_ly_do_khac_gan_dung_20261209_085454`

> **Đã cài gói 2026-12-09d_ly_do_doan_mo** lúc 2026-12-09 09:48:45 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09d_ly_do_doan_mo_20261209_094837`

> **Đã cài gói 2026-12-09e_ly_do_tu_noi_tre** lúc 2026-12-09 10:01:57 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09e_ly_do_tu_noi_tre_20261209_100149`

> **Đã cài gói 2026-12-09f_ly_do_tu_noi_tre_grafana** lúc 2026-12-09 10:05:28 – THÀNH CÔNG. Không tạo sao lưu (gói chỉ SQL).

> **Đã cài gói 2026-12-09g_kakao_qc_tai_len** lúc 2026-12-09 11:28:05 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09g_kakao_qc_tai_len_20261209_112757`

> **Đã cài gói 2026-12-09h_cai_dat_chu_dai** lúc 2026-12-09 12:30:58 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09h_cai_dat_chu_dai_20261209_123049`

> **Đã cài gói 2026-12-09i_bao_mat_dang_nhap** lúc 2026-12-09 14:04:56 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09i_bao_mat_dang_nhap_20261209_140446`

> **Đã cài gói 2026-12-09j_canh_bao_troi_thong_so** lúc 2026-12-09 15:30:00 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09j_canh_bao_troi_thong_so_20261209_152952`

> **Đã cài gói 2026-12-09k_tu_kiem_doc_toan_bo_log** lúc 2026-12-09 20:36:38 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09k_tu_kiem_doc_toan_bo_log_20261209_203630`

> **Đã cài gói 2026-12-09l_the_may_chu_ky** lúc 2026-12-09 22:55:58 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-09l_the_may_chu_ky_20261209_225551`

> **Đã cài gói 2026-12-10a_mau_may_dung_loi** lúc 2026-12-10 06:30:07 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-10a_mau_may_dung_loi_20261210_062955`

> **Đã cài gói 2026-12-10b_loc_o_tong_quan** lúc 2026-12-10 06:33:58 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-10b_loc_o_tong_quan_20261210_063346`

> **Đã cài gói 2026-12-10c_agent_p3** lúc 2026-12-10 08:06:18 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-10c_agent_p3_20261210_080610`

> **Đã cài gói 2026-12-10d_mold24** lúc 2026-12-10 15:27:40 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-10d_mold24_20261210_152732`

> **Đã cài gói 2026-12-10e_mold24_ten_sumi** lúc 2026-12-10 15:58:37 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-10e_mold24_ten_sumi_20261210_155824`

> **Đã cài gói 2026-12-10f_tien_do_ca_po_tuan** lúc 2026-12-10 16:18:35 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-10f_tien_do_ca_po_tuan_20261210_161826`

> **Đã cài gói 2026-12-10g_dreaming_p5** lúc 2026-12-10 17:23:10 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-10g_dreaming_p5_20261210_172258`

> **Đã cài gói 2026-12-10h_drift_setpoint** lúc 2026-12-10 21:48:22 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-10h_drift_setpoint_20261210_214822`

> **Đã cài gói 2026-12-11a_ly_do_dung_khu_vuc** lúc 2026-12-11 12:47:46 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-11a_ly_do_dung_khu_vuc_20261211_124737`

> **Đã cài gói 2026-12-11b_oee_tong_dung_excel** lúc 2026-12-11 14:04:11 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-11b_oee_tong_dung_excel_20261211_140402`

> **Đã cài gói 2026-12-11c_oee_excel_mau** lúc 2026-12-11 14:15:13 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-11c_oee_excel_mau_20261211_141502`

> **Đã cài gói 2026-12-12a_tach_js_dot1** lúc 2026-12-12 09:59:26 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12a_tach_js_dot1_20261212_095915`

> **Đã cài gói 2026-12-12b_tach_js_dot1** lúc 2026-12-12 10:02:42 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12b_tach_js_dot1_20261212_100231`

> **Đã cài gói 2026-12-12e_cap_nhat_js** lúc 2026-12-12 10:25:26 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12e_cap_nhat_js_20261212_102514`

> **Đã cài gói 2026-12-12f_tach_js_dot4_oee_dt** lúc 2026-12-12 10:33:11 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12f_tach_js_dot4_oee_dt_20261212_103300`

> **Đã cài gói 2026-12-12g_tach_js_dot5_moldshot_cat** lúc 2026-12-12 10:47:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12g_tach_js_dot5_moldshot_cat_20261212_104742`

> **Đã cài gói 2026-12-12h_sua_css_hscroll_doikhsx** lúc 2026-12-12 10:53:09 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12h_sua_css_hscroll_doikhsx_20261212_105300`

> **Đã cài gói 2026-12-12i_tach_js_dot6_system_admin** lúc 2026-12-12 10:58:37 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12i_tach_js_dot6_system_admin_20261212_105830`

> **Đã cài gói 2026-12-12j_tach_js_dot7_analysis_rep** lúc 2026-12-12 11:21:11 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12j_tach_js_dot7_analysis_rep_20261212_112029`

> **Đã cài gói 2026-12-12k_cap_nhat_icon_mesweb** lúc 2026-12-12 11:43:57 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12k_cap_nhat_icon_mesweb_20261212_114349`

> **Đã cài gói 2026-12-12l_sua_css_doikhsx_gitignore** lúc 2026-12-12 12:41:49 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12l_sua_css_doikhsx_gitignore_20261212_124142`

> **Đã cài gói 2026-12-12m_tach_moldtagocr_partial** lúc 2026-12-12 12:46:59 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12m_tach_moldtagocr_partial_20261212_124643`

> **Đã cài gói 2026-12-12n_tach_planshift_moldshot** lúc 2026-12-12 12:51:47 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12n_tach_planshift_moldshot_20261212_125139`

> **Đã cài gói 2026-12-12o_log_catch_va_test_api** lúc 2026-12-12 13:10:42 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12o_log_catch_va_test_api_20261212_131034`

> **Đã cài gói 2026-12-12p_tach_checksheet_shotreport** lúc 2026-12-12 13:30:47 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12p_tach_checksheet_shotreport_20261212_133039`

> **Đã cài gói 2026-12-12q_siet_log_va_test_62_api** lúc 2026-12-12 13:42:52 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12q_siet_log_va_test_62_api_20261212_134240`

> **Đã cài gói 2026-12-12r_doi_ten_mescollector** lúc 2026-12-12 13:50:37 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12r_doi_ten_mescollector_20261212_135025`

> **Đã cài gói 2026-12-12s_health_api_va_siet_log** lúc 2026-12-12 13:54:33 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12s_health_api_va_siet_log_20261212_135421`

> **Đã dọn dẹp C:\InjectionMES (bản 2)** lúc 2026-12-12 14:01:24 – THÀNH CÔNG (xóa 261.1 MB, chuyển 14 mục vào LuuTru).

> **Đã cài gói 2026-12-12t_an_phan_tram_may_khong_tinh_oee** lúc 2026-12-12 14:11:47 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12t_an_phan_tram_may_khong_tinh_oee_20261212_141140`

> **Đã cài gói 2026-12-12u_dung_noi_ly_do_het_ca** lúc 2026-12-12 16:08:38 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12u_dung_noi_ly_do_het_ca_20261212_160821`

> **Đã cài gói 2026-12-12v_cap_nhat_mes** lúc 2026-12-12 16:39:43 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-12v_cap_nhat_mes_20261212_163935`

> **Đã cài gói 2026-12-14a_lo_trinh_lt04_08** lúc 2026-12-14 10:46:11 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14a_lo_trinh_lt04_08_20261214_104555`

> **Đã cài gói 2026-12-14b_mime_jpg_huongdan** lúc 2026-12-14 10:47:03 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14b_mime_jpg_huongdan_20261214_104655`

> **Đã cài gói 2026-12-14c_cai_tien_ai_va_du_lieu** lúc 2026-12-14 11:08:02 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14c_cai_tien_ai_va_du_lieu_20261214_110749`

> **Đã cài gói 2026-12-14d_kpi_thiet_bi_3_nam** lúc 2026-12-14 11:38:05 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14d_kpi_thiet_bi_3_nam_20261214_113756`

> **Đã cài gói 2026-12-14e_style_kpi_thiet_bi** lúc 2026-12-14 11:42:01 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14e_style_kpi_thiet_bi_20261214_114153`

> **Đã cài gói 2026-12-14f_kpiequip_auto_va_fix_ui** lúc 2026-12-14 11:49:55 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14f_kpiequip_auto_va_fix_ui_20261214_114947`

> **Đã cài gói 2026-12-14g_fix_grid_kpiequip** lúc 2026-12-14 11:54:13 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14g_fix_grid_kpiequip_20261214_115405`

> **Đã cài gói 2026-12-14h_fix_dialog_kpiequip** lúc 2026-12-14 12:18:00 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14h_fix_dialog_kpiequip_20261214_121752`

> **Đã cài gói 2026-12-14i_tocdo_kpiequip** lúc 2026-12-14 12:36:23 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14i_tocdo_kpiequip_20261214_123611`

> **Đã cài gói 2026-12-14j_hosomay_chitiet_sort** lúc 2026-12-14 12:46:42 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14j_hosomay_chitiet_sort_20261214_124634`

> **Đã cài gói 2026-12-14k_excel_va_chot_cadem** lúc 2026-12-14 12:55:21 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14k_excel_va_chot_cadem_20261214_125512`

> **Đã cài gói 2026-12-14l_excel_mau_cong_thuc_bieu_do** lúc 2026-12-14 13:02:24 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14l_excel_mau_cong_thuc_bieu_do_20261214_130215`

> **Đã cài gói 2026-12-14m_fix_excel_calcchain_tab** lúc 2026-12-14 13:06:57 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14m_fix_excel_calcchain_tab_20261214_130645`

> **Đã cài gói 2026-12-14n_excel_oee_form_kpi** lúc 2026-12-14 13:37:35 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14n_excel_oee_form_kpi_20261214_133728`

> **Đã cài gói 2026-12-14o_fanuc_x8_mocua_emg** lúc 2026-12-14 14:16:30 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14o_fanuc_x8_mocua_emg_20261214_141623`

> **Đã cài gói 2026-12-14p_agent_khsx_khuon** lúc 2026-12-14 16:17:54 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14p_agent_khsx_khuon_20261214_161753`

> **Đã cài gói 2026-12-14q_mold24_dongbo_gio** lúc 2026-12-14 16:25:14 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14q_mold24_dongbo_gio_20261214_162504`

> **Đã cài gói 2026-12-14r_mold24_gio_nhiphan** lúc 2026-12-14 16:48:44 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14r_mold24_gio_nhiphan_20261214_164836`

> **Đã cài gói 2026-12-14s_comm_flap_khoidong** lúc 2026-12-14 16:53:54 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14s_comm_flap_khoidong_20261214_165345`

> **Đã cài gói 2026-12-14t_oee_bo_may_khong_khsx** lúc 2026-12-14 17:07:42 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14t_oee_bo_may_khong_khsx_20261214_170727`

> **Đã cài gói 2026-12-14u_chuagan_theo_ca** lúc 2026-12-14 21:43:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-14u_chuagan_theo_ca_20261214_214330`

> **Đã cài gói 2026-12-15a_HoatDongMay_QR1Hang** lúc 2026-12-15 08:40:03 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15a_HoatDongMay_QR1Hang_20261215_083950`

> **Đã cài gói 2026-12-15b_SoDucKhuon** lúc 2026-12-15 09:18:48 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15b_SoDucKhuon_20261215_091834`

> **Đã cài gói 2026-12-15c_ShotKhNghiChuNhat** lúc 2026-12-15 09:29:26 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15c_ShotKhNghiChuNhat_20261215_092917`

> **Đã cài gói 2026-12-15d_UilChiKhuonKB** lúc 2026-12-15 09:43:40 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15d_UilChiKhuonKB_20261215_094331`

> **Đã cài gói 2026-12-15e_bao_loi_de_xuat_sua** lúc 2026-12-15 11:15:48 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15e_bao_loi_de_xuat_sua_20261215_111539`

> **Đã cài gói 2026-12-15f_tongquan_po_xanh** lúc 2026-12-15 12:33:20 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15f_tongquan_po_xanh_20261215_123308`

> **Đã cài gói 2026-12-15g_agent_fix_bl11** lúc 2026-12-15 12:48:57 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15g_agent_fix_bl11_20261215_124849`

> **Đã cài gói 2026-12-15h_pm_chi_bo_dem** lúc 2026-12-15 12:57:07 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15h_pm_chi_bo_dem_20261215_125707`

> **Đã cài gói 2026-12-15i_oee_bo_may_xong_po** lúc 2026-12-15 13:03:46 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15i_oee_bo_may_xong_po_20261215_130326`

> **Đã cài gói 2026-12-15j_po_san_xuat** lúc 2026-12-15 14:51:33 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15j_po_san_xuat_20261215_145120`

> **Đã cài gói 2026-12-15k_oee_may_khong_kh_chay_thu** lúc 2026-12-15 15:39:32 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15k_oee_may_khong_kh_chay_thu_20261215_153920`

> **Đã cài gói 2026-12-15l_sua_so_dem_khuon** lúc 2026-12-15 16:51:56 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15l_sua_so_dem_khuon_20261215_165147`

> **Đã cài gói 2026-12-15m_tin_ky_thuat_quan_tri** lúc 2026-12-15 17:18:40 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15m_tin_ky_thuat_quan_tri_20261215_171832`

> **Đã cài gói 2026-12-15n_serial_bo_dem_khuon** lúc 2026-12-15 21:58:11 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15n_serial_bo_dem_khuon_20261215_215800`

> **Đã cài gói 2026-12-15o_shot_khong_so** lúc 2026-12-15 22:14:16 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15o_shot_khong_so_20261215_221407`

> **Đã cài gói 2026-12-15p_tongquan_the_doi_loi_mkn** lúc 2026-12-15 22:22:25 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15p_tongquan_the_doi_loi_mkn_20261215_222213`

> **Đã cài gói 2026-12-15q_nut_doi_ma_hang** lúc 2026-12-15 22:41:22 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15q_nut_doi_ma_hang_20261215_224110`

> **Đã cài gói 2026-12-15r_tong_quan_gop_chay_dung** lúc 2026-12-15 23:13:59 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-15r_tong_quan_gop_chay_dung_20261215_231347`

> **Đã cài gói 2026-12-16a_tong_quan_dai_o_may_tinh** lúc 2026-12-16 08:23:55 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16a_tong_quan_dai_o_may_tinh_20261216_082344`

> **Đã cài gói 2026-12-16b_agent_ten_thong_so** lúc 2026-12-16 09:01:07 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16b_agent_ten_thong_so_20261216_090052`

> **Đã cài gói 2026-12-16c_po_nho_co_xep_may** lúc 2026-12-16 09:55:53 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16c_po_nho_co_xep_may_20261216_095544`

> **Đã cài gói 2026-12-16d_checksheet_thiet_bi** lúc 2026-12-16 10:49:08 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16d_checksheet_thiet_bi_20261216_104854`

> **Đã cài gói 2026-12-16e_checksheet_tab_co_dinh** lúc 2026-12-16 11:36:22 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16e_checksheet_tab_co_dinh_20261216_113615`

> **Đã cài gói 2026-12-16f_checksheet_xoa_phieu** lúc 2026-12-16 12:30:05 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16f_checksheet_xoa_phieu_20261216_122954`

> **Đã cài gói 2026-12-16g_checksheet_may_dung** lúc 2026-12-16 13:03:21 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16g_checksheet_may_dung_20261216_130312`

> **Đã cài gói 2026-12-16h_checksheet_gop_qr** lúc 2026-12-16 13:20:46 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16h_checksheet_gop_qr_20261216_132038`

> **Đã cài gói 2026-12-16i_fanuc_alarm_3path_hmi** lúc 2026-12-16 14:43:57 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16i_fanuc_alarm_3path_hmi_20261216_144342`

> **Đã cài gói 2026-12-16j_fanuc_hmi_nghiem_trong** lúc 2026-12-16 14:58:30 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16j_fanuc_hmi_nghiem_trong_20261216_145830`

> **Đã cài gói 2026-12-16k_fanuc_hmi_lap_lai** lúc 2026-12-16 15:03:50 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-16k_fanuc_hmi_lap_lai_20261216_150336`

> **Đã cài gói 2026-12-19a_shot_khuon_so_lech** lúc 2026-12-19 08:39:31 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19a_shot_khuon_so_lech_20261219_083921`

> **Đã cài gói 2026-12-19b_oee_khuon_nhanh** lúc 2026-12-19 08:42:10 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19b_oee_khuon_nhanh_20261219_084202`

> **Đã cài gói 2026-12-19c_noi_ly_do_nhanh** lúc 2026-12-19 09:40:29 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19c_noi_ly_do_nhanh_20261219_094029`

> **Đã cài gói 2026-12-19d_dung_may_nhanh** lúc 2026-12-19 09:50:51 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19d_dung_may_nhanh_20261219_095042`

> **Đã cài gói 2026-12-19e_gian_noi_ly_do** lúc 2026-12-19 10:13:46 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19e_gian_noi_ly_do_20261219_101345`

> **Đã cài gói 2026-12-19f_ocr_cat_so** lúc 2026-12-19 10:54:53 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19f_ocr_cat_so_20261219_105444`

> **Đã cài gói 2026-12-19g_canh_bao_ai_thoi_gian** lúc 2026-12-19 11:32:28 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19g_canh_bao_ai_thoi_gian_20261219_113220`

> **Đã cài gói 2026-12-19h_kpi_tuan** lúc 2026-12-19 11:38:23 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19h_kpi_tuan_20261219_113815`

> **Đã cài gói 2026-12-19i_kpi_dong_oee** lúc 2026-12-19 11:49:35 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19i_kpi_dong_oee_20261219_114926`

> **Đã cài gói 2026-12-19j_cs_gon_dienthoai** lúc 2026-12-19 17:24:30 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19j_cs_gon_dienthoai_20261219_172422`

> **Đã cài gói 2026-12-19k_lich_su_san_xuat** lúc 2026-12-19 19:19:11 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19k_lich_su_san_xuat_20261219_191859`

> **Đã cài gói 2026-12-19l_agent_thu_khuon_theo_ly_do** lúc 2026-12-19 19:30:25 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19l_agent_thu_khuon_theo_ly_do_20261219_193017`

> **Đã cài gói 2026-12-19m_chu_ky_thuc_te** lúc 2026-12-19 20:44:58 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19m_chu_ky_thuc_te_20261219_204449`

> **Đã cài gói 2026-12-19n_theo_khuon_chuan_thoi_diem** lúc 2026-12-19 21:38:44 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19n_theo_khuon_chuan_thoi_diem_20261219_213835`

> **Đã cài gói 2026-12-19o_anh_cat_khoanh_tay** lúc 2026-12-19 22:14:53 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19o_anh_cat_khoanh_tay_20261219_221442`

> **Đã cài gói 2026-12-19p_lech_duong_chu_ky_tu_dong** lúc 2026-12-19 22:23:39 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19p_lech_duong_chu_ky_tu_dong_20261219_222330`

> **Đã cài gói 2026-12-19q_tu_dong_ck_va_toi_uu** lúc 2026-12-19 22:37:40 – THÀNH CÔNG. Sao lưu bản cũ: `C:\InjectionMES\Backup\2026-12-19q_tu_dong_ck_va_toi_uu_20261219_223726`

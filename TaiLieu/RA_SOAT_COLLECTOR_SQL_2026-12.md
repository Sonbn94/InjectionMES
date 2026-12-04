# Rà soát Collector + SQL – tháng 12/2026

Lập 03/12/2026. Nguồn: báo cáo rà soát tự động (Antigravity), Claude đã đối chiếu lại với code.
Ký hiệu: ✔ = đã đối chiếu code, đúng · ~ = đúng một phần / bị thổi phồng · ✘ = sai · ? = chưa đối chiếu.
Trạng thái gói: ☐ chưa làm · ◐ đang làm · ☑ đã cài.

---

## PHẦN A – InjectionCollector (C#)

### A1. Ghi DB (Core\Db.cs) – nặng nhất

| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| A1.1 | `IsDataError` coi mọi ngoại lệ không phải `SqlException` là mất kết nối → lô bị thử lại mỗi 5 s **mãi mãi**, cả xưởng ngừng ghi DB (vd. giá trị ±Infinity từ PMC: `TrackSetpoints` chỉ lọc `NaN`) | ✔ Db.cs:359, MachineRunner.cs:398 | Ngoại lệ không phải lỗi kết nối + `Alive(conn)` → coi là lỗi dữ liệu, bỏ đúng lệnh. Lọc `IsInfinity`; tham số Float/Real NaN/∞ → `DBNull` |
| A1.2 | `EnqueueLive` mặc định `important = true` → khi hàng đợi đầy (200.000), cập nhật MachineLive đánh bật Shot/Status | ✔ Db.cs:188-213, 320 | `important: false` cho Live (và ParamCurrent) |
| A1.3 | Dừng dịch vụ lúc SQL lỗi → `if (_stop) break;` bỏ cả hàng đợi RAM | ✔ Db.cs:442 | Khi dừng: thử lại mỗi 1 s tới 20 s rồi mới bỏ, ghi log số lệnh mất. (Journal ra đĩa = tính năng riêng, chờ duyệt) |
| A1.4 | Mất phản hồi đúng lúc `COMMIT` → chạy lại lô → nhân đôi Shot/Status/Alarm/ParamChange | ✔ (hiếm) | Gói sau: khóa nghiệp vụ chống trùng (vd. Shot: MachineId+Ts+ShotCount) hoặc `IF NOT EXISTS` |
| A1.5 | Thiếu mã lỗi tạm Class 16 (8623, 8628) trong `TransientSql` | ~ | Thêm 8623, 8628. Không thêm 3930/3998 (chạy lẻ là hết) |
| A1.6 | 200.000 closure × JSON 1–3 KB → nguy cơ OutOfMemory trên tiến trình x86 | ~ | Gói sau: hạ trần theo dung lượng hoặc gộp Live/ParamCurrent theo máy |
| A1.7 | `Log.Warn/Error` tự nhồi `CollectorLog` vào hàng đợi đang nghẽn | ~ | Thấp – bỏ qua ghi CollectorLog khi queue > ngưỡng |

### A2. Vòng đời dịch vụ / nạp lại cấu hình

| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| A2.1 | `OnStop` không `RequestAdditionalTime`; `Stop()` Join tuần tự 10 s/máy + 15 s writer → vượt 30 s, Windows diệt dịch vụ trước khi xả DB | ✔ Program.cs:26, CollectorHost.cs:58-63 | `RequestAdditionalTime(60000)`; RequestStop tất cả trước, Join với **tổng** hạn 20 s; StopWriter 25 s |
| A2.2 | `Stop()` bỏ sót runner trong `_stopping` | ? | Gộp `_stopping` vào danh sách dừng |
| A2.3 | `Sync()` Join 10 s/máy bên trong `lock(_runners)` → sửa mẫu máy dùng chung làm Supervisor treo lâu | ? | Gói sau: Join ngoài lock |
| A2.4 | Nạp lại cấu hình vẫn gọi `EnqueueAlarmEnd` → cắt đôi cảnh báo đang mở | ✔ MachineRunner.cs:148 | Chỉ gọi khi `!_handedOver` |
| A2.5 | Thoát `Loop()` không `CommFlush()` → mất CommStat phút cuối | ? | Gọi `CommFlush()` khi thoát |
| A2.6 | `TakeOver` không chép `_emgShots/_emgSinceShot/_doorSince/_paramsJson/_setLast` → máy bán tự động dễ báo Alarm nhầm sau khi sửa cấu hình; ParamsJson = NULL tới shot kế | ✔ MachineRunner.cs:100-106 | Gói 3: chép thêm các trường này |
| A2.7 | "Mất mốc ShotCount sau một lần cấu hình lỗi" | ✘ | `LoadLive` chạy **trước** `CreateDriver` nên mốc đã nạp – không cần sửa |

### A3. Nhận diện shot / trạng thái (MachineRunner.cs)

| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| A3.1 | Sumitomo/EM63 không gán `SlowRefreshed` (mặc định `true`) → debounce 2 lần đọc vô tác dụng | ✔ Common.cs:53 | Thấp – dữ liệu theo shot vốn ổn định. Gán `SlowRefreshed` = "có shot mới" trong 2 driver |
| A3.2 | FANUC EMERGENCY + alarm thật khi `_readAlarmMsg = false` → alarm thật bị nuốt | ? | Gói 3: chỉ coi `emgOnly` khi chắc không có alarm khác |
| A3.3 | `_emgSinceShot` không có hạn | ? | Gói 3: hết hạn sau N phút |
| A3.4 | Đóng cửa khi đang Idle "MỞ CỬA" → `_alarmText = null` mất chữ trước shot | ? | Thấp |
| A3.5 | Lỗi dừng máy thật hiển thị Đỏ trễ 30–120 s vì `alarmStops = Alarm && !producing` | ~ | Cần anh Sơn quyết: có đọc cờ aut/run ODBST không |
| A3.6 | Modbus Edge: máy mới mất shot đầu; bộ đếm về đúng 0 báo Warn giả | ✔ (vặt) | Gộp khi tiện |

### A4. Driver

| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| A4.1 | Sumitomo 8504 `ReadFrame(s, 0, true)` chờ vô hạn, không KeepAlive → mỗi lần máy mất nguồn rò 1 socket + 1 luồng | ✔ SumitomoDriver.cs:605 | Gói 2: KeepAlive + ReceiveTimeout; Station quản lý cả 8504/8505, đóng socket cũ khi máy nối lại |
| A4.2 | 8505: luồng cũ half-open vẫn sống, tranh `PushPending` | ? | Gói 2: cùng cách A4.1 |
| A4.3 | `SumitomoServer` không có `Stop()`, vẫn Ack shot khi dịch vụ đang dừng → mất shot | ? | Gói 2: thêm Stop(), ngừng Ack trước khi dừng runner |
| A4.4 | Ack ngay vào RAM nhưng chỉ lấy 1 shot/giây → 600 shot bù mất 10 phút; restart lúc đó mất shot | ? | Gói 2: lấy nhiều shot / chu kỳ |
| A4.5 | Shot bù gán `At = DateTime.Now` thay vì timestamp máy (offset 0x1A) | ? | Gói 2: parse giờ máy, kiểm lệch đồng hồ |
| A4.6 | `Configure` khóa `_pollMs`/port theo máy đầu; `drainExtra` có thể nuốt khung kế | ? | Gói 2 |
| A4.7 | ModbusIo: rò TcpClient khi bị từ chối kết nối; không kiểm MBAP (TID/Unit/FC); `_wrap16` mất khi nạp lại cấu hình | ? | Gói 3 (ảnh hưởng 7 máy Moxa mới) |
| A4.8 | EM63: `ExecuteJob` ngủ 30 s không xét cờ dừng; `Disconnect` gọi `STOPREP` → treo thêm 30 s; File.Move không retry | ? | Gói 3 |

### A5. Bảo trì / hiệu năng (thấp)
Trùng `<Compile Include="Core\SysSettings.cs">` trong csproj; thiếu `MiniJson.Bool`; `MiniJson` `\uXXXX` không kiểm độ dài; `SumitomoItems.txt` không ghi qua `.tmp`; `Log.Write` mở/đóng file mỗi dòng; dùng `DateTime.Now` đo khoảng thời gian (nên `Stopwatch`); MERGE ParamCurrent 30 s dù không đổi. → Gộp dần vào các gói khác.

---

## PHẦN B – SQL / Grafana

> Lưu ý: báo cáo gốc lấy trần **10 GB** – sai. Máy chủ dùng **SQL Server 2025 Express, trần 50 GB/DB**; ước tính cân bằng 2 năm ~3,5–5,4 GB. Rủi ro dung lượng **thấp**; vẫn nên vá các lỗ dọn dữ liệu.

### B1. Cài đặt

| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| B1.1 | `THU_TU_CAI_DAT.txt` sót **44–48** (Sumitomo, gồm 48_SumitomoTenFanuc 92 tag) → máy chủ mới chỉ có mẫu Sumitomo sơ khai của 38 | ✔ | Thêm 44–48 đúng thứ tự (kiểm idempotent trước) |
| B1.2 | `50_SuaTrangThaiPinThap.sql` (sửa lịch sử 1 lần) chưa ghi chú ở dòng 8 | ✔ | Thêm vào ghi chú "chạy riêng" |
| B1.3 | `usp_PurgeOldData` chỉ chạy nhờ Task Scheduler (`backup_database.bat`) hoặc sao lưu Web (mặc định tắt) | ~ | Kiểm trong `CAI_DAT_MAY_CHU_MOI.bat` có tạo task; thêm cảnh báo trên trang Hệ thống khi lần dọn cuối > 2 ngày |

### B2. Grafana – lệch múi giờ

| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| B2.1 | `06-truyen-thong.json` dùng thẳng `$__timeFilter(At/StartTime)`, `At AS time` không qua `fn_ToUtc` – trong khi `CommStat.At` ghi giờ VN → mất 7 giờ mới nhất, trục lệch +7 h | ✔ (0 lần dùng fn_ToUtc) – cần xem trên Grafana 3099 | Sửa theo mẫu `02-oee.json`: lọc `At BETWEEN fn_ToLocal($__timeFrom()) AND fn_ToLocal($__timeTo())`, `fn_ToUtc(At) AS time` |
| B2.2 | `04-check-sheet.json` cùng lỗi (`FilledAt`, `DoneAt`) | ✔ | Như B2.1 |
| B2.3 | `01-tong-quan-xuong.json` panel "Máy chưa nhập lý do dừng" cứng 300 s, không theo luật dừng hiện tại (15 phút, gộp qua đoạn chạy < 120 s, dtIncludeOffline) | ? | Dùng chung view/luật của 56_LyDoDungTuDong |
| B2.4 | OEE xưởng dùng `ISNULL(P,1)` → P NULL thành 100 % ở cấp xưởng, còn cấp máy OEE NULL | ? | Thống nhất 1 công thức (xem B3.1) |

### B3. Nghiệp vụ OEE – **anh Sơn đã quyết 03/12/2026**
- B3.1 → **(a)** tính P chỉ trên shot có khuôn (shot thiếu khuôn vẫn tính sản lượng).
- B3.2 → **(a)** ngày nghỉ tăng ca: kế hoạch = các giờ có chạy, OeeShift khớp ShotHour.
- B3.3 → thống nhất theo ShotHour. B2.4 (`ISNULL(P,1)` cấp xưởng) sửa theo sau khi B3.1 xong.


| Mã | Vấn đề | KT | Lựa chọn |
|---|---|---|---|
| B3.1 | Chỉ 1 shot chưa có khuôn (chạy thử trước khi bấm Lắp khuôn) → `StdRunSec = NULL` → P và OEE NULL **cả ca** (cả `usp_CalcShotHour`) | ✔ 63:190, 207 | (a) Tính P chỉ trên shot có khuôn, bỏ shot thiếu khuôn khỏi cả tử và mẫu · (b) Bỏ qua nếu shot thiếu khuôn ≤ 20 shot hoặc ≤ 5 % · (c) Giữ nguyên |
| B3.2 | Tăng ca lẻ Chủ nhật: OeeShift tính PlannedSec cả ca 12 h (A 16,7 %), ShotHour chỉ tính giờ có chạy (A 100 %) | ? | (a) OeeShift tính theo giờ có chạy giống ShotHour · (b) ShotHour theo ca giống OeeShift |
| B3.3 | `usp_CalcOee` lọc `Enabled = 1`, `usp_CalcShotHour` thì không → tắt máy giữa ca bị lệch | ? | Thống nhất như ShotHour |

### B4. Lý do dừng (usp_InheritStopReason – 52)

| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| B4.1 | `LEFT(UpdatedBy + ' (tự nối)', 50)` cắt cụt đuôi khi tên dài > 41 ký tự → lần sau coi là gốc tay | ✔ 52:138 | `LEFT(UpdatedBy, 41) + N' (tự nối)'` |
| B4.2 | Dừng liên tục > `@MaxSpanDays` (30) thì gốc tay rơi khỏi cửa sổ → đứt chuỗi | ~ (hiếm) | Lấy mốc gốc = dòng gần nhất có lý do (kể cả tự nối) trước cửa sổ |

### B5. Dọn dữ liệu / dung lượng

| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| B5.1 | Tỉa `Shot.Params` chỉ quét cửa sổ `[pcut-30 ngày, pcut)` → job dừng > 30 ngày hoặc giảm `keepShotParamsDays` thì phần cũ không bao giờ được tỉa | ✔ 64:48 | Bỏ cận dưới cố định: cận dưới = Ts nhỏ nhất còn Params (theo máy), chia lô theo tháng |
| B5.2 | `DELETE TOP … WHERE Ts < @cut` trên `Sample` (CX MachineId,Ts), `StatusEvent`, `AlarmLog` → quét cả bảng vào buffer pool | ✔ 64:73, 82, 90 | Xóa theo từng máy (`MachineId = @m AND Ts < @cut` = seek), không cần index mới |
| B5.3 | Chưa có chính sách dọn: `DowntimeReasonLog`, `ParamChange`, `MoldCondition*`, Check sheet (`Cs*`, ảnh nháp `Attached = 0`), `Notification` chưa resolve | ✔ | Thêm số ngày giữ trong `SysSettings` + dọn trong `usp_PurgeOldData`; xóa ảnh nháp > 1 ngày |
| B5.4 | Bảng hạng 2 chưa nén PAGE (StatusEvent, ShotHour, Notification, NotificationUser, ParamChange, MoldConditionValue, Cs*) | ✔ | Thấp – làm khi tiện |
| B5.5 | `CollectorLog`, `CommStat` xóa 1 lệnh không chia lô | ? | Chia lô TOP |

### B6. Hiệu năng truy vấn

| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| B6.1 | `/api/overview` lấy `ItemShots` (OUTER APPLY SUM Shot từ ItemStart) cho mọi máy mỗi lần làm mới | ~ – vẫn dùng ở khung chi tiết máy (app.js:1573) | Bỏ khỏi danh sách tổng quan, lấy riêng khi mở chi tiết máy |
| B6.2 | Biến cục bộ `@minStart/@maxEnd` trong CalcOee/CalcShotHour → ước lượng sai | ~ | `OPTION (RECOMPILE)` cho câu đọc Shot/StatusEvent |
| B6.3 | OUTER APPLY TOP 1 MoldChange cho từng shot | ~ | Dựng bảng tạm khoảng khuôn rồi join |
| B6.4 | `vw_PlanProgress` dùng `UPPER(LTRIM(RTRIM(Item)))` không SARGable; `vw_Cs*Flat` OPENJSON từng dòng | ~ | Thấp – khi dữ liệu lớn |
| B6.5 | MES và MES_THU chung instance (1,4 GB RAM) | ✔ | Tắt MES_THU (OFFLINE / AUTO_CLOSE) khi không thử |

### B7. 99_SelfTest.sql – độ phủ
Chưa có: `usp_CalcShotHour` + đối chiếu tổng với OeeShift; chặn tính lại ngày đã dọn (63); `usp_PurgeOldData` (giữ 1 StatusEvent cuối/máy, tỉa Params không đổi COUNT/SUM ShotDelta); thay/tháo khuôn giữa ca; `vw_MoldShotStatus` + 65; `fn_PlanShiftProgress` (khuôn chung, MachineItemRun, PoOnly); Check sheet.
→ Mỗi gói SQL thêm test của chính phần mình sửa. **Chỉ chạy SelfTest trên MES_THU** (dòng 23/140 `UPDATE dbo.Shift` không WHERE giữ khóa X tới ROLLBACK).

---

## PHẦN C – Kế hoạch gói

| Gói | Nội dung | Rủi ro | Trạng thái |
|---|---|---|---|
| C1 – Collector an toàn ghi DB | A1.1, A1.2, A1.3, A1.5, A2.1, A2.2, A2.4, A2.5, trùng csproj | Thấp | ☑ Cài 03/12 23:20 (bb3d8a7) |
| C2 – Sumitomo | A4.1–A4.6 | Vừa – thử trên máy Sumitomo thật | ☑ Cài 03/12 23:43 (e733d1f). A4.6 drainExtra giữ nguyên (thiếu đặc tả). Chưa thử trên Sumitomo thật – theo dõi log |
| C3 – Nạp lại cấu hình + Modbus/EM63 | A2.3, A2.6, A3.2, A3.3, A4.7, A4.8 | Vừa | ☑ Cài 03/12 23:43 (e733d1f). 7 máy Moxa chưa kết nối được :502 (có từ trước) – chưa kiểm MBAP trên module thật |
| S1 – SQL cài đặt + dọn dữ liệu | B1.1, B1.2, B4.1, B5.1, B5.2, B5.3, B5.5 + test | Thấp–vừa (sửa SP dọn) | ☑ Cài 03/12 23:31 (bfc92e7), thêm mốc dbo.PurgeMark |
| S2 – Grafana múi giờ | B2.1–B2.4 | Thấp (Grafana provisioning = sửa production ngay, thử trước ở 3099) | ☑ B2.1, B2.2 + cột giờ bảng 02/03/04/06 (03/12); B2.3 đồng bộ qua `vw_DowntimePending24h` (04/12, gói 04f). B2.4 không cần (P NULL nay hiếm) |
| S3 – Nghiệp vụ OEE | B3.1–B3.3 | Cần anh Sơn quyết | ☑ Cài 03/12 23:31 (bfc92e7), tính lại 14 ngày |
| S4 – Hiệu năng | B6.1–B6.3, B5.4 | Thấp | ☑ Cài 03/12 23:47 (d3d0089): CalcOee ~2,4 lần nhanh; B6.1 hoàn thành cùng gói 04e (04/12), B6.4 bỏ (rủi ro) |
| S5 – SelfTest | B7 | Không | ☑ 03/12 (d3d0089) + bổ sung Check sheet & vw_DowntimePending24h (04/12, gói 04f) |
| B1 (bổ sung SQL) | B4.2 + applock `CalcOee` trong `usp_CalcOee`/`usp_CalcShotHour` | Thấp | ☑ Cài 04/12 09:35 (2026-12-04b, `ed92607`) |
| C4 – Tối ưu sâu Collector | A1.4 (chống trùng COMMIT), A1.6 (gộp Live/ParamCurrent theo máy), A1.7 (giảm áp CollectorLog) | Thấp–vừa (dừng dịch vụ Collector ~3s khi cài) | ☑ Cài 04/12 10:34 (2026-12-04g) |
| Sau | Journal ra đĩa khi dừng lúc SQL lỗi, A3.5 | Cần duyệt | ☐ |

---

## PHẦN D – MesWeb (C# backend) – rà soát bổ sung 03/12/2026

### D1. Khai báo trùng
| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| D1.1 | `MesWeb.csproj` trùng `SystemSettings.cs`, `SysSettings.cs`; `Program.cs:61-62` gọi `SystemApi.Register` 2 lần → nhân đôi route /api/system/* | ✔ | Xóa dòng trùng |
| D1.2 | `isStandalone()` định nghĩa 2 lần trong app.js (718, 7554) | ✔ | Xóa bản sau |

### D2. Phân quyền & bảo mật – ưu tiên cao
| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| D2.1 | `Access.RouteMap` sót `/api/runitem` (Tiến độ SX), `/api/moldcounter/*` (gồm `ocr` tốn tiền Gemini, `photo/{id}`), `/api/molds/ocr-config`, `/api/overview/plan` → tắt trang / phân quyền theo người không có tác dụng | ✔ Access.cs:53-75 | Thêm map: runitem→progress, moldcounter→moldshot, molds/ocr-→catalog, overview/plan→overview |
| D2.2 | Tiền tố `StartsWith` không có `/` cuối (`/api/oee`, `/api/moldshot`, `/api/downtime`…) → route mới cùng tiền tố khớp nhầm | ✔ | Khớp theo đoạn (bằng đúng hoặc ký tự kế tiếp là `/`) |
| D2.3 | Route thuộc trang chỉ xét bảng Phân quyền, bỏ `MinRole` – có chủ ý, nhưng thao tác quản lý trong trang (CsAction take/done…) không kiểm lại | ~ | Giữ thiết kế; thêm kiểm tay ở thao tác quản lý |
| D2.4 | OCR `local_cmd`: Admin web sửa `moldOcrEndpoint` = lệnh `cmd.exe` chạy quyền LocalSystem | ✔ | Lệnh chỉ đọc từ file cấu hình trên máy chủ, web chỉ bật/tắt |
| D2.5 | Lỗi 500 trả nguyên `ex.Message` (SQL, đường dẫn) ra trình duyệt | ✔ WebServer.cs:279-285 | Câu chung + mã tra log |
| D2.6 | Đăng ký Web Push nhận mọi URL https → máy chủ POST tới địa chỉ tùy ý (SSRF mù) | ✔ Notify.cs:270 | Chỉ nhận host dịch vụ push (fcm.googleapis.com, *.push.apple.com, *.push.services.mozilla.com, *.notify.windows.com) |
| D2.7 | `int.Parse` không kiểm → 500 thay 400 (~25 chỗ) | ? | Helper trả 400 |

### D3. Toàn vẹn dữ liệu – ưu tiên cao
| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| D3.1 | Lắp khuôn: kiểm "khuôn đang ở máy khác" bằng SELECT rời ngoài transaction → bấm đúp / 2 người → 1 khuôn lắp 2 máy | ? | `sp_getapplock` theo khuôn + transaction |
| D3.2 | Add/DeleteMoldChange ghi nhiều bảng không transaction | ? | Helper `Sql.Tx`, gói MoldChange + MoldCounter + CloseMissing |
| D3.3 | Thêm/xóa MoldChange lùi giờ, sửa Cavity/StdCycleSec không tính lại OEE/ShotHour | ? | Tính lại nền cho khoảng ngày bị ảnh hưởng |
| D3.4 | SetReason: ghi DowntimeReasonLog trước UPDATE StatusEvent, không transaction | ? | Gói transaction |
| D3.5 | Nhập lỗi song song vượt sản lượng ca; Setup tạo 2 Admin; MAX(Ver)+1; KHSX đồng bộ nửa vời; MachineItemRun SELECT-rồi-INSERT | ? | `Sql.Tx` + UPDLOCK/applock từng chỗ |
| D3.6 | Tính lại OEE trên luồng HTTP (93 ngày, timeout 60 s), nuốt lỗi, không điều phối với ShotHourApi.Tick | ? | Hàng đợi nền 1 luồng + `sp_getapplock` |

### D4. Luồng / hiệu năng
| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| D4.1 | GET có tác dụng phụ nặng: `/api/shothour` chạy usp_CalcShotHour ≤ 31 ngày; `/api/downtime/groups|unassigned|pending` chạy InheritStopReason + RecalcOee + DowntimeAuto (gọi từ badge menu); `/api/checksheet/templates` dọn file | ? | GET chỉ đọc; để timer nền làm; "tính lại ngay" = nút POST |
| D4.2 | Không giới hạn việc nặng đồng thời (OCR, Excel, tính lại) → cạn ThreadPool, đơ /api/overview | ✔ WebServer.cs:154 | `SemaphoreSlim` theo nhóm, quá hàng trả 429 "đang bận" |
| D4.3 | Gọi SQL trong lock toàn cục (OcrQuota, Access, WorkCalendar, SysSettings); PlanApi timer dùng lock chặn | ? | Ghi ngoài lock; PlanApi dùng `Interlocked` |
| D4.4 | Session sửa không khóa; RememberTokens.Restore song song tạo 6–8 phiên + Audit trùng | ? | Chỉ request thắng UPDATE tạo phiên |
| D4.5 | Cache static không lock (nhiều file) | ~ | Thấp – `volatile` / thay cả đối tượng |
| D4.6 | OnStop không dừng 10 timer + luồng Backup; `p.Kill()` không diệt tiến trình con | ? | Dispose timer; `taskkill /T /F` |
| D4.7 | Notify: Giờ yên lặng → bản tin đầu sau 06:00 gắn "(Nhắc lại)", gửi dư 1 lần; WebPush tuần tự 15 s/thiết bị | ? | Sửa điều kiện Repeat khi SendCount = 0; gửi song song, timeout 5 s |
| D4.8 | Nuốt lỗi: WorkCalendar mất ngày nghỉ khi câu 2 lỗi; NeedRead = 0 âm thầm; Sql.Audit im lặng | ? | Không gán snapshot thiếu; ghi log |
| D4.9 | OCR thử key × model giữ luồng nhiều phút; WinOcr mở powershell mỗi lần | ? | Tổng hạn 90 s / lần OCR |

---

## PHẦN E – Giao diện web (app.js, sw.js) & công cụ kiểm thử

### E1. PWA / service worker – ưu tiên cao (điện thoại Wi-Fi yếu)
| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| E1.1 | Mất mạng: mọi file tĩnh chưa cache trả về `index.html` (200) → Hướng dẫn trắng | ✔ sw.js:19 | Chỉ trả index.html khi `request.mode === 'navigate'` |
| E1.2 | Network-first không hạn giờ → Wi-Fi yếu treo trắng 30–60 s | ✔ | Hạn 4 s rồi dùng cache, cập nhật nền |
| E1.3 | Cache phình (huongdan.html 4 MB…) | ✔ sw.js:16 | Chỉ lưu file trong SHELL |
| E1.4 | Lệch JS/CSS cũ–mới (không `?v=`, CACHE cố định v3) | ✔ | DongGoi tự gắn mã băm vào index.html + tên CACHE |
| E1.5 | `openWindow('/' + go)` → `//#x` | ✔ sw.js:39 | Chuẩn hóa url |

### E2. Mất dữ liệu nhập dưới xưởng – ưu tiên cao
| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| E2.1 | Ảnh Check sheet chụp lúc mất mạng (`v.local`) không được lưu nháp, dù báo "sẽ gửi khi có mạng" | ✔ app.js:8585 | Lưu `v.local` vào IndexedDB cùng nháp |
| E2.2 | Hàng đợi gửi bù Check sheet chỉ chạy khi đang ở #checksheet | ? | Đưa lên shell, hiện số phiếu chờ gửi cạnh chuông |
| E2.3 | Bấm Lưu treo 60–180 s rồi mới lưu ngoại tuyến | ? | Ghi hàng đợi TRƯỚC, gửi sau |
| E2.4 | Lắp khuôn / kiểm shot / nhập lỗi không có hàng đợi ngoại tuyến | ? | Gói sau, dùng chung E2.2 |
| E2.5 | `numInput` bôi đen hết khi chạm → sửa 1 chữ số giữa dãy 7 số bị xóa cả | ? | Cần anh Sơn quyết |

### E3. Gọi API chồng / rò rỉ
| Mã | Vấn đề | KT | Phương án |
|---|---|---|---|
| E3.1 | Tổng quan setInterval 10 s không chặn chồng; Wi-Fi yếu dồn request, kết quả cũ ghi đè | ? | `ctx.poll` |
| E3.2 | Tra cứu, Shot theo giờ, Thay đổi, Điều kiện, Check sheet tháng/báo cáo: đổi lọc nhanh → kết quả cũ ghi đè | ? | `ctx.api` (AbortController) |
| E3.3 | Đăng xuất không dừng `dtTimer/csTimer/bellTimer`, không xóa BADGE / `_csFlagsCache` (máy dùng chung) | ✔ app.js:1058 | Dọn đủ khi logout / 401 |
| E3.4 | Rò `resize` listener, `ResizeObserver`, `state.csTodo`/draftTimer khi rời trang | ? | Dọn trong cleanup |
| E3.5 | Overlay / camera không đóng khi đổi hash (Back Android, bấm thông báo); camera vẫn chạy | ? | stopPage đóng `.overlay/.camera`, `track.stop()` |
| E3.6 | 8 setInterval vẫn chạy khi khóa màn hình | ? | `ctx.poll` dừng khi `document.hidden` |

Hướng gốc: `PageContext` (~35 dòng) trong app.js – `ctx.api` / `ctx.poll` / `ctx.on`, tự dọn khi rời trang; chuyển dần Tổng quan, Check sheet, Tra cứu trước.

### E4. Kiến trúc app.js (9.334 dòng)
Chưa tách lớn. Làm E1.4 trước; sau cân nhắc tách `xlsx.js`/`admin.js` nạp lười như `loadJsQR()`.

### E5. Công cụ kiểm thử (CongCu)
| Mã | Vấn đề | Phương án |
|---|---|---|
| E5.1 | KiemTra.mjs 3 cỡ màn hình | Giữ – anh Sơn đã chốt 3 cỡ (02/12); báo cáo dựa chuẩn cũ |
| E5.2 | KiemTra.mjs cố định cổng CDP 9333 | `--remote-debugging-port=0` như ThuTay.mjs |
| E5.3 | KiemTraGiaoDien.js không bắt `unhandledrejection`; chờ cứng 2,5 s; cắt 6 lỗi | Bắt thêm; chờ theo fetch đang chạy |
| E5.4 | DongGoi.ps1 không đóng được sw.js, index.html, tabler-icons.json, jsQR.js, manifest | Thêm cờ `-Shell` |
| E5.5 | ChuTrinh: MSBuild cố định đường dẫn; không check sw.js; không chạy 99_SelfTest khi có SQL | vswhere; `node --check sw.js`; SelfTest MES_THU khi `-Sql` |
| E5.6 | MayChuThu chạy MesWeb.exe cũ nếu quên build | Cảnh báo khi .cs mới hơn exe |

---

## PHẦN F – Kế hoạch gói Web / UI

| Gói | Nội dung | Rủi ro | Trạng thái |
|---|---|---|---|
| W1 – Phân quyền & bảo mật | D1.1, D2.1, D2.2, D2.4, D2.5, D2.6 | Thấp–vừa (kiểm bảng Phân quyền) | ☑ Cài 03/12 23:51 (5791487) |
| W2 – Toàn vẹn khuôn & lý do dừng | D3.1–D3.4, D3.6 (+ `Sql.Tx`) | Vừa | ☑ Cài 03/12 23:51 (5791487) |
| W3 – GET chỉ đọc + giới hạn việc nặng | D4.1, D4.2, D4.3, D4.6, D4.7 | Vừa | ☑ Cài 03/12 23:51 (5791487) |
| U1 – PWA + chống mất dữ liệu xưởng | E1.1–E1.5, E2.1–E2.3, E3.3 | Vừa (thử điện thoại thật) | ☑ Cài 04/12 09:31 (2026-12-04a) |
| U2 – PageContext | E3.1, E3.2, E3.4–E3.6, D1.2 | Vừa (kiểm toàn bộ trang) | ☑ Cài 04/12 09:31 (2026-12-04a) |
| T1 – Công cụ | E5.2–E5.6 | Thấp | ☑ 03/12 (E5.4 làm trong U1) |
| B2–B3 + 04e (Web bổ sung) | D2.3, D2.7, D3.5, D4.4, D4.8, D4.9, B6.1, stream file lớn, chống zip bomb | Thấp | ☑ Cài 04/12 (2026-12-04c, 04d, 04e) |
| Sau | D4.5, E2.4, E2.5, E4 | Cần duyệt | ☐ |

**Ghi nhận sau review W1–W3 (03/12):** Collector gọi `usp_CalcOee` (Core/Db.cs:127) không qua applock `CalcOee` của MesWeb → vẫn có thể chạy trùng. Hướng sửa sau: đặt `sp_getapplock` ngay trong `usp_CalcOee`/`usp_CalcShotHour` (applock tái nhập được cho cùng phiên). Production đang dùng OCR `gemini`, không dùng `local_cmd`.

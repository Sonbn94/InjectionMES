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
| C1 – Collector an toàn ghi DB | A1.1, A1.2, A1.3, A1.5, A2.1, A2.2, A2.4, A2.5, trùng csproj | Thấp | ◐ Đã sửa + build 0 lỗi, Claude review đạt (03/12) – chờ duyệt cài. Chưa thử dừng dịch vụ khi SQL lỗi |
| C2 – Sumitomo | A4.1–A4.6 | Vừa – thử trên máy Sumitomo thật | ☐ |
| C3 – Nạp lại cấu hình + Modbus/EM63 | A2.3, A2.6, A3.2, A3.3, A4.7, A4.8 | Vừa | ☐ |
| S1 – SQL cài đặt + dọn dữ liệu | B1.1, B1.2, B4.1, B5.1, B5.2, B5.3, B5.5 + test | Thấp–vừa (sửa SP dọn) | ☐ |
| S2 – Grafana múi giờ | B2.1–B2.4 | Thấp (Grafana provisioning = sửa production ngay, thử trước ở 3099) | ☐ |
| S3 – Nghiệp vụ OEE | B3.1–B3.3 | Cần anh Sơn quyết | ☐ |
| S4 – Hiệu năng | B6.1–B6.3, B5.4 | Thấp | ☐ |
| S5 – SelfTest | B7 | Không | ☐ |
| Sau | A1.4 chống trùng khi COMMIT, A1.6, journal đĩa, A3.5 | Cần duyệt | ☐ |

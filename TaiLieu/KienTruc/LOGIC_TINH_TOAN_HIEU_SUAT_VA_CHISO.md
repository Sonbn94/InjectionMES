# TỔNG HỢP LOGIC TÍNH TOÁN HIỆU SUẤT & CÁC CHỈ SỐ – InjectionMES

> **Cập nhật theo mã nguồn Production:** `07/12/2026` (gói `2026-12-07b`).  
> Tài liệu dùng để đối chiếu, kiểm tra và điều chỉnh các công thức tính toán nghiệp vụ. Mọi thông số có ghi `Khóa cài đặt` đều chỉnh trực tiếp được tại **Hệ thống → Cài đặt hệ thống** (không cần sửa code).

---

## 1. Trạng thái máy, Mở cửa lấy hàng & Bù shot (`InjectionCollector`)

*Nguồn: `src\InjectionCollector\Core\MachineRunner.cs`, `SysSettings.cs`*

### 1.1. 4 trạng thái chuẩn của máy (`dbo.StatusEvent.Status`)
| Mã | Trạng thái | Điều kiện xác định |
|---:|---|---|
| `1` | **Đang chạy (Run)** | Có shot mới trong cửa sổ chạy, hoặc mở cửa lấy hàng ≤ ngưỡng cho phép |
| `2` | **Dừng (Idle)** | Quá cửa sổ chạy mà không ra shot mới (và không có báo lỗi PLC) |
| `3` | **Lỗi (Alarm)** | PLC báo lỗi / `EMERGENCY` kéo dài vượt ngưỡng mở cửa lấy hàng |
| `0` | **Mất kết nối (Offline)** | Không đọc được PLC hoặc dịch vụ Collector ngừng > `offlineOnStopSec` (`120s`) |

### 1.2. Cửa sổ Chạy / Dừng (tránh nhấp nháy)
- **Khi khuôn đã có chu kỳ chuẩn (`StdCycleSec`):**
  $$\text{Cửa sổ Chạy} = \max\Big(\text{runWindowFactor} \times \text{StdCycleSec},\; \text{runWindowMinSec}\Big)$$
  - Mặc định: `runWindowFactor = 2`, `runWindowMinSec = 30 giây`.
  - Quá khoảng này không có shot → máy chuyển sang **Dừng (`2`)** và **lùi mốc bắt đầu dừng về `thời điểm shot cuối + 1 chu kỳ`** để không ăn gian thời gian chạy.
- **Khi khuôn chưa có chu kỳ chuẩn:** dùng `runWindowNoStdSec = 120 giây`.

### 1.3. Máy bán tự động mở cửa lấy hàng bằng tay
- Nếu máy bật chế độ mở cửa (hoặc tự nhận diện khi có ≥ `doorLikeCount = 5` lần `EMERGENCY` rồi ra shot trong `doorLikeHours = 2 giờ`):
  - Mở cửa ≤ `doorMaxCycles × StdCycleSec` (mặc định `1 × chu kỳ`; khuôn chưa có chuẩn dùng `doorNoStdSec = 60s`) → **vẫn tính Đang chạy (`1`)**.
  - Mở cửa lâu hơn → cả lần mở cửa tính **Dừng `"MỞ CỬA"`**.

### 1.4. Kiểm tra nhảy bộ đếm & Bù shot sau mất kết nối
- Giữa 2 lần đọc bình thường: nếu bộ đếm nhảy > `maxShotJump = 500 shot` (không đủ điều kiện bù) → coi là **reset bộ đếm**, không cộng sản lượng.
- Khi nối lại sau mất kết nối: nếu bộ đếm tăng ≤ `recoverMaxShots = 20.000 shot` **và** không vượt quá giới hạn vật lý $\dfrac{\text{Thời gian mất KN}}{\text{recoverMinCycleFactor} \times \text{StdCycleSec}}$ (`recoverMinCycleFactor = 0,8`) → **tự động bù shot**.

---

## 2. OEE theo ca: HS thời gian · HS tính năng · Chất lượng · HS tổng hợp

*Nguồn: `Database\78_BatMaySomSauDemNghi.sql` (`dbo.usp_CalcOeeShift`), `src\MesWeb\wwwroot\app.js` (`groupOeeByShift`)*

### 2.1. Phân rã thời gian 1 ca (`12 giờ = 43.200 giây`)
- **Ca ngày (Ca 1):** `08:00 → 20:00` cùng ngày.
- **Ca đêm (Ca 2):** `20:00 → 08:00` sáng hôm sau.
- `ElapsedSec`: tổng số giây đã trôi qua của ca (tối đa `43.200s`).
- `BreakSec`: tổng giây nghỉ cố định trong `dbo.ShiftBreak` (hiện xưởng để `0`).
- `PlannedStopSec`: tổng giây các đoạn dừng (`Status ∈ {0, 2, 3}`) có lý do **`IsPlanned = 1`** (không trừ trùng với `BreakSec`).
- **Thời gian có KHSX (`PlannedSec`):**
  $$\text{PlannedSec} = \max\Big(0,\; \text{ElapsedSec} - \text{BreakSec} - \text{PlannedStopSec}\Big)$$
- **Bỏ máy không KHSX và không chạy (`IsActivePlan`, SQL 108, công tắc `oeeSkipNoPlan` mặc định bật):** ở ca làm việc, máy chỉ được tính OEE (`IsActivePlan = 1`) khi **có KHSX trong ca đó** (`dbo.fn_MachineHasShiftPlan`: khuôn đang lắp lúc đầu ca có `PlanShift.PlanQty > 0`), **hoặc** không có KHSX nhưng chạy **đủ cả hai ngưỡng** `Shots >= oeeNoPlanMinShots` (mặc định 100 shot) và `RunSec >= oeeNoPlanMinMin` phút (mặc định 30 phút) – SQL 114, 15/12/2026: không KHSX mà chạy ít hơn 1 trong 2 ngưỡng = chạy thử (thử khuôn / R&D), không tính OEE; ngưỡng = 0 thì bỏ qua ngưỡng đó, cả hai = 0 thì như luật 108 cũ (`RunSec > 0` hoặc `Shots > 0` là tính). Máy không thỏa (không KHSX và không chạy) → `IsActivePlan = 0`: `PlannedSec = 0`, `PlannedStopSec = ElapsedSec - BreakSec` (như ca nghỉ), **`OEE = NULL`**, không còn bị tính `0%` kéo tụt OEE chung của ca. Tắt công tắc (`oeeSkipNoPlan = false` ở Quản trị → Cấu hình) = trở lại luật cũ (mọi máy ca làm việc đều có `PlannedSec`). Ví dụ A-01: không có KHSX ca đó và dừng suốt ca → OEE trống (trước đây `0%`); nếu có KHSX mà dừng cả ca vẫn `0%`.
- **Bỏ thời gian sau khi xong PO tuần (SQL 110, `oeeSkipPoDone` mặc định bật):** ở ca làm việc (`IsWorking = 1`), xét mục tiêu tuần (Thứ 7 → Thứ 6) của từng mã là `PlanWeekPo.PoQty` (> 0) hoặc tổng `PlanShift.PlanQty` tuần đó nếu chưa có PO; lũy kế sản lượng theo đúng logic chia shot 4 nhánh của `dbo.fn_PlanShiftProgress` từ đầu ca đầu tiên của tuần qua mọi máy đến khi đạt mục tiêu (`ItemDoneAt`). Khuôn đang lắp được coi là xong PO tại `MoldDoneAt = max(ItemDoneAt)` khi **tất cả** mã của khuôn thuộc mục tiêu tuần đều đã đạt (khuôn rỗng hoặc còn mã chưa đạt thì không áp). Nếu đầu ca lắp khuôn có `MoldDoneAt <= ShiftStart` và cả ca không chạy (`RunSec = 0`, `Shots = 0` gồm `WuShots`) → `IsActivePlan = 0` (`OEE = NULL`); nếu đủ PO giữa ca hoặc có chạy thêm thì các khoảng đứng chưa tính `IsPlanned = 1` trong khoảng sau `MoldDoneAt` (trừ giờ nghỉ `#brk`) cộng vào `PlannedStopSec` nên không trừ OEE. Ví dụ: máy 16 khuôn 218 đủ PO trước ca và đứng cả ca → OEE trống; máy đủ PO lúc 11:00 rồi đứng đến hết ca → phần `11:00–20:00` (trừ giờ nghỉ) là dừng kế hoạch. Từ SQL 110, `dbo.usp_CalcOee` gọi thẳng `dbo.usp_CalcOeeShift` (trước đó các luật SQL 78/108 chưa có hiệu lực thật).

### 2.2. Công thức 4 chỉ số OEE (từng máy × từng ca)
| Chỉ số | Công thức | Kẹp biên & Ngoại lệ |
|---|---|---|
| **Hiệu suất thời gian (`A`)** | $\dfrac{\text{RunSec}}{\text{PlannedSec}}$ | Kẹp tối đa `100%` (`1,0`). Nếu `PlannedSec = 0` → `NULL` (trống) |
| **Hiệu suất tính năng (`P`)** | $\dfrac{\text{StdRunSec}}{\text{RunSec}}$ | Với $\text{StdRunSec} = \sum(\text{ShotDelta} \times \text{StdCycleSec})$ (nội suy theo tỷ lệ nếu có shot thiếu khuôn). Kẹp tối đa `100%`. Nếu `RunSec = 0` → `NULL` |
| **Chất lượng (`Q`)** | $\dfrac{\text{TotalParts} - \min(\text{RejectParts}, \text{TotalParts})}{\text{TotalParts}}$ | `TotalParts = Σ(ShotDelta × Cavity)`. Nếu `TotalParts = 0` → `NULL` (mặc định tính là `1` trong OEE) |
| **Hiệu suất tổng hợp (`OEE`)** | $A \times P \times Q$ | Nếu `PlannedSec = 0` → **`NULL` (trống)**; nếu `PlannedSec > 0` mà `RunSec = 0` → **`0%`** |

### 2.3. Công thức gộp nhiều máy / cả ca / nhiều ngày (trên Web `#oee`, `#overview`)
Cộng dồn **theo trọng số thời gian** (không lấy trung bình cộng đơn giản):
- $A_{\text{tổng}} = \min\!\left(1,\; \dfrac{\sum \text{RunSec}}{\sum \text{PlannedSec}}\right)$
- $P_{\text{tổng}} = \dfrac{\sum (P_i \times \text{RunSec}_i)}{\sum \text{RunSec}_i}$ *(chỉ tính trên các máy có `P` và `RunSec > 0`)*
- $Q_{\text{tổng}} = \dfrac{\sum \text{TotalParts} - \min(\sum \text{RejectParts}, \sum \text{TotalParts})}{\sum \text{TotalParts}}$
- $\text{OEE}_{\text{tổng}} = A_{\text{tổng}} \times P_{\text{tổng}} \times Q_{\text{tổng}}$

### 2.4. Quy tắc ngày nghỉ, Tăng ca lẻ & Bật máy sớm sau đêm nghỉ
- **Chủ nhật mặc định nghỉ:** Ca ngày CN (`sundayDayOff = true`) và Ca đêm CN (`sundayNightOff = true`) mặc định `IsWorking = 0` (trừ khi khai báo đi làm ở *Danh mục → Lịch sản xuất*). Ca đêm Thứ 7 (`20:00 T7 → 08:00 CN`) vẫn là ca làm việc.
- **Tự nhận diện tăng ca lẻ ngày nghỉ (`holidayAutoOvertime = true`):**
  - Trong ca nghỉ (`IsWorking = 0`), máy chỉ được tính OEE nếu đạt **cả 2 ngưỡng**: `RunSec ≥ holidayOtMinMin` (`15 phút`) **VÀ** `Shots ≥ holidayOtMinShots` (`20 shot`).
  - Khi đạt tăng ca lẻ: `PlannedSec` chỉ tính trên **các giờ thực sự có chạy ≥ `holidayOtHourMinMin` (`10 phút`) và có shot** (các giờ nghỉ còn lại tính vào `PlannedStopSec`, không bị kéo OEE về thấp).
  - Các máy không đạt ngưỡng: `PlannedSec = 0` → **`OEE = NULL` (trống)**.
- **Bật máy sớm trước ca sáng sau đêm nghỉ (`holidayWarmupHours = 3 giờ`, tức `05:00–08:00`):**
  - Nếu đêm trước là ca nghỉ (`IsOvernight = 1, IsWorking = 0`) kề ngay trước một ca ngày làm việc (`IsWorking = 1`), và máy **nghỉ hoàn toàn trước `05:00`** (`0 shot` trong `20:00–05:00`), chỉ chạy sớm trong `05:00–08:00`:
    1. **Ca đêm nghỉ:** `PlannedSec = 0`, `OEE = NULL`, `Shots = 0`, `TotalParts = 0` (không tính OEE tăng ca đêm nghỉ, không đếm trùng sản lượng).
    2. **Ca ngày kế tiếp:** cộng thêm `Shots` & `TotalParts` của khung bật sớm; **OEE (`A`, `P`, `OEE`) chỉ tính trong đúng khung ca ngày `08:00–20:00`** (bỏ qua phần thời gian chạy sớm trước `08:00`).

### 2.5. Ngưỡng tô màu OEE
- **Ngưỡng tô màu OEE:**
  - **Xanh (Đạt):** `≥ oeeGoodPct` (mặc định **`85%`**)
  - **Vàng (Cảnh báo):** từ `oeeWarnPct` (mặc định **`60%`**) đến dưới `85%`
  - **Đỏ (Kém):** `< 60%`
- **Chu kỳ tự tính lại OEE:** Collector chạy `usp_CalcOeeShift` cho hôm nay & hôm qua mỗi `oeeIntervalMin = 5 phút`; Web tính lại tức thì mỗi khi gán/sửa/xóa lý do dừng, nhập lỗi đúc hoặc đổi lịch sản xuất.

### 2.6. PO tuần & PO Sản xuất (15/12/2026)
- **Nguồn dữ liệu:** đọc từ sheet `"Lệnh SX"` trong file KHSX theo tiêu đề cột (không cố định chữ cột): `"PO WEEK SHORT"` → **PO tuần (`PoQty`, kế hoạch giao hàng)**; `"Sản xuất"` → **PO Sản xuất (`PoProdQty`, kế hoạch sản xuất)**. Anh Sơn chốt 15/12/2026: **PO SX thay PO tuần ở mọi chỗ tính và hiển thị tiến độ** (nhãn "PO SX"); `PoQty` chỉ còn được nhập, lưu (ẩn) và dùng cho lịch sử `PO_CHANGE`. File không có cột `"Sản xuất"` thì `PoProdQty = 0`.
- **Nơi đổi nguồn (giữ tên trường cũ):** `fn_PlanShiftProgress` (SQL 112) trả `PoWeek = NULLIF(PoProdQty, 0)` và tạo dòng PoOnly (C# tự chia KH ca) theo `PoProdQty > 0`; `PlanSnap` (`PlanNowSnap.PoWeek` → Grafana Andon / Sơ đồ, MES Agent) và `PlanNow` (`poWeek`, `wkPo` trên Tổng quan) đọc `PoProdQty`. Mã chỉ có PO tuần mà không có PO SX và không có KH ca thì không còn hiện ở tiến độ tuần.
- **Làm tròn & trùng mã:** `PoProdQty` làm tròn `Math.Round(v, MidpointRounding.AwayFromZero)` (âm hoặc không phải số → `0`). Khi 1 mã lặp nhiều dòng, lấy `max` từng trường riêng (`PoQty`, `PoProdQty`). Mã chỉ có `PoProdQty > 0` (`PoQty = 0`) vẫn được lưu vào `dbo.PlanWeekPo` và giữ dòng hiển thị tiến độ tuần.
- **PO SX quá nhỏ (16/12/2026):** lúc nhập KHSX, mã có tổng `PoProdQty` cả tuần `< poSxMinShiftPct`% × sản lượng 1 ca (`DayCapacity` "1 day working" ÷ 2):
  - **Không có dòng xếp máy trong tuần hiện tại (`PlanQty > 0` trong `[ws, ws+6]`):** đặt `PoProdQty = 0` (không tự chia KH, không vào tiến độ / Andon / mục tiêu luật OEE) cho tới lần nhập KHSX mới (`PoQty` không đổi).
  - **Có xếp máy ≥ 1 ca trong tuần hiện tại:** **giữ nguyên `PoProdQty`** (mã được giữ vẫn tính vào tổng PO SX và mốc luật OEE `oeeSkipPoDone` là PO SX thật) và gắn nhãn **`PO < ½ ca`** trên Tiến độ ngày (`PlanWeek.PoSmall`) và bảng Tiến độ theo mã hàng trên TV Andon (`TaoDashboardAndon.ps1`).
  - Mặc định `poSxMinShiftPct = 50%`, `0 = tắt`; `DayCapacity` không rõ thì không áp. Thông báo nhập ghi `bỏ N mã PO SX < x% ca` và `giữ K mã PO SX < x% ca có xếp máy` (khi `K > 0`).
- **Tỷ lệ hoàn thành & lịch sử:** `% PO SX` = SL đã SX tuần / PO SX (đối chiếu tỷ lệ thời gian tuần `WeekFrac`, cùng công thức % tuần trước đây). Không ghi lịch sử `PO_CHANGE` cho `PoProdQty`.
- **Luật OEE bỏ máy sau khi xong PO (`113_OeeTheoPoSx.sql` thay khối `#wk_target` của 110, `oeeSkipPoDone`):** mục tiêu tuần của mã = **PO SX (`PoProdQty`)**; mã không có PO SX thì so với tổng KHSX tuần. Áp dụng cho các lần tính OEE từ khi cài (Collector tính lại hôm nay & hôm qua).

---

## 3. Shot theo giờ & HS tổng hợp theo giờ (`A × P`)

*Nguồn: `src\MesWeb\ShotHour.cs`, `Database\70_ApplockOeeVaTuNoi.sql` (`usp_CalcShotHour`)*

- Chia 1 ngày sản xuất (`08:00` hôm nay → `08:00` hôm sau) thành **24 khung 1 giờ**.
- Trong mỗi giờ:
  - `Availability (A)` = `RunSec / PlannedSec`
  - `Performance (P)` = `StdRunSec / RunSec`
  - **HS tổng hợp giờ** = **`A × P`** *(chưa trừ Quality vì phế phẩm nhập theo ca, không nhập theo giờ)*.
- **Giờ trong ngày nghỉ:** chỉ tính `A × P` nếu giờ đó có shot và chạy ≥ `holidayOtHourMinMin = 10 phút`; dưới ngưỡng đó ô để màu nền trung tính (không tô đỏ `0%`).

---

## 4. Lý do dừng máy: Gom nhóm, Tự động gán & Tác động OEE

*Nguồn: `Database\77_ChuanHoaNhomLyDoDung.sql`, `src\MesWeb\DowntimeAuto.cs`, `src\MesWeb\Api.cs`*

### 4.1. Danh mục 11 mã chuẩn & Tác động OEE
| Cụm | Mã (`Code`) | Tên hiển thị | `IsPlanned` | Tác động OEE |
|---|---|---|---:|---|
| 🟢 Có kế hoạch | `KHONGKH` | Không có KHSX / Nghỉ ca | `1` | **Không trừ OEE** |
| 🟢 Có kế hoạch | `BAOTRI` | Bảo trì định kỳ (PM) | `1` | **Không trừ OEE** |
| 🟢 Có kế hoạch | `THUKHUON` | Thử khuôn mới / Test R&D | `1` | **Không trừ OEE** |
| 🔴 Kỹ thuật & Khuôn | `MAYHONG` | Hỏng máy / Robot / Jig phụ trợ | `0` | **Trừ HS thời gian (`A`) & OEE** |
| 🔴 Kỹ thuật & Khuôn | `KHUON` | Sự cố khuôn / Vệ sinh / Gate | `0` | **Trừ HS thời gian (`A`) & OEE** |
| 🔴 Kỹ thuật & Khuôn | `KHUONKH` | Thay khuôn theo kế hoạch | `0` | **Trừ HS thời gian (`A`) & OEE** |
| 🔴 Kỹ thuật & Khuôn | `CHATLUONG` | Lỗi chất lượng / Chờ QC | `0` | **Trừ HS thời gian (`A`) & OEE** |
| 🟠 Vận hành & Khác | `VATLIEU` | Vật liệu / Nhựa / Linh kiện (SUS) | `0` | **Trừ HS thời gian (`A`) & OEE** |
| 🟠 Vận hành & Khác | `NHANSU` | Nhân sự / Thay máy / Giải lao | `0` | **Trừ HS thời gian (`A`) & OEE** |
| 🟠 Vận hành & Khác | `DUNGNGAN` | Dừng ngắn (tự động) | `0` | **Trừ HS thời gian (`A`) & OEE** |
| 🟠 Vận hành & Khác | `KHAC` | Lý do khác (ngoại lệ) | `0` | **Trừ HS thời gian (`A`) & OEE** |

### 4.2. Gộp lần dừng & Ngưỡng hỏi lý do
- Các đoạn dừng cách nhau bởi thời gian chạy `< runSec` (mặc định **`120 giây`**, chỉnh ở *Lý do dừng → Ngưỡng*) được **gộp thành 1 lần dừng**.
- Chỉ hỏi nhập lý do khi tổng thời gian dừng ≥ `minMinutes` (mặc định **`5 phút`**).
- Dừng sự cố (`IsPlanned = 0`, khác `DUNGNGAN`) kéo dài ≥ `dtDetailMinMinutes = 30 phút` (hoặc chọn `KHAC`): **bắt buộc chọn ≥ 1 chip cấp 2 hoặc nhập ghi chú ≥ 5 ký tự**.
- Lần dừng ≥ `15 phút`: **cấm chọn `DUNGNGAN`**.

### 4.3. Thứ tự ưu tiên 7 luật tự động gán (`DowntimeAuto.cs` – chạy mỗi 60 giây)
0. **Gỡ dừng ngắn:** nếu hệ thống từng tự gán `DUNGNGAN` mà sau đó lần dừng nối dài ≥ `minMinutes` → tự gỡ để hỏi lý do thật.
1. **Cùng lần dừng:** lần dừng gộp đã có đúng 1 lý do → đoạn còn trống tự nhận cùng lý do.
   - Phần nối trong SQL (`dbo.usp_InheritStopReason`, gọi từ Web, `usp_CalcOee`, `usp_CalcShotHour`) chạy tối đa 1 lần / `inheritMinGapSec` (mặc định **`30 giây`**, 0 = tắt; SQL 123 từ 19/12/2026) → lý do tự nối có thể trễ tới ~30–50 giây.
2. **Lý do kéo dài (`dtStickyReasons`):** lần dừng trước của máy thuộc `KHONGKH, BAOTRI, KHUONKH, THUKHUON` và giữa 2 lần dừng có `< dtStickyMinShots` (`3 shot`) → tự nối tiếp.
3. **Trọn trong lịch nghỉ (`dtAutoCalendar = true`):** lần dừng đã kết thúc và nằm 100% ngoài ca làm việc (`WorkingSeconds = 0`) → tự gán `KHONGKH`.
4. **Xả nhựa trước lịch nghỉ (`dtAutoPreHolidayMin = 60 phút`):** lần dừng bắt đầu trước mốc nghỉ không quá `60 phút` (`0 < WorkingSeconds ≤ 60p`) và kéo dài sang thời gian nghỉ `≥ 30 phút` (kể cả đang dừng) → tự gán `KHONGKH`.
5. **Dừng liên tục quá lâu (`dtAutoLongHours = 24 giờ`):** dừng liên tục ≥ `24 giờ` → tự gán `KHONGKH` (sửa lại tay nếu máy hỏng nhiều ngày).
6. **Không có shot xung quanh (`dtAutoNoShotHours = 12 giờ`):** không có shot trong ±`12 giờ` trước & sau → tự gán `KHONGKH`.
7. **Dừng ngắn (`dtShortReason = DUNGNGAN`):** dừng từ `1 phút` đến dưới `minMinutes` và máy đã chạy lại ≥ `runSec` → tự gán `DUNGNGAN`.

### 4.4. Báo cáo chưa gán lý do theo ca (14/12/2026)

*Nguồn: `src\MesWeb\Api.Downtime.cs` (`GET /api/downtime/unassigned`, `GET /api/downtime/unassigned/detail`), `src\MesWeb\wwwroot\js\downtime-handover.js`*

- **Cắt tại giờ giao ca:** lần dừng vắt qua nhiều ca được cắt tại mốc giao ca; mỗi ca chỉ tính phút dừng chưa có lý do trong phạm vi ca của mình. Phần tiếp nối từ đầu ca gắn nhãn **từ ca trước**, phần kéo sang ca kế tiếp gắn nhãn **sang ca sau**. Ca/tổ được tính theo từng phần *(thay cho quy tắc cũ gán toàn bộ cho ca chứa giờ kết thúc)*.
- **Ngưỡng theo phần:** phần sau khi cắt ngắn hơn ngưỡng hỏi lý do (mặc định **`15 phút`**) không đưa vào danh sách chưa gán.
- **Gán muộn:** lần dừng được gán tay sau khi ca đó đã kết thúc (lấy từ `dbo.DowntimeReasonLog` với `Source = 'manual'`, `OldReason IS NULL`) hiển thị riêng màu vàng (`lý do · người gán · giờ gán`) và không có nút *Chọn lý do*.
- **Công thức `% chưa gán` & tô màu:**
  - `% chưa gán` mỗi ca = `phút chưa gán / tổng phút dừng của ca` (tổng phút dừng gồm `Dừng + Lỗi`, cộng thêm `Tắt máy / Mất kết nối` nếu bật `dtIncludeOffline`).
  - Màu cố định: **Đỏ** `≥ 50%`, **Vàng** `≥ 25%`, **Xanh** `< 25%`.
- **Chế độ xem, chi tiết & in họp:** hỗ trợ chuyển **Theo ca | Theo máy**; bấm 1 lần dừng gọi `/api/downtime/unassigned/detail` lấy thông tin họp kỹ thuật (khuôn & KHSX, alarm trong lúc dừng, 5 shot cuối so với chu kỳ chuẩn, lắp/tháo khuôn ±10 phút, ghi chú ca, nhật ký gán lý do); nút **In danh sách họp** xuất tối đa 40 dòng kèm chi tiết, ô *Lý do sau họp* và chỗ ký *Trưởng ca / Kỹ thuật*.
- **Cache & phạm vi tác động:** `/api/downtime/unassigned` trả `{rows, shifts}`, cache **60 giây** và tự xóa khi gán lý do. **KHÔNG ảnh hưởng OEE**, không đổi SQL và không sửa Collector.

---

## 5. Hiệu suất theo khuôn & Giờ mất do chạy chậm (`Phân tích → Theo khuôn`)

*Nguồn: `src\MesWeb\Analysis.cs` (`Molds`)*

- **Chu kỳ chuẩn từng shot (từ 19/12/2026):** `StdCycleSec` lấy theo `dbo.vw_MoldStdCycle` tại thời điểm shot (dự phòng `dbo.Mold.StdCycleSec`); cột **Chu kỳ chuẩn** = bình quân chuẩn trên các shot `Norm` (chưa đổi chuẩn → bằng chuẩn hiện hành).
- Chỉ tính các **shot bình thường (`Norm`)**: `ShotDelta = 1` **và** `0 < CycleTimeSec ≤ 3 × StdCycleSec` (loại bỏ shot đầu sau dừng dài để không làm lệch chu kỳ trung bình).
- **Chu kỳ thực trung bình:** $\text{AvgCycle} = \dfrac{\sum \text{CycleTimeSec}_{\text{Norm}}}{\text{NormShots}}$
- **Giờ mất do chạy chậm (`SlowHours`):**
  $$\text{SlowHours} = \dfrac{\sum_{\text{Norm},\, \text{Cycle} > \text{StdCycle}} (\text{CycleTimeSec} - \text{StdCycleSec})}{3600}$$
- **Tô màu vàng chu kỳ chậm:** khi $\text{AvgCycle}$ chậm hơn $\text{StdCycle}$ từ `cycleSlowPct = 5%` trở lên.
- **Hiệu suất tốc độ khuôn (`P`):** $\dfrac{\sum \text{StdCycleSec}_{\text{Norm}}}{\sum \text{CycleTimeSec}_{\text{Norm}}}$ (chuẩn từng shot)
- **Tỉ lệ lỗi (`PPM`):** $\dfrac{\text{Rejects} \times 1.000.000}{\text{TotalParts}}$

### 5b. Chu kỳ chuẩn theo thời điểm hiệu lực & Chu kỳ thực tế (`19/12/2026`)

*Nguồn: `Database\124_LichSuChuKyChuan.sql`, `src\MesWeb\Analysis.cs` (`Cycles`, `CyclesSeries`, `CyclesHist`, `CyclesApply`), `src\MesWeb\CycleAuto.cs` (`CycleAutoJob`), `SysSettings.cs`*

- **Lưu lịch sử theo khuôn (`dbo.MoldStdCycleHist`):** mỗi khuôn giữ `dbo.Mold.StdCycleSec` là giá trị hiện hành. Bảng `MoldStdCycleHist` (không FK vì gộp khuôn có xóa `Mold`) ghi nhận mốc gốc `'goc'` (`EffectiveFrom = 2000-01-01`) và mọi lần đổi (`'sua'` khi sửa ở Danh mục/OCR tag khuôn, `'cyc'` khi áp dụng từ tab Chu kỳ thực tế, `'auto'` khi hệ thống tự động áp dụng) qua trigger `dbo.tr_Mold_StdCycleHist` (đọc `SESSION_CONTEXT` `mes_user`, `mes_std_src`, `mes_std_note`).
- **View hiệu lực (`dbo.vw_MoldStdCycle`):** nối `LEAD(EffectiveFrom)` thành khoảng nửa mở `[ValidFrom, ValidTo)`, loại bỏ dòng `ValidFrom = ValidTo` (nếu đổi 2 lần cùng giây), và dự phòng lấy `dbo.Mold.StdCycleSec` cho khuôn chưa có lịch sử.
- **Áp dụng vào OEE & Shot theo giờ:** `dbo.usp_CalcOeeShift` (cắt khoảng `#mold_iv` theo `vw_MoldStdCycle`) và `dbo.usp_CalcShotHour` (lấy `StdCycleSec` tại thời điểm `s.Ts`) dùng chu kỳ chuẩn đang hiệu lực tại thời điểm shot.
- **Không tính lại ngày cũ khi đổi chuẩn:** khi sửa `StdCycleSec` ở Danh mục, OCR tag khuôn, áp dụng từ Chu kỳ thực tế hoặc tự động áp dụng, hệ thống **không** chạy lại OEE các ngày trước đó (chỉ áp dụng từ thời điểm đổi; riêng `CyclesApply` và `CycleAutoJob` xếp tính lại hôm qua + hôm nay cho ca hiện hành). Đổi **`Cavity`** vẫn xếp tính lại OEE ≤ 93 ngày như cũ.
- **Tự động áp dụng chu kỳ chuẩn khi thực tế nhanh hơn (`CycleAutoJob`, `19/12/2026`):**
  - Chạy nền trong `MesWeb` mỗi **30 phút** (tự tắt khi `/nojobs`; công tắc `cycAutoEnabled`, mặc định bật).
  - Với từng khuôn có `StdCycleSec > 0`, xét các shot liền mạch (`ShotDelta = 1`, `0 < CycleTimeSec < 3600`) từ mốc `EvalFrom = max(EffectiveFrom gần nhất trong MoldStdCycleHist, hiện tại − cycAutoWindowDays)` (mặc định tối đa `30 ngày`).
  - Lọc ngoại lai theo trung vị từng máy `[cycOutLo × m0, cycOutHi × m0]` (bỏ máy lẻ `< 10` shot), gộp histogram toàn khuôn rồi tính trung vị `Median`, làm tròn `0,1 giây` (`newStd`).
  - Chỉ tự cập nhật khi thỏa đồng thời: tổng shot hợp lệ `≥ cycAutoMinShots` (mặc định **`1.000 shot`**), `0 < newStd < oldStd`, và tỉ lệ giảm `(oldStd − newStd) / oldStd × 100%` nằm trong `[cycAutoMinDropPct, cycAutoMaxDropPct]` (mặc định **`2%` đến `50%`** – tránh đổi lặt vặt và chặn nhiễu cảm biến).
  - Cập nhật `dbo.Mold.StdCycleSec` có khóa lạc quan (`WHERE MoldId = @k AND StdCycleSec = @old`), ghi `MoldStdCycleHist` với `ChangedBy = 'Hệ thống'`, `Source = 'auto'`, ghi `AuditLog` (`Tự động đổi chu kỳ chuẩn`), không bắn thông báo chuông; chỉ tính lại OEE hôm qua + hôm nay. Sau khi cập nhật, mốc `EffectiveFrom` tự tiến lên thời điểm mới nên khuôn phải chạy đủ ≥ `1.000` shot mới mới được xét lại.
- **Tính Chu kỳ thực tế (`/api/analysis/cycles`, `/api/analysis/cycles/series`):**
  1. Lấy histogram `ROUND(CycleTimeSec, 1)` của các shot liền mạch (`ShotDelta = 1`, `0 < CycleTimeSec < 3600`), **không** lọc bằng chu kỳ chuẩn.
  2. Theo từng cặp khuôn × máy, tìm trung vị thô $m_0$, chỉ giữ các shot trong $[ \text{cycOutLo} \times m_0,\; \text{cycOutHi} \times m_0 ]$ (mặc định `0,5 × m0` đến `1,5 × m0`). Bỏ cặp có số shot hợp lệ `< cycMinShots` (mặc định `50`).
  3. Tính `Median`, `P10`, `P90`, `Avg` trên phân bố đã lọc; gộp histogram đã lọc của các máy theo từng khuôn. Lệch chuẩn $\text{DevPct} = \dfrac{\text{Median} - \text{Std}}{\text{Std}} \times 100$ (tô màu khi $|\text{DevPct}| \ge \text{cycDevPct}$, mặc định `10%`).
  4. Chuỗi theo giờ (`/cycles/series`) bỏ giờ có `< 5` shot hợp lệ và trả bậc thang `StdCycleSec` từ `vw_MoldStdCycle` giao khoảng xem.
- **Tab "Theo khuôn"** (`GET /api/analysis/molds`) dùng chuẩn tại thời điểm shot (gói 19/12 tối). **MES Agent** vẫn đối chiếu với `dbo.Mold.StdCycleSec` hiện hành (phần Dreaming để sau – xem `TIEP_TUC.md`).

---

## 6. Thời gian thay khuôn (SMED) (`Phân tích → Thay khuôn`)

*Nguồn: `src\MesWeb\Analysis.cs` (`Changeovers`, `Smed`, `NonMoldWaitMin`), cài đặt `smed*` trong `SysSettings.cs` (gói `2026-12-07i`, SMED GĐ 1+2). Cập nhật 10/12/2026.*

Mỗi lần ghi **Lắp khuôn** (`dbo.MoldChange`, `MoldId IS NOT NULL`) được đo tự động từ **dãy shot thực tế** (cắt biên bởi lần lắp khuôn trước/sau) và `dbo.StatusEvent` của máy:

```
[Shot cuối khuôn cũ] ──(1. Dừng thay khuôn: StopMin)──▶ [Shot đầu khuôn mới] ──(2. Chỉnh máy: AdjustMin)──▶ [Shot ổn định đầu tiên]
└──────────────────────────────────────── 3. Tổng SMED (TotalMin) ────────────────────────────────────────┘
```

### Quy tắc tìm 3 mốc
1. **Khoảng dừng thay khuôn (`LastShot` → `FirstShot`):**
   - KTV thường thay xong mới bấm Lắp khuôn → tìm **khoảng trống dài nhất giữa 2 shot liền nhau** giao với khung **`[giờ ghi tháo (hoặc lắp) − smedWindowBeforeMin (180p), giờ ghi lắp + smedWindowAfterMin (60p)]`**.
   - `RawStopMin` = `FirstShot − LastShot`.
   - **Trừ dừng ngoài khuôn (`ExcludedWaitMin`):** mọi đoạn `StatusEvent` không phải Chạy, có `ReasonCode` **khác** `KHUON` / `KHUONKH` / `DUNGNGAN` (tức `KHONGKH`, `DUNG5H`, `BAOTRI`, `VATLIEU`, `THUKHUON`, `KHAC`, `MAYHONG`, `NHANSU`…), giao với khoảng dừng → bị trừ. Đoạn chưa có lý do hoặc mất kết nối **không** bị trừ.
   - **`StopMin`** = `max(0, RawStopMin − ExcludedWaitMin)`.
2. **Mốc chạy ổn định (`StableShot`):**
   - `med` = trung vị chu kỳ của tối đa 300 shot đầu (`Delta = 1`) sau `FirstShot` (cần ≥ 10 shot).
   - Ngưỡng: $\text{thr} = \max(\text{smedCycleFactor} \times \text{StdCycle},\; 1{,}1 \times \text{med})$, `smedCycleFactor = 1,2`.
   - `StableShot` = shot đầu của chuỗi **`smedStableShots` = 10 shot liên tiếp** có `0 < Cycle ≤ thr` và khoảng cách 2 shot `≤ 2 × thr + 5 giây` (thr = 0 thì `≤ 120 giây`), **và** trong `smedStableHoldMin` = 5 phút sau đó không có khoảng dừng > 180 giây (tránh chốt sớm lúc bắn mẫu chờ QC).
   - **`AdjustMin`** = `StableShot − FirstShot`; **`StartupShots`** = tổng `ShotDelta` từ `FirstShot` đến trước `StableShot` (`StartupParts = StartupShots × Cavity`, đối chiếu phế khởi động đã nhập).
3. **`TotalMin`** = `StopMin + AdjustMin`.

### Chất lượng số đo (`Quality`)
| Mã | Hiển thị | Điều kiện | Tính vào TB / % đạt? |
|---|---|---|---|
| `OK` | OK | đủ 3 mốc | Có |
| `LATE_LOG` | Ghi trễ +Np | giờ bấm Lắp khuôn trễ hơn `FirstShot` > `smedLateLogMin` (30p) | Có |
| `WAIT_MIXED` | Dính chờ KH | `StopMin` > `smedMaxPureStopMin` (240p) | Không |
| `NO_PREV` | Không có shot khuôn trước | không có shot nào trước khung tìm (máy đã dừng > 180p trước khi ghi) | Không (chỉ có `AdjustMin`) |
| `UNSTABLE` | Chưa chạy ổn định trong 8 giờ | không tìm được chuỗi ổn định | Không |
| `NO_RUN` / `NO_STOP` | Chưa chạy khuôn mới / Không tìm thấy lần dừng | thiếu shot | Không |

### Định mức theo cỡ máy & tô màu
- Cỡ máy theo `Machine.ClampTon`: **Nhỏ** ≤ `smedTier1MaxTon` (100T), **Trung** ≤ `smedTier2MaxTon` (220T), **Lớn** > 220T; máy chưa khai lực kẹp → Trung.
- Mục tiêu (Dừng + Chỉnh): Nhỏ `30 + 15 = 45p`, Trung `45 + 20 = 65p`, Lớn `60 + 30 = 90p` (`smedT{1,2,3}StopMin`, `smedT{1,2,3}AdjMin`).
- **Đạt (`OnTarget`)**: `TotalMin ≤ mục tiêu`. **Vàng**: vượt mục tiêu. **Đỏ** (cần *Giải trình vượt chuẩn*): `TotalMin > mục tiêu × smedBadFactor (1,25)` hoặc `StopMin > 1,5 × mục tiêu Dừng` hoặc `AdjustMin > 1,5 × mục tiêu Chỉnh`.
- `moldChangeWarnMin` / `moldChangeBadMin` (60 / 120p) chỉ còn là ngưỡng dự phòng.
- Tổng hợp: Median / TB Dừng – Chỉnh – Tổng, `% Đạt`, theo KTV / Ca / Cỡ máy / Pareto lý do vượt, xu hướng.

### Ghi nhận khi thay khuôn (liên quan số đo)
- Chốt chặn máy đang chạy: có shot trong `smedRunningGuardSec` (120 giây) gần nhất → hỏi xác nhận (`409 RUNNING_GUARD`; `smedBlockWhenRunning` bật thì chặn cứng).
- Ghi lùi giờ quá `smedMaxBackdateMin` (120p) → bắt buộc nhập lý do (`BackdateReason`).
- Tự gán lý do dừng `KHUONKH` (Theo KH) / `KHUON` (Đột xuất) cho lần dừng đang diễn ra hoặc vừa kết thúc trong `smedAutoReasonMaxBackMin` (60p), không ghi đè lý do đã có, bỏ qua lần dừng dài hơn `smedAutoReasonMaxDurMin` (240p); xóa lần thay khuôn thì hoàn tác theo dấu `[MC#id]`.

### Hạn chế đã biết (khảo sát dữ liệu thật 03–10/12/2026, chưa sửa)
- **Trừ theo mã lý do làm số đo thấp giả.** Ở xưởng, người dùng thường chọn 1 lý do cho cả quãng dừng (`KHONGKH`, `THUKHUON`, `KHAC`, `DUNG5H`) → gần như cả khoảng dừng bị trừ. Ví dụ A-21 (09/12): dừng thô 465p, trừ 465p → còn 0,7p; A-07 (04/12): `THUKHUON` 206p → còn 0,7p. Web báo trung vị Tổng **7 phút**, 87,5 % đạt; tính lại theo phương án dưới ≈ **100–150 phút**.
- 7 ngày có 40 lần ghi lắp khuôn, chỉ 8–12 lần đo được: 13 `NO_PREV`, 8 `NO_RUN`, 9 `UNSTABLE` (chủ yếu B-02, B-03); khoảng 4 cặp **ghi trùng** (cùng máy, cùng shot đầu, cách nhau vài phút – A-07, B-02, B-03).
- 30 ngày: 35/95 lần ghi bằng tài khoản `admin` (không rõ KTV); 18 lần gần nhất đều `PLANNED`.
- Dấu hiệu nhận biết thao tác thật: lúc đang thay / chỉnh, máy nhảy trạng thái **Lỗi** từng đoạn ngắn (mở cửa, chạy tay); lúc chờ thì **Dừng** liền 1 đoạn dài.

### Phương án đề xuất (chờ anh Sơn duyệt – chưa áp dụng)
1. Bỏ trừ theo mã lý do: `THUKHUON`, `KHAC`, `KHUON`, `BAOTRI`… tính vào thời gian thay khuôn.
2. Chỉ trừ **đoạn chờ dài**: mỗi đoạn dừng liền ≥ 30 phút (cài đặt mới) có lý do kế hoạch (`KHONGKH`, `DUNG5H`) hoặc mất kết nối / tắt máy (`Status = 0`).
3. Sau khi trừ còn < 5 phút → "Thay trong giờ nghỉ – không đo được", không tính TB / % đạt.
4. Gộp bản ghi trùng (cùng máy, cùng `FirstShot`) – chỉ tính 1 lần.
5. Báo cáo theo trung vị.

---

## 7. Bộ đếm shot khuôn, Lệch bộ đếm & Bảo dưỡng PM (`Shot khuôn`)

*Nguồn: `src\MesWeb\MoldShot.cs`, `src\MesWeb\MoldStamp.cs`, `src\MesWeb\MoldTagOcr.Stamp.cs`, `src\MesWeb\ShotReport.cs`, `SysSettings.cs`, `dbo.vw_MoldShotStatus`, `Database\109_SoDucKhuon.sql`, `Database\111_PmChiBoDem.sql`*

- **Số shot ước tính hiện tại (`EstValue`):**
  $$\text{EstValue} = \text{LastValue (lần chụp gần nhất)} + \sum \text{ShotDelta của máy kể từ lần chụp đó}$$
- **Phát hiện lệch bộ đếm (`Chờ xác nhận`) & Hỏi lại khi lệch quá xa (`19/12/2026`):**
  - Khi số đọc mới (`!IsReset`) lệch so với `ExpectedValue` từ `moldBigDevShots` trở lên (mặc định **`100.000 shot`**, `0 = tắt`), server chặn tạm với mã `BIG_DEV:` để web hiện hộp hỏi xác nhận (tránh nhập thừa/thiếu chữ số) trước khi lưu (`bigDevOk = 1`).
  - Khi số đọc mới lệch so với `EstValue` vượt **CẢ 2 ngưỡng** (tách riêng lệch âm/dương từ 19/12/2026 vì bộ đếm khuôn tăng cả khi đóng/mở khuôn bằng tay):
    - **Lệch ÂM (`Đọc mới < EstValue`):** `EstValue − Đọc mới > moldDevShots` (mặc định **`50 shot`**) **VÀ** `> moldDevPct% × (EstValue − LastValue)` (mặc định **`2%`**).
    - **Lệch DƯƠNG (`Đọc mới > EstValue`):** `Đọc mới − EstValue > moldDevPlusShots` (mặc định **`500 shot`**) **VÀ** `> moldDevPlusPct% × (EstValue − LastValue)` (mặc định **`20%`**).
- **Chu kỳ bảo dưỡng PM khuôn (`dbo.vw_MoldShotStatus` – SQL 111, 15/12/2026):**
  - Dùng `Mold.MaintIntervalShots`; nếu khuôn chưa khai báo thì dùng mặc định `moldDefaultMaint = 50.000 shot`.
  - **Shot PM (`ShotsSinceMaint = PmCounterShots`)** **chỉ tính theo chuỗi lần đọc bộ đếm khuôn hợp lệ** (`CounterValue IS NOT NULL`, `Status IN ('OK', 'Confirmed')`, có ảnh `PhotoFile <> ''`) có `ReadAt >= BaseAt` (`BaseAt = ISNULL(MaintAt, FirstAt)`). Không dùng shot máy (`PmMachineShots = 0`) và không cộng phần ước tính sau lần đọc cuối (`% PM` chỉ tăng khi có lần đọc mới).
  - Cộng tổng các đoạn $R_{i-1} \to R_i$ ($i \ge 2$): `IsReset = 1` lấy `CounterValue`, tăng lấy hiệu; đoạn lỗi (`IsBad = 1`: hiệu âm khi `IsReset = 0`, hoặc tăng/reset vượt `DATEDIFF(s) / moldCounterMinCycleSec`) tính `0` và đếm vào `PmBadSegments`. Khi có `0` hoặc `1` lần đọc hợp lệ → `0`.
  - Cảnh báo **Sắp đến hạn / Quá hạn PM** theo % trong *Hệ thống → Thông báo*.
- **Giới hạn shot giữa 2 lần chụp bộ đếm:** `moldReadLimitShots = 4.000 shot` (cảnh báo khi đạt % ngưỡng, mặc định 90% = 3.600 shot).
- **Chốt chụp bộ đếm ca đêm:** ca đêm từ `moldNightFromHour = 20h`, hạn chốt `moldNightDeadlineHour = 5h` sáng hôm sau; chỉ bắt chụp lại nếu máy đã chạy ≥ `moldNightMinShots = 100 shot` kể từ lần chụp gần nhất (tự bỏ qua ở ca đêm ngày nghỉ).

### 7.1. Shot cộng dồn khuôn – số đục
- **Công thức shot cộng dồn khuôn:**
  $$\text{Shot cộng dồn} = \sum \text{Số đục} + \text{Số trên bộ đếm hiện tại}$$
- **Tính bất biến của số đục:** mỗi số đục trên thân khuôn là lịch sử cố định (bất biến), chỉ thêm số mới khi bộ đếm hỏng/thay mới và được đục thêm số lên thân khuôn (chỉ Quản trị được xóa để sửa nhập nhầm).
- **Lưu trữ & đồng bộ (`dbo.MoldStamp` → `dbo.Mold`):** bảng `dbo.MoldStamp` lưu từng số đục (`StampValue`, `StampedAt`, `CounterId`, `Source`). Khi thêm/xóa số đục, hệ thống tự tính lại và đồng bộ `Mold.ShotOffset = SUM(StampValue)` và `Mold.ShotOffsetAt = MAX(StampedAt)` (thời điểm lắp bộ đếm mới).
- **Xác nhận bộ đếm về 0 & Sửa số đọc:** khi xác nhận lần đọc có `IsReset = 1` (`POST /api/moldshot/confirm/{id}`), bắt buộc khuôn phải có số đục (đã có trong `dbo.MoldStamp` hoặc nhập kèm `stampValue` mới). Nếu chọn lý do **"Lần đọc trước ghi nhầm"** → không cần số đục, dòng chuyển `IsReset = 0`, nếu số lần này < lần đọc trước thì lần đọc trước bị đặt `CounterValue = NULL` (giữ số cũ trong `Note` + AuditLog) → không còn tham gia mốc so sánh, đoạn cộng shot, PM; Quản trị cũng có thể sửa số một lần đọc qua `POST /api/moldshot/reading/{id}/value` (giữ trong biên lần trước/lần sau, ghi `Note` + `AuditLog`). Khi sửa bản ghi đã có số và `!IsReset`, hệ thống dời `ExpectedValue` (và tính lại `Deviation`) theo chênh lệch `v - old` cho lần đọc kế tiếp có giá trị (nếu `Kind <> 'Unmount'`) và các lần `Unmount` cùng `IntervalId` (nếu đang sửa bản ghi `Mount`), giữ nguyên `Status`.
- **AI OCR số đục (`POST /api/moldstamp/ocr`):** nhận ảnh trực tiếp (`photo`) hoặc `counterId` (đọc `PhotoFile` từ `dbo.MoldCounter` qua `PhotoStore`). AI OCR chỉ **đề xuất** số đục mới (`fresh`) và số bộ đếm, bắt buộc người dùng kiểm tra và xác nhận trước khi lưu.
- **Vai trò shot máy đếm:** shot từ máy đếm (`MachineShots` / `EstValue`) chỉ dùng để đối chiếu phát hiện lệch và cảnh báo, **không** dùng để ghi đè hay thay đổi giá trị shot cộng dồn trong file báo cáo khách hàng.
- **Cảnh báo mới trong báo cáo shot khách hàng (`ShotReport.cs`):**
  - `"Bộ đếm về 0 chưa có số đục – số cộng dồn có thể thiếu"`: khi trong ngày có dòng đọc `IsReset = 1` nhưng `CounterId` đó chưa có số đục tương ứng trong `dbo.MoldStamp`.
  - `"Số đọc bộ đếm lệch shot máy đếm, chờ xác nhận (trang Shot khuôn)"`: khi trong ngày có dòng đọc thường (`!IsReset`) ở trạng thái `Pending` (giá trị `Cum` không đổi).
- **Nghỉ chủ nhật trong báo cáo shot khách hàng (`SkipSunday = true`):**
  - Khi bật, Chủ nhật nghỉ nên không tạo báo cáo / sheet ngày Chủ nhật (cả tự động lẫn tạo tay).
  - Báo cáo ngày Thứ 2 lấy các số đọc trong khoảng từ giờ chốt Thứ 7 đến giờ chốt Thứ 2 (gộp cả số đọc sáng Chủ nhật); có thể tắt/bật ở mục **Cài đặt** (Quản trị).
- **UIL (`ShotReport.Formats.cs` – `UilKeepKb`, 15/12/2026):** file xuất chỉ giữ các dòng `Location = KB` trên sheet chính (và các dòng khớp `Asset` của KB trên `Theo dõi PM`, `Sheet2`), các khuôn khác bị xóa hẳn và đánh lại số dòng / công thức / vùng lọc liên quan.

---

## 7b. Xu hướng thông số máy ép cho MES Agent (SQL 116, 16/12/2026)
- Hàm `dbo.fn_AgentProcessTrendRun(@MachineCode, @Hours, @GapMin, @SkipShots)`: so trung bình 30 phút cuối với phần trước đó trong cửa sổ (quét cảnh báo 2 giờ, Agent phân tích 4 giờ).
- **Chỉ lấy số liệu lúc máy ra shot**: hai shot cách nhau > `@GapMin` phút (mặc định 5) là máy dừng, tách thành lượt chạy mới; số đo theo phút (nhiệt độ…) nằm ngoài lượt chạy bị bỏ.
- **Bỏ `@SkipShots` shot đầu** (mặc định 5) mỗi lượt chạy vì shot khởi động chưa ổn định.
- Phần nền < 15 số đo (máy vừa chạy lại) → `AvgBase`, `DriftPct` = NULL: chưa đủ để so, không cảnh báo.
- Chỉnh `drift_stop_gap_min`, `drift_skip_shots` trong mục `worker` của `MesAgent/config.json`; mức 15 số đo nằm trong hàm SQL.

## 7c. Số điểm phải kiểm của Check sheet thiết bị (gói 16g, 16/12/2026)
- **Điểm phải kiểm** = máy có ≥ 1 shot (`ShotDelta > 0`) từ giờ mở cột (08:00 / 20:00) đến hiện tại, tối đa 12 giờ + máy đã điền phiếu + điểm ngoài xưởng. 30 phút đầu ca tính cả shot của 30 phút trước giờ mở.
- **Báo trễ**: mốc 1 = máy đang chạy + ngoài xưởng; mốc 2 = máy có shot trước đó ít nhất 60 phút + ngoài xưởng.
- **Tỉ lệ kiểm đúng hạn** (`StatsCompliance`): máy dừng cả ca mà chưa điền thì không tính vào số phải kiểm, không tính thiếu.
- Máy mất kết nối không có shot nên bị coi là máy dừng. Tắt `csSkipStopped` (Cài đặt) = tính đủ mọi máy.

---

## 7d. KPI Thiết bị – Giờ chạy TĐ, xuất theo tuần & dòng OEE (19/12/2026)

*Nguồn: `src\MesWeb\KpiEquip.cs` (`WeekWindow`), `src\MesWeb\KpiEquip.Export.cs` (`ExportExcel`, `ExportWeeklyExcel`, `FillSheet1Overview`, `FillSheet3Kpi`, `QueryPeriodOee`, `AggOeeRows`)*

- **Cột E (Giờ chạy TĐ) & F (Tỉ lệ TĐ) ở sheet *Theo dõi KPI 37 Máy*:** áp dụng cho cả xuất tháng lẫn xuất tuần. Với mỗi dòng máy $n$, ô $E_n$ đặt công thức `=IF(OR(B{n}="Tự động",B{n}="Bán tự động"),D{n},0)` (đọc mức độ tự động hóa từ cột B sang *Danh sách 37 Máy*); cột F dùng `=IFERROR(E{n}/D{n},0)`. Các dòng mẫu không có máy đặt $E_n = 0$.
- **Dòng OEE trên sheet *Tổng quan KPI* (cả file tháng và tuần):** đưa dòng *"Hiệu suất thiết bị"* / *"Hiệu suất thiết bị tổng thể - OEE"* lên **dòng đầu bảng (STT 1, dòng Excel 5); các KPI cũ lùi xuống STT 2–17** (dòng Excel `6–21`, copy style từ dòng `11` cũ và mở rộng `conditionalFormatting` `H5:H20` → `H5:H21`). Giá trị cột E = OEE gộp từ `dbo.OeeShift` trong kỳ (`[mStart.Date, clipEnd.Date)` cho tháng hoặc `[wStart.Date, clipEnd.Date)` cho tuần) theo công thức trang OEE (`AggOeeRows`, để trống nếu `OEE` là `NULL`); mục tiêu cột F = `dbo.EquipKpiTarget` mã `'OEE'` (mặc định `85%` nếu chưa có); đánh giá cột H: `Đạt` khi $\ge$ mục tiêu, `Cảnh báo` khi $\ge 95\%$ mục tiêu, còn lại `Chưa đạt`.
- **Cửa sổ tuần (`GET /api/kpiequip/export?week=yyyy-MM-dd`):** từ **08:00 thứ Hai** của tuần chứa ngày chọn đến **08:00 thứ Hai kế tiếp**, cắt biên theo mốc chốt hết ca đêm (`cutoff` = `08:00` hôm nay nếu $\ge 8\text{h}$, ngược lại `08:00` hôm qua). Nếu `clipEnd <= wStart` (VD thứ Hai trước 8h) → trả lỗi `400`. Trước khi xuất, tự đồng bộ nhật ký hỏng hóc cho tháng chứa `wStart` và `clipEnd - 1s` (khi tuần vắt qua 2 tháng).
- **Nguồn dữ liệu file tuần (giữ nguyên 5 sheet như file tháng):**
  - *Sheet 1–4*: `PlannedSec`, `RunSec` từ `dbo.OeeShift` (`ShiftDate >= wStart.Date AND ShiftDate < clipEnd.Date`); `MinorStopCount`, `MinorStopSec`, `PmSec` từ `dbo.StatusEvent` cắt biên `[wStart, clipEnd)` theo đúng logic mục 6.2 `106_KpiChotHetCaDem.sql`; `dtBd` từ `dbo.EquipBreakdownLog` giao `[wStart, clipEnd)`; `MesOnlinePct` để `NULL`.
- **Công thức A / P / Q / OEE gộp trong kỳ (`AggOeeRows`):**
  - $A = \min(1,\, \sum\text{RunSec} / \sum\text{PlannedSec})$ (nếu $\sum\text{PlannedSec} > 0$).
  - $P = \dfrac{\sum(\text{Performance} \times \text{RunSec})}{\sum\text{RunSec}}$ trên các dòng có `Performance != NULL` và `RunSec > 0` (mẫu số $= 0$ thì lấy $1$ nếu có $A$).
  - $Q = \min\bigl(1,\, (\text{TotalParts} - \min(\text{RejectParts}, \text{TotalParts})) / \text{TotalParts}\bigr)$ (tổng sản phẩm $= 0$ thì lấy $1$ nếu có $A$).
  - $\text{OEE} = 0$ nếu $\sum\text{RunSec} = 0$, ngược lại $\text{OEE} = A \times P \times Q$.

---

## 8. Bảng tra nhanh: Chỗ nào chỉnh trên Web vs chỗ nào cần sửa Code/SQL

| Hạng mục muốn sửa | Chỉnh ngay trên Web (*Cài đặt hệ thống*)? | Cần sửa Code / SQL? |
|---|:---:|---|
| Ngưỡng màu OEE (85% / 60%), chu kỳ chậm (5%), SMED (mục tiêu theo cỡ máy, hệ số đỏ 1,25, cửa sổ −180p / +60p, 10 shot ổn định, giữ 5p) | **Có** | Không |
| Lịch nghỉ Chủ nhật, ngưỡng tăng ca lẻ (15p / 20 shot), khung bật máy sớm (3h) | **Có** | Không |
| Ngưỡng xả nhựa trước nghỉ (60p), dừng quá lâu (24h), không shot (12h), chi tiết cấp 2 (30p) | **Có** | Không |
| Thêm/sửa/đổi `IsPlanned` của mã Lý do dừng | **Có** (*Danh mục → Lý do dừng*) | Không |
| Đổi cửa sổ Chạy/Dừng, mở cửa lấy hàng, bù shot | **Có** (Collector tự nhận sau ~1 phút) | Không |
| Đổi danh sách lý do dừng bị trừ khỏi thời gian thay khuôn (`NonMoldWaitMin`) | Không | Sửa `src\MesWeb\Analysis.cs` (`Smed`) |
| Đổi công thức gốc `A`, `P`, `Q`, `OEE` hoặc cách tính `StdRunSec` | Không | Sửa `Database\78_BatMaySomSauDemNghi.sql` (`usp_CalcOeeShift`) |
| Đổi danh sách chip cấp 2 `DT_L2` | Không | Sửa `src\MesWeb\wwwroot\app.js` (`DT_L2`) |

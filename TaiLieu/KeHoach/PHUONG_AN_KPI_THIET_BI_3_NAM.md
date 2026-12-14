# Phương án Chốt (v2) — Hệ thống Quản lý KPI Thiết bị & Độ tin cậy (37–40+ Máy Đúc · Lưu trữ 3–5 Năm)

> **Ngày chốt:** 14/12/2026 · **Phạm vi:** Quản lý tập trung KPI Thiết bị & Bảo trì (OEE, Availability, Performance, Quality, MTBF, MTBR, MTBI, MTTR, MWT, PM, Chi phí linh kiện) cho 37–40+ máy đúc nhựa trên `InjectionMES`, lưu trữ xu hướng **3–5 năm**.
> **Các điểm anh Sơn đã chốt (14/12/2026):**
> - **Bỏ hoàn toàn phần Tự động hóa** (`AUTO-H`, `AUTO-M`, mức độ tự động hóa) ra khỏi MES (quản lý tay bên ngoài). → **Không cần đụng `MesCollector`!**
> - **Ngưỡng hỏng hóc lớn cố định = 1 giờ (`3.600` giây)** cho nhóm `MAYHONG` / `MAYHONG2`.
> - **Bỏ bản nháp cũ** `2026-12-12w_kpi_thiet_bi`, dựng lại hoàn chỉnh từ đầu theo kiến trúc Snapshot 3–5 năm.

---

## 1. Bộ 15 Chỉ số KPI Thiết bị Chuẩn hóa (OEE + Độ tin cậy + Bảo trì)

### Phân biệt rõ bộ 4 chỉ số thời gian cốt lõi (đề xuất cho KB Tech)
- **`MTBF`** (*Mean Time Between Failures*): `Giờ chạy thực tế / Số lần hỏng hóc lớn (> 1 giờ)` → đo độ tin cậy không bị sự cố nặng làm đứng máy. *(Kèm chỉ số trượt 12 tháng `MTBF 12M` để tránh số ảo khi 1 tháng máy có 0 lần hỏng).*
- **`MTBR`** (*Mean Time Between Repairs / Replacements*): `Giờ chạy thực tế / Tổng số lượt sửa chữa có thay linh kiện hoặc bảo trì khắc phục` (= mọi phiếu hỏng lớn > 1h + các phiếu sửa/thay linh kiện nhỏ < 1h có ghi nhận trong *Nhật ký Hỏng hóc & Linh kiện*; **không tính** reset vặt hay mở cửa). Hỗ trợ xem **MTBR toàn máy** và **MTBR theo từng cụm linh kiện** (Trục vít/Xilanh, Servo/PLC, Thủy lực/Gia nhiệt, Robot).
- **`MTBI`** (*Mean Time Between Interrupts*): `Giờ chạy thực tế / (Số lần hỏng lớn + Số lần dừng ngắn)` → đo độ ổn định chạy liên tục không bị gián đoạn vặt.
- **`MTTR` & `MWT`**: tách rạch ròi `MTTR` (*giờ sửa chữa thực tế / số sự cố*) và `MWT` (*giờ chờ linh kiện / số sự cố có chờ linh kiện*).

### Bảng 15 chỉ số chuẩn (cấu hình mục tiêu theo năm trong `dbo.KpiTarget`)
| STT | Nhóm | Mã KPI | Tên chỉ số | Đơn vị | Công thức chuẩn | Mục tiêu mặc định |
|---:|---|---|---|---|---|---|
| 1 | Quy mô | `MACH-CNT` | Tổng số máy đang quản lý | Máy | `COUNT(Machine WHERE Enabled=1)` (tự động mở rộng 37→40+) | 37 |
| 2 | OEE | `OEE` | Hiệu suất thiết bị tổng thể (OEE) | % | `A × P × Q` (trọng số từ `OeeShift`) | ≥ 80,0% |
| 3 | OEE | `AVAIL` | Độ sẵn sàng thiết bị (Availability) | % | `RunSec / PlannedSec` (đã trừ nghỉ ca, `BAOTRI`, `KHONGKH`, `THUKHUON`) | ≥ 95,0% |
| 4 | OEE | `PERF` | Hiệu suất tốc độ (Performance) | % | `(Shots × StdCycle) / RunSec` (kẹp ≤ 100%) | ≥ 90,0% |
| 5 | OEE | `QUAL` | Tỉ lệ chất lượng (Quality) | % | `(TotalParts - RejectParts) / TotalParts` | ≥ 98,0% |
| 6 | Độ tin cậy | `MTBF` | Thời gian TB giữa các lần hỏng lớn (> 1h) | Giờ | `RunHours / BreakdownCount` *(kèm Rolling 12M)* | ≥ 1.200 h |
| 7 | Độ tin cậy | `MTBR` | Thời gian TB giữa các lần sửa / thay linh kiện | Giờ | `RunHours / RepairEventCount` *(kèm theo cụm LK)* | ≥ 600 h |
| 8 | Độ ổn định | `MTBI` | Thời gian TB giữa các lần gián đoạn | Giờ | `RunHours / (BreakdownCount + MinorStopCount)` | ≥ 50,0 h |
| 9 | Độ ổn định | `MICRO-CNT` | Tổng số lần dừng ngắn / can thiệp | Lần | `COUNT(DUNGNGAN + MAYHONG/MAYHONG2 <= 1h)` | ≤ 400 |
| 10 | Bảo trì | `MTTR` | Thời gian sửa chữa trung bình | Giờ | `RepairHours / BreakdownCount` | ≤ 8,0 h |
| 11 | Bảo trì | `BD-CNT` | Tổng số sự cố hỏng hóc lớn (> 1h) | Lần | Số sự cố hỏng lớn trong kỳ | ≤ 10 |
| 12 | Bảo trì | `BD-RATE` | Tỉ lệ dừng do hỏng hóc lớn – Sửa chữa | % | `RepairHours / PlannedHours` | ≤ 1,00% |
| 13 | Tổn thất | `UNPLAN-DT` | Tổng tỉ lệ dừng không kế hoạch | % | `(Repair + WaitParts + MinorStop) / PlannedHours` | ≤ 3,0% |
| 14 | Linh kiện | `MWT` | Thời gian chờ linh kiện trung bình | Giờ | `WaitPartsHours / WaitPartsEventCount` | ≤ 12,0 h |
| 15 | Linh kiện | `SP-WAIT` | Tỉ lệ dừng chờ linh kiện & Chi phí LK | % / VNĐ | `WaitPartsHours / PlannedHours` · `SUM(PartsCostVnd)` | ≤ 1,50% |

*(Ghi chú: bổ sung thêm chỉ số theo dõi `MES-CONN` đo tỉ lệ kết nối thực tế từ `CommStat` và `SP-SHARE` = tỉ trọng chờ linh kiện / tổng dừng hỏng lớn trên màn hình Tổng quan.)*

---

## 2. Kiến trúc Cơ sở Dữ liệu & Lưu trữ 3–5 Năm (`Database\104_KpiThietBi3Nam.sql`)

Toàn bộ dữ liệu KPI và sự cố thiết bị nằm **ngoài job dọn 2 năm (`usp_CleanupData`)**, đảm bảo tra cứu xu hướng trọn vẹn **36–60 tháng** với tổng dung lượng chỉ **< 3 MB**:

1. **Mở rộng `dbo.Machine`** (chỉ giữ thông tin kỹ thuật máy, KHÔNG có cột tự động hóa):
   - `DriveType nvarchar(30) NULL` (*Điện hoàn toàn* / *Thủy lực*)
   - `ManufactureYear int NULL` (Năm SX)
   - `EquipStatus nvarchar(30) NULL` (*Đang chạy* / *Chờ linh kiện* / *Bảo trì* / *Ngừng dùng*)
2. **`dbo.KpiTarget`** (Quản trị mục tiêu theo năm):
   - Khóa chính `(YearNo, KpiCode)`, lưu `SortOrder`, `KpiGroup`, `KpiName`, `Unit`, `TargetValue`, `WarnFactor`, `Direction` (`>=` hoặc `<=`).
3. **`dbo.EquipBreakdownLog`** (Nhật ký Hỏng hóc lớn & Thay thế linh kiện — lưu ≥ 5 năm):
   - `BreakdownId`, `Code` (`BD-2026-001` tự sinh), `MachineId`, `StatusEventId` (liên kết tùy chọn từ `StatusEvent`),
   - `EventKind` (`MAJOR` > 1h hoặc `MINOR_REPAIR` sửa/thay linh kiện < 1h — dùng để phân biệt `MTBF` và `MTBR`!),
   - `CauseGroup` (`Hỏng cơ khí` / `Hỏng điện / PLC / Servo` / `Hỏng thủy lực / Gia nhiệt` / `Lỗi Robot / Ngoại vi`),
   - `ComponentGroup` (*Trục vít & Xilanh* / *Mũi trục vít* / *Servo & Driver* / *Thủy lực & Gia nhiệt* / *Robot* / *Khác*),
   - `Description`, `PartName`, `PartSource` (*Kho nội bộ* / *Đặt trong nước* / *Đặt nước ngoài*),
   - `StartTime`, `WaitPartsStart`, `WaitPartsEnd`, `FixedAt` → **tự động tính cắt giờ sửa & giờ chờ linh kiện theo đúng từng tháng** (xử lý dứt điểm sự cố kéo dài xuyên tháng như `A-24`, `B-11`, `B-14`!),
   - `RepairHoursOverride`, `WaitHoursOverride` (tùy chọn nhập tay nếu không ghi đủ mốc), `PartsCostVnd`, `Status` (*Đang chẩn đoán* / *Đang chờ linh kiện* / *Đang sửa* / *Đã khắc phục*), `CreatedBy`, `UpdatedAt`.
4. **`dbo.EquipKpiMonthly`** (Snapshot chốt theo `YearMonth × MachineId` — lưu ≥ 5 năm):
   - Lưu đầy đủ **tử số & mẫu số** (`PlannedSec`, `RunSec`, `StdRunSec`, `TotalParts`, `RejectParts`, `BreakdownCount`, `RepairActionCount`, `RepairSec`, `WaitPartsSec`, `WaitPartsEventCount`, `MinorStopCount`, `MinorStopSec`, `PmSec`, `PartsCostVnd`, `MesOnlinePct`, `IsLocked`, `LockedAt`, `LockedBy`).
   - **Thủ tục `dbo.usp_SnapshotEquipKpiMonth @YearMonth, @Lock, @User`**: tính từ `OeeShift` + `StatusEvent` + `EquipBreakdownLog` + `CommStat` và ghi/cập nhật vào `EquipKpiMonthly`. Tháng đã `IsLocked = 1` sẽ đọc tức thì từ snapshot (không bị ảnh hưởng khi `StatusEvent` bị dọn sau 2 năm).
   - **Tự động chốt tháng**: `MesWeb` tự động chạy `usp_SnapshotEquipKpiMonth` cho tháng trước vào ngày mùng 1 hàng tháng (kèm nút **Chốt tháng / Mở khóa** cho Quản trị).

---

## 3. Thiết kế Backend, Giao diện Web & Tích hợp

### 3.1. Backend (`src\MesWeb\KpiEquip.cs` + `Access.cs`)
- Trang mới `#kpiequip` trong nhóm **Hiệu suất & Báo cáo** (quyền Xem: mọi vai trò; quyền Sửa/Tạo phiếu sự cố: Kỹ thuật trở lên; quyền Chốt tháng/Sửa mục tiêu: Quản trị).
- API:
  - `GET /api/kpiequip/summary?month=YYYY-MM&months=1` (xem 1 tháng, Quý, Năm hoặc Rolling 12M)
  - `GET /api/kpiequip/machines?month=YYYY-MM` (bảng chi tiết 37–40 máy + Rolling 12M)
  - `GET /api/kpiequip/trend?months=36&machineId=0` (xu hướng 12–36 tháng toàn xưởng hoặc từng máy)
  - `GET/POST/PUT/DELETE /api/kpiequip/breakdowns` (Nhật ký hỏng hóc & linh kiện + nút tạo nhanh từ `StatusEvent`)
  - `GET/PUT /api/kpiequip/targets` (chỉnh mục tiêu KPI theo năm)
  - `POST /api/kpiequip/snapshot` (chốt hoặc tính lại snapshot tháng)
  - `GET /api/kpiequip/export?month=YYYY-MM` (xuất Excel `.xlsx` 5 sheet: *Tổng quan KPI*, *Danh sách Máy*, *Chi tiết KPI Máy*, *Nhật ký Hỏng hóc & Linh kiện*, *Xu hướng 36 Tháng*)

### 3.2. Giao diện Web (`src\MesWeb\wwwroot\js\kpi-equip.js`)
4 tab gọn gàng, tối ưu cả PC lẫn điện thoại, không thêm chữ giải thích thừa:
1. **Tổng quan KPI**: chọn tháng/quý/năm, 15 chỉ số kèm mục tiêu & trạng thái Đạt/Cảnh báo/Chưa đạt, bảng phân tích 4 nhóm nguyên nhân + nút **Chốt tháng** & **Xuất Excel**.
2. **Chi tiết 37–40 Máy**: bảng `grid()` đầy đủ OEE, A, P, Q, MTBF (tháng + 12M), MTBR, MTBI, MTTR, MWT, Dừng ngắn, Chi phí LK; bấm dòng máy xem ngay biểu đồ xu hướng 36 tháng của máy đó.
3. **Nhật ký Hỏng hóc & Linh kiện**: danh sách sự cố đang mở / đã xử lý, thêm/sửa phiếu nhanh, hiển thị tự động giờ sửa & giờ chờ linh kiện xuyên tháng, lọc theo máy / nhóm nguyên nhân / cụm linh kiện.
4. **Xu hướng 3 Năm (36 Tháng)**: biểu đồ đường `OEE`, `MTBF`, `MTBR`, `MTBI`, `MTTR`, `MWT` và cột `Chi phí linh kiện` theo từng tháng (12M / 24M / 36M), kèm nút cài đặt Mục tiêu KPI.

### 3.3. Tích hợp `MesAgent AI` & Grafana (GĐ 2 nối tiếp)
- View `dbo.vw_EquipKpiMonthly` để Grafana vẽ Dashboard xu hướng 3 năm và `MesAgent AI` tra cứu trực tiếp MTBF/MTBR/MTBI khi người dùng hỏi trên `AgentChat`.

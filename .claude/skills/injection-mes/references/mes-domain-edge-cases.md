# Nghiệp vụ MES Ép Nhựa & Các Edge-Case Sống Còn

Dùng tài liệu này làm checklist bắt buộc khi lập đặc tả kỹ thuật và khi tự rà soát
`git diff` cho bất kỳ thay đổi nào liên quan đến Collector, PLC/Giao thức, OEE, Khuôn,
Cavity, CheckSheet, Web API hoặc SQL.

---

## 1. Bảo toàn Shot & Bù Shot khi Mất kết nối / SQL bận

1. **Phân biệt lỗi tạm và lỗi dữ liệu (`Core\Db.cs`)**:
   - `Db.IsDataError()` + `Alive()` coi timeout (`-2`), deadlock (`1205`), lock (`1222`),
     lỗi socket (`233`, `64`, `121`, `10053`, `10054`, `10060`) và `"connection is broken"`
     là **lỗi tạm** → giữ nguyên batch trong `BlockingCollection` (`MaxQueue=200000`,
     `BatchSize=200`) và thử lại sau 5 giây.
   - Chỉ loại bỏ lệnh khi chắc chắn là lỗi dữ liệu để không làm mất shot khi SQL bận hoặc
     chớp mạng.
2. **Nhảy bộ đếm & Bù shot sau sự cố (`MachineRunner.Process()`)**:
   - `0 < d <= maxShotJump` (500): ghi shot bình thường.
   - `d > 500` nhưng `<= MaxRecoverShots` (`min(20000, outageSec / max(5, 0.8 * stdCycle))`):
     **bù shot** với `CycleTimeSec = null` để không làm méo chu kỳ trung bình.
   - Vượt `MaxRecoverShots` hoặc giảm mạnh: reset mốc đếm.
   - `d < 0 && counter <= 5`: nhận diện máy vừa reset bộ đếm về 0.
3. **Chống quay vòng thanh ghi 16-bit Modbus (`ModbusIoDriver.cs`)**:
   - Khi `_raw16 - n > 32768`, cộng dồn `65536` để không mất shot khi bộ đếm tràn 65535.
4. **Chuyển giao luồng khi đổi cấu hình máy (`CollectorHost.Sync`)**:
   - Bắt buộc chờ luồng `MachineRunner` cũ kết thúc (`IsAlive == false`) trước khi khởi
     chạy luồng mới, đồng thời gọi `TakeOver(old)` để kế thừa `_lastCounter`, `_lastShot`,
     `_status` trong RAM — tránh 2 luồng cùng đọc 1 máy hoặc đọc `MachineLive` trễ gây
     đếm trùng shot.
5. **Ghi `Offline` khi dừng dịch vụ**:
   - Khi dừng Collector (`_writeOfflineOnStop`) hoặc mở lại sau > `offlineOnStopSec`
     (120s), ghi trạng thái `Offline` tính từ `LastUpdate` để không tính nhầm thời gian
     tắt dịch vụ thành `Running`.

---

## 2. Máy trạng thái & Các bẫy thực tế trên máy ép nhựa

1. **Cửa sổ chạy (`window`)**:
   - `max(runWindowFactor * stdCycle, runWindowMinSec)` (mặc định `max(2 × chu kỳ chuẩn, 30s)`),
     hoặc `120s` khi máy chưa gắn khuôn.
2. **Lùi mốc thời gian bắt đầu dừng (`at`)**:
   - Khi hết shot mà máy vẫn ở chế độ Auto → ghi `StartTime` của `Idle`/`Alarm` lùi về
     `_lastShot + (stdCycle ?? lastCycle)` (kẹp trong `[_since, now]`). Không cộng thừa
     cửa sổ chờ vào `RunSec` (nếu không sẽ gây Availability cao giả và Performance thấp giả).
3. **Máy mở cửa lấy hàng bằng tay (FANUC `EMERGENCY`)**:
   - Hệ thống tự nhận diện máy chạy bán tự động mở cửa khi có `>= 5` lần chuỗi
     `EMERGENCY → ra shot` trong 2 giờ (`emgOnly && doorLike`).
   - Mở cửa `<= 1 chu kỳ` (hoặc `60s` nếu chưa có chu kỳ chuẩn) → giữ trạng thái `Running`.
   - Mở cửa vượt ngưỡng → ghi nhận toàn bộ khoảng mở cửa là `Idle` `"MỞ CỬA"` lùi từ
     `_doorSince`.
4. **Cảnh báo không làm dừng sản xuất**:
   - `ODBST.alarm == 2` (`BATTERY LOW`): chỉ cập nhật `WarningText`, **không** chuyển
     máy sang `Alarm`.
   - Bất kỳ alarm nào xuất hiện khi máy vẫn đang ra shot (`producing`): vẫn ghi vào
     `dbo.AlarmLog` nhưng giữ trạng thái máy là `Running`.

---

## 3. Đặc thù 4 giao thức máy đúc

1. **FANUC FOCAS2 (`FocasDriver.cs`, `Focas2.cs` — TCP 8193, DLL x86)**:
   - Gom nhóm đọc PMC thành `PmcRange` (`MaxRangeBytes=200`, `MaxGapBytes=48`: 88–105 tag
     chỉ tốn ~11 lần gọi).
   - Tách chu kỳ đọc Fast (1s) và Slow (`SetpointIntervalSec=5s`).
   - Lỗi `EW_BUSY (-1)` / `EW_RESET (-2)` trên dải PMC chỉ bỏ qua chu kỳ đó, **KHÔNG**
     tách vĩnh viễn thành đọc lẻ từng tag; chỉ tách dải khi gặp lỗi địa chỉ thật để 1 tag
     sai không làm mất các tag lân cận.
   - Bù áp suất theo đường kính trục vít: nhân hệ số `(PressRefDiameter / ScrewDiameter)^2`
     (ví dụ chuẩn D36 sang D32 nhân `1.2656`), hỗ trợ kiểu `MsSec` và `UWord`.
2. **Sumitomo iii-System (`SumitomoDriver.cs`, `SumitomoServer`)**:
   - **Kiến trúc TCP đảo chiều**: máy đúc là TCP Client chủ động kết nối tới Collector
     (Server lắng nghe 4 cổng `8501` Sync `0x10`, `8502` Async `0x11`, `8504`/`8505` Dtp
     `0x12`).
   - Định danh máy theo IP nguồn; map CSV shot theo bản ghi loại 5 (`ItemList`).
   - `PushItemList` qua cổng `8505`: **tối đa 96 mã**, **CẤM** các mã servo `K100–K599`.
3. **Euromap 63 (`Em63Driver.cs`)**:
   - Qua `FolderTransport` (ghi `.tmp` rồi rename nguyên tử để tránh máy đọc file dở dang)
     hoặc `FtpTransport`, trao đổi `SESSxxxx.REQ` / `.RSP` và `COLLECT.DAT`.
   - Các tag bắt đầu bằng `"Set"` được phân loại là `Setpoint`.
4. **Modbus TCP (`ModbusIoDriver.cs` — TCP 502)**:
   - Tự cài `ModbusTcpClient` (FC01–04), hỗ trợ chế độ `Counter` (32-bit hoặc 16-bit có
     chống tràn) và `Edge` (bắt sườn lên DI).

---

## 4. Debounce Thông số cài đặt (`Setpoint`)

- `TrackSetpoints` trong `MachineRunner.cs` chỉ ghi `dbo.ParamChange` khi
  `SlowRefreshed == true` **và** giá trị mới xuất hiện ổn định ở **2 lần đọc liên tiếp**
  (`_setPending`). Không bỏ cơ chế debounce này khi mở rộng theo dõi thông số.

---

## 5. Khuôn, Cavity, OEE & Tem QR

1. **Sản lượng & Cavity / Khóa Cavity**:
   - `TotalParts = ShotDelta * Cavity` (với `Mold.Cavity > 0`, `StdCycleSec > 0`).
   - Nếu thêm/sửa tính năng **bit cavity / khóa cavity (cavity disable)**: bắt buộc đồng
     bộ số cavity hoạt động theo mốc thời điểm của shot ở **cả 3 nơi**: `dbo.usp_CalcOee`,
     `ShotHour.cs`, và kiểm tra trần phế phẩm `Reject <= TotalParts` trong `Analysis.cs`.
2. **Ràng buộc 1 khuôn chỉ nằm trên 1 máy tại 1 thời điểm**:
   - `Api.CheckMoldFree()` kiểm tra chồng khoảng thời gian trên `dbo.vw_MoldInterval` cho
     **cả thao tác thêm lẫn thao tác xóa** `MoldChange`.
   - Tháo khuôn được biểu diễn bằng dòng `MoldChange` có `MoldId IS NULL` → mọi truy vấn
     kết nối khuôn **phải dùng `LEFT JOIN dbo.Mold`**.
3. **Tính OEE (`dbo.usp_CalcOee`)**:
   - `PlannedSec = ElapsedSec - BreakSec - PlannedStopSec`.
   - Kẹp `A`, `P`, `Q <= 1`; đặt `P = NULL` nếu trong ca có shot chưa gắn khuôn.
   - Phải xử lý đúng **ca qua đêm** (`EndTime <= StartTime`).
   - Khi sửa/xóa `Reject` hoặc gán/đổi lý do dừng cho ca đã qua, bắt buộc gọi
     `AnalysisApi.RecalcOee` (trong phạm vi ≤ 93 ngày).
4. **Khớp tem QR khuôn (`Qr.cs`)**:
   - Dùng `Mold.AssetCode` (từ SQL 51, để trống tự điền `UPPER(Code)`).
   - `QrApi.FindMold()` khớp chính xác trước, sau đó mới thử bỏ hậu tố `"01"` để tương
     thích tem cũ.

---

## 6. Race Condition, Bảo mật & Hiệu năng

- **JSON DoS**: giữ `MiniJson.MaxDepth = 64` (chống StackOverflow).
- **Chống brute-force & race khi đăng nhập (`Auth.cs`)**: `LoginThrottle` tăng bộ đếm
  **TRƯỚC** khi verify mật khẩu; dùng constant-time compare + dummy hash chống user
  enumeration; `RememberTokens` lưu SHA-256 và xoay mã mới mỗi lần dùng (guard 2 phút,
  grace 1 ngày).
- **CSRF**: mọi API khác `GET` bắt buộc kiểm tra header `X-MES: 1`.
- **Frontend (`app.js`)**:
  - Khóa nút submit trong lúc đang gọi API (chống nhấn Enter / double-click tạo 2 bản ghi).
  - Hủy hoặc bỏ qua response đến muộn khi người dùng đổi máy / đổi bộ lọc nhanh.
  - CheckSheet đồng bộ offline (IndexedDB): **không tự ghi đè** khi phát hiện xung đột
    phiên bản/dữ liệu — phải hiển thị rõ nút `"Gửi đè"` để người dùng quyết định.
  - Xuất CSV: trung hòa ký tự đầu công thức (`=`, `+`, `-`, `@`) chống CSV formula injection.
- **Hiệu năng SQL**:
  - **Tránh** correlated subquery hoặc `CROSS APPLY` lên CTE chứa window function (lỗi này
    từng làm trang Lý do dừng chậm 78 giây trước khi tối ưu xuống 70 ms).
  - Luôn chặn giới hạn khoảng thời gian truy vấn (mặc định ≤ 366 ngày; downtime ≤ 93 ngày).
  - Dọn dữ liệu cũ theo từng lô nhỏ `TOP (4000)` (`usp_PurgeOldData`) để tránh khóa bảng
    và phình log.

/* =====================================================================
   InjectionMES – 99_SelfTest.sql
   Tự kiểm tra phần tính OEE và các view trên chính server của bạn.
   Chạy sau khi cài database:   Scripts\SUA_SQL_2025.bat (tu chay) hoac: sqlcmd -S .\SQLEXPRESS01 -E -C -f 65001 -i 99_SelfTest.sql
   Script tạo dữ liệu thử trong một transaction rồi HỦY (ROLLBACK) – không để lại gì trong database.

   Kịch bản (ngày hôm qua): ca thử 08:00–16:00, nghỉ 12:00–13:00; máy chạy 08:00–14:00 rồi dừng;
   900 shot, khuôn chu kỳ chuẩn 22 s, 2 cavity, 36 sản phẩm lỗi.
   Kết quả đúng:  A = 360/420 = 85,71%   P = 900×22/21600 = 91,67%   Q = 1764/1800 = 98,00%   OEE = 77,00%
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @d date = DATEADD(day, -1, CAST(SYSDATETIME() AS date));
DECLARE @d0 datetime2(0) = CAST(@d AS datetime2(0));
DECLARE @machine int, @mold int, @shift int, @fail int = 0;

UPDATE dbo.Shift SET Active = 0;                                   -- tạm tắt các ca thật (sẽ được hoàn lại)
INSERT dbo.Shift (Name, StartTime, EndTime) VALUES (N'__TEST__', '08:00', '16:00');
SET @shift = SCOPE_IDENTITY();
INSERT dbo.ShiftBreak (ShiftId, Name, StartTime, EndTime) VALUES (@shift, N'nghỉ', '12:00', '13:00');

INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__TEST__', N'Máy thử', 1);          -- không mẫu cấu hình = Collector không đọc (SQL 39)
SET @machine = SCOPE_IDENTITY();
INSERT dbo.Mold (Code, ProductName, Cavity, StdCycleSec) VALUES (N'__TEST__', N'thử', 2, 22);
SET @mold = SCOPE_IDENTITY();
INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@machine, @mold, DATEADD(hour, 7, @d0));

INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES
    (@machine, DATEADD(hour,  8, @d0), 1),      -- Chạy từ 08:00
    (@machine, DATEADD(hour, 14, @d0), 2);      -- Dừng từ 14:00
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec, Params)
VALUES (@machine, DATEADD(hour, 10, @d0), 900, 900, 22.1, N'{"Cushion_mm":3.2}');
INSERT dbo.Reject (MachineId, ShiftDate, ShiftId, Qty) VALUES (@machine, @d, @shift, 36);

EXEC dbo.usp_CalcOee @FromDate = @d, @ToDate = @d;

DECLARE @A decimal(6,4), @P decimal(6,4), @Q decimal(6,4), @O decimal(6,4), @run int, @plan int, @brk int, @shots int, @parts int;
SELECT @A = Availability, @P = Performance, @Q = Quality, @O = OEE,
       @run = RunSec, @plan = PlannedSec, @brk = BreakSec, @shots = Shots, @parts = TotalParts
FROM dbo.OeeShift WHERE MachineId = @machine AND ShiftDate = @d AND ShiftId = @shift;

PRINT N'--- Kết quả tính OEE ---';
PRINT N'Thời gian kế hoạch (s): ' + ISNULL(CAST(@plan AS varchar(20)), 'NULL') + N'   (đúng: 25200)';
PRINT N'Giờ nghỉ (s)          : ' + ISNULL(CAST(@brk  AS varchar(20)), 'NULL') + N'   (đúng: 3600)';
PRINT N'Thời gian chạy (s)    : ' + ISNULL(CAST(@run  AS varchar(20)), 'NULL') + N'   (đúng: 21600)';
PRINT N'Shot / sản phẩm       : ' + ISNULL(CAST(@shots AS varchar(20)), 'NULL') + ' / ' + ISNULL(CAST(@parts AS varchar(20)), 'NULL') + N'   (đúng: 900 / 1800)';
PRINT N'A = ' + ISNULL(CAST(@A AS varchar(20)), 'NULL') + N'   (đúng: 0.8571)';
PRINT N'P = ' + ISNULL(CAST(@P AS varchar(20)), 'NULL') + N'   (đúng: 0.9167)';
PRINT N'Q = ' + ISNULL(CAST(@Q AS varchar(20)), 'NULL') + N'   (đúng: 0.9800)';
PRINT N'OEE = ' + ISNULL(CAST(@O AS varchar(20)), 'NULL') + N' (đúng: 0.7700)';

IF ISNULL(@plan, -1) <> 25200 OR ISNULL(@brk, -1) <> 3600 OR ISNULL(@run, -1) <> 21600
   OR ISNULL(@shots, -1) <> 900 OR ISNULL(@parts, -1) <> 1800
   OR ABS(ISNULL(@A, 0) - 0.8571) > 0.0006 OR ABS(ISNULL(@P, 0) - 0.9167) > 0.0006
   OR ABS(ISNULL(@Q, 0) - 0.9800) > 0.0006 OR ABS(ISNULL(@O, 0) - 0.7700) > 0.0011
BEGIN SET @fail += 1; PRINT N'>>> SAI: tính OEE'; END

/* Kịch bản 2–4 (29/11/2026): dừng KHONGKH vắt qua giờ nghỉ, KHONGKH cả ca kèm Offline, tự nối > 36 giờ */
IF NOT EXISTS (SELECT 1 FROM dbo.StopReason WHERE Code = 'KHONGKH')
    INSERT dbo.StopReason (Code, Name, Category, IsPlanned) VALUES ('KHONGKH', N'Không có kế hoạch sản xuất', N'Kế hoạch', 1);
ELSE
    UPDATE dbo.StopReason SET IsPlanned = 1 WHERE Code = 'KHONGKH';

DECLARE @m2 int, @m3 int, @m4 int;
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__TEST2__', N'Máy thử KHONGKH 1 phần', 1);
SET @m2 = SCOPE_IDENTITY();
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__TEST3__', N'Máy thử KHONGKH cả ca', 1);
SET @m3 = SCOPE_IDENTITY();
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__TEST4__', N'Máy thử ngắt tự nối bán tự động', 1);
SET @m4 = SCOPE_IDENTITY();
INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@m2, @mold, DATEADD(hour, 7, @d0));

/* @m2: chạy 08:00–10:30 (2,5h = 9000s), hỏng 10:30–11:00 (0,5h = 1800s), KHONGKH 11:00–16:00 (5h vắt qua nghỉ 12:00–13:00)
   Đúng: BreakSec=3600, PlannedStopSec=14400 (4h ngoài giờ nghỉ), PlannedSec=10800 (3h), A=9000/10800=0.8333 */
INSERT dbo.StatusEvent (MachineId, StartTime, Status, ReasonCode) VALUES
    (@m2, DATEADD(hour, 8, @d0), 1, NULL),
    (@m2, DATEADD(minute, 630, @d0), 3, NULL),
    (@m2, DATEADD(hour, 11, @d0), 2, 'KHONGKH');

/* @m3: dừng KHONGKH từ 4 ngày trước (> 36h), sang Offline (NULL) 2 ngày trước, sang Idle (NULL) lúc 07:00, sang Offline (NULL) lúc 10:00
   Đúng: usp_InheritStopReason tự nối KHONGKH cho cả Offline/Idle mà không lặp "(tự nối)", cả ca PlannedSec=0, A=NULL, OEE=NULL */
INSERT dbo.StatusEvent (MachineId, StartTime, Status, ReasonCode, Note, UpdatedBy) VALUES
    (@m3, DATEADD(day, -4, @d0), 2, 'KHONGKH', N'Hết đơn', N'admin'),
    (@m3, DATEADD(day, -2, @d0), 0, NULL, NULL, NULL),
    (@m3, DATEADD(hour, 7, @d0), 2, NULL, NULL, NULL),
    (@m3, DATEADD(hour, 10, @d0), 0, NULL, NULL, NULL);

/* @m4: KHONGKH rồi chạy bán tự động 3 đoạn x 50s (=150s >= 120s, mỗi đoạn < 120s) xen dừng ngắn, rồi dừng tiếp lúc 09:00
   Đúng: sự kiện dừng lúc 09:00 KHÔNG bị tự nối KHONGKH vì tổng thời gian chạy tích lũy đã >= 120s */
INSERT dbo.StatusEvent (MachineId, StartTime, Status, ReasonCode, UpdatedBy) VALUES
    (@m4, DATEADD(hour, 7, @d0), 2, 'KHONGKH', N'admin'),
    (@m4, DATEADD(second, 28800, @d0), 1, NULL, NULL),
    (@m4, DATEADD(second, 28850, @d0), 2, NULL, NULL),
    (@m4, DATEADD(second, 28860, @d0), 1, NULL, NULL),
    (@m4, DATEADD(second, 28910, @d0), 2, NULL, NULL),
    (@m4, DATEADD(second, 28920, @d0), 1, NULL, NULL),
    (@m4, DATEADD(second, 28970, @d0), 2, NULL, NULL);

IF OBJECT_ID(N'dbo.usp_InheritStopReason', N'P') IS NOT NULL
    EXEC dbo.usp_InheritStopReason @RunSec = 120, @IncludeOffline = 1, @MaxSpanDays = 30;
EXEC dbo.usp_CalcOee @FromDate = @d, @ToDate = @d;

DECLARE @p2 int, @ps2 int, @a2 decimal(6,4), @p3 int, @ps3 int, @a3 decimal(6,4), @o3 decimal(6,4);
SELECT @p2 = PlannedSec, @ps2 = PlannedStopSec, @a2 = Availability
FROM dbo.OeeShift WHERE MachineId = @m2 AND ShiftDate = @d AND ShiftId = @shift;
SELECT @p3 = PlannedSec, @ps3 = PlannedStopSec, @a3 = Availability, @o3 = OEE
FROM dbo.OeeShift WHERE MachineId = @m3 AND ShiftDate = @d AND ShiftId = @shift;

PRINT N'KHONGKH vắt qua nghỉ – PlannedStop=' + ISNULL(CAST(@ps2 AS varchar(20)), 'NULL') + N' (14400), Planned=' + ISNULL(CAST(@p2 AS varchar(20)), 'NULL') + N' (10800), A=' + ISNULL(CAST(@a2 AS varchar(20)), 'NULL') + N' (0.8333)';
IF ISNULL(@ps2, -1) <> 14400 OR ISNULL(@p2, -1) <> 10800 OR ABS(ISNULL(@a2, 0) - 0.8333) > 0.0006
BEGIN SET @fail += 1; PRINT N'>>> SAI: trừ kép giờ nghỉ khi dừng KHONGKH'; END

IF OBJECT_ID(N'dbo.usp_InheritStopReason', N'P') IS NOT NULL
BEGIN
    DECLARE @inhCnt int = (SELECT COUNT(*) FROM dbo.StatusEvent WHERE MachineId = @m3 AND ReasonCode = 'KHONGKH');
    DECLARE @dupTag int = (SELECT COUNT(*) FROM dbo.StatusEvent WHERE MachineId = @m3 AND UpdatedBy LIKE N'%(tự nối)%(tự nối)%');
    DECLARE @m4Final varchar(10) = (SELECT TOP (1) ReasonCode FROM dbo.StatusEvent WHERE MachineId = @m4 ORDER BY StartTime DESC, Id DESC);
    PRINT N'Tự nối >36h + Offline – số dòng KHONGKH=' + CAST(@inhCnt AS varchar(10)) + N' (4), Planned=' + ISNULL(CAST(@p3 AS varchar(20)), 'NULL') + N' (0), OEE=' + ISNULL(CAST(@o3 AS varchar(20)), 'NULL') + N' (NULL)';
    PRINT N'Ngắt tự nối bán tự động (>=120s tích lũy) – dòng cuối ReasonCode=' + ISNULL(@m4Final, 'NULL') + N' (NULL)';
    IF @inhCnt <> 4 OR @dupTag > 0 OR ISNULL(@p3, -1) <> 0 OR ISNULL(@ps3, -1) <> 25200 OR @a3 IS NOT NULL OR @o3 IS NOT NULL OR @m4Final IS NOT NULL
    BEGIN SET @fail += 1; PRINT N'>>> SAI: tự nối >36h, KHONGKH cả ca kèm Offline hoặc ngắt tự nối bán tự động'; END
END

/* View khoảng trạng thái: lần Chạy phải kết thúc đúng lúc bắt đầu Dừng */
IF NOT EXISTS (SELECT 1 FROM dbo.vw_StatusInterval
               WHERE MachineId = @machine AND Status = 1 AND EndTime = DATEADD(hour, 14, @d0))
BEGIN SET @fail += 1; PRINT N'>>> SAI: vw_StatusInterval'; END

/* View tổng quan: phải có máy thử kèm khuôn */
IF NOT EXISTS (SELECT 1 FROM dbo.vw_MachineOverview WHERE MachineId = @machine AND MoldCode = N'__TEST__')
BEGIN SET @fail += 1; PRINT N'>>> SAI: vw_MachineOverview'; END

/* Đổi giờ cho Grafana: UTC → giờ địa phương (+7) → UTC */
IF dbo.fn_ToLocal('2026-01-01T00:00:00Z') <> '2026-01-01T07:00:00'
   OR dbo.fn_ToUtc('2026-01-01T07:00:00') <> '2026-01-01T00:00:00'
BEGIN SET @fail += 1; PRINT N'>>> SAI: fn_ToLocal / fn_ToUtc'; END

/* Đọc thông số JSON của shot (dùng trong Grafana và MesAdmin) */
IF NOT EXISTS (SELECT 1 FROM dbo.Shot s CROSS APPLY OPENJSON(s.Params) j
               WHERE s.MachineId = @machine AND j.[key] = 'Cushion_mm' AND TRY_CAST(j.[value] AS float) = 3.2)
BEGIN SET @fail += 1; PRINT N'>>> SAI: OPENJSON trên Shot.Params'; END

/* Bảng bản 2 (nếu đã chạy 05_Upgrade_v2.sql): bộ thông số cài đặt tại một thời điểm */
IF OBJECT_ID(N'dbo.ParamChange') IS NOT NULL
BEGIN
    INSERT dbo.ParamCurrent (MachineId, ParamName, Kind, Value, UpdatedAt) VALUES (@machine, N'HoldPress_Set', 'Setpoint', 60, SYSDATETIME());
    INSERT dbo.ParamChange (MachineId, Ts, ParamName, OldValue, NewValue) VALUES
        (@machine, DATEADD(hour,  9, @d0), N'HoldPress_Set', 50, 55),
        (@machine, DATEADD(hour, 11, @d0), N'HoldPress_Set', 55, 60);
    DECLARE @v8 float, @v10 float, @v12 float;
    SELECT @v8 = COALESCE(b.NewValue, a.OldValue, pc.Value) FROM dbo.ParamCurrent pc
      OUTER APPLY (SELECT TOP (1) c.NewValue FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts <= DATEADD(hour, 8, @d0) ORDER BY c.Ts DESC) b
      OUTER APPLY (SELECT TOP (1) c.OldValue FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts >  DATEADD(hour, 8, @d0) ORDER BY c.Ts ASC) a
      WHERE pc.MachineId = @machine;
    SELECT @v10 = COALESCE(b.NewValue, a.OldValue, pc.Value) FROM dbo.ParamCurrent pc
      OUTER APPLY (SELECT TOP (1) c.NewValue FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts <= DATEADD(hour, 10, @d0) ORDER BY c.Ts DESC) b
      OUTER APPLY (SELECT TOP (1) c.OldValue FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts >  DATEADD(hour, 10, @d0) ORDER BY c.Ts ASC) a
      WHERE pc.MachineId = @machine;
    SELECT @v12 = COALESCE(b.NewValue, a.OldValue, pc.Value) FROM dbo.ParamCurrent pc
      OUTER APPLY (SELECT TOP (1) c.NewValue FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts <= DATEADD(hour, 12, @d0) ORDER BY c.Ts DESC) b
      OUTER APPLY (SELECT TOP (1) c.OldValue FROM dbo.ParamChange c WHERE c.MachineId = pc.MachineId AND c.ParamName = pc.ParamName AND c.Ts >  DATEADD(hour, 12, @d0) ORDER BY c.Ts ASC) a
      WHERE pc.MachineId = @machine;
    PRINT N'Thông số cài đặt lúc 08h / 10h / 12h: ' + ISNULL(CAST(@v8 AS varchar(20)), 'NULL') + ' / ' + ISNULL(CAST(@v10 AS varchar(20)), 'NULL') + ' / ' + ISNULL(CAST(@v12 AS varchar(20)), 'NULL') + N'   (đúng: 50 / 55 / 60)';
    IF ISNULL(@v8, 0) <> 50 OR ISNULL(@v10, 0) <> 55 OR ISNULL(@v12, 0) <> 60
    BEGIN SET @fail += 1; PRINT N'>>> SAI: tra thông số cài đặt tại thời điểm'; END

    /* Lệnh cập nhật ParamCurrent mà dịch vụ thu thập dùng */
    DECLARE @vj nvarchar(max) = N'{"HoldPress_Set":61,"NozzleTemp_C":230.5}', @kj nvarchar(max) = N'{"HoldPress_Set":"Setpoint"}';
    MERGE dbo.ParamCurrent AS t USING (
        SELECT v.[key] AS n, TRY_CAST(v.[value] AS float) AS val, ISNULL(k.[value], 'Process') AS kind
        FROM OPENJSON(@vj) v LEFT JOIN OPENJSON(@kj) k ON k.[key] = v.[key] COLLATE DATABASE_DEFAULT) AS s
      ON t.MachineId = @machine AND t.ParamName = s.n COLLATE DATABASE_DEFAULT
      WHEN MATCHED THEN UPDATE SET Value = s.val, Kind = s.kind, UpdatedAt = SYSDATETIME()
      WHEN NOT MATCHED THEN INSERT (MachineId, ParamName, Kind, Value, UpdatedAt) VALUES (@machine, s.n, s.kind, s.val, SYSDATETIME());
    IF (SELECT COUNT(*) FROM dbo.ParamCurrent WHERE MachineId = @machine) <> 2
       OR NOT EXISTS (SELECT 1 FROM dbo.ParamCurrent WHERE MachineId = @machine AND ParamName = N'HoldPress_Set' AND Value = 61 AND Kind = 'Setpoint')
       OR NOT EXISTS (SELECT 1 FROM dbo.ParamCurrent WHERE MachineId = @machine AND ParamName = N'NozzleTemp_C' AND Kind = 'Process')
    BEGIN SET @fail += 1; PRINT N'>>> SAI: cập nhật ParamCurrent'; END
END
ELSE PRINT N'(Chưa chạy 05_Upgrade_v2.sql – bỏ qua phần kiểm tra thông số)';

ROLLBACK TRANSACTION;
PRINT N'';
IF @fail = 0 PRINT N'=== TẤT CẢ ĐỀU ĐÚNG – dữ liệu thử đã được hủy ===';
ELSE PRINT N'=== CÓ ' + CAST(@fail AS nvarchar(10)) + N' MỤC SAI – gửi lại toàn bộ kết quả trên để được sửa. Dữ liệu thử đã được hủy ===';
GO

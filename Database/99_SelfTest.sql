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
/* SQL 123: tắt giãn cách inheritMinGapSec trong lúc thử (gọi usp_InheritStopReason nhiều lần liên tiếp); transaction tự hủy */
UPDATE dbo.WebSetting SET Value = JSON_MODIFY(Value, '$.inheritMinGapSec', 0) WHERE Name = N'System' AND ISJSON(Value) = 1;

DECLARE @d date = DATEADD(day, -1, CAST(SYSDATETIME() AS date));
IF DATEDIFF(day, '19000107', @d) % 7 = 0 SET @d = DATEADD(day, -1, @d);   -- chọn ngày thường (tránh Chủ nhật mặc định nghỉ)
DECLARE @d0 datetime2(0) = CAST(@d AS datetime2(0));
DECLARE @machine int, @mold int, @shift int, @fail int = 0;
IF OBJECT_ID(N'dbo.WorkCalendar') IS NOT NULL EXEC sp_executesql N'DELETE FROM dbo.WorkCalendar WHERE WorkDate = @d', N'@d date', @d = @d;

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

/* Gói S3 (03/12/2026) B3.1: 3 shot thiếu khuôn đầu ca + 100 shot có khuôn -> P, OEE KHÔNG NULL, P tính trên shot có khuôn.
   Máy __TEST7__ chạy 08:00-10:00; khuôn (22 s, 2 cavity) lắp lúc 09:00; 3 shot lúc 08:10 chưa có khuôn; 100 shot lúc 09:30.
   Đúng: Shots=103, TotalParts=3x1+100x2=203, StdRunSec quy đổi = 2200x103/100 = 2266, P = 2266/7200 = 0.3147, A = 7200/25200 = 0.2857, OEE = 0.0899 */
DECLARE @m7 int, @p7 decimal(6,4), @o7 decimal(6,4), @sh7 int, @pt7 int;
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__TEST7__', N'Máy thử thiếu khuôn đầu ca', 1);
SET @m7 = SCOPE_IDENTITY();
INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@m7, @mold, DATEADD(hour, 9, @d0));
INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES (@m7, DATEADD(hour, 8, @d0), 1), (@m7, DATEADD(hour, 10, @d0), 2);
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES
    (@m7, DATEADD(minute, 490, @d0), 1, 1, 22), (@m7, DATEADD(minute, 491, @d0), 2, 1, 22), (@m7, DATEADD(minute, 492, @d0), 3, 1, 22),
    (@m7, DATEADD(minute, 570, @d0), 103, 100, 22);
EXEC dbo.usp_CalcOee @FromDate = @d, @ToDate = @d;
SELECT @p7 = Performance, @o7 = OEE, @sh7 = Shots, @pt7 = TotalParts FROM dbo.OeeShift WHERE MachineId = @m7 AND ShiftDate = @d AND ShiftId = @shift;
PRINT N'Thiếu khuôn đầu ca: Shots=' + ISNULL(CAST(@sh7 AS varchar(20)), 'NULL') + N' (103), Parts=' + ISNULL(CAST(@pt7 AS varchar(20)), 'NULL') + N' (203), P=' + ISNULL(CAST(@p7 AS varchar(20)), 'NULL') + N' (0.3147), OEE=' + ISNULL(CAST(@o7 AS varchar(20)), 'NULL') + N' (0.0899)';
IF ISNULL(@sh7, -1) <> 103 OR ISNULL(@pt7, -1) <> 203 OR @p7 IS NULL OR ABS(@p7 - 0.3147) > 0.0006 OR @o7 IS NULL OR ABS(@o7 - 0.0899) > 0.0006
BEGIN SET @fail += 1; PRINT N'>>> SAI: P / OEE khi có shot thiếu khuôn đầu ca (phải tính trên shot có khuôn)'; END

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
/* SQL 114: máy thử không KHSX, ít shot -> tạm tắt ngưỡng "chạy thử" (oeeNoPlanMinShots/Min = 0) để kiểm luật giờ nghỉ như cũ; transaction tự hủy */
IF OBJECT_ID(N'dbo.WebSetting', N'U') IS NOT NULL
    UPDATE dbo.WebSetting SET Value = JSON_MODIFY(JSON_MODIFY(Value, '$.oeeNoPlanMinShots', 0), '$.oeeNoPlanMinMin', 0) WHERE Name = N'System' AND ISJSON(Value) = 1;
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

/* Kịch bản 5–8 (29/11/2026 – SQL 53): Lịch sản xuất & OEE ngày Chủ nhật / ngày Lễ / tăng ca lẻ */
IF OBJECT_ID(N'dbo.WorkCalendar') IS NOT NULL
BEGIN
    DECLARE @sun date = DATEADD(day, -2, CAST(SYSDATETIME() AS date));
    WHILE DATEDIFF(day, '19000107', @sun) % 7 <> 0 SET @sun = DATEADD(day, -1, @sun);   -- Chủ nhật đã kết thúc gần nhất (>= 2 ngày trước)
    DECLARE @sat date = DATEADD(day, -1, @sun),
            @sat0 datetime2(0) = CAST(DATEADD(day, -1, @sun) AS datetime2(0)),
            @sun0 datetime2(0) = CAST(@sun AS datetime2(0));
    DECLARE @shDay int, @shNight int, @mSunIdle int, @mSunSpill int, @mSunOt int;

    UPDATE dbo.Shift SET Active = 0;
    INSERT dbo.Shift (Name, StartTime, EndTime) VALUES (N'__DAY__', '08:00', '20:00');
    SET @shDay = SCOPE_IDENTITY();
    INSERT dbo.Shift (Name, StartTime, EndTime) VALUES (N'__NIGHT__', '20:00', '08:00');
    SET @shNight = SCOPE_IDENTITY();

    /* Đặt cài đặt biên chuẩn trong transaction (sẽ ROLLBACK): CN nghỉ cả 2 ca, tăng ca lẻ >= 15 phút & >= 20 shot */
    IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
    BEGIN
        DELETE FROM dbo.WebSetting WHERE Name = N'System';
        INSERT dbo.WebSetting (Name, Value) VALUES (N'System', N'{"sundayDayOff":true,"sundayNightOff":true,"holidayAutoOvertime":true,"holidayOtMinMin":15,"holidayOtMinShots":20,"holidayOtHourMinMin":10,"inheritMinGapSec":0}');
    END

    EXEC sp_executesql N'DELETE FROM dbo.WorkCalendar WHERE WorkDate IN (@sat, @sun)', N'@sat date, @sun date', @sat = @sat, @sun = @sun;

    INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__SUN_IDLE__',  N'Máy nghỉ CN', 1);       SET @mSunIdle  = SCOPE_IDENTITY();
    INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__SUN_SPILL__', N'Máy chạy lố CN', 1);    SET @mSunSpill = SCOPE_IDENTITY();
    INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__SUN_OT__',    N'Máy tăng ca lẻ CN', 1); SET @mSunOt    = SCOPE_IDENTITY();
    INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES
        (@mSunIdle,  @mold, DATEADD(hour, 18, @sat0)),
        (@mSunSpill, @mold, DATEADD(hour, 18, @sat0)),
        (@mSunOt,    @mold, DATEADD(hour, 18, @sat0));

    /* Ca đêm Thứ 7 (20:00 T7 -> 08:00 CN): @mSunIdle chạy 10h rồi dừng lúc 06:00 sáng CN và nghỉ suốt CN */
    INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES
        (@mSunIdle, DATEADD(hour, 20, @sat0), 1),
        (@mSunIdle, DATEADD(hour,  6, @sun0), 2);
    INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec)
    VALUES (@mSunIdle, DATEADD(hour, 22, @sat0), 1500, 1500, 22);

    /* @mSunSpill: sáng CN chạy lố 5 phút (08:00->08:05, 10 shot < biên 15p/20 shot) rồi dừng cả CN */
    INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES
        (@mSunSpill, DATEADD(hour, 8, @sun0), 1),
        (@mSunSpill, DATEADD(minute, 485, @sun0), 2);
    INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec)
    VALUES (@mSunSpill, DATEADD(minute, 482, @sun0), 10, 10, 22);

    /* @mSunOt: sáng CN tăng ca lẻ 2 giờ (08:00->10:00, 300 shot >= biên 15p/20 shot) rồi dừng */
    INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES
        (@mSunOt, DATEADD(hour,  8, @sun0), 1),
        (@mSunOt, DATEADD(hour, 10, @sun0), 2);
    INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec)
    VALUES (@mSunOt, DATEADD(minute, 510, @sun0), 150, 150, 22), (@mSunOt, DATEADD(minute, 570, @sun0), 300, 150, 22);   -- 08:30 và 09:30: cả 2 giờ có shot

    EXEC dbo.usp_CalcOee @FromDate = @sat, @ToDate = @sun;

    DECLARE @sunTo datetime2(0) = DATEADD(day, 1, @sun0);
    EXEC dbo.usp_CalcShotHour @From = @sun0, @To = @sunTo;
    DECLARE @satPlan int, @satOee decimal(6,4),
            @sunIdlePlan int, @sunIdleOee decimal(6,4),
            @sunSpillPlan int, @sunSpillOee decimal(6,4), @sunSpillShots int,
            @sunOtPlan int, @sunOtOee decimal(6,4);

    SELECT @satPlan = PlannedSec, @satOee = OEE FROM dbo.OeeShift WHERE MachineId = @mSunIdle AND ShiftDate = @sat AND ShiftId = @shNight;
    SELECT @sunIdlePlan = PlannedSec, @sunIdleOee = OEE FROM dbo.OeeShift WHERE MachineId = @mSunIdle AND ShiftDate = @sun AND ShiftId = @shDay;
    SELECT @sunSpillPlan = PlannedSec, @sunSpillOee = OEE, @sunSpillShots = Shots FROM dbo.OeeShift WHERE MachineId = @mSunSpill AND ShiftDate = @sun AND ShiftId = @shDay;
    DECLARE @sunOtA decimal(6,4), @sunOtHourPlan int;
    SELECT @sunOtPlan = PlannedSec, @sunOtOee = OEE, @sunOtA = Availability FROM dbo.OeeShift WHERE MachineId = @mSunOt AND ShiftDate = @sun AND ShiftId = @shDay;
    SELECT @sunOtHourPlan = SUM(ElapsedSec - BreakSec - PlannedStopSec) FROM dbo.ShotHour
    WHERE MachineId = @mSunOt AND HourStart >= DATEADD(hour, 8, @sun0) AND HourStart < DATEADD(hour, 20, @sun0);

    PRINT N'Ca đêm T7 (20h T7->08h CN): Planned=' + ISNULL(CAST(@satPlan AS varchar(20)), 'NULL') + N' (43200), OEE=' + ISNULL(CAST(@satOee AS varchar(20)), 'NULL');
    PRINT N'CN nghỉ mặc định (@mSunIdle): Planned=' + ISNULL(CAST(@sunIdlePlan AS varchar(20)), 'NULL') + N' (0), OEE=' + ISNULL(CAST(@sunIdleOee AS varchar(20)), 'NULL') + N' (NULL)';
    PRINT N'CN chạy lố < biên (@mSunSpill): Planned=' + ISNULL(CAST(@sunSpillPlan AS varchar(20)), 'NULL') + N' (0), OEE=' + ISNULL(CAST(@sunSpillOee AS varchar(20)), 'NULL') + N' (NULL), Shots=' + ISNULL(CAST(@sunSpillShots AS varchar(20)), 'NULL') + N' (10)';
    PRINT N'CN tăng ca lẻ >= biên (@mSunOt): Planned=' + ISNULL(CAST(@sunOtPlan AS varchar(20)), 'NULL') + N' (7200 = tổng ShotHour ' + ISNULL(CAST(@sunOtHourPlan AS varchar(20)), 'NULL') + N'), A=' + ISNULL(CAST(@sunOtA AS varchar(20)), 'NULL') + N' (1), OEE=' + ISNULL(CAST(@sunOtOee AS varchar(20)), 'NULL');

    IF ISNULL(@satPlan, -1) <> 43200 OR @satOee IS NULL OR @satOee <= 0
       OR ISNULL(@sunIdlePlan, -1) <> 0 OR @sunIdleOee IS NOT NULL
       OR ISNULL(@sunSpillPlan, -1) <> 0 OR @sunSpillOee IS NOT NULL OR ISNULL(@sunSpillShots, -1) <> 10
       OR ISNULL(@sunOtPlan, -1) <> 7200 OR ISNULL(@sunOtHourPlan, -1) <> ISNULL(@sunOtPlan, -2) OR ISNULL(@sunOtA, 0) <> 1 OR @sunOtOee IS NULL OR @sunOtOee <= 0
    BEGIN SET @fail += 1; PRINT N'>>> SAI: logic OEE Chủ nhật mặc định / chạy lố / tăng ca lẻ'; END

    /* Kịch bản 7: Khai báo WorkCalendar Chủ nhật có KHSX riêng Ca ngày (@shDay), Ca đêm vẫn nghỉ */
    EXEC sp_executesql N'INSERT dbo.WorkCalendar (WorkDate, ShiftId, IsWorking, Note) VALUES (@sun, @sh, 1, N''Tăng ca Ca ngày CN'')',
        N'@sun date, @sh int', @sun = @sun, @sh = @shDay;
    -- Máy thử không có KHSX: tắt luật SQL 108 (oeeSkipNoPlan) để kiểm riêng lịch làm việc (ROLLBACK cuối file trả lại)
    UPDATE dbo.WebSetting SET Value = JSON_MODIFY(Value, '$.oeeSkipNoPlan', 'false') WHERE Name = N'System' AND ISJSON(Value) = 1;
    EXEC dbo.usp_CalcOee @FromDate = @sun, @ToDate = @sun;

    DECLARE @sunWorkDayPlan int, @sunWorkDayOee decimal(6,4), @sunOffNightPlan int, @sunOffNightOee decimal(6,4);
    SELECT @sunWorkDayPlan = PlannedSec, @sunWorkDayOee = OEE FROM dbo.OeeShift WHERE MachineId = @mSunIdle AND ShiftDate = @sun AND ShiftId = @shDay;
    SELECT @sunOffNightPlan = PlannedSec, @sunOffNightOee = OEE FROM dbo.OeeShift WHERE MachineId = @mSunIdle AND ShiftDate = @sun AND ShiftId = @shNight;
    PRINT N'CN có KHSX Ca ngày (WorkCalendar): Ca ngày Planned=' + ISNULL(CAST(@sunWorkDayPlan AS varchar(20)), 'NULL') + N' (43200), OEE=' + ISNULL(CAST(@sunWorkDayOee AS varchar(20)), 'NULL') + N' (0) | Ca đêm Planned=' + ISNULL(CAST(@sunOffNightPlan AS varchar(20)), 'NULL') + N' (0)';
    IF ISNULL(@sunWorkDayPlan, -1) <> 43200 OR ISNULL(@sunWorkDayOee, -1) <> 0 OR ISNULL(@sunOffNightPlan, -1) <> 0 OR @sunOffNightOee IS NOT NULL
    BEGIN SET @fail += 1; PRINT N'>>> SAI: WorkCalendar Chủ nhật đi làm riêng Ca ngày'; END

    /* Kịch bản 8: Ngày thường (Thứ 7) khai báo nghỉ Lễ cả ngày (ShiftId NULL, IsWorking = 0) */
    EXEC sp_executesql N'INSERT dbo.WorkCalendar (WorkDate, ShiftId, IsWorking, Note) VALUES (@sat, NULL, 0, N''Nghỉ Lễ'')',
        N'@sat date', @sat = @sat;
    /* Đặt máy @mSunSpill đứng im Ca đêm T7 để kiểm chứng nghỉ Lễ */
    INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES (@mSunSpill, DATEADD(hour, 19, @sat0), 2);
    EXEC dbo.usp_CalcOee @FromDate = @sat, @ToDate = @sat;
    DECLARE @holPlan int, @holOee decimal(6,4);
    SELECT @holPlan = PlannedSec, @holOee = OEE FROM dbo.OeeShift WHERE MachineId = @mSunSpill AND ShiftDate = @sat AND ShiftId = @shNight;
    PRINT N'Ngày thường nghỉ Lễ (WorkCalendar IsWorking=0): Planned=' + ISNULL(CAST(@holPlan AS varchar(20)), 'NULL') + N' (0), OEE=' + ISNULL(CAST(@holOee AS varchar(20)), 'NULL') + N' (NULL)';
    IF ISNULL(@holPlan, -1) <> 0 OR @holOee IS NOT NULL
    BEGIN SET @fail += 1; PRINT N'>>> SAI: WorkCalendar ngày thường nghỉ Lễ'; END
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

/* Gói S1 (03/12/2026): (i) usp_InheritStopReason với UpdatedBy dài 50 ký tự vẫn giữ đủ đuôi " (tự nối)" và không nối lại;
   (ii) usp_PurgeOldData giữ 1 StatusEvent cuối trước mốc mỗi máy, tỉa Shot.Params không đổi COUNT(*) / SUM(ShotDelta).
   Chỉ khẳng định trên máy giả __TEST5__ / __TEST6__ (usp_PurgeOldData chạy cả máy thật nhưng nằm trong transaction sẽ ROLLBACK). */
DECLARE @m5 int, @m6 int, @longName nvarchar(50) = REPLICATE(N'N', 50);
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__TEST5__', N'Máy thử tự nối tên dài', 1);
SET @m5 = SCOPE_IDENTITY();
INSERT dbo.StatusEvent (MachineId, StartTime, Status, ReasonCode, UpdatedBy) VALUES (@m5, DATEADD(hour, -3, SYSDATETIME()), 2, 'KHONGKH', @longName);
INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES (@m5, DATEADD(hour, -2, SYSDATETIME()), 0);
INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES (@m5, DATEADD(hour, -1, SYSDATETIME()), 3);
EXEC dbo.usp_InheritStopReason;
DECLARE @tail int = (SELECT COUNT(*) FROM dbo.StatusEvent WHERE MachineId = @m5 AND ReasonCode = 'KHONGKH' AND UpdatedBy LIKE N'% (tự nối)' AND LEN(UpdatedBy) = 50 AND LEFT(UpdatedBy, 41) = LEFT(@longName, 41));
DECLARE @chk1 nvarchar(max) = (SELECT STRING_AGG(UpdatedBy, N'|') WITHIN GROUP (ORDER BY StartTime) FROM dbo.StatusEvent WHERE MachineId = @m5);
EXEC dbo.usp_InheritStopReason;
DECLARE @chk2 nvarchar(max) = (SELECT STRING_AGG(UpdatedBy, N'|') WITHIN GROUP (ORDER BY StartTime) FROM dbo.StatusEvent WHERE MachineId = @m5);
DECLARE @dup int = (SELECT COUNT(*) FROM dbo.StatusEvent WHERE MachineId = @m5 AND UpdatedBy LIKE N'%(tự nối)%(tự nối)%');
PRINT N'Tự nối tên dài 50 ký tự: số dòng đủ đuôi = ' + CAST(@tail AS varchar(10)) + N' (đúng 2), lặp đuôi = ' + CAST(@dup AS varchar(10)) + N' (đúng 0)';
IF @tail <> 2 OR @dup <> 0 OR ISNULL(@chk1, N'') <> ISNULL(@chk2, N'')
BEGIN SET @fail += 1; PRINT N'>>> SAI: usp_InheritStopReason cắt cụt đuôi (tự nối) hoặc nối lại'; END

INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__TEST6__', N'Máy thử dọn dữ liệu', 1);
SET @m6 = SCOPE_IDENTITY();
INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES (@m6, DATEADD(day, -3002, SYSDATETIME()), 1), (@m6, DATEADD(day, -3001, SYSDATETIME()), 2),
                                                           (@m6, DATEADD(day, -3000, SYSDATETIME()), 1), (@m6, DATEADD(day, -1, SYSDATETIME()), 1);
;WITH n AS (SELECT TOP (60) 29 + ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS c FROM sys.all_objects)
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec, Params)
SELECT @m6, DATEADD(minute, c, DATEADD(day, -400, SYSDATETIME())), c, 1, 20, N'{"x":"' + REPLICATE(CAST(N'a' AS nvarchar(max)), 300) + N'"}' FROM n;
DECLARE @shB int = (SELECT COUNT(*) FROM dbo.Shot WHERE MachineId = @m6), @sdB bigint = (SELECT SUM(CAST(ShotDelta AS bigint)) FROM dbo.Shot WHERE MachineId = @m6),
        @plB int = (SELECT COUNT(*) FROM dbo.Shot WHERE MachineId = @m6 AND DATALENGTH(Params) > 200);
EXEC dbo.usp_PurgeOldData;
DECLARE @shA int = (SELECT COUNT(*) FROM dbo.Shot WHERE MachineId = @m6), @sdA bigint = (SELECT SUM(CAST(ShotDelta AS bigint)) FROM dbo.Shot WHERE MachineId = @m6),
        @plA int = (SELECT COUNT(*) FROM dbo.Shot WHERE MachineId = @m6 AND DATALENGTH(Params) > 200),
        @seOld int = (SELECT COUNT(*) FROM dbo.StatusEvent WHERE MachineId = @m6 AND StartTime < DATEADD(day, -2999, SYSDATETIME())),
        @seNew int = (SELECT COUNT(*) FROM dbo.StatusEvent WHERE MachineId = @m6 AND StartTime >= DATEADD(day, -2999, SYSDATETIME()));
PRINT N'Dọn dữ liệu máy giả: Shot ' + CAST(@shB AS varchar(10)) + N' -> ' + CAST(@shA AS varchar(10)) + N' (không đổi), SUM(ShotDelta) ' + CAST(@sdB AS varchar(20)) + N' -> ' + CAST(@sdA AS varchar(20))
    + N', Params dài ' + CAST(@plB AS varchar(10)) + N' -> ' + CAST(@plA AS varchar(10)) + N' (phải giảm), StatusEvent cũ giữ ' + CAST(@seOld AS varchar(10)) + N' (đúng 1), mới ' + CAST(@seNew AS varchar(10)) + N' (đúng 1)';
IF @shA <> @shB OR @sdA <> @sdB OR @plA >= @plB OR @plA < 1 OR @seOld <> 1 OR @seNew <> 1
BEGIN SET @fail += 1; PRINT N'>>> SAI: usp_PurgeOldData (giữ StatusEvent cuối trước mốc / tỉa Params không đổi COUNT, SUM ShotDelta)'; END
/* mốc đã tỉa (dbo.PurgeMark): lần 1 phải ghi mốc; lần 2 không quét lại phần cũ (trả Params dài về rồi chạy lại -> vẫn còn nguyên) */
DECLARE @mark1 datetime2(3) = (SELECT ParamsDoneTo FROM dbo.PurgeMark WHERE MachineId = @m6);
UPDATE dbo.Shot SET Params = N'{"x":"' + REPLICATE(CAST(N'a' AS nvarchar(max)), 300) + N'"}' WHERE MachineId = @m6;
EXEC dbo.usp_PurgeOldData;
DECLARE @mark2 datetime2(3) = (SELECT ParamsDoneTo FROM dbo.PurgeMark WHERE MachineId = @m6),
        @plC int = (SELECT COUNT(*) FROM dbo.Shot WHERE MachineId = @m6 AND DATALENGTH(Params) > 200);
PRINT N'Mốc đã tỉa: ' + ISNULL(CONVERT(varchar(23), @mark1, 121), 'NULL') + N' -> ' + ISNULL(CONVERT(varchar(23), @mark2, 121), 'NULL') + N'; lần 2 Params dài còn ' + CAST(@plC AS varchar(10)) + N' (đúng 60: không quét lại phần cũ)';
IF @mark1 IS NULL OR @mark2 IS NULL OR @mark2 < @mark1 OR @plC <> 60
BEGIN SET @fail += 1; PRINT N'>>> SAI: mốc đã tỉa dbo.PurgeMark'; END

/* Gói S4/S5 (03/12/2026): kiểm tính giờ / khuôn / KHSX trên máy giả __S4_*__ (ngày thường cách đây 3 ngày, 2 ca thử riêng).
   (a) tổng vw_ShotHour trong ca = OeeShift của ca (ca ngày có nghỉ trưa, ca đêm có nghỉ vắt qua nửa đêm 23:30-00:30);
   (b) không tính lại ngày đã dọn (usp_CalcOee / usp_CalcShotHour không ghi đè số cũ);
   (c) thay khuôn A -> B rồi THÁO khuôn giữa ca: Shots / TotalParts / P đúng, ShotHour khớp;
   (d) vw_MoldShotStatus: dòng xác nhận 'Khuôn tháo shot' -> không cộng shot máy tới khi lắp lại;
   (e) fn_PlanShiftProgress: khuôn dùng chung 2 mã (chia theo kế hoạch / theo MachineItemRun) và dòng PoOnly từ PlanWeekPo. */
DECLARE @s4e date = DATEADD(day, -3, CAST(SYSDATETIME() AS date));
IF DATEDIFF(day, '19000107', @s4e) % 7 = 0 SET @s4e = DATEADD(day, -1, @s4e);        -- không chọn Chủ nhật
DECLARE @s4e0 datetime2(0) = CAST(@s4e AS datetime2(0));
DECLARE @s4d int, @s4n int, @s4mA int, @s4mB int, @s4mC int, @s4mD int, @s4mE int, @s4old date = DATEADD(day, -3000, @s4e);
DECLARE @s4mold2 int, @s4moldB int, @s4moldD int, @s4moldS int;
IF OBJECT_ID(N'dbo.WorkCalendar') IS NOT NULL
    EXEC sp_executesql N'DELETE FROM dbo.WorkCalendar WHERE WorkDate IN (@a, DATEADD(day, 1, @a))', N'@a date', @a = @s4e;

UPDATE dbo.Shift SET Active = 0;
INSERT dbo.Shift (Name, StartTime, EndTime) VALUES (N'__S4D__', '08:00', '16:00');
SET @s4d = SCOPE_IDENTITY();
INSERT dbo.ShiftBreak (ShiftId, Name, StartTime, EndTime) VALUES (@s4d, N'nghỉ trưa', '12:00', '13:00');
INSERT dbo.Shift (Name, StartTime, EndTime) VALUES (N'__S4N__', '20:00', '08:00');
SET @s4n = SCOPE_IDENTITY();
INSERT dbo.ShiftBreak (ShiftId, Name, StartTime, EndTime) VALUES (@s4n, N'nghỉ đêm', '23:30', '00:30');   -- vắt qua nửa đêm

INSERT dbo.Mold (Code, ProductName, Cavity, StdCycleSec) VALUES (N'__S4A__', N'thử A', 2, 22);  SET @s4mold2 = SCOPE_IDENTITY();
INSERT dbo.Mold (Code, ProductName, Cavity, StdCycleSec) VALUES (N'__S4B__', N'thử B', 4, 30);  SET @s4moldB = SCOPE_IDENTITY();
INSERT dbo.Mold (Code, ProductName, Cavity, StdCycleSec) VALUES (N'__S4D__', N'thử D', 1, 20);  SET @s4moldD = SCOPE_IDENTITY();
INSERT dbo.Mold (Code, ProductName, Cavity, StdCycleSec) VALUES (N'__S4S__', N'thử dùng chung', 2, 20);  SET @s4moldS = SCOPE_IDENTITY();
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__S4_A__', N'Máy thử ShotHour = OeeShift', 1);  SET @s4mA = SCOPE_IDENTITY();
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__S4_B__', N'Máy thử ngày đã dọn', 1);          SET @s4mB = SCOPE_IDENTITY();
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__S4_C__', N'Máy thử thay / tháo khuôn', 1);     SET @s4mC = SCOPE_IDENTITY();
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__S4_D__', N'Máy thử tháo shot', 1);            SET @s4mD = SCOPE_IDENTITY();
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__S4_E__', N'Máy thử khuôn dùng chung', 1);     SET @s4mE = SCOPE_IDENTITY();

/* ---- (a) ShotHour = OeeShift; ca đêm có giờ nghỉ vắt qua nửa đêm ---- */
INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@s4mA, @s4mold2, DATEADD(hour, 7, @s4e0));
INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES
    (@s4mA, DATEADD(hour,  8, @s4e0), 1), (@s4mA, DATEADD(hour, 11, @s4e0), 2),
    (@s4mA, DATEADD(hour, 13, @s4e0), 1), (@s4mA, DATEADD(hour, 15, @s4e0), 2),
    (@s4mA, DATEADD(hour, 20, @s4e0), 1), (@s4mA, DATEADD(hour, 30, @s4e0), 2);       -- đêm: chạy 20:00 -> 06:00 hôm sau, rồi dừng
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES
    (@s4mA, DATEADD(minute,  570, @s4e0), 100, 100, 22), (@s4mA, DATEADD(minute,  870, @s4e0), 170, 70, 22),      -- ca ngày 09:30, 14:30
    (@s4mA, DATEADD(minute, 1320, @s4e0), 370, 200, 22), (@s4mA, DATEADD(minute, 1425, @s4e0), 420, 50, 22),      -- ca đêm 22:00, 23:45 (trong giờ nghỉ)
    (@s4mA, DATEADD(minute, 1560, @s4e0), 720, 300, 22);                                                          -- 02:00 hôm sau
DECLARE @s4to datetime2(0) = DATEADD(day, 2, @s4e0);
EXEC dbo.usp_CalcOee @FromDate = @s4e, @ToDate = @s4e;
EXEC dbo.usp_CalcShotHour @From = @s4e0, @To = @s4to;

DECLARE @oDPl int, @oDRun int, @oDSh int, @oDPt int, @oNBr int, @oNPl int, @oNRun int, @oNSh int, @oNPt int,
        @hDPl int, @hDRun int, @hDSh int, @hDPt int, @hNBr int, @hNPl int, @hNRun int, @hNSh int, @hNPt int;
SELECT @oDPl = PlannedSec, @oDRun = RunSec, @oDSh = Shots, @oDPt = TotalParts FROM dbo.OeeShift WHERE MachineId = @s4mA AND ShiftDate = @s4e AND ShiftId = @s4d;
SELECT @oNBr = BreakSec, @oNPl = PlannedSec, @oNRun = RunSec, @oNSh = Shots, @oNPt = TotalParts FROM dbo.OeeShift WHERE MachineId = @s4mA AND ShiftDate = @s4e AND ShiftId = @s4n;
SELECT @hDPl = SUM(PlannedSec), @hDRun = SUM(RunSec), @hDSh = SUM(Shots), @hDPt = SUM(Parts) FROM dbo.vw_ShotHour
WHERE MachineId = @s4mA AND HourStart >= DATEADD(hour, 8, @s4e0) AND HourStart < DATEADD(hour, 16, @s4e0);
SELECT @hNBr = SUM(BreakSec), @hNPl = SUM(PlannedSec), @hNRun = SUM(RunSec), @hNSh = SUM(Shots), @hNPt = SUM(Parts) FROM dbo.vw_ShotHour
WHERE MachineId = @s4mA AND HourStart >= DATEADD(hour, 20, @s4e0) AND HourStart < DATEADD(hour, 32, @s4e0);
PRINT N'ShotHour = OeeShift, ca ngày: OEE Planned/Run/Shots/Parts = ' + CONCAT(@oDPl, '/', @oDRun, '/', @oDSh, '/', @oDPt) + N' | giờ = ' + CONCAT(@hDPl, '/', @hDRun, '/', @hDSh, '/', @hDPt) + N'   (đúng: 25200/18000/170/340)';
PRINT N'ShotHour = OeeShift, ca đêm (nghỉ 23:30-00:30): Break OEE/giờ = ' + CONCAT(@oNBr, '/', @hNBr) + N' (3600); Planned/Run/Shots/Parts = ' + CONCAT(@oNPl, '/', @oNRun, '/', @oNSh, '/', @oNPt) + N' | giờ = ' + CONCAT(@hNPl, '/', @hNRun, '/', @hNSh, '/', @hNPt) + N'   (đúng: 39600/36000/550/1100)';
IF ISNULL(@oDPl, -1) <> 25200 OR ISNULL(@oDRun, -1) <> 18000 OR ISNULL(@oDSh, -1) <> 170 OR ISNULL(@oDPt, -1) <> 340
   OR ISNULL(@hDPl, -1) <> @oDPl OR ISNULL(@hDRun, -1) <> @oDRun OR ISNULL(@hDSh, -1) <> @oDSh OR ISNULL(@hDPt, -1) <> @oDPt
BEGIN SET @fail += 1; PRINT N'>>> SAI: tổng vw_ShotHour trong ca ngày khác OeeShift'; END
IF ISNULL(@oNBr, -1) <> 3600 OR ISNULL(@hNBr, -1) <> 3600 OR ISNULL(@oNPl, -1) <> 39600 OR ISNULL(@oNRun, -1) <> 36000 OR ISNULL(@oNSh, -1) <> 550 OR ISNULL(@oNPt, -1) <> 1100
   OR ISNULL(@hNPl, -1) <> @oNPl OR ISNULL(@hNRun, -1) <> @oNRun OR ISNULL(@hNSh, -1) <> @oNSh OR ISNULL(@hNPt, -1) <> @oNPt
BEGIN SET @fail += 1; PRINT N'>>> SAI: ca đêm có giờ nghỉ vắt qua nửa đêm (OeeShift / vw_ShotHour)'; END

/* ---- (b) chặn tính lại ngày đã dọn: có StatusEvent + Shot cũ (nếu không chặn, tính lại sẽ ghi đè Shots = 5) ---- */
DECLARE @s4oldS datetime2(0) = CAST(@s4old AS datetime2(0));
INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES (@s4mB, DATEADD(hour, 8, @s4oldS), 1);
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES (@s4mB, DATEADD(hour, 9, @s4oldS), 5, 5, 22);
INSERT dbo.OeeShift (MachineId, ShiftDate, ShiftId, ShiftStart, ShiftEnd, ElapsedSec, BreakSec, PlannedStopSec, PlannedSec, RunSec, IdleSec, AlarmSec, OfflineSec, Shots, TotalParts, RejectParts, UpdatedAt)
VALUES (@s4mB, @s4old, @s4d, DATEADD(hour, 8, @s4oldS), DATEADD(hour, 16, @s4oldS), 28800, 3600, 0, 25200, 1000, 0, 0, 0, 777, 1554, 0, SYSDATETIME());
INSERT dbo.ShotHour (MachineId, HourStart, ElapsedSec, BreakSec, PlannedStopSec, RunSec, IdleSec, AlarmSec, OfflineSec, Shots, Parts, CycleN)
VALUES (@s4mB, DATEADD(hour, 9, @s4oldS), 3600, 0, 0, 1000, 0, 0, 0, 777, 1554, 0);
DECLARE @s4oldTo datetime2(0) = DATEADD(day, 1, @s4oldS);
EXEC dbo.usp_CalcOee @FromDate = @s4old, @ToDate = @s4old;
EXEC dbo.usp_CalcShotHour @From = @s4oldS, @To = @s4oldTo;
DECLARE @oldOee int = (SELECT Shots FROM dbo.OeeShift WHERE MachineId = @s4mB AND ShiftDate = @s4old AND ShiftId = @s4d),
        @oldSh int  = (SELECT Shots FROM dbo.ShotHour WHERE MachineId = @s4mB AND HourStart = DATEADD(hour, 9, @s4oldS));
PRINT N'Ngày đã dọn (cũ hơn mức giữ): OeeShift.Shots = ' + ISNULL(CAST(@oldOee AS varchar(20)), 'NULL') + N', ShotHour.Shots = ' + ISNULL(CAST(@oldSh AS varchar(20)), 'NULL') + N'   (đúng: 777 / 777 - không bị ghi đè)';
IF ISNULL(@oldOee, -1) <> 777 OR ISNULL(@oldSh, -1) <> 777
BEGIN SET @fail += 1; PRINT N'>>> SAI: usp_CalcOee / usp_CalcShotHour tính lại ngày đã dọn và ghi đè số cũ'; END

/* ---- (c) thay khuôn A (2 cavity, 22 s) -> B (4 cavity, 30 s) lúc 10:00, THÁO khuôn lúc 14:00; nghỉ 12-13 máy Idle ---- */
INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@s4mC, @s4mold2, DATEADD(hour, 7, @s4e0)), (@s4mC, @s4moldB, DATEADD(hour, 10, @s4e0)), (@s4mC, NULL, DATEADD(hour, 14, @s4e0));
INSERT dbo.StatusEvent (MachineId, StartTime, Status) VALUES
    (@s4mC, DATEADD(hour, 8, @s4e0), 1), (@s4mC, DATEADD(hour, 12, @s4e0), 2), (@s4mC, DATEADD(hour, 13, @s4e0), 1), (@s4mC, DATEADD(hour, 16, @s4e0), 2);
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES
    (@s4mC, DATEADD(minute, 540, @s4e0), 100, 100, 22),     -- 09:00 khuôn A: 200 sp, chuẩn 2200 s
    (@s4mC, DATEADD(minute, 660, @s4e0), 150, 50, 30),      -- 11:00 khuôn B: 200 sp, chuẩn 1500 s
    (@s4mC, DATEADD(minute, 870, @s4e0), 160, 10, 25);      -- 14:30 đã tháo khuôn: 10 sp (cavity thiếu = 1), không tính vào P
EXEC dbo.usp_CalcOee @FromDate = @s4e, @ToDate = @s4e;
EXEC dbo.usp_CalcShotHour @From = @s4e0, @To = @s4to;
DECLARE @cSh int, @cPt int, @cP decimal(6,4), @cO decimal(6,4), @cA decimal(6,4), @chSh int, @chPt int;
SELECT @cSh = Shots, @cPt = TotalParts, @cP = Performance, @cA = Availability, @cO = OEE FROM dbo.OeeShift WHERE MachineId = @s4mC AND ShiftDate = @s4e AND ShiftId = @s4d;
SELECT @chSh = SUM(Shots), @chPt = SUM(Parts) FROM dbo.vw_ShotHour WHERE MachineId = @s4mC AND HourStart >= DATEADD(hour, 8, @s4e0) AND HourStart < DATEADD(hour, 16, @s4e0);
PRINT N'Thay khuôn A->B + tháo khuôn giữa ca: Shots=' + ISNULL(CAST(@cSh AS varchar(20)), 'NULL') + N' (160), Parts=' + ISNULL(CAST(@cPt AS varchar(20)), 'NULL') + N' (410), P=' + ISNULL(CAST(@cP AS varchar(20)), 'NULL') + N' (0.1566), A=' + ISNULL(CAST(@cA AS varchar(20)), 'NULL') + N' (1), OEE=' + ISNULL(CAST(@cO AS varchar(20)), 'NULL') + N' (0.1566); ShotHour Shots/Parts=' + CONCAT(@chSh, '/', @chPt);
IF ISNULL(@cSh, -1) <> 160 OR ISNULL(@cPt, -1) <> 410 OR @cP IS NULL OR ABS(@cP - 0.1566) > 0.0006 OR ISNULL(@cA, 0) <> 1 OR @cO IS NULL OR ABS(@cO - 0.1566) > 0.0006
   OR ISNULL(@chSh, -1) <> 160 OR ISNULL(@chPt, -1) <> 410
BEGIN SET @fail += 1; PRINT N'>>> SAI: thay khuôn / tháo khuôn giữa ca (Shots, TotalParts, P hoặc ShotHour)'; END

/* ---- (d) vw_MoldShotStatus (SQL 65): xác nhận 'Khuôn tháo shot' lúc 10:00 -> không cộng shot máy tới khi lắp lại ---- */
INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@s4mD, @s4moldD, DATEADD(hour, 8, @s4e0));
INSERT dbo.MoldCounter (MoldId, Kind, MachineId, ReadAt, CounterValue, Status) VALUES (@s4moldD, 'Check', @s4mD, DATEADD(hour, 9, @s4e0), 1000, 'OK');
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES
    (@s4mD, DATEADD(minute, 570, @s4e0), 50, 50, 20),       -- 09:30 (đếm)
    (@s4mD, DATEADD(minute, 630, @s4e0), 120, 70, 20);      -- 10:30 (sau tháo shot: không đếm)
DECLARE @dEst1 bigint = (SELECT EstValue FROM dbo.vw_MoldShotStatus WHERE MoldId = @s4moldD);
INSERT dbo.MoldCounter (MoldId, Kind, MachineId, ReadAt, CounterValue, Status, Reason) VALUES (@s4moldD, 'Check', @s4mD, DATEADD(hour, 10, @s4e0), NULL, 'Confirmed', N'Khuôn tháo shot');
DECLARE @dEst2 bigint = (SELECT EstValue FROM dbo.vw_MoldShotStatus WHERE MoldId = @s4moldD);
INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@s4mD, @s4moldD, DATEADD(hour, 11, @s4e0));     -- lắp lại lúc 11:00
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES (@s4mD, DATEADD(minute, 690, @s4e0), 150, 30, 20);   -- 11:30 (đếm lại)
DECLARE @dEst3 bigint = (SELECT EstValue FROM dbo.vw_MoldShotStatus WHERE MoldId = @s4moldD);
PRINT N'vw_MoldShotStatus tháo shot: EstValue trước xác nhận / sau xác nhận / sau lắp lại + 30 shot = ' + CONCAT(@dEst1, ' / ', @dEst2, ' / ', @dEst3) + N'   (đúng: 1120 / 1050 / 1080)';
IF ISNULL(@dEst1, -1) <> 1120 OR ISNULL(@dEst2, -1) <> 1050 OR ISNULL(@dEst3, -1) <> 1080
BEGIN SET @fail += 1; PRINT N'>>> SAI: vw_MoldShotStatus cộng shot máy sau dòng xác nhận Khuôn tháo shot'; END

/* ---- (f) vw_MoldShotStatus (SQL 111): ShotsSinceMaint = chỉ chuỗi bộ đếm hợp lệ (có ảnh + OK/Confirmed), không dùng shot máy ---- */
DECLARE @s4mF int, @s4moldF int;
INSERT dbo.Mold (Code, ProductName, Cavity, StdCycleSec) VALUES (N'__S4F__', N'thử F', 2, 20);  SET @s4moldF = SCOPE_IDENTITY();
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__S4_F__', N'Máy thử PM bộ đếm', 1);         SET @s4mF = SCOPE_IDENTITY();
INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@s4mF, @s4moldF, DATEADD(hour, 8, @s4e0));
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES (@s4mF, DATEADD(minute, 510, @s4e0), 300, 300, 20);  -- 08:30: 300 shot trước lần đọc đầu
INSERT dbo.MoldCounter (MoldId, Kind, MachineId, ReadAt, CounterValue, Status, PhotoFile)
    VALUES (@s4moldF, 'Check', @s4mF, DATEADD(hour, 9, @s4e0), 1000, 'OK', N'test_r1.jpg');
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES (@s4mF, DATEADD(minute, 570, @s4e0), 550, 250, 20);  -- 09:30: 250 shot máy giữa R1-R2 (khác 100)
INSERT dbo.MoldCounter (MoldId, Kind, MachineId, ReadAt, CounterValue, Status, PhotoFile)
    VALUES (@s4moldF, 'Check', @s4mF, DATEADD(hour, 10, @s4e0), 1100, 'Confirmed', N'test_r2.jpg');
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES (@s4mF, DATEADD(minute, 630, @s4e0), 590, 40, 20);   -- 10:30: 40 shot sau R2
INSERT dbo.MoldCounter (MoldId, Kind, MachineId, ReadAt, CounterValue, Status, PhotoFile)
    VALUES (@s4moldF, 'Check', @s4mF, DATEADD(hour, 11, @s4e0), 5000, 'Pending', N'test_pend.jpg');                              -- 11:00: Pending không được dùng

DECLARE @fCnt1 bigint, @fMac1 bigint, @fTot1 bigint;
SELECT @fCnt1 = PmCounterShots, @fMac1 = PmMachineShots, @fTot1 = ShotsSinceMaint FROM dbo.vw_MoldShotStatus WHERE MoldId = @s4moldF;
PRINT N'vw_MoldShotStatus PM bộ đếm (bỏ qua Pending): Counter/Machine/Total = ' + CONCAT(@fCnt1, ' / ', @fMac1, ' / ', @fTot1) + N'   (đúng: 100 / 0 / 100)';
IF ISNULL(@fCnt1, -1) <> 100 OR ISNULL(@fMac1, -1) <> 0 OR ISNULL(@fTot1, -1) <> 100
BEGIN SET @fail += 1; PRINT N'>>> SAI: vw_MoldShotStatus tính PmCounterShots / PmMachineShots / ShotsSinceMaint (có dòng Pending)'; END

/* lần đọc thứ 3 nhỏ hơn lần 2 (Status OK, có ảnh, IsReset=0) -> lần 3 < lần 2 -> đoạn lỗi tính 0 */
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES (@s4mF, DATEADD(minute, 690, @s4e0), 670, 80, 20);   -- 11:30: thêm 80 shot trước R3
INSERT dbo.MoldCounter (MoldId, Kind, MachineId, ReadAt, CounterValue, Status, PhotoFile, IsReset)
    VALUES (@s4moldF, 'Check', @s4mF, DATEADD(hour, 12, @s4e0), 900, 'OK', N'test_r3.jpg', 0);
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES (@s4mF, DATEADD(minute, 750, @s4e0), 685, 15, 20);   -- 12:30: 15 shot sau R3

DECLARE @fCnt2 bigint, @fMac2 bigint, @fTot2 bigint, @fBad2 int;
SELECT @fCnt2 = PmCounterShots, @fMac2 = PmMachineShots, @fTot2 = ShotsSinceMaint, @fBad2 = PmBadSegments FROM dbo.vw_MoldShotStatus WHERE MoldId = @s4moldF;
PRINT N'vw_MoldShotStatus PM bộ đếm (lần 3 < lần 2, IsReset=0): Counter/Machine/Total/Bad = ' + CONCAT(@fCnt2, ' / ', @fMac2, ' / ', @fTot2, ' / ', @fBad2) + N'   (đúng: 100 / 0 / 100 / 1)';
IF ISNULL(@fCnt2, -1) <> 100 OR ISNULL(@fMac2, -1) <> 0 OR ISNULL(@fTot2, -1) <> 100 OR ISNULL(@fBad2, -1) <> 1
BEGIN SET @fail += 1; PRINT N'>>> SAI: vw_MoldShotStatus không bỏ đoạn hiệu âm (IsReset=0)'; END

/* bộ đếm tăng vọt vô lý (2 lần đọc hợp lệ cách 1 giờ, tăng 50.000 > 3600/10 = 360) -> tăng vọt -> PmCounterShots = 0, PmBadSegments = 1, không dùng shot máy */
DECLARE @s4mF2 int, @s4moldF2 int;
INSERT dbo.Mold (Code, ProductName, Cavity, StdCycleSec) VALUES (N'__S4F2__', N'thử F2', 2, 20);  SET @s4moldF2 = SCOPE_IDENTITY();
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__S4_F2__', N'Máy thử nhảy bộ đếm', 1);       SET @s4mF2 = SCOPE_IDENTITY();
INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@s4mF2, @s4moldF2, DATEADD(hour, 8, @s4e0));
INSERT dbo.MoldCounter (MoldId, Kind, MachineId, ReadAt, CounterValue, Status, PhotoFile)
    VALUES (@s4moldF2, 'Check', @s4mF2, DATEADD(hour, 9, @s4e0), 1000, 'OK', N'test_f2_r1.jpg');
INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES (@s4mF2, DATEADD(minute, 570, @s4e0), 120, 120, 20);  -- 09:30: 120 shot máy giữa R1-R2
INSERT dbo.MoldCounter (MoldId, Kind, MachineId, ReadAt, CounterValue, Status, PhotoFile)
    VALUES (@s4moldF2, 'Check', @s4mF2, DATEADD(hour, 10, @s4e0), 51000, 'Confirmed', N'test_f2_r2.jpg');

DECLARE @fCnt3 bigint, @fMac3 bigint, @fTot3 bigint, @fBad3 int;
SELECT @fCnt3 = PmCounterShots, @fMac3 = PmMachineShots, @fTot3 = ShotsSinceMaint, @fBad3 = PmBadSegments FROM dbo.vw_MoldShotStatus WHERE MoldId = @s4moldF2;
PRINT N'vw_MoldShotStatus PM bộ đếm (tăng vọt 50000 / 1h): Counter/Machine/Total/Bad = ' + CONCAT(@fCnt3, ' / ', @fMac3, ' / ', @fTot3, ' / ', @fBad3) + N'   (đúng: 0 / 0 / 0 / 1)';
IF ISNULL(@fCnt3, -1) <> 0 OR ISNULL(@fMac3, -1) <> 0 OR ISNULL(@fTot3, -1) <> 0 OR ISNULL(@fBad3, -1) <> 1
BEGIN SET @fail += 1; PRINT N'>>> SAI: vw_MoldShotStatus không chặn đoạn bộ đếm tăng vọt vô lý'; END

/* ---- (e) fn_PlanShiftProgress: khuôn dùng chung 2 mã; MachineItemRun; dòng PoOnly từ PlanWeekPo ---- */
IF OBJECT_ID(N'dbo.fn_PlanShiftProgress') IS NOT NULL AND OBJECT_ID(N'dbo.PlanWeekPo', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.MachineItemRun', N'U') IS NOT NULL
BEGIN
    DECLARE @s4ws date = DATEADD(day, -(DATEDIFF(day, '19000106', @s4e) % 7), @s4e);         -- Thứ 7 đầu tuần
    DECLARE @s4oth date = CASE WHEN @s4e = @s4ws THEN DATEADD(day, 1, @s4e) ELSE @s4ws END;  -- ngày khác trong cùng tuần
    INSERT dbo.PlanItemMold (ItemCode, MoldId, Source) VALUES (N'__ITA__', @s4moldS, 'manual'), (N'__ITB__', @s4moldS, 'manual');
    INSERT dbo.PlanShift (ShiftDate, ShiftId, ItemCode, DayCapacity, Machines, PlanQty) VALUES
        (@s4e, @s4d, N'__ITA__', 0, 1, 300), (@s4e, @s4d, N'__ITB__', 0, 1, 100), (@s4oth, @s4d, N'__ITD__', 0, 1, 500);
    INSERT dbo.PlanWeekPo (WeekStart, ItemCode, PoQty) VALUES (@s4ws, N'__ITC__', 5000), (@s4ws, N'__ITD__', 800);
    IF COL_LENGTH(N'dbo.PlanWeekPo', N'PoProdQty') IS NOT NULL   -- 15/12/2026 (SQL 112): PoOnly / PoWeek theo PO SX; PO tuần đặt khác để chứng minh không còn dùng
        EXEC sp_executesql N'UPDATE dbo.PlanWeekPo SET PoProdQty = PoQty, PoQty = PoQty / 2 WHERE WeekStart = @w AND ItemCode IN (N''__ITC__'', N''__ITD__'')', N'@w date', @s4ws;
    INSERT dbo.MoldChange (MachineId, MoldId, StartTime) VALUES (@s4mE, @s4moldS, DATEADD(hour, 7, @s4e0));
    INSERT dbo.Shot (MachineId, Ts, ShotCount, ShotDelta, CycleTimeSec) VALUES
        (@s4mE, DATEADD(hour, 9, @s4e0), 100, 100, 20), (@s4mE, DATEADD(hour, 14, @s4e0), 200, 100, 20);    -- 200 shot x 2 cavity = 400 sp

    /* chưa khai báo mã đang chạy: chia 400 sp theo kế hoạch 300 : 100, đánh dấu ước tính, khuôn dùng chung */
    DECLARE @eA1 bigint, @eB1 bigint, @eEst1 bit, @eShared bit;
    SELECT @eA1 = Produced, @eEst1 = Estimated, @eShared = SharedMold FROM dbo.fn_PlanShiftProgress(@s4e) WHERE ItemCode = N'__ITA__' AND ShiftId = @s4d;
    SELECT @eB1 = Produced FROM dbo.fn_PlanShiftProgress(@s4e) WHERE ItemCode = N'__ITB__' AND ShiftId = @s4d;
    PRINT N'KHSX khuôn dùng chung, chưa khai báo: A/B = ' + CONCAT(@eA1, '/', @eB1) + N' (300/100), ước tính=' + CONCAT(@eEst1, '') + N' (1), dùng chung=' + CONCAT(@eShared, '') + N' (1)';
    IF ISNULL(@eA1, -1) <> 300 OR ISNULL(@eB1, -1) <> 100 OR ISNULL(@eEst1, 0) <> 1 OR ISNULL(@eShared, 0) <> 1
    BEGIN SET @fail += 1; PRINT N'>>> SAI: fn_PlanShiftProgress khuôn dùng chung 2 mã chia theo kế hoạch'; END

    /* khai báo MachineItemRun: mã A từ 08:00, mã B từ 12:00 -> A = 100 shot x 2 = 200, B = 200, không còn ước tính */
    INSERT dbo.MachineItemRun (MachineId, ItemCode, StartTime) VALUES (@s4mE, N'__ITA__', DATEADD(hour, 8, @s4e0)), (@s4mE, N'__ITB__', DATEADD(hour, 12, @s4e0));
    DECLARE @eA2 bigint, @eB2 bigint, @eEst2 bit;
    SELECT @eA2 = Produced, @eEst2 = Estimated FROM dbo.fn_PlanShiftProgress(@s4e) WHERE ItemCode = N'__ITA__' AND ShiftId = @s4d;
    SELECT @eB2 = Produced FROM dbo.fn_PlanShiftProgress(@s4e) WHERE ItemCode = N'__ITB__' AND ShiftId = @s4d;
    PRINT N'KHSX có khai báo MachineItemRun: A/B = ' + CONCAT(@eA2, '/', @eB2) + N' (200/200), ước tính=' + CONCAT(@eEst2, '') + N' (0)';
    IF ISNULL(@eA2, -1) <> 200 OR ISNULL(@eB2, -1) <> 200 OR ISNULL(@eEst2, 1) <> 0
    BEGIN SET @fail += 1; PRINT N'>>> SAI: fn_PlanShiftProgress chia sản lượng theo MachineItemRun'; END

    /* PoOnly: __ITC__ chỉ có PO tuần (chưa xếp máy cả tuần) -> dòng ảo PoOnly = 1; __ITD__ có kế hoạch ngày khác trong tuần -> PoOnly = 0 */
    DECLARE @eC_po bit, @eC_qty int, @eC_week date, @eC_poweek int, @eD_po bit, @eD_cnt int;
    SELECT @eC_po = PoOnly, @eC_qty = PlanQty, @eC_week = WeekStart, @eC_poweek = PoWeek FROM dbo.fn_PlanShiftProgress(@s4e) WHERE ItemCode = N'__ITC__' AND ShiftId = @s4d;
    SELECT @eD_po = PoOnly FROM dbo.fn_PlanShiftProgress(@s4e) WHERE ItemCode = N'__ITD__' AND ShiftId = @s4d;
    SELECT @eD_cnt = COUNT(*) FROM dbo.fn_PlanShiftProgress(@s4e) WHERE ItemCode = N'__ITD__' AND ShiftId = @s4d;
    PRINT N'PoOnly: __ITC__ PoOnly=' + CONCAT(@eC_po, '') + N' (1), PlanQty=' + CONCAT(@eC_qty, '') + N' (0), PoWeek=' + CONCAT(@eC_poweek, '') + N' (5000), tuần bắt đầu ' + CONCAT(CONVERT(varchar(10), @eC_week, 23), '') + N' | __ITD__ PoOnly=' + CONCAT(@eD_po, '') + N' (0)';
    IF ISNULL(@eC_po, 0) <> 1 OR ISNULL(@eC_qty, -1) <> 0 OR ISNULL(@eC_poweek, -1) <> 5000 OR ISNULL(@eC_week, '19000101') <> @s4ws OR @eD_cnt <> 1 OR ISNULL(@eD_po, 1) <> 0
    BEGIN SET @fail += 1; PRINT N'>>> SAI: fn_PlanShiftProgress dòng PoOnly từ PlanWeekPo'; END
END
ELSE PRINT N'(Chưa có fn_PlanShiftProgress / PlanWeekPo / MachineItemRun – bỏ qua phần kiểm KHSX)';

/* ---- (f) usp_InheritStopReason (SQL 70): máy dừng liên tục > 35 ngày (mốc neo có đuôi '(tự nối)' ngoài cửa sổ 30 ngày) ---- */
DECLARE @m70 int;
INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__T70__', N'Thử nối >30 ngày', 1);
SET @m70 = SCOPE_IDENTITY();
INSERT dbo.StatusEvent (MachineId, StartTime, Status, ReasonCode, UpdatedBy) VALUES
    (@m70, DATEADD(day, -40, SYSDATETIME()), 2, N'KHONGKH', N'admin'),
    (@m70, DATEADD(day, -35, SYSDATETIME()), 0, N'KHONGKH', N'admin (tự nối)'),
    (@m70, DATEADD(hour, -2, SYSDATETIME()), 2, NULL, NULL);
EXEC dbo.usp_InheritStopReason @RunSec = 120, @IncludeOffline = 1, @MaxSpanDays = 30;
DECLARE @r70 nvarchar(30), @u70 nvarchar(50);
SELECT TOP (1) @r70 = ReasonCode, @u70 = UpdatedBy FROM dbo.StatusEvent WHERE MachineId = @m70 ORDER BY StartTime DESC;
PRINT N'Tự nối >30 ngày (SQL 70): Reason=' + ISNULL(@r70, N'NULL') + N' (KHONGKH), UpdatedBy=' + ISNULL(@u70, N'NULL') + N' (admin (tự nối))';
IF ISNULL(@r70, N'') <> N'KHONGKH' OR ISNULL(@u70, N'') <> N'admin (tự nối)'
BEGIN SET @fail += 1; PRINT N'>>> SAI: usp_InheritStopReason đứt chuỗi >30 ngày hoặc lặp đuôi (tự nối)'; END

/* ---- (g) sp_getapplock 'CalcOee' tái nhập được & không rò khóa (SQL 70) ---- */
DECLARE @lr70 int;
EXEC @lr70 = sp_getapplock @Resource = N'CalcOee', @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = 5000;
EXEC dbo.usp_CalcOee @FromDate = @s4e, @ToDate = @s4e;
EXEC dbo.usp_CalcShotHour @From = @s4e0, @To = @s4to;
EXEC sp_releaseapplock @Resource = N'CalcOee', @LockOwner = N'Session';
DECLARE @lm70 nvarchar(32) = APPLOCK_MODE('public', N'CalcOee', 'Session');
PRINT N'Applock CalcOee tái nhập & giải phóng (SQL 70): mode=' + ISNULL(@lm70, N'NULL') + N' (NoLock)';
IF @lr70 < 0 OR ISNULL(@lm70, N'') <> N'NoLock'
BEGIN SET @fail += 1; PRINT N'>>> SAI: sp_getapplock CalcOee trong usp_CalcOee/usp_CalcShotHour rò khóa hoặc không tái nhập'; END

/* ---- (h) Check sheet (28/30/31): phiếu, cột, kết quả NG, việc khắc phục & 3 view phẳng ---- */
IF OBJECT_ID(N'dbo.CsTemplate') IS NOT NULL AND OBJECT_ID(N'dbo.vw_CsSlotFlat') IS NOT NULL
BEGIN
    DECLARE @csTpl int, @csVer int, @csSh int, @csAct int;
    DECLARE @csDef nvarchar(max) = N'{"slots":[{"key":"s1","label":"Ca ngày","due":"08:00","nextDay":false,"grace":30}],"items":[{"key":"i1","group":"An toàn","text":"Cửa bảo vệ","std":"Đóng kín","unit":"","type":"sym"}]}';
    INSERT dbo.CsTemplate (Code, Name, TargetKind, CreatedBy) VALUES ('__TEST_CS__', N'Thử Check sheet', 'Machine', N'test');
    SET @csTpl = SCOPE_IDENTITY();
    INSERT dbo.CsTemplateVer (TemplateId, Ver, Definition, CreatedBy) VALUES (@csTpl, 1, @csDef, N'test');
    SET @csVer = SCOPE_IDENTITY();
    UPDATE dbo.CsTemplate SET CurrentVerId = @csVer WHERE Id = @csTpl;
    INSERT dbo.CsSheet (TemplateId, VerId, TargetKey, TargetId, TargetLabel, WorkDate, CreatedBy)
        VALUES (@csTpl, @csVer, N'M' + CAST(@machine AS nvarchar(20)), @machine, N'__TEST__', @d, N'test');
    SET @csSh = SCOPE_IDENTITY();
    INSERT dbo.CsSlot (SheetId, SlotKey, FilledBy, FilledAt, IsLate, NotApplicable)
        VALUES (@csSh, 's1', N'test', DATEADD(minute, 490, CAST(@d AS datetime2(0))), 0, 0);
    INSERT dbo.CsResult (SheetId, SlotKey, ItemKey, Symbol, Status, Note, FilledBy)
        VALUES (@csSh, 's1', 'i1', N'×', 'NG', N'Thử lỗi', N'test');
    INSERT dbo.CsAction (CreatedBy, TemplateId, SheetId, SlotKey, ItemKey, MachineId, TargetLabel, Title, Status)
        VALUES (N'test', @csTpl, @csSh, 's1', 'i1', @machine, N'__TEST__', N'Cửa bảo vệ: Thử lỗi', 'New');
    SET @csAct = SCOPE_IDENTITY();

    DECLARE @csOnTime int, @csResSt varchar(5), @csActSt varchar(10);
    SELECT @csOnTime = OnTime FROM dbo.vw_CsSlotFlat WHERE SheetId = @csSh AND SlotKey = 's1';
    SELECT @csResSt = Status FROM dbo.vw_CsResultFlat WHERE SheetId = @csSh AND SlotKey = 's1' AND ItemKey = 'i1';
    SELECT @csActSt = Status FROM dbo.vw_CsActionFlat WHERE Id = @csAct;
    PRINT N'Check sheet views (28/30/31): OnTime=' + CONCAT(@csOnTime, '') + N' (1), Result=' + ISNULL(@csResSt, 'NULL') + N' (NG), Action=' + ISNULL(@csActSt, 'NULL') + N' (New)';
    IF ISNULL(@csOnTime, -1) <> 1 OR ISNULL(@csResSt, '') <> 'NG' OR ISNULL(@csActSt, '') <> 'New'
    BEGIN SET @fail += 1; PRINT N'>>> SAI: Check sheet views (vw_CsSlotFlat / vw_CsResultFlat / vw_CsActionFlat)'; END
END
ELSE PRINT N'(Chưa có bảng/view Check sheet – bỏ qua mục h)';

/* ---- (i) vw_DowntimePending24h (SQL 71): gộp 2 đoạn dừng xen chạy < RunSec thành 1 lần dừng chưa có lý do ---- */
IF OBJECT_ID(N'dbo.vw_DowntimePending24h') IS NOT NULL
BEGIN
    DECLARE @m71 int, @cnt71 int, @sec71 int;
    INSERT dbo.Machine (Code, Name, Enabled) VALUES (N'__T71__', N'Thử gộp dừng 24h', 1);
    SET @m71 = SCOPE_IDENTITY();
    /* 2 đoạn dừng 10 phút xen chạy 30 giây (< 120s) -> gộp thành 1 lần dừng 20 phút (>= mọi ngưỡng mặc định 5/15 phút) */
    INSERT dbo.StatusEvent (MachineId, StartTime, Status, ReasonCode) VALUES
        (@m71, DATEADD(minute, -40, SYSDATETIME()), 2, NULL),
        (@m71, DATEADD(minute, -30, SYSDATETIME()), 1, NULL),
        (@m71, DATEADD(second, -1770, SYSDATETIME()), 2, NULL),
        (@m71, DATEADD(minute, -19, SYSDATETIME()), 1, NULL);
    SELECT @cnt71 = COUNT(*), @sec71 = ISNULL(MAX(StopSec), 0) FROM dbo.vw_DowntimePending24h WHERE MachineId = @m71;
    PRINT N'vw_DowntimePending24h (SQL 71): số lần=' + CONCAT(@cnt71, '') + N' (1), tổng dừng=' + CONCAT(@sec71, '') + N's (>=1100s)';
    IF @cnt71 <> 1 OR @sec71 < 1100
    BEGIN SET @fail += 1; PRINT N'>>> SAI: vw_DowntimePending24h không gộp đúng 2 đoạn dừng xen chạy ngắn'; END
END
ELSE PRINT N'(Chưa có vw_DowntimePending24h – bỏ qua mục i)';

/* ---- (j) Agent tự kiểm (SQL 89): cột BugReport.Source / Evidence và thủ tục usp_AgentReportIssue ---- */
IF COL_LENGTH(N'dbo.BugReport', N'Source') IS NULL
   OR COL_LENGTH(N'dbo.BugReport', N'Evidence') IS NULL
   OR OBJECT_ID(N'dbo.usp_AgentReportIssue', N'P') IS NULL
BEGIN
    SET @fail += 1;
    PRINT N'>>> SAI: thiếu cột BugReport.Source/Evidence hoặc thủ tục dbo.usp_AgentReportIssue (SQL 89)';
END
ELSE
BEGIN
    DECLARE @agId1 int, @agNew1 bit, @agId2 int, @agNew2 bit, @agHits int;
    EXEC dbo.usp_AgentReportIssue
        @Signature = N'__TEST_AGENT_SIG__', @Kind = N'logic',
        @Title = N'Thử tự kiểm', @Detail = N'Chi tiết thử', @Evidence = N'Bằng chứng 1',
        @Id = @agId1 OUTPUT, @IsNew = @agNew1 OUTPUT;
    EXEC dbo.usp_AgentReportIssue
        @Signature = N'__TEST_AGENT_SIG__', @Kind = N'logic',
        @Title = N'Thử tự kiểm', @Detail = N'Chi tiết thử', @Evidence = N'Bằng chứng 2',
        @Id = @agId2 OUTPUT, @IsNew = @agNew2 OUTPUT;
    EXEC sp_executesql N'SELECT @h = HitCount FROM dbo.BugReport WHERE Id = @id', N'@id int, @h int OUTPUT', @id = @agId1, @h = @agHits OUTPUT;
    PRINT N'Agent tự kiểm (SQL 89): Id1/Id2=' + CONCAT(@agId1, '/', @agId2) + N', IsNew=' + CONCAT(@agNew1, '/', @agNew2) + N' (1/0), HitCount=' + CONCAT(@agHits, '') + N' (2)';
    IF ISNULL(@agId1, 0) <= 0 OR @agId2 <> @agId1 OR ISNULL(@agNew1, 0) <> 1 OR ISNULL(@agNew2, 1) <> 0 OR ISNULL(@agHits, 0) <> 2
    BEGIN SET @fail += 1; PRINT N'>>> SAI: usp_AgentReportIssue không gộp đúng hồ sơ trùng Signature'; END
END

/* ---- (k) Agent dữ liệu mở rộng (SQL 93): 4 đối tượng tồn tại & fn_AgentProcessTrend chạy không lỗi ---- */
IF OBJECT_ID(N'dbo.fn_AgentProcessTrend', N'IF') IS NULL
   OR OBJECT_ID(N'dbo.vw_AgentCheckSheetNg', N'V') IS NULL
   OR OBJECT_ID(N'dbo.vw_AgentMoldHistory', N'V') IS NULL
   OR OBJECT_ID(N'dbo.vw_AgentItemRunHistory', N'V') IS NULL
BEGIN
    SET @fail += 1;
    PRINT N'>>> SAI: thiếu hàm/view mở rộng dữ liệu MesAgent (SQL 93)';
END
ELSE
BEGIN
    DECLARE @cnt93 int = (SELECT COUNT(*) FROM (SELECT TOP (1) * FROM dbo.fn_AgentProcessTrend(N'__KHONG_CO__', 4)) t);
    PRINT N'Agent dữ liệu mở rộng (SQL 93): đủ 4 đối tượng, fn_AgentProcessTrend trả ' + CAST(@cnt93 AS varchar(10)) + N' dòng (đúng 0)';
    IF @cnt93 <> 0
    BEGIN SET @fail += 1; PRINT N'>>> SAI: fn_AgentProcessTrend trả dữ liệu với máy không tồn tại'; END
END

/* SQL 116: fn_AgentProcessTrendRun tồn tại & chạy với máy không tồn tại trả 0 dòng */
IF OBJECT_ID(N'dbo.fn_AgentProcessTrendRun', N'TF') IS NULL
BEGIN
    SET @fail += 1;
    PRINT N'>>> SAI: thiếu hàm dbo.fn_AgentProcessTrendRun (SQL 116)';
END
ELSE
BEGIN
    DECLARE @cnt116 int = (SELECT COUNT(*) FROM (SELECT TOP (1) * FROM dbo.fn_AgentProcessTrendRun(N'__KHONG_CO__', 4, 5, 5)) t);
    PRINT N'Agent xu hướng khi có shot (SQL 116): fn_AgentProcessTrendRun trả ' + CAST(@cnt116 AS varchar(10)) + N' dòng (đúng 0)';
    IF @cnt116 <> 0
    BEGIN SET @fail += 1; PRINT N'>>> SAI: fn_AgentProcessTrendRun trả dữ liệu với máy không tồn tại'; END
END

/* SQL 94: quyền SELECT theo cột cho mes_agent_ro (BugReport / AlarmLog / Machine) */
IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    DECLARE @miss94 int;
    EXECUTE AS USER = N'mes_agent_ro';
    SELECT @miss94 = COUNT(*) FROM (VALUES
        (N'dbo.BugReport', N'Source'), (N'dbo.BugReport', N'Signature'), (N'dbo.BugReport', N'Status'), (N'dbo.BugReport', N'DoneAt'),
        (N'dbo.AlarmLog', N'MachineId'), (N'dbo.AlarmLog', N'StartTime'), (N'dbo.AlarmLog', N'EndTime'), (N'dbo.AlarmLog', N'Message'),
        (N'dbo.Machine', N'MachineId'), (N'dbo.Machine', N'Code'), (N'dbo.Machine', N'Enabled')) c(o, col)
    WHERE ISNULL(HAS_PERMS_BY_NAME(c.o, N'OBJECT', N'SELECT', c.col, N'COLUMN'), 0) = 0;
    REVERT;
    PRINT N'Agent quyền theo cột (SQL 94): thiếu ' + CAST(@miss94 AS varchar(10)) + N' cột (đúng 0)';
    IF @miss94 <> 0
    BEGIN SET @fail += 1; PRINT N'>>> SAI: mes_agent_ro thiếu quyền SELECT cột BugReport/AlarmLog/Machine (chạy 94_AgentQuyenCot.sql)'; END
END

/* ---- (l) PO Sản xuất (SQL 112/113): cột PlanWeekPo.PoProdQty; fn_PlanShiftProgress.PoWeek = PO SX ---- */
IF COL_LENGTH(N'dbo.PlanWeekPo', N'PoProdQty') IS NULL
BEGIN
    SET @fail += 1;
    PRINT N'>>> SAI: thiếu cột PlanWeekPo.PoProdQty (chạy 112_PoSanXuat.sql)';
END
ELSE IF EXISTS (
    SELECT 1 FROM dbo.fn_PlanShiftProgress(CAST(SYSDATETIME() AS date)) f
    JOIN dbo.PlanWeekPo w ON w.WeekStart = f.WeekStart AND w.ItemCode = f.ItemCode
    WHERE ISNULL(f.PoWeek, 0) <> w.PoProdQty)
BEGIN
    SET @fail += 1;
    PRINT N'>>> SAI: fn_PlanShiftProgress.PoWeek chưa lấy theo PO Sản xuất (chạy 112_PoSanXuat.sql)';
END
ELSE
    PRINT N'PO Sản xuất (SQL 112): đủ cột PoProdQty, PoWeek = PO SX';

/* ---- (m) Check sheet Thiết bị (SQL 117): đủ cột/bảng, ràng buộc 'Review' và 4 mẫu JSON hợp lệ ---- */
IF OBJECT_ID(N'dbo.CsShiftRun', N'U') IS NULL OR OBJECT_ID(N'dbo.EquipHandover', N'U') IS NULL
   OR COL_LENGTH(N'dbo.AppUser', N'Dept') IS NULL OR COL_LENGTH(N'dbo.Machine', N'IsStandard') IS NULL
   OR COL_LENGTH(N'dbo.CsTemplate', N'GroupCode') IS NULL OR COL_LENGTH(N'dbo.CsResult', N'IssueType') IS NULL
   OR COL_LENGTH(N'dbo.CsSlot', N'ViaQr') IS NULL OR COL_LENGTH(N'dbo.CsSlot', N'ClientAt') IS NULL OR COL_LENGTH(N'dbo.CsSlot', N'IsFast') IS NULL
   OR COL_LENGTH(N'dbo.CsAction', N'IssueType') IS NULL OR COL_LENGTH(N'dbo.CsAction', N'ClosedBy') IS NULL
   OR COL_LENGTH(N'dbo.CsAction', N'ClosedAt') IS NULL OR COL_LENGTH(N'dbo.CsAction', N'RejectNote') IS NULL
BEGIN
    SET @fail += 1;
    PRINT N'>>> SAI: thiếu bảng hoặc cột Check sheet Thiết bị (chạy 117_CheckSheetThietBi.sql)';
END
ELSE
BEGIN
    DECLARE @cs117Ok int = (
        SELECT COUNT(*) FROM dbo.CsTemplate t
        JOIN dbo.CsTemplateVer v ON v.Id = t.CurrentVerId
        WHERE t.Code IN ('CS_TB_MAY','CS_TB_KHI','CS_TB_NUOC','CS_TB_TUAN') AND ISJSON(v.Definition) = 1
    );
    DECLARE @ck117 int = (
        SELECT COUNT(*) FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.CsAction') AND name = N'CK_CsAction_Status' AND definition LIKE N'%Review%'
    );
    DECLARE @ix117 int = (
        SELECT COUNT(*) FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.CsAction') AND name = N'UX_CsAction_Open' AND filter_definition LIKE N'%Review%'
    );
    PRINT N'Check sheet Thiết bị (SQL 117): 4 mẫu JSON=' + CAST(@cs117Ok AS varchar(10)) + N' (4), CK_Review=' + CAST(@ck117 AS varchar(10)) + N' (1), UX_Review=' + CAST(@ix117 AS varchar(10)) + N' (1)';
    IF @cs117Ok <> 4 OR @ck117 <> 1 OR @ix117 <> 1
    BEGIN SET @fail += 1; PRINT N'>>> SAI: ràng buộc Review hoặc 4 mẫu Check sheet Thiết bị (SQL 117)'; END
END

ROLLBACK TRANSACTION;
PRINT N'';
IF @fail = 0 PRINT N'=== TẤT CẢ ĐỀU ĐÚNG – dữ liệu thử đã được hủy ===';
ELSE PRINT N'=== CÓ ' + CAST(@fail AS nvarchar(10)) + N' MỤC SAI – gửi lại toàn bộ kết quả trên để được sửa. Dữ liệu thử đã được hủy ===';
GO

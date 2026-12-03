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
        INSERT dbo.WebSetting (Name, Value) VALUES (N'System', N'{"sundayDayOff":true,"sundayNightOff":true,"holidayAutoOvertime":true,"holidayOtMinMin":15,"holidayOtMinShots":20,"holidayOtHourMinMin":10}');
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


ROLLBACK TRANSACTION;
PRINT N'';
IF @fail = 0 PRINT N'=== TẤT CẢ ĐỀU ĐÚNG – dữ liệu thử đã được hủy ===';
ELSE PRINT N'=== CÓ ' + CAST(@fail AS nvarchar(10)) + N' MỤC SAI – gửi lại toàn bộ kết quả trên để được sửa. Dữ liệu thử đã được hủy ===';
GO

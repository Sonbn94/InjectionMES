/* =====================================================================
   InjectionMES – 124_LichSuChuKyChuan.sql   (19/12/2026)
   Lưu lịch sử chu kỳ chuẩn theo khuôn (dbo.MoldStdCycleHist) và áp dụng
   chu kỳ chuẩn đang hiệu lực tại thời điểm shot cho OEE ca & Shot theo giờ:
     1. Bảng dbo.MoldStdCycleHist (không FK vì 13_GopKhuon có xóa Mold).
     2. Chèn mốc ban đầu ('goc', 2000-01-01) cho các khuôn chưa có lịch sử.
     3. View dbo.vw_MoldStdCycle (ValidFrom..ValidTo, bỏ dòng trùng giây).
     4. Trigger dbo.tr_Mold_StdCycleHist trên dbo.Mold (tự ghi khi thêm/đổi StdCycleSec).
     5. Cập nhật dbo.usp_CalcOeeShift (từ bản 114) và dbo.usp_CalcShotHour (từ bản 70)
        để lấy StdCycleSec hiệu lực theo thời điểm shot; giữ nguyên mọi logic khác.
     6. Cấp quyền cho mes_app và mes_grafana.
   Script idempotent.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* 1. Bảng lịch sử chu kỳ chuẩn */
IF OBJECT_ID(N'dbo.MoldStdCycleHist', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MoldStdCycleHist (
        Id             int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MoldStdCycleHist PRIMARY KEY,
        MoldId         int           NOT NULL,
        StdCycleSec    decimal(9,2)  NOT NULL,
        OldStdCycleSec decimal(9,2)  NULL,
        EffectiveFrom  datetime2(0)  NOT NULL,
        ChangedBy      nvarchar(100) NULL,
        Source         varchar(20)   NOT NULL,
        Note           nvarchar(200) NULL,
        CreatedAt      datetime2(0)  NOT NULL CONSTRAINT DF_MoldStdCycleHist_CreatedAt DEFAULT (SYSDATETIME())
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MoldStdCycleHist_Mold' AND object_id = OBJECT_ID(N'dbo.MoldStdCycleHist'))
    CREATE INDEX IX_MoldStdCycleHist_Mold ON dbo.MoldStdCycleHist (MoldId, EffectiveFrom, Id) INCLUDE (StdCycleSec);
GO

/* 2. Mốc ban đầu cho các khuôn chưa có dòng nào trong lịch sử */
INSERT INTO dbo.MoldStdCycleHist (MoldId, StdCycleSec, OldStdCycleSec, EffectiveFrom, ChangedBy, Source, Note)
SELECT m.MoldId, m.StdCycleSec, NULL, CAST('2000-01-01' AS datetime2(0)), NULL, 'goc', NULL
FROM dbo.Mold m
WHERE NOT EXISTS (SELECT 1 FROM dbo.MoldStdCycleHist h WHERE h.MoldId = m.MoldId);
GO

/* 3. View khoảng hiệu lực chu kỳ chuẩn */
CREATE OR ALTER VIEW dbo.vw_MoldStdCycle
AS
WITH h AS (
    SELECT MoldId,
           StdCycleSec,
           EffectiveFrom AS ValidFrom,
           ISNULL(LEAD(EffectiveFrom) OVER (PARTITION BY MoldId ORDER BY EffectiveFrom, Id), CAST('9999-12-31' AS datetime2(0))) AS ValidTo
    FROM dbo.MoldStdCycleHist
)
SELECT MoldId, StdCycleSec, ValidFrom, ValidTo
FROM h
WHERE ValidFrom < ValidTo
UNION ALL
SELECT m.MoldId, m.StdCycleSec, CAST('2000-01-01' AS datetime2(0)) AS ValidFrom, CAST('9999-12-31' AS datetime2(0)) AS ValidTo
FROM dbo.Mold m
WHERE NOT EXISTS (SELECT 1 FROM dbo.MoldStdCycleHist x WHERE x.MoldId = m.MoldId);
GO

/* 4. Trigger ghi nhận mốc ban đầu và các lần đổi StdCycleSec trên dbo.Mold */
CREATE OR ALTER TRIGGER dbo.tr_Mold_StdCycleHist
ON dbo.Mold
AFTER INSERT, UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;

    IF NOT EXISTS (SELECT 1 FROM deleted)
    BEGIN
        INSERT INTO dbo.MoldStdCycleHist (MoldId, StdCycleSec, OldStdCycleSec, EffectiveFrom, ChangedBy, Source, Note)
        SELECT i.MoldId, i.StdCycleSec, NULL, CAST('2000-01-01' AS datetime2(0)), NULL, 'goc', NULL
        FROM inserted i
        WHERE NOT EXISTS (SELECT 1 FROM dbo.MoldStdCycleHist h WHERE h.MoldId = i.MoldId);
        RETURN;
    END

    IF UPDATE(StdCycleSec)
    BEGIN
        INSERT INTO dbo.MoldStdCycleHist (MoldId, StdCycleSec, OldStdCycleSec, EffectiveFrom, ChangedBy, Source, Note)
        SELECT d.MoldId, d.StdCycleSec, NULL, CAST('2000-01-01' AS datetime2(0)), NULL, 'goc', NULL
        FROM inserted i
        JOIN deleted d ON d.MoldId = i.MoldId
        WHERE d.StdCycleSec <> i.StdCycleSec
          AND NOT EXISTS (SELECT 1 FROM dbo.MoldStdCycleHist h WHERE h.MoldId = i.MoldId);

        DECLARE @eff datetime2(0) = CAST(SYSDATETIME() AS datetime2(0));
        INSERT INTO dbo.MoldStdCycleHist (MoldId, StdCycleSec, OldStdCycleSec, EffectiveFrom, ChangedBy, Source, Note)
        SELECT i.MoldId, i.StdCycleSec, d.StdCycleSec, @eff,
               COALESCE(CAST(SESSION_CONTEXT(N'mes_user') AS nvarchar(100)), i.UpdatedBy, SUSER_SNAME()),
               COALESCE(CAST(SESSION_CONTEXT(N'mes_std_src') AS varchar(20)), 'sua'),
               CAST(SESSION_CONTEXT(N'mes_std_note') AS nvarchar(200))
        FROM inserted i
        JOIN deleted d ON d.MoldId = i.MoldId
        WHERE d.StdCycleSec <> i.StdCycleSec;
    END
END
GO

/* 5a. dbo.usp_CalcOeeShift – chép nguyên bản 114, chỉ đổi #mold_iv dùng dbo.vw_MoldStdCycle */
CREATE OR ALTER PROCEDURE dbo.usp_CalcOeeShift
    @FromDate date = NULL,
    @ToDate   date = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now datetime2(3) = SYSDATETIME();
    IF @ToDate   IS NULL SET @ToDate   = CAST(@now AS date);
    IF @FromDate IS NULL SET @FromDate = DATEADD(day, -1, @ToDate);

    -- Khong tinh lai ngay cu hon min(keepShotDays, keepEventDays) (dong bo tu 70_ApplockOeeVaTuNoi.sql)
    DECLARE @keepDays int = 730, @cfgKeep nvarchar(max);
    IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
        SELECT TOP (1) @cfgKeep = Value FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1;
    DECLARE @kShot int = ISNULL(TRY_CAST(JSON_VALUE(@cfgKeep, '$.keepShotDays') AS int), 730),
            @kEvt  int = ISNULL(TRY_CAST(JSON_VALUE(@cfgKeep, '$.keepEventDays') AS int), 730);
    IF @kShot < 30 SET @kShot = 30;
    IF @kEvt  < 30 SET @kEvt  = 30;
    SET @keepDays = CASE WHEN @kShot < @kEvt THEN @kShot ELSE @kEvt END;
    DECLARE @keepFrom date = DATEADD(day, 1 - @keepDays, CAST(@now AS date));
    IF @FromDate < @keepFrom SET @FromDate = @keepFrom;
    IF @FromDate > @ToDate RETURN;

    DECLARE @__lr int;
    EXEC @__lr = sp_getapplock @Resource = N'CalcOee', @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = 30000;
    IF @__lr < 0 RETURN;

    BEGIN TRY
        DECLARE @t0 time(0) = '00:00:00';
        DECLARE @sundayDayOff     bit = 1,
                @sundayNightOff   bit = 1,
                @holidayAutoOt    bit = 1,
                @holidayOtMinMin  int = 15,
                @holidayOtMinShot int = 20,
                @holidayWarmupH   int = 3,
                @oeeSkipNoPlan    bit = 1,
                @noPlanMinShots   int = 100,   -- 114: may khong KHSX chay < N shot = chay thu
                @noPlanMinMin     int = 30,    -- 114: may khong KHSX chay < N phut = chay thu
                @oeeSkipPoDone    bit = 1,
                @sVal             nvarchar(20);

        IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
        BEGIN
            DECLARE @sysJson nvarchar(max) = (SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1);
            IF @sysJson IS NOT NULL
            BEGIN
                SET @sVal = JSON_VALUE(@sysJson, '$.sundayDayOff');
                IF @sVal IS NOT NULL SET @sundayDayOff = CASE WHEN LOWER(@sVal) IN (N'false', N'0') THEN 0 ELSE 1 END;

                SET @sVal = JSON_VALUE(@sysJson, '$.sundayNightOff');
                IF @sVal IS NOT NULL SET @sundayNightOff = CASE WHEN LOWER(@sVal) IN (N'false', N'0') THEN 0 ELSE 1 END;

                SET @sVal = JSON_VALUE(@sysJson, '$.holidayAutoOvertime');
                IF @sVal IS NOT NULL SET @holidayAutoOt = CASE WHEN LOWER(@sVal) IN (N'false', N'0') THEN 0 ELSE 1 END;

                SET @sVal = JSON_VALUE(@sysJson, '$.oeeSkipNoPlan');
                IF @sVal IS NOT NULL SET @oeeSkipNoPlan = CASE WHEN LOWER(@sVal) IN (N'false', N'0') THEN 0 ELSE 1 END;

                SET @sVal = JSON_VALUE(@sysJson, '$.oeeSkipPoDone');
                IF @sVal IS NOT NULL SET @oeeSkipPoDone = CASE WHEN LOWER(@sVal) IN (N'false', N'0') THEN 0 ELSE 1 END;

                SET @holidayOtMinMin  = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, '$.holidayOtMinMin') AS int), @holidayOtMinMin);
                SET @holidayOtMinShot = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, '$.holidayOtMinShots') AS int), @holidayOtMinShot);
                SET @holidayWarmupH   = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, '$.holidayWarmupHours') AS int), @holidayWarmupH);
                SET @noPlanMinShots   = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, '$.oeeNoPlanMinShots') AS int), @noPlanMinShots);
                SET @noPlanMinMin     = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, '$.oeeNoPlanMinMin') AS int), @noPlanMinMin);
            END
        END
        IF @holidayOtMinMin  < 0 SET @holidayOtMinMin  = 0;
        IF @holidayOtMinMin  > 720 SET @holidayOtMinMin = 720;
        IF @holidayOtMinShot < 0 SET @holidayOtMinShot = 0;
        IF @holidayOtMinShot > 100000 SET @holidayOtMinShot = 100000;
        IF @holidayWarmupH   < 0 SET @holidayWarmupH   = 0;
        IF @holidayWarmupH   > 6 SET @holidayWarmupH   = 6;
        IF @noPlanMinShots   < 0 SET @noPlanMinShots   = 0;
        IF @noPlanMinShots   > 100000 SET @noPlanMinShots = 100000;
        IF @noPlanMinMin     < 0 SET @noPlanMinMin     = 0;
        IF @noPlanMinMin     > 720 SET @noPlanMinMin   = 720;

        IF OBJECT_ID(N'dbo.usp_InheritStopReason', N'P') IS NOT NULL
           AND @ToDate >= DATEADD(day, -2, CAST(@now AS date))
            EXEC dbo.usp_InheritStopReason;

        -- Bang #win_ext mo rong them 1 ngay truoc va 1 ngay sau de bat cap (dem nghi -> ca ngay lam viec)
        IF OBJECT_ID('tempdb..#win_ext') IS NOT NULL DROP TABLE #win_ext;
        DECLARE @extFrom date = DATEADD(day, -1, @FromDate),
                @extTo   date = DATEADD(day,  1, @ToDate);
        WITH d AS (
            SELECT @extFrom AS D
            UNION ALL SELECT DATEADD(day, 1, D) FROM d WHERE D < @extTo
        )
        SELECT s.ShiftId, d.D AS ShiftDate, x.ShiftStart, x.ShiftEnd,
               CASE WHEN x.ShiftEnd < @now THEN x.ShiftEnd ELSE CAST(@now AS datetime2(0)) END AS EffEnd,
               CAST(0 AS int) AS BreakSec,
               CASE WHEN s.EndTime <= s.StartTime THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS IsOvernight,
               COALESCE(
                   wcShift.IsWorking,
                   wcDay.IsWorking,
                   CASE
                       WHEN DATEDIFF(day, '19000107', d.D) % 7 = 0
                            AND ((s.EndTime > s.StartTime AND @sundayDayOff = 1)
                              OR (s.EndTime <= s.StartTime AND @sundayNightOff = 1))
                       THEN CAST(0 AS bit)
                       ELSE CAST(1 AS bit)
                   END
               ) AS IsWorking
        INTO #win_ext
        FROM d
        CROSS JOIN dbo.Shift s
        LEFT JOIN dbo.WorkCalendar wcShift ON wcShift.WorkDate = d.D AND wcShift.ShiftId = s.ShiftId
        LEFT JOIN dbo.WorkCalendar wcDay   ON wcDay.WorkDate   = d.D AND wcDay.ShiftId IS NULL
        CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, s.StartTime), CAST(d.D AS datetime2(0))) AS ShiftStart,
                            DATEADD(second, DATEDIFF(second, @t0, s.EndTime),
                                    CAST(CASE WHEN s.EndTime <= s.StartTime THEN DATEADD(day, 1, d.D) ELSE d.D END AS datetime2(0))) AS ShiftEnd) x
        WHERE s.Active = 1
        OPTION (MAXRECURSION 1000);

        IF OBJECT_ID('tempdb..#win') IS NOT NULL DROP TABLE #win;
        SELECT ShiftId, ShiftDate, ShiftStart, ShiftEnd, EffEnd, BreakSec, IsOvernight, IsWorking
        INTO #win
        FROM #win_ext
        WHERE ShiftDate >= @FromDate AND ShiftDate <= @ToDate AND ShiftStart < @now;

        DELETE FROM #win WHERE ShiftStart >= @now;

        IF EXISTS (SELECT 1 FROM #win)
        BEGIN
            IF OBJECT_ID('tempdb..#brk') IS NOT NULL DROP TABLE #brk;
            SELECT w.ShiftId, w.ShiftDate,
                   CASE WHEN x.BStart > w.ShiftStart THEN x.BStart ELSE w.ShiftStart END AS BStart,
                   CASE WHEN x.BEnd   < w.EffEnd     THEN x.BEnd   ELSE w.EffEnd     END AS BEnd
            INTO #brk
            FROM #win w
            JOIN dbo.Shift s ON s.ShiftId = w.ShiftId
            JOIN dbo.ShiftBreak sb ON sb.ShiftId = w.ShiftId
            CROSS APPLY (SELECT CASE WHEN sb.StartTime < s.StartTime THEN DATEADD(day, 1, w.ShiftDate) ELSE w.ShiftDate END AS BDate) bd
            CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, sb.StartTime), CAST(bd.BDate AS datetime2(0))) AS BStart,
                                DATEADD(second, DATEDIFF(second, @t0, sb.EndTime),
                                        CAST(CASE WHEN sb.EndTime <= sb.StartTime THEN DATEADD(day, 1, bd.BDate) ELSE bd.BDate END AS datetime2(0))) AS BEnd) x
            WHERE x.BEnd > w.ShiftStart AND x.BStart < w.EffEnd;

            UPDATE w SET BreakSec = ISNULL(b.Sec, 0)
            FROM #win w
            OUTER APPLY (
                SELECT SUM(DATEDIFF(second, b.BStart, b.BEnd)) AS Sec
                FROM #brk b
                WHERE b.ShiftId = w.ShiftId AND b.ShiftDate = w.ShiftDate
            ) b;

            DECLARE @minStart datetime2(0) = (SELECT MIN(ShiftStart) FROM #win),
                    @maxEnd   datetime2(0) = (SELECT MAX(EffEnd) FROM #win);

            IF OBJECT_ID('tempdb..#iv') IS NOT NULL DROP TABLE #iv;
            SELECT x.MachineId, x.Status, x.ReasonCode, x.StartTime, x.EndTime
            INTO #iv
            FROM (
                SELECT e.MachineId, e.Status, e.ReasonCode, e.StartTime,
                       ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), @now) AS EndTime
                FROM dbo.StatusEvent e
                WHERE e.StartTime < @maxEnd
                  AND e.StartTime >= ISNULL((SELECT MAX(p.StartTime) FROM dbo.StatusEvent p
                                             WHERE p.MachineId = e.MachineId AND p.StartTime <= @minStart), @minStart)
            ) x
            WHERE x.EndTime > @minStart
            OPTION (RECOMPILE);

            IF OBJECT_ID('tempdb..#tm') IS NOT NULL DROP TABLE #tm;
            SELECT m.MachineId, w.ShiftId, w.ShiftDate,
                   SUM(CASE WHEN iv.Status = 1 THEN o.Sec ELSE 0 END) AS RunSec,
                   SUM(CASE WHEN iv.Status = 2 THEN o.Sec ELSE 0 END) AS IdleSec,
                   SUM(CASE WHEN iv.Status = 3 THEN o.Sec ELSE 0 END) AS AlarmSec,
                   SUM(CASE WHEN iv.Status = 0 THEN o.Sec ELSE 0 END) AS OfflineSec,
                   SUM(CASE WHEN iv.Status <> 1 AND r.IsPlanned = 1
                            THEN CASE WHEN o.Sec > bo.Sec THEN o.Sec - bo.Sec ELSE 0 END
                            ELSE 0 END) AS PlannedStopSec
            INTO #tm
            FROM #win w
            CROSS JOIN dbo.Machine m
            LEFT JOIN #iv iv ON iv.MachineId = m.MachineId AND iv.EndTime > w.ShiftStart AND iv.StartTime < w.EffEnd
            LEFT JOIN dbo.StopReason r ON r.Code = iv.ReasonCode
            CROSS APPLY (SELECT CASE WHEN iv.MachineId IS NULL THEN 0 ELSE
                             DATEDIFF(second,
                                      CASE WHEN iv.StartTime > w.ShiftStart THEN iv.StartTime ELSE w.ShiftStart END,
                                      CASE WHEN iv.EndTime   < w.EffEnd     THEN iv.EndTime   ELSE w.EffEnd     END) END AS Sec,
                             CASE WHEN iv.StartTime > w.ShiftStart THEN iv.StartTime ELSE w.ShiftStart END AS S0,
                             CASE WHEN iv.EndTime   < w.EffEnd     THEN iv.EndTime   ELSE w.EffEnd     END AS S1) o
            OUTER APPLY (SELECT ISNULL(SUM(ov.Sec), 0) AS Sec
                         FROM #brk b
                         CROSS APPLY (SELECT DATEDIFF(second,
                                             CASE WHEN b.BStart > o.S0 THEN b.BStart ELSE o.S0 END,
                                             CASE WHEN b.BEnd   < o.S1 THEN b.BEnd   ELSE o.S1 END) AS Sec) ov
                         WHERE iv.MachineId IS NOT NULL AND iv.Status <> 1 AND r.IsPlanned = 1
                           AND b.ShiftId = w.ShiftId AND b.ShiftDate = w.ShiftDate
                           AND b.BEnd > o.S0 AND b.BStart < o.S1) bo
            WHERE m.Enabled = 1 OR EXISTS (SELECT 1 FROM #iv z WHERE z.MachineId = m.MachineId)
            GROUP BY m.MachineId, w.ShiftId, w.ShiftDate
            HAVING COUNT(iv.MachineId) > 0;

            -- #mold_iv mo rong lui them @holidayWarmupH gio de tinh Parts cho shot bat som truoc @minStart
            -- 124: cat khoang theo dbo.vw_MoldStdCycle de dung chu ky chuan hieu luc tai thoi diem shot
            DECLARE @moldMinStart datetime2(0) = DATEADD(hour, -@holidayWarmupH, @minStart);
            IF OBJECT_ID('tempdb..#mold_iv') IS NOT NULL DROP TABLE #mold_iv;
            SELECT z.MachineId,
                   CASE WHEN h.ValidFrom > z.StartTime THEN h.ValidFrom ELSE z.StartTime END AS StartTime,
                   CASE
                       WHEN h.ValidTo IS NULL OR h.ValidTo = CAST('9999-12-31' AS datetime2(0)) THEN z.EndTime
                       WHEN z.EndTime IS NULL OR h.ValidTo < z.EndTime THEN h.ValidTo
                       ELSE z.EndTime
                   END AS EndTime,
                   md.MoldId, md.Cavity,
                   ISNULL(h.StdCycleSec, md.StdCycleSec) AS StdCycleSec
            INTO #mold_iv
            FROM (SELECT mc.MachineId, mc.MoldId, mc.StartTime,
                         LEAD(mc.StartTime) OVER (PARTITION BY mc.MachineId ORDER BY mc.StartTime, mc.Id) AS EndTime
                  FROM dbo.MoldChange mc) z
            LEFT JOIN dbo.Mold md ON md.MoldId = z.MoldId
            LEFT JOIN dbo.vw_MoldStdCycle h
              ON h.MoldId = z.MoldId
             AND h.ValidFrom < ISNULL(z.EndTime, CAST('9999-12-31' AS datetime2(0)))
             AND h.ValidTo > z.StartTime
            WHERE z.StartTime < @maxEnd AND (z.EndTime IS NULL OR z.EndTime > @moldMinStart);
            CREATE CLUSTERED INDEX IX_mold_iv ON #mold_iv (MachineId, StartTime);

            IF OBJECT_ID('tempdb..#sh') IS NOT NULL DROP TABLE #sh;
            SELECT s.MachineId, w.ShiftId, w.ShiftDate,
                   SUM(s.ShotDelta)                                AS Shots,
                   SUM(s.ShotDelta * ISNULL(md.Cavity, 1))         AS Parts,
                   SUM(CAST(s.ShotDelta AS float) * md.StdCycleSec) AS StdRunSec,
                   SUM(CASE WHEN md.MoldId IS NULL THEN 1 ELSE 0 END) AS NoMoldShots,
                   SUM(CASE WHEN md.StdCycleSec IS NOT NULL THEN s.ShotDelta ELSE 0 END) AS MoldShots
            INTO #sh
            FROM #win w
            JOIN dbo.Shot s ON s.Ts >= w.ShiftStart AND s.Ts < w.EffEnd
            LEFT JOIN #mold_iv md ON md.MachineId = s.MachineId AND md.StartTime <= s.Ts AND (md.EndTime IS NULL OR s.Ts < md.EndTime)
            GROUP BY s.MachineId, w.ShiftId, w.ShiftDate
            OPTION (RECOMPILE);

            -- Bang #wu: các máy chỉ chạy trong khung bật sớm [ShiftEnd - @holidayWarmupH, ShiftEnd) của đêm nghỉ trước ca ngày làm việc
            IF OBJECT_ID('tempdb..#wu') IS NOT NULL DROP TABLE #wu;
            CREATE TABLE #wu (
                MachineId      int  NOT NULL,
                NightShiftDate date NOT NULL,
                NightShiftId   int  NOT NULL,
                DayShiftDate   date NOT NULL,
                DayShiftId     int  NOT NULL,
                WuShots        int  NOT NULL,
                WuParts        int  NOT NULL
            );
            IF @holidayWarmupH > 0
            BEGIN
                ;WITH pairs AS (
                    SELECT wn.ShiftDate AS NightShiftDate, wn.ShiftId AS NightShiftId,
                           wn.ShiftStart AS NightStart, wn.ShiftEnd AS NightEnd,
                           CASE WHEN DATEADD(hour, -@holidayWarmupH, wn.ShiftEnd) > wn.ShiftStart
                                THEN DATEADD(hour, -@holidayWarmupH, wn.ShiftEnd)
                                ELSE wn.ShiftStart END AS WuStart,
                           wd.ShiftDate AS DayShiftDate, wd.ShiftId AS DayShiftId
                    FROM #win_ext wn
                    JOIN #win_ext wd ON wd.ShiftStart = wn.ShiftEnd
                    WHERE wn.IsOvernight = 1 AND wn.IsWorking = 0
                      AND wd.IsOvernight = 0 AND wd.IsWorking = 1
                      AND wn.ShiftStart < @now
                )
                INSERT #wu (MachineId, NightShiftDate, NightShiftId, DayShiftDate, DayShiftId, WuShots, WuParts)
                SELECT s.MachineId, p.NightShiftDate, p.NightShiftId, p.DayShiftDate, p.DayShiftId,
                       SUM(CASE WHEN s.Ts >= p.WuStart THEN s.ShotDelta ELSE 0 END) AS WuShots,
                       SUM(CASE WHEN s.Ts >= p.WuStart THEN s.ShotDelta * ISNULL(md.Cavity, 1) ELSE 0 END) AS WuParts
                FROM pairs p
                JOIN dbo.Shot s ON s.Ts >= p.NightStart AND s.Ts < p.NightEnd AND s.Ts < @now
                LEFT JOIN #mold_iv md ON md.MachineId = s.MachineId AND md.StartTime <= s.Ts AND (md.EndTime IS NULL OR s.Ts < md.EndTime)
                GROUP BY s.MachineId, p.NightShiftDate, p.NightShiftId, p.DayShiftDate, p.DayShiftId
                HAVING SUM(CASE WHEN s.Ts < p.WuStart THEN s.ShotDelta ELSE 0 END) = 0
                   AND SUM(CASE WHEN s.Ts >= p.WuStart THEN s.ShotDelta ELSE 0 END) > 0
                OPTION (RECOMPILE);
            END

            IF OBJECT_ID('tempdb..#hp') IS NOT NULL DROP TABLE #hp;
            CREATE TABLE #hp (MachineId int NOT NULL, ShiftId int NOT NULL, ShiftDate date NOT NULL, PlannedSec int NOT NULL);
            IF EXISTS (SELECT 1 FROM #win WHERE IsWorking = 0)
            BEGIN
                DECLARE @holHourMin int = 10;
                IF @sysJson IS NOT NULL SET @holHourMin = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, '$.holidayOtHourMinMin') AS int), @holHourMin);
                IF @holHourMin < 0 SET @holHourMin = 0;
                IF @holHourMin > 60 SET @holHourMin = 60;
                ;WITH hr AS (
                    SELECT w.ShiftId, w.ShiftDate, hh.H0,
                           CASE WHEN DATEADD(hour, 1, hh.H0) < @now THEN DATEADD(hour, 1, hh.H0) ELSE CAST(@now AS datetime2(0)) END AS H1
                    FROM #win w
                    CROSS APPLY (SELECT TOP (26) DATEADD(hour, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1,
                                                         DATEADD(hour, DATEDIFF(hour, '20000101', w.ShiftStart), CAST('20000101' AS datetime2(0)))) AS H0
                                 FROM sys.all_objects) hh
                    WHERE w.IsWorking = 0 AND hh.H0 >= w.ShiftStart AND hh.H0 < w.ShiftEnd AND hh.H0 < @now
                ), z AS (
                    SELECT iv.MachineId, hr.ShiftId, hr.ShiftDate, hr.H0, hr.H1,
                           SUM(CASE WHEN iv.Status = 1 THEN o.Sec ELSE 0 END) AS RunSec,
                           SUM(CASE WHEN iv.Status <> 1 AND r.IsPlanned = 1 THEN CASE WHEN o.Sec > bo.Sec THEN o.Sec - bo.Sec ELSE 0 END ELSE 0 END) AS PStop
                    FROM hr
                    JOIN #iv iv ON iv.EndTime > hr.H0 AND iv.StartTime < hr.H1
                    LEFT JOIN dbo.StopReason r ON r.Code = iv.ReasonCode
                    CROSS APPLY (SELECT DATEDIFF(second, CASE WHEN iv.StartTime > hr.H0 THEN iv.StartTime ELSE hr.H0 END,
                                                          CASE WHEN iv.EndTime   < hr.H1 THEN iv.EndTime   ELSE hr.H1 END) AS Sec,
                                        CASE WHEN iv.StartTime > hr.H0 THEN iv.StartTime ELSE hr.H0 END AS S0,
                                        CASE WHEN iv.EndTime   < hr.H1 THEN iv.EndTime   ELSE hr.H1 END AS S1) o
                    OUTER APPLY (SELECT ISNULL(SUM(ov.Sec), 0) AS Sec
                                 FROM #brk b
                                 CROSS APPLY (SELECT DATEDIFF(second, CASE WHEN b.BStart > o.S0 THEN b.BStart ELSE o.S0 END,
                                                                      CASE WHEN b.BEnd   < o.S1 THEN b.BEnd   ELSE o.S1 END) AS Sec) ov
                                 WHERE iv.Status <> 1 AND r.IsPlanned = 1
                                   AND b.ShiftId = hr.ShiftId AND b.ShiftDate = hr.ShiftDate AND b.BEnd > o.S0 AND b.BStart < o.S1) bo
                    GROUP BY iv.MachineId, hr.ShiftId, hr.ShiftDate, hr.H0, hr.H1
                )
                INSERT #hp (MachineId, ShiftId, ShiftDate, PlannedSec)
                SELECT z.MachineId, z.ShiftId, z.ShiftDate,
                       SUM(CASE WHEN ISNULL(g.Shots, 0) > 0 AND ((@holHourMin > 0 AND z.RunSec >= @holHourMin * 60) OR (@holHourMin = 0 AND z.RunSec > 0))
                                 AND DATEDIFF(second, z.H0, z.H1) - ISNULL(bk.Sec, 0) - z.PStop > 0
                                THEN DATEDIFF(second, z.H0, z.H1) - ISNULL(bk.Sec, 0) - z.PStop ELSE 0 END)
                FROM z
                OUTER APPLY (SELECT SUM(s.ShotDelta) AS Shots FROM dbo.Shot s WHERE s.MachineId = z.MachineId AND s.Ts >= z.H0 AND s.Ts < z.H1) g
                OUTER APPLY (SELECT SUM(ov.Sec) AS Sec
                             FROM #brk b
                             CROSS APPLY (SELECT DATEDIFF(second, CASE WHEN b.BStart > z.H0 THEN b.BStart ELSE z.H0 END,
                                                                  CASE WHEN b.BEnd   < z.H1 THEN b.BEnd   ELSE z.H1 END) AS Sec) ov
                             WHERE b.ShiftId = z.ShiftId AND b.ShiftDate = z.ShiftDate AND b.BEnd > z.H0 AND b.BStart < z.H1) bk
                GROUP BY z.MachineId, z.ShiftId, z.ShiftDate
                OPTION (RECOMPILE);
            END

            -- Luat PO tuan (SQL 110, 15/12/2026): tinh thoi diem xong PO cua khuon de cat thoi gian dung sau khi xong PO
            IF OBJECT_ID('tempdb..#po_stop') IS NOT NULL DROP TABLE #po_stop;
            CREATE TABLE #po_stop (
                MachineId       int  NOT NULL,
                ShiftId         int  NOT NULL,
                ShiftDate       date NOT NULL,
                PostDoneStopSec int  NOT NULL
            );
            IF OBJECT_ID('tempdb..#po_pre_done') IS NOT NULL DROP TABLE #po_pre_done;
            CREATE TABLE #po_pre_done (
                MachineId int  NOT NULL,
                ShiftId   int  NOT NULL,
                ShiftDate date NOT NULL,
                IsPreDone bit  NOT NULL
            );

            IF @oeeSkipPoDone = 1 AND EXISTS (SELECT 1 FROM #win WHERE IsWorking = 1)
            BEGIN
                IF OBJECT_ID('tempdb..#weeks') IS NOT NULL DROP TABLE #weeks;
                SELECT DISTINCT DATEADD(day, -(DATEDIFF(day, '19000106', ShiftDate) % 7), ShiftDate) AS WeekStart
                INTO #weeks
                FROM #win
                WHERE IsWorking = 1;

                IF OBJECT_ID('tempdb..#wk_target') IS NOT NULL DROP TABLE #wk_target;
                ;WITH wk_items AS (
                    SELECT w.WeekStart, p.ItemCode
                    FROM #weeks w
                    JOIN dbo.PlanWeekPo p ON p.WeekStart = w.WeekStart AND p.PoProdQty > 0
                    UNION
                    SELECT w.WeekStart, s.ItemCode
                    FROM #weeks w
                    JOIN dbo.PlanShift s ON s.ShiftDate >= w.WeekStart AND s.ShiftDate <= DATEADD(day, 6, w.WeekStart) AND s.PlanQty > 0
                )
                SELECT wi.WeekStart, wi.ItemCode,
                       CAST(COALESCE(NULLIF(po.PoProdQty, 0), ps.SumPlanQty) AS bigint) AS TargetQty
                INTO #wk_target
                FROM wk_items wi
                LEFT JOIN dbo.PlanWeekPo po
                  ON po.WeekStart = wi.WeekStart AND po.ItemCode = wi.ItemCode AND po.PoProdQty > 0
                OUTER APPLY (
                    SELECT SUM(CAST(s.PlanQty AS bigint)) AS SumPlanQty
                    FROM dbo.PlanShift s
                    WHERE po.PoProdQty IS NULL
                      AND s.ItemCode = wi.ItemCode
                      AND s.ShiftDate >= wi.WeekStart
                      AND s.ShiftDate <= DATEADD(day, 6, wi.WeekStart)
                      AND s.PlanQty > 0
                ) ps
                WHERE COALESCE(NULLIF(po.PoProdQty, 0), ps.SumPlanQty) > 0;
                CREATE CLUSTERED INDEX IX_wk_target ON #wk_target (WeekStart, ItemCode);

                IF EXISTS (SELECT 1 FROM #wk_target)
                BEGIN
                    IF OBJECT_ID('tempdb..#wk_shifts') IS NOT NULL DROP TABLE #wk_shifts;
                    SELECT w.WeekStart, d.D AS ShiftDate, s.ShiftId, x.ShiftStart,
                           CASE WHEN x.ShiftEnd < @maxEnd THEN x.ShiftEnd ELSE @maxEnd END AS EffEnd
                    INTO #wk_shifts
                    FROM #weeks w
                    CROSS APPLY (VALUES (0),(1),(2),(3),(4),(5),(6)) n(k)
                    CROSS APPLY (SELECT DATEADD(day, n.k, w.WeekStart) AS D) d
                    CROSS JOIN dbo.Shift s
                    CROSS APPLY (
                        SELECT DATEADD(second, DATEDIFF(second, @t0, s.StartTime), CAST(d.D AS datetime2(0))) AS ShiftStart,
                               DATEADD(second, DATEDIFF(second, @t0, s.EndTime),
                                       CAST(CASE WHEN s.EndTime <= s.StartTime THEN DATEADD(day, 1, d.D) ELSE d.D END AS datetime2(0))) AS ShiftEnd
                    ) x
                    WHERE s.Active = 1 AND x.ShiftStart < @maxEnd;

                    IF EXISTS (SELECT 1 FROM #wk_shifts)
                    BEGIN
                        DECLARE @wkMinStart datetime2(0) = (SELECT MIN(ShiftStart) FROM #wk_shifts),
                                @wkMaxEnd   datetime2(0) = (SELECT MAX(EffEnd)     FROM #wk_shifts);

                        IF OBJECT_ID('tempdb..#wk_mi') IS NOT NULL DROP TABLE #wk_mi;
                        SELECT z.Id, z.MachineId, z.MoldId, z.StartTime, z.EndTime, ISNULL(md.Cavity, 1) AS Cavity
                        INTO #wk_mi
                        FROM (
                            SELECT mc.Id, mc.MachineId, mc.MoldId, mc.StartTime,
                                   LEAD(mc.StartTime) OVER (PARTITION BY mc.MachineId ORDER BY mc.StartTime, mc.Id) AS EndTime
                            FROM dbo.MoldChange mc
                        ) z
                        JOIN dbo.Mold md ON md.MoldId = z.MoldId
                        WHERE z.MoldId IS NOT NULL
                          AND z.StartTime < @wkMaxEnd
                          AND (z.EndTime IS NULL OR z.EndTime > @wkMinStart);

                        IF OBJECT_ID('tempdb..#item_seg') IS NOT NULL DROP TABLE #item_seg;
                        ;WITH ValidDecl AS (
                            SELECT m.Id AS MiId, d.StartTime, d.ItemCode,
                                   LEAD(d.StartTime) OVER (PARTITION BY m.Id ORDER BY d.StartTime) AS NextStart
                            FROM #wk_mi m
                            JOIN dbo.MachineItemRun d
                              ON d.MachineId = m.MachineId
                             AND d.StartTime >= m.StartTime
                             AND (m.EndTime IS NULL OR d.StartTime < m.EndTime)
                            WHERE EXISTS (
                                SELECT 1 FROM dbo.PlanItemMold pim
                                WHERE pim.MoldId = m.MoldId AND pim.ItemCode = d.ItemCode
                            )
                        ),
                        DeclSeg AS (
                            SELECT m.MachineId, m.MoldId, m.Cavity, m.StartTime AS SegStart,
                                   COALESCE(fd.FirstStart, m.EndTime) AS SegEnd,
                                   CAST(NULL AS nvarchar(60)) AS DeclaredItem
                            FROM #wk_mi m
                            OUTER APPLY (
                                SELECT MIN(d.StartTime) AS FirstStart
                                FROM dbo.MachineItemRun d
                                WHERE d.MachineId = m.MachineId
                                  AND d.StartTime >= m.StartTime
                                  AND (m.EndTime IS NULL OR d.StartTime < m.EndTime)
                                  AND EXISTS (
                                      SELECT 1 FROM dbo.PlanItemMold pim
                                      WHERE pim.MoldId = m.MoldId AND pim.ItemCode = d.ItemCode
                                  )
                            ) fd
                            WHERE fd.FirstStart IS NULL OR m.StartTime < fd.FirstStart
                            UNION ALL
                            SELECT m.MachineId, m.MoldId, m.Cavity, vd.StartTime AS SegStart,
                                   COALESCE(vd.NextStart, m.EndTime) AS SegEnd,
                                   vd.ItemCode AS DeclaredItem
                            FROM #wk_mi m
                            JOIN ValidDecl vd ON vd.MiId = m.Id
                        ),
                        MoldCand AS (
                            SELECT pim.MoldId, COUNT(*) AS CandCount
                            FROM dbo.PlanItemMold pim
                            WHERE pim.MoldId IS NOT NULL
                            GROUP BY pim.MoldId
                        ),
                        MoldShiftPlan AS (
                            SELECT d.ShiftDate, ps.ShiftId, pim.MoldId,
                                   SUM(CAST(ps.PlanQty AS bigint)) AS PlanQtySum,
                                   COUNT(*) AS PlanItemCount
                            FROM (SELECT DISTINCT ShiftDate FROM #wk_shifts) d
                            JOIN dbo.PlanShift ps ON ps.ShiftDate = d.ShiftDate AND ps.PlanQty > 0
                            JOIN dbo.PlanItemMold pim ON pim.ItemCode = ps.ItemCode AND pim.MoldId IS NOT NULL
                            GROUP BY d.ShiftDate, ps.ShiftId, pim.MoldId
                        )
                        SELECT sw.WeekStart, pim.ItemCode, ds.MachineId, rng.SegA, rng.SegB,
                               CASE
                                   WHEN ds.DeclaredItem IS NOT NULL THEN
                                       CASE WHEN ds.DeclaredItem = pim.ItemCode THEN CAST(ds.Cavity AS float) ELSE 0.0 END
                                   WHEN mc.CandCount = 1 THEN
                                       CAST(ds.Cavity AS float)
                                   WHEN ISNULL(msp.PlanItemCount, 0) = 1 AND ISNULL(ps.PlanQty, 0) > 0 THEN
                                       CAST(ds.Cavity AS float)
                                   WHEN ISNULL(msp.PlanItemCount, 0) >= 2 AND ISNULL(msp.PlanQtySum, 0) > 0 AND ISNULL(ps.PlanQty, 0) > 0 THEN
                                       CAST(ds.Cavity AS float) * ps.PlanQty / msp.PlanQtySum
                                   ELSE 0.0
                               END AS PartPerShot
                        INTO #item_seg
                        FROM DeclSeg ds
                        JOIN #wk_shifts sw
                          ON (ds.SegEnd IS NULL OR ds.SegEnd > sw.ShiftStart)
                         AND ds.SegStart < sw.EffEnd
                        CROSS APPLY (
                            SELECT CASE WHEN ds.SegStart > sw.ShiftStart THEN ds.SegStart ELSE sw.ShiftStart END AS SegA,
                                   CASE WHEN ds.SegEnd IS NULL OR sw.EffEnd < ds.SegEnd THEN sw.EffEnd ELSE ds.SegEnd END AS SegB
                        ) rng
                        JOIN dbo.PlanItemMold pim ON pim.MoldId = ds.MoldId
                        JOIN #wk_target wt ON wt.WeekStart = sw.WeekStart AND wt.ItemCode = pim.ItemCode
                        JOIN MoldCand mc ON mc.MoldId = ds.MoldId
                        LEFT JOIN MoldShiftPlan msp
                          ON msp.ShiftDate = sw.ShiftDate AND msp.ShiftId = sw.ShiftId AND msp.MoldId = ds.MoldId
                        LEFT JOIN dbo.PlanShift ps
                          ON ps.ShiftDate = sw.ShiftDate AND ps.ShiftId = sw.ShiftId AND ps.ItemCode = pim.ItemCode
                        WHERE rng.SegA < rng.SegB
                        OPTION (RECOMPILE);

                        DELETE FROM #item_seg WHERE PartPerShot <= 0;
                        CREATE CLUSTERED INDEX IX_item_seg ON #item_seg (MachineId, SegA, SegB);

                        IF OBJECT_ID('tempdb..#item_done') IS NOT NULL DROP TABLE #item_done;
                        CREATE TABLE #item_done (
                            WeekStart  date         NOT NULL,
                            ItemCode   nvarchar(60) NOT NULL,
                            ItemDoneAt datetime2(0) NOT NULL
                        );

                        DECLARE @shotMin datetime2(0) = (SELECT MIN(SegA) FROM #item_seg),
                                @shotMax datetime2(0) = (SELECT MAX(SegB) FROM #item_seg);

                        IF @shotMin IS NOT NULL
                        BEGIN
                            IF OBJECT_ID('tempdb..#item_shot') IS NOT NULL DROP TABLE #item_shot;
                            SELECT seg.WeekStart, seg.ItemCode, s.Ts,
                                   CAST(s.ShotDelta AS float) * seg.PartPerShot AS PartQty
                            INTO #item_shot
                            FROM dbo.Shot s
                            JOIN #item_seg seg
                              ON seg.MachineId = s.MachineId
                             AND s.Ts >= seg.SegA
                             AND s.Ts <  seg.SegB
                            WHERE s.Ts >= @shotMin
                              AND s.Ts <  @shotMax
                              AND s.ShotDelta > 0
                            OPTION (RECOMPILE);

                            IF OBJECT_ID('tempdb..#cand_done') IS NOT NULL DROP TABLE #cand_done;
                            SELECT isht.WeekStart, isht.ItemCode, wt.TargetQty
                            INTO #cand_done
                            FROM #item_shot isht
                            JOIN #wk_target wt ON wt.WeekStart = isht.WeekStart AND wt.ItemCode = isht.ItemCode
                            GROUP BY isht.WeekStart, isht.ItemCode, wt.TargetQty
                            HAVING SUM(isht.PartQty) + 1e-6 >= wt.TargetQty;

                            IF EXISTS (SELECT 1 FROM #cand_done)
                            BEGIN
                                ;WITH agg_ts AS (
                                    SELECT isht.WeekStart, isht.ItemCode, isht.Ts,
                                           SUM(isht.PartQty) AS PartQty, cd.TargetQty
                                    FROM #item_shot isht
                                    JOIN #cand_done cd ON cd.WeekStart = isht.WeekStart AND cd.ItemCode = isht.ItemCode
                                    GROUP BY isht.WeekStart, isht.ItemCode, isht.Ts, cd.TargetQty
                                ),
                                run AS (
                                    SELECT WeekStart, ItemCode, Ts, TargetQty,
                                           SUM(PartQty) OVER (PARTITION BY WeekStart, ItemCode ORDER BY Ts ROWS UNBOUNDED PRECEDING) AS CumParts
                                    FROM agg_ts
                                )
                                INSERT #item_done (WeekStart, ItemCode, ItemDoneAt)
                                SELECT WeekStart, ItemCode, MIN(Ts) AS ItemDoneAt
                                FROM run
                                WHERE CumParts + 1e-6 >= TargetQty
                                GROUP BY WeekStart, ItemCode
                                OPTION (RECOMPILE);
                            END
                        END

                        IF EXISTS (SELECT 1 FROM #item_done)
                        BEGIN
                            IF OBJECT_ID('tempdb..#ca_mold_done') IS NOT NULL DROP TABLE #ca_mold_done;
                            SELECT w.ShiftId, w.ShiftDate, w.ShiftStart, w.EffEnd,
                                   miv.MachineId, miv.StartTime AS MivStart, miv.EndTime AS MivEnd,
                                   md.MoldDoneAt
                            INTO #ca_mold_done
                            FROM #win w
                            JOIN #mold_iv miv
                              ON miv.MoldId IS NOT NULL
                             AND miv.StartTime < w.EffEnd
                             AND (miv.EndTime IS NULL OR miv.EndTime > w.ShiftStart)
                            CROSS APPLY (
                                SELECT DATEADD(day, -(DATEDIFF(day, '19000106', w.ShiftDate) % 7), w.ShiftDate) AS WeekStart
                            ) wk
                            CROSS APPLY (
                                SELECT COUNT(*) AS TotalItems,
                                       SUM(CASE WHEN idn.ItemDoneAt IS NOT NULL THEN 1 ELSE 0 END) AS DoneItems,
                                       MAX(idn.ItemDoneAt) AS MoldDoneAt
                                FROM dbo.PlanItemMold pim
                                JOIN #wk_target wt
                                  ON wt.WeekStart = wk.WeekStart AND wt.ItemCode = pim.ItemCode
                                LEFT JOIN #item_done idn
                                  ON idn.WeekStart = wk.WeekStart AND idn.ItemCode = pim.ItemCode
                                WHERE pim.MoldId = miv.MoldId
                            ) md
                            WHERE w.IsWorking = 1
                              AND md.TotalItems > 0
                              AND md.DoneItems = md.TotalItems
                              AND md.MoldDoneAt < CASE WHEN miv.EndTime IS NOT NULL AND miv.EndTime < w.EffEnd THEN miv.EndTime ELSE w.EffEnd END;

                            IF EXISTS (SELECT 1 FROM #ca_mold_done)
                            BEGIN
                                INSERT #po_pre_done (MachineId, ShiftId, ShiftDate, IsPreDone)
                                SELECT DISTINCT cm.MachineId, cm.ShiftId, cm.ShiftDate, CAST(1 AS bit)
                                FROM #ca_mold_done cm
                                WHERE cm.MivStart <= cm.ShiftStart
                                  AND (cm.MivEnd IS NULL OR cm.MivEnd > cm.ShiftStart)
                                  AND cm.MoldDoneAt <= cm.ShiftStart;

                                ;WITH dm AS (
                                    SELECT cm.MachineId, cm.ShiftId, cm.ShiftDate,
                                           CASE WHEN a.S > cm.MoldDoneAt THEN a.S ELSE cm.MoldDoneAt END AS DoneFrom,
                                           CASE WHEN cm.MivEnd IS NOT NULL AND cm.MivEnd < cm.EffEnd THEN cm.MivEnd ELSE cm.EffEnd END AS DoneTo
                                    FROM #ca_mold_done cm
                                    CROSS APPLY (SELECT CASE WHEN cm.MivStart > cm.ShiftStart THEN cm.MivStart ELSE cm.ShiftStart END AS S) a
                                )
                                INSERT #po_stop (MachineId, ShiftId, ShiftDate, PostDoneStopSec)
                                SELECT dm.MachineId, dm.ShiftId, dm.ShiftDate,
                                       SUM(CASE WHEN o.Sec > bo.Sec THEN o.Sec - bo.Sec ELSE 0 END) AS PostDoneStopSec
                                FROM dm
                                JOIN #iv iv
                                  ON iv.MachineId = dm.MachineId
                                 AND iv.EndTime   > dm.DoneFrom
                                 AND iv.StartTime < dm.DoneTo
                                LEFT JOIN dbo.StopReason r ON r.Code = iv.ReasonCode
                                CROSS APPLY (
                                    SELECT CASE WHEN iv.StartTime > dm.DoneFrom THEN iv.StartTime ELSE dm.DoneFrom END AS S0,
                                           CASE WHEN iv.EndTime   < dm.DoneTo   THEN iv.EndTime   ELSE dm.DoneTo   END AS S1
                                ) p
                                CROSS APPLY (SELECT DATEDIFF(second, p.S0, p.S1) AS Sec) o
                                OUTER APPLY (
                                    SELECT ISNULL(SUM(ov.Sec), 0) AS Sec
                                    FROM #brk b
                                    CROSS APPLY (
                                        SELECT DATEDIFF(second,
                                                        CASE WHEN b.BStart > p.S0 THEN b.BStart ELSE p.S0 END,
                                                        CASE WHEN b.BEnd   < p.S1 THEN b.BEnd   ELSE p.S1 END) AS Sec
                                    ) ov
                                    WHERE b.ShiftId = dm.ShiftId AND b.ShiftDate = dm.ShiftDate
                                      AND b.BEnd > p.S0 AND b.BStart < p.S1
                                ) bo
                                WHERE dm.DoneFrom < dm.DoneTo
                                  AND iv.Status <> 1
                                  AND ISNULL(r.IsPlanned, 0) = 0
                                GROUP BY dm.MachineId, dm.ShiftId, dm.ShiftDate
                                OPTION (RECOMPILE);
                            END
                        END
                    END
                END
            END

            ;WITH base AS (
                SELECT t.MachineId, t.ShiftDate, t.ShiftId, w.ShiftStart, w.ShiftEnd,
                       DATEDIFF(second, w.ShiftStart, w.EffEnd) AS ElapsedSec,
                       w.BreakSec, t.PlannedStopSec + ISNULL(ps.PostDoneStopSec, 0) AS RawPlannedStopSec,
                       t.RunSec, t.IdleSec, t.AlarmSec, t.OfflineSec,
                       -- Ca dem nghi chi bat may som -> chuyen Shots/Parts sang ca ngay (tranh cong trung)
                       -- Ca ngay ke tiep -> cong them WuShots/WuParts; StdRunSec giu nguyen cua dung khung ca ngay de khong meo Performance
                       CASE WHEN wuN.MachineId IS NOT NULL THEN 0
                            ELSE ISNULL(sh.Shots, 0) + ISNULL(wuD.WuShots, 0) END AS Shots,
                       CASE WHEN wuN.MachineId IS NOT NULL THEN 0
                            ELSE ISNULL(sh.Parts, 0) + ISNULL(wuD.WuParts, 0) END AS Parts,
                       CASE WHEN wuN.MachineId IS NOT NULL THEN NULL
                            WHEN ISNULL(sh.MoldShots, 0) > 0 THEN sh.StdRunSec * CAST(sh.Shots AS float) / sh.MoldShots END AS StdRunSec,
                       ISNULL(rj.Qty, 0) AS Rejects, w.IsWorking, ISNULL(hp.PlannedSec, 0) AS HolPlanned,
                       CASE
                           WHEN w.IsWorking = 1 THEN
                               CASE WHEN @oeeSkipPoDone = 1
                                     AND ppd.IsPreDone = 1
                                     AND t.RunSec = 0
                                     AND ISNULL(sh.Shots, 0) + ISNULL(wuD.WuShots, 0) = 0
                                    THEN 0
                                    WHEN @oeeSkipNoPlan = 0
                                      OR ISNULL(hpl.HasPlan, 0) = 1
                                      OR ((t.RunSec > 0 OR ISNULL(sh.Shots, 0) > 0)              -- 114: khong KHSX ma chay du nguong moi tinh
                                          AND (@noPlanMinShots = 0 OR ISNULL(sh.Shots, 0) >= @noPlanMinShots)
                                          AND (@noPlanMinMin = 0 OR t.RunSec >= @noPlanMinMin * 60))
                                    THEN 1
                                    ELSE 0
                               END
                           WHEN wuN.MachineId IS NOT NULL THEN 0
                           WHEN @holidayAutoOt = 0 THEN 0
                           WHEN @holidayOtMinMin > 0 AND @holidayOtMinShot > 0
                                THEN CASE WHEN t.RunSec >= @holidayOtMinMin * 60 AND ISNULL(sh.Shots, 0) >= @holidayOtMinShot THEN 1 ELSE 0 END
                           WHEN @holidayOtMinMin > 0
                                THEN CASE WHEN t.RunSec >= @holidayOtMinMin * 60 THEN 1 ELSE 0 END
                           WHEN @holidayOtMinShot > 0
                                THEN CASE WHEN ISNULL(sh.Shots, 0) >= @holidayOtMinShot THEN 1 ELSE 0 END
                           ELSE CASE WHEN t.RunSec > 0 OR ISNULL(sh.Shots, 0) > 0 THEN 1 ELSE 0 END
                       END AS IsActivePlan
                FROM #tm t
                JOIN #win w ON w.ShiftId = t.ShiftId AND w.ShiftDate = t.ShiftDate
                LEFT JOIN #sh sh ON sh.MachineId = t.MachineId AND sh.ShiftId = t.ShiftId AND sh.ShiftDate = t.ShiftDate
                LEFT JOIN #hp hp ON hp.MachineId = t.MachineId AND hp.ShiftId = t.ShiftId AND hp.ShiftDate = t.ShiftDate
                LEFT JOIN #wu wuN ON wuN.MachineId = t.MachineId AND wuN.NightShiftId = t.ShiftId AND wuN.NightShiftDate = t.ShiftDate
                LEFT JOIN #wu wuD ON wuD.MachineId = t.MachineId AND wuD.DayShiftId = t.ShiftId AND wuD.DayShiftDate = t.ShiftDate
                LEFT JOIN #po_stop ps ON ps.MachineId = t.MachineId AND ps.ShiftId = t.ShiftId AND ps.ShiftDate = t.ShiftDate
                LEFT JOIN #po_pre_done ppd ON ppd.MachineId = t.MachineId AND ppd.ShiftId = t.ShiftId AND ppd.ShiftDate = t.ShiftDate
                OUTER APPLY dbo.fn_MachineHasShiftPlan(t.MachineId, t.ShiftDate, t.ShiftId, w.ShiftStart) hpl
                OUTER APPLY (SELECT SUM(r.Qty) AS Qty FROM dbo.Reject r
                             WHERE r.MachineId = t.MachineId AND r.ShiftId = t.ShiftId AND r.ShiftDate = t.ShiftDate) rj
            ), calc AS (
                SELECT b.MachineId, b.ShiftDate, b.ShiftId, b.ShiftStart, b.ShiftEnd,
                       b.ElapsedSec, b.BreakSec,
                       CASE WHEN b.IsActivePlan = 1 AND b.IsWorking = 0 THEN CASE WHEN b.ElapsedSec - b.BreakSec - b.HolPlanned > 0 THEN b.ElapsedSec - b.BreakSec - b.HolPlanned ELSE 0 END
                            WHEN b.IsActivePlan = 1 THEN b.RawPlannedStopSec
                            WHEN b.ElapsedSec > b.BreakSec THEN b.ElapsedSec - b.BreakSec
                            ELSE 0 END AS PlannedStopSec,
                       CASE WHEN b.IsActivePlan = 0 THEN 0
                            WHEN b.IsWorking = 0 THEN b.HolPlanned
                            WHEN b.ElapsedSec - b.BreakSec - b.RawPlannedStopSec > 0
                            THEN b.ElapsedSec - b.BreakSec - b.RawPlannedStopSec ELSE 0 END AS PlannedSec,
                       b.RunSec, b.IdleSec, b.AlarmSec, b.OfflineSec,
                       b.Shots, b.Parts, b.StdRunSec, b.Rejects
                FROM base b
            ), k AS (
                SELECT c.*,
                       CASE WHEN c.PlannedSec > 0 THEN CAST(c.RunSec AS float) / c.PlannedSec END AS A0,
                       CASE WHEN c.RunSec > 0 AND c.StdRunSec IS NOT NULL THEN c.StdRunSec / c.RunSec END AS P0,
                       CASE WHEN c.Parts > 0 THEN CAST(c.Parts - CASE WHEN c.Rejects > c.Parts THEN c.Parts ELSE c.Rejects END AS float) / c.Parts END AS Q0
                FROM calc c
            ), f AS (
                SELECT k.*,
                       CAST(CASE WHEN A0 > 1 THEN 1 ELSE A0 END AS decimal(6,4)) AS A,
                       CAST(CASE WHEN P0 > 1 THEN 1 ELSE P0 END AS decimal(6,4)) AS P,
                       CAST(CASE WHEN Q0 > 1 THEN 1 ELSE Q0 END AS decimal(6,4)) AS Q
                FROM k
            )
            MERGE dbo.OeeShift AS tgt
            USING (SELECT f.*,
                          CAST(CASE WHEN f.PlannedSec = 0 THEN NULL
                                    WHEN f.RunSec = 0 THEN 0
                                    ELSE f.A * f.P * ISNULL(f.Q, 1) END AS decimal(6,4)) AS O
                   FROM f) AS src
            ON tgt.MachineId = src.MachineId AND tgt.ShiftDate = src.ShiftDate AND tgt.ShiftId = src.ShiftId
            WHEN MATCHED THEN UPDATE SET
                ShiftStart = src.ShiftStart, ShiftEnd = src.ShiftEnd, ElapsedSec = src.ElapsedSec, BreakSec = src.BreakSec,
                PlannedStopSec = src.PlannedStopSec, PlannedSec = src.PlannedSec, RunSec = src.RunSec, IdleSec = src.IdleSec,
                AlarmSec = src.AlarmSec, OfflineSec = src.OfflineSec, Shots = src.Shots, TotalParts = src.Parts,
                RejectParts = src.Rejects, StdRunSec = src.StdRunSec, Availability = src.A, Performance = src.P,
                Quality = src.Q, OEE = src.O, UpdatedAt = SYSDATETIME()
            WHEN NOT MATCHED THEN INSERT
                (MachineId, ShiftDate, ShiftId, ShiftStart, ShiftEnd, ElapsedSec, BreakSec, PlannedStopSec, PlannedSec,
                 RunSec, IdleSec, AlarmSec, OfflineSec, Shots, TotalParts, RejectParts, StdRunSec,
                 Availability, Performance, Quality, OEE, UpdatedAt)
                VALUES
                (src.MachineId, src.ShiftDate, src.ShiftId, src.ShiftStart, src.ShiftEnd, src.ElapsedSec, src.BreakSec,
                 src.PlannedStopSec, src.PlannedSec, src.RunSec, src.IdleSec, src.AlarmSec, src.OfflineSec, src.Shots,
                 src.Parts, src.Rejects, src.StdRunSec, src.A, src.P, src.Q, src.O, SYSDATETIME());
        END
    END TRY
    BEGIN CATCH
        EXEC sp_releaseapplock @Resource = N'CalcOee', @LockOwner = N'Session';
        THROW;
    END CATCH
    EXEC sp_releaseapplock @Resource = N'CalcOee', @LockOwner = N'Session';
END
GO

/* 5b. dbo.usp_CalcShotHour – chép nguyên bản 70, chỉ thêm #std từ dbo.vw_MoldStdCycle */
IF OBJECT_ID(N'dbo.ShotHour') IS NOT NULL
BEGIN
    EXEC(N'
CREATE OR ALTER PROCEDURE dbo.usp_CalcShotHour
    @From datetime2(0) = NULL,
    @To   datetime2(0) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now datetime2(3) = SYSDATETIME();
    DECLARE @nowH datetime2(0) = DATEADD(hour, DATEDIFF(hour, ''20000101'', @now), CAST(''20000101'' AS datetime2(0)));
    IF @To IS NULL OR @To > @now SET @To = DATEADD(hour, 1, @nowH);
    IF @From IS NULL SET @From = DATEADD(hour, -3, @nowH);
    SET @From = DATEADD(hour, DATEDIFF(hour, ''20000101'', @From), CAST(''20000101'' AS datetime2(0)));

    DECLARE @keepDays int = 730, @cfgKeep nvarchar(max);
    IF OBJECT_ID(N''dbo.WebSetting'') IS NOT NULL
        SELECT TOP (1) @cfgKeep = Value FROM dbo.WebSetting WHERE Name = N''System'' AND ISJSON(Value) = 1;
    DECLARE @kShot int = ISNULL(TRY_CAST(JSON_VALUE(@cfgKeep, ''$.keepShotDays'') AS int), 730),
            @kEvt  int = ISNULL(TRY_CAST(JSON_VALUE(@cfgKeep, ''$.keepEventDays'') AS int), 730);
    IF @kShot < 30 SET @kShot = 30; IF @kEvt < 30 SET @kEvt = 30;
    SET @keepDays = CASE WHEN @kShot < @kEvt THEN @kShot ELSE @kEvt END;
    DECLARE @keepFrom date = DATEADD(day, 1 - @keepDays, CAST(@now AS date));
    IF @From < CAST(@keepFrom AS datetime2(0)) SET @From = CAST(@keepFrom AS datetime2(0));

    IF @From >= @To RETURN;
    IF DATEDIFF(day, @From, @To) > 62 SET @From = DATEADD(day, -62, @To);

    DECLARE @__lr int;
    EXEC @__lr = sp_getapplock @Resource = N''CalcOee'', @LockMode = N''Exclusive'', @LockOwner = N''Session'', @LockTimeout = 30000;
    IF @__lr < 0 RETURN;

    BEGIN TRY
        DECLARE @t0 time(0) = ''00:00:00'';
        DECLARE @sundayDayOff       bit = 1,
                @sundayNightOff     bit = 1,
                @holidayAutoOt      bit = 1,
                @holidayOtHourMin   int = 10,
                @sVal               nvarchar(20);

        IF OBJECT_ID(N''dbo.WebSetting'') IS NOT NULL
        BEGIN
            DECLARE @sysJson nvarchar(max) = (SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N''System'' AND ISJSON(Value) = 1);
            IF @sysJson IS NOT NULL
            BEGIN
                SET @sVal = JSON_VALUE(@sysJson, ''$.sundayDayOff'');
                IF @sVal IS NOT NULL SET @sundayDayOff = CASE WHEN LOWER(@sVal) IN (N''false'', N''0'') THEN 0 ELSE 1 END;

                SET @sVal = JSON_VALUE(@sysJson, ''$.sundayNightOff'');
                IF @sVal IS NOT NULL SET @sundayNightOff = CASE WHEN LOWER(@sVal) IN (N''false'', N''0'') THEN 0 ELSE 1 END;

                SET @sVal = JSON_VALUE(@sysJson, ''$.holidayAutoOvertime'');
                IF @sVal IS NOT NULL SET @holidayAutoOt = CASE WHEN LOWER(@sVal) IN (N''false'', N''0'') THEN 0 ELSE 1 END;

                SET @holidayOtHourMin = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, ''$.holidayOtHourMinMin'') AS int), @holidayOtHourMin);
            END
        END
        IF @holidayOtHourMin < 0 SET @holidayOtHourMin = 0;
        IF @holidayOtHourMin > 60 SET @holidayOtHourMin = 60;

        IF OBJECT_ID(N''dbo.usp_InheritStopReason'', N''P'') IS NOT NULL
           AND @To >= DATEADD(day, -2, @now)
            EXEC dbo.usp_InheritStopReason;

        IF OBJECT_ID(''tempdb..#hr'') IS NOT NULL DROP TABLE #hr;
        WITH n AS (SELECT TOP (DATEDIFF(hour, @From, @To)) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS k
                   FROM sys.all_objects a CROSS JOIN sys.all_objects b)
        SELECT DATEADD(hour, k, @From) AS H0,
               CASE WHEN DATEADD(hour, k + 1, @From) < @now THEN DATEADD(hour, k + 1, @From) ELSE CAST(@now AS datetime2(0)) END AS H1,
               CAST(1 AS bit) AS IsWorking
        INTO #hr FROM n;
        DELETE FROM #hr WHERE H0 >= @now;

        IF EXISTS (SELECT 1 FROM #hr)
        BEGIN
            DECLARE @a datetime2(0) = (SELECT MIN(H0) FROM #hr), @b datetime2(0) = (SELECT MAX(H1) FROM #hr);

            IF OBJECT_ID(''tempdb..#sw'') IS NOT NULL DROP TABLE #sw;
            WITH d AS (SELECT DATEADD(day, -1, CAST(@a AS date)) AS D
                       UNION ALL SELECT DATEADD(day, 1, D) FROM d WHERE D < CAST(@b AS date))
            SELECT x.ShiftStart, x.ShiftEnd,
                   COALESCE(
                       wcShift.IsWorking,
                       wcDay.IsWorking,
                       CASE
                           WHEN DATEDIFF(day, ''19000107'', d.D) % 7 = 0
                                AND ((s.EndTime > s.StartTime AND @sundayDayOff = 1)
                                  OR (s.EndTime <= s.StartTime AND @sundayNightOff = 1))
                           THEN CAST(0 AS bit)
                           ELSE CAST(1 AS bit)
                       END
                   ) AS IsWorking
            INTO #sw
            FROM d
            CROSS JOIN dbo.Shift s
            LEFT JOIN dbo.WorkCalendar wcShift ON wcShift.WorkDate = d.D AND wcShift.ShiftId = s.ShiftId
            LEFT JOIN dbo.WorkCalendar wcDay   ON wcDay.WorkDate   = d.D AND wcDay.ShiftId IS NULL
            CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, s.StartTime), CAST(d.D AS datetime2(0))) AS ShiftStart,
                                DATEADD(second, DATEDIFF(second, @t0, s.EndTime),
                                        CAST(CASE WHEN s.EndTime <= s.StartTime THEN DATEADD(day, 1, d.D) ELSE d.D END AS datetime2(0))) AS ShiftEnd) x
            WHERE s.Active = 1
            OPTION (MAXRECURSION 400);

            UPDATE h SET IsWorking = sw.IsWorking
            FROM #hr h
            CROSS APPLY (SELECT TOP (1) w.IsWorking FROM #sw w WHERE w.ShiftStart <= h.H0 AND h.H0 < w.ShiftEnd ORDER BY w.ShiftStart DESC) sw;

            IF OBJECT_ID(''tempdb..#brk'') IS NOT NULL DROP TABLE #brk;
            WITH d AS (SELECT DATEADD(day, -1, CAST(@a AS date)) AS D
                       UNION ALL SELECT DATEADD(day, 1, D) FROM d WHERE D < CAST(@b AS date))
            SELECT x.BStart, x.BEnd INTO #brk
            FROM d
            JOIN dbo.ShiftBreak sb ON 1 = 1
            JOIN dbo.Shift s ON s.ShiftId = sb.ShiftId AND s.Active = 1
            CROSS APPLY (SELECT CASE WHEN sb.StartTime < s.StartTime THEN DATEADD(day, 1, d.D) ELSE d.D END AS BDate) bd
            CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, sb.StartTime), CAST(bd.BDate AS datetime2(0))) AS BStart,
                                DATEADD(second, DATEDIFF(second, @t0, sb.EndTime),
                                        CAST(CASE WHEN sb.EndTime <= sb.StartTime THEN DATEADD(day, 1, bd.BDate) ELSE bd.BDate END AS datetime2(0))) AS BEnd) x
            OPTION (MAXRECURSION 400);

            IF OBJECT_ID(''tempdb..#iv'') IS NOT NULL DROP TABLE #iv;
            SELECT x.MachineId, x.Status, x.ReasonCode, x.StartTime, x.EndTime
            INTO #iv
            FROM (
                SELECT e.MachineId, e.Status, e.ReasonCode, e.StartTime,
                       ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), @now) AS EndTime
                FROM dbo.StatusEvent e
                WHERE e.StartTime < @b
                  AND e.StartTime >= ISNULL((SELECT MAX(p.StartTime) FROM dbo.StatusEvent p
                                             WHERE p.MachineId = e.MachineId AND p.StartTime <= @a), @a)
            ) x
            WHERE x.EndTime > @a
            OPTION (RECOMPILE);

            IF OBJECT_ID(''tempdb..#tm'') IS NOT NULL DROP TABLE #tm;
            SELECT m.MachineId, w.H0,
                   ISNULL(SUM(CASE WHEN iv.Status = 1 THEN o.Sec END), 0) AS RunSec,
                   ISNULL(SUM(CASE WHEN iv.Status = 2 THEN o.Sec END), 0) AS IdleSec,
                   ISNULL(SUM(CASE WHEN iv.Status = 3 THEN o.Sec END), 0) AS AlarmSec,
                   ISNULL(SUM(CASE WHEN iv.Status = 0 THEN o.Sec END), 0) AS OfflineSec,
                   ISNULL(SUM(CASE WHEN iv.Status <> 1 AND r.IsPlanned = 1
                                   THEN CASE WHEN o.Sec > bo.Sec THEN o.Sec - bo.Sec ELSE 0 END
                                   END), 0) AS PlannedStopSec
            INTO #tm
            FROM #hr w
            CROSS JOIN dbo.Machine m
            LEFT JOIN #iv iv ON iv.MachineId = m.MachineId AND iv.EndTime > w.H0 AND iv.StartTime < w.H1
            LEFT JOIN dbo.StopReason r ON r.Code = iv.ReasonCode
            CROSS APPLY (SELECT CASE WHEN iv.MachineId IS NULL THEN 0 ELSE
                             DATEDIFF(second, CASE WHEN iv.StartTime > w.H0 THEN iv.StartTime ELSE w.H0 END,
                                              CASE WHEN iv.EndTime   < w.H1 THEN iv.EndTime   ELSE w.H1 END) END AS Sec,
                             CASE WHEN iv.StartTime > w.H0 THEN iv.StartTime ELSE w.H0 END AS S0,
                             CASE WHEN iv.EndTime   < w.H1 THEN iv.EndTime   ELSE w.H1 END AS S1) o
            OUTER APPLY (SELECT ISNULL(SUM(ov.Sec), 0) AS Sec
                         FROM #brk b
                         CROSS APPLY (SELECT DATEDIFF(second,
                                             CASE WHEN b.BStart > o.S0 THEN b.BStart ELSE o.S0 END,
                                             CASE WHEN b.BEnd   < o.S1 THEN b.BEnd   ELSE o.S1 END) AS Sec) ov
                         WHERE iv.MachineId IS NOT NULL AND iv.Status <> 1 AND r.IsPlanned = 1
                           AND b.BEnd > o.S0 AND b.BStart < o.S1) bo
            WHERE m.Enabled = 1 OR EXISTS (SELECT 1 FROM #iv z WHERE z.MachineId = m.MachineId)
            GROUP BY m.MachineId, w.H0
            HAVING COUNT(iv.MachineId) > 0;

            IF OBJECT_ID(''tempdb..#std'') IS NOT NULL DROP TABLE #std;
            SELECT MoldId, StdCycleSec, ValidFrom, ValidTo
            INTO #std
            FROM dbo.vw_MoldStdCycle;
            CREATE CLUSTERED INDEX IX_std ON #std (MoldId, ValidFrom);

            IF OBJECT_ID(''tempdb..#sh'') IS NOT NULL DROP TABLE #sh;
            SELECT s.MachineId, DATEADD(hour, DATEDIFF(hour, ''20000101'', s.Ts), CAST(''20000101'' AS datetime2(0))) AS H0,
                   i.MoldId, s.ShotDelta, s.CycleTimeSec, ISNULL(h.StdCycleSec, md.StdCycleSec) AS StdCycleSec, md.Cavity
            INTO #sh
            FROM dbo.Shot s
            LEFT JOIN dbo.vw_MoldInterval i ON i.MachineId = s.MachineId AND s.Ts >= i.StartTime AND (i.EndTime IS NULL OR s.Ts < i.EndTime)
            LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId
            LEFT JOIN #std h ON h.MoldId = i.MoldId AND s.Ts >= h.ValidFrom AND s.Ts < h.ValidTo
            WHERE s.Ts >= @a AND s.Ts < @b
            OPTION (RECOMPILE);

            IF OBJECT_ID(''tempdb..#sg'') IS NOT NULL DROP TABLE #sg;
            SELECT MachineId, H0,
                   SUM(ShotDelta) AS Shots,
                   SUM(ShotDelta * ISNULL(Cavity, 1)) AS Parts,
                   CASE WHEN SUM(CASE WHEN StdCycleSec IS NOT NULL THEN ShotDelta ELSE 0 END) > 0
                        THEN SUM(CAST(ShotDelta AS float) * StdCycleSec) * SUM(CAST(ShotDelta AS float))
                             / SUM(CASE WHEN StdCycleSec IS NOT NULL THEN CAST(ShotDelta AS float) ELSE 0 END) END AS StdRunSec,
                   SUM(CASE WHEN ShotDelta = 1 AND CycleTimeSec > 0 AND CycleTimeSec <= ISNULL(3 * StdCycleSec, 600) THEN CAST(CycleTimeSec AS float) END) AS CycleSum,
                   SUM(CASE WHEN ShotDelta = 1 AND CycleTimeSec > 0 AND CycleTimeSec <= ISNULL(3 * StdCycleSec, 600) THEN 1 ELSE 0 END) AS CycleN
            INTO #sg FROM #sh GROUP BY MachineId, H0;

            IF OBJECT_ID(''tempdb..#mm'') IS NOT NULL DROP TABLE #mm;
            SELECT MachineId, H0, MoldId INTO #mm
            FROM (SELECT MachineId, H0, MoldId, ROW_NUMBER() OVER (PARTITION BY MachineId, H0 ORDER BY SUM(ShotDelta) DESC) AS rn
                  FROM #sh WHERE MoldId IS NOT NULL GROUP BY MachineId, H0, MoldId) z
            WHERE rn = 1;

            MERGE dbo.ShotHour AS tgt
            USING (
                SELECT t.MachineId, t.H0,
                       DATEDIFF(second, w.H0, w.H1) AS ElapsedSec,
                       ISNULL(bk.Sec, 0) AS BreakSec,
                       CASE
                           WHEN w.IsWorking = 1 THEN t.PlannedStopSec
                           WHEN @holidayAutoOt = 1 AND ISNULL(g.Shots, 0) > 0 AND ((@holidayOtHourMin > 0 AND t.RunSec >= @holidayOtHourMin * 60) OR (@holidayOtHourMin = 0 AND t.RunSec > 0))
                                THEN t.PlannedStopSec
                           WHEN DATEDIFF(second, w.H0, w.H1) > ISNULL(bk.Sec, 0)
                                THEN DATEDIFF(second, w.H0, w.H1) - ISNULL(bk.Sec, 0)
                           ELSE 0
                       END AS PlannedStopSec,
                       t.RunSec, t.IdleSec, t.AlarmSec, t.OfflineSec,
                       ISNULL(g.Shots, 0) AS Shots, ISNULL(g.Parts, 0) AS Parts, g.StdRunSec, g.CycleSum, ISNULL(g.CycleN, 0) AS CycleN,
                       ISNULL(mm.MoldId, (SELECT TOP (1) i.MoldId FROM dbo.vw_MoldInterval i
                                          WHERE i.MachineId = t.MachineId AND i.StartTime < w.H1 AND (i.EndTime IS NULL OR i.EndTime > w.H0)
                                          ORDER BY i.StartTime DESC)) AS MoldId
                FROM #tm t
                JOIN #hr w ON w.H0 = t.H0
                LEFT JOIN #sg g ON g.MachineId = t.MachineId AND g.H0 = t.H0
                LEFT JOIN #mm mm ON mm.MachineId = t.MachineId AND mm.H0 = t.H0
                LEFT JOIN (SELECT w2.H0, SUM(ov.Sec) AS Sec
                           FROM #hr w2 JOIN #brk b ON b.BEnd > w2.H0 AND b.BStart < w2.H1
                           CROSS APPLY (SELECT DATEDIFF(second, CASE WHEN b.BStart > w2.H0 THEN b.BStart ELSE w2.H0 END,
                                                                CASE WHEN b.BEnd   < w2.H1 THEN b.BEnd   ELSE w2.H1 END) AS Sec) ov
                           GROUP BY w2.H0) bk ON bk.H0 = t.H0
            ) AS src
            ON tgt.MachineId = src.MachineId AND tgt.HourStart = src.H0
            WHEN MATCHED THEN UPDATE SET
                ElapsedSec = src.ElapsedSec, BreakSec = src.BreakSec, PlannedStopSec = src.PlannedStopSec, RunSec = src.RunSec,
                IdleSec = src.IdleSec, AlarmSec = src.AlarmSec, OfflineSec = src.OfflineSec, Shots = src.Shots, Parts = src.Parts,
                StdRunSec = src.StdRunSec, CycleSum = src.CycleSum, CycleN = src.CycleN, MoldId = src.MoldId, UpdatedAt = SYSDATETIME()
            WHEN NOT MATCHED THEN INSERT
                (MachineId, HourStart, ElapsedSec, BreakSec, PlannedStopSec, RunSec, IdleSec, AlarmSec, OfflineSec,
                 Shots, Parts, StdRunSec, CycleSum, CycleN, MoldId, UpdatedAt)
                VALUES (src.MachineId, src.H0, src.ElapsedSec, src.BreakSec, src.PlannedStopSec, src.RunSec, src.IdleSec, src.AlarmSec,
                        src.OfflineSec, src.Shots, src.Parts, src.StdRunSec, src.CycleSum, src.CycleN, src.MoldId, SYSDATETIME());
        END
    END TRY
    BEGIN CATCH
        EXEC sp_releaseapplock @Resource = N''CalcOee'', @LockOwner = N''Session'';
        THROW;
    END CATCH;
    EXEC sp_releaseapplock @Resource = N''CalcOee'', @LockOwner = N''Session'';
END');
END
GO

/* 6. Cấp quyền cho mes_app và mes_grafana */
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE ON dbo.MoldStdCycleHist TO mes_app;
    GRANT SELECT ON dbo.vw_MoldStdCycle TO mes_app;
    GRANT EXECUTE ON dbo.usp_CalcOeeShift TO mes_app;
    IF OBJECT_ID(N'dbo.usp_CalcShotHour', N'P') IS NOT NULL
        GRANT EXECUTE ON dbo.usp_CalcShotHour TO mes_app;
END
GO

IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.MoldStdCycleHist TO mes_grafana;
    GRANT SELECT ON dbo.vw_MoldStdCycle TO mes_grafana;
END
GO

PRINT N'124_LichSuChuKyChuan: xong';
GO

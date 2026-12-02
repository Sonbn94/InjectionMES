/* =====================================================================
   InjectionMES – 52_SuaOeeVaLyDoDung.sql   (29/11/2026)
   Sửa toàn diện logic Lý do dừng máy & tính OEE ca / theo giờ:
     1. dbo.usp_InheritStopReason: tự nối lý do dừng trong cùng lần dừng
        (không bị đứt sau 36 giờ, đọc ngưỡng runSec / dtIncludeOffline /
        dtInheritMaxDays từ WebSetting, hỗ trợ nối sang Status = 0 Offline,
        không lặp đuôi "(tự nối)").
     2. dbo.usp_CalcOee: tự gọi dbo.usp_InheritStopReason đầu thủ tục cho
        ca gần đây; sửa lỗi trừ kép giờ nghỉ ca (BreakSec) khi khoảng dừng
        có kế hoạch (KHONGKH / BAOTRI / KHUONKH) vắt qua ShiftBreak.
     3. dbo.usp_CalcShotHour: sửa đồng bộ lỗi trừ kép giờ nghỉ theo giờ.
     4. dbo.vw_MachineOverview: thêm PlannedSec, PlannedStopSec, RunSec,
        StdRunSec, RejectParts để Web Tổng quan & Grafana Andon TV tính
        OEE trọng số đồng nhất.
     5. dbo.vw_Downtime: bao gồm cả Status = 0 (Mất kết nối / Tắt máy) đã
        được gán lý do (VD: KHONGKH, BAOTRI) để biểu đồ Grafana khớp Web.
     6. Cấp quyền EXECUTE dbo.usp_InheritStopReason cho mes_app; tính lại
        OEE 7 ngày gần nhất.
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

/* ---------------------------------------------------------------------
   1. dbo.usp_InheritStopReason – tự nối lý do trong cùng lần dừng
   --------------------------------------------------------------------- */
CREATE OR ALTER PROCEDURE dbo.usp_InheritStopReason
    @RunSec         int  = NULL,
    @IncludeOffline bit  = NULL,
    @MaxSpanDays    int  = NULL,
    @ReturnSpan     bit  = 0
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now datetime2(3) = SYSDATETIME();

    IF @RunSec IS NULL
    BEGIN
        IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
            SELECT TOP (1) @RunSec = TRY_CAST(JSON_VALUE(Value, '$.runSec') AS int)
            FROM dbo.WebSetting WHERE Name = N'Downtime' AND ISJSON(Value) = 1;
        IF @RunSec IS NULL OR @RunSec < 0 OR @RunSec > 1800 SET @RunSec = 120;
    END

    IF @IncludeOffline IS NULL
    BEGIN
        DECLARE @incStr nvarchar(20) = NULL;
        IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
            SELECT TOP (1) @incStr = JSON_VALUE(Value, '$.dtIncludeOffline')
            FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1;
        SET @IncludeOffline = CASE WHEN LOWER(ISNULL(@incStr, N'true')) IN (N'false', N'0') THEN 0 ELSE 1 END;
    END

    IF @MaxSpanDays IS NULL
    BEGIN
        IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
            SELECT TOP (1) @MaxSpanDays = TRY_CAST(JSON_VALUE(Value, '$.dtInheritMaxDays') AS int)
            FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1;
        IF @MaxSpanDays IS NULL OR @MaxSpanDays < 2 OR @MaxSpanDays > 93 SET @MaxSpanDays = 30;
    END

    DECLARE @cutMax datetime2(3) = DATEADD(day, -@MaxSpanDays, @now);

    /* Lọc sớm các máy có cả sự kiện chưa lý do và sự kiện đã có lý do trong cửa sổ @MaxSpanDays */
    IF OBJECT_ID('tempdb..#cand') IS NOT NULL DROP TABLE #cand;
    SELECT DISTINCT e.MachineId
    INTO #cand
    FROM dbo.StatusEvent e
    WHERE e.StartTime >= @cutMax
      AND e.ReasonCode IS NULL
      AND (e.Status IN (2, 3) OR (@IncludeOffline = 1 AND e.Status = 0))
      AND EXISTS (
          SELECT 1 FROM dbo.StatusEvent p
          WHERE p.MachineId = e.MachineId
            AND p.StartTime >= ISNULL(
                    (SELECT MAX(b.StartTime) FROM dbo.StatusEvent b
                     WHERE b.MachineId = e.MachineId AND b.StartTime <= @cutMax),
                    @cutMax)
            AND p.StartTime <= e.StartTime
            AND p.ReasonCode IS NOT NULL
      );

    IF NOT EXISTS (SELECT 1 FROM #cand)
    BEGIN
        IF @ReturnSpan = 1
            SELECT CAST(NULL AS datetime2(3)) AS MinStart, CAST(NULL AS datetime2(3)) AS MaxEnd, 0 AS UpdatedRows;
        RETURN;
    END

    DECLARE @upd TABLE (Id bigint NOT NULL, MachineId int NOT NULL, StartTime datetime2(3) NOT NULL);

    WITH anchor AS (
        SELECT c.MachineId,
               ISNULL((SELECT MAX(p.StartTime) FROM dbo.StatusEvent p
                       WHERE p.MachineId = c.MachineId AND p.StartTime <= @cutMax), @cutMax) AS FromTs
        FROM #cand c
    ),
    e AS (
        SELECT se.Id, se.MachineId, se.StartTime, se.Status, se.ReasonCode, se.Note, se.UpdatedBy,
               ISNULL(LEAD(se.StartTime) OVER (PARTITION BY se.MachineId ORDER BY se.StartTime, se.Id), @now) AS EndTime
        FROM dbo.StatusEvent se
        JOIN anchor a ON a.MachineId = se.MachineId AND se.StartTime >= a.FromTs
    ),
    s AS (
        SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec FROM e
    ),
    g AS (
        SELECT *,
               SUM(CASE WHEN Status = 1 AND Sec >= @RunSec THEN 1 ELSE 0 END)
                   OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp,
               SUM(CASE WHEN Status = 1 THEN Sec ELSE 0 END)
                   OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS RunCum
        FROM s
    ),
    k AS (
        SELECT Id, MachineId, Grp, StartTime, ReasonCode, Note, UpdatedBy, RunCum,
               CASE WHEN ReasonCode IS NOT NULL AND ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối)' THEN 1 ELSE 0 END AS IsManual,
               SUM(CASE WHEN ReasonCode IS NOT NULL AND ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối)' THEN 1 ELSE 0 END)
                   OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS C
        FROM g
        WHERE Status IN (2, 3) OR (@IncludeOffline = 1 AND Status = 0)
    ),
    p AS (
        SELECT Id, ReasonCode AS Own, C, RunCum,
               MAX(CASE WHEN IsManual = 1 THEN ReasonCode END) OVER (PARTITION BY MachineId, Grp, C) AS ReasonCode,
               MAX(CASE WHEN IsManual = 1 THEN Note END) OVER (PARTITION BY MachineId, Grp, C) AS Note,
               MAX(CASE WHEN IsManual = 1 THEN UpdatedBy END) OVER (PARTITION BY MachineId, Grp, C) AS UpdatedBy,
               MAX(CASE WHEN IsManual = 1 THEN RunCum END) OVER (PARTITION BY MachineId, Grp, C) AS RunAtReason
        FROM k
    )
    UPDATE se
    SET ReasonCode = p.ReasonCode,
        Note = ISNULL(se.Note, p.Note),
        UpdatedBy = CASE
            WHEN p.UpdatedBy LIKE N'% (tự nối)' THEN p.UpdatedBy
            ELSE LEFT(ISNULL(p.UpdatedBy, N'') + N' (tự nối)', 50)
        END
    OUTPUT inserted.Id, inserted.MachineId, inserted.StartTime INTO @upd (Id, MachineId, StartTime)
    FROM dbo.StatusEvent se
    JOIN p ON p.Id = se.Id
    WHERE se.ReasonCode IS NULL AND p.Own IS NULL AND p.C > 0
      AND (p.RunCum - ISNULL(p.RunAtReason, p.RunCum)) < @RunSec;

    IF @ReturnSpan = 1
    BEGIN
        IF EXISTS (SELECT 1 FROM @upd)
            SELECT MIN(u.StartTime) AS MinStart,
                   MAX(ISNULL(nx.StartTime, @now)) AS MaxEnd,
                   COUNT(*) AS UpdatedRows
            FROM @upd u
            OUTER APPLY (SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n
                         WHERE n.MachineId = u.MachineId
                           AND (n.StartTime > u.StartTime OR (n.StartTime = u.StartTime AND n.Id > u.Id))
                         ORDER BY n.StartTime, n.Id) nx;
        ELSE
            SELECT CAST(NULL AS datetime2(3)) AS MinStart, CAST(NULL AS datetime2(3)) AS MaxEnd, 0 AS UpdatedRows;
    END
END
GO

/* ---------------------------------------------------------------------
   2. dbo.usp_CalcOee – tự nối lý do + không trừ kép giờ nghỉ ca
   --------------------------------------------------------------------- */
CREATE OR ALTER PROCEDURE dbo.usp_CalcOee
    @FromDate date = NULL,
    @ToDate   date = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now datetime2(3) = SYSDATETIME();
    IF @ToDate   IS NULL SET @ToDate   = CAST(@now AS date);
    IF @FromDate IS NULL SET @FromDate = DATEADD(day, -1, @ToDate);
    DECLARE @t0 time(0) = '00:00:00';

    /* Tự nối lý do cho các lần dừng gần đây trước khi tính OEE (kể cả ca đêm không ai mở web) */
    IF OBJECT_ID(N'dbo.usp_InheritStopReason', N'P') IS NOT NULL
       AND @ToDate >= DATEADD(day, -2, CAST(@now AS date))
        EXEC dbo.usp_InheritStopReason;

    /* 1. Khung thời gian từng ca */
    IF OBJECT_ID('tempdb..#win') IS NOT NULL DROP TABLE #win;
    WITH d AS (
        SELECT @FromDate AS D
        UNION ALL SELECT DATEADD(day, 1, D) FROM d WHERE D < @ToDate
    )
    SELECT s.ShiftId, d.D AS ShiftDate, x.ShiftStart, x.ShiftEnd,
           CASE WHEN x.ShiftEnd < @now THEN x.ShiftEnd ELSE CAST(@now AS datetime2(0)) END AS EffEnd,
           CAST(0 AS int) AS BreakSec
    INTO #win
    FROM d
    CROSS JOIN dbo.Shift s
    CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, s.StartTime), CAST(d.D AS datetime2(0))) AS ShiftStart,
                        DATEADD(second, DATEDIFF(second, @t0, s.EndTime),
                                CAST(CASE WHEN s.EndTime <= s.StartTime THEN DATEADD(day, 1, d.D) ELSE d.D END AS datetime2(0))) AS ShiftEnd) x
    WHERE s.Active = 1
    OPTION (MAXRECURSION 1000);

    DELETE FROM #win WHERE ShiftStart >= @now;          -- ca chưa bắt đầu
    IF NOT EXISTS (SELECT 1 FROM #win) RETURN;

    /* Các khung giờ nghỉ đã cắt vào [ShiftStart, EffEnd) từng ca (dùng tính BreakSec và tránh trừ kép PlannedStopSec) */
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

    /* 2. Các khoảng trạng thái (kết thúc = sự kiện kế tiếp, hoặc hiện tại) */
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
    WHERE x.EndTime > @minStart;

    /* 3. Thời gian theo trạng thái trong từng ca (PlannedStopSec chỉ tính phần ngoài giờ nghỉ #brk) */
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
    WHERE m.Enabled = 1
    GROUP BY m.MachineId, w.ShiftId, w.ShiftDate
    HAVING COUNT(iv.MachineId) > 0;

    /* 4. Shot, sản phẩm, thời gian chuẩn (khuôn theo lần thay khuôn gần nhất trước shot) */
    IF OBJECT_ID('tempdb..#sh') IS NOT NULL DROP TABLE #sh;
    SELECT s.MachineId, w.ShiftId, w.ShiftDate,
           SUM(s.ShotDelta)                                AS Shots,
           SUM(s.ShotDelta * ISNULL(md.Cavity, 1))         AS Parts,
           SUM(CAST(s.ShotDelta AS float) * md.StdCycleSec) AS StdRunSec,
           SUM(CASE WHEN md.MoldId IS NULL THEN 1 ELSE 0 END) AS NoMoldShots
    INTO #sh
    FROM #win w
    JOIN dbo.Shot s ON s.Ts >= w.ShiftStart AND s.Ts < w.EffEnd
    OUTER APPLY (SELECT TOP (1) mc.MoldId FROM dbo.MoldChange mc
                 WHERE mc.MachineId = s.MachineId AND mc.StartTime <= s.Ts
                 ORDER BY mc.StartTime DESC, mc.Id DESC) cm
    LEFT JOIN dbo.Mold md ON md.MoldId = cm.MoldId
    GROUP BY s.MachineId, w.ShiftId, w.ShiftDate;

    /* 5. Gộp + ghi vào OeeShift */
    WITH calc AS (
        SELECT t.MachineId, t.ShiftDate, t.ShiftId, w.ShiftStart, w.ShiftEnd,
               DATEDIFF(second, w.ShiftStart, w.EffEnd) AS ElapsedSec,
               w.BreakSec, t.PlannedStopSec,
               CASE WHEN DATEDIFF(second, w.ShiftStart, w.EffEnd) - w.BreakSec - t.PlannedStopSec > 0
                    THEN DATEDIFF(second, w.ShiftStart, w.EffEnd) - w.BreakSec - t.PlannedStopSec ELSE 0 END AS PlannedSec,
               t.RunSec, t.IdleSec, t.AlarmSec, t.OfflineSec,
               ISNULL(sh.Shots, 0) AS Shots, ISNULL(sh.Parts, 0) AS Parts,
               CASE WHEN ISNULL(sh.NoMoldShots, 0) = 0 THEN sh.StdRunSec END AS StdRunSec,   -- thiếu khuôn => không tính P
               ISNULL(rj.Qty, 0) AS Rejects
        FROM #tm t
        JOIN #win w ON w.ShiftId = t.ShiftId AND w.ShiftDate = t.ShiftDate
        LEFT JOIN #sh sh ON sh.MachineId = t.MachineId AND sh.ShiftId = t.ShiftId AND sh.ShiftDate = t.ShiftDate
        OUTER APPLY (SELECT SUM(r.Qty) AS Qty FROM dbo.Reject r
                     WHERE r.MachineId = t.MachineId AND r.ShiftId = t.ShiftId AND r.ShiftDate = t.ShiftDate) rj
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
GO

/* ---------------------------------------------------------------------
   3. dbo.usp_CalcShotHour – sửa đồng bộ trừ kép giờ nghỉ theo giờ
   --------------------------------------------------------------------- */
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
    IF @From >= @To RETURN;
    IF DATEDIFF(day, @From, @To) > 62 SET @From = DATEADD(day, -62, @To);
    DECLARE @t0 time(0) = ''00:00:00'';

    IF OBJECT_ID(N''dbo.usp_InheritStopReason'', N''P'') IS NOT NULL
       AND @To >= DATEADD(day, -2, @now)
        EXEC dbo.usp_InheritStopReason;

    IF OBJECT_ID(''tempdb..#hr'') IS NOT NULL DROP TABLE #hr;
    WITH n AS (SELECT TOP (DATEDIFF(hour, @From, @To)) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS k
               FROM sys.all_objects a CROSS JOIN sys.all_objects b)
    SELECT DATEADD(hour, k, @From) AS H0,
           CASE WHEN DATEADD(hour, k + 1, @From) < @now THEN DATEADD(hour, k + 1, @From) ELSE CAST(@now AS datetime2(0)) END AS H1
    INTO #hr FROM n;
    DELETE FROM #hr WHERE H0 >= @now;
    IF NOT EXISTS (SELECT 1 FROM #hr) RETURN;
    DECLARE @a datetime2(0) = (SELECT MIN(H0) FROM #hr), @b datetime2(0) = (SELECT MAX(H1) FROM #hr);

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
    WHERE x.EndTime > @a;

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

    IF OBJECT_ID(''tempdb..#sh'') IS NOT NULL DROP TABLE #sh;
    SELECT s.MachineId, DATEADD(hour, DATEDIFF(hour, ''20000101'', s.Ts), CAST(''20000101'' AS datetime2(0))) AS H0,
           i.MoldId, s.ShotDelta, s.CycleTimeSec, md.StdCycleSec, md.Cavity
    INTO #sh
    FROM dbo.Shot s
    LEFT JOIN dbo.vw_MoldInterval i ON i.MachineId = s.MachineId AND s.Ts >= i.StartTime AND (i.EndTime IS NULL OR s.Ts < i.EndTime)
    LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId
    WHERE s.Ts >= @a AND s.Ts < @b;

    IF OBJECT_ID(''tempdb..#sg'') IS NOT NULL DROP TABLE #sg;
    SELECT MachineId, H0,
           SUM(ShotDelta) AS Shots,
           SUM(ShotDelta * ISNULL(Cavity, 1)) AS Parts,
           CASE WHEN SUM(CASE WHEN MoldId IS NULL OR StdCycleSec IS NULL THEN 1 ELSE 0 END) = 0
                THEN SUM(CAST(ShotDelta AS float) * StdCycleSec) END AS StdRunSec,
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
        SELECT t.MachineId, t.H0, DATEDIFF(second, w.H0, w.H1) AS ElapsedSec,
               ISNULL(bk.Sec, 0) AS BreakSec,
               t.PlannedStopSec, t.RunSec, t.IdleSec, t.AlarmSec, t.OfflineSec,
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
END');
END
GO

/* ---------------------------------------------------------------------
   4. dbo.vw_MachineOverview – bổ sung cột tính OEE trọng số
   --------------------------------------------------------------------- */
CREATE OR ALTER VIEW dbo.vw_MachineOverview AS
SELECT m.MachineId, m.Code AS MachineCode, m.Name, m.Brand, m.Model, m.Area, m.SortOrder,
       ISNULL(l.Status, 0) AS Status,
       ISNULL(sn.Name, N'Chưa có dữ liệu') AS StatusName,
       l.StatusSince,
       DATEDIFF(minute, l.StatusSince, SYSDATETIME()) AS StatusMinutes,
       l.ShotCount, l.LastShotTime, l.LastCycleSec, l.AlarmText, l.LastError, l.LastUpdate,
       md.Code AS MoldCode, md.ProductName, md.StdCycleSec, md.Cavity,
       o.ShiftDate, o.ShiftId, o.Shots AS ShiftShots, o.TotalParts AS ShiftParts,
       o.Availability, o.Performance, o.Quality, o.OEE,
       md.Model AS MoldModel, md.Item AS MoldItem, md.MoldNo, cm.StartTime AS MoldStart,
       its.ItemStart,
       CASE WHEN its.ItemStart IS NULL THEN NULL ELSE ISNULL(ish.Shots, 0) END AS ItemShots,
       o.PlannedSec, o.PlannedStopSec, o.RunSec, o.StdRunSec, o.RejectParts
FROM dbo.Machine m
LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId
LEFT JOIN dbo.StatusName sn ON sn.Status = l.Status
OUTER APPLY (SELECT TOP (1) mc.MoldId, mc.StartTime FROM dbo.MoldChange mc
             WHERE mc.MachineId = m.MachineId AND mc.StartTime <= SYSDATETIME()
             ORDER BY mc.StartTime DESC, mc.Id DESC) cm
LEFT JOIN dbo.Mold md ON md.MoldId = cm.MoldId
OUTER APPLY (SELECT MAX(mc.StartTime) AS DiffStart FROM dbo.MoldChange mc LEFT JOIN dbo.Mold x ON x.MoldId = mc.MoldId
             WHERE md.MoldId IS NOT NULL AND mc.MachineId = m.MachineId AND mc.StartTime <= SYSDATETIME()
               AND (mc.MoldId IS NULL OR x.ItemKey <> md.ItemKey)) pd
OUTER APPLY (SELECT MIN(mc.StartTime) AS ItemStart FROM dbo.MoldChange mc
             WHERE md.MoldId IS NOT NULL AND mc.MachineId = m.MachineId AND mc.StartTime <= SYSDATETIME()
               AND mc.StartTime > ISNULL(pd.DiffStart, '19000101')) its
OUTER APPLY (SELECT SUM(CAST(s.ShotDelta AS bigint)) AS Shots FROM dbo.Shot s
             WHERE s.MachineId = m.MachineId AND s.Ts >= its.ItemStart) ish
OUTER APPLY (SELECT TOP (1) x.* FROM dbo.OeeShift x
             WHERE x.MachineId = m.MachineId AND x.ShiftStart <= SYSDATETIME()
             ORDER BY x.ShiftStart DESC) o
WHERE m.Enabled = 1;
GO

/* ---------------------------------------------------------------------
   5. dbo.vw_Downtime – gồm cả Mất kết nối / Tắt máy đã gán lý do
   --------------------------------------------------------------------- */
CREATE OR ALTER VIEW dbo.vw_Downtime AS
SELECT i.MachineId, i.MachineCode, i.StartTime, i.EndTime,
       DATEDIFF(second, i.StartTime, i.EndTime) AS DurationSec,
       i.Status, i.StatusName,
       ISNULL(i.ReasonName, N'Chưa nhập lý do') AS ReasonName, i.IsPlanned, i.AlarmText
FROM dbo.vw_StatusInterval i
WHERE i.Status IN (2, 3) OR (i.Status = 0 AND i.ReasonCode IS NOT NULL);
GO

/* ---------------------------------------------------------------------
   6. Quyền cho mes_app + tính lại OEE 7 ngày gần nhất (lựa chọn 3-A)
   --------------------------------------------------------------------- */
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT EXECUTE ON OBJECT::dbo.usp_InheritStopReason TO mes_app;
GO

DECLARE @today date = CAST(SYSDATETIME() AS date),
        @from7 date = DATEADD(day, -6, CAST(SYSDATETIME() AS date));
EXEC dbo.usp_CalcOee @FromDate = @from7, @ToDate = @today;
IF OBJECT_ID(N'dbo.usp_CalcShotHour', N'P') IS NOT NULL
BEGIN
    DECLARE @hFrom datetime2(0) = CAST(@from7 AS datetime2(0));
    EXEC dbo.usp_CalcShotHour @From = @hFrom;
END
GO

PRINT N'52_SuaOeeVaLyDoDung: xong';
GO

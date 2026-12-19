/* =====================================================================
   InjectionMES – 123_GianNoiLyDo.sql   (19/12/2026)
   Thêm giãn cách tối thiểu inheritMinGapSec giây (WebSetting System,
   mặc định 30, 0 = tắt) giữa 2 lần chạy dbo.usp_InheritStopReason qua
   bảng mốc dbo.ProcRunMark; thân thủ tục còn lại giữ nguyên bản 122.
   Quay lại: chạy lại 122_NoiLyDoNhanh.sql.
   Script idempotent.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.ProcRunMark', N'U') IS NULL
    CREATE TABLE dbo.ProcRunMark (
        Name    nvarchar(50) NOT NULL CONSTRAINT PK_ProcRunMark PRIMARY KEY,
        LastRun datetime2(3) NULL
    );
GO
IF NOT EXISTS (SELECT 1 FROM dbo.ProcRunMark WHERE Name = N'InheritStopReason')
    INSERT dbo.ProcRunMark (Name, LastRun) VALUES (N'InheritStopReason', NULL);
GO

CREATE OR ALTER PROCEDURE dbo.usp_InheritStopReason
    @RunSec         int  = NULL,
    @IncludeOffline bit  = NULL,
    @MaxSpanDays    int  = NULL,
    @ReturnSpan     bit  = 0,
    @StopAtShiftEnd bit  = NULL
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

    IF @StopAtShiftEnd IS NULL
    BEGIN
        DECLARE @stopShStr nvarchar(20) = NULL;
        IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
            SELECT TOP (1) @stopShStr = JSON_VALUE(Value, '$.dtStopInheritOnShiftEnd')
            FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1;
        SET @StopAtShiftEnd = CASE WHEN LOWER(ISNULL(@stopShStr, N'true')) IN (N'false', N'0') THEN 0 ELSE 1 END;
    END

    -- 123: giãn cách tối thiểu giữa 2 lần chạy (inheritMinGapSec, 0 = tắt)
    DECLARE @gapSec int = NULL;
    IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
        SELECT TOP (1) @gapSec = TRY_CAST(JSON_VALUE(Value, '$.inheritMinGapSec') AS int)
        FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1;
    IF @gapSec IS NULL OR @gapSec < 0 OR @gapSec > 600 SET @gapSec = 30;
    IF @gapSec > 0 AND OBJECT_ID(N'dbo.ProcRunMark', N'U') IS NOT NULL
    BEGIN
        UPDATE dbo.ProcRunMark SET LastRun = @now
        WHERE Name = N'InheritStopReason'
          AND (LastRun IS NULL OR LastRun <= DATEADD(second, -@gapSec, @now));
        IF @@ROWCOUNT = 0 AND EXISTS (SELECT 1 FROM dbo.ProcRunMark WHERE Name = N'InheritStopReason')
        BEGIN
            IF @ReturnSpan = 1
                SELECT CAST(NULL AS datetime2(3)) AS MinStart, CAST(NULL AS datetime2(3)) AS MaxEnd, 0 AS UpdatedRows;
            RETURN;
        END
    END

    DECLARE @hasPlanSchema bit = CASE
        WHEN OBJECT_ID(N'dbo.fn_ShiftOfTime') IS NOT NULL
         AND OBJECT_ID(N'dbo.fn_MachineHasShiftPlan') IS NOT NULL
         AND OBJECT_ID(N'dbo.PlanShift', N'U') IS NOT NULL
         AND OBJECT_ID(N'dbo.PlanItemMold', N'U') IS NOT NULL
        THEN 1 ELSE 0 END;

    IF @hasPlanSchema = 0 SET @StopAtShiftEnd = 0;

    DECLARE @upd TABLE (Id bigint NOT NULL, MachineId int NOT NULL, StartTime datetime2(3) NOT NULL);

    /* Bước 1: Tách đoạn dừng đang kéo dài qua mốc đầu ca hiện tại nếu máy vẫn có KHSX ở ca mới */
    IF @StopAtShiftEnd = 1
    BEGIN
        DECLARE @curShiftDate date = NULL, @curShiftId int = NULL, @curShiftStart datetime2(3) = NULL;
        SELECT TOP (1)
            @curShiftDate  = DATEADD(day, o.OffDays, CAST(@now AS date)),
            @curShiftId    = s.ShiftId,
            @curShiftStart = x.ShiftStart
        FROM (VALUES (0), (-1)) AS o(OffDays)
        CROSS JOIN dbo.Shift s
        CROSS APPLY (
            SELECT DATEADD(second, DATEDIFF(second, CAST('00:00:00' AS time(0)), s.StartTime),
                           CAST(DATEADD(day, o.OffDays, CAST(@now AS date)) AS datetime2(3))) AS ShiftStart
        ) x
        WHERE s.Active = 1 AND x.ShiftStart <= @now
        ORDER BY x.ShiftStart DESC;

        IF @curShiftStart IS NOT NULL AND @curShiftStart < @now
        BEGIN
            INSERT dbo.StatusEvent (MachineId, StartTime, Status, AlarmText)
            OUTPUT inserted.Id, inserted.MachineId, inserted.StartTime INTO @upd (Id, MachineId, StartTime)
            SELECT m.MachineId, @curShiftStart, le.Status, le.AlarmText
            FROM dbo.Machine m
            CROSS APPLY (
                SELECT TOP (1) se.StartTime, se.Status, se.AlarmText, se.ReasonCode
                FROM dbo.StatusEvent se
                WHERE se.MachineId = m.MachineId AND se.StartTime <= @curShiftStart
                ORDER BY se.StartTime DESC, se.Id DESC
            ) le
            CROSS APPLY dbo.fn_MachineHasShiftPlan(m.MachineId, @curShiftDate, @curShiftId, @now) hp
            WHERE le.StartTime < @curShiftStart
              AND le.ReasonCode IS NOT NULL
              AND (le.Status IN (2, 3) OR (@IncludeOffline = 1 AND le.Status = 0))
              AND hp.HasPlan = 1
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.StatusEvent ex
                  WHERE ex.MachineId = m.MachineId AND ex.StartTime = @curShiftStart
              );
        END
    END

    /* Bước 2: Nối lý do cho các đoạn dừng chưa có lý do trong cùng lần dừng (ngắt khi hết ca & có KHSX) */
    DECLARE @cutMax datetime2(3) = DATEADD(day, -@MaxSpanDays, @now);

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

    IF EXISTS (SELECT 1 FROM #cand)
    BEGIN
        IF OBJECT_ID('tempdb..#ev') IS NOT NULL DROP TABLE #ev;
        IF OBJECT_ID('tempdb..#sw') IS NOT NULL DROP TABLE #sw;
        DECLARE @swFrom date, @swTo date = CAST(@now AS date);
        SELECT @swFrom = DATEADD(day, -1, CAST(MIN(x.FromTs) AS date))
        FROM (SELECT ISNULL((SELECT MAX(p.StartTime) FROM dbo.StatusEvent p
                             WHERE p.MachineId = c.MachineId AND p.StartTime <= @cutMax), @cutMax) AS FromTs
              FROM #cand c) x;
        IF @swFrom IS NULL OR @swFrom > @swTo SET @swFrom = DATEADD(day, -1, @swTo);
        -- fn_ShiftOfTime xét ngày của sự kiện và ngày trước; ca của ngày sớm hơn luôn bắt đầu trước nên lấy MAX(ShiftStart) ≤ thời điểm trên cả lịch là tương đương
        WITH d AS (
            SELECT @swFrom AS D
            UNION ALL SELECT DATEADD(day, 1, D) FROM d WHERE D < @swTo
        )
        SELECT d.D AS ShiftDate, s.ShiftId,
               DATEADD(second, DATEDIFF(second, CAST('00:00:00' AS time(0)), s.StartTime), CAST(d.D AS datetime2(0))) AS ShiftStart
        INTO #sw
        FROM d CROSS JOIN dbo.Shift s
        WHERE s.Active = 1
        OPTION (MAXRECURSION 0);
        CREATE CLUSTERED INDEX CX_sw ON #sw (ShiftStart);
        WITH anchor AS (
            SELECT c.MachineId,
                   ISNULL((SELECT MAX(p.StartTime) FROM dbo.StatusEvent p
                           WHERE p.MachineId = c.MachineId AND p.StartTime <= @cutMax), @cutMax) AS FromTs
            FROM #cand c
        )
        SELECT se.Id, se.MachineId, se.StartTime, se.Status, se.ReasonCode, se.Note, se.UpdatedBy,
               se.ReasonL2Json, se.WorkflowStatus,
               CASE WHEN se.StartTime <= @cutMax AND se.StartTime = a.FromTs THEN 1 ELSE 0 END AS IsAnchor,
               ISNULL(LEAD(se.StartTime) OVER (PARTITION BY se.MachineId ORDER BY se.StartTime, se.Id), @now) AS EndTime,
               sh.ShiftDate, sh.ShiftId,
               LAG(sh.ShiftDate) OVER (PARTITION BY se.MachineId ORDER BY se.StartTime, se.Id) AS PrevShiftDate,
               LAG(sh.ShiftId)   OVER (PARTITION BY se.MachineId ORDER BY se.StartTime, se.Id) AS PrevShiftId,
               CAST(0 AS int) AS HasPlan
        INTO #ev
        FROM dbo.StatusEvent se
        JOIN anchor a ON a.MachineId = se.MachineId AND se.StartTime >= a.FromTs
        OUTER APPLY (SELECT TOP (1) w.ShiftDate, w.ShiftId FROM #sw w
                     WHERE w.ShiftStart <= se.StartTime
                     ORDER BY w.ShiftStart DESC) sh;

        CREATE CLUSTERED INDEX CX_ev ON #ev (MachineId, StartTime, Id);

        -- Chỉ dòng sang ca mới cần biết máy có KHSX (HasPlan chỉ dùng ở điều kiện ngắt nhóm khi chuyển ca)
        IF @StopAtShiftEnd = 1
            UPDATE v SET HasPlan = hp.HasPlan
            FROM #ev v
            CROSS APPLY dbo.fn_MachineHasShiftPlan(v.MachineId, v.ShiftDate, v.ShiftId, v.StartTime) hp
            WHERE v.ShiftId IS NOT NULL AND v.PrevShiftId IS NOT NULL
              AND (v.ShiftDate <> v.PrevShiftDate OR v.ShiftId <> v.PrevShiftId);

        WITH s AS (
            SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec FROM #ev
        ),
        g AS (
            SELECT *,
                   SUM(CASE
                       WHEN (Status = 1 AND Sec >= @RunSec)
                         OR (@StopAtShiftEnd = 1
                             AND PrevShiftId IS NOT NULL
                             AND (ShiftDate <> PrevShiftDate OR ShiftId <> PrevShiftId)
                             AND HasPlan = 1)
                       THEN 1 ELSE 0
                   END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp,
                   SUM(CASE WHEN Status = 1 THEN Sec ELSE 0 END)
                       OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS RunCum
            FROM s
        ),
        k AS (
            SELECT Id, MachineId, Grp, StartTime, ReasonCode, Note, ReasonL2Json, WorkflowStatus, UpdatedBy, RunCum,
                   CASE WHEN ReasonCode IS NOT NULL AND (ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối)' OR IsAnchor = 1) THEN 1 ELSE 0 END AS IsManual,
                   SUM(CASE WHEN ReasonCode IS NOT NULL AND (ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối)' OR IsAnchor = 1) THEN 1 ELSE 0 END)
                       OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS C
            FROM g
            WHERE Status IN (2, 3) OR (@IncludeOffline = 1 AND Status = 0)
        ),
        p AS (
            SELECT Id, ReasonCode AS Own, C, RunCum,
                   MAX(CASE WHEN IsManual = 1 THEN ReasonCode END) OVER (PARTITION BY MachineId, Grp, C) AS ReasonCode,
                   MAX(CASE WHEN IsManual = 1 THEN NULLIF(LTRIM(RTRIM(Note)), N'') END) OVER (PARTITION BY MachineId, Grp, C) AS Note,
                   MAX(CASE WHEN IsManual = 1 THEN NULLIF(NULLIF(LTRIM(RTRIM(ReasonL2Json)), N''), N'[]') END) OVER (PARTITION BY MachineId, Grp, C) AS ReasonL2Json,
                   MAX(CASE WHEN IsManual = 1 THEN WorkflowStatus END) OVER (PARTITION BY MachineId, Grp, C) AS WorkflowStatus,
                   MAX(CASE WHEN IsManual = 1 THEN UpdatedBy END) OVER (PARTITION BY MachineId, Grp, C) AS UpdatedBy,
                   MAX(CASE WHEN IsManual = 1 THEN RunCum END) OVER (PARTITION BY MachineId, Grp, C) AS RunAtReason
            FROM k
        )
        UPDATE se
        SET ReasonCode     = p.ReasonCode,
            Note           = COALESCE(NULLIF(LTRIM(RTRIM(se.Note)), N''), p.Note),
            ReasonL2Json   = COALESCE(NULLIF(NULLIF(LTRIM(RTRIM(se.ReasonL2Json)), N''), N'[]'), p.ReasonL2Json),
            WorkflowStatus = ISNULL(se.WorkflowStatus, p.WorkflowStatus),
            UpdatedBy      = CASE
                WHEN p.UpdatedBy LIKE N'% (tự nối)' THEN p.UpdatedBy
                ELSE LEFT(ISNULL(p.UpdatedBy, N''), 41) + N' (tự nối)'
            END
        OUTPUT inserted.Id, inserted.MachineId, inserted.StartTime INTO @upd (Id, MachineId, StartTime)
        FROM dbo.StatusEvent se
        JOIN p ON p.Id = se.Id
        WHERE se.ReasonCode IS NULL AND p.Own IS NULL AND p.C > 0
          AND (p.RunCum - ISNULL(p.RunAtReason, p.RunCum)) < @RunSec;

        DROP TABLE #ev;
        DROP TABLE #sw;
    END

    IF @ReturnSpan = 1
    BEGIN
        IF EXISTS (SELECT 1 FROM @upd)
            SELECT MIN(u.StartTime) AS MinStart,
                   MAX(ISNULL(nx.StartTime, @now)) AS MaxEnd,
                   COUNT(*) AS UpdatedRows
            FROM @upd u
            OUTER APPLY (SELECT MIN(n.StartTime) AS StartTime FROM dbo.StatusEvent n
                         WHERE n.MachineId = u.MachineId AND n.StartTime >= u.StartTime
                           AND (n.StartTime > u.StartTime OR n.Id > u.Id)) nx;
        ELSE
            SELECT CAST(NULL AS datetime2(3)) AS MinStart, CAST(NULL AS datetime2(3)) AS MaxEnd, 0 AS UpdatedRows;
    END
END
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT EXECUTE ON OBJECT::dbo.usp_InheritStopReason TO mes_app;
    GRANT SELECT ON OBJECT::dbo.ProcRunMark TO mes_app;
END
GO
PRINT N'123_GianNoiLyDo: xong';
GO

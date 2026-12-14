/* =====================================================================
   InjectionMES – 101_DungNoiLyDoHetCa.sql   (12/12/2026)
   1. dbo.fn_MachineHasShiftPlan: kiểm tra máy có KHSX (PlanShift.PlanQty > 0
      qua khuôn đang lắp trên máy) trong ca (@ShiftDate, @ShiftId) hay không.
   2. dbo.usp_InheritStopReason:
      - Khi dtStopInheritOnShiftEnd bật (mặc định true):
        + Tự tách bản ghi StatusEvent ở đúng đầu ca hiện tại (@curShiftStart)
          với ReasonCode = NULL cho máy đang dừng đã có lý do từ ca trước
          nếu máy vẫn có KHSX ở ca mới (máy không có KHSX giữ nguyên nối tiếp).
        + Ngắt nhóm (Grp) khi chuyển ca và ca mới có KHSX → không tự nối lý do
          từ ca trước sang ca mới; ca mới phải nhập lý do riêng.
      - Bổ sung chép ReasonL2Json và WorkflowStatus khi nối trong cùng lần dừng,
        và xử lý Note chuỗi rỗng bằng NULLIF.
   3. dbo.vw_DowntimePending24h:
      - Đồng bộ luật ngắt nhóm theo ca khi máy có KHSX.
      - Đồng bộ điều kiện chạy cộng dồn (RunCum - LastReasonRunCum < RunSec)
        với usp_InheritStopReason để không ẩn đoạn dừng mồ côi.
   Script idempotent.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ---------- 1. Kiểm tra máy có KHSX trong ca ---------- */
CREATE OR ALTER FUNCTION dbo.fn_MachineHasShiftPlan(
    @MachineId int,
    @ShiftDate date,
    @ShiftId   int,
    @AtTime    datetime2(3)
)
RETURNS TABLE
AS
RETURN
(
    SELECT CASE WHEN EXISTS (
        SELECT 1
        FROM (
            SELECT TOP (1) mc.MoldId
            FROM dbo.MoldChange mc
            WHERE mc.MachineId = @MachineId
              AND mc.StartTime <= @AtTime
            ORDER BY mc.StartTime DESC, mc.Id DESC
        ) cur
        JOIN dbo.PlanItemMold pim ON pim.MoldId = cur.MoldId
        JOIN dbo.PlanShift ps ON ps.ItemCode = pim.ItemCode
        WHERE cur.MoldId IS NOT NULL
          AND ps.ShiftDate = @ShiftDate
          AND ps.ShiftId   = @ShiftId
          AND ps.PlanQty   > 0
    ) THEN 1 ELSE 0 END AS HasPlan
);
GO

/* ---------- 2. Tự nối lý do dừng (dừng nối khi hết ca nếu ca mới có KHSX) ---------- */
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
        WITH anchor AS (
            SELECT c.MachineId,
                   ISNULL((SELECT MAX(p.StartTime) FROM dbo.StatusEvent p
                           WHERE p.MachineId = c.MachineId AND p.StartTime <= @cutMax), @cutMax) AS FromTs
            FROM #cand c
        ),
        e AS (
            SELECT se.Id, se.MachineId, se.StartTime, se.Status, se.ReasonCode, se.Note, se.UpdatedBy,
                   se.ReasonL2Json, se.WorkflowStatus,
                   CASE WHEN se.StartTime <= @cutMax AND se.StartTime = a.FromTs THEN 1 ELSE 0 END AS IsAnchor,
                   ISNULL(LEAD(se.StartTime) OVER (PARTITION BY se.MachineId ORDER BY se.StartTime, se.Id), @now) AS EndTime,
                   sh.ShiftDate,
                   sh.ShiftId,
                   CASE WHEN @StopAtShiftEnd = 1 THEN ISNULL(hp.HasPlan, 0) ELSE 0 END AS HasPlan
            FROM dbo.StatusEvent se
            JOIN anchor a ON a.MachineId = se.MachineId AND se.StartTime >= a.FromTs
            OUTER APPLY dbo.fn_ShiftOfTime(se.StartTime) sh
            OUTER APPLY (
                SELECT hp0.HasPlan
                FROM dbo.fn_MachineHasShiftPlan(se.MachineId, sh.ShiftDate, sh.ShiftId, se.StartTime) hp0
                WHERE @StopAtShiftEnd = 1 AND sh.ShiftId IS NOT NULL
            ) hp
        ),
        s AS (
            SELECT *,
                   DATEDIFF(second, StartTime, EndTime) AS Sec,
                   LAG(ShiftDate) OVER (PARTITION BY MachineId ORDER BY StartTime, Id) AS PrevShiftDate,
                   LAG(ShiftId)   OVER (PARTITION BY MachineId ORDER BY StartTime, Id) AS PrevShiftId
            FROM e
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
    END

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

/* ---------- 3. Đồng bộ view dbo.vw_DowntimePending24h ---------- */
CREATE OR ALTER VIEW dbo.vw_DowntimePending24h AS
WITH cfg AS (
    SELECT
        ISNULL(TRY_CAST(JSON_VALUE((SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'Downtime'), '$.minMinutes') AS int), 5) AS MinMin,
        ISNULL(TRY_CAST(JSON_VALUE((SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'Downtime'), '$.runSec') AS int), 120) AS RunSec,
        CASE WHEN LOWER(ISNULL(JSON_VALUE((SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'System'), '$.dtIncludeOffline'), N'true')) IN (N'1', N'true', N'yes') THEN 1 ELSE 0 END AS IncOff,
        CASE WHEN LOWER(ISNULL(JSON_VALUE((SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'System'), '$.dtStopInheritOnShiftEnd'), N'true')) IN (N'false', N'0') THEN 0 ELSE 1 END AS StopShift
),
e AS (
    SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.ReasonCode,
           ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime,
           CASE WHEN LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id) IS NULL THEN 1 ELSE 0 END AS IsOpen,
           sh.ShiftDate, sh.ShiftId,
           CASE WHEN cfg.StopShift = 1 THEN ISNULL(hp.HasPlan, 0) ELSE 0 END AS HasPlan,
           cfg.MinMin, cfg.RunSec, cfg.IncOff, cfg.StopShift
    FROM dbo.StatusEvent e
    CROSS JOIN cfg
    OUTER APPLY dbo.fn_ShiftOfTime(e.StartTime) sh
    OUTER APPLY (
        SELECT hp0.HasPlan
        FROM dbo.fn_MachineHasShiftPlan(e.MachineId, sh.ShiftDate, sh.ShiftId, e.StartTime) hp0
        WHERE cfg.StopShift = 1 AND sh.ShiftId IS NOT NULL
    ) hp
    WHERE e.StartTime >= DATEADD(hour, -36, SYSDATETIME())
),
s AS (
    SELECT *,
           DATEDIFF(second, StartTime, EndTime) AS Sec,
           LAG(ShiftDate) OVER (PARTITION BY MachineId ORDER BY StartTime, Id) AS PrevShiftDate,
           LAG(ShiftId)   OVER (PARTITION BY MachineId ORDER BY StartTime, Id) AS PrevShiftId
    FROM e
),
g AS (
    SELECT *,
           SUM(CASE
               WHEN (Status = 1 AND Sec >= RunSec)
                 OR (StopShift = 1 AND PrevShiftId IS NOT NULL AND (ShiftDate <> PrevShiftDate OR ShiftId <> PrevShiftId) AND HasPlan = 1)
               THEN 1 ELSE 0
           END) OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp,
           SUM(CASE WHEN Status = 1 THEN Sec ELSE 0 END)
               OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS RunCum
    FROM s
),
k AS (
    SELECT *,
           MAX(CASE WHEN ReasonCode IS NOT NULL THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId, Grp) AS GrpHasReason,
           MAX(CASE WHEN ReasonCode IS NOT NULL THEN RunCum END) OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PrevReasonRunCum
    FROM g
    WHERE Status IN (2, 3) OR (IncOff = 1 AND Status = 0)
),
a AS (
    SELECT MachineId, Grp,
           MIN(StartTime) AS StartTime,
           MAX(EndTime)   AS EndTime,
           SUM(Sec)       AS StopSec,
           SUM(CASE
               WHEN ReasonCode IS NULL
                AND NOT (IsOpen = 1 AND GrpHasReason = 1 AND (PrevReasonRunCum IS NULL OR (RunCum - PrevReasonRunCum) < RunSec))
                AND NOT (PrevReasonRunCum IS NOT NULL AND (RunCum - PrevReasonRunCum) < RunSec)
               THEN 1 ELSE 0
           END) AS NoReason,
           MAX(MinMin) AS MinMin
    FROM k
    GROUP BY MachineId, Grp
)
SELECT a.MachineId, a.StartTime, a.EndTime, a.StopSec, a.NoReason
FROM a
WHERE a.EndTime >= DATEADD(hour, -24, SYSDATETIME())
  AND a.StopSec >= (CASE WHEN a.MinMin < 1 THEN 1 ELSE a.MinMin END) * 60
  AND a.NoReason > 0;
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT ON OBJECT::dbo.fn_MachineHasShiftPlan TO mes_app;
    GRANT EXECUTE ON OBJECT::dbo.usp_InheritStopReason TO mes_app;
    GRANT SELECT ON dbo.vw_DowntimePending24h TO mes_app;
END
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON OBJECT::dbo.fn_MachineHasShiftPlan TO mes_grafana;
    GRANT SELECT ON dbo.vw_DowntimePending24h TO mes_grafana;
END
GO
PRINT N'101_DungNoiLyDoHetCa: xong';
GO

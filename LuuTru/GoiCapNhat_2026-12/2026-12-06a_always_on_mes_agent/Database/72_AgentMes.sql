/* =====================================================================
   InjectionMES – 72_AgentMes.sql   (06/12/2026)
   Hạ tầng SQL cho Always-on MES Agent (tách biệt an toàn khỏi dữ liệu SX):
     1. Mở rộng dbo.StatusEvent & dbo.DowntimeReasonLog: thêm 2 cột NULLable
        (metadata-only, không khóa bảng lớn):
        - ReasonL2Json   nvarchar(500) NULL : mảng lý do chi tiết cấp 2
        - WorkflowStatus varchar(30)   NULL : 5 trạng thái xử lý sự cố
     2. Tạo 3 bảng riêng của Agent:
        - dbo.AgentEventInbox : hàng đợi sự kiện thống nhất (lease + retry)
        - dbo.AgentTimer      : hẹn giờ 1 lần (one-shot follow-up)
        - dbo.AgentOutbox     : bản nháp giao ca, cảnh báo, tóm tắt Task
     3. Tạo 6 View Read-Only (vw_Agent*) làm biên đọc duy nhất cho mes_agent_ro.
     4. Tạo dbo.usp_AgentCleanup dọn dữ liệu Agent quá hạn (mặc định 90 ngày).
     5. Cấp quyền GRANT cho mes_app, mes_grafana và mes_agent_ro (nếu tồn tại).
   Script idempotent (chạy lại nhiều lần an toàn). UTF-8 có BOM.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ---------------------------------------------------------------------
   1. Mở rộng dbo.StatusEvent & dbo.DowntimeReasonLog (metadata-only)
   --------------------------------------------------------------------- */
IF COL_LENGTH(N'dbo.StatusEvent', N'ReasonL2Json') IS NULL
    ALTER TABLE dbo.StatusEvent ADD ReasonL2Json nvarchar(500) NULL;
GO
IF COL_LENGTH(N'dbo.StatusEvent', N'WorkflowStatus') IS NULL
    ALTER TABLE dbo.StatusEvent ADD WorkflowStatus varchar(30) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_StatusEvent_WorkflowStatus')
    ALTER TABLE dbo.StatusEvent WITH NOCHECK
        ADD CONSTRAINT CK_StatusEvent_WorkflowStatus
        CHECK (WorkflowStatus IS NULL OR WorkflowStatus IN ('REPORTED_TECH','WAITING_REPAIR','WAITING_QC','WAITING_PARTS','RESOLVED'));
GO

IF COL_LENGTH(N'dbo.DowntimeReasonLog', N'ReasonL2Json') IS NULL
    ALTER TABLE dbo.DowntimeReasonLog ADD ReasonL2Json nvarchar(500) NULL;
GO
IF COL_LENGTH(N'dbo.DowntimeReasonLog', N'WorkflowStatus') IS NULL
    ALTER TABLE dbo.DowntimeReasonLog ADD WorkflowStatus varchar(30) NULL;
GO

/* ---------------------------------------------------------------------
   2. Các bảng riêng của Always-on MES Agent
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.AgentEventInbox', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AgentEventInbox (
        EventId      bigint        IDENTITY(1,1) NOT NULL CONSTRAINT PK_AgentEventInbox PRIMARY KEY,
        Source       varchar(20)   NOT NULL,  -- 'WEB_MES','WATCHER','TIMER','USER_FEEDBACK'
        EventType    varchar(30)   NOT NULL,  -- 'DOWNTIME_SUBMIT','MICRO_STOP_CLUSTER','SHIFT_NOTE','IO_OFFLINE','SHIFT_HANDOVER','FOLLOWUP_CHECK','AGENT_FEEDBACK'
        MachineCode  varchar(20)   NULL,
        RefTaskId    varchar(50)   NULL,
        DedupKey     varchar(120)  NULL,
        ActorName    nvarchar(50)  NULL,
        ActorRole    varchar(20)   NULL,      -- 'SHIFT_LEAD','ENGINEER','ADMIN','OPERATOR','SYSTEM'
        PayloadJson  nvarchar(max) NOT NULL,
        Status       varchar(15)   NOT NULL CONSTRAINT DF_AgentEventInbox_Status DEFAULT ('PENDING'),
        LockedBy     varchar(60)   NULL,
        LockedUntil  datetime2(0)  NULL,
        RetryCount   tinyint       NOT NULL CONSTRAINT DF_AgentEventInbox_Retry DEFAULT (0),
        ErrorText    nvarchar(400) NULL,
        CreatedAt    datetime2(0)  NOT NULL CONSTRAINT DF_AgentEventInbox_Created DEFAULT (SYSDATETIME()),
        ProcessedAt  datetime2(0)  NULL,
        CONSTRAINT CK_AgentEventInbox_Status CHECK (Status IN ('PENDING','PROCESSING','DONE','SKIPPED','ERROR'))
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AgentEventInbox') AND name = N'IX_AgentEventInbox_Pending')
    CREATE INDEX IX_AgentEventInbox_Pending
        ON dbo.AgentEventInbox (Status, CreatedAt)
        INCLUDE (MachineCode, EventType, DedupKey, LockedUntil);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AgentEventInbox') AND name = N'IX_AgentEventInbox_Dedup')
    CREATE INDEX IX_AgentEventInbox_Dedup
        ON dbo.AgentEventInbox (DedupKey, CreatedAt DESC)
        WHERE DedupKey IS NOT NULL;
GO

IF OBJECT_ID(N'dbo.AgentTimer', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AgentTimer (
        TimerId      bigint        IDENTITY(1,1) NOT NULL CONSTRAINT PK_AgentTimer PRIMARY KEY,
        TimerKind    varchar(20)   NOT NULL CONSTRAINT DF_AgentTimer_Kind DEFAULT ('ONESHOT'),
        EventType    varchar(30)   NOT NULL CONSTRAINT DF_AgentTimer_Type DEFAULT ('FOLLOWUP_CHECK'),
        MachineCode  varchar(20)   NULL,
        RefTaskId    varchar(50)   NULL,
        DedupKey     varchar(120)  NULL,
        PayloadJson  nvarchar(max) NOT NULL,
        FireAt       datetime2(0)  NOT NULL,
        Status       varchar(15)   NOT NULL CONSTRAINT DF_AgentTimer_Status DEFAULT ('SCHEDULED'),
        CreatedAt    datetime2(0)  NOT NULL CONSTRAINT DF_AgentTimer_Created DEFAULT (SYSDATETIME()),
        FiredAt      datetime2(0)  NULL,
        CONSTRAINT CK_AgentTimer_Status CHECK (Status IN ('SCHEDULED','FIRED','CANCELLED'))
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AgentTimer') AND name = N'IX_AgentTimer_Due')
    CREATE INDEX IX_AgentTimer_Due ON dbo.AgentTimer (Status, FireAt) INCLUDE (MachineCode, RefTaskId, DedupKey);
GO

IF OBJECT_ID(N'dbo.AgentOutbox', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AgentOutbox (
        OutboxId     bigint        IDENTITY(1,1) NOT NULL CONSTRAINT PK_AgentOutbox PRIMARY KEY,
        Kind         varchar(20)   NOT NULL, -- 'SHIFT_HANDOVER','ALERT','TASK_SNAPSHOT'
        Severity     varchar(10)   NOT NULL CONSTRAINT DF_AgentOutbox_Sev DEFAULT ('INFO'),
        MachineCode  varchar(20)   NULL,
        RefTaskId    varchar(50)   NULL,
        DedupKey     varchar(120)  NULL,
        ShiftDate    date          NULL,
        ShiftId      int           NULL,
        Title        nvarchar(160) NOT NULL,
        BodyMd       nvarchar(max) NOT NULL,
        KakaoText    nvarchar(max) NULL,
        Status       varchar(15)   NOT NULL CONSTRAINT DF_AgentOutbox_Status DEFAULT ('NEW'),
        CreatedAt    datetime2(0)  NOT NULL CONSTRAINT DF_AgentOutbox_Created DEFAULT (SYSDATETIME()),
        UpdatedAt    datetime2(0)  NOT NULL CONSTRAINT DF_AgentOutbox_Updated DEFAULT (SYSDATETIME()),
        AckBy        nvarchar(50)  NULL,
        AckAt        datetime2(0)  NULL,
        CONSTRAINT CK_AgentOutbox_Kind   CHECK (Kind IN ('SHIFT_HANDOVER','ALERT','TASK_SNAPSHOT')),
        CONSTRAINT CK_AgentOutbox_Sev    CHECK (Severity IN ('INFO','WARN','HIGH')),
        CONSTRAINT CK_AgentOutbox_Status CHECK (Status IN ('NEW','ACK','COPIED','DISMISSED','RESOLVED'))
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AgentOutbox') AND name = N'IX_AgentOutbox_List')
    CREATE INDEX IX_AgentOutbox_List
        ON dbo.AgentOutbox (Kind, Status, CreatedAt DESC)
        INCLUDE (Severity, MachineCode, RefTaskId, Title);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AgentOutbox') AND name = N'IX_AgentOutbox_Dedup')
    CREATE INDEX IX_AgentOutbox_Dedup
        ON dbo.AgentOutbox (DedupKey, CreatedAt DESC)
        WHERE DedupKey IS NOT NULL;
GO

/* ---------------------------------------------------------------------
   3. 6 View Read-Only chuyên biệt cho Agent (biên đọc an toàn)
   --------------------------------------------------------------------- */

/* 3.1. Trạng thái hiện tại toàn bộ máy đang bật + khuôn đang lắp */
CREATE OR ALTER VIEW dbo.vw_AgentMachineNow AS
SELECT
    m.MachineId,
    m.Code,
    m.Name,
    m.Area,
    m.IpAddress,
    m.TemplateCode,
    m.SortOrder,
    ISNULL(l.Status, 0) AS Status,
    ISNULL(sn.Name, N'Mất kết nối') AS StatusName,
    l.StatusSince,
    CASE WHEN ISNULL(l.Status, 0) IN (0, 2, 3) AND l.StatusSince IS NOT NULL
         THEN DATEDIFF(minute, l.StatusSince, SYSDATETIME()) ELSE 0 END AS StopMin,
    l.ShotCount,
    l.LastShotTime,
    l.LastCycleSec,
    l.AlarmText,
    l.LastError,
    l.LastUpdate,
    mc.MoldId,
    md.Code AS MoldCode,
    CASE WHEN md.MoldId IS NULL THEN NULL
         WHEN md.Model IS NULL AND md.Item IS NULL THEN md.Code
         ELSE ISNULL(md.Model, N'') + N' / ' + ISNULL(md.Item, N'') + ISNULL(N' #' + md.MoldNo, N'')
    END AS MoldDisplay,
    md.Cavity,
    md.StdCycleSec
FROM dbo.Machine m
LEFT JOIN dbo.MachineLive l  ON l.MachineId = m.MachineId
LEFT JOIN dbo.StatusName sn  ON sn.Status = ISNULL(l.Status, 0)
OUTER APPLY (
    SELECT TOP (1) c.MoldId, c.StartTime
    FROM dbo.MoldChange c
    WHERE c.MachineId = m.MachineId
    ORDER BY c.StartTime DESC, c.Id DESC
) mc
LEFT JOIN dbo.Mold md ON md.MoldId = mc.MoldId
WHERE m.Enabled = 1;
GO

/* 3.2. Các shot 4 giờ gần nhất (dùng cho đối chiếu RESOLVED và lệch cycle time) */
CREATE OR ALTER VIEW dbo.vw_AgentRecentShots AS
SELECT
    s.Id,
    s.MachineId,
    m.Code AS MachineCode,
    s.Ts,
    s.ShotCount,
    s.ShotDelta,
    s.CycleTimeSec
FROM dbo.Shot s
JOIN dbo.Machine m ON m.MachineId = s.MachineId
WHERE m.Enabled = 1
  AND s.Ts >= DATEADD(hour, -4, SYSDATETIME());
GO

/* 3.3. Các phiên dừng 24h gần nhất (gộp theo runSec chuẩn hệ thống, kèm ReasonL2 & WorkflowStatus) */
CREATE OR ALTER VIEW dbo.vw_AgentDowntime24h AS
WITH cfg AS (
    SELECT
        ISNULL(TRY_CAST(JSON_VALUE((SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'Downtime'), '$.runSec') AS int), 120) AS RunSec,
        CASE WHEN LOWER(ISNULL(JSON_VALUE((SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'System'), '$.dtIncludeOffline'), N'true')) IN (N'1', N'true', N'yes') THEN 1 ELSE 0 END AS IncOff
),
e AS (
    SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.AlarmText, e.ReasonCode,
           e.ReasonL2Json, e.WorkflowStatus, e.Note, e.UpdatedBy,
           ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime,
           CASE WHEN LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id) IS NULL THEN 1 ELSE 0 END AS IsLast,
           cfg.RunSec, cfg.IncOff
    FROM dbo.StatusEvent e
    CROSS JOIN cfg
    WHERE e.StartTime >= DATEADD(hour, -36, SYSDATETIME())
),
s AS (
    SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec FROM e
),
g AS (
    SELECT *, SUM(CASE WHEN Status = 1 AND Sec >= RunSec THEN 1 ELSE 0 END)
              OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp
    FROM s
),
k AS (
    SELECT * FROM g
    WHERE Status IN (2, 3) OR (IncOff = 1 AND Status = 0)
),
a AS (
    SELECT
        MachineId,
        Grp,
        MIN(Id) AS FirstEventId,
        MAX(Id) AS LastEventId,
        COUNT(*) AS EventCount,
        MIN(StartTime) AS StartTime,
        MAX(EndTime) AS EndTime,
        SUM(Sec) AS StopSec,
        MAX(IsLast) AS IsOngoing,
        MAX(AlarmText) AS AlarmText,
        MAX(ReasonCode) AS ReasonCode,
        MAX(ReasonL2Json) AS ReasonL2Json,
        MAX(WorkflowStatus) AS WorkflowStatus,
        MAX(Note) AS Note,
        MAX(UpdatedBy) AS UpdatedBy
    FROM k
    GROUP BY MachineId, Grp
)
SELECT
    a.FirstEventId,
    a.LastEventId,
    a.MachineId,
    m.Code AS MachineCode,
    a.StartTime,
    a.EndTime,
    a.StopSec,
    CAST(a.StopSec / 60.0 AS decimal(9,1)) AS StopMin,
    a.EventCount,
    a.IsOngoing,
    a.AlarmText,
    a.ReasonCode,
    r.Name AS ReasonName,
    ISNULL(r.IsPlanned, 0) AS IsPlanned,
    a.ReasonL2Json,
    a.WorkflowStatus,
    a.Note,
    a.UpdatedBy
FROM a
JOIN dbo.Machine m ON m.MachineId = a.MachineId
LEFT JOIN dbo.StopReason r ON r.Code = a.ReasonCode
WHERE m.Enabled = 1
  AND a.EndTime >= DATEADD(hour, -24, SYSDATETIME())
  AND a.StopSec >= 60;
GO

/* 3.4. Đếm cụm dừng ngắn (DUNGNGAN / 60-300s) trong 2 giờ gần nhất theo máy */
CREATE OR ALTER VIEW dbo.vw_AgentMicroStops2h AS
SELECT
    d.MachineId,
    d.MachineCode,
    COUNT(*) AS MicroStopCount,
    SUM(d.StopSec) AS TotalStopSec,
    MIN(d.StartTime) AS FirstAt,
    MAX(d.EndTime) AS LastAt
FROM dbo.vw_AgentDowntime24h d
WHERE d.EndTime >= DATEADD(hour, -2, SYSDATETIME())
  AND (d.ReasonCode = 'DUNGNGAN' OR (d.ReasonCode IS NULL AND d.StopSec >= 60 AND d.StopSec < 300 AND d.IsOngoing = 0))
GROUP BY d.MachineId, d.MachineCode;
GO

/* 3.5. Trạng thái truyền thông & cụm I/O trong 30 phút gần nhất */
CREATE OR ALTER VIEW dbo.vw_AgentIoStatus AS
WITH cs AS (
    SELECT
        c.MachineId,
        SUM(ISNULL(c.Polls, 0)) AS Polls30m,
        SUM(ISNULL(c.Fails, 0)) AS Fails30m,
        AVG(CAST(c.ReadAvgMs AS float)) AS ReadAvgMs30m,
        MAX(c.PingLossPct) AS MaxPingLossPct30m
    FROM dbo.CommStat c
    WHERE c.At >= DATEADD(minute, -30, SYSDATETIME())
    GROUP BY c.MachineId
)
SELECT
    m.MachineId,
    m.Code AS MachineCode,
    m.Area,
    m.IpAddress,
    m.TemplateCode,
    ISNULL(l.Status, 0) AS LiveStatus,
    l.StatusSince,
    CASE WHEN ISNULL(l.Status, 0) = 0 AND l.StatusSince IS NOT NULL
         THEN DATEDIFF(minute, l.StatusSince, SYSDATETIME()) ELSE 0 END AS OfflineMin,
    l.LastError,
    l.LastUpdate,
    ISNULL(cs.Polls30m, 0) AS Polls30m,
    ISNULL(cs.Fails30m, 0) AS Fails30m,
    CASE WHEN ISNULL(cs.Polls30m, 0) > 0
         THEN CAST(100.0 * cs.Fails30m / cs.Polls30m AS decimal(5,1))
         ELSE NULL END AS FailPct30m,
    CAST(cs.ReadAvgMs30m AS int) AS ReadAvgMs30m,
    cs.MaxPingLossPct30m
FROM dbo.Machine m
LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId
LEFT JOIN cs ON cs.MachineId = m.MachineId
WHERE m.Enabled = 1;
GO

/* 3.6. Số liệu OEE theo ca (48 giờ gần nhất, phục vụ giao ca & Dreaming metrics) */
CREATE OR ALTER VIEW dbo.vw_AgentShiftMetrics AS
SELECT
    o.ShiftDate,
    o.ShiftId,
    sh.Name AS ShiftName,
    o.ShiftStart,
    o.ShiftEnd,
    o.MachineId,
    m.Code AS MachineCode,
    m.Area,
    o.Shots,
    o.TotalParts,
    o.RejectParts,
    o.PlannedSec,
    o.PlannedStopSec,
    o.RunSec,
    o.IdleSec,
    o.AlarmSec,
    o.OfflineSec,
    o.Availability,
    o.Performance,
    o.Quality,
    o.OEE,
    o.UpdatedAt
FROM dbo.OeeShift o
JOIN dbo.Machine m ON m.MachineId = o.MachineId
JOIN dbo.Shift sh  ON sh.ShiftId = o.ShiftId
WHERE m.Enabled = 1
  AND o.ShiftStart >= DATEADD(hour, -48, SYSDATETIME());
GO

/* ---------------------------------------------------------------------
   4. Thủ tục dọn dữ liệu Agent quá hạn (giữ trần 10 GB SQL Express)
   --------------------------------------------------------------------- */
CREATE OR ALTER PROCEDURE dbo.usp_AgentCleanup
    @KeepDays int = 90
AS
BEGIN
    SET NOCOUNT ON;
    IF @KeepDays < 7 SET @KeepDays = 7;
    DECLARE @cut datetime2(0) = DATEADD(day, -@KeepDays, SYSDATETIME());

    DELETE FROM dbo.AgentEventInbox
    WHERE Status IN ('DONE','SKIPPED','ERROR') AND CreatedAt < @cut;

    DELETE FROM dbo.AgentTimer
    WHERE Status IN ('FIRED','CANCELLED') AND CreatedAt < @cut;

    DELETE FROM dbo.AgentOutbox
    WHERE Status IN ('ACK','COPIED','DISMISSED','RESOLVED') AND CreatedAt < @cut;
END
GO

/* ---------------------------------------------------------------------
   5. Cấp quyền GRANT an toàn theo nguyên tắc đặc quyền tối thiểu
   --------------------------------------------------------------------- */
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT UPDATE (ReasonL2Json, WorkflowStatus) ON dbo.StatusEvent TO mes_app;
    GRANT SELECT, INSERT, UPDATE ON dbo.AgentEventInbox TO mes_app;
    GRANT SELECT, INSERT, UPDATE ON dbo.AgentOutbox TO mes_app;
    GRANT SELECT ON dbo.AgentTimer TO mes_app;
    GRANT SELECT ON dbo.vw_AgentMachineNow TO mes_app;
    GRANT SELECT ON dbo.vw_AgentRecentShots TO mes_app;
    GRANT SELECT ON dbo.vw_AgentDowntime24h TO mes_app;
    GRANT SELECT ON dbo.vw_AgentMicroStops2h TO mes_app;
    GRANT SELECT ON dbo.vw_AgentIoStatus TO mes_app;
    GRANT SELECT ON dbo.vw_AgentShiftMetrics TO mes_app;
END
GO

IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_AgentMachineNow TO mes_grafana;
    GRANT SELECT ON dbo.vw_AgentDowntime24h TO mes_grafana;
    GRANT SELECT ON dbo.vw_AgentMicroStops2h TO mes_grafana;
    GRANT SELECT ON dbo.vw_AgentIoStatus TO mes_grafana;
    GRANT SELECT ON dbo.vw_AgentShiftMetrics TO mes_grafana;
END
GO

/* Tài khoản riêng của Always-on Agent: CHỈ ĐỌC 6 view vw_Agent* + đọc/ghi 3 bảng Agent* */
IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_AgentMachineNow TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentRecentShots TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentDowntime24h TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentMicroStops2h TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentIoStatus TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentShiftMetrics TO mes_agent_ro;
    GRANT SELECT, INSERT, UPDATE ON dbo.AgentEventInbox TO mes_agent_ro;
    GRANT SELECT, INSERT, UPDATE ON dbo.AgentTimer TO mes_agent_ro;
    GRANT SELECT, INSERT, UPDATE ON dbo.AgentOutbox TO mes_agent_ro;
    GRANT EXECUTE ON dbo.usp_AgentCleanup TO mes_agent_ro;
END
GO

PRINT N'72_AgentMes: xong';
GO

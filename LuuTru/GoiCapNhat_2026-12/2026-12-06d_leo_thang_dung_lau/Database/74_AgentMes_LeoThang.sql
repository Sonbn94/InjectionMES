-- ============================================================================
-- 74_AgentMes_LeoThang.sql
-- View chỉ-đọc phát hiện & leo thang các tình huống dừng máy kéo dài / bất thường
-- cho Always-on MES Agent (06/12/2026):
--   1. DETAIL_MISSING_LONG    : Sự cố/KHAC/DUNGNGAN báo sơ bộ rồi tiếp tục dừng
--                               >= 60p (WARN) / >= 120p (HIGH) chưa bổ sung chi tiết.
--   2. RESOLVED_STILL_STOPPED : Đã chọn RESOLVED nhưng máy vẫn dừng >= 20p (WARN) / >= 60p (HIGH).
--   3. STALE_INCIDENT         : Sự cố đã có chi tiết nhưng vẫn nằm >= 120p (WARN) / >= 240p (HIGH).
--   4. PLANNED_MOLD_OVERRUN   : Thay khuôn KHUONKH kéo dài >= 120p (ngoài đợt nghỉ xưởng
--                               hàng loạt >= 15 máy và không phải dừng xả nhựa/hết ca).
--   5. INTERMITTENT_STOP      : Dừng "nhấp nhả" >= 3 đợt trong 3h, tổng >= 90p
--                               dù không có đợt đơn lẻ nào >= 60p.
-- Idempotent, UTF-8 BOM, không hardcode USE MES.
-- ============================================================================
USE MES;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER VIEW dbo.vw_AgentEscalations
AS
WITH Ev AS (
    SELECT
        e.Id AS EventId,
        e.MachineId,
        m.Code AS MachineCode,
        m.Name AS MachineName,
        e.Status,
        e.StartTime,
        LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id) AS NextStart,
        e.AlarmText,
        e.ReasonCode,
        e.Note,
        e.ReasonL2Json,
        e.WorkflowStatus
    FROM dbo.StatusEvent e
    JOIN dbo.Machine m ON m.MachineId = e.MachineId
    WHERE m.Enabled = 1
      AND e.StartTime >= DATEADD(hour, -48, SYSDATETIME())
),
Span AS (
    SELECT
        EventId,
        MachineId,
        MachineCode,
        MachineName,
        Status,
        StartTime,
        ISNULL(NextStart, SYSDATETIME()) AS EndTime,
        CASE WHEN NextStart IS NULL THEN 1 ELSE 0 END AS IsOngoing,
        DATEDIFF(minute, StartTime, ISNULL(NextStart, SYSDATETIME())) AS StopMin,
        AlarmText,
        ReasonCode,
        Note,
        ReasonL2Json,
        WorkflowStatus,
        CASE
            WHEN ISNULL(LTRIM(RTRIM(ReasonL2Json)), N'') IN (N'', N'[]')
             AND LEN(LTRIM(RTRIM(ISNULL(Note, N'')))) < 5
            THEN 1 ELSE 0
        END AS DetailMissing
    FROM Ev
),
PlantIdle AS (
    SELECT COUNT(DISTINCT MachineId) AS StoppedPlantCnt
    FROM Span
    WHERE IsOngoing = 1 AND Status IN (0, 2, 3) AND StopMin >= 60
),
OngoingEsc AS (
    -- 1. Báo sơ bộ lúc mới dừng rồi kéo dài >= 60p (WARN) / >= 120p (HIGH) chưa bổ sung chi tiết
    SELECT
        CAST('DETAIL_MISSING_LONG' AS varchar(30)) AS EscKind,
        CAST(CASE WHEN s.StopMin >= 120 THEN 'HIGH' ELSE 'WARN' END AS varchar(10)) AS EscLevel,
        s.MachineId, s.MachineCode, s.MachineName, s.EventId, s.StartTime, s.StopMin,
        s.ReasonCode, s.WorkflowStatus, s.DetailMissing, s.AlarmText, s.Note,
        CAST(1 AS int) AS StopCount3h, CAST(s.StopMin AS int) AS TotalStopMin3h
    FROM Span s
    WHERE s.IsOngoing = 1
      AND s.Status IN (0, 2, 3)
      AND (
          (s.ReasonCode IN ('MAYHONG', 'KHUON', 'CHATLUONG', 'KHAC') AND s.DetailMissing = 1 AND s.StopMin >= 60)
          OR (s.ReasonCode = 'DUNGNGAN' AND s.StopMin >= 30)
      )

    UNION ALL

    -- 2. Đã bấm RESOLVED nhưng thực tế máy vẫn dừng liên tục >= 20p (WARN) / >= 60p (HIGH)
    SELECT
        CAST('RESOLVED_STILL_STOPPED' AS varchar(30)),
        CAST(CASE WHEN s.StopMin >= 60 THEN 'HIGH' ELSE 'WARN' END AS varchar(10)),
        s.MachineId, s.MachineCode, s.MachineName, s.EventId, s.StartTime, s.StopMin,
        s.ReasonCode, s.WorkflowStatus, s.DetailMissing, s.AlarmText, s.Note,
        CAST(1 AS int), CAST(s.StopMin AS int)
    FROM Span s
    WHERE s.IsOngoing = 1
      AND s.Status IN (0, 2, 3)
      AND s.WorkflowStatus = 'RESOLVED'
      AND s.StopMin >= 20

    UNION ALL

    -- 3. Sự cố đã có chi tiết đầy đủ nhưng vẫn nằm im >= 120p (WARN) / >= 240p (HIGH)
    SELECT
        CAST('STALE_INCIDENT' AS varchar(30)),
        CAST(CASE WHEN s.StopMin >= 240 THEN 'HIGH' ELSE 'WARN' END AS varchar(10)),
        s.MachineId, s.MachineCode, s.MachineName, s.EventId, s.StartTime, s.StopMin,
        s.ReasonCode, s.WorkflowStatus, s.DetailMissing, s.AlarmText, s.Note,
        CAST(1 AS int), CAST(s.StopMin AS int)
    FROM Span s
    WHERE s.IsOngoing = 1
      AND s.Status IN (0, 2, 3)
      AND s.ReasonCode IN ('MAYHONG', 'KHUON', 'CHATLUONG', 'KHAC')
      AND s.DetailMissing = 0
      AND ISNULL(s.WorkflowStatus, '') <> 'RESOLVED'
      AND s.StopMin >= 120

    UNION ALL

    -- 4. Thay khuôn theo kế hoạch (KHUONKH) kéo dài bất thường >= 120p (bỏ qua nghỉ xưởng hàng loạt / xả nhựa tan ca)
    SELECT
        CAST('PLANNED_MOLD_OVERRUN' AS varchar(30)),
        CAST('WARN' AS varchar(10)),
        s.MachineId, s.MachineCode, s.MachineName, s.EventId, s.StartTime, s.StopMin,
        s.ReasonCode, s.WorkflowStatus, s.DetailMissing, s.AlarmText, s.Note,
        CAST(1 AS int), CAST(s.StopMin AS int)
    FROM Span s
    CROSS JOIN PlantIdle p
    WHERE s.IsOngoing = 1
      AND s.Status IN (0, 2, 3)
      AND s.ReasonCode = 'KHUONKH'
      AND s.StopMin >= 120
      AND p.StoppedPlantCnt < 15
      AND ISNULL(s.Note, N'') NOT LIKE N'%xả nhựa%'
      AND ISNULL(s.Note, N'') NOT LIKE N'%xa nhua%'
      AND ISNULL(s.Note, N'') NOT LIKE N'%hết ca%'
      AND ISNULL(s.Note, N'') NOT LIKE N'%het ca%'
      AND ISNULL(s.Note, N'') NOT LIKE N'%nghỉ%'
      AND ISNULL(s.Note, N'') NOT LIKE N'%nghi%'
      AND ISNULL(s.Note, N'') NOT LIKE N'%chủ nhật%'
      AND ISNULL(s.Note, N'') NOT LIKE N'%chu nhat%'
),
Intermittent AS (
    -- 5. Dừng "nhấp nhả" trong 3 giờ qua: >= 3 đợt (>= 3p/đợt, không đợt nào >= 60p), tổng >= 90p
    SELECT
        s.MachineId,
        s.MachineCode,
        s.MachineName,
        MAX(s.EventId) AS EventId,
        MIN(s.StartTime) AS StartTime,
        MAX(s.StopMin) AS MaxStopMin,
        COUNT(*) AS StopCount3h,
        SUM(s.StopMin) AS TotalStopMin3h,
        MAX(s.ReasonCode) AS ReasonCode,
        MAX(s.WorkflowStatus) AS WorkflowStatus,
        MAX(s.AlarmText) AS AlarmText,
        MAX(s.Note) AS Note
    FROM Span s
    CROSS JOIN PlantIdle p
    WHERE p.StoppedPlantCnt < 15
      AND s.Status IN (2, 3)
      AND s.EndTime >= DATEADD(hour, -3, SYSDATETIME())
      AND s.StopMin >= 3
      AND (s.ReasonCode IS NULL OR s.ReasonCode IN ('MAYHONG', 'KHUON', 'CHATLUONG', 'KHAC', 'DUNGNGAN'))
    GROUP BY s.MachineId, s.MachineCode, s.MachineName
    HAVING COUNT(*) >= 3
       AND SUM(s.StopMin) >= 90
       AND MAX(s.StopMin) < 60
)
SELECT
    EscKind, EscLevel, MachineId, MachineCode, MachineName, EventId, StartTime, StopMin,
    ReasonCode, WorkflowStatus, DetailMissing, AlarmText, Note, StopCount3h, TotalStopMin3h
FROM OngoingEsc

UNION ALL

SELECT
    CAST('INTERMITTENT_STOP' AS varchar(30)),
    CAST('WARN' AS varchar(10)),
    MachineId, MachineCode, MachineName, EventId, StartTime, MaxStopMin,
    ReasonCode, WorkflowStatus, CAST(0 AS int), AlarmText, Note, StopCount3h, TotalStopMin3h
FROM Intermittent;
GO

IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
    GRANT SELECT ON dbo.vw_AgentEscalations TO mes_agent_ro;
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT ON dbo.vw_AgentEscalations TO mes_app;
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.vw_AgentEscalations TO mes_grafana;
GO

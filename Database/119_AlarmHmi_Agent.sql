-- ============================================================================
-- 119_AlarmHmi_Agent.sql (16/12/2026)
-- Cập nhật dbo.vw_AgentCriticalAlarms: giữ nguyên định nghĩa hiện hành từ
-- 73_AgentMes_NangCao.sql, lọc bỏ các dòng lịch sử lỗi HMI MOLD 24i
-- (Message LIKE N'[[]HMI]%') trừ các mã lỗi điện/servo nghiêm trọng
-- (38, 598, 599, 841, 842, 843, 844, 845, 846, 847, 848).
-- Idempotent, UTF-8 BOM.
-- ============================================================================
USE MES;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER VIEW dbo.vw_AgentCriticalAlarms
AS
WITH RawAlarm AS (
    SELECT
        m.MachineId,
        m.Code AS MachineCode,
        m.Name AS MachineName,
        a.AlarmNo,
        LTRIM(RTRIM(ISNULL(a.Message, N''))) AS AlarmMsg,
        a.StartTime,
        a.EndTime,
        CASE
            WHEN UPPER(ISNULL(a.Message, N'')) LIKE N'%BATTERY%'
              OR ISNULL(a.Message, N'') LIKE N'%Pin thấp%'
              OR ISNULL(a.Message, N'') LIKE N'%Pin thap%' THEN 'BATTERY_LOW'
            WHEN UPPER(ISNULL(a.Message, N'')) LIKE N'%PHASE%'
              OR UPPER(ISNULL(a.Message, N'')) LIKE N'%POWER MUST BE OFF%'
              OR UPPER(ISNULL(a.Message, N'')) LIKE N'%VOLTAGE%'
              OR UPPER(ISNULL(a.Message, N'')) LIKE N'%OVERLOAD%' THEN 'POWER_PHASE'
            WHEN UPPER(ISNULL(a.Message, N'')) LIKE N'%OVERTRAVEL%' THEN 'OVERTRAVEL'
            ELSE 'OTHER_CRITICAL'
        END AS AlarmCategory
    FROM dbo.AlarmLog a
    JOIN dbo.Machine m ON m.MachineId = a.MachineId
    WHERE m.Enabled = 1
      AND a.StartTime >= DATEADD(hour, -24, SYSDATETIME())
      AND UPPER(LTRIM(RTRIM(ISNULL(a.Message, N'')))) NOT IN (N'', N'EMERGENCY', N'ALARM', N'EMERGENCY STOP')
      AND (
          ISNULL(a.Message, N'') NOT LIKE N'[[]HMI]%'
          OR a.AlarmNo IN (38, 598, 599, 841, 842, 843, 844, 845, 846, 847, 848)
      )
)
SELECT
    MachineId,
    MachineCode,
    MachineName,
    AlarmCategory,
    LEFT(AlarmMsg, 120) AS AlarmMessage,
    COUNT(*) AS OccurrenceCount,
    SUM(CASE WHEN EndTime IS NULL THEN 1 ELSE 0 END) AS ActiveCount,
    MIN(StartTime) AS FirstAt,
    MAX(StartTime) AS LastAt
FROM RawAlarm
GROUP BY MachineId, MachineCode, MachineName, AlarmCategory, LEFT(AlarmMsg, 120);
GO

IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
    GRANT SELECT ON dbo.vw_AgentCriticalAlarms TO mes_agent_ro;
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT ON dbo.vw_AgentCriticalAlarms TO mes_app;
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.vw_AgentCriticalAlarms TO mes_grafana;
GO

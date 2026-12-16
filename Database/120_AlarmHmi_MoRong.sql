-- ============================================================================
-- 120_AlarmHmi_MoRong.sql (16/12/2026) – anh Sơn chọn 5 nhóm lỗi HMI thêm vào danh sách nghiêm trọng
-- dbo.vw_AgentCriticalAlarms: như 119, mở rộng mã lỗi [HMI] được giữ: điện / an toàn, bơm mỡ, áp suất phun, gia nhiệt, pin.
-- Idempotent, UTF-8 BOM. Quay lại: chạy lại 119_AlarmHmi_Agent.sql.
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
              OR ISNULL(a.Message, N'') LIKE N'%Pin thap%'
              OR (a.AlarmNo IN (1062, 1063) AND a.Message LIKE N'[[]HMI]%') THEN 'BATTERY_LOW'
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
          -- nguồn / servo (119)
          OR a.AlarmNo IN (38, 598, 599) OR a.AlarmNo BETWEEN 841 AND 848
          -- A. điện, an toàn
          OR a.AlarmNo BETWEEN 2 AND 6 OR a.AlarmNo BETWEEN 20 AND 22 OR a.AlarmNo BETWEEN 27 AND 34
          OR a.AlarmNo IN (37, 39, 40, 41, 527, 556, 850, 851, 860, 861, 864, 865)
          OR a.AlarmNo BETWEEN 43 AND 48 OR a.AlarmNo BETWEEN 600 AND 619
          -- B. bơm mỡ
          OR a.AlarmNo BETWEEN 502 AND 510 OR a.AlarmNo BETWEEN 836 AND 838 OR a.AlarmNo BETWEEN 900 AND 905
          -- C. áp suất phun
          OR a.AlarmNo IN (520, 549, 859) OR a.AlarmNo BETWEEN 535 AND 538
          -- D. gia nhiệt
          OR a.AlarmNo BETWEEN 454 AND 501 OR a.AlarmNo IN (631, 834, 885, 886, 887, 899, 996)
          -- E. pin
          OR a.AlarmNo IN (1062, 1063)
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

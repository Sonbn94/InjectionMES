-- ============================================================================
-- 121_AlarmHmi_LapLai.sql (16/12/2026) – anh Sơn: báo tắc vòi phun (519) và bảo vệ khuôn (063) khi lặp nhiều lần
-- dbo.vw_AgentCriticalAlarms: như 120, thêm 2 loại riêng NOZZLE_PLUG (519), MOLD_PROTECT (63): chỉ giữ các lần nằm trong
-- khoảng hmiRepeatMinutes phút có >= hmiRepeatCount lần trên cùng máy (WebSetting 'System', mặc định 3 lần / 60 phút).
-- Loại riêng để khóa chống trùng ALARM:<máy>:<loại> (12 giờ) không bị lỗi khác che.
-- Idempotent, UTF-8 BOM. Quay lại: chạy lại 120_AlarmHmi_MoRong.sql.
-- ============================================================================
USE MES;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER VIEW dbo.vw_AgentCriticalAlarms
AS
WITH Cfg AS (
    SELECT
        ISNULL(NULLIF(TRY_CAST(JSON_VALUE(x.J, '$.hmiRepeatCount') AS float), 0), 3) AS N,
        CAST(ISNULL(NULLIF(TRY_CAST(JSON_VALUE(x.J, '$.hmiRepeatMinutes') AS float), 0), 60) AS int) AS M
    FROM (SELECT (SELECT TOP (1) CASE WHEN ISJSON(Value) = 1 THEN Value END FROM dbo.WebSetting WHERE Name = N'System') AS J) x
),
Rep AS (
    -- mốc đầu của từng khoảng M phút có >= N lần cùng mã trên cùng máy
    SELECT s.MachineId, s.AlarmNo, s.StartTime AS W0, DATEADD(minute, c.M, s.StartTime) AS W1
    FROM dbo.AlarmLog s
    CROSS JOIN Cfg c
    WHERE s.AlarmNo IN (63, 519)
      AND s.Message LIKE N'[[]HMI]%'
      AND s.StartTime >= DATEADD(hour, -24, SYSDATETIME())
      AND (SELECT COUNT(*) FROM dbo.AlarmLog b
           WHERE b.MachineId = s.MachineId AND b.AlarmNo = s.AlarmNo AND b.Message LIKE N'[[]HMI]%'
             AND b.StartTime >= s.StartTime AND b.StartTime <= DATEADD(minute, c.M, s.StartTime)) >= c.N
),
RawAlarm AS (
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
            WHEN a.AlarmNo = 519 AND a.Message LIKE N'[[]HMI]%' THEN 'NOZZLE_PLUG'
            WHEN a.AlarmNo = 63 AND a.Message LIKE N'[[]HMI]%' THEN 'MOLD_PROTECT'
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
          -- lặp lại: 519 tắc vòi phun, 063 bảo vệ khuôn (121)
          OR (a.AlarmNo IN (63, 519) AND EXISTS (SELECT 1 FROM Rep p
                WHERE p.MachineId = a.MachineId AND p.AlarmNo = a.AlarmNo AND a.StartTime >= p.W0 AND a.StartTime <= p.W1))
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

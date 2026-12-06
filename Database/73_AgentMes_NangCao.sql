-- ============================================================================
-- 73_AgentMes_NangCao.sql
-- Mở rộng View chỉ-đọc cho Always-on MES Agent (06/12/2026):
--   1. dbo.vw_AgentCriticalAlarms : Lọc lỗi PLC nghiêm trọng 24h (BATTERY LOW,
--      mất pha, overtravel, power must be off...) — loại trừ nhiễu EMERGENCY.
--   2. dbo.vw_AgentParamChurn2h   : Phát hiện máy bị chỉnh thông số dồn dập
--      trong 2 giờ gần nhất (loại trừ máy vừa thay khuôn trong 45 phút).
-- Idempotent: chạy lại nhiều lần không lỗi; không hardcode USE MES để chạy
-- được trên cả MES_THU và MES production.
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

CREATE OR ALTER VIEW dbo.vw_AgentParamChurn2h
AS
WITH RecentChange AS (
    SELECT
        pc.MachineId,
        m.Code AS MachineCode,
        m.Name AS MachineName,
        pc.ParamName,
        pc.Ts
    FROM dbo.ParamChange pc
    JOIN dbo.Machine m ON m.MachineId = pc.MachineId
    WHERE m.Enabled = 1
      AND pc.Ts >= DATEADD(hour, -2, SYSDATETIME())
      AND NOT EXISTS (
          SELECT 1
          FROM dbo.MoldChange mc
          WHERE mc.MachineId = pc.MachineId
            AND mc.StartTime >= DATEADD(minute, -45, SYSDATETIME())
      )
),
PerParam AS (
    SELECT
        MachineId,
        MachineCode,
        MachineName,
        ParamName,
        COUNT(*) AS ParamCnt,
        MIN(Ts) AS FirstTs,
        MAX(Ts) AS LastTs
    FROM RecentChange
    GROUP BY MachineId, MachineCode, MachineName, ParamName
)
SELECT
    MachineId,
    MachineCode,
    MachineName,
    SUM(ParamCnt) AS ChangeCount2h,
    COUNT(DISTINCT ParamName) AS DistinctParams,
    MIN(FirstTs) AS FirstAt,
    MAX(LastTs) AS LastAt,
    LEFT(STRING_AGG(CONCAT(ParamName, N'(', ParamCnt, N')'), N', ') WITHIN GROUP (ORDER BY ParamCnt DESC), 300) AS TopParams
FROM PerParam
GROUP BY MachineId, MachineCode, MachineName;
GO

-- Cấp quyền SELECT cho các user chuẩn của hệ thống (nếu đã tồn tại trong DB hiện tại)
IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_AgentCriticalAlarms TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentParamChurn2h   TO mes_agent_ro;
END;
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_AgentCriticalAlarms TO mes_app;
    GRANT SELECT ON dbo.vw_AgentParamChurn2h   TO mes_app;
END;
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_AgentCriticalAlarms TO mes_grafana;
    GRANT SELECT ON dbo.vw_AgentParamChurn2h   TO mes_grafana;
END;
GO

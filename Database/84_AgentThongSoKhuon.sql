-- ============================================================================
-- 84_AgentThongSoKhuon.sql
-- View & inline TVF phục vụ cảnh báo chỉnh thông số theo ngữ cảnh (07/12/2026):
--   1. dbo.vw_AgentParamChangeRecent : từng lần đổi thông số 6 giờ gần nhất
--      kèm ShotsPrev15Min (số shot 15 phút trước) và MinSinceMount (phút từ lắp khuôn).
--   2. dbo.fn_AgentCondDiff          : so sánh thông số Setpoint hiện tại với bản
--      MoldCondition gần nhất trước thời điểm @Before của khuôn đang lắp.
-- Idempotent (CREATE OR ALTER), UTF-8 BOM.
-- ============================================================================
USE MES;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER VIEW dbo.vw_AgentParamChangeRecent
AS
SELECT
    pc.MachineId,
    m.Code AS MachineCode,
    pc.Ts,
    pc.ParamName,
    pc.OldValue,
    pc.NewValue,
    sh.ShotsPrev15Min,
    DATEDIFF(minute, lm.StartTime, pc.Ts) AS MinSinceMount
FROM dbo.ParamChange pc
JOIN dbo.Machine m ON m.MachineId = pc.MachineId
OUTER APPLY (
    SELECT COUNT(*) AS ShotsPrev15Min
    FROM dbo.Shot s
    WHERE s.MachineId = pc.MachineId
      AND s.Ts > DATEADD(minute, -15, pc.Ts)
      AND s.Ts <= pc.Ts
) sh
OUTER APPLY (
    SELECT TOP (1) mc.StartTime
    FROM dbo.MoldChange mc
    WHERE mc.MachineId = pc.MachineId
      AND mc.StartTime <= pc.Ts
    ORDER BY mc.StartTime DESC, mc.Id DESC
) lm
WHERE m.Enabled = 1
  AND pc.Ts >= DATEADD(hour, -6, SYSDATETIME());
GO

CREATE OR ALTER FUNCTION dbo.fn_AgentCondDiff
(
    @MachineCode nvarchar(30),
    @Before      datetime2(0)
)
RETURNS TABLE
AS
RETURN
(
    WITH TargetMach AS (
        SELECT
            m.MachineId,
            m.Code AS MachineCode,
            cm.MoldId,
            md.Code AS MoldCode,
            rc.Id AS RefConditionId,
            rc.Ts AS RefTs,
            rc.IsStd AS RefIsStd
        FROM dbo.Machine m
        CROSS APPLY (
            SELECT TOP (1) mc.MoldId, mc.StartTime AS MountStart
            FROM dbo.MoldChange mc
            WHERE mc.MachineId = m.MachineId
              AND mc.StartTime <= SYSDATETIME()
            ORDER BY mc.StartTime DESC, mc.Id DESC
        ) cm
        JOIN dbo.Mold md ON md.MoldId = cm.MoldId
        CROSS APPLY (
            SELECT TOP (1) cond.Id, cond.Ts, cond.IsStd
            FROM dbo.MoldCondition cond
            WHERE cond.MoldId = cm.MoldId
              AND cond.MachineId = m.MachineId
              AND cond.Ts < @Before
            ORDER BY cond.Ts DESC, cond.Id DESC
        ) rc
        WHERE m.Code = @MachineCode
          AND cm.MountStart <= @Before   -- đổi khuôn sau đợt chỉnh: không so (tránh báo sai)
    )
    SELECT
        tm.MachineCode,
        tm.MoldId,
        tm.MoldCode,
        tm.RefConditionId,
        tm.RefTs,
        tm.RefIsStd,
        d.ParamName,
        d.RefValue,
        d.CurValue
    FROM TargetMach tm
    CROSS APPLY (
        SELECT
            COALESCE(cur.ParamName, pv.ParamName) AS ParamName,
            pv.Value AS RefValue,
            cur.Value AS CurValue
        FROM (
            SELECT ParamName, Value
            FROM dbo.ParamCurrent
            WHERE MachineId = tm.MachineId
              AND Kind = 'Setpoint'
              AND Value IS NOT NULL
        ) cur
        FULL JOIN (
            SELECT ParamName, Value
            FROM dbo.MoldConditionValue
            WHERE ConditionId = tm.RefConditionId
        ) pv ON pv.ParamName = cur.ParamName
        -- chỉ so thông số có ở CẢ hai bên (thông số mới xuất hiện / không đọc được không tính là "bị chỉnh")
        WHERE pv.Value IS NOT NULL AND cur.Value IS NOT NULL
          AND ABS(cur.Value - pv.Value) > 0.01
          AND ABS(cur.Value - pv.Value) > 0.001 * ABS(pv.Value)   -- bỏ sai số đọc/làm tròn (VD 412 -> 411.98)
    ) d
);
GO

IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_AgentParamChangeRecent TO mes_agent_ro;
    GRANT SELECT ON dbo.fn_AgentCondDiff          TO mes_agent_ro;
END;
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_AgentParamChangeRecent TO mes_app;
    GRANT SELECT ON dbo.fn_AgentCondDiff          TO mes_app;
END;
GO

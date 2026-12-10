-- ============================================================================
-- 98_AgentQuyenSetpoint.sql
-- Cấp quyền SELECT THEO CỘT cho mes_agent_ro (10/12/2026) trên dbo.ParamCurrent
-- (MachineId, ParamName, Kind, Value) để watcher PROCESS_DRIFT so nhiệt thực
-- (Temp*Act) với setpoint, tránh báo trôi nhầm khi setpoint vừa đổi theo khuôn
-- mới (lỗi A-23 ngày 10/12). Idempotent, UTF-8 BOM, CRLF.
-- ============================================================================
USE MES;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.ParamCurrent (MachineId, ParamName, Kind, Value) TO mes_agent_ro;
    GRANT SELECT ON dbo.ParamChange (OldValue, NewValue) TO mes_agent_ro;
    PRINT N'98: đã cấp quyền SELECT theo cột (ParamCurrent, ParamChange giá trị) cho mes_agent_ro';
END
ELSE
    PRINT N'98: bỏ qua - chưa có user mes_agent_ro';
GO

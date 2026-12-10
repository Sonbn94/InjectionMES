-- ============================================================================
-- 97_AgentQuyenCotDreaming.sql
-- Cấp quyền SELECT THEO CỘT cho mes_agent_ro (10/12/2026) để Dreaming dựng bản
-- tóm tắt ngày (truy vấn nhiều ngày downtime_machine_day / param_change_day):
--   1. dbo.StatusEvent (Id, MachineId, StartTime, Status, ReasonCode)
--   2. dbo.StopReason  (Code, Name)
--   3. dbo.ParamChange (MachineId, Ts, ParamName)
-- Không cấp cột ghi chú / người sửa / giá trị. Machine (MachineId, Code, Enabled)
-- và AlarmLog đã cấp ở 94. Idempotent, UTF-8 BOM, CRLF.
-- ============================================================================
USE MES;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.StatusEvent (Id, MachineId, StartTime, Status, ReasonCode) TO mes_agent_ro;
    GRANT SELECT ON dbo.StopReason  (Code, Name) TO mes_agent_ro;
    GRANT SELECT ON dbo.ParamChange (MachineId, Ts, ParamName) TO mes_agent_ro;
    PRINT N'97: đã cấp quyền SELECT theo cột (StatusEvent, StopReason, ParamChange) cho mes_agent_ro';
END
ELSE
    PRINT N'97: bỏ qua - chưa có user mes_agent_ro';
GO

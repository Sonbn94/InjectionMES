-- ============================================================================
-- 94_AgentQuyenCot.sql
-- Cấp quyền SELECT THEO CỘT cho mes_agent_ro (09/12/2026):
--   1. dbo.BugReport (Source, Signature, Status, DoneAt): luật Tự kiểm tra DoneAt
--      để không báo lại lỗi đã sửa bằng bằng chứng cũ (db.get_self_issue_done_at).
--      Không cấp cột nội dung báo lỗi / người gửi.
--   2. dbo.AlarmLog (MachineId, StartTime, EndTime, Message) + dbo.Machine
--      (MachineId, Code, Enabled): truy vấn alarm_last (watcher pin thấp + tool).
-- Trước gói này mes_agent_ro bị từ chối (lỗi 229). Idempotent, UTF-8 BOM, CRLF.
-- ============================================================================
USE MES;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.BugReport (Source, Signature, Status, DoneAt) TO mes_agent_ro;
    GRANT SELECT ON dbo.AlarmLog  (MachineId, StartTime, EndTime, Message) TO mes_agent_ro;
    GRANT SELECT ON dbo.Machine   (MachineId, Code, Enabled) TO mes_agent_ro;
    PRINT N'94: đã cấp quyền SELECT theo cột cho mes_agent_ro';
END
ELSE
    PRINT N'94: bỏ qua - chưa có user mes_agent_ro';
GO

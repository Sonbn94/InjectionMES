-- Kiểm tra gói 2026-11-26p
USE MES;
SELECT name, is_read_committed_snapshot_on AS RCSI FROM sys.databases WHERE name = DB_NAME();
SELECT p.name AS ThamSo FROM sys.parameters p WHERE p.object_id = OBJECT_ID(N'dbo.usp_PurgeOldData') ORDER BY p.parameter_id;
SELECT 'StatusEvent' AS Bang, COUNT(*) AS SoDong, MIN(StartTime) AS CuNhat FROM dbo.StatusEvent
UNION ALL SELECT 'AlarmLog', COUNT(*), MIN(StartTime) FROM dbo.AlarmLog
UNION ALL SELECT 'Notification', COUNT(*), MIN(CreatedAt) FROM dbo.Notification;

-- Kiểm tra gói 2026-11-26t
USE MES;
SELECT TOP (5) Id, Kind, StartAt, EndAt, CloudOk, CloudPath, LEFT(Error, 200) AS Error FROM dbo.BackupRun ORDER BY Id DESC;

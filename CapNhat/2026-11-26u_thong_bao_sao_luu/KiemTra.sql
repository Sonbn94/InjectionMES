-- Kiểm tra gói 2026-11-26u
USE MES;
SELECT TOP (5) Id, Kind, StartAt, CloudOk, CloudPath, LEFT(Error, 200) AS Error FROM dbo.BackupRun ORDER BY Id DESC;

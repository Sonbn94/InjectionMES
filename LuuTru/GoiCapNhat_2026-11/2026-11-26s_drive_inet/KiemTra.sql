-- Kiểm tra gói 2026-11-26s
USE MES;
SELECT TOP (5) Id, Kind, StartAt, CloudType, CloudOk, CloudPath, Error FROM dbo.BackupRun ORDER BY Id DESC;

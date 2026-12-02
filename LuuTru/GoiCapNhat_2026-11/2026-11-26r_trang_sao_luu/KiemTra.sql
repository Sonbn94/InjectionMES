-- Kiểm tra gói 2026-11-26r
USE MES;
SELECT CASE WHEN OBJECT_ID(N'dbo.BackupRun') IS NULL THEN 'THIEU BackupRun' ELSE 'BackupRun OK' END AS Bang;
SELECT COUNT(*) AS SoLanSaoLuuWeb FROM dbo.BackupRun;

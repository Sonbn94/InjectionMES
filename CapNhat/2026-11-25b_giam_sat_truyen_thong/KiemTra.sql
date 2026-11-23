-- Kiểm tra gói 2026-11-25b
USE MES;
SELECT COUNT(*) AS CommStat FROM dbo.CommStat;
SELECT TOP 3 * FROM dbo.SysStat ORDER BY At DESC;
SELECT TOP 5 * FROM dbo.vw_CommStatFlat ORDER BY At DESC;

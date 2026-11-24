-- Kiểm tra gói 2026-11-25d
USE MES;
SELECT COUNT(*) AS LoaiLoi FROM dbo.DefectType;
SELECT COL_LENGTH(N'dbo.Reject', N'MoldId') AS MoldId, COL_LENGTH(N'dbo.Reject', N'Kind') AS Kind, COL_LENGTH(N'dbo.Reject', N'PhotoFile') AS PhotoFile;
SELECT TOP 5 * FROM dbo.Reject ORDER BY Id DESC;

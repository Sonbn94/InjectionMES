-- Kiểm tra gói 2026-11-26d
USE MES;
SELECT Code, Name, Icon, SortOrder, Active FROM dbo.StopReason ORDER BY SortOrder;
SELECT COUNT(*) AS LyDoLechSoDem FROM dbo.ShotDiffReason;
SELECT COUNT(*) AS GhiChuNhanh FROM dbo.DowntimeNote;
SELECT COL_LENGTH(N'dbo.DefectType', N'Icon') AS DefectIcon;

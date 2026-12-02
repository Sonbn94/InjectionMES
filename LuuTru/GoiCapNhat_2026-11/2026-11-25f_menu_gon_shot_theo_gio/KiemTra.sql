-- Kiểm tra gói 2026-11-25f
USE MES;
SELECT COUNT(*) AS SoGio, SUM(Shots) AS ShotTheoGio, (SELECT SUM(ShotDelta) FROM dbo.Shot) AS ShotGoc, MAX(UpdatedAt) AS TinhLuc FROM dbo.ShotHour;
SELECT TOP 6 MachineCode, HourStart, Shots, RunSec, Availability, Performance FROM dbo.vw_ShotHour ORDER BY HourStart DESC, MachineCode;
SELECT ProductName AS KhachHang, COUNT(*) AS SoKhuon FROM dbo.Mold GROUP BY ProductName ORDER BY 2 DESC;

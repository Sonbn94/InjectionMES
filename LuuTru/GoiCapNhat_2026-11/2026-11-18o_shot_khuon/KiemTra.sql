SET NOCOUNT ON;
PRINT N'Bảng số đếm khuôn (phải có dbo.MoldCounter) và cột mới của Mold:';
SELECT OBJECT_ID(N'dbo.MoldCounter') AS MoldCounterId, COL_LENGTH(N'dbo.Mold', N'NoCounter') AS NoCounter, COL_LENGTH(N'dbo.Mold', N'MaintIntervalShots') AS MaintIntervalShots;
PRINT N'Khuôn đang lắp – shot từ lần bảo dưỡng (chưa có số đọc nào là bình thường):';
SELECT TOP (10) Code, MountedMachineId, ShotsSinceMaint, MaintIntervalShots, MaintLevel FROM dbo.vw_MoldShotStatus WHERE MountedMachineId IS NOT NULL ORDER BY MaintPct DESC;

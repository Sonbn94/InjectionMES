SET NOCOUNT ON;
PRINT N'Sơ đồ xưởng – khuôn + shot item theo máy đang thu thập:';
SELECT MachineCode AS May, Pos, Txt AS TrangThai, ISNULL(MoldText, N'-') AS Khuon, ISNULL(CAST(ItemShots AS varchar(20)), '-') AS ShotItem
FROM dbo.vw_FloorStatus WHERE Kind <> 9 ORDER BY Pos;
SELECT COUNT(*) AS SoDongVwFloorCell FROM dbo.vw_FloorCell;

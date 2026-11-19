SET NOCOUNT ON;
SELECT ISNULL(LEFT(ProductName, CHARINDEX(N' |', ProductName + N' |') - 1), N'(trống)') AS Khach, COUNT(*) AS SoKhuon, SUM(CASE WHEN Active = 1 THEN 1 ELSE 0 END) AS DangDung
FROM dbo.Mold GROUP BY ISNULL(LEFT(ProductName, CHARINDEX(N' |', ProductName + N' |') - 1), N'(trống)') ORDER BY 1;
SELECT COUNT(*) AS TongKhuon FROM dbo.Mold;

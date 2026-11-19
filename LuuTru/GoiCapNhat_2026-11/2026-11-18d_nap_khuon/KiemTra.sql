SET NOCOUNT ON;
SELECT ISNULL(LEFT(ProductName, CHARINDEX(N' |', ProductName + N' |') - 1), N'(trống)') AS Khach, COUNT(*) AS SoKhuon,
       SUM(CASE WHEN StdCycleSec = 30 AND Cavity = 1 THEN 1 ELSE 0 END) AS ChuaCoCycle
FROM dbo.Mold GROUP BY ISNULL(LEFT(ProductName, CHARINDEX(N' |', ProductName + N' |') - 1), N'(trống)') ORDER BY 1;
SELECT TOP (8) Code, Cavity, StdCycleSec FROM dbo.Mold WHERE Model = N'SM-X236B' OR Model = N'SM-F966U' ORDER BY Code;

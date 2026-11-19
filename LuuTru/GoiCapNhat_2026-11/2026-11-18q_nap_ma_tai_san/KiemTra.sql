SET NOCOUNT ON;
PRINT N'Khuôn có mã tài sản / khuôn đang dùng (mong đợi 184 / 186):';
SELECT SUM(CASE WHEN AssetCode IS NOT NULL THEN 1 ELSE 0 END) AS CoMaQR, SUM(CASE WHEN Active = 1 THEN 1 ELSE 0 END) AS DangDung FROM dbo.Mold;
PRINT N'Mã tài sản trùng (phải rỗng):';
SELECT AssetCode, COUNT(*) AS SoKhuon FROM dbo.Mold WHERE AssetCode IS NOT NULL GROUP BY AssetCode HAVING COUNT(*) > 1;

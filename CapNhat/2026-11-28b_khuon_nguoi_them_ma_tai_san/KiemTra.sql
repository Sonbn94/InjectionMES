USE MES;
SELECT COUNT(*) AS TongKhuon, SUM(CASE WHEN AssetCode IS NULL THEN 1 ELSE 0 END) AS ChuaCoMaTaiSan, SUM(CASE WHEN AssetCode = UPPER(Code) THEN 1 ELSE 0 END) AS MaTaiSanBangMaKhuon FROM dbo.Mold;
SELECT TOP 5 Code, AssetCode, CreatedBy, CreatedAt, UpdatedBy, UpdatedAt FROM dbo.Mold ORDER BY MoldId DESC;

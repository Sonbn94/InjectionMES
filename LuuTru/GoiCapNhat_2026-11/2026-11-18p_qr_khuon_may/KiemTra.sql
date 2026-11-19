SET NOCOUNT ON;
PRINT N'Cột mới (phải khác NULL): Mold.AssetCode, MoldCounter.QrVerified';
SELECT COL_LENGTH(N'dbo.Mold', N'AssetCode') AS AssetCode, COL_LENGTH(N'dbo.MoldCounter', N'QrVerified') AS QrVerified;
PRINT N'Số khuôn đã có mã QR / tổng số khuôn đang dùng:';
SELECT SUM(CASE WHEN AssetCode IS NOT NULL THEN 1 ELSE 0 END) AS CoMaQR, COUNT(*) AS TongKhuon FROM dbo.Mold WHERE Active = 1;

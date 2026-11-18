/* 22_NapMaTaiSan.sql – (18/11/2026) Mã QR trên khuôn = số Asset (anh Sơn). Nạp Mold.AssetCode cho mọi khuôn.
   Nguồn: số Asset đã có trong ô Sản phẩm dạng "<Khách> | Asset <số>" (nạp từ danh sách khuôn – 11_DanhSachKhuon.sql,
   bản gốc Data\LuuTru\DanhSachKhuon_DaNap.csv cột Asset).
   - AssetCode = số Asset (viết HOA). Ô Sản phẩm GIỮ NGUYÊN: 13_GopKhuon.sql nhận khuôn trong danh sách nhờ chữ "| Asset" –
     bỏ đi thì chạy lại 13 sẽ coi mọi khuôn là khuôn cũ và gộp nhầm.
   - Không ghi đè mã đã gán tay khác số Asset; không gán nếu số đó đã thuộc khuôn khác (in danh sách để kiểm tra).
   Chạy lại nhiều lần không sao. Cần 21_MaTaiSan.sql trước. */
USE MES;
GO
SET NOCOUNT ON;
IF COL_LENGTH(N'dbo.Mold', N'AssetCode') IS NULL
BEGIN
    RAISERROR(N'22_NapMaTaiSan: chưa có cột Mold.AssetCode – chạy 21_MaTaiSan.sql trước.', 16, 1);
    RETURN;
END
GO
DECLARE @src TABLE (MoldId int PRIMARY KEY, Asset nvarchar(30));
INSERT @src (MoldId, Asset)
SELECT MoldId, UPPER(LTRIM(RTRIM(SUBSTRING(ProductName, CHARINDEX(N'| Asset ', ProductName) + 8, 100))))
FROM dbo.Mold
WHERE CHARINDEX(N'| Asset ', ProductName) > 0;

-- bỏ số không hợp lệ (rỗng, quá dài, ký tự lạ) và số trùng nhau giữa các khuôn
DELETE @src WHERE LEN(Asset) < 2 OR LEN(Asset) > 30 OR Asset LIKE N'%[^A-Z0-9._/-]%';
DECLARE @dup TABLE (Asset nvarchar(30));
INSERT @dup SELECT Asset FROM @src GROUP BY Asset HAVING COUNT(*) > 1;
IF EXISTS (SELECT 1 FROM @dup)
BEGIN
    PRINT N'22_NapMaTaiSan: số Asset trùng giữa nhiều khuôn – KHÔNG gán, kiểm tra ở Danh mục → Khuôn:';
    SELECT s.Asset, m.Code FROM @src s JOIN @dup d ON d.Asset = s.Asset JOIN dbo.Mold m ON m.MoldId = s.MoldId ORDER BY s.Asset;
    DELETE s FROM @src s JOIN @dup d ON d.Asset = s.Asset;
END
-- số đã thuộc khuôn khác (gán tay trước đó)
IF EXISTS (SELECT 1 FROM @src s JOIN dbo.Mold o ON o.AssetCode = s.Asset AND o.MoldId <> s.MoldId)
BEGIN
    PRINT N'22_NapMaTaiSan: số Asset đã gán cho khuôn khác – KHÔNG gán:';
    SELECT s.Asset, m.Code AS KhuonTheoDanhSach, o.Code AS KhuonDangGiuMa FROM @src s JOIN dbo.Mold m ON m.MoldId = s.MoldId
    JOIN dbo.Mold o ON o.AssetCode = s.Asset AND o.MoldId <> s.MoldId;
    DELETE s FROM @src s JOIN dbo.Mold o ON o.AssetCode = s.Asset AND o.MoldId <> s.MoldId;
END
-- khuôn đã có mã gán tay khác số Asset: giữ mã đang có
IF EXISTS (SELECT 1 FROM @src s JOIN dbo.Mold m ON m.MoldId = s.MoldId WHERE m.AssetCode IS NOT NULL AND m.AssetCode <> s.Asset)
BEGIN
    PRINT N'22_NapMaTaiSan: khuôn đã có mã khác số Asset – giữ mã đang có:';
    SELECT m.Code, m.AssetCode AS MaDangCo, s.Asset AS SoAssetDanhSach FROM @src s JOIN dbo.Mold m ON m.MoldId = s.MoldId
    WHERE m.AssetCode IS NOT NULL AND m.AssetCode <> s.Asset;
END

DECLARE @n int;
UPDATE m SET AssetCode = s.Asset FROM dbo.Mold m JOIN @src s ON s.MoldId = m.MoldId WHERE m.AssetCode IS NULL;
SET @n = @@ROWCOUNT;
PRINT N'22_NapMaTaiSan: đã gán mã tài sản cho ' + CAST(@n AS nvarchar(10)) + N' khuôn';
GO
PRINT N'22_NapMaTaiSan: khuôn ĐANG DÙNG chưa có mã tài sản (quét tem để gán, hoặc nhập ở Danh mục → Khuôn):';
SELECT MoldId, Code, ProductName FROM dbo.Mold WHERE Active = 1 AND AssetCode IS NULL ORDER BY Code;
DECLARE @a int = (SELECT COUNT(*) FROM dbo.Mold WHERE AssetCode IS NOT NULL), @t int = (SELECT COUNT(*) FROM dbo.Mold WHERE Active = 1);
PRINT N'22_NapMaTaiSan: xong – ' + CAST(@a AS nvarchar(10)) + N' khuôn có mã tài sản / ' + CAST(@t AS nvarchar(10)) + N' khuôn đang dùng';
GO

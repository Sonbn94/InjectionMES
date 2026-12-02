/* 51_KhuonNguoiThemMaTaiSan.sql – (28/11/2026) Danh mục khuôn:
   1. Thêm cột người thêm / ngày thêm / người sửa gần nhất / lần sửa gần nhất (dbo.Mold.CreatedBy, CreatedAt, UpdatedBy, UpdatedAt).
      Khuôn đã có từ trước: CreatedBy / CreatedAt để trống (không biết); từ nay web tự ghi.
   2. Mã tài sản (AssetCode) để trống = dùng luôn MÃ KHUÔN: nới cột lên 100 ký tự (mã khuôn dài tới 100) và đặt mã tài sản = mã khuôn (viết HOA)
      cho mọi khuôn đang trống (không đè khuôn đã có mã tài sản; không tạo mã trùng với khuôn khác). Web cũng tự điền khi lưu khuôn để trống mã tài sản.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
SET NOCOUNT ON;
IF COL_LENGTH(N'dbo.Mold', N'CreatedBy') IS NULL ALTER TABLE dbo.Mold ADD CreatedBy nvarchar(50) NULL;
IF COL_LENGTH(N'dbo.Mold', N'CreatedAt') IS NULL ALTER TABLE dbo.Mold ADD CreatedAt datetime2(0) NULL;
IF COL_LENGTH(N'dbo.Mold', N'UpdatedBy') IS NULL ALTER TABLE dbo.Mold ADD UpdatedBy nvarchar(50) NULL;
IF COL_LENGTH(N'dbo.Mold', N'UpdatedAt') IS NULL ALTER TABLE dbo.Mold ADD UpdatedAt datetime2(0) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_Mold_CreatedAt')
    ALTER TABLE dbo.Mold ADD CONSTRAINT DF_Mold_CreatedAt DEFAULT (SYSDATETIME()) FOR CreatedAt;     -- khuôn thêm mới từ nay luôn có ngày thêm
GO
IF COL_LENGTH(N'dbo.Mold', N'AssetCode') IS NOT NULL AND COL_LENGTH(N'dbo.Mold', N'AssetCode') < 200   -- nvarchar(30) = 60 byte
BEGIN
    DECLARE @idx nvarchar(200), @sql nvarchar(max) = N'';
    -- nếu có chỉ mục / ràng buộc trên AssetCode thì bỏ tạm rồi tạo lại sau khi nới
    SELECT @sql = @sql + N'DROP INDEX ' + QUOTENAME(i.name) + N' ON dbo.Mold; ' FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.object_id = OBJECT_ID(N'dbo.Mold') AND c.name = N'AssetCode' AND i.is_primary_key = 0 AND i.is_unique_constraint = 0 AND i.type > 0;
    IF @sql <> N'' EXEC (@sql);
    ALTER TABLE dbo.Mold ALTER COLUMN AssetCode nvarchar(100) NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Mold_AssetCode' AND object_id = OBJECT_ID(N'dbo.Mold'))
        CREATE INDEX IX_Mold_AssetCode ON dbo.Mold (AssetCode);
END
GO
;WITH c AS (
    SELECT MoldId, UPPER(LTRIM(RTRIM(Code))) AS Cd,
           ROW_NUMBER() OVER (PARTITION BY UPPER(LTRIM(RTRIM(Code))) ORDER BY MoldId) AS rn
    FROM dbo.Mold WHERE AssetCode IS NULL AND Code IS NOT NULL AND LTRIM(RTRIM(Code)) <> N''
)
UPDATE m SET AssetCode = c.Cd
FROM dbo.Mold m JOIN c ON c.MoldId = m.MoldId
WHERE c.rn = 1 AND NOT EXISTS (SELECT 1 FROM dbo.Mold o WHERE o.AssetCode = c.Cd AND o.MoldId <> m.MoldId);
PRINT CONCAT(N'Mã tài sản = mã khuôn cho ', @@ROWCOUNT, N' khuôn đang trống');
GO
DECLARE @con int = (SELECT COUNT(*) FROM dbo.Mold WHERE AssetCode IS NULL);
PRINT CONCAT(N'Khuôn chưa có mã tài sản (trùng mã với khuôn khác): ', @con);
PRINT N'51_KhuonNguoiThemMaTaiSan: xong';
GO

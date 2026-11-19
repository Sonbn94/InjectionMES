/* 21_MaTaiSan.sql – (18/11/2026) Quét QR khuôn / máy đúc.
   - dbo.Mold.AssetCode: mã tài sản khuôn in trên tem QR dán ở khuôn (VD R2679BD8). Không trùng, viết HOA, NULL = chưa gán / khuôn không có tem.
   - dbo.MoldCounter.QrVerified: 1 = lúc ghi số đếm đã quét QR trên khuôn và đúng khuôn.
   Máy đúc: QR chứa mã máy (Machine.Code, VD A-01) – không cần cột mới.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
IF COL_LENGTH(N'dbo.Mold', N'AssetCode') IS NULL
    ALTER TABLE dbo.Mold ADD AssetCode nvarchar(30) NULL;
GO
/* Không trùng mã: MesWeb kiểm tra khi lưu (Danh mục, gán QR). Không dùng chỉ mục lọc (filtered index) vì nó bắt
   QUOTED_IDENTIFIER ON cho mọi lệnh sửa dbo.Mold – các script sqlcmd cũ (mặc định OFF) sẽ lỗi. */
IF OBJECT_ID(N'dbo.MoldCounter') IS NOT NULL AND COL_LENGTH(N'dbo.MoldCounter', N'QrVerified') IS NULL
    ALTER TABLE dbo.MoldCounter ADD QrVerified bit NULL;
GO
DECLARE @n int = (SELECT COUNT(*) FROM dbo.Mold WHERE AssetCode IS NOT NULL), @t int = (SELECT COUNT(*) FROM dbo.Mold);
PRINT N'21_MaTaiSan: xong (' + CAST(@n AS nvarchar(10)) + N' / ' + CAST(@t AS nvarchar(10)) + N' khuôn đã có mã tài sản)';
GO

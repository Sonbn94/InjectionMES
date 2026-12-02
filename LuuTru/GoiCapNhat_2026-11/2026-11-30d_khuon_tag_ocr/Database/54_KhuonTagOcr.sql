/* =====================================================================
   InjectionMES – 54_KhuonTagOcr.sql   (30/11/2026)
   Bổ sung 9 thuộc tính theo tem/tag khuôn (Samsung / khách hàng) vào bảng
   dbo.Mold để hỗ trợ thêm mới và cập nhật khuôn bằng chụp ảnh tag khuôn:
     - Material   : vật liệu nhựa (VD: NS3200, PPA+GF50, PC, PA46...)
     - MadeDate   : năm/tháng chế tạo (VD: 2026/11)
     - WeightKg   : trọng lượng khuôn (kg, VD: 936.0)
     - SizeMm     : kích thước khuôn (mm, VD: 400.0 x 550.0 x 575.2)
     - Maker      : nhà chế tạo khuôn (VD: Samsung, DAEGWANG_G&M, P&Q TEC)
     - PartCode   : mã linh kiện / Code No. trên tem (VD: GH61-22733A016)
     - MoldType   : loại khuôn / Type trên tem đời cũ (VD: SMART, OTHERS)
     - EditionCav : chuỗi gốc Edition / Cav. trên tem (VD: #16/1*1*2 (S*F*C))
     - TagPhoto   : đường dẫn tương đối ảnh tag khuôn (MES_Anh\TagKhuon\...)
   Script idempotent (chạy lại nhiều lần không lỗi), tất cả cột NULL để
   tương thích 100% dữ liệu khuôn hiện có.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

IF COL_LENGTH(N'dbo.Mold', N'Material') IS NULL
    ALTER TABLE dbo.Mold ADD Material NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.Mold', N'MadeDate') IS NULL
    ALTER TABLE dbo.Mold ADD MadeDate NVARCHAR(20) NULL;
IF COL_LENGTH(N'dbo.Mold', N'WeightKg') IS NULL
    ALTER TABLE dbo.Mold ADD WeightKg DECIMAL(8,1) NULL;
IF COL_LENGTH(N'dbo.Mold', N'SizeMm') IS NULL
    ALTER TABLE dbo.Mold ADD SizeMm NVARCHAR(60) NULL;
IF COL_LENGTH(N'dbo.Mold', N'Maker') IS NULL
    ALTER TABLE dbo.Mold ADD Maker NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.Mold', N'PartCode') IS NULL
    ALTER TABLE dbo.Mold ADD PartCode NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.Mold', N'MoldType') IS NULL
    ALTER TABLE dbo.Mold ADD MoldType NVARCHAR(50) NULL;
IF COL_LENGTH(N'dbo.Mold', N'EditionCav') IS NULL
    ALTER TABLE dbo.Mold ADD EditionCav NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.Mold', N'TagPhoto') IS NULL
    ALTER TABLE dbo.Mold ADD TagPhoto NVARCHAR(300) NULL;
GO

PRINT N'54_KhuonTagOcr.sql: Đã đảm bảo đủ 9 cột thuộc tính tag khuôn trên dbo.Mold.';
GO

/* =====================================================================
   InjectionMES – 55_GonCotTagKhuon.sql   (30/11/2026)
   Tinh gọn bảng dbo.Mold theo phản hồi xưởng:
     - Bỏ 4 cột không cần thiết: Material (vật liệu nhựa), Maker (nhà chế tạo),
       MoldType (loại khuôn), EditionCav (đã có MoldNo + Cavity).
     - Giữ lại 5 cột mới thiết yếu: MadeDate, WeightKg, SizeMm, PartCode, TagPhoto.
     - Nếu WebSetting 'System' đang trỏ model lỗi ("gemini-3.8-flash" hoặc
       "gemini-2.5-flash"), cập nhật sang "gemini-3-flash-preview".
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

IF COL_LENGTH(N'dbo.Mold', N'Material') IS NOT NULL
    ALTER TABLE dbo.Mold DROP COLUMN Material;
IF COL_LENGTH(N'dbo.Mold', N'Maker') IS NOT NULL
    ALTER TABLE dbo.Mold DROP COLUMN Maker;
IF COL_LENGTH(N'dbo.Mold', N'MoldType') IS NOT NULL
    ALTER TABLE dbo.Mold DROP COLUMN MoldType;
IF COL_LENGTH(N'dbo.Mold', N'EditionCav') IS NOT NULL
    ALTER TABLE dbo.Mold DROP COLUMN EditionCav;
GO

IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
BEGIN
    UPDATE dbo.WebSetting
    SET Value = REPLACE(REPLACE(Value, N'"gemini-3.8-flash"', N'"gemini-3-flash-preview"'), N'"gemini-2.5-flash"', N'"gemini-3-flash-preview"')
    WHERE Name = N'System'
      AND (Value LIKE N'%"gemini-3.8-flash"%' OR Value LIKE N'%"gemini-2.5-flash"%');
END
GO

PRINT N'55_GonCotTagKhuon.sql: Đã tinh gọn cột bảng dbo.Mold và đồng bộ model Gemini.';
GO

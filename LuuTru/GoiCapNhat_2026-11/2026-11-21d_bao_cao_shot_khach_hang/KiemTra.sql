-- Kiểm tra gói 2026-11-21d: cột phần cộng trước bộ đếm + cài đặt báo cáo shot khách hàng
USE MES;
SELECT COL_LENGTH(N'dbo.Mold', N'ShotOffset') AS ShotOffset, COL_LENGTH(N'dbo.Mold', N'ShotOffsetAt') AS ShotOffsetAt;
SELECT Name, Value, UpdatedAt, UpdatedBy FROM dbo.WebSetting WHERE Name = N'ShotReport';
SELECT TOP (20) MoldId, Code, AssetCode, ShotOffset, ShotOffsetAt FROM dbo.Mold WHERE ShotOffset IS NOT NULL ORDER BY ShotOffsetAt DESC;

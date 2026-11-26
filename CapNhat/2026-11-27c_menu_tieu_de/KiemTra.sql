-- Kiểm tra gói 2026-11-27c
USE MES;
SELECT Name, UpdatedAt, UpdatedBy FROM dbo.WebSetting WHERE Name = N'Menu';   -- trống = đang dùng menu mặc định

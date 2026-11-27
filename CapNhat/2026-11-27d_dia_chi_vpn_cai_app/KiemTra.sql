-- Kiểm tra gói 2026-11-27d (không có thay đổi database)
USE MES;
SELECT Name, UpdatedAt FROM dbo.WebSetting WHERE Name = N'System';

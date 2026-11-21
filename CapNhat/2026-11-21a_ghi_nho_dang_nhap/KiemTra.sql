-- Kiểm tra gói 2026-11-21a: bảng ghi nhớ đăng nhập
USE MES;
SELECT CASE WHEN OBJECT_ID(N'dbo.LoginToken') IS NULL THEN N'LỖI: chưa có bảng dbo.LoginToken' ELSE N'OK: có bảng dbo.LoginToken' END AS KetQua;
SELECT COUNT(*) AS SoMayDangGhiNho FROM dbo.LoginToken WHERE ExpiresAt > SYSDATETIME();
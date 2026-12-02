/* 43_VpnTaiKhoan.sql - (27/11/2026) Cờ "Cho dùng VPN" trên tài khoản: truy cập từ ngoài mạng công ty (Tailscale / 4G) chỉ cho tài khoản được tick.
   Tài khoản Quản trị hiện có được tick sẵn; các tài khoản khác mặc định không. Chạy lại nhiều lần không sao. */
USE MES;
GO
IF COL_LENGTH('dbo.AppUser', 'VpnAccess') IS NULL
BEGIN
    ALTER TABLE dbo.AppUser ADD VpnAccess BIT NOT NULL CONSTRAINT DF_AppUser_VpnAccess DEFAULT 0;
    EXEC(N'UPDATE dbo.AppUser SET VpnAccess = 1 WHERE Role = N''Admin''');
END
GO

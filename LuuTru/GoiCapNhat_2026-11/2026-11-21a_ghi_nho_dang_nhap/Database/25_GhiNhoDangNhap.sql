/* 25_GhiNhoDangNhap.sql – (21/11/2026) "Ghi nhớ đăng nhập" trên app MES.
   - dbo.LoginToken: mỗi thiết bị đã tích "Ghi nhớ đăng nhập" = 1 dòng. Chỉ lưu SHA-256 của mã (mã thật chỉ nằm trong
     cookie HttpOnly mes_rem của thiết bị) – lộ bảng này cũng không đăng nhập được. KHÔNG lưu mật khẩu.
   - Hết hạn sau 30 ngày không dùng (ExpiresAt gia hạn mỗi lần tự đăng nhập). Đăng xuất / đổi mật khẩu / quản trị khóa
     tài khoản hoặc đặt lại mật khẩu → xóa dòng tương ứng.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
IF OBJECT_ID(N'dbo.LoginToken') IS NULL
BEGIN
    CREATE TABLE dbo.LoginToken (
        TokenHash  binary(32)     NOT NULL CONSTRAINT PK_LoginToken PRIMARY KEY,
        UserId     int            NOT NULL CONSTRAINT FK_LoginToken_User REFERENCES dbo.AppUser(UserId) ON DELETE CASCADE,
        Client     nvarchar(100)  NULL,              -- địa chỉ máy lúc đăng nhập
        UserAgent  nvarchar(300)  NULL,
        CreatedAt  datetime2(0)   NOT NULL CONSTRAINT DF_LoginToken_CreatedAt DEFAULT (SYSDATETIME()),
        LastUsed   datetime2(0)   NOT NULL CONSTRAINT DF_LoginToken_LastUsed DEFAULT (SYSDATETIME()),
        ExpiresAt  datetime2(0)   NOT NULL
    );
    CREATE INDEX IX_LoginToken_User ON dbo.LoginToken (UserId);
END
GO
-- Tài khoản SQL của web (MesWeb.exe.config: mes_app)
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.LoginToken TO mes_app;
GO
PRINT N'25_GhiNhoDangNhap: bảng dbo.LoginToken sẵn sàng.';
GO

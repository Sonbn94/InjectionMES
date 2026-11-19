/* 19_PhanQuyen.sql – (18/11/2026) Bảng cấu hình web: phân quyền theo chức năng + bật/tắt chức năng.
   MesWeb đọc dòng Name = 'Access' (JSON). Chưa có dòng => quyền mặc định như cũ. Chạy lại nhiều lần không sao. */
USE MES;
GO
IF OBJECT_ID(N'dbo.WebSetting') IS NULL
BEGIN
    CREATE TABLE dbo.WebSetting (
        Name      nvarchar(64)  NOT NULL CONSTRAINT PK_WebSetting PRIMARY KEY,
        Value     nvarchar(max) NULL,
        UpdatedAt datetime2(0)  NOT NULL CONSTRAINT DF_WebSetting_UpdatedAt DEFAULT SYSDATETIME(),
        UpdatedBy nvarchar(64)  NULL
    );
    PRINT N'19_PhanQuyen: đã tạo bảng dbo.WebSetting';
END
ELSE PRINT N'19_PhanQuyen: bảng dbo.WebSetting đã có';
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.WebSetting TO mes_app;
GO

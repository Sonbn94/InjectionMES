/* 41_SaoLuuWeb.sql – (26/11/2026) Trang "Sao lưu dữ liệu" trên web (TaiLieu\PHUONG_AN_SAO_LUU_CLOUD.md).
   - dbo.BackupRun: mỗi lần sao lưu / thử kết nối / khôi phục thử 1 dòng (MesWeb ghi; giữ 2 năm – MesWeb tự dọn).
   - Cài đặt ở dbo.WebSetting dòng 'Backup' (JSON; mật khẩu mã hóa DPAPI của máy server – không đọc được ở máy khác).
   Lệnh BACKUP / RESTORE do MesWeb chạy bằng tài khoản dịch vụ (Windows – NT AUTHORITY\SYSTEM), không dùng mes_app.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
IF OBJECT_ID(N'dbo.BackupRun') IS NULL
BEGIN
    CREATE TABLE dbo.BackupRun (
        Id          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_BackupRun PRIMARY KEY,
        StartAt     datetime2(0)   NOT NULL CONSTRAINT DF_BackupRun_Start DEFAULT SYSDATETIME(),
        EndAt       datetime2(0)   NULL,
        Kind        nvarchar(10)   NOT NULL,          -- Auto / Manual / Test / Restore
        UserName    nvarchar(50)   NULL,
        BakFile     nvarchar(260)  NULL,
        BakMB       decimal(9,1)   NULL,
        ZipFile     nvarchar(260)  NULL,
        ZipMB       decimal(9,1)   NULL,
        PasswordNo  int            NULL,              -- số thứ tự mật khẩu mã hóa (không lưu mật khẩu)
        LocalOk     bit            NULL,
        CopyOk      bit            NULL,
        CloudOk     bit            NULL,
        CloudType   nvarchar(20)   NULL,
        CloudPath   nvarchar(400)  NULL,
        Note        nvarchar(1000) NULL,
        Error       nvarchar(1000) NULL
    );
    CREATE INDEX IX_BackupRun_Start ON dbo.BackupRun (StartAt);
END
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.BackupRun TO mes_app;
GO

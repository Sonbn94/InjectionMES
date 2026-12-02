/* 49_BaoLoi.sql – (27/11/2026) Báo lỗi / góp ý trên web: người dùng báo lỗi giao diện, lỗi logic…; Quản trị xác nhận (Duyệt / Từ chối)
   rồi mới đưa cho Claude sửa. Duyệt → máy chủ xuất file BaoLoi\DaDuyet\BL-<Id>.md (+ ảnh) để Claude đọc và xử lý.
   Trạng thái: Moi (chờ Quản trị) → DaDuyet (cho Claude sửa) → DangSua → DaSua; hoặc TuChoi. Chạy lại nhiều lần không sao. */
USE MES;
GO
IF OBJECT_ID(N'dbo.BugReport') IS NULL
    CREATE TABLE dbo.BugReport (
        Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_BugReport PRIMARY KEY,
        CreatedAt  datetime2(0)  NOT NULL CONSTRAINT DF_BugReport_Created DEFAULT (SYSDATETIME()),
        CreatedBy  nvarchar(50)  NOT NULL,
        FullName   nvarchar(100) NULL,
        Kind       nvarchar(20)  NOT NULL CONSTRAINT DF_BugReport_Kind DEFAULT (N'ui'),      -- ui | logic | data | other
        Title      nvarchar(200) NOT NULL,
        Detail     nvarchar(2000) NULL,
        PageId     nvarchar(40)  NULL,                                                       -- trang gặp lỗi (id trang web)
        Device     nvarchar(300) NULL,                                                       -- trình duyệt / thiết bị (User-Agent) + cỡ màn hình
        PhotoFile  nvarchar(300) NULL,                                                       -- ảnh chụp màn hình (PhotoStore mục BaoLoi)
        Status     nvarchar(12)  NOT NULL CONSTRAINT DF_BugReport_Status DEFAULT (N'Moi'),
        AdminNote  nvarchar(1000) NULL,
        ReviewedBy nvarchar(50)  NULL,
        ReviewedAt datetime2(0)  NULL,
        DoneAt     datetime2(0)  NULL,
        DoneNote   nvarchar(1000) NULL,                                                      -- Claude / Quản trị ghi cách đã sửa
        CONSTRAINT CK_BugReport_Status CHECK (Status IN (N'Moi', N'DaDuyet', N'DangSua', N'DaSua', N'TuChoi'))
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BugReport_Status' AND object_id = OBJECT_ID(N'dbo.BugReport'))
    CREATE INDEX IX_BugReport_Status ON dbo.BugReport (Status, CreatedAt DESC);
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.BugReport TO mes_app;
GO
PRINT N'49_BaoLoi: xong';
GO

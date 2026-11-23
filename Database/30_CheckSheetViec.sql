/* 30_CheckSheetViec.sql – (24/11/2026) Việc cần xử lý từ check sheet: mục NG tự tạo 1 việc, giao người, theo dõi tới khi xử lý xong (kèm ảnh sau).
   - dbo.CsAction: Status = New | Doing | Done | Cancel. Mỗi (phiếu, cột, hạng mục) chỉ có 1 việc đang mở (New / Doing).
   - PhotoBefore = ảnh NG lúc phát hiện, PhotoAfter = ảnh sau xử lý (đều là dòng dbo.CsPhoto; ảnh sau có SlotKey = 'ACT').
   Chạy lại nhiều lần không sao. */
USE MES;
GO
SET QUOTED_IDENTIFIER ON;
GO
IF OBJECT_ID(N'dbo.CsAction') IS NULL
BEGIN
    CREATE TABLE dbo.CsAction (
        Id          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CsAction PRIMARY KEY,
        CreatedAt   datetime2(0)   NOT NULL CONSTRAINT DF_CsAction_CreatedAt DEFAULT (SYSDATETIME()),
        CreatedBy   nvarchar(50)   NULL,
        TemplateId  int            NOT NULL CONSTRAINT FK_CsAction_Template REFERENCES dbo.CsTemplate(Id),
        SheetId     int            NOT NULL CONSTRAINT FK_CsAction_Sheet REFERENCES dbo.CsSheet(Id),
        SlotKey     varchar(20)    NOT NULL,
        ItemKey     varchar(20)    NOT NULL,
        MachineId   int            NULL,
        TargetLabel nvarchar(150)  NOT NULL,
        Title       nvarchar(300)  NOT NULL,
        Detail      nvarchar(500)  NULL,
        Status      varchar(10)    NOT NULL CONSTRAINT DF_CsAction_Status DEFAULT ('New'),
        AssignedTo  nvarchar(50)   NULL,
        DueAt       datetime2(0)   NULL,
        StartedAt   datetime2(0)   NULL,
        DoneAt      datetime2(0)   NULL,
        DoneBy      nvarchar(50)   NULL,
        DoneNote    nvarchar(500)  NULL,
        PhotoBefore int            NULL,
        PhotoAfter  int            NULL,
        CONSTRAINT CK_CsAction_Status CHECK (Status IN ('New','Doing','Done','Cancel'))
    );
    CREATE INDEX IX_CsAction_Status ON dbo.CsAction (Status, MachineId);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_CsAction_Open' AND object_id = OBJECT_ID(N'dbo.CsAction'))
    CREATE UNIQUE INDEX UX_CsAction_Open ON dbo.CsAction (SheetId, SlotKey, ItemKey) WHERE Status IN ('New', 'Doing');
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CsAction TO mes_app;
GO
PRINT N'30_CheckSheetViec: xong';
GO

/* 28_CheckSheet.sql – (23/11/2026) Check sheet điện tử: mẫu tùy chỉnh, phiếu, kết quả, ảnh, lịch sử (specs\002-electronic-checksheet).
   - CsTemplate: loại check sheet (tên, mã tài liệu, loại đối tượng, vai trò điền / xác nhận, bật / tắt).
   - CsTemplateVer: phiên bản bất biến của mẫu (JSON cột + hạng mục). Sửa mẫu = thêm phiên bản mới.
   - CsSheet: phiếu = mẫu × đối tượng × ngày làm việc (giữ phiên bản lúc tạo).
   - CsSlot: một cột của phiếu (người điền, giờ, bù, không áp dụng, người xác nhận / khóa).
   - CsResult: một ô (hạng mục × cột). CsPhoto: ảnh của ô (lưu file ngoài DB). CsHistory: lịch sử sửa / mở khóa.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
IF OBJECT_ID(N'dbo.CsTemplate') IS NULL
BEGIN
    CREATE TABLE dbo.CsTemplate (
        Id           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CsTemplate PRIMARY KEY,
        Code         varchar(30)    NOT NULL,
        Name         nvarchar(120)  NOT NULL,
        DocCode      nvarchar(60)   NULL,
        TargetKind   varchar(10)    NOT NULL CONSTRAINT DF_CsTemplate_Kind DEFAULT ('Machine'),   -- Machine | Mold | Line | Other
        TargetList   nvarchar(2000) NULL,                 -- JSON: mảng id máy (Machine) hoặc mảng tên (Line / Other); rỗng = tất cả máy
        FillRole     varchar(12)    NOT NULL CONSTRAINT DF_CsTemplate_Fill DEFAULT ('Supervisor'),
        ConfirmRole  varchar(12)    NOT NULL CONSTRAINT DF_CsTemplate_Confirm DEFAULT ('Engineer'),
        Active       bit            NOT NULL CONSTRAINT DF_CsTemplate_Active DEFAULT (1),
        CurrentVerId int            NULL,
        Sort         int            NOT NULL CONSTRAINT DF_CsTemplate_Sort DEFAULT (100),
        CreatedAt    datetime2(0)   NOT NULL CONSTRAINT DF_CsTemplate_CreatedAt DEFAULT (SYSDATETIME()),
        CreatedBy    nvarchar(50)   NULL,
        CONSTRAINT UQ_CsTemplate_Code UNIQUE (Code),
        CONSTRAINT CK_CsTemplate_Kind CHECK (TargetKind IN ('Machine','Mold','Line','Other'))
    );
END
GO
IF OBJECT_ID(N'dbo.CsTemplateVer') IS NULL
BEGIN
    CREATE TABLE dbo.CsTemplateVer (
        Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CsTemplateVer PRIMARY KEY,
        TemplateId int            NOT NULL CONSTRAINT FK_CsTemplateVer_Template REFERENCES dbo.CsTemplate(Id),
        Ver        int            NOT NULL,
        Definition nvarchar(max)  NOT NULL,
        CreatedAt  datetime2(0)   NOT NULL CONSTRAINT DF_CsTemplateVer_CreatedAt DEFAULT (SYSDATETIME()),
        CreatedBy  nvarchar(50)   NULL,
        CONSTRAINT UQ_CsTemplateVer UNIQUE (TemplateId, Ver)
    );
END
GO
IF OBJECT_ID(N'dbo.CsSheet') IS NULL
BEGIN
    CREATE TABLE dbo.CsSheet (
        Id          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CsSheet PRIMARY KEY,
        TemplateId  int            NOT NULL CONSTRAINT FK_CsSheet_Template REFERENCES dbo.CsTemplate(Id),
        VerId       int            NOT NULL CONSTRAINT FK_CsSheet_Ver REFERENCES dbo.CsTemplateVer(Id),
        TargetKey   nvarchar(100)  NOT NULL,              -- M3 / K184 / L:Line 1
        TargetId    int            NULL,                  -- MachineId hoặc MoldId
        TargetLabel nvarchar(150)  NOT NULL,              -- tên tại thời điểm điền
        WorkDate    date           NOT NULL,
        CreatedAt   datetime2(0)   NOT NULL CONSTRAINT DF_CsSheet_CreatedAt DEFAULT (SYSDATETIME()),
        CreatedBy   nvarchar(50)   NULL,
        CONSTRAINT UQ_CsSheet UNIQUE (TemplateId, TargetKey, WorkDate)
    );
    CREATE INDEX IX_CsSheet_Date ON dbo.CsSheet (WorkDate, TemplateId);
END
GO
IF OBJECT_ID(N'dbo.CsSlot') IS NULL
BEGIN
    CREATE TABLE dbo.CsSlot (
        SheetId       int           NOT NULL CONSTRAINT FK_CsSlot_Sheet REFERENCES dbo.CsSheet(Id) ON DELETE CASCADE,
        SlotKey       varchar(20)   NOT NULL,
        FilledBy      nvarchar(50)  NULL,
        FilledAt      datetime2(3)  NOT NULL CONSTRAINT DF_CsSlot_FilledAt DEFAULT (SYSDATETIME()),
        IsLate        bit           NOT NULL CONSTRAINT DF_CsSlot_Late DEFAULT (0),
        LateReason    nvarchar(200) NULL,
        NotApplicable bit           NOT NULL CONSTRAINT DF_CsSlot_Na DEFAULT (0),
        NaReason      nvarchar(200) NULL,
        ConfirmedBy   nvarchar(50)  NULL,
        ConfirmedAt   datetime2(0)  NULL,
        CONSTRAINT PK_CsSlot PRIMARY KEY (SheetId, SlotKey)
    );
END
GO
IF OBJECT_ID(N'dbo.CsResult') IS NULL
BEGIN
    CREATE TABLE dbo.CsResult (
        Id        int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CsResult PRIMARY KEY,
        SheetId   int            NOT NULL CONSTRAINT FK_CsResult_Sheet REFERENCES dbo.CsSheet(Id) ON DELETE CASCADE,
        SlotKey   varchar(20)    NOT NULL,
        ItemKey   varchar(20)    NOT NULL,
        Symbol    nvarchar(10)   NULL,
        NumValue  float          NULL,
        TextValue nvarchar(300)  NULL,
        Status    varchar(5)     NOT NULL CONSTRAINT DF_CsResult_Status DEFAULT ('OK'),     -- OK | NG
        Note      nvarchar(300)  NULL,
        FilledBy  nvarchar(50)   NULL,
        FilledAt  datetime2(3)   NOT NULL CONSTRAINT DF_CsResult_FilledAt DEFAULT (SYSDATETIME()),
        CONSTRAINT UQ_CsResult UNIQUE (SheetId, SlotKey, ItemKey)
    );
END
GO
IF OBJECT_ID(N'dbo.CsPhoto') IS NULL
BEGIN
    CREATE TABLE dbo.CsPhoto (
        Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CsPhoto PRIMARY KEY,
        SheetId    int           NOT NULL CONSTRAINT FK_CsPhoto_Sheet REFERENCES dbo.CsSheet(Id) ON DELETE CASCADE,
        SlotKey    varchar(20)   NOT NULL,
        ItemKey    varchar(20)   NOT NULL,
        FileName   nvarchar(200) NOT NULL,
        UploadedBy nvarchar(50)  NULL,
        UploadedAt datetime2(0)  NOT NULL CONSTRAINT DF_CsPhoto_At DEFAULT (SYSDATETIME()),
        Attached   bit           NOT NULL CONSTRAINT DF_CsPhoto_Attached DEFAULT (0)          -- 0 = ảnh chờ (chưa lưu cột)
    );
    CREATE INDEX IX_CsPhoto_Slot ON dbo.CsPhoto (SheetId, SlotKey, ItemKey);
END
GO
IF OBJECT_ID(N'dbo.CsHistory') IS NULL
BEGIN
    CREATE TABLE dbo.CsHistory (
        Id       bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_CsHistory PRIMARY KEY,
        At       datetime2(0)  NOT NULL CONSTRAINT DF_CsHistory_At DEFAULT (SYSDATETIME()),
        ByUser   nvarchar(50)  NULL,
        Action   varchar(12)   NOT NULL,                   -- Edit | Confirm | Unlock | NA | Template
        SheetId  int           NULL,
        SlotKey  varchar(20)   NULL,
        ItemKey  varchar(20)   NULL,
        OldValue nvarchar(300) NULL,
        NewValue nvarchar(300) NULL,
        Reason   nvarchar(200) NULL
    );
    CREATE INDEX IX_CsHistory_Sheet ON dbo.CsHistory (SheetId, At);
END
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CsTemplate TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CsTemplateVer TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CsSheet TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CsSlot TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CsResult TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CsPhoto TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CsHistory TO mes_app;
END
GO
PRINT N'28_CheckSheet: xong';
GO

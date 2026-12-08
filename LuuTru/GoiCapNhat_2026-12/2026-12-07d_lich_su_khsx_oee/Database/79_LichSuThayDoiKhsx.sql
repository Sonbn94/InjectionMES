-- =============================================================================
-- 79_LichSuThayDoiKhsx.sql  (07/12/2026)
-- Luu lich su cac dot thay doi file KHSX (sheet Lenh SX & PO tuan) de thong ke
-- do on dinh ke hoach (bao truoc / doi gap / doi trong ca / hoi to) va phan ung
-- cua san xuat (da chay luc doi vs thuc te cuoi ca, dap ung kip / chay lo).
-- Idempotent: chay nhieu lan an toan. UTF-8.
-- =============================================================================
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.PlanRevision', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanRevision (
        RevisionId     bigint        IDENTITY(1,1) NOT NULL CONSTRAINT PK_PlanRevision PRIMARY KEY,
        DetectedAt     datetime2(0)  NOT NULL CONSTRAINT DF_PlanRevision_DetectedAt DEFAULT (SYSDATETIME()),
        SourceName     nvarchar(260) NULL,
        MinDate        date          NULL,
        MaxDate        date          NULL,
        AddedCount     int           NOT NULL CONSTRAINT DF_PlanRevision_Add DEFAULT (0),
        RemovedCount   int           NOT NULL CONSTRAINT DF_PlanRevision_Rem DEFAULT (0),
        IncreasedCount int           NOT NULL CONSTRAINT DF_PlanRevision_Inc DEFAULT (0),
        DecreasedCount int           NOT NULL CONSTRAINT DF_PlanRevision_Dec DEFAULT (0),
        PoChangedCount int           NOT NULL CONSTRAINT DF_PlanRevision_Po  DEFAULT (0),
        NetDeltaQty    bigint        NOT NULL CONSTRAINT DF_PlanRevision_Net DEFAULT (0),
        Note           nvarchar(400) NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PlanRevision') AND name = N'IX_PlanRevision_DetectedAt')
    CREATE INDEX IX_PlanRevision_DetectedAt ON dbo.PlanRevision (DetectedAt DESC);
GO

IF OBJECT_ID(N'dbo.PlanShiftChange', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanShiftChange (
        ChangeId         bigint        IDENTITY(1,1) NOT NULL CONSTRAINT PK_PlanShiftChange PRIMARY KEY,
        RevisionId       bigint        NOT NULL CONSTRAINT FK_PlanShiftChange_Rev REFERENCES dbo.PlanRevision(RevisionId) ON DELETE CASCADE,
        ChangedAt        datetime2(0)  NOT NULL CONSTRAINT DF_PlanShiftChange_ChangedAt DEFAULT (SYSDATETIME()),
        ShiftDate        date          NOT NULL,
        ShiftId          int           NOT NULL,
        ItemCode         nvarchar(60)  NOT NULL,
        Vendor           nvarchar(80)  NULL,
        Model            nvarchar(100) NULL,
        Item             nvarchar(160) NULL,
        Color            nvarchar(60)  NULL,
        ChangeType       varchar(16)   NOT NULL,  -- 'ADD','REMOVE','INCREASE','DECREASE','PO_CHANGE'
        OldQty           int           NOT NULL CONSTRAINT DF_PlanShiftChange_Old DEFAULT (0),
        NewQty           int           NOT NULL CONSTRAINT DF_PlanShiftChange_New DEFAULT (0),
        DeltaQty         int           NOT NULL CONSTRAINT DF_PlanShiftChange_Delta DEFAULT (0),
        LeadTimeHours    decimal(9,1)  NULL,      -- (ShiftStart - ChangedAt) tinh bang gio; <0 = sua trong ca hoac hoi to
        ProducedAtChange bigint        NULL,      -- San luong thuc te cua ma do tinh toi luc phat hien doi KHSX
        CONSTRAINT CK_PlanShiftChange_Type CHECK (ChangeType IN ('ADD','REMOVE','INCREASE','DECREASE','PO_CHANGE'))
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PlanShiftChange') AND name = N'IX_PlanShiftChange_DateShift')
    CREATE INDEX IX_PlanShiftChange_DateShift ON dbo.PlanShiftChange (ShiftDate, ShiftId, ItemCode) INCLUDE (RevisionId, ChangedAt, ChangeType, OldQty, NewQty, DeltaQty);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PlanShiftChange') AND name = N'IX_PlanShiftChange_Rev')
    CREATE INDEX IX_PlanShiftChange_Rev ON dbo.PlanShiftChange (RevisionId, ShiftDate, ShiftId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PlanShiftChange') AND name = N'IX_PlanShiftChange_ChangedAt')
    CREATE INDEX IX_PlanShiftChange_ChangedAt ON dbo.PlanShiftChange (ChangedAt DESC);
GO

-- Cap quyen cho mes_app va mes_grafana (neu ton tai)
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PlanRevision TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PlanShiftChange TO mes_app;
END
GO

IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.PlanRevision TO mes_grafana;
    GRANT SELECT ON dbo.PlanShiftChange TO mes_grafana;
END
GO

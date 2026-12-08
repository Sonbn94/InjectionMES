/* =====================================================================
   InjectionMES – 85_AgentHoiDap.sql   (07/12/2026)
   Hạ tầng SQL cho tính năng Hỏi đáp Trợ lý AI MES:
     1. Bảng dbo.AgentChat lưu câu hỏi / trả lời theo ThreadId & UserName.
     2. Cập nhật dbo.usp_AgentCleanup dọn AgentChat > 90 ngày.
     3. 6 View Read-Only (vw_Agent*) phục vụ tra cứu OEE, lỗi đúc, KHSX, bộ đếm khuôn.
     4. Cấp quyền GRANT tối thiểu cho mes_app và mes_agent_ro.
   Script idempotent (chạy lại nhiều lần an toàn). UTF-8 có BOM.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ---------------------------------------------------------------------
   1. Bảng dbo.AgentChat
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.AgentChat', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AgentChat (
        Id          bigint           IDENTITY(1,1) NOT NULL CONSTRAINT PK_AgentChat PRIMARY KEY,
        ThreadId    uniqueidentifier NOT NULL,
        UserName    nvarchar(100)    NOT NULL,
        UserRole    varchar(20)      NULL,
        Question    nvarchar(2000)   NOT NULL,
        PageCtx     nvarchar(200)    NULL,
        Answer      nvarchar(max)    NULL,
        Status      varchar(12)      NOT NULL CONSTRAINT DF_AgentChat_Status DEFAULT ('PENDING'),
        ErrorText   nvarchar(500)    NULL,
        TokensIn    int              NULL,
        TokensOut   int              NULL,
        RetryCount  tinyint          NOT NULL CONSTRAINT DF_AgentChat_Retry DEFAULT (0),
        LockedUntil datetime2(0)     NULL,
        CreatedAt   datetime2(0)     NOT NULL CONSTRAINT DF_AgentChat_Created DEFAULT (SYSDATETIME()),
        AnsweredAt  datetime2(0)     NULL,
        CONSTRAINT CK_AgentChat_Status CHECK (Status IN ('PENDING','RUNNING','DONE','ERROR'))
    );
END
GO
IF COL_LENGTH(N'dbo.AgentChat', N'RetryCount') IS NULL
    ALTER TABLE dbo.AgentChat ADD RetryCount tinyint NOT NULL CONSTRAINT DF_AgentChat_Retry DEFAULT (0);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AgentChat') AND name = N'IX_AgentChat_Pending')
    CREATE INDEX IX_AgentChat_Pending ON dbo.AgentChat (Status, CreatedAt);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AgentChat') AND name = N'IX_AgentChat_User')
    CREATE INDEX IX_AgentChat_User ON dbo.AgentChat (UserName, CreatedAt DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.AgentChat') AND name = N'IX_AgentChat_Thread')
    CREATE INDEX IX_AgentChat_Thread ON dbo.AgentChat (ThreadId, Id);
GO

/* ---------------------------------------------------------------------
   2. Cập nhật dbo.usp_AgentCleanup (thêm dọn AgentChat quá hạn)
   --------------------------------------------------------------------- */
CREATE OR ALTER PROCEDURE dbo.usp_AgentCleanup
    @KeepDays int = 90
AS
BEGIN
    SET NOCOUNT ON;
    IF @KeepDays < 7 SET @KeepDays = 7;
    DECLARE @cut datetime2(0) = DATEADD(day, -@KeepDays, SYSDATETIME());

    DELETE FROM dbo.AgentEventInbox
    WHERE Status IN ('DONE','SKIPPED','ERROR') AND CreatedAt < @cut;

    DELETE FROM dbo.AgentTimer
    WHERE Status IN ('FIRED','CANCELLED') AND CreatedAt < @cut;

    DELETE FROM dbo.AgentOutbox
    WHERE Status IN ('ACK','COPIED','DISMISSED','RESOLVED') AND CreatedAt < @cut;

    DELETE FROM dbo.AgentChat
    WHERE Status IN ('DONE','ERROR') AND CreatedAt < @cut;
END
GO

/* ---------------------------------------------------------------------
   3. 6 View Read-Only mới cho Agent hỏi đáp
   --------------------------------------------------------------------- */

/* 3.1. OEE & sản lượng theo ca/ngày */
CREATE OR ALTER VIEW dbo.vw_AgentOeeDaily AS
SELECT
    ShiftDate,
    ShiftId,
    ShiftName,
    MachineCode,
    Area,
    Shots,
    TotalParts,
    RejectParts,
    PlannedSec,
    RunSec,
    AlarmSec,
    OfflineSec,
    Availability,
    Performance,
    Quality,
    OEE
FROM dbo.vw_OeeShift;
GO

/* 3.2. Lỗi đúc & phế khởi động theo ngày/ca/máy/khuôn */
CREATE OR ALTER VIEW dbo.vw_AgentRejectDaily AS
SELECT
    r.ShiftDate,
    r.ShiftId,
    m.Code AS MachineCode,
    md.Code AS MoldCode,
    r.Kind,
    r.DefectType,
    r.Qty
FROM dbo.Reject r
JOIN dbo.Machine m ON m.MachineId = r.MachineId
LEFT JOIN dbo.Mold md ON md.MoldId = r.MoldId;
GO

/* 3.3. Tiến độ kế hoạch / lệnh sản xuất */
CREATE OR ALTER VIEW dbo.vw_AgentPlanProgress AS
SELECT
    PlanCode,
    ItemCode,
    ItemName,
    MachineCode,
    PlanQty,
    StartDate,
    DueDate,
    Status,
    Produced,
    MachinesRunning,
    Parts2h
FROM dbo.vw_PlanProgress;
GO

/* 3.4. Tiến độ KHSX ca & PO tuần hiện tại */
CREATE OR ALTER VIEW dbo.vw_AgentPlanNow AS
SELECT
    ItemCode,
    ShiftDate,
    ShiftId,
    ShiftPlan,
    ShiftProduced,
    WeekStart,
    WeekProduced,
    PoWeek,
    ShiftFrac,
    WeekFrac,
    UpdatedAt
FROM dbo.PlanNowSnap;
GO

/* 3.5. Tình trạng bộ đếm shot & bảo trì khuôn */
CREATE OR ALTER VIEW dbo.vw_AgentMoldCounter AS
SELECT
    s.Code,
    s.Model,
    s.Item,
    s.ProductName,
    s.Cavity,
    s.Active,
    s.NoCounter,
    s.MaintIntervalShots,
    s.EstValue,
    s.ShotsSinceMaint,
    s.MaintPct,
    s.MaintLevel,
    m.Code AS MountedMachineCode,
    s.MountedSince
FROM dbo.vw_MoldShotStatus s
LEFT JOIN dbo.Machine m ON m.MachineId = s.MountedMachineId;
GO

/* 3.6. Khuôn & mã hàng đang chạy trên từng máy */
CREATE OR ALTER VIEW dbo.vw_AgentMoldOnMachine AS
SELECT
    o.MachineCode,
    o.MoldCode,
    o.ProductName,
    o.MoldModel,
    o.MoldItem,
    o.MoldStart,
    COALESCE(ir.ItemCode, o.MoldItem) AS ItemCode,
    ir.ItemCode AS DeclaredItemCode,
    o.ItemShots
FROM dbo.vw_MachineOverview o
OUTER APPLY (
    SELECT TOP (1) r.ItemCode
    FROM dbo.MachineItemRun r
    WHERE r.MachineId = o.MachineId
      AND r.StartTime <= SYSDATETIME()
      AND (o.MoldStart IS NULL OR r.StartTime >= o.MoldStart)
    ORDER BY r.StartTime DESC, r.Id DESC
) ir;
GO

/* ---------------------------------------------------------------------
   4. Cấp quyền GRANT tối thiểu
   --------------------------------------------------------------------- */
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE ON dbo.AgentChat TO mes_app;
    GRANT SELECT ON dbo.vw_AgentOeeDaily TO mes_app;
    GRANT SELECT ON dbo.vw_AgentRejectDaily TO mes_app;
    GRANT SELECT ON dbo.vw_AgentPlanProgress TO mes_app;
    GRANT SELECT ON dbo.vw_AgentPlanNow TO mes_app;
    GRANT SELECT ON dbo.vw_AgentMoldCounter TO mes_app;
    GRANT SELECT ON dbo.vw_AgentMoldOnMachine TO mes_app;
END
GO

IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE ON dbo.AgentChat TO mes_agent_ro;
    GRANT EXECUTE ON dbo.usp_AgentCleanup TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentOeeDaily TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentRejectDaily TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentPlanProgress TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentPlanNow TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentMoldCounter TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_AgentMoldOnMachine TO mes_agent_ro;
END
GO

PRINT N'85_AgentHoiDap: xong';
GO

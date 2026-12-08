/* =====================================================================
   InjectionMES – 87_ToKip.sql   (08/12/2026)
   Pha 1 – Tổ / kíp (Crew) + Nhân viên + Lịch chuyển ca:
     1. Bảng dbo.Crew, dbo.Employee, dbo.CrewRoster.
     2. Inline TVF dbo.fn_CrewOfShift(@ShiftDate, @ShiftId) tính tổ theo lịch
        và tự đảo ca mỗi crewRotateDays ngày sau dòng lịch cuối cùng.
     3. View dbo.vw_OeeShiftCrew: mọi cột dbo.OeeShift + CrewCode, CrewName.
     4. Cấp quyền GRANT cho mes_app và mes_grafana.
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
SET QUOTED_IDENTIFIER ON;   -- bắt buộc cho filtered index UX_Employee_UserName (trình cài không dùng sqlcmd -I)
SET ANSI_NULLS ON;
SET NOCOUNT ON;
GO

/* ---------------------------------------------------------------------
   1. Bảng dbo.Crew – danh mục tổ / kíp
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.Crew', N'U') IS NULL
CREATE TABLE dbo.Crew (
    Code      varchar(10)   NOT NULL CONSTRAINT PK_Crew PRIMARY KEY,
    Name      nvarchar(50)  NOT NULL,
    SortOrder int           NOT NULL CONSTRAINT DF_Crew_Sort DEFAULT (0),
    Active    bit           NOT NULL CONSTRAINT DF_Crew_Active DEFAULT (1),
    Note      nvarchar(200) NULL
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Crew_Name' AND object_id = OBJECT_ID(N'dbo.Crew'))
    CREATE UNIQUE INDEX UX_Crew_Name ON dbo.Crew (Name);
GO

/* ---------------------------------------------------------------------
   2. Bảng dbo.Employee – danh mục nhân viên (tài khoản MES có thể tạo sau)
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.Employee', N'U') IS NULL
CREATE TABLE dbo.Employee (
    EmpCode   varchar(20)   NOT NULL CONSTRAINT PK_Employee PRIMARY KEY,
    FullName  nvarchar(100) NOT NULL,
    CrewCode  varchar(10)   NULL CONSTRAINT FK_Employee_Crew FOREIGN KEY REFERENCES dbo.Crew(Code),
    IsLeader  bit           NOT NULL CONSTRAINT DF_Employee_Leader DEFAULT (0),
    UserName  nvarchar(50)  NULL,
    Active    bit           NOT NULL CONSTRAINT DF_Employee_Active DEFAULT (1),
    Note      nvarchar(200) NULL
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Employee_UserName' AND object_id = OBJECT_ID(N'dbo.Employee'))
    CREATE UNIQUE INDEX UX_Employee_UserName ON dbo.Employee (UserName) WHERE UserName IS NOT NULL;
GO

/* ---------------------------------------------------------------------
   3. Bảng dbo.CrewRoster – lịch chuyển ca ngày / đêm
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.CrewRoster', N'U') IS NULL
CREATE TABLE dbo.CrewRoster (
    Id        int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_CrewRoster PRIMARY KEY,
    FromDate  date          NOT NULL,
    DayCrew   varchar(10)   NOT NULL CONSTRAINT FK_CrewRoster_DayCrew   FOREIGN KEY REFERENCES dbo.Crew(Code),
    NightCrew varchar(10)   NOT NULL CONSTRAINT FK_CrewRoster_NightCrew FOREIGN KEY REFERENCES dbo.Crew(Code),
    Note      nvarchar(200) NULL,
    UpdatedBy nvarchar(50)  NULL,
    UpdatedAt datetime2(0)  NOT NULL CONSTRAINT DF_CrewRoster_Upd DEFAULT (SYSDATETIME()),
    CONSTRAINT CK_CrewRoster_Diff CHECK (DayCrew <> NightCrew)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_CrewRoster_FromDate' AND object_id = OBJECT_ID(N'dbo.CrewRoster'))
    CREATE UNIQUE INDEX UX_CrewRoster_FromDate ON dbo.CrewRoster (FromDate);
GO

/* ---------------------------------------------------------------------
   4. dbo.fn_CrewOfShift – tính tổ làm việc của 1 ca (ShiftDate, ShiftId)
   --------------------------------------------------------------------- */
CREATE OR ALTER FUNCTION dbo.fn_CrewOfShift(@ShiftDate date, @ShiftId int)
RETURNS TABLE
AS
RETURN
(
    SELECT CASE
               WHEN (CASE WHEN s.EndTime > s.StartTime THEN 1 ELSE 0 END)
                    <> (CASE WHEN cfg.N > 0
                                  AND NOT EXISTS (SELECT 1 FROM dbo.CrewRoster nx WHERE nx.FromDate > r.FromDate)
                             THEN (DATEDIFF(day, r.FromDate, @ShiftDate) / cfg.N) % 2
                             ELSE 0 END)
               THEN r.DayCrew
               ELSE r.NightCrew
           END AS CrewCode
    FROM (
        SELECT TOP (1) cr.FromDate, cr.DayCrew, cr.NightCrew
        FROM dbo.CrewRoster cr
        WHERE cr.FromDate <= @ShiftDate
        ORDER BY cr.FromDate DESC
    ) r
    CROSS APPLY (
        SELECT ISNULL(TRY_CAST((
            SELECT TOP (1) CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.crewRotateDays') END
            FROM dbo.WebSetting WHERE Name = N'System'
        ) AS int), 14) AS N
    ) cfg
    JOIN dbo.Shift s ON s.ShiftId = @ShiftId
);
GO

/* ---------------------------------------------------------------------
   5. dbo.vw_OeeShiftCrew – OeeShift kèm tổ / kíp tính động
   --------------------------------------------------------------------- */
CREATE OR ALTER VIEW dbo.vw_OeeShiftCrew
AS
SELECT o.*, fn.CrewCode, c.Name AS CrewName
FROM dbo.OeeShift o
OUTER APPLY dbo.fn_CrewOfShift(o.ShiftDate, o.ShiftId) fn
LEFT JOIN dbo.Crew c ON c.Code = fn.CrewCode;
GO

/* ---------------------------------------------------------------------
   6. Cấp quyền GRANT cho mes_app và mes_grafana
   --------------------------------------------------------------------- */
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.Crew            TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.Employee        TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.CrewRoster      TO mes_app;
    GRANT SELECT                         ON OBJECT::dbo.fn_CrewOfShift  TO mes_app;
    GRANT SELECT                         ON OBJECT::dbo.vw_OeeShiftCrew TO mes_app;
END
GO

IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON OBJECT::dbo.Crew            TO mes_grafana;
    GRANT SELECT ON OBJECT::dbo.Employee        TO mes_grafana;
    GRANT SELECT ON OBJECT::dbo.CrewRoster      TO mes_grafana;
    GRANT SELECT ON OBJECT::dbo.fn_CrewOfShift  TO mes_grafana;
    GRANT SELECT ON OBJECT::dbo.vw_OeeShiftCrew TO mes_grafana;
END
GO

PRINT N'87_ToKip: xong';
GO

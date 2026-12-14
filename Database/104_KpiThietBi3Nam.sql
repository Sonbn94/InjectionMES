/* ============================================================================
   104_KpiThietBi3Nam.sql (14/12/2026)
   He thong Quan ly KPI Thiet bi & Do tin cay (37-40+ may duc, luu tru 3-5 nam):
     - Bo hoan toan phan Tu dong hoa ra khoi MES (theo yeu cau anh Son 14/12).
     - Nguong hong hoc lon co dinh = 1 gio (3600s) cho MAYHONG / MAYHONG2.
     - Ho tro DriveType: Dien hoan toan / Thuy luc / Hybrid.
     - Bo chi so: OEE (A, P, Q), MTBF, MTBR, MTBI, MTTR, MWT, BD-CNT, BD-RATE,
       UNPLAN-DT, SP-WAIT, SP-SHARE, MICRO-CNT, MES-CONN, Chi phi linh kien.
     - Luu snapshot EquipKpiMonthly & EquipBreakdownLog >= 5 nam (ngoai job don 2 nam).
   ============================================================================ */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ---------- 1. Bo sung ly do cap 2 'Cho linh kien' duoi MAYHONG & MAYHONG2 ---------- */
IF OBJECT_ID(N'dbo.StopReasonL2', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.StopReasonL2 WHERE ReasonCode = 'MAYHONG' AND Name = N'Chờ linh kiện')
        INSERT INTO dbo.StopReasonL2 (ReasonCode, Name, SortOrder, Active)
        VALUES ('MAYHONG', N'Chờ linh kiện', 85, 1);

    IF NOT EXISTS (SELECT 1 FROM dbo.StopReasonL2 WHERE ReasonCode = 'MAYHONG2' AND Name = N'Chờ linh kiện')
        INSERT INTO dbo.StopReasonL2 (ReasonCode, Name, SortOrder, Active)
        VALUES ('MAYHONG2', N'Chờ linh kiện', 85, 1);
END
GO

/* ---------- 2. Mo rong ho so ky thuat may trong dbo.Machine ---------- */
IF COL_LENGTH(N'dbo.Machine', N'DriveType') IS NULL
    ALTER TABLE dbo.Machine ADD DriveType nvarchar(30) NULL;
IF COL_LENGTH(N'dbo.Machine', N'ManufactureYear') IS NULL
    ALTER TABLE dbo.Machine ADD ManufactureYear int NULL;
IF COL_LENGTH(N'dbo.Machine', N'EquipStatus') IS NULL
    ALTER TABLE dbo.Machine ADD EquipStatus nvarchar(30) NULL;
GO

DECLARE @SeedM TABLE (
    Code            nvarchar(20) NOT NULL,
    Area            nvarchar(50) NULL,
    DriveType       nvarchar(30) NULL,
    ClampTon        int          NULL,
    ManufactureYear int          NULL,
    EquipStatus     nvarchar(30) NULL
);
INSERT INTO @SeedM (Code, Area, DriveType, ClampTon, ManufactureYear, EquipStatus)
VALUES
    (N'A-01', N'Dãy A', N'Điện hoàn toàn', 250, 2012, N'Đang chạy'),
    (N'A-02', N'Dãy A', N'Điện hoàn toàn', 250, 2012, N'Đang chạy'),
    (N'A-03', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-04', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-05', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-06', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-07', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-08', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-09', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-10', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-11', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-12', N'Dãy A', N'Điện hoàn toàn', 350, 2012, N'Đang chạy'),
    (N'A-13', N'Dãy A', N'Điện hoàn toàn', 280, 2012, N'Đang chạy'),
    (N'A-14', N'Dãy A', N'Điện hoàn toàn', 280, 2012, N'Đang chạy'),
    (N'A-15', N'Dãy A', N'Điện hoàn toàn', 180, 2024, N'Đang chạy'),
    (N'A-16', N'Dãy A', N'Điện hoàn toàn', 180, 2024, N'Đang chạy'),
    (N'A-17', N'Dãy A', N'Điện hoàn toàn', 180, 2024, N'Đang chạy'),
    (N'A-18', N'Dãy A', N'Điện hoàn toàn', 180, 2024, N'Đang chạy'),
    (N'A-21', N'Dãy A', N'Điện hoàn toàn', 350, 2013, N'Đang chạy'),
    (N'A-22', N'Dãy A', N'Điện hoàn toàn', 350, 2013, N'Đang chạy'),
    (N'A-23', N'Dãy A', N'Điện hoàn toàn', 350, 2013, N'Đang chạy'),
    (N'A-24', N'Dãy A', N'Điện hoàn toàn', 350, 2013, N'Chờ linh kiện'),
    (N'A-25', N'Dãy A', N'Điện hoàn toàn', 350, 2013, N'Đang chạy'),
    (N'B-01', N'Dãy B', N'Điện hoàn toàn', 180, 2013, N'Đang chạy'),
    (N'B-02', N'Dãy B', N'Điện hoàn toàn', 180, 2013, N'Đang chạy'),
    (N'B-03', N'Dãy B', N'Điện hoàn toàn', 180, 2013, N'Đang chạy'),
    (N'B-04', N'Dãy B', N'Điện hoàn toàn', 180, 2013, N'Đang chạy'),
    (N'B-05', N'Dãy B', N'Điện hoàn toàn', 180, 2013, N'Đang chạy'),
    (N'B-06', N'Dãy B', N'Điện hoàn toàn', 450, 2013, N'Đang chạy'),
    (N'B-07', N'Dãy B', N'Điện hoàn toàn', 450, 2013, N'Đang chạy'),
    (N'B-08', N'Dãy B', N'Điện hoàn toàn', 450, 2013, N'Đang chạy'),
    (N'B-09', N'Dãy B', N'Điện hoàn toàn', 450, 2013, N'Đang chạy'),
    (N'B-10', N'Dãy B', N'Điện hoàn toàn', 450, 2013, N'Đang chạy'),
    (N'B-11', N'Dãy B', N'Điện hoàn toàn', 450, 2013, N'Chờ linh kiện'),
    (N'B-12', N'Dãy B', N'Thủy lực', 120, 2015, N'Đang chạy'),
    (N'B-13', N'Dãy B', N'Thủy lực', 120, 2015, N'Đang chạy'),
    (N'B-14', N'Dãy B', N'Thủy lực', 110, 2015, N'Chờ linh kiện');

UPDATE m
SET m.Area            = COALESCE(NULLIF(LTRIM(RTRIM(m.Area)), N''), s.Area),
    m.DriveType       = COALESCE(m.DriveType, s.DriveType),
    m.ClampTon        = COALESCE(m.ClampTon, s.ClampTon),
    m.ManufactureYear = COALESCE(m.ManufactureYear, s.ManufactureYear),
    m.EquipStatus     = COALESCE(m.EquipStatus, s.EquipStatus)
FROM dbo.Machine m
INNER JOIN @SeedM s ON UPPER(LTRIM(RTRIM(m.Code))) = UPPER(s.Code);
GO

/* ---------- 3. Bang Muc tieu KPI theo nam (dbo.EquipKpiTarget) ---------- */
IF OBJECT_ID(N'dbo.EquipKpiTarget', N'U') IS NULL
CREATE TABLE dbo.EquipKpiTarget (
    YearNo       int           NOT NULL,
    KpiCode      varchar(20)   NOT NULL,
    SortOrder    int           NOT NULL,
    KpiGroup     nvarchar(60)  NOT NULL,
    KpiName      nvarchar(150) NOT NULL,
    Unit         nvarchar(20)  NOT NULL,
    TargetValue  decimal(12,4) NOT NULL,
    WarnFactor   decimal(6,3)  NOT NULL CONSTRAINT DF_EquipKpiTarget_Warn DEFAULT (0.900),
    Direction    varchar(4)    NOT NULL CONSTRAINT DF_EquipKpiTarget_Dir  DEFAULT ('>='),
    UpdatedBy    nvarchar(60)  NULL,
    UpdatedAt    datetime2(0)  NOT NULL CONSTRAINT DF_EquipKpiTarget_At   DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_EquipKpiTarget PRIMARY KEY (YearNo, KpiCode)
);
GO

DECLARE @Yr int = YEAR(SYSDATETIME());
DECLARE @DefT TABLE (
    KpiCode varchar(20), SortOrder int, KpiGroup nvarchar(60), KpiName nvarchar(150),
    Unit nvarchar(20), TargetValue decimal(12,4), WarnFactor decimal(6,3), Direction varchar(4)
);
INSERT INTO @DefT VALUES
    ('MACH-CNT',   1, N'Quy mô thiết bị',       N'Tổng số máy đúc đang quản lý',                        N'Máy',  37.0000,   1.000, '>='),
    ('OEE',        2, N'OEE trọng tâm',         N'Hiệu suất thiết bị tổng thể (OEE)',                   N'%',    80.0000,   0.900, '>='),
    ('AVAIL',      3, N'OEE trọng tâm',         N'Độ sẵn sàng thiết bị (Availability)',                 N'%',    95.0000,   0.970, '>='),
    ('PERF',       4, N'OEE trọng tâm',         N'Hiệu suất tốc độ (Performance)',                      N'%',    90.0000,   0.920, '>='),
    ('QUAL',       5, N'OEE trọng tâm',         N'Tỉ lệ chất lượng (Quality)',                          N'%',    98.0000,   0.970, '>='),
    ('MTBF',       6, N'Độ tin cậy',            N'Thời gian TB giữa các lần hỏng lớn - MTBF (>1h)',     N'Giờ',  1200.0000, 0.850, '>='),
    ('MTBR',       7, N'Độ tin cậy',            N'Thời gian TB giữa các lần sửa / thay LK - MTBR',      N'Giờ',  600.0000,  0.850, '>='),
    ('MTBI',       8, N'Độ ổn định',            N'Thời gian TB giữa các lần gián đoạn - MTBI',          N'Giờ',  50.0000,   0.850, '>='),
    ('MTTR',       9, N'Năng lực bảo trì',      N'Thời gian sửa chữa trung bình - MTTR',                N'Giờ',  8.0000,    1.200, '<='),
    ('MWT',       10, N'Cung ứng linh kiện',    N'Thời gian chờ linh kiện trung bình - MWT',            N'Giờ',  12.0000,   1.200, '<='),
    ('BD-CNT',    11, N'Quản lý sự cố',         N'Tổng số sự cố hỏng hóc lớn trong kỳ (>1h)',           N'Lần',  10.0000,   1.200, '<='),
    ('MICRO-CNT', 12, N'Độ ổn định',            N'Tổng số lần dừng ngắn / can thiệp',                   N'Lần',  400.0000,  1.200, '<='),
    ('BD-RATE',   13, N'Hỏng hóc & Bảo trì',    N'Tỉ lệ thời gian dừng do hỏng hóc lớn - Sửa chữa',     N'%',    1.0000,    1.200, '<='),
    ('SP-WAIT',   14, N'Cung ứng linh kiện',    N'Tỉ lệ thời gian dừng chờ thay thế linh kiện',         N'%',    1.5000,    1.200, '<='),
    ('UNPLAN-DT', 15, N'Tổn thất thời gian',    N'Tổng tỉ lệ dừng máy không kế hoạch',                  N'%',    3.0000,    1.150, '<='),
    ('SP-SHARE',  16, N'Tồn kho phụ tùng',      N'Tỉ trọng chờ linh kiện trên tổng dừng hỏng lớn',      N'%',    35.0000,   1.200, '<='),
    ('MES-CONN',  17, N'Chuyển đổi số MES',     N'Tỉ lệ kết nối thu thập dữ liệu MES thực tế',          N'%',    95.0000,   0.950, '>=');

INSERT INTO dbo.EquipKpiTarget (YearNo, KpiCode, SortOrder, KpiGroup, KpiName, Unit, TargetValue, WarnFactor, Direction)
SELECT @Yr, d.KpiCode, d.SortOrder, d.KpiGroup, d.KpiName, d.Unit, d.TargetValue, d.WarnFactor, d.Direction
FROM @DefT d
WHERE NOT EXISTS (SELECT 1 FROM dbo.EquipKpiTarget t WHERE t.YearNo = @Yr AND t.KpiCode = d.KpiCode);
GO

/* ---------- 4. Nhat ky Hong hoc & Linh kien (dbo.EquipBreakdownLog - luu >= 5 nam) ---------- */
IF OBJECT_ID(N'dbo.EquipBreakdownLog', N'U') IS NULL
CREATE TABLE dbo.EquipBreakdownLog (
    BreakdownId         int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_EquipBreakdownLog PRIMARY KEY,
    Code                varchar(24)   NOT NULL,
    MachineId           int           NOT NULL CONSTRAINT FK_EquipBD_Machine REFERENCES dbo.Machine(MachineId),
    StatusEventId       bigint        NULL,
    EventKind           varchar(16)   NOT NULL CONSTRAINT DF_EquipBD_Kind DEFAULT ('MAJOR'),  -- MAJOR (>1h) | MINOR_REPAIR (sua/thay LK <=1h)
    CauseGroup          nvarchar(60)  NOT NULL,  -- Hỏng cơ khí | Hỏng điện / PLC / Servo | Hỏng thủy lực / Gia nhiệt | Lỗi Robot / Ngoại vi
    ComponentGroup      nvarchar(60)  NULL,      -- Trục vít & Xilanh | Mũi trục vít | Servo & Driver | Thủy lực & Gia nhiệt | Robot | Khác
    Description         nvarchar(400) NOT NULL,
    PartName            nvarchar(200) NULL,
    PartSource          nvarchar(60)  NULL,      -- Kho nội bộ | Đặt hàng trong nước | Đặt hàng nước ngoài
    StartTime           datetime2(0)  NOT NULL,
    WaitPartsStart      datetime2(0)  NULL,
    WaitPartsEnd        datetime2(0)  NULL,
    FixedAt             datetime2(0)  NULL,
    RepairHoursOverride decimal(10,2) NULL,
    WaitHoursOverride   decimal(10,2) NULL,
    PartsCostVnd        bigint        NOT NULL CONSTRAINT DF_EquipBD_Cost DEFAULT (0),
    Status              nvarchar(40)  NOT NULL CONSTRAINT DF_EquipBD_St   DEFAULT (N'Đang xử lý'),
    Note                nvarchar(400) NULL,
    CreatedBy           nvarchar(60)  NULL,
    CreatedAt           datetime2(0)  NOT NULL CONSTRAINT DF_EquipBD_CAt  DEFAULT (SYSDATETIME()),
    UpdatedBy           nvarchar(60)  NULL,
    UpdatedAt           datetime2(0)  NOT NULL CONSTRAINT DF_EquipBD_UAt  DEFAULT (SYSDATETIME())
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.EquipBreakdownLog') AND name = N'IX_EquipBD_Machine_Start')
    CREATE INDEX IX_EquipBD_Machine_Start ON dbo.EquipBreakdownLog (MachineId, StartTime DESC);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.EquipBreakdownLog') AND name = N'IX_EquipBD_StatusEvent')
    CREATE INDEX IX_EquipBD_StatusEvent ON dbo.EquipBreakdownLog (StatusEventId) WHERE StatusEventId IS NOT NULL;
GO

/* Seed 3 su co dang mo tu file KPI mau (chi chen khi bang con rong) */
IF NOT EXISTS (SELECT 1 FROM dbo.EquipBreakdownLog)
BEGIN
    INSERT INTO dbo.EquipBreakdownLog
        (Code, MachineId, EventKind, CauseGroup, ComponentGroup, Description, PartName, PartSource,
         StartTime, WaitPartsStart, RepairHoursOverride, PartsCostVnd, Status, CreatedBy)
    SELECT s.Code, m.MachineId, 'MAJOR', N'Hỏng cơ khí', s.Comp, s.Descr, s.Part, s.Src,
           '2026-11-01 08:00:00', '2026-11-01 18:00:00', s.RepH, s.Cost, N'Đang chờ linh kiện', N'seed'
    FROM (VALUES
        ('BD-001', N'A-24', N'Trục vít & Xilanh', N'Trục vít bị mòn, rách rò nhựa', N'Trục vít + Xilanh', N'Đặt hàng nước ngoài', CAST(6.0 AS decimal(10,2)), CAST(180000000 AS bigint)),
        ('BD-002', N'B-11', N'Trục vít & Xilanh', N'Trục vít bị mòn, rách rò nhựa', N'Trục vít + Xilanh', N'Đặt hàng nước ngoài', CAST(10.0 AS decimal(10,2)), CAST(180000000 AS bigint)),
        ('BD-003', N'B-14', N'Mũi trục vít',      N'Mũi trục vít bị gãy',           N'Bộ mũi trục vít',   N'Đặt hàng trong nước', CAST(14.0 AS decimal(10,2)), CAST(10000000 AS bigint))
    ) s(Code, Mc, Comp, Descr, Part, Src, RepH, Cost)
    INNER JOIN dbo.Machine m ON UPPER(LTRIM(RTRIM(m.Code))) = s.Mc;
END
GO

/* ---------- 5. Bang Snapshot KPI Thang (dbo.EquipKpiMonthly - luu >= 5 nam) ---------- */
IF OBJECT_ID(N'dbo.EquipKpiMonthly', N'U') IS NULL
CREATE TABLE dbo.EquipKpiMonthly (
    YearMonth           char(7)       NOT NULL,   -- YYYY-MM
    MachineId           int           NOT NULL CONSTRAINT FK_EquipKpiM_Machine REFERENCES dbo.Machine(MachineId),
    PlannedSec          bigint        NOT NULL DEFAULT (0),
    RunSec              bigint        NOT NULL DEFAULT (0),
    StdRunSec           float         NOT NULL DEFAULT (0),
    TotalParts          bigint        NOT NULL DEFAULT (0),
    RejectParts         bigint        NOT NULL DEFAULT (0),
    BreakdownCount      int           NOT NULL DEFAULT (0),   -- Hong lon > 1h (MTBF, MTTR)
    RepairActionCount   int           NOT NULL DEFAULT (0),   -- Hong lon + sua/thay LK nho (MTBR)
    RepairSec           bigint        NOT NULL DEFAULT (0),
    WaitPartsSec        bigint        NOT NULL DEFAULT (0),
    WaitPartsEventCount int           NOT NULL DEFAULT (0),
    MinorStopCount      int           NOT NULL DEFAULT (0),   -- DUNGNGAN + MAYHONG/MAYHONG2 <= 1h (MTBI)
    MinorStopSec        bigint        NOT NULL DEFAULT (0),
    PmSec               bigint        NOT NULL DEFAULT (0),   -- BAOTRI
    PartsCostVnd        bigint        NOT NULL DEFAULT (0),
    MesOnlinePct        decimal(6,2)  NULL,
    IsLocked            bit           NOT NULL CONSTRAINT DF_EquipKpiM_Lock DEFAULT (0),
    LockedAt            datetime2(0)  NULL,
    LockedBy            nvarchar(60)  NULL,
    UpdatedAt           datetime2(0)  NOT NULL CONSTRAINT DF_EquipKpiM_UAt DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_EquipKpiMonthly PRIMARY KEY (YearMonth, MachineId)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.EquipKpiMonthly') AND name = N'IX_EquipKpiM_Machine_YM')
    CREATE INDEX IX_EquipKpiM_Machine_YM ON dbo.EquipKpiMonthly (MachineId, YearMonth DESC);
GO

/* ---------- 6. Thu tuc chot / tinh lai Snapshot Thang (dbo.usp_SnapshotEquipKpiMonth) ---------- */
CREATE OR ALTER PROCEDURE dbo.usp_SnapshotEquipKpiMonth
    @YearMonth char(7),
    @Lock      bit          = 0,
    @User      nvarchar(60) = N'system',
    @Force     bit          = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @YearMonth NOT LIKE '[0-9][0-9][0-9][0-9]-[0-1][0-9]'
        RAISERROR(N'YearMonth không hợp lệ (định dạng YYYY-MM).', 16, 1);

    DECLARE @StartDt datetime2(0) = TRY_CONVERT(datetime2(0), @YearMonth + '-01 00:00:00');
    IF @StartDt IS NULL
        RAISERROR(N'Ngày đầu tháng không hợp lệ.', 16, 1);
    DECLARE @EndDt   datetime2(0) = DATEADD(month, 1, @StartDt);
    DECLARE @Now     datetime2(0) = SYSDATETIME();
    DECLARE @ClipEnd datetime2(0) = CASE WHEN @EndDt > @Now THEN @Now ELSE @EndDt END;
    DECLARE @StartDate date = CAST(@StartDt AS date);
    DECLARE @EndDate   date = CAST(@EndDt AS date);

    -- Neu thang da khoa va khong Force thi giu nguyen snapshot bat bien
    IF @Force = 0 AND EXISTS (SELECT 1 FROM dbo.EquipKpiMonthly WHERE YearMonth = @YearMonth AND IsLocked = 1)
        RETURN;

    /* 6.1 OEE tu dbo.OeeShift */
    CREATE TABLE #Oee (
        MachineId   int PRIMARY KEY,
        PlannedSec  bigint,
        RunSec      bigint,
        StdRunSec   float,
        TotalParts  bigint,
        RejectParts bigint
    );
    INSERT INTO #Oee (MachineId, PlannedSec, RunSec, StdRunSec, TotalParts, RejectParts)
    SELECT MachineId,
           SUM(CAST(ISNULL(PlannedSec, 0) AS bigint)),
           SUM(CAST(ISNULL(RunSec, 0) AS bigint)),
           SUM(CAST(ISNULL(StdRunSec, 0) AS float)),
           SUM(CAST(ISNULL(TotalParts, 0) AS bigint)),
           SUM(CAST(ISNULL(RejectParts, 0) AS bigint))
    FROM dbo.OeeShift
    WHERE ShiftDate >= @StartDate AND ShiftDate < @EndDate
    GROUP BY MachineId;

    /* 6.2 StatusEvent cat trong thang (matching ly do dung hien tai cua MES) */
    CREATE TABLE #SeAgg (
        MachineId       int PRIMARY KEY,
        SeMajorCnt      int,
        SeMajorRepSec   bigint,
        SeMajorWaitSec  bigint,
        SeMajorWaitCnt  int,
        MinorStopCount  int,
        MinorStopSec    bigint,
        PmSec           bigint
    );
    ;WITH SeRaw AS (
        SELECT Id, MachineId, StartTime,
               LEAD(StartTime) OVER (PARTITION BY MachineId ORDER BY StartTime) AS NextTime,
               Status, ReasonCode, ReasonL2Json
        FROM dbo.StatusEvent
        WHERE StartTime >= DATEADD(day, -7, @StartDt) AND StartTime < @ClipEnd
    ),
    SeClip AS (
        SELECT r.Id, r.MachineId, r.Status, r.ReasonCode, r.ReasonL2Json,
               CASE WHEN r.StartTime < @StartDt THEN @StartDt ELSE r.StartTime END AS CStart,
               CASE WHEN ISNULL(r.NextTime, @ClipEnd) > @ClipEnd THEN @ClipEnd ELSE ISNULL(r.NextTime, @ClipEnd) END AS CEnd
        FROM SeRaw r
        WHERE ISNULL(r.NextTime, @ClipEnd) > @StartDt AND r.StartTime < @ClipEnd
          AND r.Status IN (2, 3)
    ),
    SeDur AS (
        SELECT c.Id, c.MachineId, c.ReasonCode, c.ReasonL2Json,
               DATEDIFF(second, c.CStart, c.CEnd) AS DurSec,
               CASE WHEN ISNULL(c.ReasonL2Json, N'') LIKE N'%Chờ linh kiện%' THEN 1 ELSE 0 END AS IsWaitLk,
               CASE WHEN b.StatusEventId IS NOT NULL THEN 1 ELSE 0 END AS HasBdLog
        FROM SeClip c
        LEFT JOIN (SELECT DISTINCT StatusEventId FROM dbo.EquipBreakdownLog WHERE StatusEventId IS NOT NULL) b
               ON b.StatusEventId = c.Id
        WHERE c.CEnd > c.CStart
    )
    INSERT INTO #SeAgg (MachineId, SeMajorCnt, SeMajorRepSec, SeMajorWaitSec, SeMajorWaitCnt, MinorStopCount, MinorStopSec, PmSec)
    SELECT MachineId,
           -- Hong lon (> 3600s) chua duoc gan vao EquipBreakdownLog
           SUM(CASE WHEN ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec > 3600 AND HasBdLog = 0 THEN 1 ELSE 0 END),
           SUM(CASE WHEN ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec > 3600 AND IsWaitLk = 0 AND HasBdLog = 0 THEN CAST(DurSec AS bigint) ELSE 0 END),
           SUM(CASE WHEN ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec > 3600 AND IsWaitLk = 1 AND HasBdLog = 0 THEN CAST(DurSec AS bigint) ELSE 0 END),
           SUM(CASE WHEN ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec > 3600 AND IsWaitLk = 1 AND HasBdLog = 0 THEN 1 ELSE 0 END),
           -- Dung ngan / loi nho: DUNGNGAN hoac MAYHONG/MAYHONG2 <= 3600s
           SUM(CASE WHEN ReasonCode = 'DUNGNGAN' OR (ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec <= 3600)
                    THEN 1 ELSE 0 END),
           SUM(CASE WHEN ReasonCode = 'DUNGNGAN' OR (ReasonCode IN ('MAYHONG', 'MAYHONG2') AND DurSec <= 3600)
                    THEN CAST(DurSec AS bigint) ELSE 0 END),
           -- Bao tri dinh ky PM
           SUM(CASE WHEN ReasonCode = 'BAOTRI' THEN CAST(DurSec AS bigint) ELSE 0 END)
    FROM SeDur
    GROUP BY MachineId;

    /* 6.3 Nhat ky Hong hoc & Linh kien (dbo.EquipBreakdownLog) - tu cat giao theo thang */
    CREATE TABLE #BdAgg (
        MachineId       int PRIMARY KEY,
        MajorCnt        int,
        RepairActionCnt int,
        RepairSec       bigint,
        WaitSec         bigint,
        WaitCnt         int,
        PartsCostVnd    bigint
    );
    ;WITH BdClip AS (
        SELECT b.BreakdownId, b.MachineId, b.EventKind, b.StartTime,
               CASE WHEN b.StartTime >= @StartDt AND b.StartTime < @EndDt THEN 1 ELSE 0 END AS StartedInMonth,
               -- Gio cho linh kien giao voi thang [@StartDt, @ClipEnd)
               CASE
                   WHEN b.WaitHoursOverride IS NOT NULL THEN
                       CASE WHEN b.StartTime >= @StartDt AND b.StartTime < @EndDt THEN CAST(ROUND(b.WaitHoursOverride * 3600.0, 0) AS bigint) ELSE 0 END
                   WHEN b.WaitPartsStart IS NOT NULL THEN
                       CASE
                           WHEN ISNULL(b.WaitPartsEnd, ISNULL(b.FixedAt, @ClipEnd)) > @StartDt AND b.WaitPartsStart < @ClipEnd
                           THEN CAST(DATEDIFF(second,
                                CASE WHEN b.WaitPartsStart < @StartDt THEN @StartDt ELSE b.WaitPartsStart END,
                                CASE WHEN ISNULL(b.WaitPartsEnd, ISNULL(b.FixedAt, @ClipEnd)) > @ClipEnd THEN @ClipEnd ELSE ISNULL(b.WaitPartsEnd, ISNULL(b.FixedAt, @ClipEnd)) END
                           ) AS bigint)
                           ELSE 0
                       END
                   ELSE 0
               END AS WaitSecM,
               -- Tong thoi gian su co giao voi thang
               CASE
                   WHEN ISNULL(b.FixedAt, @ClipEnd) > @StartDt AND b.StartTime < @ClipEnd
                   THEN CAST(DATEDIFF(second,
                        CASE WHEN b.StartTime < @StartDt THEN @StartDt ELSE b.StartTime END,
                        CASE WHEN ISNULL(b.FixedAt, @ClipEnd) > @ClipEnd THEN @ClipEnd ELSE ISNULL(b.FixedAt, @ClipEnd) END
                   ) AS bigint)
                   ELSE 0
               END AS TotalSecM,
               b.RepairHoursOverride,
               b.PartsCostVnd
        FROM dbo.EquipBreakdownLog b
        WHERE b.StartTime < @ClipEnd AND ISNULL(b.FixedAt, @ClipEnd) > @StartDt
    ),
    BdCalc AS (
        SELECT MachineId, EventKind, StartedInMonth, WaitSecM,
               CASE
                   WHEN RepairHoursOverride IS NOT NULL THEN
                       CASE WHEN StartedInMonth = 1 THEN CAST(ROUND(RepairHoursOverride * 3600.0, 0) AS bigint) ELSE 0 END
                   ELSE CASE WHEN TotalSecM > WaitSecM THEN TotalSecM - WaitSecM ELSE 0 END
               END AS RepSecM,
               CASE WHEN StartedInMonth = 1 THEN PartsCostVnd ELSE 0 END AS CostM
        FROM BdClip
    )
    INSERT INTO #BdAgg (MachineId, MajorCnt, RepairActionCnt, RepairSec, WaitSec, WaitCnt, PartsCostVnd)
    SELECT MachineId,
           SUM(CASE WHEN EventKind = 'MAJOR' AND StartedInMonth = 1 THEN 1 ELSE 0 END),
           SUM(CASE WHEN StartedInMonth = 1 THEN 1 ELSE 0 END),
           SUM(RepSecM),
           SUM(WaitSecM),
           SUM(CASE WHEN WaitSecM > 0 THEN 1 ELSE 0 END),
           SUM(CostM)
    FROM BdCalc
    GROUP BY MachineId;

    /* 6.4 Ty le ket noi MES thuc te tu dbo.CommStat */
    CREATE TABLE #Comm (
        MachineId    int PRIMARY KEY,
        MesOnlinePct decimal(6,2)
    );
    IF OBJECT_ID(N'dbo.CommStat', N'U') IS NOT NULL
    BEGIN
        INSERT INTO #Comm (MachineId, MesOnlinePct)
        SELECT MachineId,
               CAST(CASE WHEN COUNT(*) > 0 THEN SUM(CASE WHEN Polls > Fails THEN 1.0 ELSE 0.0 END) * 100.0 / COUNT(*) ELSE 0 END AS decimal(6,2))
        FROM dbo.CommStat
        WHERE [At] >= @StartDt AND [At] < @ClipEnd
        GROUP BY MachineId;
    END

    /* 6.5 MERGE vao dbo.EquipKpiMonthly */
    ;WITH Src AS (
        SELECT m.MachineId,
               ISNULL(o.PlannedSec, 0) AS PlannedSec,
               ISNULL(o.RunSec, 0) AS RunSec,
               ISNULL(o.StdRunSec, 0) AS StdRunSec,
               ISNULL(o.TotalParts, 0) AS TotalParts,
               ISNULL(o.RejectParts, 0) AS RejectParts,
               ISNULL(b.MajorCnt, 0) + ISNULL(s.SeMajorCnt, 0) AS BreakdownCount,
               ISNULL(b.RepairActionCnt, 0) + ISNULL(s.SeMajorCnt, 0) AS RepairActionCount,
               ISNULL(b.RepairSec, 0) + ISNULL(s.SeMajorRepSec, 0) AS RepairSec,
               ISNULL(b.WaitSec, 0) + ISNULL(s.SeMajorWaitSec, 0) AS WaitPartsSec,
               ISNULL(b.WaitCnt, 0) + ISNULL(s.SeMajorWaitCnt, 0) AS WaitPartsEventCount,
               ISNULL(s.MinorStopCount, 0) AS MinorStopCount,
               ISNULL(s.MinorStopSec, 0) AS MinorStopSec,
               ISNULL(s.PmSec, 0) AS PmSec,
               ISNULL(b.PartsCostVnd, 0) AS PartsCostVnd,
               c.MesOnlinePct
        FROM dbo.Machine m
        LEFT JOIN #Oee   o ON o.MachineId = m.MachineId
        LEFT JOIN #SeAgg s ON s.MachineId = m.MachineId
        LEFT JOIN #BdAgg b ON b.MachineId = m.MachineId
        LEFT JOIN #Comm  c ON c.MachineId = m.MachineId
        WHERE m.Enabled = 1
    )
    MERGE dbo.EquipKpiMonthly AS tgt
    USING Src AS src
       ON tgt.YearMonth = @YearMonth AND tgt.MachineId = src.MachineId
    WHEN MATCHED THEN
        UPDATE SET
            tgt.PlannedSec          = src.PlannedSec,
            tgt.RunSec              = src.RunSec,
            tgt.StdRunSec           = src.StdRunSec,
            tgt.TotalParts          = src.TotalParts,
            tgt.RejectParts         = src.RejectParts,
            tgt.BreakdownCount      = src.BreakdownCount,
            tgt.RepairActionCount   = src.RepairActionCount,
            tgt.RepairSec           = src.RepairSec,
            tgt.WaitPartsSec        = src.WaitPartsSec,
            tgt.WaitPartsEventCount = src.WaitPartsEventCount,
            tgt.MinorStopCount      = src.MinorStopCount,
            tgt.MinorStopSec        = src.MinorStopSec,
            tgt.PmSec               = src.PmSec,
            tgt.PartsCostVnd        = src.PartsCostVnd,
            tgt.MesOnlinePct        = src.MesOnlinePct,
            tgt.IsLocked            = CASE WHEN @Lock = 1 THEN 1 ELSE tgt.IsLocked END,
            tgt.LockedAt            = CASE WHEN @Lock = 1 THEN @Now ELSE tgt.LockedAt END,
            tgt.LockedBy            = CASE WHEN @Lock = 1 THEN @User ELSE tgt.LockedBy END,
            tgt.UpdatedAt           = @Now
    WHEN NOT MATCHED THEN
        INSERT (YearMonth, MachineId, PlannedSec, RunSec, StdRunSec, TotalParts, RejectParts,
                BreakdownCount, RepairActionCount, RepairSec, WaitPartsSec, WaitPartsEventCount,
                MinorStopCount, MinorStopSec, PmSec, PartsCostVnd, MesOnlinePct, IsLocked, LockedAt, LockedBy, UpdatedAt)
        VALUES (@YearMonth, src.MachineId, src.PlannedSec, src.RunSec, src.StdRunSec, src.TotalParts, src.RejectParts,
                src.BreakdownCount, src.RepairActionCount, src.RepairSec, src.WaitPartsSec, src.WaitPartsEventCount,
                src.MinorStopCount, src.MinorStopSec, src.PmSec, src.PartsCostVnd, src.MesOnlinePct,
                @Lock, CASE WHEN @Lock = 1 THEN @Now ELSE NULL END, CASE WHEN @Lock = 1 THEN @User ELSE NULL END, @Now);
END
GO

/* ---------- 7. View xu huong cho Grafana & MesAgent AI ---------- */
CREATE OR ALTER VIEW dbo.vw_EquipKpiMonthly
AS
SELECT
    k.YearMonth,
    k.MachineId,
    m.Code AS MachineCode,
    m.Area,
    m.DriveType,
    m.ClampTon,
    m.ManufactureYear,
    m.EquipStatus,
    k.PlannedSec,
    k.RunSec,
    k.StdRunSec,
    k.TotalParts,
    k.RejectParts,
    k.BreakdownCount,
    k.RepairActionCount,
    k.RepairSec,
    k.WaitPartsSec,
    k.WaitPartsEventCount,
    k.MinorStopCount,
    k.MinorStopSec,
    k.PmSec,
    k.PartsCostVnd,
    k.MesOnlinePct,
    k.IsLocked,
    CASE WHEN k.PlannedSec > 0 THEN CAST(CASE WHEN k.RunSec * 1.0 / k.PlannedSec > 1.0 THEN 100.0 ELSE k.RunSec * 100.0 / k.PlannedSec END AS decimal(6,2)) ELSE NULL END AS AvailabilityPct,
    CASE WHEN k.RunSec > 0 AND k.StdRunSec > 0 THEN CAST(CASE WHEN k.StdRunSec / k.RunSec > 1.0 THEN 100.0 ELSE k.StdRunSec * 100.0 / k.RunSec END AS decimal(6,2)) ELSE NULL END AS PerformancePct,
    CASE WHEN k.TotalParts > 0 THEN CAST((k.TotalParts - CASE WHEN k.RejectParts > k.TotalParts THEN k.TotalParts ELSE k.RejectParts END) * 100.0 / k.TotalParts AS decimal(6,2)) ELSE NULL END AS QualityPct,
    CASE WHEN k.BreakdownCount > 0 THEN CAST((k.RunSec / 3600.0) / k.BreakdownCount AS decimal(10,1)) ELSE NULL END AS MtbfHours,
    CASE WHEN k.RepairActionCount > 0 THEN CAST((k.RunSec / 3600.0) / k.RepairActionCount AS decimal(10,1)) ELSE NULL END AS MtbrHours,
    CASE WHEN (k.BreakdownCount + k.MinorStopCount) > 0 THEN CAST((k.RunSec / 3600.0) / (k.BreakdownCount + k.MinorStopCount) AS decimal(10,1)) ELSE NULL END AS MtbiHours,
    CASE WHEN k.BreakdownCount > 0 THEN CAST((k.RepairSec / 3600.0) / k.BreakdownCount AS decimal(10,1)) ELSE 0.0 END AS MttrHours,
    CASE WHEN k.WaitPartsEventCount > 0 THEN CAST((k.WaitPartsSec / 3600.0) / k.WaitPartsEventCount AS decimal(10,1)) ELSE 0.0 END AS MwtHours
FROM dbo.EquipKpiMonthly k
INNER JOIN dbo.Machine m ON m.MachineId = k.MachineId;
GO

/* ---------- 8. Cap quyen GRANT cho mes_app / mes_grafana / mes_agent_ro ---------- */
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.EquipKpiTarget    TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.EquipBreakdownLog TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.EquipKpiMonthly   TO mes_app;
    GRANT SELECT                         ON dbo.vw_EquipKpiMonthly TO mes_app;
    GRANT EXECUTE                        ON dbo.usp_SnapshotEquipKpiMonth TO mes_app;
END
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.EquipKpiTarget     TO mes_grafana;
    GRANT SELECT ON dbo.EquipBreakdownLog  TO mes_grafana;
    GRANT SELECT ON dbo.EquipKpiMonthly    TO mes_grafana;
    GRANT SELECT ON dbo.vw_EquipKpiMonthly TO mes_grafana;
END
IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.EquipKpiTarget     TO mes_agent_ro;
    GRANT SELECT ON dbo.EquipBreakdownLog  TO mes_agent_ro;
    GRANT SELECT ON dbo.EquipKpiMonthly    TO mes_agent_ro;
    GRANT SELECT ON dbo.vw_EquipKpiMonthly TO mes_agent_ro;
END
GO
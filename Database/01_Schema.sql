/* =====================================================================
   InjectionMES – 01_Schema.sql
   Tạo database và các bảng. Chạy bằng SSMS hoặc:
     sqlcmd -S .\SQLEXPRESS -E -i 01_Schema.sql
   Thời gian lưu theo GIỜ ĐỊA PHƯƠNG của server (UTC+7).
   ===================================================================== */
IF DB_ID(N'MES') IS NULL
BEGIN
    CREATE DATABASE MES;
    ALTER DATABASE MES SET RECOVERY SIMPLE;
END
GO
USE MES;
GO

/* ---------- Danh mục ---------- */
IF OBJECT_ID(N'dbo.Machine') IS NULL
CREATE TABLE dbo.Machine (
    MachineId      int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Machine PRIMARY KEY,
    Code           nvarchar(20)  NOT NULL CONSTRAINT UQ_Machine_Code UNIQUE,   -- IM-01
    Name           nvarchar(100) NULL,
    Brand          nvarchar(30)  NOT NULL CONSTRAINT DF_Machine_Brand DEFAULT (N'FANUC'),
    Model          nvarchar(50)  NULL,
    Area           nvarchar(50)  NULL,                                         -- dãy / khu vực
    IpAddress      varchar(50)   NULL,
    Protocol       varchar(20)   NOT NULL CONSTRAINT DF_Machine_Protocol DEFAULT ('Focas')
                   CONSTRAINT CK_Machine_Protocol CHECK (Protocol IN ('Focas','Euromap63','ModbusIO','None')),
    ConfigJson     nvarchar(max) NULL,          -- cấu hình tag / tham số cho driver
    PollIntervalMs int           NOT NULL CONSTRAINT DF_Machine_Poll DEFAULT (1000),
    Enabled        bit           NOT NULL CONSTRAINT DF_Machine_Enabled DEFAULT (1),
    SortOrder      int           NOT NULL CONSTRAINT DF_Machine_Sort DEFAULT (0)
);
GO

IF OBJECT_ID(N'dbo.Mold') IS NULL
CREATE TABLE dbo.Mold (
    MoldId       int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Mold PRIMARY KEY,
    Code         nvarchar(30)  NOT NULL CONSTRAINT UQ_Mold_Code UNIQUE,
    ProductName  nvarchar(100) NULL,
    Cavity       int           NOT NULL CONSTRAINT DF_Mold_Cavity DEFAULT (1) CONSTRAINT CK_Mold_Cavity CHECK (Cavity > 0),
    StdCycleSec  decimal(9,2)  NOT NULL CONSTRAINT CK_Mold_Cycle CHECK (StdCycleSec > 0),   -- chu kỳ chuẩn (giây)
    Active       bit           NOT NULL CONSTRAINT DF_Mold_Active DEFAULT (1)
);
GO

/* Khuôn nào đang chạy trên máy nào, từ thời điểm nào */
IF OBJECT_ID(N'dbo.MoldChange') IS NULL
CREATE TABLE dbo.MoldChange (
    Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MoldChange PRIMARY KEY,
    MachineId  int          NOT NULL CONSTRAINT FK_MoldChange_Machine REFERENCES dbo.Machine(MachineId),
    MoldId     int          NOT NULL CONSTRAINT FK_MoldChange_Mold REFERENCES dbo.Mold(MoldId),
    StartTime  datetime2(0) NOT NULL,
    Note       nvarchar(200) NULL,
    CreatedBy  nvarchar(50)  NULL,
    CreatedAt  datetime2(0)  NOT NULL CONSTRAINT DF_MoldChange_Created DEFAULT (SYSDATETIME())
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldChange_Machine_Start')
    CREATE INDEX IX_MoldChange_Machine_Start ON dbo.MoldChange (MachineId, StartTime DESC) INCLUDE (MoldId);
GO

IF OBJECT_ID(N'dbo.Shift') IS NULL
CREATE TABLE dbo.Shift (
    ShiftId    int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Shift PRIMARY KEY,
    Name       nvarchar(30) NOT NULL,
    StartTime  time(0) NOT NULL,
    EndTime    time(0) NOT NULL,          -- EndTime <= StartTime nghĩa là ca qua đêm
    Active     bit NOT NULL CONSTRAINT DF_Shift_Active DEFAULT (1)
);
GO

IF OBJECT_ID(N'dbo.ShiftBreak') IS NULL
CREATE TABLE dbo.ShiftBreak (
    Id         int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ShiftBreak PRIMARY KEY,
    ShiftId    int NOT NULL CONSTRAINT FK_ShiftBreak_Shift REFERENCES dbo.Shift(ShiftId),
    Name       nvarchar(50) NULL,
    StartTime  time(0) NOT NULL,
    EndTime    time(0) NOT NULL
);
GO

IF OBJECT_ID(N'dbo.StopReason') IS NULL
CREATE TABLE dbo.StopReason (
    Code       varchar(10)   NOT NULL CONSTRAINT PK_StopReason PRIMARY KEY,
    Name       nvarchar(100) NOT NULL,
    Category   nvarchar(30)  NULL,
    IsPlanned  bit NOT NULL CONSTRAINT DF_StopReason_Planned DEFAULT (0)   -- 1 = dừng có kế hoạch, không tính vào OEE
);
GO

IF OBJECT_ID(N'dbo.StatusName') IS NULL
CREATE TABLE dbo.StatusName (
    Status  tinyint      NOT NULL CONSTRAINT PK_StatusName PRIMARY KEY,
    Name    nvarchar(30) NOT NULL,
    Color   varchar(20)  NOT NULL
);
GO

/* ---------- Dữ liệu thu thập ---------- */
/* Mỗi lần trạng thái máy thay đổi = 1 dòng. Kết thúc = StartTime của dòng kế tiếp. */
IF OBJECT_ID(N'dbo.StatusEvent') IS NULL
CREATE TABLE dbo.StatusEvent (
    Id          bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_StatusEvent PRIMARY KEY NONCLUSTERED,
    MachineId   int          NOT NULL CONSTRAINT FK_StatusEvent_Machine REFERENCES dbo.Machine(MachineId),
    StartTime   datetime2(3) NOT NULL,
    Status      tinyint      NOT NULL,      -- 0 Mất kết nối, 1 Chạy, 2 Dừng, 3 Lỗi
    AlarmText   nvarchar(200) NULL,
    ReasonCode  varchar(10)  NULL CONSTRAINT FK_StatusEvent_Reason REFERENCES dbo.StopReason(Code),
    Note        nvarchar(200) NULL,
    UpdatedBy   nvarchar(50)  NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'CX_StatusEvent')
    CREATE CLUSTERED INDEX CX_StatusEvent ON dbo.StatusEvent (MachineId, StartTime);
GO

/* Mỗi shot = 1 dòng. ShotDelta > 1 khi chương trình bỏ lỡ vài shot giữa 2 lần đọc. */
IF OBJECT_ID(N'dbo.Shot') IS NULL
CREATE TABLE dbo.Shot (
    Id           bigint IDENTITY(1,1) NOT NULL,
    MachineId    int          NOT NULL,
    Ts           datetime2(3) NOT NULL,
    ShotCount    bigint       NULL,        -- bộ đếm của máy
    ShotDelta    int          NOT NULL CONSTRAINT DF_Shot_Delta DEFAULT (1),
    CycleTimeSec real         NULL,
    Params       nvarchar(max) NULL,       -- JSON các thông số khác: {"Cushion_mm":3.2,...}
    CONSTRAINT PK_Shot PRIMARY KEY CLUSTERED (MachineId, Ts, Id)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Shot_Ts')
    CREATE INDEX IX_Shot_Ts ON dbo.Shot (Ts) INCLUDE (MachineId, ShotDelta, CycleTimeSec);
GO

IF OBJECT_ID(N'dbo.Reject') IS NULL
CREATE TABLE dbo.Reject (
    Id          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Reject PRIMARY KEY,
    MachineId   int  NOT NULL CONSTRAINT FK_Reject_Machine REFERENCES dbo.Machine(MachineId),
    ShiftDate   date NOT NULL,
    ShiftId     int  NOT NULL CONSTRAINT FK_Reject_Shift REFERENCES dbo.Shift(ShiftId),
    Qty         int  NOT NULL CONSTRAINT CK_Reject_Qty CHECK (Qty >= 0),
    DefectType  nvarchar(50)  NULL,
    Note        nvarchar(200) NULL,
    EnteredBy   nvarchar(50)  NULL,
    EnteredAt   datetime2(0)  NOT NULL CONSTRAINT DF_Reject_At DEFAULT (SYSDATETIME())
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Reject_Shift')
    CREATE INDEX IX_Reject_Shift ON dbo.Reject (ShiftDate, ShiftId, MachineId) INCLUDE (Qty);
GO

/* Trạng thái hiện tại của từng máy – dịch vụ thu thập cập nhật liên tục */
IF OBJECT_ID(N'dbo.MachineLive') IS NULL
CREATE TABLE dbo.MachineLive (
    MachineId     int NOT NULL CONSTRAINT PK_MachineLive PRIMARY KEY
                  CONSTRAINT FK_MachineLive_Machine REFERENCES dbo.Machine(MachineId),
    Status        tinyint      NOT NULL,
    StatusSince   datetime2(3) NOT NULL,
    ShotCount     bigint       NULL,
    LastShotTime  datetime2(3) NULL,
    LastCycleSec  real         NULL,
    AlarmText     nvarchar(200) NULL,
    LastError     nvarchar(300) NULL,
    ParamsJson    nvarchar(max) NULL,
    LastUpdate    datetime2(3) NOT NULL
);
GO

/* Kết quả OEE theo ca – tính bởi dbo.usp_CalcOee (dịch vụ thu thập gọi mỗi 5 phút) */
IF OBJECT_ID(N'dbo.OeeShift') IS NULL
CREATE TABLE dbo.OeeShift (
    MachineId      int  NOT NULL,
    ShiftDate      date NOT NULL,
    ShiftId        int  NOT NULL,
    ShiftStart     datetime2(0) NOT NULL,
    ShiftEnd       datetime2(0) NOT NULL,
    ElapsedSec     int NOT NULL,     -- thời gian đã trôi qua của ca (ca đang chạy < cả ca)
    BreakSec       int NOT NULL,     -- giờ nghỉ theo lịch ca
    PlannedStopSec int NOT NULL,     -- dừng có kế hoạch (lý do IsPlanned = 1)
    PlannedSec     int NOT NULL,     -- thời gian sản xuất kế hoạch
    RunSec         int NOT NULL,
    IdleSec        int NOT NULL,
    AlarmSec       int NOT NULL,
    OfflineSec     int NOT NULL,
    Shots          int NOT NULL,
    TotalParts     int NOT NULL,
    RejectParts    int NOT NULL,
    StdRunSec      float NULL,       -- tổng (shot x chu kỳ chuẩn)
    Availability   decimal(6,4) NULL,
    Performance    decimal(6,4) NULL,
    Quality        decimal(6,4) NULL,
    OEE            decimal(6,4) NULL,
    UpdatedAt      datetime2(0) NOT NULL,
    CONSTRAINT PK_OeeShift PRIMARY KEY (MachineId, ShiftDate, ShiftId)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_OeeShift_Start')
    CREATE INDEX IX_OeeShift_Start ON dbo.OeeShift (ShiftStart) INCLUDE (MachineId, OEE, Availability, Performance, Quality);
GO

/* Nhật ký của dịch vụ thu thập (lỗi kết nối, khởi động...) */
IF OBJECT_ID(N'dbo.CollectorLog') IS NULL
CREATE TABLE dbo.CollectorLog (
    Id         bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_CollectorLog PRIMARY KEY,
    Ts         datetime2(0) NOT NULL CONSTRAINT DF_CollectorLog_Ts DEFAULT (SYSDATETIME()),
    MachineId  int NULL,
    Level      varchar(10) NOT NULL,
    Message    nvarchar(500) NOT NULL
);
GO
PRINT N'01_Schema: xong';
GO

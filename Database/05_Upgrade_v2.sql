/* =====================================================================
   InjectionMES – 05_Upgrade_v2.sql   (chạy lại nhiều lần không sao)
   Bổ sung cho bản 2:
     - Người dùng theo vai trò (AppUser) + nhật ký thao tác (AuditLog)
     - Giá trị hiện tại của mọi thông số (ParamCurrent)
     - Lịch sử thay đổi thông số cài đặt (ParamChange)
     - Mẫu thông số định kỳ theo thời gian (Sample)
     - Lịch sử cảnh báo của máy (AlarmLog)
     - Tài khoản SQL mes_app cho MesAdmin chạy trên PC khác (quyền hạn chế)
   ĐỔI MẬT KHẨU mes_app bên dưới trước khi chạy.
   ===================================================================== */
USE MES;
GO

/* ---------- Người dùng MesAdmin ---------- */
IF OBJECT_ID(N'dbo.AppUser') IS NULL
CREATE TABLE dbo.AppUser (
    UserId        int IDENTITY(1,1) NOT NULL CONSTRAINT PK_AppUser PRIMARY KEY,
    UserName      nvarchar(50)  NOT NULL CONSTRAINT UQ_AppUser_Name UNIQUE,
    FullName      nvarchar(100) NULL,
    Role          varchar(20)   NOT NULL
                  CONSTRAINT CK_AppUser_Role CHECK (Role IN ('Admin','Engineer','Supervisor','Viewer')),
    PasswordHash  varbinary(64) NOT NULL,       -- PBKDF2
    Salt          varbinary(32) NOT NULL,
    Iterations    int           NOT NULL,
    Active        bit           NOT NULL CONSTRAINT DF_AppUser_Active DEFAULT (1),
    MustChangePassword bit      NOT NULL CONSTRAINT DF_AppUser_Must DEFAULT (0),
    CreatedAt     datetime2(0)  NOT NULL CONSTRAINT DF_AppUser_Created DEFAULT (SYSDATETIME()),
    LastLogin     datetime2(0)  NULL
);
GO

IF OBJECT_ID(N'dbo.AuditLog') IS NULL
CREATE TABLE dbo.AuditLog (
    Id        bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditLog PRIMARY KEY,
    Ts        datetime2(0)  NOT NULL CONSTRAINT DF_AuditLog_Ts DEFAULT (SYSDATETIME()),
    UserName  nvarchar(50)  NOT NULL,
    Computer  nvarchar(50)  NULL,
    Action    nvarchar(50)  NOT NULL,
    Detail    nvarchar(1000) NULL
);
GO

/* ---------- Thông số ---------- */
/* Giá trị mới nhất của MỌI thông số đọc được (dịch vụ thu thập cập nhật ~30 giây/lần).
   Kind: Process = thông số quá trình theo shot, Setpoint = giá trị cài đặt, Monitor = theo dõi định kỳ */
IF OBJECT_ID(N'dbo.ParamCurrent') IS NULL
CREATE TABLE dbo.ParamCurrent (
    MachineId  int           NOT NULL CONSTRAINT FK_ParamCurrent_Machine REFERENCES dbo.Machine(MachineId),
    ParamName  nvarchar(100) NOT NULL,
    Kind       varchar(10)   NOT NULL CONSTRAINT DF_ParamCurrent_Kind DEFAULT ('Process'),
    Value      float         NULL,
    UpdatedAt  datetime2(0)  NOT NULL,
    CONSTRAINT PK_ParamCurrent PRIMARY KEY (MachineId, ParamName)
);
GO

/* Mỗi lần một thông số CÀI ĐẶT (Kind = Setpoint) đổi giá trị = 1 dòng */
IF OBJECT_ID(N'dbo.ParamChange') IS NULL
CREATE TABLE dbo.ParamChange (
    Id         bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ParamChange PRIMARY KEY NONCLUSTERED,
    MachineId  int           NOT NULL CONSTRAINT FK_ParamChange_Machine REFERENCES dbo.Machine(MachineId),
    Ts         datetime2(3)  NOT NULL,
    ParamName  nvarchar(100) NOT NULL,
    OldValue   float         NULL,
    NewValue   float         NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'CX_ParamChange')
    CREATE CLUSTERED INDEX CX_ParamChange ON dbo.ParamChange (MachineId, Ts);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ParamChange_Ts')
    CREATE INDEX IX_ParamChange_Ts ON dbo.ParamChange (Ts) INCLUDE (MachineId, ParamName);
GO

/* Mẫu định kỳ (mặc định 60 giây/lần) của thông số Process + Monitor – có dữ liệu cả khi máy không ra shot */
IF OBJECT_ID(N'dbo.Sample') IS NULL
CREATE TABLE dbo.Sample (
    MachineId  int           NOT NULL,
    Ts         datetime2(0)  NOT NULL,
    Params     nvarchar(max) NOT NULL,     -- JSON {"NozzleTemp":231.5,...}
    CONSTRAINT PK_Sample PRIMARY KEY CLUSTERED (MachineId, Ts)
);
GO

/* Từng cảnh báo của máy: lúc xuất hiện và lúc hết */
IF OBJECT_ID(N'dbo.AlarmLog') IS NULL
CREATE TABLE dbo.AlarmLog (
    Id         bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AlarmLog PRIMARY KEY NONCLUSTERED,
    MachineId  int           NOT NULL CONSTRAINT FK_AlarmLog_Machine REFERENCES dbo.Machine(MachineId),
    StartTime  datetime2(3)  NOT NULL,
    EndTime    datetime2(3)  NULL,
    AlarmNo    int           NULL,
    Message    nvarchar(200) NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'CX_AlarmLog')
    CREATE CLUSTERED INDEX CX_AlarmLog ON dbo.AlarmLog (MachineId, StartTime);
GO

/* ---------- Dọn dữ liệu cũ (thay bản cũ) ---------- */
CREATE OR ALTER PROCEDURE dbo.usp_PurgeOldData
    @KeepShotDays   int = 730,
    @KeepSampleDays int = 180
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @cut datetime2(3) = DATEADD(day, -@KeepShotDays, SYSDATETIME());
    WHILE 1 = 1
    BEGIN
        DELETE TOP (50000) FROM dbo.Shot WHERE Ts < @cut;
        IF @@ROWCOUNT = 0 BREAK;
    END
    SET @cut = DATEADD(day, -@KeepSampleDays, SYSDATETIME());
    WHILE 1 = 1
    BEGIN
        DELETE TOP (50000) FROM dbo.Sample WHERE Ts < @cut;
        IF @@ROWCOUNT = 0 BREAK;
    END
    DELETE FROM dbo.CollectorLog WHERE Ts < DATEADD(day, -90, SYSDATETIME());
    /* ParamChange, AlarmLog, StatusEvent, OeeShift, AuditLog: giữ lại (nhỏ) */
END
GO

/* ---------- Tài khoản SQL cho dịch vụ web MesWeb ---------- */
USE master;
GO
/* Mật khẩu lấy từ MatKhau.txt (biến sqlcmd MK_APP do install_database.bat truyền vào) */
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'mes_app')
    CREATE LOGIN mes_app WITH PASSWORD = '$(MK_APP)', CHECK_POLICY = OFF, DEFAULT_DATABASE = MES
ELSE
    ALTER LOGIN mes_app WITH PASSWORD = '$(MK_APP)';
GO
USE MES;
GO
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'mes_app')
    CREATE USER mes_app FOR LOGIN mes_app;
GO
/* Đọc mọi bảng; chỉ được sửa danh mục và dữ liệu nhập tay – KHÔNG sửa/xóa được lịch sử shot, thông số, cảnh báo */
GRANT SELECT ON SCHEMA::dbo TO mes_app;
GRANT EXECUTE ON OBJECT::dbo.usp_CalcOee TO mes_app;
GRANT INSERT, UPDATE, DELETE ON dbo.Machine    TO mes_app;
GRANT INSERT, UPDATE, DELETE ON dbo.Mold       TO mes_app;
GRANT INSERT, UPDATE, DELETE ON dbo.MoldChange TO mes_app;
GRANT INSERT, UPDATE, DELETE ON dbo.Shift      TO mes_app;
GRANT INSERT, UPDATE, DELETE ON dbo.ShiftBreak TO mes_app;
GRANT INSERT, UPDATE, DELETE ON dbo.StopReason TO mes_app;
GRANT INSERT, UPDATE, DELETE ON dbo.Reject     TO mes_app;
GRANT INSERT, UPDATE         ON dbo.AppUser    TO mes_app;
GRANT INSERT                 ON dbo.AuditLog   TO mes_app;
GRANT UPDATE (ReasonCode, Note, UpdatedBy) ON dbo.StatusEvent TO mes_app;
GO
PRINT N'05_Upgrade_v2: xong';
GO

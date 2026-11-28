/* 12_MoldCondition.sql – ĐIỀU KIỆN ĐÚC THEO KHUÔN + SỐ MÁY (18/11/2026).
   - MoldCondition       : mỗi phiên bản = 1 bộ thông số CÀI ĐẶT (Kind = Setpoint) của 1 khuôn trên 1 máy.
       Source  MOUNT  = tự chụp sau khi lắp khuôn (máy đã chạy ổn định)
               CHANGE = tự chụp sau khi đổi thông số (gom các lần đổi liên tiếp thành 1 phiên bản)
               MANUAL = kỹ sư bấm "Lưu bộ hiện tại"
       IsStd = 1 : ĐIỀU KIỆN CHUẨN đã duyệt (mỗi cặp khuôn + máy tối đa 1 bản chuẩn – web kiểm soát).
   - MoldConditionValue  : giá trị từng thông số của phiên bản.
   - usp_MoldConditionSnapshot : MesWeb gọi mỗi 60 giây (tự động) hoặc khi bấm lưu tay (@Force = 1).
       Tự chụp khi: máy đang lắp khuôn, thông số cập nhật trong 5 phút gần nhất, không đổi thông số trong 2 phút,
       đã ra ≥ N shot kể từ lúc lắp khuôn / lần đổi cuối (N = Cài đặt hệ thống → condStableShots, mặc định 20 – 28/11/2026:
       trước đây 3 shot nên chạy thử đổi thông số liên tục sinh ra rất nhiều phiên bản), và bộ thông số KHÁC phiên bản gần nhất của khuôn + máy đó.
   - Lịch sử thay đổi theo khuôn: lấy từ ParamChange + vw_MoldInterval (không lưu trùng).
   Chạy lại được nhiều lần. */
USE MES;
GO
SET NOCOUNT ON;
GO
IF OBJECT_ID(N'dbo.MoldCondition') IS NULL
CREATE TABLE dbo.MoldCondition (
    Id           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MoldCondition PRIMARY KEY,
    MoldId       int           NOT NULL CONSTRAINT FK_MoldCondition_Mold REFERENCES dbo.Mold(MoldId),
    MachineId    int           NOT NULL CONSTRAINT FK_MoldCondition_Machine REFERENCES dbo.Machine(MachineId),
    Ts           datetime2(0)  NOT NULL,                 -- lúc chụp
    ValidFrom    datetime2(0)  NULL,                     -- bộ thông số có hiệu lực từ (lắp khuôn / lần đổi cuối)
    Source       varchar(10)   NOT NULL CONSTRAINT CK_MoldCondition_Source CHECK (Source IN ('MOUNT', 'CHANGE', 'MANUAL')),
    ParamCount   int           NOT NULL,
    ChangedCount int           NULL,                     -- số thông số khác phiên bản trước (NULL = bản đầu tiên)
    IsStd        bit           NOT NULL CONSTRAINT DF_MoldCondition_IsStd DEFAULT (0),
    StdBy        nvarchar(50)  NULL,
    StdAt        datetime2(0)  NULL,
    Note         nvarchar(300) NULL,
    CreatedBy    nvarchar(50)  NULL,
    CreatedAt    datetime2(0)  NOT NULL CONSTRAINT DF_MoldCondition_Created DEFAULT (SYSDATETIME())
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldCondition_Mold')
    CREATE INDEX IX_MoldCondition_Mold ON dbo.MoldCondition (MoldId, MachineId, Ts DESC) INCLUDE (IsStd);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldCondition_Machine')
    CREATE INDEX IX_MoldCondition_Machine ON dbo.MoldCondition (MachineId, Ts DESC) INCLUDE (MoldId, IsStd);
GO
IF OBJECT_ID(N'dbo.MoldConditionValue') IS NULL
CREATE TABLE dbo.MoldConditionValue (
    ConditionId int           NOT NULL CONSTRAINT FK_MoldConditionValue_Cond REFERENCES dbo.MoldCondition(Id) ON DELETE CASCADE,
    ParamName   nvarchar(100) NOT NULL,
    Value       float         NULL,
    CONSTRAINT PK_MoldConditionValue PRIMARY KEY (ConditionId, ParamName)
);
GO

CREATE OR ALTER PROCEDURE dbo.usp_MoldConditionSnapshot
    @MachineId int = NULL,            -- NULL = mọi máy đang bật
    @Force     bit = 0,               -- 1 = lưu tay: bỏ qua điều kiện ổn định / không đổi
    @User      nvarchar(50)  = NULL,
    @Note      nvarchar(300) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @now datetime2(0) = SYSDATETIME();
    DECLARE @minShots int = 20;                                          -- số shot chạy ổn định tối thiểu sau lần đổi thông số cuối (28/11/2026)
    IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
        SET @minShots = ISNULL(TRY_CAST(JSON_VALUE((SELECT CASE WHEN ISJSON(Value) = 1 THEN Value END FROM dbo.WebSetting WHERE Name = N'System'), '$.condStableShots') AS int), 20);
    IF @minShots < 1 SET @minShots = 1;
    DECLARE @out TABLE (ConditionId int, MachineId int, MoldId int, Source varchar(10), ChangedCount int NULL);

    DECLARE @c TABLE (RowNo int IDENTITY(1,1), MachineId int, MoldId int, MountStart datetime2(0));
    INSERT @c (MachineId, MoldId, MountStart)
    SELECT m.MachineId, cm.MoldId, cm.StartTime
    FROM dbo.Machine m
    CROSS APPLY (SELECT TOP (1) mc.MoldId, mc.StartTime FROM dbo.MoldChange mc
                 WHERE mc.MachineId = m.MachineId AND mc.StartTime <= @now ORDER BY mc.StartTime DESC, mc.Id DESC) cm
    WHERE cm.MoldId IS NOT NULL
      AND (@MachineId IS NULL OR m.MachineId = @MachineId)
      AND (@MachineId IS NOT NULL OR m.Enabled = 1);

    IF @Force = 1 AND NOT EXISTS (SELECT 1 FROM @c)
    BEGIN
        RAISERROR (N'Máy này hiện không lắp khuôn – ghi Thay khuôn trước khi lưu điều kiện đúc.', 16, 1);
        RETURN;
    END

    DECLARE @i int = 1, @n int = (SELECT COUNT(*) FROM @c);
    WHILE @i <= @n
    BEGIN
        DECLARE @mach int, @mold int, @mount datetime2(0), @lastChg datetime2(3), @fresh datetime2(0),
                @base datetime2(3), @shots bigint, @prev int, @diff int, @cnt int, @src varchar(10), @newId int;
        SELECT @mach = MachineId, @mold = MoldId, @mount = MountStart FROM @c WHERE RowNo = @i;
        SET @i += 1;

        SELECT @cnt = COUNT(*), @fresh = MAX(UpdatedAt)
        FROM dbo.ParamCurrent WHERE MachineId = @mach AND Kind = 'Setpoint' AND Value IS NOT NULL;
        IF @cnt = 0
        BEGIN
            IF @Force = 1 BEGIN RAISERROR (N'Máy chưa có thông số cài đặt nào (dịch vụ thu thập chưa đọc được).', 16, 1); RETURN; END
            CONTINUE;
        END

        SELECT @lastChg = MAX(Ts) FROM dbo.ParamChange WHERE MachineId = @mach;
        SET @base = CASE WHEN @lastChg IS NOT NULL AND @lastChg > @mount THEN @lastChg ELSE @mount END;

        IF @Force = 0
        BEGIN
            IF @fresh < DATEADD(minute, -5, @now) CONTINUE;                    -- thông số cũ (máy mất kết nối)
            IF @base > DATEADD(minute, -2, @now) CONTINUE;                     -- vừa lắp khuôn / vừa đổi thông số
            SELECT @shots = ISNULL(SUM(CAST(ShotDelta AS bigint)), 0) FROM dbo.Shot WHERE MachineId = @mach AND Ts > @base;
            IF @shots < @minShots CONTINUE;                                    -- chưa chạy ổn định (đổi thông số chạy thử chưa đủ số shot → không lưu phiên bản)
        END

        SET @prev = (SELECT TOP (1) Id FROM dbo.MoldCondition WHERE MoldId = @mold AND MachineId = @mach ORDER BY Ts DESC, Id DESC);
        SET @diff = NULL;
        IF @prev IS NOT NULL
            SELECT @diff = COUNT(*)
            FROM (SELECT ParamName, Value FROM dbo.ParamCurrent WHERE MachineId = @mach AND Kind = 'Setpoint' AND Value IS NOT NULL) cur
            FULL JOIN (SELECT ParamName, Value FROM dbo.MoldConditionValue WHERE ConditionId = @prev) pv ON pv.ParamName = cur.ParamName
            WHERE cur.ParamName IS NULL OR pv.ParamName IS NULL
               OR (cur.Value IS NULL AND pv.Value IS NOT NULL) OR (cur.Value IS NOT NULL AND pv.Value IS NULL)
               OR ABS(cur.Value - pv.Value) > 1e-6;
        IF @Force = 0 AND @prev IS NOT NULL AND @diff = 0 CONTINUE;          -- không có gì mới

        SET @src = CASE WHEN @Force = 1 THEN 'MANUAL'
                        WHEN EXISTS (SELECT 1 FROM dbo.MoldCondition WHERE MoldId = @mold AND MachineId = @mach AND Ts >= @mount) THEN 'CHANGE'
                        ELSE 'MOUNT' END;

        BEGIN TRAN;
        INSERT dbo.MoldCondition (MoldId, MachineId, Ts, ValidFrom, Source, ParamCount, ChangedCount, Note, CreatedBy)
        VALUES (@mold, @mach, @now, @base, @src, @cnt, @diff, @Note, ISNULL(@User, N'(tự động)'));
        SET @newId = SCOPE_IDENTITY();
        INSERT dbo.MoldConditionValue (ConditionId, ParamName, Value)
        SELECT @newId, ParamName, Value FROM dbo.ParamCurrent WHERE MachineId = @mach AND Kind = 'Setpoint' AND Value IS NOT NULL;
        COMMIT;
        INSERT @out VALUES (@newId, @mach, @mold, @src, @diff);
    END

    SELECT ConditionId, MachineId, MoldId, Source, ChangedCount FROM @out;
END
GO

/* MesWeb (mes_app): chạy thủ tục chụp; chỉ được sửa cờ chuẩn + ghi chú, không sửa giá trị đã lưu */
IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'mes_app')
BEGIN
    GRANT EXECUTE ON OBJECT::dbo.usp_MoldConditionSnapshot TO mes_app;
    GRANT UPDATE (IsStd, StdBy, StdAt, Note) ON dbo.MoldCondition TO mes_app;
END
GO
PRINT N'12_MoldCondition: xong';
GO

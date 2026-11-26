/* 42_CaiDatHeThong.sql – (26/11/2026) Cài đặt hệ thống trên web: anh Sơn – mọi tuỳ chọn để Quản trị cài trên giao diện, không sửa code.
   1. dbo.usp_PurgeOldData: thời hạn giữ đọc từ WebSetting 'System' (keepShotDays, keepSampleDays, keepEventDays, keepNotifyDays,
      keepCollectorLogDays) – tham số truyền vào (nếu có) vẫn được ưu tiên; chưa cài đặt = như cũ (730 / 180 / 730 / 90 / 90).
   2. dbo.vw_MoldShotStatus: Sắp hạn / Quá hạn bảo dưỡng theo ĐÚNG ngưỡng của thông báo (Hệ thống → Thông báo: MOLD_DUE / MOLD_OVER,
      mặc định 90 % / 100 %); chu kỳ bảo dưỡng khi khuôn chưa khai = moldDefaultMaint (mặc định 50 000).
   3. Danh mục mới (sửa ở Danh mục): dbo.ParamGroup + dbo.ParamLabel (nhóm + tên tiếng Việt của thông số máy – trước nằm cứng trong app.js),
      dbo.RejectKind (loại phế khi nhập SP lỗi – trước cố định 2 loại). Bỏ ràng buộc Reject.Kind IN (0,1).
   Chạy lại nhiều lần không sao (chỉ thêm dòng chưa có, không ghi đè tên đã sửa). */
USE MES;
GO
/* ---------- 1. dọn dữ liệu theo cài đặt ---------- */
CREATE OR ALTER PROCEDURE dbo.usp_PurgeOldData
    @KeepShotDays   int = NULL,
    @KeepSampleDays int = NULL,
    @KeepEventDays  int = NULL,      -- StatusEvent, AlarmLog, AuditLog
    @KeepNotifyDays int = NULL,      -- Notification + NotificationUser
    @Batch          int = 4000
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @cfg nvarchar(max) = (SELECT CASE WHEN ISJSON(Value) = 1 THEN Value END FROM dbo.WebSetting WHERE Name = N'System');
    DECLARE @KeepLogDays int = ISNULL(TRY_CAST(JSON_VALUE(@cfg, '$.keepCollectorLogDays') AS int), 90);
    SET @KeepShotDays   = ISNULL(@KeepShotDays,   ISNULL(TRY_CAST(JSON_VALUE(@cfg, '$.keepShotDays') AS int), 730));
    SET @KeepSampleDays = ISNULL(@KeepSampleDays, ISNULL(TRY_CAST(JSON_VALUE(@cfg, '$.keepSampleDays') AS int), 180));
    SET @KeepEventDays  = ISNULL(@KeepEventDays,  ISNULL(TRY_CAST(JSON_VALUE(@cfg, '$.keepEventDays') AS int), 730));
    SET @KeepNotifyDays = ISNULL(@KeepNotifyDays, ISNULL(TRY_CAST(JSON_VALUE(@cfg, '$.keepNotifyDays') AS int), 90));
    -- an toàn: không xóa quá gần (giống giới hạn trên trang Cài đặt hệ thống)
    IF @KeepShotDays < 30 SET @KeepShotDays = 30;  IF @KeepSampleDays < 7 SET @KeepSampleDays = 7;
    IF @KeepEventDays < 30 SET @KeepEventDays = 30; IF @KeepNotifyDays < 7 SET @KeepNotifyDays = 7; IF @KeepLogDays < 7 SET @KeepLogDays = 7;
    PRINT CONCAT(N'Giữ: shot ', @KeepShotDays, N' · mẫu ', @KeepSampleDays, N' · sự kiện ', @KeepEventDays, N' · thông báo ', @KeepNotifyDays, N' · nhật ký collector ', @KeepLogDays, N' ngày');
    DECLARE @cut datetime2(3), @n int, @tot int;

    SET @cut = DATEADD(day, -@KeepShotDays, SYSDATETIME()); SET @tot = 0;
    WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.Shot WHERE Ts < @cut; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
    PRINT CONCAT(N'Shot: xóa ', @tot);

    SET @cut = DATEADD(day, -@KeepSampleDays, SYSDATETIME()); SET @tot = 0;
    WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.Sample WHERE Ts < @cut; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
    PRINT CONCAT(N'Sample: xóa ', @tot);

    DELETE FROM dbo.CollectorLog WHERE Ts < DATEADD(day, -@KeepLogDays, SYSDATETIME());

    /* StatusEvent: giữ lần cuối trước mốc của mỗi máy (trạng thái đầu kỳ cho OEE / Lý do dừng) */
    SET @cut = DATEADD(day, -@KeepEventDays, SYSDATETIME()); SET @tot = 0;
    WHILE 1 = 1
    BEGIN
        DELETE TOP (@Batch) e FROM dbo.StatusEvent e
        WHERE e.StartTime < @cut
          AND EXISTS (SELECT 1 FROM dbo.StatusEvent n WHERE n.MachineId = e.MachineId AND n.StartTime < @cut AND (n.StartTime > e.StartTime OR (n.StartTime = e.StartTime AND n.Id > e.Id)));
        SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK;
    END
    PRINT CONCAT(N'StatusEvent: xóa ', @tot);

    SET @tot = 0;
    WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.AlarmLog WHERE StartTime < @cut AND EndTime IS NOT NULL; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
    PRINT CONCAT(N'AlarmLog: xóa ', @tot);

    SET @tot = 0;
    WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.AuditLog WHERE Ts < @cut; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
    PRINT CONCAT(N'AuditLog: xóa ', @tot);

    IF OBJECT_ID(N'dbo.Notification') IS NOT NULL
    BEGIN
        SET @cut = DATEADD(day, -@KeepNotifyDays, SYSDATETIME()); SET @tot = 0;
        WHILE 1 = 1   -- NotificationUser xóa theo (ON DELETE CASCADE)
        BEGIN DELETE TOP (@Batch / 10) FROM dbo.Notification WHERE CreatedAt < @cut AND ResolvedAt IS NOT NULL; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
        PRINT CONCAT(N'Notification: xóa ', @tot);
    END

    IF OBJECT_ID(N'dbo.LoginToken') IS NOT NULL DELETE FROM dbo.LoginToken WHERE ExpiresAt < SYSDATETIME();
END
GO

/* ---------- 2. trạng thái bảo dưỡng khuôn theo ngưỡng của thông báo ---------- */
CREATE OR ALTER VIEW dbo.vw_MoldShotStatus AS
WITH cfg AS (
    SELECT ISNULL(TRY_CAST((SELECT CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.moldDefaultMaint') END FROM dbo.WebSetting WHERE Name = N'System') AS int), 50000) AS DefMaint,
           ISNULL(TRY_CAST((SELECT CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.rules.MOLD_DUE.thr') END FROM dbo.WebSetting WHERE Name = N'Notify') AS float), 90) AS DuePct,
           ISNULL(TRY_CAST((SELECT CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.rules.MOLD_OVER.thr') END FROM dbo.WebSetting WHERE Name = N'Notify') AS float), 100) AS OverPct
), b AS (
    SELECT md.MoldId, md.Code, md.Model, md.Item, md.MoldNo, md.ProductName, md.Cavity, md.Active, md.NoCounter,
           ISNULL(md.MaintIntervalShots, cfg.DefMaint) AS MaintIntervalShots,
           lr.CounterValue AS LastValue, lr.ReadAt AS LastReadAt, lr.Kind AS LastKind,
           mt.ReadAt AS MaintAt, mt.CounterValue AS MaintValue,
           cur.MachineId AS MountedMachineId, cur.StartTime AS MountedSince,
           (SELECT MIN(t) FROM (SELECT MIN(c.ReadAt) AS t FROM dbo.MoldCounter c WHERE c.MoldId = md.MoldId
                                UNION ALL SELECT MIN(mc.StartTime) FROM dbo.MoldChange mc WHERE mc.MoldId = md.MoldId) z) AS FirstAt
    FROM dbo.Mold md CROSS JOIN cfg
    OUTER APPLY (SELECT TOP (1) c.CounterValue, c.ReadAt, c.Kind FROM dbo.MoldCounter c
                 WHERE c.MoldId = md.MoldId AND c.CounterValue IS NOT NULL ORDER BY c.ReadAt DESC, c.Id DESC) lr
    OUTER APPLY (SELECT TOP (1) c.ReadAt, c.CounterValue FROM dbo.MoldCounter c
                 WHERE c.MoldId = md.MoldId AND c.Kind = 'Maint' ORDER BY c.ReadAt DESC, c.Id DESC) mt
    OUTER APPLY (SELECT TOP (1) i.MachineId, i.StartTime FROM dbo.vw_MoldInterval i
                 WHERE i.MoldId = md.MoldId AND i.EndTime IS NULL AND i.StartTime <= SYSDATETIME() ORDER BY i.StartTime DESC) cur
), e AS (
    SELECT b.*, bt.BaseAt,
           CASE WHEN b.LastValue IS NOT NULL THEN b.LastValue + ISNULL(est.Shots, 0) END AS EstValue,
           ISNULL(sm.Shots, 0) AS ShotsSinceMaint,
           CASE WHEN b.MaintAt IS NULL THEN 1 ELSE 0 END AS NoMaintBase,
           (SELECT COUNT(*) FROM dbo.MoldCounter c WHERE c.MoldId = b.MoldId AND c.Status = 'Pending') AS PendingCount,
           (SELECT COUNT(*) FROM dbo.MoldCounter c WHERE c.MoldId = b.MoldId AND c.Status = 'Missing') AS MissingCount
    FROM b
    CROSS APPLY (SELECT ISNULL(b.MaintAt, b.FirstAt) AS BaseAt) bt
    OUTER APPLY (SELECT SUM(n.Shots) AS Shots FROM dbo.vw_MoldInterval i
                 CROSS APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh
                              WHERE sh.MachineId = i.MachineId
                                AND sh.Ts >= CASE WHEN i.StartTime > b.LastReadAt THEN i.StartTime ELSE b.LastReadAt END
                                AND sh.Ts < ISNULL(i.EndTime, SYSDATETIME())) n
                 WHERE b.LastReadAt IS NOT NULL AND i.MoldId = b.MoldId AND ISNULL(i.EndTime, '99991231') > b.LastReadAt
                   AND i.StartTime <= SYSDATETIME()) est
    OUTER APPLY (SELECT SUM(v.Shots) AS Shots
                 FROM dbo.vw_MoldShotInterval si
                 OUTER APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh
                              WHERE si.StartTime < bt.BaseAt AND sh.MachineId = si.MachineId
                                AND sh.Ts >= bt.BaseAt AND sh.Ts < ISNULL(si.EndTime, SYSDATETIME())) p
                 CROSS APPLY (SELECT CASE WHEN si.StartTime >= bt.BaseAt THEN si.UsedShots ELSE ISNULL(p.Shots, 0) END AS Shots) v
                 WHERE bt.BaseAt IS NOT NULL AND si.MoldId = b.MoldId AND ISNULL(si.EndTime, '99991231') > bt.BaseAt) sm
)
SELECT e.*,
       CAST(e.ShotsSinceMaint * 1.0 / e.MaintIntervalShots AS decimal(9,4)) AS MaintPct,
       CASE WHEN e.ShotsSinceMaint >= e.MaintIntervalShots * cfg.OverPct / 100.0 THEN 2
            WHEN e.ShotsSinceMaint >= e.MaintIntervalShots * cfg.DuePct / 100.0 THEN 1 ELSE 0 END AS MaintLevel
FROM e CROSS JOIN cfg;
GO

/* ---------- 3. danh mục: nhóm + tên thông số, loại phế ---------- */
IF OBJECT_ID(N'dbo.ParamGroup') IS NULL
    CREATE TABLE dbo.ParamGroup (
        Name      nvarchar(50) NOT NULL CONSTRAINT PK_ParamGroup PRIMARY KEY,
        SortOrder int          NOT NULL CONSTRAINT DF_ParamGroup_Sort DEFAULT (100)
    );
IF OBJECT_ID(N'dbo.ParamLabel') IS NULL
    CREATE TABLE dbo.ParamLabel (
        ParamName nvarchar(60)  NOT NULL CONSTRAINT PK_ParamLabel PRIMARY KEY,   -- tên tag trong mẫu cấu hình máy (vd. InjSpeed1)
        GroupName nvarchar(50)  NOT NULL,
        Label     nvarchar(150) NOT NULL,
        SortOrder int           NOT NULL CONSTRAINT DF_ParamLabel_Sort DEFAULT (10000)
    );
IF OBJECT_ID(N'dbo.RejectKind') IS NULL
    CREATE TABLE dbo.RejectKind (
        Kind      tinyint      NOT NULL CONSTRAINT PK_RejectKind PRIMARY KEY,
        Name      nvarchar(60) NOT NULL,
        IsStartup bit          NOT NULL CONSTRAINT DF_RejectKind_Startup DEFAULT (0),   -- 1 = phế khởi động / chỉnh máy (tách khỏi Lỗi ở Phân tích)
        SortOrder int          NOT NULL CONSTRAINT DF_RejectKind_Sort DEFAULT (100),
        Active    bit          NOT NULL CONSTRAINT DF_RejectKind_Active DEFAULT (1)
    );
GO
INSERT dbo.ParamGroup (Name, SortOrder)
SELECT v.Name, v.SortOrder FROM (VALUES
    (N'Phun', 10),
    (N'Giữ áp', 20),
    (N'Lấy nhựa / làm nguội', 30),
    (N'Nhiệt độ', 40),
    (N'Khuôn / kẹp', 50),
    (N'Đẩy', 60),
    (N'Khác', 70)
) v (Name, SortOrder) WHERE NOT EXISTS (SELECT 1 FROM dbo.ParamGroup g WHERE g.Name = v.Name);

INSERT dbo.ParamLabel (ParamName, GroupName, Label, SortOrder)
SELECT v.ParamName, v.GroupName, v.Label, v.SortOrder FROM (VALUES
    (N'InjAccel', N'Phun', N'Gia tốc phun user (mm/s²)', 10),
    (N'InjAccelMode', N'Phun', N'Chế độ gia tốc phun', 20),
    (N'InjSteps', N'Phun', N'Số bước phun', 30),
    (N'SwitchMode', N'Phun', N'Chế độ chuyển V-P', 40),
    (N'InjSpeed1', N'Phun', N'Tốc độ phun 1', 50),
    (N'InjSpeed2', N'Phun', N'Tốc độ phun 2', 60),
    (N'InjSpeed3', N'Phun', N'Tốc độ phun 3', 70),
    (N'InjSpeed4', N'Phun', N'Tốc độ phun 4', 80),
    (N'InjSpeed5', N'Phun', N'Tốc độ phun 5', 90),
    (N'InjSpeed6', N'Phun', N'Tốc độ phun 6', 100),
    (N'InjSpeed7', N'Phun', N'Tốc độ phun 7', 110),
    (N'InjSpeed8', N'Phun', N'Tốc độ phun 8', 120),
    (N'InjSpeed9', N'Phun', N'Tốc độ phun 9', 130),
    (N'InjSpeed10', N'Phun', N'Tốc độ phun 10', 140),
    (N'InjPos1', N'Phun', N'Vị trí đổi tốc độ phun 1', 150),
    (N'InjPos2', N'Phun', N'Vị trí đổi tốc độ phun 2', 160),
    (N'InjPos3', N'Phun', N'Vị trí đổi tốc độ phun 3', 170),
    (N'InjPos4', N'Phun', N'Vị trí đổi tốc độ phun 4', 180),
    (N'InjPos5', N'Phun', N'Vị trí đổi tốc độ phun 5', 190),
    (N'InjPos6', N'Phun', N'Vị trí đổi tốc độ phun 6', 200),
    (N'InjPos7', N'Phun', N'Vị trí đổi tốc độ phun 7', 210),
    (N'InjPos8', N'Phun', N'Vị trí đổi tốc độ phun 8', 220),
    (N'InjPos9', N'Phun', N'Vị trí đổi tốc độ phun 9', 230),
    (N'VPPos', N'Phun', N'Vị trí chuyển V-P', 240),
    (N'InjPressMax', N'Phun', N'Áp phun tối đa', 250),
    (N'InjTimeMax', N'Phun', N'Thời gian phun tối đa', 260),
    (N'HoldSpeedMax', N'Phun', N'Tốc độ giữ áp tối đa', 270),
    (N'HoldSteps', N'Giữ áp', N'Số bước giữ áp', 280),
    (N'HoldPress1', N'Giữ áp', N'Áp giữ 1', 290),
    (N'HoldTime1', N'Giữ áp', N'Thời gian giữ áp 1', 300),
    (N'HoldPress2', N'Giữ áp', N'Áp giữ 2', 310),
    (N'HoldTime2', N'Giữ áp', N'Thời gian giữ áp 2', 320),
    (N'HoldPress3', N'Giữ áp', N'Áp giữ 3', 330),
    (N'HoldTime3', N'Giữ áp', N'Thời gian giữ áp 3', 340),
    (N'HoldPress4', N'Giữ áp', N'Áp giữ 4', 350),
    (N'HoldTime4', N'Giữ áp', N'Thời gian giữ áp 4', 360),
    (N'HoldPress5', N'Giữ áp', N'Áp giữ 5', 370),
    (N'HoldTime5', N'Giữ áp', N'Thời gian giữ áp 5', 380),
    (N'HoldPress6', N'Giữ áp', N'Áp giữ 6', 390),
    (N'HoldTime6', N'Giữ áp', N'Thời gian giữ áp 6', 400),
    (N'PreRecPress', N'Lấy nhựa / làm nguội', N'Áp trước lấy nhựa', 410),
    (N'PreRecTime', N'Lấy nhựa / làm nguội', N'Thời gian trước lấy nhựa', 420),
    (N'RecSteps', N'Lấy nhựa / làm nguội', N'Số bước lấy nhựa', 430),
    (N'RecOnOff', N'Lấy nhựa / làm nguội', N'Lấy nhựa bật/tắt', 440),
    (N'BackPress1', N'Lấy nhựa / làm nguội', N'Áp lưng 1', 450),
    (N'ScrewRpm1', N'Lấy nhựa / làm nguội', N'Tốc độ trục vít 1', 460),
    (N'BackPress2', N'Lấy nhựa / làm nguội', N'Áp lưng 2', 470),
    (N'ScrewRpm2', N'Lấy nhựa / làm nguội', N'Tốc độ trục vít 2', 480),
    (N'BackPress3', N'Lấy nhựa / làm nguội', N'Áp lưng 3', 490),
    (N'ScrewRpm3', N'Lấy nhựa / làm nguội', N'Tốc độ trục vít 3', 500),
    (N'BackPress4', N'Lấy nhựa / làm nguội', N'Áp lưng 4', 510),
    (N'ScrewRpm4', N'Lấy nhựa / làm nguội', N'Tốc độ trục vít 4', 520),
    (N'BackPress5', N'Lấy nhựa / làm nguội', N'Áp lưng 5', 530),
    (N'ScrewRpm5', N'Lấy nhựa / làm nguội', N'Tốc độ trục vít 5', 540),
    (N'BackPress6', N'Lấy nhựa / làm nguội', N'Áp lưng 6', 550),
    (N'ScrewRpm6', N'Lấy nhựa / làm nguội', N'Tốc độ trục vít 6', 560),
    (N'RecPos1', N'Lấy nhựa / làm nguội', N'Vị trí lấy nhựa 1', 570),
    (N'RecPos2', N'Lấy nhựa / làm nguội', N'Vị trí lấy nhựa 2', 580),
    (N'RecPos3', N'Lấy nhựa / làm nguội', N'Vị trí lấy nhựa 3', 590),
    (N'RecPos4', N'Lấy nhựa / làm nguội', N'Vị trí lấy nhựa 4', 600),
    (N'RecPos5', N'Lấy nhựa / làm nguội', N'Vị trí lấy nhựa 5', 610),
    (N'RecSwitchPos', N'Lấy nhựa / làm nguội', N'Vị trí chuyển lấy nhựa', 620),
    (N'RecStroke', N'Lấy nhựa / làm nguội', N'Hành trình lấy nhựa', 630),
    (N'Decompress', N'Lấy nhựa / làm nguội', N'Hút lui', 640),
    (N'DecompSpeed', N'Lấy nhựa / làm nguội', N'Tốc độ hút lui', 650),
    (N'ManRecPos', N'Lấy nhựa / làm nguội', N'Vị trí lấy nhựa (tay)', 660),
    (N'ManBackPress', N'Lấy nhựa / làm nguội', N'Áp lưng (tay)', 670),
    (N'ManScrewRpm', N'Lấy nhựa / làm nguội', N'Tốc độ trục vít (tay)', 680),
    (N'CoolTime', N'Lấy nhựa / làm nguội', N'Thời gian làm nguội', 690),
    (N'TempNozzle', N'Nhiệt độ', N'Nhiệt độ vòi phun', 700),
    (N'TempN1', N'Nhiệt độ', N'Nhiệt độ xi lanh N1', 710),
    (N'TempN2', N'Nhiệt độ', N'Nhiệt độ xi lanh N2', 720),
    (N'TempN3', N'Nhiệt độ', N'Nhiệt độ xi lanh N3', 730),
    (N'TempHopper', N'Nhiệt độ', N'Nhiệt độ họng liệu', 740),
    (N'ClampForce', N'Khuôn / kẹp', N'Lực kẹp (Ton)', 750),
    (N'MoldOpenDelay', N'Khuôn / kẹp', N'Trễ mở khuôn', 760),
    (N'MoldProtectTime', N'Khuôn / kẹp', N'Thời gian bảo vệ khuôn', 770),
    (N'MoldClosePos1', N'Khuôn / kẹp', N'Vị trí đóng khuôn 1', 780),
    (N'MoldProtectPos', N'Khuôn / kẹp', N'Vị trí bảo vệ khuôn', 790),
    (N'MoldTouchPos', N'Khuôn / kẹp', N'Vị trí chạm khuôn', 800),
    (N'MoldOpenPos1', N'Khuôn / kẹp', N'Vị trí mở khuôn 1', 810),
    (N'MoldOpenPos2', N'Khuôn / kẹp', N'Vị trí mở khuôn 2', 820),
    (N'MoldOpenPos3', N'Khuôn / kẹp', N'Vị trí mở khuôn 3', 830),
    (N'MoldOpenFull', N'Khuôn / kẹp', N'Vị trí mở hết', 840),
    (N'EjectFwdTime', N'Đẩy', N'Đẩy – đợi tiến', 850),
    (N'EjectDelay', N'Đẩy', N'Đẩy – trễ', 860),
    (N'EjectRetWait', N'Đẩy', N'Đẩy – đợi lùi', 870),
    (N'InjPAlarmMode', N'Phun', N'Lỗi áp phun – chế độ (2 bật, 0 tắt)', 880),
    (N'InjPressAlarm', N'Phun', N'Lỗi áp phun – cài đặt', 890),
    (N'InjDelay', N'Giữ áp', N'Dừng trước phun', 900),
    (N'HeatScrewOn', N'Nhiệt độ', N'Nhiệt trục vít bật/tắt (1 bật)', 910),
    (N'HeatSyncMode', N'Nhiệt độ', N'Điều khiển nhiệt đồng bộ (0/1/11/21)', 920),
    (N'HeatNozzleOn', N'Nhiệt độ', N'Nhiệt vòi phun bật/tắt (3 bật, 2 tắt)', 930),
    (N'HeatN1On', N'Nhiệt độ', N'Nhiệt N1 bật/tắt (3 bật, 2 tắt)', 940),
    (N'HeatN2On', N'Nhiệt độ', N'Nhiệt N2 bật/tắt (3 bật, 2 tắt)', 950),
    (N'HeatN3On', N'Nhiệt độ', N'Nhiệt N3 bật/tắt (3 bật, 2 tắt)', 960),
    (N'HeatHopperOn', N'Nhiệt độ', N'Nhiệt họng liệu bật/tắt (3 bật, 2 tắt)', 970),
    (N'MoldCloseSteps', N'Khuôn / kẹp', N'Số bước đóng khuôn', 980),
    (N'MoldOpenSteps', N'Khuôn / kẹp', N'Số bước mở khuôn', 990),
    (N'EjectMode', N'Đẩy', N'Chế độ đẩy (0 tắt,1 1 bước,2–4 2 bước A–C,98 2 bước D)', 1000),
    (N'EjectStartMode', N'Đẩy', N'Bắt đầu đẩy (6 mở hết, 4 cài đặt)', 1010),
    (N'EjectStartPos', N'Đẩy', N'Vị trí bắt đầu đẩy', 1020),
    (N'EjectForceMax', N'Đẩy', N'Lực đẩy MAX % (D3068)', 1030),
    (N'EjectForceMax2', N'Đẩy', N'Lực đẩy MAX % (D3070)', 1040),
    (N'ShotCount', N'Khác', N'Bộ đếm shot của máy', 1050),
    (N'CycleTime_s', N'Khác', N'Chu kỳ (s)', 1060),
    (N'InjTime_s', N'Phun', N'Thời gian phun (s)', 1070),
    (N'ChargeTime_s', N'Lấy nhựa / làm nguội', N'Thời gian định lượng (s)', 1080),
    (N'VpTime_s', N'Phun', N'Thời gian tới chuyển V-P (s)', 1090),
    (N'T307_s', N'Khác', N'T307 (s, chưa rõ)', 1100),
    (N'Cushion_mm', N'Phun', N'Đệm nhỏ nhất (mm)', 1110),
    (N'CushionEnd_mm', N'Giữ áp', N'Đệm cuối giữ áp (mm)', 1120),
    (N'ChargeEnd_mm', N'Lấy nhựa / làm nguội', N'Vị trí kết thúc định lượng (mm)', 1130),
    (N'S301_mm', N'Khuôn / kẹp', N'S301 (mm, chưa rõ)', 1140),
    (N'InjPressPeak', N'Phun', N'Áp phun đỉnh', 1150),
    (N'TempH301', N'Nhiệt độ', N'Nhiệt H301 (sau, gần phễu)', 1160),
    (N'TempH302', N'Nhiệt độ', N'Nhiệt H302', 1170),
    (N'TempH304', N'Nhiệt độ', N'Nhiệt H304', 1180),
    (N'TempH305', N'Nhiệt độ', N'Nhiệt H305 (trước, gần đầu phun)', 1190),
    (N'TempH306', N'Nhiệt độ', N'Nhiệt H306', 1200),
    (N'TempH307', N'Nhiệt độ', N'Nhiệt H307 (họng liệu / dầu?)', 1210),
    (N'III1', N'Khác', N'Cờ iii 1', 1220),
    (N'III2', N'Khác', N'Cờ iii 2', 1230),
    (N'III3', N'Khác', N'Cờ iii 3', 1240)
) v (ParamName, GroupName, Label, SortOrder) WHERE NOT EXISTS (SELECT 1 FROM dbo.ParamLabel p WHERE p.ParamName = v.ParamName);

INSERT dbo.RejectKind (Kind, Name, IsStartup, SortOrder)
SELECT v.Kind, v.Name, v.IsStartup, v.SortOrder FROM (VALUES
    (CAST(0 AS tinyint), N'Lỗi sản phẩm', CAST(0 AS bit), 10),
    (CAST(1 AS tinyint), N'Phế khởi động / chỉnh máy', CAST(1 AS bit), 20)
) v (Kind, Name, IsStartup, SortOrder) WHERE NOT EXISTS (SELECT 1 FROM dbo.RejectKind k WHERE k.Kind = v.Kind);

IF OBJECT_ID(N'dbo.CK_Reject_Kind') IS NOT NULL ALTER TABLE dbo.Reject DROP CONSTRAINT CK_Reject_Kind;   -- loại phế theo danh mục RejectKind
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ParamGroup TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ParamLabel TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.RejectKind TO mes_app;
    GRANT SELECT ON dbo.vw_MoldShotStatus TO mes_app;
END
GO
PRINT N'42_CaiDatHeThong: xong';
GO

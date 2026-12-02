/* =====================================================================
   InjectionMES – 64_TiaThongSoShotCu.sql   (02/12/2026)
   Cập nhật dbo.usp_PurgeOldData (từ 42_CaiDatHeThong.sql):
   1. Mặc định giữ mẫu mỗi phút (keepSampleDays): 180 -> 90 ngày.
   2. Tỉa dbo.Shot.Params cũ hơn keepShotParamsDays (mặc định 90 ngày)
      còn 1 shot trong mỗi shotParamsEvery (mặc định 30) shot theo máy;
      không xóa dòng Shot (giữ đủ bộ đếm khuôn / OEE / ShotHour) và bỏ qua
      dòng JSON ngắn <= 200 byte (FANUC).
   3. Mỗi Chủ nhật thu gọn chỉ mục bảng dbo.Shot (REORGANIZE online).
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
/* ---------- dọn dữ liệu + tỉa thông số shot cũ theo cài đặt ---------- */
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
    SET @KeepSampleDays = ISNULL(@KeepSampleDays, ISNULL(TRY_CAST(JSON_VALUE(@cfg, '$.keepSampleDays') AS int), 90));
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

    DECLARE @KeepParamDays int = ISNULL(TRY_CAST(JSON_VALUE(@cfg, '$.keepShotParamsDays') AS int), 90),
            @ParamEvery    int = ISNULL(TRY_CAST(JSON_VALUE(@cfg, '$.shotParamsEvery') AS int), 30);
    IF @KeepParamDays < 7 SET @KeepParamDays = 7; IF @ParamEvery < 1 SET @ParamEvery = 1;
    IF @ParamEvery > 1
    BEGIN
        DECLARE @pcut datetime2(3) = DATEADD(day, -@KeepParamDays, SYSDATETIME()),
                @plo  datetime2(3),
                @m    int;
        SET @plo = DATEADD(day, -30, @pcut);
        SET @tot = 0;
        DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
            SELECT MachineId FROM dbo.Machine;
        OPEN cur;
        FETCH NEXT FROM cur INTO @m;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            ;WITH x AS (
                SELECT Params, ROW_NUMBER() OVER (
                         PARTITION BY CASE WHEN ShotCount IS NULL THEN -1 - Id / @ParamEvery ELSE ShotCount / @ParamEvery END
                         ORDER BY Ts, Id) AS rn
                FROM dbo.Shot
                WHERE MachineId = @m AND Ts >= @plo AND Ts < @pcut)
            UPDATE x SET Params = NULL
            WHERE rn > 1 AND Params IS NOT NULL AND DATALENGTH(Params) > 200;
            SET @tot += @@ROWCOUNT;
            FETCH NEXT FROM cur INTO @m;
        END
        CLOSE cur;
        DEALLOCATE cur;
        PRINT CONCAT(N'Shot: tỉa thông số ', @tot, N' dòng (giữ 1/', @ParamEvery, N', cũ hơn ', @KeepParamDays, N' ngày)');
    END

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

    BEGIN TRY
        IF DATEDIFF(day, '19000107', SYSDATETIME()) % 7 = 0   -- 1900-01-07 là Chủ nhật, không phụ thuộc DATEFIRST
        BEGIN
            ALTER INDEX ALL ON dbo.Shot REORGANIZE;
            PRINT N'Shot: đã thu gọn (REORGANIZE).';
        END
    END TRY
    BEGIN CATCH
        PRINT CONCAT(N'Shot REORGANIZE lỗi: ', ERROR_MESSAGE());
    END CATCH
END
GO
PRINT N'64_TiaThongSoShotCu: xong';
GO

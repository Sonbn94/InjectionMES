/* =====================================================================
   InjectionMES – 67_DonDuLieuVaTuNoi.sql   (03/12/2026, gói S1 – rà soát Collector/SQL B4, B5)
   1. dbo.usp_InheritStopReason: đuôi " (tự nối)" không còn bị cắt cụt khi tên người dài
      (LEFT(UpdatedBy, 41) + N' (tự nối)' thay vì LEFT(UpdatedBy + N' (tự nối)', 50)).
   2. dbo.usp_PurgeOldData (từ 64_TiaThongSoShotCu.sql):
      - Tỉa Shot.Params: bỏ cửa sổ cố định 30 ngày; cận dưới theo máy = mốc đã tỉa dbo.PurgeMark - 7 ngày (chưa có mốc: shot cũ nhất còn Params dài), chia lát 7 ngày (tối đa 120 lát/máy/lần).
      - Sample, StatusEvent, AlarmLog xóa theo từng máy (seek chỉ mục cụm); CollectorLog xóa chia lô.
      - Thêm dọn dbo.DowntimeReasonLog (keepEventDays) và dbo.Notification chưa xử lý cũ hơn 2 x keepNotifyDays.
      - KHÔNG dọn ParamChange, MoldCondition*, Cs* (dữ liệu chất lượng).
   3. Nén PAGE cho StatusEvent, ShotHour, Notification, NotificationUser, ParamChange, MoldConditionValue (bảng nào đã nén thì bỏ qua).
   Script idempotent. CREATE OR ALTER giữ nguyên quyền EXECUTE đã cấp.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO
/* ---------- 1. tự nối lý do dừng ---------- */
CREATE OR ALTER PROCEDURE dbo.usp_InheritStopReason
    @RunSec         int  = NULL,
    @IncludeOffline bit  = NULL,
    @MaxSpanDays    int  = NULL,
    @ReturnSpan     bit  = 0
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now datetime2(3) = SYSDATETIME();

    IF @RunSec IS NULL
    BEGIN
        IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
            SELECT TOP (1) @RunSec = TRY_CAST(JSON_VALUE(Value, '$.runSec') AS int)
            FROM dbo.WebSetting WHERE Name = N'Downtime' AND ISJSON(Value) = 1;
        IF @RunSec IS NULL OR @RunSec < 0 OR @RunSec > 1800 SET @RunSec = 120;
    END

    IF @IncludeOffline IS NULL
    BEGIN
        DECLARE @incStr nvarchar(20) = NULL;
        IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
            SELECT TOP (1) @incStr = JSON_VALUE(Value, '$.dtIncludeOffline')
            FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1;
        SET @IncludeOffline = CASE WHEN LOWER(ISNULL(@incStr, N'true')) IN (N'false', N'0') THEN 0 ELSE 1 END;
    END

    IF @MaxSpanDays IS NULL
    BEGIN
        IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
            SELECT TOP (1) @MaxSpanDays = TRY_CAST(JSON_VALUE(Value, '$.dtInheritMaxDays') AS int)
            FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1;
        IF @MaxSpanDays IS NULL OR @MaxSpanDays < 2 OR @MaxSpanDays > 93 SET @MaxSpanDays = 30;
    END

    DECLARE @cutMax datetime2(3) = DATEADD(day, -@MaxSpanDays, @now);

    /* Lọc sớm các máy có cả sự kiện chưa lý do và sự kiện đã có lý do trong cửa sổ @MaxSpanDays */
    IF OBJECT_ID('tempdb..#cand') IS NOT NULL DROP TABLE #cand;
    SELECT DISTINCT e.MachineId
    INTO #cand
    FROM dbo.StatusEvent e
    WHERE e.StartTime >= @cutMax
      AND e.ReasonCode IS NULL
      AND (e.Status IN (2, 3) OR (@IncludeOffline = 1 AND e.Status = 0))
      AND EXISTS (
          SELECT 1 FROM dbo.StatusEvent p
          WHERE p.MachineId = e.MachineId
            AND p.StartTime >= ISNULL(
                    (SELECT MAX(b.StartTime) FROM dbo.StatusEvent b
                     WHERE b.MachineId = e.MachineId AND b.StartTime <= @cutMax),
                    @cutMax)
            AND p.StartTime <= e.StartTime
            AND p.ReasonCode IS NOT NULL
      );

    IF NOT EXISTS (SELECT 1 FROM #cand)
    BEGIN
        IF @ReturnSpan = 1
            SELECT CAST(NULL AS datetime2(3)) AS MinStart, CAST(NULL AS datetime2(3)) AS MaxEnd, 0 AS UpdatedRows;
        RETURN;
    END

    DECLARE @upd TABLE (Id bigint NOT NULL, MachineId int NOT NULL, StartTime datetime2(3) NOT NULL);

    WITH anchor AS (
        SELECT c.MachineId,
               ISNULL((SELECT MAX(p.StartTime) FROM dbo.StatusEvent p
                       WHERE p.MachineId = c.MachineId AND p.StartTime <= @cutMax), @cutMax) AS FromTs
        FROM #cand c
    ),
    e AS (
        SELECT se.Id, se.MachineId, se.StartTime, se.Status, se.ReasonCode, se.Note, se.UpdatedBy,
               ISNULL(LEAD(se.StartTime) OVER (PARTITION BY se.MachineId ORDER BY se.StartTime, se.Id), @now) AS EndTime
        FROM dbo.StatusEvent se
        JOIN anchor a ON a.MachineId = se.MachineId AND se.StartTime >= a.FromTs
    ),
    s AS (
        SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec FROM e
    ),
    g AS (
        SELECT *,
               SUM(CASE WHEN Status = 1 AND Sec >= @RunSec THEN 1 ELSE 0 END)
                   OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp,
               SUM(CASE WHEN Status = 1 THEN Sec ELSE 0 END)
                   OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS RunCum
        FROM s
    ),
    k AS (
        SELECT Id, MachineId, Grp, StartTime, ReasonCode, Note, UpdatedBy, RunCum,
               CASE WHEN ReasonCode IS NOT NULL AND ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối)' THEN 1 ELSE 0 END AS IsManual,
               SUM(CASE WHEN ReasonCode IS NOT NULL AND ISNULL(UpdatedBy, N'') NOT LIKE N'% (tự nối)' THEN 1 ELSE 0 END)
                   OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS C
        FROM g
        WHERE Status IN (2, 3) OR (@IncludeOffline = 1 AND Status = 0)
    ),
    p AS (
        SELECT Id, ReasonCode AS Own, C, RunCum,
               MAX(CASE WHEN IsManual = 1 THEN ReasonCode END) OVER (PARTITION BY MachineId, Grp, C) AS ReasonCode,
               MAX(CASE WHEN IsManual = 1 THEN Note END) OVER (PARTITION BY MachineId, Grp, C) AS Note,
               MAX(CASE WHEN IsManual = 1 THEN UpdatedBy END) OVER (PARTITION BY MachineId, Grp, C) AS UpdatedBy,
               MAX(CASE WHEN IsManual = 1 THEN RunCum END) OVER (PARTITION BY MachineId, Grp, C) AS RunAtReason
        FROM k
    )
    UPDATE se
    SET ReasonCode = p.ReasonCode,
        Note = ISNULL(se.Note, p.Note),
        UpdatedBy = CASE
            WHEN p.UpdatedBy LIKE N'% (tự nối)' THEN p.UpdatedBy
            ELSE LEFT(ISNULL(p.UpdatedBy, N''), 41) + N' (tự nối)'   -- cột UpdatedBy nvarchar(50): 41 + 9 ký tự đuôi = 50, không cắt cụt đuôi
        END
    OUTPUT inserted.Id, inserted.MachineId, inserted.StartTime INTO @upd (Id, MachineId, StartTime)
    FROM dbo.StatusEvent se
    JOIN p ON p.Id = se.Id
    WHERE se.ReasonCode IS NULL AND p.Own IS NULL AND p.C > 0
      AND (p.RunCum - ISNULL(p.RunAtReason, p.RunCum)) < @RunSec;

    IF @ReturnSpan = 1
    BEGIN
        IF EXISTS (SELECT 1 FROM @upd)
            SELECT MIN(u.StartTime) AS MinStart,
                   MAX(ISNULL(nx.StartTime, @now)) AS MaxEnd,
                   COUNT(*) AS UpdatedRows
            FROM @upd u
            OUTER APPLY (SELECT TOP (1) n.StartTime FROM dbo.StatusEvent n
                         WHERE n.MachineId = u.MachineId
                           AND (n.StartTime > u.StartTime OR (n.StartTime = u.StartTime AND n.Id > u.Id))
                         ORDER BY n.StartTime, n.Id) nx;
        ELSE
            SELECT CAST(NULL AS datetime2(3)) AS MinStart, CAST(NULL AS datetime2(3)) AS MaxEnd, 0 AS UpdatedRows;
    END
END
GO

/* ---------- 2a. bảng mốc đã tỉa Shot.Params theo máy (đêm sau không quét lại phần cũ) ---------- */
IF OBJECT_ID(N'dbo.PurgeMark', N'U') IS NULL
    CREATE TABLE dbo.PurgeMark (
        MachineId    int          NOT NULL CONSTRAINT PK_PurgeMark PRIMARY KEY,
        ParamsDoneTo datetime2(3) NULL
    );
GO
/* Web / Grafana không đọc bảng này; chỉ usp_PurgeOldData (chạy bằng quyền sa / dbo) ghi. */

/* ---------- 2. dọn dữ liệu ---------- */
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
                @pmin datetime2(3), @pmark datetime2(3), @pa datetime2(3), @pb datetime2(3), @pk int,
                @m    int;
        DECLARE @MaxSlices int = 120;   -- tối đa 120 lát 7 ngày (~840 ngày) mỗi máy mỗi lần chạy
        SET @tot = 0;
        DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
            SELECT MachineId FROM dbo.Machine;
        OPEN cur;
        FETCH NEXT FROM cur INTO @m;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            /* cận dưới theo máy = (mốc đã tỉa - 7 ngày) nếu có; chưa có mốc thì = shot cũ nhất còn Params dài */
            SET @pmin = NULL; SET @pmark = NULL;
            SELECT @pmark = ParamsDoneTo FROM dbo.PurgeMark WHERE MachineId = @m;
            IF @pmark IS NOT NULL
                SET @pmin = DATEADD(day, -7, @pmark);
            ELSE
                SELECT TOP (1) @pmin = Ts FROM dbo.Shot
                WHERE MachineId = @m AND Ts < @pcut AND Params IS NOT NULL AND DATALENGTH(Params) > 200
                ORDER BY Ts;
            IF @pmin IS NULL   -- không còn Params dài nào trước mốc: ghi mốc để các đêm sau khỏi quét lại
            BEGIN
                UPDATE dbo.PurgeMark SET ParamsDoneTo = @pcut WHERE MachineId = @m;
                IF @@ROWCOUNT = 0 INSERT dbo.PurgeMark (MachineId, ParamsDoneTo) VALUES (@m, @pcut);
            END
            ELSE
            BEGIN
                /* lát 7 ngày căn theo lịch cố định (không trôi theo ngày chạy) để nhóm @ParamEvery shot không bị cắt khác nhau mỗi đêm */
                SET @pa = DATEADD(day, -(DATEDIFF(day, CAST('19000101' AS date), @pmin) % 7), CAST(CAST(@pmin AS date) AS datetime2(3)));
                SET @pk = 0;
                WHILE @pa < @pcut AND @pk < @MaxSlices
                BEGIN
                    SET @pb = DATEADD(day, 7, @pa);
                    IF @pb > @pcut SET @pb = @pcut;
                    ;WITH x AS (
                        SELECT Params, ROW_NUMBER() OVER (
                                 PARTITION BY CASE WHEN ShotCount IS NULL THEN -1 - Id / @ParamEvery ELSE ShotCount / @ParamEvery END
                                 ORDER BY Ts, Id) AS rn
                        FROM dbo.Shot
                        WHERE MachineId = @m AND Ts >= @pa AND Ts < @pb)
                    UPDATE x SET Params = NULL
                    WHERE rn > 1 AND Params IS NOT NULL AND DATALENGTH(Params) > 200;
                    SET @tot += @@ROWCOUNT;
                    UPDATE dbo.PurgeMark SET ParamsDoneTo = @pb WHERE MachineId = @m;
                    IF @@ROWCOUNT = 0 INSERT dbo.PurgeMark (MachineId, ParamsDoneTo) VALUES (@m, @pb);
                    SET @pa = @pb; SET @pk += 1;
                END
            END
            FETCH NEXT FROM cur INTO @m;
        END
        CLOSE cur;
        DEALLOCATE cur;
        PRINT CONCAT(N'Shot: tỉa thông số ', @tot, N' dòng (giữ 1/', @ParamEvery, N', cũ hơn ', @KeepParamDays, N' ngày)');
    END

    /* Sample / StatusEvent / AlarmLog: xóa THEO TỪNG MÁY (MachineId = @m AND thời gian < mốc) để seek chỉ mục cụm (MachineId, thời gian) thay vì quét cả bảng */
    DECLARE @dm int, @keepId bigint;
    SET @cut = DATEADD(day, -@KeepSampleDays, SYSDATETIME()); SET @tot = 0;
    DECLARE cm CURSOR LOCAL FAST_FORWARD FOR SELECT MachineId FROM dbo.Machine;
    OPEN cm; FETCH NEXT FROM cm INTO @dm;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.Sample WHERE MachineId = @dm AND Ts < @cut; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
        FETCH NEXT FROM cm INTO @dm;
    END
    CLOSE cm; DEALLOCATE cm;
    PRINT CONCAT(N'Sample: xóa ', @tot);

    SET @tot = 0;
    WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.CollectorLog WHERE Ts < DATEADD(day, -@KeepLogDays, SYSDATETIME()); SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
    PRINT CONCAT(N'CollectorLog: xóa ', @tot);

    /* StatusEvent: giữ lần cuối trước mốc của mỗi máy (trạng thái đầu kỳ cho OEE / Lý do dừng) */
    SET @cut = DATEADD(day, -@KeepEventDays, SYSDATETIME()); SET @tot = 0;
    DECLARE ce CURSOR LOCAL FAST_FORWARD FOR SELECT MachineId FROM dbo.Machine;
    OPEN ce; FETCH NEXT FROM ce INTO @dm;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @keepId = NULL;
        SELECT TOP (1) @keepId = Id FROM dbo.StatusEvent WHERE MachineId = @dm AND StartTime < @cut ORDER BY StartTime DESC, Id DESC;
        IF @keepId IS NOT NULL
            WHILE 1 = 1
            BEGIN
                DELETE TOP (@Batch) FROM dbo.StatusEvent WHERE MachineId = @dm AND StartTime < @cut AND Id <> @keepId;
                SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK;
            END
        FETCH NEXT FROM ce INTO @dm;
    END
    CLOSE ce; DEALLOCATE ce;
    PRINT CONCAT(N'StatusEvent: xóa ', @tot);

    SET @tot = 0;
    DECLARE ca CURSOR LOCAL FAST_FORWARD FOR SELECT MachineId FROM dbo.Machine;
    OPEN ca; FETCH NEXT FROM ca INTO @dm;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.AlarmLog WHERE MachineId = @dm AND StartTime < @cut AND EndTime IS NOT NULL; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
        FETCH NEXT FROM ca INTO @dm;
    END
    CLOSE ca; DEALLOCATE ca;
    PRINT CONCAT(N'AlarmLog: xóa ', @tot);

    IF OBJECT_ID(N'dbo.DowntimeReasonLog') IS NOT NULL
    BEGIN
        SET @tot = 0;
        WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.DowntimeReasonLog WHERE Ts < @cut; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
        PRINT CONCAT(N'DowntimeReasonLog: xóa ', @tot);
    END

    SET @tot = 0;
    WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.AuditLog WHERE Ts < @cut; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
    PRINT CONCAT(N'AuditLog: xóa ', @tot);

    IF OBJECT_ID(N'dbo.Notification') IS NOT NULL
    BEGIN
        SET @cut = DATEADD(day, -@KeepNotifyDays, SYSDATETIME()); SET @tot = 0;
        WHILE 1 = 1   -- NotificationUser xóa theo (ON DELETE CASCADE)
        BEGIN DELETE TOP (@Batch / 10) FROM dbo.Notification WHERE CreatedAt < @cut AND ResolvedAt IS NOT NULL; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
        /* chưa được xử lý (ResolvedAt NULL) nhưng cũ hơn 2 lần số ngày giữ: coi như bỏ sót, dọn luôn */
        SET @cut = DATEADD(day, -2 * @KeepNotifyDays, SYSDATETIME());
        WHILE 1 = 1
        BEGIN DELETE TOP (@Batch / 10) FROM dbo.Notification WHERE CreatedAt < @cut AND ResolvedAt IS NULL; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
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

/* ---------- 3. nén PAGE bảng hạng 2 (giống cách 62_NenDuLieuBangLon.sql) ---------- */
DECLARE @Tables TABLE (Seq int IDENTITY(1,1) NOT NULL, Name sysname NOT NULL);
INSERT INTO @Tables (Name) VALUES (N'StatusEvent'), (N'ShotHour'), (N'Notification'), (N'NotificationUser'), (N'ParamChange'), (N'MoldConditionValue');
DECLARE @i int = 1, @max int = (SELECT COUNT(*) FROM @Tables), @tbl sysname, @objId int, @sql nvarchar(500);
WHILE @i <= @max
BEGIN
    SELECT @tbl = Name FROM @Tables WHERE Seq = @i;
    SET @objId = OBJECT_ID(N'dbo.' + QUOTENAME(@tbl), N'U');
    IF @objId IS NULL
        PRINT N'dbo.' + @tbl + N': không có bảng, bỏ qua.';
    ELSE IF NOT EXISTS (SELECT 1 FROM sys.partitions WHERE object_id = @objId AND data_compression_desc <> N'PAGE')
        PRINT N'dbo.' + @tbl + N': đã nén, bỏ qua.';
    ELSE
    BEGIN
        BEGIN TRY
            IF EXISTS (SELECT 1 FROM sys.partitions WHERE object_id = @objId AND index_id = 0)
            BEGIN
                SET @sql = N'ALTER TABLE dbo.' + QUOTENAME(@tbl) + N' REBUILD WITH (DATA_COMPRESSION = PAGE);';
                EXEC sys.sp_executesql @sql;
            END
            IF EXISTS (SELECT 1 FROM sys.partitions WHERE object_id = @objId AND index_id >= 1)
            BEGIN
                SET @sql = N'ALTER INDEX ALL ON dbo.' + QUOTENAME(@tbl) + N' REBUILD WITH (DATA_COMPRESSION = PAGE);';
                EXEC sys.sp_executesql @sql;
            END
            PRINT N'dbo.' + @tbl + N': đã nén PAGE.';
        END TRY
        BEGIN CATCH
            PRINT N'dbo.' + @tbl + N': nén lỗi – ' + ERROR_MESSAGE();
        END CATCH
    END
    SET @i += 1;
END
GO
PRINT N'67_DonDuLieuVaTuNoi: xong';
GO

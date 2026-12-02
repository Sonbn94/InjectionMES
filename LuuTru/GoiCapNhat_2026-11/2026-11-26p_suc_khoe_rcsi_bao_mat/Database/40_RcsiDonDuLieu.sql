/* 40_RcsiDonDuLieu.sql – (26/11/2026) Cơ sở dữ liệu chịu tải khi đủ máy (hạng mục 3, rà soát 26/11/2026).
   1. Bật READ_COMMITTED_SNAPSHOT: báo cáo / Grafana / sao lưu / dọn dữ liệu cũ đọc bản chụp, không chặn Collector ghi shot.
      Lệnh cắt các kết nối đang mở (WITH ROLLBACK IMMEDIATE) vài giây – Collector và web tự nối lại.
   2. dbo.usp_PurgeOldData (chạy 02:00 sau sao lưu – Database\backup_database.bat): xóa theo lô 4 000 dòng (không khóa cả bảng)
      và thêm thời hạn giữ (anh Sơn chốt 26/11/2026):
        Shot 730 ngày · Sample 180 ngày · CollectorLog 90 ngày (như cũ)
        StatusEvent, AlarmLog, AuditLog 730 ngày (trước: giữ mãi) – StatusEvent giữ lại lần cuối trước mốc của mỗi máy (biết trạng thái đầu kỳ)
        Notification (+ NotificationUser, xóa theo) 90 ngày, chỉ thông báo đã hết sự cố
        LoginToken hết hạn
      ParamChange, OeeShift, MoldCounter, Cs*, ảnh: giữ (nhỏ / có giá trị lâu dài; ảnh do MesWeb dọn theo PhotoKeepYears).
   Chạy lại nhiều lần không sao. Chạy được trên MES lẫn MES_THU (không ghi tên DB trong lệnh ALTER). */
USE MES;
GO
IF (SELECT is_read_committed_snapshot_on FROM sys.databases WHERE database_id = DB_ID()) = 0
BEGIN
    DECLARE @s nvarchar(300) = N'ALTER DATABASE ' + QUOTENAME(DB_NAME()) + N' SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;';
    EXEC (@s);
    PRINT N'Đã bật READ_COMMITTED_SNAPSHOT cho ' + DB_NAME();
END
ELSE PRINT N'READ_COMMITTED_SNAPSHOT đã bật sẵn.';
GO
CREATE OR ALTER PROCEDURE dbo.usp_PurgeOldData
    @KeepShotDays   int = 730,
    @KeepSampleDays int = 180,
    @KeepEventDays  int = 730,      -- StatusEvent, AlarmLog, AuditLog
    @KeepNotifyDays int = 90,       -- Notification + NotificationUser
    @Batch          int = 4000
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @cut datetime2(3), @n int, @tot int;

    SET @cut = DATEADD(day, -@KeepShotDays, SYSDATETIME()); SET @tot = 0;
    WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.Shot WHERE Ts < @cut; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
    PRINT CONCAT(N'Shot: xóa ', @tot);

    SET @cut = DATEADD(day, -@KeepSampleDays, SYSDATETIME()); SET @tot = 0;
    WHILE 1 = 1 BEGIN DELETE TOP (@Batch) FROM dbo.Sample WHERE Ts < @cut; SET @n = @@ROWCOUNT; SET @tot += @n; IF @n = 0 BREAK; END
    PRINT CONCAT(N'Sample: xóa ', @tot);

    DELETE FROM dbo.CollectorLog WHERE Ts < DATEADD(day, -90, SYSDATETIME());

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

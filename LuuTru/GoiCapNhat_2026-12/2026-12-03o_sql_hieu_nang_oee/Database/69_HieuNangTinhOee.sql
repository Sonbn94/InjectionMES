/* =====================================================================
   InjectionMES – 69_HieuNangTinhOee.sql   (03/12/2026, gói S4 – hiệu năng, KẾT QUẢ GIỐNG HỆT bản 68)
   Cập nhật dbo.usp_CalcOee và dbo.usp_CalcShotHour (từ 68_OeeThieuKhuonTangCa.sql):
   B6.2  OPTION (RECOMPILE) cho các câu đọc dbo.Shot / dbo.StatusEvent theo khoảng biến cục bộ (@minStart/@maxEnd, @a/@b, H0/H1)
         -> kế hoạch theo đúng khoảng ngày, không ước lượng sai theo biến.
   B6.3  usp_CalcOee: bỏ OUTER APPLY TOP (1) dbo.MoldChange cho TỪNG shot; dựng 1 lần bảng tạm khoảng khuôn #mold_iv
         (MachineId, StartTime, EndTime = lần thay kế tiếp, MoldId, Cavity, StdCycleSec) rồi join theo khoảng thời gian.
         (usp_CalcShotHour vốn đã join theo khoảng qua vw_MoldInterval, chỉ thêm RECOMPILE.)
   B6.4  vw_PlanProgress: KHÔNG sửa (rủi ro đổi kết quả - khớp Item theo 4 cột OR).
   Script idempotent. CREATE OR ALTER giữ nguyên quyền.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO
CREATE OR ALTER PROCEDURE dbo.usp_CalcOee
    @FromDate date = NULL,
    @ToDate   date = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now datetime2(3) = SYSDATETIME();
    IF @ToDate   IS NULL SET @ToDate   = CAST(@now AS date);
    IF @FromDate IS NULL SET @FromDate = DATEADD(day, -1, @ToDate);

    /* 02/12/2026: không tính lại khoảng thời gian dữ liệu chi tiết đã bị usp_PurgeOldData dọn (tránh ghi đè số tổng hợp bằng 0) */
    DECLARE @keepDays int = 730, @cfgKeep nvarchar(max);
    IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
        SELECT TOP (1) @cfgKeep = Value FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1;
    DECLARE @kShot int = ISNULL(TRY_CAST(JSON_VALUE(@cfgKeep, '$.keepShotDays') AS int), 730),
            @kEvt  int = ISNULL(TRY_CAST(JSON_VALUE(@cfgKeep, '$.keepEventDays') AS int), 730);
    IF @kShot < 30 SET @kShot = 30; IF @kEvt < 30 SET @kEvt = 30;
    SET @keepDays = CASE WHEN @kShot < @kEvt THEN @kShot ELSE @kEvt END;
    DECLARE @keepFrom date = DATEADD(day, 1 - @keepDays, CAST(@now AS date));   -- ngày đầu tiên còn đủ dữ liệu chi tiết
    IF @FromDate < @keepFrom SET @FromDate = @keepFrom;
    IF @FromDate > @ToDate RETURN;

    DECLARE @t0 time(0) = '00:00:00';

    /* Đọc cài đặt biên lịch nghỉ từ WebSetting 'System' */
    DECLARE @sundayDayOff     bit = 1,
            @sundayNightOff   bit = 1,
            @holidayAutoOt    bit = 1,
            @holidayOtMinMin  int = 15,
            @holidayOtMinShot int = 20,
            @sVal             nvarchar(20);

    IF OBJECT_ID(N'dbo.WebSetting') IS NOT NULL
    BEGIN
        DECLARE @sysJson nvarchar(max) = (SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'System' AND ISJSON(Value) = 1);
        IF @sysJson IS NOT NULL
        BEGIN
            SET @sVal = JSON_VALUE(@sysJson, '$.sundayDayOff');
            IF @sVal IS NOT NULL SET @sundayDayOff = CASE WHEN LOWER(@sVal) IN (N'false', N'0') THEN 0 ELSE 1 END;

            SET @sVal = JSON_VALUE(@sysJson, '$.sundayNightOff');
            IF @sVal IS NOT NULL SET @sundayNightOff = CASE WHEN LOWER(@sVal) IN (N'false', N'0') THEN 0 ELSE 1 END;

            SET @sVal = JSON_VALUE(@sysJson, '$.holidayAutoOvertime');
            IF @sVal IS NOT NULL SET @holidayAutoOt = CASE WHEN LOWER(@sVal) IN (N'false', N'0') THEN 0 ELSE 1 END;

            SET @holidayOtMinMin  = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, '$.holidayOtMinMin') AS int), @holidayOtMinMin);
            SET @holidayOtMinShot = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, '$.holidayOtMinShots') AS int), @holidayOtMinShot);
        END
    END
    IF @holidayOtMinMin  < 0 SET @holidayOtMinMin  = 0;
    IF @holidayOtMinMin  > 720 SET @holidayOtMinMin = 720;
    IF @holidayOtMinShot < 0 SET @holidayOtMinShot = 0;
    IF @holidayOtMinShot > 100000 SET @holidayOtMinShot = 100000;

    /* Tự nối lý do cho các lần dừng gần đây trước khi tính OEE (kể cả ca đêm không ai mở web) */
    IF OBJECT_ID(N'dbo.usp_InheritStopReason', N'P') IS NOT NULL
       AND @ToDate >= DATEADD(day, -2, CAST(@now AS date))
        EXEC dbo.usp_InheritStopReason;

    /* 1. Khung thời gian từng ca + trạng thái làm việc IsWorking */
    IF OBJECT_ID('tempdb..#win') IS NOT NULL DROP TABLE #win;
    WITH d AS (
        SELECT @FromDate AS D
        UNION ALL SELECT DATEADD(day, 1, D) FROM d WHERE D < @ToDate
    )
    SELECT s.ShiftId, d.D AS ShiftDate, x.ShiftStart, x.ShiftEnd,
           CASE WHEN x.ShiftEnd < @now THEN x.ShiftEnd ELSE CAST(@now AS datetime2(0)) END AS EffEnd,
           CAST(0 AS int) AS BreakSec,
           COALESCE(
               wcShift.IsWorking,
               wcDay.IsWorking,
               CASE
                   WHEN DATEDIFF(day, '19000107', d.D) % 7 = 0
                        AND ((s.EndTime > s.StartTime AND @sundayDayOff = 1)
                          OR (s.EndTime <= s.StartTime AND @sundayNightOff = 1))
                   THEN CAST(0 AS bit)
                   ELSE CAST(1 AS bit)
               END
           ) AS IsWorking
    INTO #win
    FROM d
    CROSS JOIN dbo.Shift s
    LEFT JOIN dbo.WorkCalendar wcShift ON wcShift.WorkDate = d.D AND wcShift.ShiftId = s.ShiftId
    LEFT JOIN dbo.WorkCalendar wcDay   ON wcDay.WorkDate   = d.D AND wcDay.ShiftId IS NULL
    CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, s.StartTime), CAST(d.D AS datetime2(0))) AS ShiftStart,
                        DATEADD(second, DATEDIFF(second, @t0, s.EndTime),
                                CAST(CASE WHEN s.EndTime <= s.StartTime THEN DATEADD(day, 1, d.D) ELSE d.D END AS datetime2(0))) AS ShiftEnd) x
    WHERE s.Active = 1
    OPTION (MAXRECURSION 1000);

    DELETE FROM #win WHERE ShiftStart >= @now;          -- ca chưa bắt đầu
    IF NOT EXISTS (SELECT 1 FROM #win) RETURN;

    /* Các khung giờ nghỉ đã cắt vào [ShiftStart, EffEnd) từng ca (dùng tính BreakSec và tránh trừ kép PlannedStopSec) */
    IF OBJECT_ID('tempdb..#brk') IS NOT NULL DROP TABLE #brk;
    SELECT w.ShiftId, w.ShiftDate,
           CASE WHEN x.BStart > w.ShiftStart THEN x.BStart ELSE w.ShiftStart END AS BStart,
           CASE WHEN x.BEnd   < w.EffEnd     THEN x.BEnd   ELSE w.EffEnd     END AS BEnd
    INTO #brk
    FROM #win w
    JOIN dbo.Shift s ON s.ShiftId = w.ShiftId
    JOIN dbo.ShiftBreak sb ON sb.ShiftId = w.ShiftId
    CROSS APPLY (SELECT CASE WHEN sb.StartTime < s.StartTime THEN DATEADD(day, 1, w.ShiftDate) ELSE w.ShiftDate END AS BDate) bd
    CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, sb.StartTime), CAST(bd.BDate AS datetime2(0))) AS BStart,
                        DATEADD(second, DATEDIFF(second, @t0, sb.EndTime),
                                CAST(CASE WHEN sb.EndTime <= sb.StartTime THEN DATEADD(day, 1, bd.BDate) ELSE bd.BDate END AS datetime2(0))) AS BEnd) x
    WHERE x.BEnd > w.ShiftStart AND x.BStart < w.EffEnd;

    UPDATE w SET BreakSec = ISNULL(b.Sec, 0)
    FROM #win w
    OUTER APPLY (
        SELECT SUM(DATEDIFF(second, b.BStart, b.BEnd)) AS Sec
        FROM #brk b
        WHERE b.ShiftId = w.ShiftId AND b.ShiftDate = w.ShiftDate
    ) b;

    DECLARE @minStart datetime2(0) = (SELECT MIN(ShiftStart) FROM #win),
            @maxEnd   datetime2(0) = (SELECT MAX(EffEnd) FROM #win);

    /* 2. Các khoảng trạng thái (kết thúc = sự kiện kế tiếp, hoặc hiện tại) */
    IF OBJECT_ID('tempdb..#iv') IS NOT NULL DROP TABLE #iv;
    SELECT x.MachineId, x.Status, x.ReasonCode, x.StartTime, x.EndTime
    INTO #iv
    FROM (
        SELECT e.MachineId, e.Status, e.ReasonCode, e.StartTime,
               ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), @now) AS EndTime
        FROM dbo.StatusEvent e
        WHERE e.StartTime < @maxEnd
          AND e.StartTime >= ISNULL((SELECT MAX(p.StartTime) FROM dbo.StatusEvent p
                                     WHERE p.MachineId = e.MachineId AND p.StartTime <= @minStart), @minStart)
    ) x
    WHERE x.EndTime > @minStart
    OPTION (RECOMPILE);

    /* 3. Thời gian theo trạng thái trong từng ca (PlannedStopSec chỉ tính phần ngoài giờ nghỉ #brk) */
    IF OBJECT_ID('tempdb..#tm') IS NOT NULL DROP TABLE #tm;
    SELECT m.MachineId, w.ShiftId, w.ShiftDate,
           SUM(CASE WHEN iv.Status = 1 THEN o.Sec ELSE 0 END) AS RunSec,
           SUM(CASE WHEN iv.Status = 2 THEN o.Sec ELSE 0 END) AS IdleSec,
           SUM(CASE WHEN iv.Status = 3 THEN o.Sec ELSE 0 END) AS AlarmSec,
           SUM(CASE WHEN iv.Status = 0 THEN o.Sec ELSE 0 END) AS OfflineSec,
           SUM(CASE WHEN iv.Status <> 1 AND r.IsPlanned = 1
                    THEN CASE WHEN o.Sec > bo.Sec THEN o.Sec - bo.Sec ELSE 0 END
                    ELSE 0 END) AS PlannedStopSec
    INTO #tm
    FROM #win w
    CROSS JOIN dbo.Machine m
    LEFT JOIN #iv iv ON iv.MachineId = m.MachineId AND iv.EndTime > w.ShiftStart AND iv.StartTime < w.EffEnd
    LEFT JOIN dbo.StopReason r ON r.Code = iv.ReasonCode
    CROSS APPLY (SELECT CASE WHEN iv.MachineId IS NULL THEN 0 ELSE
                     DATEDIFF(second,
                              CASE WHEN iv.StartTime > w.ShiftStart THEN iv.StartTime ELSE w.ShiftStart END,
                              CASE WHEN iv.EndTime   < w.EffEnd     THEN iv.EndTime   ELSE w.EffEnd     END) END AS Sec,
                     CASE WHEN iv.StartTime > w.ShiftStart THEN iv.StartTime ELSE w.ShiftStart END AS S0,
                     CASE WHEN iv.EndTime   < w.EffEnd     THEN iv.EndTime   ELSE w.EffEnd     END AS S1) o
    OUTER APPLY (SELECT ISNULL(SUM(ov.Sec), 0) AS Sec
                 FROM #brk b
                 CROSS APPLY (SELECT DATEDIFF(second,
                                     CASE WHEN b.BStart > o.S0 THEN b.BStart ELSE o.S0 END,
                                     CASE WHEN b.BEnd   < o.S1 THEN b.BEnd   ELSE o.S1 END) AS Sec) ov
                 WHERE iv.MachineId IS NOT NULL AND iv.Status <> 1 AND r.IsPlanned = 1
                   AND b.ShiftId = w.ShiftId AND b.ShiftDate = w.ShiftDate
                   AND b.BEnd > o.S0 AND b.BStart < o.S1) bo
    WHERE m.Enabled = 1 OR EXISTS (SELECT 1 FROM #iv z WHERE z.MachineId = m.MachineId)   -- giống usp_CalcShotHour: máy đã tắt vẫn tính nếu có dữ liệu trong khoảng
    GROUP BY m.MachineId, w.ShiftId, w.ShiftDate
    HAVING COUNT(iv.MachineId) > 0;

    /* 4. Shot, sản phẩm, thời gian chuẩn (khuôn theo lần thay khuôn gần nhất trước shot).
       03/12/2026 (B6.3): khoảng khuôn dựng 1 lần (EndTime = lần thay kế tiếp cùng máy, cùng thứ tự StartTime, Id như bản cũ) rồi join theo khoảng. */
    IF OBJECT_ID('tempdb..#mold_iv') IS NOT NULL DROP TABLE #mold_iv;
    SELECT z.MachineId, z.StartTime, z.EndTime, md.MoldId, md.Cavity, md.StdCycleSec
    INTO #mold_iv
    FROM (SELECT mc.MachineId, mc.MoldId, mc.StartTime,
                 LEAD(mc.StartTime) OVER (PARTITION BY mc.MachineId ORDER BY mc.StartTime, mc.Id) AS EndTime
          FROM dbo.MoldChange mc) z
    LEFT JOIN dbo.Mold md ON md.MoldId = z.MoldId
    WHERE z.StartTime < @maxEnd AND (z.EndTime IS NULL OR z.EndTime > @minStart);
    CREATE CLUSTERED INDEX IX_mold_iv ON #mold_iv (MachineId, StartTime);

    IF OBJECT_ID('tempdb..#sh') IS NOT NULL DROP TABLE #sh;
    SELECT s.MachineId, w.ShiftId, w.ShiftDate,
           SUM(s.ShotDelta)                                AS Shots,
           SUM(s.ShotDelta * ISNULL(md.Cavity, 1))         AS Parts,
           SUM(CAST(s.ShotDelta AS float) * md.StdCycleSec) AS StdRunSec,
           SUM(CASE WHEN md.MoldId IS NULL THEN 1 ELSE 0 END) AS NoMoldShots,
           SUM(CASE WHEN md.StdCycleSec IS NOT NULL THEN s.ShotDelta ELSE 0 END) AS MoldShots   -- shot có khuôn + chu kỳ chuẩn
    INTO #sh
    FROM #win w
    JOIN dbo.Shot s ON s.Ts >= w.ShiftStart AND s.Ts < w.EffEnd
    LEFT JOIN #mold_iv md ON md.MachineId = s.MachineId AND md.StartTime <= s.Ts AND (md.EndTime IS NULL OR s.Ts < md.EndTime)
    GROUP BY s.MachineId, w.ShiftId, w.ShiftDate
    OPTION (RECOMPILE);

    /* 03/12/2026 (B3.2): ngày nghỉ (CN / Lễ) có tăng ca lẻ - PlannedSec của ca = tổng thời gian kế hoạch của CÁC GIỜ có chạy, đúng logic usp_CalcShotHour
       (giờ có shot và RunSec >= holidayOtHourMinMin phút thì tính kế hoạch; giờ không chạy = dừng kế hoạch) để tổng ShotHour trong ca = OeeShift. */
    IF OBJECT_ID('tempdb..#hp') IS NOT NULL DROP TABLE #hp;
    CREATE TABLE #hp (MachineId int NOT NULL, ShiftId int NOT NULL, ShiftDate date NOT NULL, PlannedSec int NOT NULL);
    IF EXISTS (SELECT 1 FROM #win WHERE IsWorking = 0)
    BEGIN
        DECLARE @holHourMin int = 10;
        IF @sysJson IS NOT NULL SET @holHourMin = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, '$.holidayOtHourMinMin') AS int), @holHourMin);
        IF @holHourMin < 0 SET @holHourMin = 0;
        IF @holHourMin > 60 SET @holHourMin = 60;
        ;WITH hr AS (
            SELECT w.ShiftId, w.ShiftDate, hh.H0,
                   CASE WHEN DATEADD(hour, 1, hh.H0) < @now THEN DATEADD(hour, 1, hh.H0) ELSE CAST(@now AS datetime2(0)) END AS H1
            FROM #win w
            CROSS APPLY (SELECT TOP (26) DATEADD(hour, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1,
                                                 DATEADD(hour, DATEDIFF(hour, '20000101', w.ShiftStart), CAST('20000101' AS datetime2(0)))) AS H0
                         FROM sys.all_objects) hh
            WHERE w.IsWorking = 0 AND hh.H0 >= w.ShiftStart AND hh.H0 < w.ShiftEnd AND hh.H0 < @now
        ), z AS (
            SELECT iv.MachineId, hr.ShiftId, hr.ShiftDate, hr.H0, hr.H1,
                   SUM(CASE WHEN iv.Status = 1 THEN o.Sec ELSE 0 END) AS RunSec,
                   SUM(CASE WHEN iv.Status <> 1 AND r.IsPlanned = 1 THEN CASE WHEN o.Sec > bo.Sec THEN o.Sec - bo.Sec ELSE 0 END ELSE 0 END) AS PStop
            FROM hr
            JOIN #iv iv ON iv.EndTime > hr.H0 AND iv.StartTime < hr.H1
            LEFT JOIN dbo.StopReason r ON r.Code = iv.ReasonCode
            CROSS APPLY (SELECT DATEDIFF(second, CASE WHEN iv.StartTime > hr.H0 THEN iv.StartTime ELSE hr.H0 END,
                                                  CASE WHEN iv.EndTime   < hr.H1 THEN iv.EndTime   ELSE hr.H1 END) AS Sec,
                                CASE WHEN iv.StartTime > hr.H0 THEN iv.StartTime ELSE hr.H0 END AS S0,
                                CASE WHEN iv.EndTime   < hr.H1 THEN iv.EndTime   ELSE hr.H1 END AS S1) o
            OUTER APPLY (SELECT ISNULL(SUM(ov.Sec), 0) AS Sec
                         FROM #brk b
                         CROSS APPLY (SELECT DATEDIFF(second, CASE WHEN b.BStart > o.S0 THEN b.BStart ELSE o.S0 END,
                                                              CASE WHEN b.BEnd   < o.S1 THEN b.BEnd   ELSE o.S1 END) AS Sec) ov
                         WHERE iv.Status <> 1 AND r.IsPlanned = 1
                           AND b.ShiftId = hr.ShiftId AND b.ShiftDate = hr.ShiftDate AND b.BEnd > o.S0 AND b.BStart < o.S1) bo
            GROUP BY iv.MachineId, hr.ShiftId, hr.ShiftDate, hr.H0, hr.H1
        )
        INSERT #hp (MachineId, ShiftId, ShiftDate, PlannedSec)
        SELECT z.MachineId, z.ShiftId, z.ShiftDate,
               SUM(CASE WHEN ISNULL(g.Shots, 0) > 0 AND ((@holHourMin > 0 AND z.RunSec >= @holHourMin * 60) OR (@holHourMin = 0 AND z.RunSec > 0))
                         AND DATEDIFF(second, z.H0, z.H1) - ISNULL(bk.Sec, 0) - z.PStop > 0
                        THEN DATEDIFF(second, z.H0, z.H1) - ISNULL(bk.Sec, 0) - z.PStop ELSE 0 END)
        FROM z
        OUTER APPLY (SELECT SUM(s.ShotDelta) AS Shots FROM dbo.Shot s WHERE s.MachineId = z.MachineId AND s.Ts >= z.H0 AND s.Ts < z.H1) g
        OUTER APPLY (SELECT SUM(ov.Sec) AS Sec
                     FROM #brk b
                     CROSS APPLY (SELECT DATEDIFF(second, CASE WHEN b.BStart > z.H0 THEN b.BStart ELSE z.H0 END,
                                                          CASE WHEN b.BEnd   < z.H1 THEN b.BEnd   ELSE z.H1 END) AS Sec) ov
                     WHERE b.ShiftId = z.ShiftId AND b.ShiftDate = z.ShiftDate AND b.BEnd > z.H0 AND b.BStart < z.H1) bk
        GROUP BY z.MachineId, z.ShiftId, z.ShiftDate
        OPTION (RECOMPILE);
    END

    /* 5. Gộp + áp lịch nghỉ / tăng ca lẻ + ghi vào OeeShift */
    ;WITH base AS (
        SELECT t.MachineId, t.ShiftDate, t.ShiftId, w.ShiftStart, w.ShiftEnd,
               DATEDIFF(second, w.ShiftStart, w.EffEnd) AS ElapsedSec,
               w.BreakSec, t.PlannedStopSec AS RawPlannedStopSec,
               t.RunSec, t.IdleSec, t.AlarmSec, t.OfflineSec,
               ISNULL(sh.Shots, 0) AS Shots, ISNULL(sh.Parts, 0) AS Parts,
               /* 03/12/2026: shot thiếu khuôn không làm P = NULL cả ca. P tính trên shot có khuôn: tử = StdRunSec của shot có khuôn,
                  mẫu = RunSec x MoldShots / Shots  <=>  lưu StdRunSec quy đổi = StdRunSec x Shots / MoldShots (chia RunSec ra đúng P). Chỉ MoldShots = 0 mới NULL. */
               CASE WHEN ISNULL(sh.MoldShots, 0) > 0 THEN sh.StdRunSec * CAST(sh.Shots AS float) / sh.MoldShots END AS StdRunSec,
               ISNULL(rj.Qty, 0) AS Rejects, w.IsWorking, ISNULL(hp.PlannedSec, 0) AS HolPlanned,
               CASE
                   WHEN w.IsWorking = 1 THEN 1
                   WHEN @holidayAutoOt = 0 THEN 0
                   WHEN @holidayOtMinMin > 0 AND @holidayOtMinShot > 0
                        THEN CASE WHEN t.RunSec >= @holidayOtMinMin * 60 AND ISNULL(sh.Shots, 0) >= @holidayOtMinShot THEN 1 ELSE 0 END
                   WHEN @holidayOtMinMin > 0
                        THEN CASE WHEN t.RunSec >= @holidayOtMinMin * 60 THEN 1 ELSE 0 END
                   WHEN @holidayOtMinShot > 0
                        THEN CASE WHEN ISNULL(sh.Shots, 0) >= @holidayOtMinShot THEN 1 ELSE 0 END
                   ELSE CASE WHEN t.RunSec > 0 OR ISNULL(sh.Shots, 0) > 0 THEN 1 ELSE 0 END
               END AS IsActivePlan
        FROM #tm t
        JOIN #win w ON w.ShiftId = t.ShiftId AND w.ShiftDate = t.ShiftDate
        LEFT JOIN #sh sh ON sh.MachineId = t.MachineId AND sh.ShiftId = t.ShiftId AND sh.ShiftDate = t.ShiftDate
        LEFT JOIN #hp hp ON hp.MachineId = t.MachineId AND hp.ShiftId = t.ShiftId AND hp.ShiftDate = t.ShiftDate
        OUTER APPLY (SELECT SUM(r.Qty) AS Qty FROM dbo.Reject r
                     WHERE r.MachineId = t.MachineId AND r.ShiftId = t.ShiftId AND r.ShiftDate = t.ShiftDate) rj
    ), calc AS (
        SELECT b.MachineId, b.ShiftDate, b.ShiftId, b.ShiftStart, b.ShiftEnd,
               b.ElapsedSec, b.BreakSec,
               CASE WHEN b.IsActivePlan = 1 AND b.IsWorking = 0 THEN CASE WHEN b.ElapsedSec - b.BreakSec - b.HolPlanned > 0 THEN b.ElapsedSec - b.BreakSec - b.HolPlanned ELSE 0 END
                    WHEN b.IsActivePlan = 1 THEN b.RawPlannedStopSec
                    WHEN b.ElapsedSec > b.BreakSec THEN b.ElapsedSec - b.BreakSec
                    ELSE 0 END AS PlannedStopSec,
               CASE WHEN b.IsActivePlan = 0 THEN 0
                    WHEN b.IsWorking = 0 THEN b.HolPlanned   -- ngày nghỉ có tăng ca lẻ: chỉ tính các GIỜ có chạy (giống usp_CalcShotHour)
                    WHEN b.ElapsedSec - b.BreakSec - b.RawPlannedStopSec > 0
                    THEN b.ElapsedSec - b.BreakSec - b.RawPlannedStopSec ELSE 0 END AS PlannedSec,
               b.RunSec, b.IdleSec, b.AlarmSec, b.OfflineSec,
               b.Shots, b.Parts, b.StdRunSec, b.Rejects
        FROM base b
    ), k AS (
        SELECT c.*,
               CASE WHEN c.PlannedSec > 0 THEN CAST(c.RunSec AS float) / c.PlannedSec END AS A0,
               CASE WHEN c.RunSec > 0 AND c.StdRunSec IS NOT NULL THEN c.StdRunSec / c.RunSec END AS P0,
               CASE WHEN c.Parts > 0 THEN CAST(c.Parts - CASE WHEN c.Rejects > c.Parts THEN c.Parts ELSE c.Rejects END AS float) / c.Parts END AS Q0
        FROM calc c
    ), f AS (
        SELECT k.*,
               CAST(CASE WHEN A0 > 1 THEN 1 ELSE A0 END AS decimal(6,4)) AS A,
               CAST(CASE WHEN P0 > 1 THEN 1 ELSE P0 END AS decimal(6,4)) AS P,
               CAST(CASE WHEN Q0 > 1 THEN 1 ELSE Q0 END AS decimal(6,4)) AS Q
        FROM k
    )
    MERGE dbo.OeeShift AS tgt
    USING (SELECT f.*,
                  CAST(CASE WHEN f.PlannedSec = 0 THEN NULL
                            WHEN f.RunSec = 0 THEN 0
                            ELSE f.A * f.P * ISNULL(f.Q, 1) END AS decimal(6,4)) AS O
           FROM f) AS src
    ON tgt.MachineId = src.MachineId AND tgt.ShiftDate = src.ShiftDate AND tgt.ShiftId = src.ShiftId
    WHEN MATCHED THEN UPDATE SET
        ShiftStart = src.ShiftStart, ShiftEnd = src.ShiftEnd, ElapsedSec = src.ElapsedSec, BreakSec = src.BreakSec,
        PlannedStopSec = src.PlannedStopSec, PlannedSec = src.PlannedSec, RunSec = src.RunSec, IdleSec = src.IdleSec,
        AlarmSec = src.AlarmSec, OfflineSec = src.OfflineSec, Shots = src.Shots, TotalParts = src.Parts,
        RejectParts = src.Rejects, StdRunSec = src.StdRunSec, Availability = src.A, Performance = src.P,
        Quality = src.Q, OEE = src.O, UpdatedAt = SYSDATETIME()
    WHEN NOT MATCHED THEN INSERT
        (MachineId, ShiftDate, ShiftId, ShiftStart, ShiftEnd, ElapsedSec, BreakSec, PlannedStopSec, PlannedSec,
         RunSec, IdleSec, AlarmSec, OfflineSec, Shots, TotalParts, RejectParts, StdRunSec,
         Availability, Performance, Quality, OEE, UpdatedAt)
        VALUES
        (src.MachineId, src.ShiftDate, src.ShiftId, src.ShiftStart, src.ShiftEnd, src.ElapsedSec, src.BreakSec,
         src.PlannedStopSec, src.PlannedSec, src.RunSec, src.IdleSec, src.AlarmSec, src.OfflineSec, src.Shots,
         src.Parts, src.Rejects, src.StdRunSec, src.A, src.P, src.Q, src.O, SYSDATETIME());
END
GO

IF OBJECT_ID(N'dbo.ShotHour') IS NOT NULL
BEGIN
    EXEC(N'
CREATE OR ALTER PROCEDURE dbo.usp_CalcShotHour
    @From datetime2(0) = NULL,
    @To   datetime2(0) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now datetime2(3) = SYSDATETIME();
    DECLARE @nowH datetime2(0) = DATEADD(hour, DATEDIFF(hour, ''20000101'', @now), CAST(''20000101'' AS datetime2(0)));
    IF @To IS NULL OR @To > @now SET @To = DATEADD(hour, 1, @nowH);
    IF @From IS NULL SET @From = DATEADD(hour, -3, @nowH);
    SET @From = DATEADD(hour, DATEDIFF(hour, ''20000101'', @From), CAST(''20000101'' AS datetime2(0)));

    /* 02/12/2026: không tính lại khoảng thời gian dữ liệu chi tiết đã bị usp_PurgeOldData dọn (tránh ghi đè số tổng hợp bằng 0) */
    DECLARE @keepDays int = 730, @cfgKeep nvarchar(max);
    IF OBJECT_ID(N''dbo.WebSetting'') IS NOT NULL
        SELECT TOP (1) @cfgKeep = Value FROM dbo.WebSetting WHERE Name = N''System'' AND ISJSON(Value) = 1;
    DECLARE @kShot int = ISNULL(TRY_CAST(JSON_VALUE(@cfgKeep, ''$.keepShotDays'') AS int), 730),
            @kEvt  int = ISNULL(TRY_CAST(JSON_VALUE(@cfgKeep, ''$.keepEventDays'') AS int), 730);
    IF @kShot < 30 SET @kShot = 30; IF @kEvt < 30 SET @kEvt = 30;
    SET @keepDays = CASE WHEN @kShot < @kEvt THEN @kShot ELSE @kEvt END;
    DECLARE @keepFrom date = DATEADD(day, 1 - @keepDays, CAST(@now AS date));   -- ngày đầu tiên còn đủ dữ liệu chi tiết
    IF @From < CAST(@keepFrom AS datetime2(0)) SET @From = CAST(@keepFrom AS datetime2(0));

    IF @From >= @To RETURN;
    IF DATEDIFF(day, @From, @To) > 62 SET @From = DATEADD(day, -62, @To);
    DECLARE @t0 time(0) = ''00:00:00'';

    /* Đọc cài đặt biên lịch nghỉ từ WebSetting ''System'' */
    DECLARE @sundayDayOff       bit = 1,
            @sundayNightOff     bit = 1,
            @holidayAutoOt      bit = 1,
            @holidayOtHourMin   int = 10,
            @sVal               nvarchar(20);

    IF OBJECT_ID(N''dbo.WebSetting'') IS NOT NULL
    BEGIN
        DECLARE @sysJson nvarchar(max) = (SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N''System'' AND ISJSON(Value) = 1);
        IF @sysJson IS NOT NULL
        BEGIN
            SET @sVal = JSON_VALUE(@sysJson, ''$.sundayDayOff'');
            IF @sVal IS NOT NULL SET @sundayDayOff = CASE WHEN LOWER(@sVal) IN (N''false'', N''0'') THEN 0 ELSE 1 END;

            SET @sVal = JSON_VALUE(@sysJson, ''$.sundayNightOff'');
            IF @sVal IS NOT NULL SET @sundayNightOff = CASE WHEN LOWER(@sVal) IN (N''false'', N''0'') THEN 0 ELSE 1 END;

            SET @sVal = JSON_VALUE(@sysJson, ''$.holidayAutoOvertime'');
            IF @sVal IS NOT NULL SET @holidayAutoOt = CASE WHEN LOWER(@sVal) IN (N''false'', N''0'') THEN 0 ELSE 1 END;

            SET @holidayOtHourMin = ISNULL(TRY_CAST(JSON_VALUE(@sysJson, ''$.holidayOtHourMinMin'') AS int), @holidayOtHourMin);
        END
    END
    IF @holidayOtHourMin < 0 SET @holidayOtHourMin = 0;
    IF @holidayOtHourMin > 60 SET @holidayOtHourMin = 60;

    IF OBJECT_ID(N''dbo.usp_InheritStopReason'', N''P'') IS NOT NULL
       AND @To >= DATEADD(day, -2, @now)
        EXEC dbo.usp_InheritStopReason;

    IF OBJECT_ID(''tempdb..#hr'') IS NOT NULL DROP TABLE #hr;
    WITH n AS (SELECT TOP (DATEDIFF(hour, @From, @To)) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS k
               FROM sys.all_objects a CROSS JOIN sys.all_objects b)
    SELECT DATEADD(hour, k, @From) AS H0,
           CASE WHEN DATEADD(hour, k + 1, @From) < @now THEN DATEADD(hour, k + 1, @From) ELSE CAST(@now AS datetime2(0)) END AS H1,
           CAST(1 AS bit) AS IsWorking
    INTO #hr FROM n;
    DELETE FROM #hr WHERE H0 >= @now;
    IF NOT EXISTS (SELECT 1 FROM #hr) RETURN;
    DECLARE @a datetime2(0) = (SELECT MIN(H0) FROM #hr), @b datetime2(0) = (SELECT MAX(H1) FROM #hr);

    /* Xác định IsWorking cho từng giờ theo ca chứa H0 */
    IF OBJECT_ID(''tempdb..#sw'') IS NOT NULL DROP TABLE #sw;
    WITH d AS (SELECT DATEADD(day, -1, CAST(@a AS date)) AS D
               UNION ALL SELECT DATEADD(day, 1, D) FROM d WHERE D < CAST(@b AS date))
    SELECT x.ShiftStart, x.ShiftEnd,
           COALESCE(
               wcShift.IsWorking,
               wcDay.IsWorking,
               CASE
                   WHEN DATEDIFF(day, ''19000107'', d.D) % 7 = 0
                        AND ((s.EndTime > s.StartTime AND @sundayDayOff = 1)
                          OR (s.EndTime <= s.StartTime AND @sundayNightOff = 1))
                   THEN CAST(0 AS bit)
                   ELSE CAST(1 AS bit)
               END
           ) AS IsWorking
    INTO #sw
    FROM d
    CROSS JOIN dbo.Shift s
    LEFT JOIN dbo.WorkCalendar wcShift ON wcShift.WorkDate = d.D AND wcShift.ShiftId = s.ShiftId
    LEFT JOIN dbo.WorkCalendar wcDay   ON wcDay.WorkDate   = d.D AND wcDay.ShiftId IS NULL
    CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, s.StartTime), CAST(d.D AS datetime2(0))) AS ShiftStart,
                        DATEADD(second, DATEDIFF(second, @t0, s.EndTime),
                                CAST(CASE WHEN s.EndTime <= s.StartTime THEN DATEADD(day, 1, d.D) ELSE d.D END AS datetime2(0))) AS ShiftEnd) x
    WHERE s.Active = 1
    OPTION (MAXRECURSION 400);

    UPDATE h SET IsWorking = sw.IsWorking
    FROM #hr h
    CROSS APPLY (SELECT TOP (1) w.IsWorking FROM #sw w WHERE w.ShiftStart <= h.H0 AND h.H0 < w.ShiftEnd ORDER BY w.ShiftStart DESC) sw;

    IF OBJECT_ID(''tempdb..#brk'') IS NOT NULL DROP TABLE #brk;
    WITH d AS (SELECT DATEADD(day, -1, CAST(@a AS date)) AS D
               UNION ALL SELECT DATEADD(day, 1, D) FROM d WHERE D < CAST(@b AS date))
    SELECT x.BStart, x.BEnd INTO #brk
    FROM d
    JOIN dbo.ShiftBreak sb ON 1 = 1
    JOIN dbo.Shift s ON s.ShiftId = sb.ShiftId AND s.Active = 1
    CROSS APPLY (SELECT CASE WHEN sb.StartTime < s.StartTime THEN DATEADD(day, 1, d.D) ELSE d.D END AS BDate) bd
    CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, sb.StartTime), CAST(bd.BDate AS datetime2(0))) AS BStart,
                        DATEADD(second, DATEDIFF(second, @t0, sb.EndTime),
                                CAST(CASE WHEN sb.EndTime <= sb.StartTime THEN DATEADD(day, 1, bd.BDate) ELSE bd.BDate END AS datetime2(0))) AS BEnd) x
    OPTION (MAXRECURSION 400);

    IF OBJECT_ID(''tempdb..#iv'') IS NOT NULL DROP TABLE #iv;
    SELECT x.MachineId, x.Status, x.ReasonCode, x.StartTime, x.EndTime
    INTO #iv
    FROM (
        SELECT e.MachineId, e.Status, e.ReasonCode, e.StartTime,
               ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), @now) AS EndTime
        FROM dbo.StatusEvent e
        WHERE e.StartTime < @b
          AND e.StartTime >= ISNULL((SELECT MAX(p.StartTime) FROM dbo.StatusEvent p
                                     WHERE p.MachineId = e.MachineId AND p.StartTime <= @a), @a)
    ) x
    WHERE x.EndTime > @a
    OPTION (RECOMPILE);

    IF OBJECT_ID(''tempdb..#tm'') IS NOT NULL DROP TABLE #tm;
    SELECT m.MachineId, w.H0,
           ISNULL(SUM(CASE WHEN iv.Status = 1 THEN o.Sec END), 0) AS RunSec,
           ISNULL(SUM(CASE WHEN iv.Status = 2 THEN o.Sec END), 0) AS IdleSec,
           ISNULL(SUM(CASE WHEN iv.Status = 3 THEN o.Sec END), 0) AS AlarmSec,
           ISNULL(SUM(CASE WHEN iv.Status = 0 THEN o.Sec END), 0) AS OfflineSec,
           ISNULL(SUM(CASE WHEN iv.Status <> 1 AND r.IsPlanned = 1
                           THEN CASE WHEN o.Sec > bo.Sec THEN o.Sec - bo.Sec ELSE 0 END
                           END), 0) AS PlannedStopSec
    INTO #tm
    FROM #hr w
    CROSS JOIN dbo.Machine m
    LEFT JOIN #iv iv ON iv.MachineId = m.MachineId AND iv.EndTime > w.H0 AND iv.StartTime < w.H1
    LEFT JOIN dbo.StopReason r ON r.Code = iv.ReasonCode
    CROSS APPLY (SELECT CASE WHEN iv.MachineId IS NULL THEN 0 ELSE
                     DATEDIFF(second, CASE WHEN iv.StartTime > w.H0 THEN iv.StartTime ELSE w.H0 END,
                                      CASE WHEN iv.EndTime   < w.H1 THEN iv.EndTime   ELSE w.H1 END) END AS Sec,
                     CASE WHEN iv.StartTime > w.H0 THEN iv.StartTime ELSE w.H0 END AS S0,
                     CASE WHEN iv.EndTime   < w.H1 THEN iv.EndTime   ELSE w.H1 END AS S1) o
    OUTER APPLY (SELECT ISNULL(SUM(ov.Sec), 0) AS Sec
                 FROM #brk b
                 CROSS APPLY (SELECT DATEDIFF(second,
                                     CASE WHEN b.BStart > o.S0 THEN b.BStart ELSE o.S0 END,
                                     CASE WHEN b.BEnd   < o.S1 THEN b.BEnd   ELSE o.S1 END) AS Sec) ov
                 WHERE iv.MachineId IS NOT NULL AND iv.Status <> 1 AND r.IsPlanned = 1
                   AND b.BEnd > o.S0 AND b.BStart < o.S1) bo
    WHERE m.Enabled = 1 OR EXISTS (SELECT 1 FROM #iv z WHERE z.MachineId = m.MachineId)
    GROUP BY m.MachineId, w.H0
    HAVING COUNT(iv.MachineId) > 0;

    IF OBJECT_ID(''tempdb..#sh'') IS NOT NULL DROP TABLE #sh;
    SELECT s.MachineId, DATEADD(hour, DATEDIFF(hour, ''20000101'', s.Ts), CAST(''20000101'' AS datetime2(0))) AS H0,
           i.MoldId, s.ShotDelta, s.CycleTimeSec, md.StdCycleSec, md.Cavity
    INTO #sh
    FROM dbo.Shot s
    LEFT JOIN dbo.vw_MoldInterval i ON i.MachineId = s.MachineId AND s.Ts >= i.StartTime AND (i.EndTime IS NULL OR s.Ts < i.EndTime)
    LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId
    WHERE s.Ts >= @a AND s.Ts < @b
    OPTION (RECOMPILE);

    IF OBJECT_ID(''tempdb..#sg'') IS NOT NULL DROP TABLE #sg;
    SELECT MachineId, H0,
           SUM(ShotDelta) AS Shots,
           SUM(ShotDelta * ISNULL(Cavity, 1)) AS Parts,
           /* 03/12/2026: shot thiếu khuôn không làm P = NULL cả giờ; StdRunSec quy đổi = StdRunSec(shot có khuôn) x Shots / MoldShots */
           CASE WHEN SUM(CASE WHEN StdCycleSec IS NOT NULL THEN ShotDelta ELSE 0 END) > 0
                THEN SUM(CAST(ShotDelta AS float) * StdCycleSec) * SUM(CAST(ShotDelta AS float))
                     / SUM(CASE WHEN StdCycleSec IS NOT NULL THEN CAST(ShotDelta AS float) ELSE 0 END) END AS StdRunSec,
           SUM(CASE WHEN ShotDelta = 1 AND CycleTimeSec > 0 AND CycleTimeSec <= ISNULL(3 * StdCycleSec, 600) THEN CAST(CycleTimeSec AS float) END) AS CycleSum,
           SUM(CASE WHEN ShotDelta = 1 AND CycleTimeSec > 0 AND CycleTimeSec <= ISNULL(3 * StdCycleSec, 600) THEN 1 ELSE 0 END) AS CycleN
    INTO #sg FROM #sh GROUP BY MachineId, H0;

    IF OBJECT_ID(''tempdb..#mm'') IS NOT NULL DROP TABLE #mm;
    SELECT MachineId, H0, MoldId INTO #mm
    FROM (SELECT MachineId, H0, MoldId, ROW_NUMBER() OVER (PARTITION BY MachineId, H0 ORDER BY SUM(ShotDelta) DESC) AS rn
          FROM #sh WHERE MoldId IS NOT NULL GROUP BY MachineId, H0, MoldId) z
    WHERE rn = 1;

    MERGE dbo.ShotHour AS tgt
    USING (
        SELECT t.MachineId, t.H0,
               DATEDIFF(second, w.H0, w.H1) AS ElapsedSec,
               ISNULL(bk.Sec, 0) AS BreakSec,
               CASE
                   WHEN w.IsWorking = 1 THEN t.PlannedStopSec
                   WHEN @holidayAutoOt = 1 AND ISNULL(g.Shots, 0) > 0 AND ((@holidayOtHourMin > 0 AND t.RunSec >= @holidayOtHourMin * 60) OR (@holidayOtHourMin = 0 AND t.RunSec > 0))
                        THEN t.PlannedStopSec
                   WHEN DATEDIFF(second, w.H0, w.H1) > ISNULL(bk.Sec, 0)
                        THEN DATEDIFF(second, w.H0, w.H1) - ISNULL(bk.Sec, 0)
                   ELSE 0
               END AS PlannedStopSec,
               t.RunSec, t.IdleSec, t.AlarmSec, t.OfflineSec,
               ISNULL(g.Shots, 0) AS Shots, ISNULL(g.Parts, 0) AS Parts, g.StdRunSec, g.CycleSum, ISNULL(g.CycleN, 0) AS CycleN,
               ISNULL(mm.MoldId, (SELECT TOP (1) i.MoldId FROM dbo.vw_MoldInterval i
                                  WHERE i.MachineId = t.MachineId AND i.StartTime < w.H1 AND (i.EndTime IS NULL OR i.EndTime > w.H0)
                                  ORDER BY i.StartTime DESC)) AS MoldId
        FROM #tm t
        JOIN #hr w ON w.H0 = t.H0
        LEFT JOIN #sg g ON g.MachineId = t.MachineId AND g.H0 = t.H0
        LEFT JOIN #mm mm ON mm.MachineId = t.MachineId AND mm.H0 = t.H0
        LEFT JOIN (SELECT w2.H0, SUM(ov.Sec) AS Sec
                   FROM #hr w2 JOIN #brk b ON b.BEnd > w2.H0 AND b.BStart < w2.H1
                   CROSS APPLY (SELECT DATEDIFF(second, CASE WHEN b.BStart > w2.H0 THEN b.BStart ELSE w2.H0 END,
                                                        CASE WHEN b.BEnd   < w2.H1 THEN b.BEnd   ELSE w2.H1 END) AS Sec) ov
                   GROUP BY w2.H0) bk ON bk.H0 = t.H0
    ) AS src
    ON tgt.MachineId = src.MachineId AND tgt.HourStart = src.H0
    WHEN MATCHED THEN UPDATE SET
        ElapsedSec = src.ElapsedSec, BreakSec = src.BreakSec, PlannedStopSec = src.PlannedStopSec, RunSec = src.RunSec,
        IdleSec = src.IdleSec, AlarmSec = src.AlarmSec, OfflineSec = src.OfflineSec, Shots = src.Shots, Parts = src.Parts,
        StdRunSec = src.StdRunSec, CycleSum = src.CycleSum, CycleN = src.CycleN, MoldId = src.MoldId, UpdatedAt = SYSDATETIME()
    WHEN NOT MATCHED THEN INSERT
        (MachineId, HourStart, ElapsedSec, BreakSec, PlannedStopSec, RunSec, IdleSec, AlarmSec, OfflineSec,
         Shots, Parts, StdRunSec, CycleSum, CycleN, MoldId, UpdatedAt)
        VALUES (src.MachineId, src.H0, src.ElapsedSec, src.BreakSec, src.PlannedStopSec, src.RunSec, src.IdleSec, src.AlarmSec,
                src.OfflineSec, src.Shots, src.Parts, src.StdRunSec, src.CycleSum, src.CycleN, src.MoldId, SYSDATETIME());
END');
END
GO

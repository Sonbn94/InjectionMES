/* =====================================================================
   InjectionMES – 02_Oee_Views.sql
   Thủ tục tính OEE theo ca + các view cho Grafana.  Yêu cầu SQL Server 2016 SP1 trở lên.
   ===================================================================== */
USE MES;
GO

/* ---------------------------------------------------------------------
   dbo.usp_CalcOee – tính (lại) OEE cho mọi ca bắt đầu trong [@FromDate, @ToDate].
   Mặc định: hôm qua và hôm nay. An toàn khi chạy lặp lại (MERGE).

   A = Thời gian chạy / (Thời gian ca đã trôi qua – nghỉ theo lịch – dừng có kế hoạch)
   P = Σ(shot × chu kỳ chuẩn của khuôn) / Thời gian chạy
   Q = (Σ shot × cavity – số lỗi) / (Σ shot × cavity)
   OEE = A × P × Q   (mỗi hệ số giới hạn tối đa 1)
   --------------------------------------------------------------------- */
CREATE OR ALTER PROCEDURE dbo.usp_CalcOee
    @FromDate date = NULL,
    @ToDate   date = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now datetime2(3) = SYSDATETIME();
    IF @ToDate   IS NULL SET @ToDate   = CAST(@now AS date);
    IF @FromDate IS NULL SET @FromDate = DATEADD(day, -1, @ToDate);
    DECLARE @t0 time(0) = '00:00:00';

    /* Tự nối lý do cho các lần dừng gần đây trước khi tính OEE (kể cả ca đêm không ai mở web) */
    IF OBJECT_ID(N'dbo.usp_InheritStopReason', N'P') IS NOT NULL
       AND @ToDate >= DATEADD(day, -2, CAST(@now AS date))
        EXEC dbo.usp_InheritStopReason;

    /* 1. Khung thời gian từng ca */
    IF OBJECT_ID('tempdb..#win') IS NOT NULL DROP TABLE #win;
    WITH d AS (
        SELECT @FromDate AS D
        UNION ALL SELECT DATEADD(day, 1, D) FROM d WHERE D < @ToDate
    )
    SELECT s.ShiftId, d.D AS ShiftDate, x.ShiftStart, x.ShiftEnd,
           CASE WHEN x.ShiftEnd < @now THEN x.ShiftEnd ELSE CAST(@now AS datetime2(0)) END AS EffEnd,
           CAST(0 AS int) AS BreakSec
    INTO #win
    FROM d
    CROSS JOIN dbo.Shift s
    CROSS APPLY (SELECT DATEADD(second, DATEDIFF(second, @t0, s.StartTime), CAST(d.D AS datetime2(0))) AS ShiftStart,
                        DATEADD(second, DATEDIFF(second, @t0, s.EndTime),
                                CAST(CASE WHEN s.EndTime <= s.StartTime THEN DATEADD(day, 1, d.D) ELSE d.D END AS datetime2(0))) AS ShiftEnd) x
    WHERE s.Active = 1
    OPTION (MAXRECURSION 1000);

    DELETE FROM #win WHERE ShiftStart >= @now;          -- ca chưa bắt đầu
    IF NOT EXISTS (SELECT 1 FROM #win) RETURN;

    /* Giờ nghỉ đã cắt vào [ShiftStart, EffEnd) từng ca – tránh trừ kép với dừng có kế hoạch */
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
    WHERE x.EndTime > @minStart;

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
    WHERE m.Enabled = 1
    GROUP BY m.MachineId, w.ShiftId, w.ShiftDate
    HAVING COUNT(iv.MachineId) > 0;

    /* 4. Shot, sản phẩm, thời gian chuẩn (khuôn theo lần thay khuôn gần nhất trước shot) */
    IF OBJECT_ID('tempdb..#sh') IS NOT NULL DROP TABLE #sh;
    SELECT s.MachineId, w.ShiftId, w.ShiftDate,
           SUM(s.ShotDelta)                                AS Shots,
           SUM(s.ShotDelta * ISNULL(md.Cavity, 1))         AS Parts,
           SUM(CAST(s.ShotDelta AS float) * md.StdCycleSec) AS StdRunSec,
           SUM(CASE WHEN md.MoldId IS NULL THEN 1 ELSE 0 END) AS NoMoldShots
    INTO #sh
    FROM #win w
    JOIN dbo.Shot s ON s.Ts >= w.ShiftStart AND s.Ts < w.EffEnd
    OUTER APPLY (SELECT TOP (1) mc.MoldId FROM dbo.MoldChange mc
                 WHERE mc.MachineId = s.MachineId AND mc.StartTime <= s.Ts
                 ORDER BY mc.StartTime DESC, mc.Id DESC) cm
    LEFT JOIN dbo.Mold md ON md.MoldId = cm.MoldId
    GROUP BY s.MachineId, w.ShiftId, w.ShiftDate;

    /* 5. Gộp + ghi vào OeeShift */
    WITH calc AS (
        SELECT t.MachineId, t.ShiftDate, t.ShiftId, w.ShiftStart, w.ShiftEnd,
               DATEDIFF(second, w.ShiftStart, w.EffEnd) AS ElapsedSec,
               w.BreakSec, t.PlannedStopSec,
               CASE WHEN DATEDIFF(second, w.ShiftStart, w.EffEnd) - w.BreakSec - t.PlannedStopSec > 0
                    THEN DATEDIFF(second, w.ShiftStart, w.EffEnd) - w.BreakSec - t.PlannedStopSec ELSE 0 END AS PlannedSec,
               t.RunSec, t.IdleSec, t.AlarmSec, t.OfflineSec,
               ISNULL(sh.Shots, 0) AS Shots, ISNULL(sh.Parts, 0) AS Parts,
               CASE WHEN ISNULL(sh.NoMoldShots, 0) = 0 THEN sh.StdRunSec END AS StdRunSec,   -- thiếu khuôn => không tính P
               ISNULL(rj.Qty, 0) AS Rejects
        FROM #tm t
        JOIN #win w ON w.ShiftId = t.ShiftId AND w.ShiftDate = t.ShiftDate
        LEFT JOIN #sh sh ON sh.MachineId = t.MachineId AND sh.ShiftId = t.ShiftId AND sh.ShiftDate = t.ShiftDate
        OUTER APPLY (SELECT SUM(r.Qty) AS Qty FROM dbo.Reject r
                     WHERE r.MachineId = t.MachineId AND r.ShiftId = t.ShiftId AND r.ShiftDate = t.ShiftDate) rj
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

/* dbo.usp_PurgeOldData: định nghĩa ở 05_Upgrade_v2.sql (xóa cả Shot + Sample). Bỏ khỏi đây 24/11/2026: chạy lại riêng 02 không còn làm thủ tục xóa về bản cũ. */

/* ---------------------------------------------------------------------
   Đổi giờ cho Grafana: database lưu GIỜ ĐỊA PHƯƠNG (UTC+7), Grafana làm việc theo UTC.
   Trong truy vấn Grafana:  WHERE Ts >= dbo.fn_ToLocal($__timeFrom()) AND Ts < dbo.fn_ToLocal($__timeTo())
                             SELECT dbo.fn_ToUtc(Ts) AS time ...
   'SE Asia Standard Time' = múi giờ Windows của Việt Nam (UTC+7, không đổi giờ mùa hè).
   --------------------------------------------------------------------- */
CREATE OR ALTER FUNCTION dbo.fn_ToLocal (@utc datetimeoffset(3))
RETURNS datetime2(3)
AS
BEGIN
    RETURN CAST(@utc AT TIME ZONE 'SE Asia Standard Time' AS datetime2(3));
END
GO

CREATE OR ALTER FUNCTION dbo.fn_ToUtc (@local datetime2(3))
RETURNS datetime2(3)
AS
BEGIN
    RETURN CAST((@local AT TIME ZONE 'SE Asia Standard Time') AT TIME ZONE 'UTC' AS datetime2(3));
END
GO

/* ---------------------------------------------------------------------
   VIEW cho Grafana
   --------------------------------------------------------------------- */

/* Khoảng trạng thái có thời điểm kết thúc – dùng cho biểu đồ State timeline */
CREATE OR ALTER VIEW dbo.vw_StatusInterval AS
SELECT e.Id, e.MachineId, m.Code AS MachineCode, e.StartTime,
       ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime,
       e.Status, sn.Name AS StatusName, e.ReasonCode, r.Name AS ReasonName, r.IsPlanned, e.AlarmText, e.Note
FROM dbo.StatusEvent e
JOIN dbo.Machine m ON m.MachineId = e.MachineId
LEFT JOIN dbo.StatusName sn ON sn.Status = e.Status
LEFT JOIN dbo.StopReason r ON r.Code = e.ReasonCode;
GO

/* Tổng quan xưởng: mỗi máy 1 dòng, kèm khuôn hiện tại và OEE ca hiện tại */
CREATE OR ALTER VIEW dbo.vw_MachineOverview AS
SELECT m.MachineId, m.Code AS MachineCode, m.Name, m.Brand, m.Model, m.Area, m.SortOrder,
       ISNULL(l.Status, 0) AS Status,
       ISNULL(sn.Name, N'Chưa có dữ liệu') AS StatusName,
       l.StatusSince,
       DATEDIFF(minute, l.StatusSince, SYSDATETIME()) AS StatusMinutes,
       l.ShotCount, l.LastShotTime, l.LastCycleSec, l.AlarmText, l.LastError, l.LastUpdate,
       md.Code AS MoldCode, md.ProductName, md.StdCycleSec, md.Cavity,
       o.ShiftDate, o.ShiftId, o.Shots AS ShiftShots, o.TotalParts AS ShiftParts,
       o.Availability, o.Performance, o.Quality, o.OEE
FROM dbo.Machine m
LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId
LEFT JOIN dbo.StatusName sn ON sn.Status = l.Status
OUTER APPLY (SELECT TOP (1) mc.MoldId FROM dbo.MoldChange mc
             WHERE mc.MachineId = m.MachineId AND mc.StartTime <= SYSDATETIME()
             ORDER BY mc.StartTime DESC) cm
LEFT JOIN dbo.Mold md ON md.MoldId = cm.MoldId
OUTER APPLY (SELECT TOP (1) x.* FROM dbo.OeeShift x
             WHERE x.MachineId = m.MachineId AND x.ShiftStart <= SYSDATETIME()
             ORDER BY x.ShiftStart DESC) o
WHERE m.Enabled = 1;
GO

/* OEE theo ca kèm tên máy, tên ca */
CREATE OR ALTER VIEW dbo.vw_OeeShift AS
SELECT o.*, m.Code AS MachineCode, m.Area, s.Name AS ShiftName
FROM dbo.OeeShift o
JOIN dbo.Machine m ON m.MachineId = o.MachineId
JOIN dbo.Shift s ON s.ShiftId = o.ShiftId;
GO

/* Thời gian dừng theo lý do (chưa gán lý do = 'Chưa nhập lý do') */
CREATE OR ALTER VIEW dbo.vw_Downtime AS
SELECT i.MachineId, i.MachineCode, i.StartTime, i.EndTime,
       DATEDIFF(second, i.StartTime, i.EndTime) AS DurationSec,
       i.Status, i.StatusName,
       ISNULL(i.ReasonName, N'Chưa nhập lý do') AS ReasonName, i.IsPlanned, i.AlarmText
FROM dbo.vw_StatusInterval i
WHERE i.Status IN (2, 3) OR (i.Status = 0 AND i.ReasonCode IS NOT NULL);
GO
PRINT N'02_Oee_Views: xong';
GO

/* =====================================================================
   InjectionMES – 34_ShotTheoGio_KhachHang.sql   (25/11/2026)
   1. dbo.ShotHour: shot + thời gian Chạy / Dừng / Lỗi / Mất kết nối của từng máy theo TỪNG GIỜ
      (giữ lâu dài, kể cả khi bảng Shot đã dọn sau 2 năm) → OEE theo giờ (A, P).
      dbo.usp_CalcShotHour tính (lại) các giờ trong [@From, @To); MesWeb gọi mỗi 5 phút.
   2. Danh mục khuôn: cột ProductName nay là KHÁCH HÀNG – bỏ phần " | Asset Jxxxx" (mã tài sản đã ở cột AssetCode).
   Chạy lại nhiều lần không đổi gì.
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.ShotHour') IS NULL
CREATE TABLE dbo.ShotHour (
    MachineId      int          NOT NULL,
    HourStart      datetime2(0) NOT NULL,      -- đầu giờ (08:00, 09:00…)
    ElapsedSec     int          NOT NULL,      -- 3600, giờ đang chạy thì < 3600
    BreakSec       int          NOT NULL,      -- giờ nghỉ theo lịch ca
    PlannedStopSec int          NOT NULL,      -- dừng có kế hoạch (lý do IsPlanned = 1)
    RunSec         int          NOT NULL,
    IdleSec        int          NOT NULL,
    AlarmSec       int          NOT NULL,
    OfflineSec     int          NOT NULL,
    Shots          int          NOT NULL,
    Parts          int          NOT NULL,      -- shot × cavity
    StdRunSec      float        NULL,          -- Σ shot × chu kỳ chuẩn (NULL nếu có shot chưa khai báo khuôn)
    CycleSum       float        NULL,          -- tổng chu kỳ các shot bình thường (để tính chu kỳ trung bình)
    CycleN         int          NOT NULL,
    MoldId         int          NULL,          -- khuôn chạy nhiều shot nhất trong giờ
    UpdatedAt      datetime2(0) NOT NULL CONSTRAINT DF_ShotHour_Upd DEFAULT (SYSDATETIME()),
    CONSTRAINT PK_ShotHour PRIMARY KEY CLUSTERED (MachineId, HourStart)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ShotHour_Hour')
    CREATE INDEX IX_ShotHour_Hour ON dbo.ShotHour (HourStart) INCLUDE (MachineId, Shots, RunSec);
GO

CREATE OR ALTER PROCEDURE dbo.usp_CalcShotHour
    @From datetime2(0) = NULL,     -- mặc định: 3 giờ gần nhất
    @To   datetime2(0) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now datetime2(3) = SYSDATETIME();
    DECLARE @nowH datetime2(0) = DATEADD(hour, DATEDIFF(hour, '20000101', @now), CAST('20000101' AS datetime2(0)));
    IF @To IS NULL OR @To > @now SET @To = DATEADD(hour, 1, @nowH);
    IF @From IS NULL SET @From = DATEADD(hour, -3, @nowH);
    SET @From = DATEADD(hour, DATEDIFF(hour, '20000101', @From), CAST('20000101' AS datetime2(0)));
    IF @From >= @To RETURN;
    IF DATEDIFF(day, @From, @To) > 62 SET @From = DATEADD(day, -62, @To);     -- 1 lần tối đa ~2 tháng
    DECLARE @t0 time(0) = '00:00:00';

    IF OBJECT_ID(N'dbo.usp_InheritStopReason', N'P') IS NOT NULL
       AND @To >= DATEADD(day, -2, @now)
        EXEC dbo.usp_InheritStopReason;

    /* 1. Các giờ */
    IF OBJECT_ID('tempdb..#hr') IS NOT NULL DROP TABLE #hr;
    WITH n AS (SELECT TOP (DATEDIFF(hour, @From, @To)) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS k
               FROM sys.all_objects a CROSS JOIN sys.all_objects b)
    SELECT DATEADD(hour, k, @From) AS H0,
           CASE WHEN DATEADD(hour, k + 1, @From) < @now THEN DATEADD(hour, k + 1, @From) ELSE CAST(@now AS datetime2(0)) END AS H1
    INTO #hr FROM n;
    DELETE FROM #hr WHERE H0 >= @now;
    IF NOT EXISTS (SELECT 1 FROM #hr) RETURN;
    DECLARE @a datetime2(0) = (SELECT MIN(H0) FROM #hr), @b datetime2(0) = (SELECT MAX(H1) FROM #hr);

    /* 2. Giờ nghỉ theo lịch (giống usp_CalcOee: nghỉ có giờ < giờ vào ca thì thuộc ngày hôm sau) */
    IF OBJECT_ID('tempdb..#brk') IS NOT NULL DROP TABLE #brk;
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

    /* 3. Khoảng trạng thái */
    IF OBJECT_ID('tempdb..#iv') IS NOT NULL DROP TABLE #iv;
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
    WHERE x.EndTime > @a;

    /* 4. Thời gian theo trạng thái trong từng giờ (máy đang bật thu thập + máy có sự kiện) */
    IF OBJECT_ID('tempdb..#tm') IS NOT NULL DROP TABLE #tm;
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

    /* 5. Shot theo giờ + khuôn */
    IF OBJECT_ID('tempdb..#sh') IS NOT NULL DROP TABLE #sh;
    SELECT s.MachineId, DATEADD(hour, DATEDIFF(hour, '20000101', s.Ts), CAST('20000101' AS datetime2(0))) AS H0,
           i.MoldId, s.ShotDelta, s.CycleTimeSec, md.StdCycleSec, md.Cavity
    INTO #sh
    FROM dbo.Shot s
    LEFT JOIN dbo.vw_MoldInterval i ON i.MachineId = s.MachineId AND s.Ts >= i.StartTime AND (i.EndTime IS NULL OR s.Ts < i.EndTime)
    LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId
    WHERE s.Ts >= @a AND s.Ts < @b;

    IF OBJECT_ID('tempdb..#sg') IS NOT NULL DROP TABLE #sg;
    SELECT MachineId, H0,
           SUM(ShotDelta) AS Shots,
           SUM(ShotDelta * ISNULL(Cavity, 1)) AS Parts,
           CASE WHEN SUM(CASE WHEN MoldId IS NULL OR StdCycleSec IS NULL THEN 1 ELSE 0 END) = 0
                THEN SUM(CAST(ShotDelta AS float) * StdCycleSec) END AS StdRunSec,
           SUM(CASE WHEN ShotDelta = 1 AND CycleTimeSec > 0 AND CycleTimeSec <= ISNULL(3 * StdCycleSec, 600) THEN CAST(CycleTimeSec AS float) END) AS CycleSum,
           SUM(CASE WHEN ShotDelta = 1 AND CycleTimeSec > 0 AND CycleTimeSec <= ISNULL(3 * StdCycleSec, 600) THEN 1 ELSE 0 END) AS CycleN
    INTO #sg FROM #sh GROUP BY MachineId, H0;

    IF OBJECT_ID('tempdb..#mm') IS NOT NULL DROP TABLE #mm;
    SELECT MachineId, H0, MoldId INTO #mm
    FROM (SELECT MachineId, H0, MoldId, ROW_NUMBER() OVER (PARTITION BY MachineId, H0 ORDER BY SUM(ShotDelta) DESC) AS rn
          FROM #sh WHERE MoldId IS NOT NULL GROUP BY MachineId, H0, MoldId) z
    WHERE rn = 1;

    /* 6. Ghi */
    MERGE dbo.ShotHour AS tgt
    USING (
        SELECT t.MachineId, t.H0, DATEDIFF(second, w.H0, w.H1) AS ElapsedSec,
               ISNULL(bk.Sec, 0) AS BreakSec,
               t.PlannedStopSec, t.RunSec, t.IdleSec, t.AlarmSec, t.OfflineSec,
               ISNULL(g.Shots, 0) AS Shots, ISNULL(g.Parts, 0) AS Parts, g.StdRunSec, g.CycleSum, ISNULL(g.CycleN, 0) AS CycleN,
               ISNULL(mm.MoldId, (SELECT TOP (1) i.MoldId FROM dbo.vw_MoldInterval i
                                  WHERE i.MachineId = t.MachineId AND i.StartTime < w.H1 AND (i.EndTime IS NULL OR i.EndTime > w.H0)
                                  ORDER BY i.StartTime DESC)) AS MoldId
        FROM #tm t
        JOIN #hr w ON w.H0 = t.H0
        LEFT JOIN #sg g ON g.MachineId = t.MachineId AND g.H0 = t.H0
        LEFT JOIN #mm mm ON mm.MachineId = t.MachineId AND mm.H0 = t.H0
        LEFT JOIN (SELECT w2.H0, SUM(ov.Sec) AS Sec                 -- giờ nghỉ trong từng giờ (tính riêng: tránh lỗi 8124)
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
END
GO

/* View cho Grafana / báo cáo: A, P, A×P theo giờ */
CREATE OR ALTER VIEW dbo.vw_ShotHour AS
SELECT h.MachineId, m.Code AS MachineCode, h.HourStart, h.ElapsedSec, h.BreakSec, h.PlannedStopSec,
       x.PlannedSec, h.RunSec, h.IdleSec, h.AlarmSec, h.OfflineSec, h.Shots, h.Parts, h.StdRunSec,
       CAST(h.CycleSum / NULLIF(h.CycleN, 0) AS decimal(9,2)) AS AvgCycleSec, md.StdCycleSec, h.MoldId, md.Code AS MoldCode,
       CAST(CASE WHEN x.PlannedSec > 0 THEN CASE WHEN h.RunSec >= x.PlannedSec THEN 1.0 ELSE CAST(h.RunSec AS float) / x.PlannedSec END END AS decimal(6,4)) AS Availability,
       CAST(CASE WHEN h.RunSec > 0 AND h.StdRunSec IS NOT NULL THEN CASE WHEN h.StdRunSec >= h.RunSec THEN 1.0 ELSE h.StdRunSec / h.RunSec END END AS decimal(6,4)) AS Performance
FROM dbo.ShotHour h
JOIN dbo.Machine m ON m.MachineId = h.MachineId
LEFT JOIN dbo.Mold md ON md.MoldId = h.MoldId
CROSS APPLY (SELECT CASE WHEN h.ElapsedSec - h.BreakSec - h.PlannedStopSec > 0 THEN h.ElapsedSec - h.BreakSec - h.PlannedStopSec ELSE 0 END AS PlannedSec) x;
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT EXECUTE ON OBJECT::dbo.usp_CalcShotHour TO mes_app;
    GRANT SELECT ON dbo.vw_ShotHour TO mes_app;
END
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL GRANT SELECT ON dbo.vw_ShotHour TO mes_grafana;
GO

/* Tính lại toàn bộ dữ liệu shot đã có (từng 7 ngày một) – lần đầu cài */
DECLARE @d datetime2(0) = (SELECT CAST(CAST(MIN(Ts) AS date) AS datetime2(0)) FROM dbo.Shot), @end datetime2(0) = SYSDATETIME();
IF @d IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.ShotHour WHERE HourStart <= DATEADD(day, 1, @d))
BEGIN
    IF @d < DATEADD(day, -400, @end) SET @d = CAST(CAST(DATEADD(day, -400, @end) AS date) AS datetime2(0));
    WHILE @d < @end
    BEGIN
        DECLARE @e datetime2(0) = DATEADD(day, 7, @d);
        EXEC dbo.usp_CalcShotHour @From = @d, @To = @e;
        SET @d = @e;
    END
END
GO

/* ---- 2. Khách hàng: "SAMKWANG | Asset J46387" → "SAMKWANG" (chỉ khi mã tài sản đã nằm ở cột AssetCode) ---- */
UPDATE dbo.Mold
SET ProductName = NULLIF(LTRIM(RTRIM(LEFT(ProductName, CHARINDEX(N'|', ProductName) - 1))), N'')
WHERE CHARINDEX(N'| Asset ', ProductName) > 0 AND AssetCode IS NOT NULL;
GO

DECLARE @n int = (SELECT COUNT(*) FROM dbo.ShotHour), @k int = (SELECT COUNT(*) FROM dbo.Mold WHERE ProductName LIKE N'%| Asset %');
PRINT N'34_ShotTheoGio_KhachHang: ShotHour ' + CAST(@n AS nvarchar(20)) + N' dòng; khuôn còn "| Asset" trong Khách hàng: ' + CAST(@k AS nvarchar(20));
GO

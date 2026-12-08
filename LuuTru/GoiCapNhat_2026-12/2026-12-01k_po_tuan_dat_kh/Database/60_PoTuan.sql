/* =====================================================================
   InjectionMES – 60_PoTuan.sql   (01/12/2026)
   PO tuần ("PO WEEK SHORT" từ file KHSX):
     - Tạo bảng dbo.PlanWeekPo lưu tổng PO theo tuần (Thứ 7 → Thứ 6) của từng mã.
     - Cập nhật inline table function dbo.fn_PlanShiftProgress(@d):
         + ShiftWin lấy từ dbo.Shift WHERE Active = 1.
         + Thêm dòng ảo PoOnly = 1 cho mã có PoQty > 0 nhưng chưa có dòng
           PlanShift nào có PlanQty > 0 trong cả tuần.
         + Bổ sung các cột PoOnly, WeekStart, PoWeek ở cuối kết quả.
     - Cấp quyền cho mes_app và mes_grafana.
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.PlanWeekPo', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanWeekPo (
        WeekStart   date          NOT NULL,   -- Thứ 7 đầu tuần
        ItemCode    nvarchar(60)  NOT NULL,
        PoQty       int           NOT NULL,
        Vendor      nvarchar(100) NULL,
        Model       nvarchar(100) NULL,
        Item        nvarchar(200) NULL,
        Color       nvarchar(50)  NULL,
        Cavity      int           NULL,
        DayCapacity int           NULL,
        SourceFile  nvarchar(260) NULL,
        UpdatedAt   datetime2(0)  NOT NULL CONSTRAINT DF_PlanWeekPo_Upd DEFAULT (SYSDATETIME()),
        CONSTRAINT PK_PlanWeekPo PRIMARY KEY (WeekStart, ItemCode)
    );
END
GO

CREATE OR ALTER FUNCTION dbo.fn_PlanShiftProgress(@d date)
RETURNS TABLE
AS
RETURN
(
    WITH ShiftWin AS (
        SELECT sh.ShiftId,
               DATEADD(second, DATEDIFF(second, CAST('00:00' AS time), sh.StartTime), CAST(@d AS datetime2(0))) AS ws,
               DATEADD(second, DATEDIFF(second, CAST('00:00' AS time), sh.EndTime),
                       CAST(CASE WHEN sh.EndTime <= sh.StartTime THEN DATEADD(day, 1, @d) ELSE @d END AS datetime2(0))) AS we
        FROM dbo.Shift sh
        WHERE sh.Active = 1
    ),
    Wk AS (
        SELECT DATEADD(day, -(DATEDIFF(day, '19000106', @d) % 7), @d) AS WeekStart
    ),
    PlanBase AS (
        SELECT p.ShiftDate,
               p.ShiftId,
               p.ItemCode,
               p.Vendor,
               p.Model,
               p.Item,
               p.Color,
               p.Cavity,
               p.DayCapacity,
               p.Machines,
               p.PlanQty,
               CAST(0 AS bit) AS PoOnly
        FROM dbo.PlanShift p
        WHERE p.ShiftDate = @d
        UNION ALL
        SELECT @d AS ShiftDate,
               s.ShiftId,
               w.ItemCode,
               w.Vendor,
               w.Model,
               w.Item,
               w.Color,
               w.Cavity,
               ISNULL(w.DayCapacity, 0) AS DayCapacity,
               CAST(0 AS decimal(9,2)) AS Machines,
               0 AS PlanQty,
               /* PoOnly = 1: cả tuần chưa xếp máy → C# tự chia KH; 0: có xếp máy ngày khác / ca khác → KH 0, chỉ để cộng lũy kế tuần */
               CAST(CASE WHEN NOT EXISTS (
                   SELECT 1
                   FROM dbo.PlanShift x
                   WHERE x.ItemCode = w.ItemCode
                     AND x.ShiftDate BETWEEN Wk.WeekStart AND DATEADD(day, 6, Wk.WeekStart)
                     AND x.PlanQty > 0
               ) THEN 1 ELSE 0 END AS bit) AS PoOnly
        FROM dbo.PlanWeekPo w
        CROSS JOIN Wk
        CROSS JOIN dbo.Shift s
        WHERE w.WeekStart = Wk.WeekStart
          AND w.PoQty > 0
          AND s.Active = 1
          AND NOT EXISTS (
              SELECT 1
              FROM dbo.PlanShift x
              WHERE x.ItemCode = w.ItemCode
                AND x.ShiftDate = @d
                AND x.ShiftId = s.ShiftId
          )
    ),
    mi_raw AS (
        SELECT mc.Id,
               mc.MachineId,
               mc.MoldId,
               mc.StartTime,
               LEAD(mc.StartTime) OVER (PARTITION BY mc.MachineId ORDER BY mc.StartTime, mc.Id) AS EndTime
        FROM dbo.MoldChange mc
    ),
    mi AS (
        SELECT r.Id,
               r.MachineId,
               r.MoldId,
               r.StartTime,
               r.EndTime
        FROM mi_raw r
        WHERE r.MoldId IS NOT NULL
          AND EXISTS (
              SELECT 1
              FROM ShiftWin sw
              WHERE (r.EndTime IS NULL OR r.EndTime > sw.ws)
                AND r.StartTime < sw.we
          )
    ),
    ValidDecl AS (
        SELECT m.Id AS MiId,
               d.StartTime,
               d.ItemCode,
               LEAD(d.StartTime) OVER (PARTITION BY m.Id ORDER BY d.StartTime) AS NextStart
        FROM mi m
        JOIN dbo.MachineItemRun d
          ON d.MachineId = m.MachineId
         AND d.StartTime >= m.StartTime
         AND (m.EndTime IS NULL OR d.StartTime < m.EndTime)
        WHERE EXISTS (
            SELECT 1
            FROM dbo.PlanItemMold pim
            WHERE pim.MoldId = m.MoldId
              AND pim.ItemCode = d.ItemCode
        )
    ),
    DeclSeg AS (
        /* Đoạn trước khai báo hợp lệ đầu tiên (hoặc toàn bộ đoạn khuôn nếu chưa khai báo) */
        SELECT m.Id AS MiId,
               m.MachineId,
               m.MoldId,
               m.StartTime AS SegStart,
               COALESCE(fd.FirstStart, m.EndTime) AS SegEnd,
               CAST(NULL AS nvarchar(60)) AS DeclaredItem
        FROM mi m
        OUTER APPLY (
            SELECT MIN(d.StartTime) AS FirstStart
            FROM dbo.MachineItemRun d
            WHERE d.MachineId = m.MachineId
              AND d.StartTime >= m.StartTime
              AND (m.EndTime IS NULL OR d.StartTime < m.EndTime)
              AND EXISTS (
                  SELECT 1
                  FROM dbo.PlanItemMold pim
                  WHERE pim.MoldId = m.MoldId
                    AND pim.ItemCode = d.ItemCode
              )
        ) fd
        WHERE fd.FirstStart IS NULL OR m.StartTime < fd.FirstStart
        UNION ALL
        /* Các đoạn theo khai báo mã đang chạy hợp lệ */
        SELECT m.Id AS MiId,
               m.MachineId,
               m.MoldId,
               vd.StartTime AS SegStart,
               COALESCE(vd.NextStart, m.EndTime) AS SegEnd,
               vd.ItemCode AS DeclaredItem
        FROM mi m
        JOIN ValidDecl vd ON vd.MiId = m.Id
    ),
    SegShot AS (
        SELECT sw.ShiftId,
               ds.MachineId,
               ds.MoldId,
               mo.Cavity,
               ds.DeclaredItem,
               sh_agg.SegShots,
               sh_agg.SegLastShot
        FROM DeclSeg ds
        JOIN ShiftWin sw
          ON (ds.SegEnd IS NULL OR ds.SegEnd > sw.ws)
         AND ds.SegStart < sw.we
        JOIN dbo.Mold mo
          ON mo.MoldId = ds.MoldId
        CROSS APPLY (
            SELECT CASE WHEN ds.SegStart > sw.ws THEN ds.SegStart ELSE sw.ws END AS a,
                   CASE WHEN ds.SegEnd IS NULL OR sw.we < ds.SegEnd THEN sw.we ELSE ds.SegEnd END AS b
        ) rng
        CROSS APPLY (
            SELECT SUM(CASE WHEN s.ShotDelta > 0 THEN CAST(s.ShotDelta AS bigint) ELSE 0 END) AS SegShots,
                   MAX(CASE WHEN s.ShotDelta > 0 THEN s.Ts END) AS SegLastShot
            FROM dbo.Shot s
            WHERE s.MachineId = ds.MachineId
              AND s.Ts >= rng.a
              AND s.Ts < rng.b
        ) sh_agg
        WHERE rng.a < rng.b
          AND sh_agg.SegShots > 0
    ),
    MoldCand AS (
        SELECT pim.MoldId,
               COUNT(*) AS CandCount
        FROM dbo.PlanItemMold pim
        WHERE pim.MoldId IS NOT NULL
        GROUP BY pim.MoldId
    ),
    MoldShiftPlan AS (
        SELECT ps.ShiftId,
               pim.MoldId,
               SUM(CAST(ps.PlanQty AS bigint)) AS PlanQtySum,
               COUNT(*) AS PlanItemCount
        FROM dbo.PlanShift ps
        JOIN dbo.PlanItemMold pim
          ON pim.ItemCode = ps.ItemCode
         AND pim.MoldId IS NOT NULL
        WHERE ps.ShiftDate = @d
          AND ps.PlanQty > 0
        GROUP BY ps.ShiftId, pim.MoldId
    ),
    ItemSeg AS (
        SELECT ss.ShiftId,
               pim.ItemCode,
               ss.MachineId,
               ss.SegLastShot,
               CASE
                   WHEN ss.DeclaredItem IS NOT NULL THEN
                       CASE WHEN ss.DeclaredItem = pim.ItemCode
                            THEN CAST(ss.SegShots AS float) * ss.Cavity
                            ELSE 0.0
                       END
                   WHEN mc.CandCount = 1 THEN
                       CAST(ss.SegShots AS float) * ss.Cavity
                   WHEN ISNULL(msp.PlanItemCount, 0) = 1 AND ISNULL(ps.PlanQty, 0) > 0 THEN
                       CAST(ss.SegShots AS float) * ss.Cavity
                   WHEN ISNULL(msp.PlanItemCount, 0) >= 2 AND ISNULL(msp.PlanQtySum, 0) > 0 AND ISNULL(ps.PlanQty, 0) > 0 THEN
                       CAST(ss.SegShots AS float) * ss.Cavity * ps.PlanQty / msp.PlanQtySum
                   ELSE 0.0
               END AS PartQty,
               CASE
                   WHEN ss.DeclaredItem IS NULL
                    AND mc.CandCount >= 2
                    AND ISNULL(msp.PlanItemCount, 0) >= 2
                    AND ISNULL(ps.PlanQty, 0) > 0
                   THEN 1 ELSE 0
               END AS IsEstimated
        FROM SegShot ss
        JOIN dbo.PlanItemMold pim
          ON pim.MoldId = ss.MoldId
        JOIN MoldCand mc
          ON mc.MoldId = ss.MoldId
        LEFT JOIN MoldShiftPlan msp
          ON msp.ShiftId = ss.ShiftId
         AND msp.MoldId = ss.MoldId
        LEFT JOIN dbo.PlanShift ps
          ON ps.ShiftDate = @d
         AND ps.ShiftId = ss.ShiftId
         AND ps.ItemCode = pim.ItemCode
    ),
    ItemMachineAgg AS (
        SELECT iseg.ShiftId,
               iseg.ItemCode,
               iseg.MachineId,
               SUM(iseg.PartQty) AS MachPartQty,
               MAX(iseg.SegLastShot) AS MachLastShot,
               MAX(iseg.IsEstimated) AS MachEstimated
        FROM ItemSeg iseg
        WHERE iseg.PartQty > 0
        GROUP BY iseg.ShiftId, iseg.ItemCode, iseg.MachineId
    ),
    ItemAgg AS (
        SELECT ima.ShiftId,
               ima.ItemCode,
               CAST(ROUND(SUM(ima.MachPartQty), 0) AS bigint) AS Produced,
               MAX(ima.MachLastShot) AS LastShot,
               CAST(MAX(ima.MachEstimated) AS bit) AS Estimated,
               STRING_AGG(mm.Code, N', ') WITHIN GROUP (ORDER BY mm.Code) AS MachinesRun
        FROM ItemMachineAgg ima
        JOIN dbo.Machine mm ON mm.MachineId = ima.MachineId
        GROUP BY ima.ShiftId, ima.ItemCode
    )
    SELECT p.ShiftDate,
           p.ShiftId,
           sh.Name AS ShiftName,
           p.ItemCode,
           p.Vendor,
           p.Model,
           p.Item,
           p.Color,
           p.Cavity,
           p.DayCapacity,
           p.Machines,
           p.PlanQty,
           mld.MoldCount,
           mld.NoMold,
           ISNULL(ia.Produced, CAST(0 AS bigint)) AS Produced,
           ia.MachinesRun,
           ia.LastShot,
           ISNULL(ia.Estimated, CAST(0 AS bit)) AS Estimated,
           shm.SharedMold,
           p.PoOnly,
           wk.WeekStart,
           po.PoQty AS PoWeek
    FROM PlanBase p
    CROSS JOIN Wk wk
    LEFT JOIN dbo.Shift sh ON sh.ShiftId = p.ShiftId
    LEFT JOIN dbo.PlanWeekPo po ON po.WeekStart = wk.WeekStart AND po.ItemCode = p.ItemCode
    OUTER APPLY (
        SELECT COUNT(pim.MoldId) AS MoldCount,
               ISNULL(MAX(CASE WHEN pim.MoldId IS NULL THEN 1 ELSE 0 END), 0) AS NoMold
        FROM dbo.PlanItemMold pim
        WHERE pim.ItemCode = p.ItemCode
    ) mld
    OUTER APPLY (
        /* 1 = có khuôn của mã này cũng ghép với mã khác (cần khai báo mã đang chạy) */
        SELECT CAST(CASE WHEN EXISTS (
                   SELECT 1
                   FROM dbo.PlanItemMold a
                   JOIN dbo.PlanItemMold o ON o.MoldId = a.MoldId AND o.ItemCode <> a.ItemCode
                   WHERE a.ItemCode = p.ItemCode AND a.MoldId IS NOT NULL
               ) THEN 1 ELSE 0 END AS bit) AS SharedMold
    ) shm
    LEFT JOIN ItemAgg ia
      ON ia.ShiftId = p.ShiftId
     AND ia.ItemCode = p.ItemCode
    WHERE p.ShiftDate = @d
);
GO

IF DATABASE_PRINCIPAL_ID('mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PlanWeekPo TO mes_app;
    GRANT SELECT ON dbo.fn_PlanShiftProgress TO mes_app;
END
IF DATABASE_PRINCIPAL_ID('mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.PlanWeekPo TO mes_grafana;
    GRANT SELECT ON dbo.fn_PlanShiftProgress TO mes_grafana;
END
GO

PRINT N'60_PoTuan: xong';
GO

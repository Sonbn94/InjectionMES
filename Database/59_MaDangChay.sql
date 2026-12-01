/* =====================================================================
   InjectionMES – 59_MaDangChay.sql   (01/12/2026)
   Khai báo mã hàng đang chạy trên máy khi 1 khuôn ghép nhiều mã:
     - Tạo bảng dbo.MachineItemRun (mã hàng đang chạy từ thời điểm StartTime
       trên máy MachineId) cùng chỉ mục duy nhất UX_MachineItemRun.
     - Cập nhật inline table function dbo.fn_PlanShiftProgress(@d) tính
       sản lượng Produced theo khai báo MachineItemRun hoặc chia tỉ lệ PlanQty,
       tránh đếm trùng; bổ sung cột Estimated, SharedMold (bit) ở cuối.
     - Cấp quyền cho mes_app và mes_grafana.
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.MachineItemRun', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MachineItemRun (
        Id        int          IDENTITY(1,1) NOT NULL CONSTRAINT PK_MachineItemRun PRIMARY KEY,
        MachineId int          NOT NULL CONSTRAINT FK_MachineItemRun_Machine REFERENCES dbo.Machine(MachineId),
        ItemCode  nvarchar(60) NOT NULL,
        StartTime datetime2(0) NOT NULL,
        CreatedBy nvarchar(50) NULL,
        CreatedAt datetime2(0) NOT NULL CONSTRAINT DF_MachineItemRun_CreatedAt DEFAULT (SYSDATETIME())
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MachineItemRun') AND name = N'UX_MachineItemRun')
    CREATE UNIQUE INDEX UX_MachineItemRun ON dbo.MachineItemRun (MachineId, StartTime) INCLUDE (ItemCode);
GO

CREATE OR ALTER FUNCTION dbo.fn_PlanShiftProgress(@d date)
RETURNS TABLE
AS
RETURN
(
    WITH ShiftWin AS (
        SELECT DISTINCT p.ShiftId,
               DATEADD(second, DATEDIFF(second, CAST('00:00' AS time), sh.StartTime), CAST(@d AS datetime2(0))) AS ws,
               DATEADD(second, DATEDIFF(second, CAST('00:00' AS time), sh.EndTime),
                       CAST(CASE WHEN sh.EndTime <= sh.StartTime THEN DATEADD(day, 1, @d) ELSE @d END AS datetime2(0))) AS we
        FROM dbo.PlanShift p
        JOIN dbo.Shift sh ON sh.ShiftId = p.ShiftId
        WHERE p.ShiftDate = @d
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
           shm.SharedMold
    FROM dbo.PlanShift p
    LEFT JOIN dbo.Shift sh ON sh.ShiftId = p.ShiftId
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
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.MachineItemRun TO mes_app;
    GRANT SELECT ON dbo.fn_PlanShiftProgress TO mes_app;
END
IF DATABASE_PRINCIPAL_ID('mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.MachineItemRun TO mes_grafana;
    GRANT SELECT ON dbo.fn_PlanShiftProgress TO mes_grafana;
END
GO

PRINT N'59_MaDangChay: xong';
GO

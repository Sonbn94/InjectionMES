/* =====================================================================
   InjectionMES – 86_PmTheoBoDem.sql   (08/12/2026)
   Cập nhật dbo.vw_MoldShotStatus (từ 65_ThaoShotKhongCong.sql):
   - ShotsSinceMaint tính theo chuỗi bộ đếm khuôn hợp lệ (CounterValue IS NOT NULL,
     Status IN ('OK','Confirmed'), ISNULL(PhotoFile,'') <> '') từ BaseAt:
       + n = 0: giữ nguyên tổng shot máy từ BaseAt (sm.Shots).
       + n >= 1: đoạn đầu (shot máy [BaseAt, R1.ReadAt), = 0 nếu R1 tại BaseAt)
                 + chuỗi bộ đếm R1..Rn (IsReset=1 lấy CounterValue; tăng lấy hiệu;
                   âm không reset thay bằng shot máy [R(i-1).ReadAt, Ri.ReadAt))
                 + đoạn cuối (shot máy sau Rn tới nay, giữ logic td/rm; tái dùng est nếu Rn = lr).
   - Giữ nguyên toàn bộ cột cũ cùng tên, thứ tự; thêm cuối 2 cột PmCounterShots, PmMachineShots.
   - Làm mới các view phụ thuộc (sp_refreshview).
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO

CREATE OR ALTER VIEW dbo.vw_MoldShotStatus AS
WITH cfg AS (
    SELECT ISNULL(TRY_CAST((SELECT CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.moldDefaultMaint') END FROM dbo.WebSetting WHERE Name = N'System') AS int), 50000) AS DefMaint,
           CASE WHEN mc.V > 0 THEN mc.V ELSE CAST(10 AS float) END AS MinCyc,
           ISNULL(TRY_CAST((SELECT CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.rules.MOLD_DUE.thr') END FROM dbo.WebSetting WHERE Name = N'Notify') AS float), 90) AS DuePct,
           ISNULL(TRY_CAST((SELECT CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.rules.MOLD_OVER.thr') END FROM dbo.WebSetting WHERE Name = N'Notify') AS float), 100) AS OverPct
    FROM (SELECT TRY_CAST((SELECT CASE WHEN ISJSON(Value) = 1 THEN JSON_VALUE(Value, '$.moldCounterMinCycleSec') END FROM dbo.WebSetting WHERE Name = N'System') AS float) AS V) mc
), b AS (
    SELECT md.MoldId, md.Code, md.Model, md.Item, md.MoldNo, md.ProductName, md.Cavity, md.Active, md.NoCounter,
           ISNULL(md.MaintIntervalShots, cfg.DefMaint) AS MaintIntervalShots,
           lr.Id AS LastId, lr.CounterValue AS LastValue, lr.ReadAt AS LastReadAt, lr.Kind AS LastKind,
           mt.ReadAt AS MaintAt, mt.CounterValue AS MaintValue,
           cur.MachineId AS MountedMachineId, cur.StartTime AS MountedSince,
           (SELECT MIN(t) FROM (SELECT MIN(c.ReadAt) AS t FROM dbo.MoldCounter c WHERE c.MoldId = md.MoldId
                                UNION ALL SELECT MIN(mc.StartTime) FROM dbo.MoldChange mc WHERE mc.MoldId = md.MoldId) z) AS FirstAt
    FROM dbo.Mold md CROSS JOIN cfg
    OUTER APPLY (SELECT TOP (1) c.Id, c.CounterValue, c.ReadAt, c.Kind FROM dbo.MoldCounter c
                 WHERE c.MoldId = md.MoldId AND c.CounterValue IS NOT NULL ORDER BY c.ReadAt DESC, c.Id DESC) lr
    OUTER APPLY (SELECT TOP (1) c.ReadAt, c.CounterValue FROM dbo.MoldCounter c
                 WHERE c.MoldId = md.MoldId AND c.Kind = 'Maint' ORDER BY c.ReadAt DESC, c.Id DESC) mt
    OUTER APPLY (SELECT TOP (1) i.MachineId, i.StartTime FROM dbo.vw_MoldInterval i
                 WHERE i.MoldId = md.MoldId AND i.EndTime IS NULL AND i.StartTime <= SYSDATETIME() ORDER BY i.StartTime DESC) cur
), vr AS (
    -- Lần đọc hợp lệ (có số, đã xác nhận, có ảnh) từ mốc BaseAt để ghép chuỗi bộ đếm (08/12/2026)
    SELECT x.Id, x.MoldId, x.ReadAt, x.CounterValue, x.IsReset, x.Rn, x.RnDesc, x.PrevReadAt, x.PrevVal,
           CAST(CASE WHEN x.Rn >= 2 AND (
               (x.IsReset = 0 AND (x.CounterValue < x.PrevVal OR x.CounterValue - x.PrevVal > DATEDIFF(second, x.PrevReadAt, x.ReadAt) / cfg.MinCyc))
               OR (x.IsReset = 1 AND x.CounterValue > DATEDIFF(second, x.PrevReadAt, x.ReadAt) / cfg.MinCyc)
           ) THEN 1 ELSE 0 END AS bit) AS IsBad
    FROM (
        SELECT c.Id, c.MoldId, c.ReadAt, c.CounterValue, c.IsReset,
               ROW_NUMBER() OVER (PARTITION BY c.MoldId ORDER BY c.ReadAt ASC, c.Id ASC) AS Rn,
               ROW_NUMBER() OVER (PARTITION BY c.MoldId ORDER BY c.ReadAt DESC, c.Id DESC) AS RnDesc,
               LAG(c.ReadAt) OVER (PARTITION BY c.MoldId ORDER BY c.ReadAt ASC, c.Id ASC) AS PrevReadAt,
               LAG(c.CounterValue) OVER (PARTITION BY c.MoldId ORDER BY c.ReadAt ASC, c.Id ASC) AS PrevVal
        FROM b
        CROSS APPLY (SELECT ISNULL(b.MaintAt, b.FirstAt) AS BaseAt) bt
        JOIN dbo.MoldCounter c
          ON c.MoldId = b.MoldId
         AND c.CounterValue IS NOT NULL
         AND c.Status IN ('OK', 'Confirmed')
         AND ISNULL(c.PhotoFile, N'') <> N''
         AND bt.BaseAt IS NOT NULL
         AND c.ReadAt >= bt.BaseAt
    ) x
    CROSS JOIN cfg
), vr_agg AS (
    SELECT vr.MoldId,
           COUNT(*) AS ValidCount,
           MAX(CASE WHEN vr.Rn = 1 THEN vr.ReadAt END) AS R1ReadAt,
           MAX(CASE WHEN vr.RnDesc = 1 THEN vr.Id END) AS RnId,
           MAX(CASE WHEN vr.RnDesc = 1 THEN vr.ReadAt END) AS RnReadAt,
           SUM(CASE WHEN vr.Rn >= 2 AND vr.IsBad = 0 THEN
               CASE WHEN vr.IsReset = 1 THEN vr.CounterValue
                    ELSE vr.CounterValue - vr.PrevVal END
               ELSE 0 END) AS CounterShots,
           SUM(CASE WHEN vr.IsBad = 1 THEN ISNULL(neg.Shots, 0) ELSE 0 END) AS NegMachineShots,
           SUM(CAST(vr.IsBad AS int)) AS BadSegments
    FROM vr
    OUTER APPLY (
        SELECT SUM(n.Shots) AS Shots
        FROM dbo.vw_MoldInterval i
        CROSS APPLY (
            SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots
            FROM dbo.Shot sh
            WHERE sh.MachineId = i.MachineId
              AND sh.Ts >= CASE WHEN i.StartTime > vr.PrevReadAt THEN i.StartTime ELSE vr.PrevReadAt END
              AND sh.Ts < CASE WHEN ISNULL(i.EndTime, SYSDATETIME()) < vr.ReadAt THEN ISNULL(i.EndTime, SYSDATETIME()) ELSE vr.ReadAt END
        ) n
        WHERE vr.IsBad = 1
          AND i.MoldId = vr.MoldId
          AND i.StartTime < vr.ReadAt
          AND ISNULL(i.EndTime, '99991231') > vr.PrevReadAt
          AND i.StartTime <= SYSDATETIME()
    ) neg
    GROUP BY vr.MoldId
), e AS (
    SELECT b.MoldId, b.Code, b.Model, b.Item, b.MoldNo, b.ProductName, b.Cavity, b.Active, b.NoCounter,
           b.MaintIntervalShots,
           b.LastValue, b.LastReadAt, b.LastKind,
           b.MaintAt, b.MaintValue,
           b.MountedMachineId, b.MountedSince,
           b.FirstAt,
           bt.BaseAt,
           CASE WHEN b.LastValue IS NOT NULL THEN b.LastValue + ISNULL(est.Shots, 0) END AS EstValue,
           pm.PmCounterShots + pm.PmMachineShots AS ShotsSinceMaint,
           CASE WHEN b.MaintAt IS NULL THEN 1 ELSE 0 END AS NoMaintBase,
           (SELECT COUNT(*) FROM dbo.MoldCounter c WHERE c.MoldId = b.MoldId AND c.Status = 'Pending') AS PendingCount,
           (SELECT COUNT(*) FROM dbo.MoldCounter c WHERE c.MoldId = b.MoldId AND c.Status = 'Missing') AS MissingCount,
           pm.PmCounterShots,
           pm.PmMachineShots,
           ISNULL(va.BadSegments, 0) AS PmBadSegments
    FROM b
    CROSS APPLY (SELECT ISNULL(b.MaintAt, b.FirstAt) AS BaseAt) bt
    LEFT JOIN vr_agg va ON va.MoldId = b.MoldId
    OUTER APPLY (SELECT TOP (1) c.ReadAt FROM dbo.MoldCounter c
                 WHERE b.LastReadAt IS NOT NULL AND c.MoldId = b.MoldId AND c.Status <> 'Missing'
                   AND c.CounterValue IS NULL AND c.Reason IN (N'Khuôn tháo shot', N'Shot hỏng')
                   AND c.ReadAt > b.LastReadAt
                 ORDER BY c.ReadAt ASC, c.Id ASC) td
    OUTER APPLY (SELECT MIN(mc.StartTime) AS ReMountAt FROM dbo.MoldChange mc
                 WHERE td.ReadAt IS NOT NULL AND mc.MoldId = b.MoldId
                   AND mc.StartTime > td.ReadAt AND mc.StartTime <= SYSDATETIME()) rm
    OUTER APPLY (SELECT SUM(n.Shots) AS Shots FROM dbo.vw_MoldInterval i
                 CROSS APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh
                              WHERE sh.MachineId = i.MachineId
                                AND sh.Ts >= CASE WHEN i.StartTime > b.LastReadAt THEN i.StartTime ELSE b.LastReadAt END
                                AND sh.Ts < ISNULL(i.EndTime, SYSDATETIME())
                                AND (td.ReadAt IS NULL OR sh.Ts < td.ReadAt OR (rm.ReMountAt IS NOT NULL AND sh.Ts >= rm.ReMountAt))) n
                 WHERE b.LastReadAt IS NOT NULL AND i.MoldId = b.MoldId AND ISNULL(i.EndTime, '99991231') > b.LastReadAt
                   AND i.StartTime <= SYSDATETIME()) est
    OUTER APPLY (SELECT SUM(v.Shots) AS Shots
                 FROM dbo.vw_MoldShotInterval si
                 OUTER APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh
                              WHERE si.StartTime < bt.BaseAt AND sh.MachineId = si.MachineId
                                AND sh.Ts >= bt.BaseAt AND sh.Ts < ISNULL(si.EndTime, SYSDATETIME())) p
                 CROSS APPLY (SELECT CASE WHEN si.StartTime >= bt.BaseAt THEN si.UsedShots ELSE ISNULL(p.Shots, 0) END AS Shots) v
                 WHERE ISNULL(va.ValidCount, 0) = 0
                   AND bt.BaseAt IS NOT NULL AND si.MoldId = b.MoldId AND ISNULL(si.EndTime, '99991231') > bt.BaseAt) sm
    OUTER APPLY (SELECT SUM(n.Shots) AS Shots
                 FROM dbo.vw_MoldInterval i
                 CROSS APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh
                              WHERE sh.MachineId = i.MachineId
                                AND sh.Ts >= CASE WHEN i.StartTime > bt.BaseAt THEN i.StartTime ELSE bt.BaseAt END
                                AND sh.Ts < CASE WHEN ISNULL(i.EndTime, SYSDATETIME()) < va.R1ReadAt THEN ISNULL(i.EndTime, SYSDATETIME()) ELSE va.R1ReadAt END) n
                 WHERE va.ValidCount >= 1 AND va.R1ReadAt > bt.BaseAt
                   AND i.MoldId = b.MoldId AND i.StartTime < va.R1ReadAt
                   AND ISNULL(i.EndTime, '99991231') > bt.BaseAt
                   AND i.StartTime <= SYSDATETIME()) seg1
    OUTER APPLY (SELECT TOP (1) c.ReadAt FROM dbo.MoldCounter c
                 WHERE va.ValidCount >= 1 AND va.RnId <> b.LastId
                   AND c.MoldId = b.MoldId AND c.Status <> 'Missing'
                   AND c.CounterValue IS NULL AND c.Reason IN (N'Khuôn tháo shot', N'Shot hỏng')
                   AND c.ReadAt > va.RnReadAt
                 ORDER BY c.ReadAt ASC, c.Id ASC) td_rn
    OUTER APPLY (SELECT MIN(mc.StartTime) AS ReMountAt FROM dbo.MoldChange mc
                 WHERE td_rn.ReadAt IS NOT NULL AND mc.MoldId = b.MoldId
                   AND mc.StartTime > td_rn.ReadAt AND mc.StartTime <= SYSDATETIME()) rm_rn
    OUTER APPLY (SELECT SUM(n.Shots) AS Shots FROM dbo.vw_MoldInterval i
                 CROSS APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh
                              WHERE sh.MachineId = i.MachineId
                                AND sh.Ts >= CASE WHEN i.StartTime > va.RnReadAt THEN i.StartTime ELSE va.RnReadAt END
                                AND sh.Ts < ISNULL(i.EndTime, SYSDATETIME())
                                AND (td_rn.ReadAt IS NULL OR sh.Ts < td_rn.ReadAt OR (rm_rn.ReMountAt IS NOT NULL AND sh.Ts >= rm_rn.ReMountAt))) n
                 WHERE va.ValidCount >= 1 AND va.RnId <> b.LastId
                   AND i.MoldId = b.MoldId AND ISNULL(i.EndTime, '99991231') > va.RnReadAt
                   AND i.StartTime <= SYSDATETIME()) tail
    CROSS APPLY (
        SELECT CAST(CASE WHEN ISNULL(va.ValidCount, 0) = 0 THEN 0 ELSE ISNULL(va.CounterShots, 0) END AS bigint) AS PmCounterShots,
               CAST(CASE WHEN ISNULL(va.ValidCount, 0) = 0 THEN ISNULL(sm.Shots, 0)
                         ELSE ISNULL(seg1.Shots, 0)
                            + ISNULL(va.NegMachineShots, 0)
                            + CASE WHEN va.RnId = b.LastId THEN ISNULL(est.Shots, 0) ELSE ISNULL(tail.Shots, 0) END
                    END AS bigint) AS PmMachineShots
    ) pm
)
SELECT e.MoldId, e.Code, e.Model, e.Item, e.MoldNo, e.ProductName, e.Cavity, e.Active, e.NoCounter,
       e.MaintIntervalShots,
       e.LastValue, e.LastReadAt, e.LastKind,
       e.MaintAt, e.MaintValue,
       e.MountedMachineId, e.MountedSince,
       e.FirstAt,
       e.BaseAt, e.EstValue, e.ShotsSinceMaint, e.NoMaintBase, e.PendingCount, e.MissingCount,
       CAST(e.ShotsSinceMaint * 1.0 / e.MaintIntervalShots AS decimal(9,4)) AS MaintPct,
       CASE WHEN e.ShotsSinceMaint >= e.MaintIntervalShots * cfg.OverPct / 100.0 THEN 2
            WHEN e.ShotsSinceMaint >= e.MaintIntervalShots * cfg.DuePct / 100.0 THEN 1 ELSE 0 END AS MaintLevel,
       e.PmCounterShots,
       e.PmMachineShots,
       e.PmBadSegments
FROM e CROSS JOIN cfg;
GO

DECLARE @depView nvarchar(260);
DECLARE cur_dep CURSOR LOCAL FAST_FORWARD FOR
    SELECT DISTINCT QUOTENAME(OBJECT_SCHEMA_NAME(d.referencing_id)) + N'.' + QUOTENAME(OBJECT_NAME(d.referencing_id))
    FROM sys.sql_expression_dependencies d
    JOIN sys.views v ON v.object_id = d.referencing_id
    WHERE d.referenced_id = OBJECT_ID(N'dbo.vw_MoldShotStatus')
       OR (d.referenced_entity_name = N'vw_MoldShotStatus' AND ISNULL(d.referenced_schema_name, N'dbo') = N'dbo');
OPEN cur_dep;
FETCH NEXT FROM cur_dep INTO @depView;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC sys.sp_refreshview @depView;
    FETCH NEXT FROM cur_dep INTO @depView;
END
CLOSE cur_dep;
DEALLOCATE cur_dep;
GO

PRINT N'86_PmTheoBoDem: xong';
GO
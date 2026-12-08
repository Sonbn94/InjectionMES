/* =====================================================================
   InjectionMES – 65_ThaoShotKhongCong.sql   (03/12/2026)
   Cập nhật dbo.vw_MoldShotStatus (từ 42_CaiDatHeThong.sql):
   - Chỉ đổi cột EstValue: khi có dòng MoldCounter xác nhận N'Khuôn tháo shot'
     hoặc N'Shot hỏng' (Status <> 'Missing', CounterValue IS NULL) sau b.LastReadAt,
     không cộng shot máy (dbo.Shot) kể từ mốc tháo/hỏng đó cho tới khi khuôn được
     lắp lại (ReMountAt = MIN(StartTime) của MoldChange > td.ReadAt) hoặc chặn hẳn
     sh.Ts < td.ReadAt nếu khuôn chưa lắp lại.
   - Giữ nguyên mọi cột khác (tên, thứ tự, ShotsSinceMaint, MaintPct, MaintLevel,
     MissingCount).
   Script idempotent (chạy lại nhiều lần không lỗi).
   ===================================================================== */
USE MES;
GO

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
                 WHERE bt.BaseAt IS NOT NULL AND si.MoldId = b.MoldId AND ISNULL(si.EndTime, '99991231') > bt.BaseAt) sm
)
SELECT e.*,
       CAST(e.ShotsSinceMaint * 1.0 / e.MaintIntervalShots AS decimal(9,4)) AS MaintPct,
       CASE WHEN e.ShotsSinceMaint >= e.MaintIntervalShots * cfg.OverPct / 100.0 THEN 2
            WHEN e.ShotsSinceMaint >= e.MaintIntervalShots * cfg.DuePct / 100.0 THEN 1 ELSE 0 END AS MaintLevel
FROM e CROSS JOIN cfg;
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT ON dbo.vw_MoldShotStatus TO mes_app;
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.vw_MoldShotStatus TO mes_grafana;
GO
PRINT N'65_ThaoShotKhongCong: xong';
GO

SET NOCOUNT ON;
PRINT N'--- Khuôn đã gộp (gói này) ---';
SELECT OldCode AS KhuonCu, NewCode AS KhuonMoi, Method AS Cach,
       ISNULL(LEN(ChangeIds) - LEN(REPLACE(ChangeIds, N',', N'')) + 1, 0) AS SoLanLap,
       ISNULL(LEN(ConditionIds) - LEN(REPLACE(ConditionIds, N',', N'')) + 1, 0) AS SoDieuKien
FROM dbo.MoldMerge WHERE UndoneAt IS NULL ORDER BY Id;
PRINT N'--- Khuôn cũ còn lại (chưa gộp) ---';
SELECT md.Code, md.Model, md.Item, md.MoldNo, md.Active, md.Cavity, md.StdCycleSec,
       (SELECT COUNT(*) FROM dbo.MoldChange c WHERE c.MoldId = md.MoldId) AS SoLanLap
FROM dbo.Mold md
WHERE ISNULL(md.ProductName, N'') NOT LIKE N'%| Asset %'
  AND md.MoldId NOT IN (SELECT OldMoldId FROM dbo.MoldMerge WHERE UndoneAt IS NULL)
ORDER BY md.Code;
PRINT N'--- Khuôn đang lắp trên từng máy ---';
SELECT MachineCode AS May, MoldCode AS Khuon, Cavity, StdCycleSec, CONVERT(varchar(16), MoldStart, 120) AS LapLuc, ItemShots AS ShotItem
FROM dbo.vw_MachineOverview ORDER BY MachineCode;
PRINT N'--- Khuôn lắp trùng 2 máy cùng lúc ---';
SELECT a.Id AS IdA, ma.Code AS MayA, b.Id AS IdB, mb.Code AS MayB, md.Code AS Khuon,
       CONVERT(varchar(16), a.StartTime, 120) AS TuA, CONVERT(varchar(16), a.EndTime, 120) AS DenA,
       CONVERT(varchar(16), b.StartTime, 120) AS TuB, CONVERT(varchar(16), b.EndTime, 120) AS DenB
FROM dbo.vw_MoldInterval a
JOIN dbo.vw_MoldInterval b ON b.MoldId = a.MoldId AND b.MachineId <> a.MachineId AND a.Id < b.Id
     AND b.StartTime < ISNULL(a.EndTime, '99991231') AND ISNULL(b.EndTime, '99991231') > a.StartTime
JOIN dbo.Machine ma ON ma.MachineId = a.MachineId
JOIN dbo.Machine mb ON mb.MachineId = b.MachineId
JOIN dbo.Mold md ON md.MoldId = a.MoldId;

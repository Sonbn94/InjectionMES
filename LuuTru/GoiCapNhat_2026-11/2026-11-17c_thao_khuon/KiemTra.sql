SET NOCOUNT ON;
SELECT m.Code AS May, CASE WHEN i.Id IS NULL THEN N'(chưa ghi)' WHEN i.MoldId IS NULL THEN N'ĐÃ THÁO' ELSE md.Code END AS KhuonDangLap,
       CONVERT(varchar(16), i.StartTime, 120) AS Tu
FROM dbo.Machine m
OUTER APPLY (SELECT TOP (1) x.* FROM dbo.vw_MoldInterval x WHERE x.MachineId = m.MachineId AND x.StartTime <= SYSDATETIME() ORDER BY x.StartTime DESC, x.Id DESC) i
LEFT JOIN dbo.Mold md ON md.MoldId = i.MoldId
WHERE m.Enabled = 1 ORDER BY m.SortOrder, m.Code;
SELECT COLUMNPROPERTY(OBJECT_ID('dbo.MoldChange'), 'MoldId', 'AllowsNull') AS MoldId_ChoPhepTrong,
       (SELECT COUNT(*) FROM sys.foreign_keys WHERE name = 'FK_MoldChange_Mold') AS CoKhoaNgoai;

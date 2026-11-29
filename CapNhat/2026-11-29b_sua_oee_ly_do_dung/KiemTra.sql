SET NOCOUNT ON;
SELECT CASE WHEN OBJECT_ID(N'dbo.usp_InheritStopReason', N'P') IS NOT NULL THEN N'OK' ELSE N'THIEU' END AS InheritSp,
       CASE WHEN COL_LENGTH(N'dbo.vw_MachineOverview', N'PlannedSec') IS NOT NULL THEN N'OK' ELSE N'THIEU' END AS OverviewWeightCols;

SELECT ShiftDate,
       COUNT(*) AS ShiftRows,
       SUM(CASE WHEN OEE = 0 AND PlannedStopSec > 36000 THEN 1 ELSE 0 END) AS ZeroDespiteKhongKh,
       CAST(CASE WHEN SUM(CAST(PlannedSec AS float)) > 0 THEN
            100.0 * (CASE WHEN SUM(CAST(RunSec AS float))/SUM(CAST(PlannedSec AS float)) > 1 THEN 1.0 ELSE SUM(CAST(RunSec AS float))/SUM(CAST(PlannedSec AS float)) END)
            * ISNULL(CASE WHEN SUM(StdRunSec)/NULLIF(SUM(CASE WHEN StdRunSec IS NOT NULL THEN CAST(RunSec AS float) END),0) > 1 THEN 1.0 ELSE SUM(StdRunSec)/NULLIF(SUM(CASE WHEN StdRunSec IS NOT NULL THEN CAST(RunSec AS float) END),0) END, 1.0)
            * ISNULL(CASE WHEN SUM(CAST(RejectParts AS float)) >= SUM(CAST(TotalParts AS float)) THEN 0.0 ELSE (SUM(CAST(TotalParts AS float))-SUM(CAST(RejectParts AS float)))/NULLIF(SUM(CAST(TotalParts AS float)),0) END, 1.0)
            END AS decimal(5,1)) AS WeightedOeePct
FROM dbo.OeeShift
WHERE ShiftDate >= DATEADD(day, -6, CAST(SYSDATETIME() AS date)) AND ShiftEnd <= SYSDATETIME()
GROUP BY ShiftDate
ORDER BY ShiftDate DESC;

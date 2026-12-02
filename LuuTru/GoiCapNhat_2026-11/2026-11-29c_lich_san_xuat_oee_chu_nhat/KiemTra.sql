SET NOCOUNT ON;
SELECT CASE WHEN OBJECT_ID(N'dbo.WorkCalendar', N'U') IS NOT NULL THEN N'OK' ELSE N'THIEU' END AS WorkCalendarTbl,
       CASE WHEN OBJECT_ID(N'dbo.usp_CalcOee', N'P') IS NOT NULL THEN N'OK' ELSE N'THIEU' END AS CalcOeeSp;

SELECT ShiftDate,
       DATENAME(weekday, ShiftDate) AS Wd,
       ShiftId,
       COUNT(*) AS ShiftRows,
       SUM(CASE WHEN PlannedSec > 0 THEN 1 ELSE 0 END) AS WithPlan,
       ROUND(SUM(CAST(PlannedSec AS float)) / 3600.0, 1) AS SumPlanH,
       ROUND(SUM(CAST(PlannedStopSec AS float)) / 3600.0, 1) AS SumPlannedStopH,
       ROUND(SUM(CAST(RunSec AS float)) / 3600.0, 1) AS SumRunH,
       CAST(CASE WHEN SUM(CAST(PlannedSec AS float)) > 0 THEN
            100.0 * (CASE WHEN SUM(CAST(RunSec AS float))/SUM(CAST(PlannedSec AS float)) > 1 THEN 1.0 ELSE SUM(CAST(RunSec AS float))/SUM(CAST(PlannedSec AS float)) END)
            * ISNULL(CASE WHEN SUM(StdRunSec)/NULLIF(SUM(CASE WHEN StdRunSec IS NOT NULL THEN CAST(RunSec AS float) END),0) > 1 THEN 1.0 ELSE SUM(StdRunSec)/NULLIF(SUM(CASE WHEN StdRunSec IS NOT NULL THEN CAST(RunSec AS float) END),0) END, 1.0)
            * ISNULL(CASE WHEN SUM(CAST(RejectParts AS float)) >= SUM(CAST(TotalParts AS float)) THEN 0.0 ELSE (SUM(CAST(TotalParts AS float))-SUM(CAST(RejectParts AS float)))/NULLIF(SUM(CAST(TotalParts AS float)),0) END, 1.0)
            END AS decimal(5,1)) AS WeightedOeePct
FROM dbo.OeeShift
WHERE ShiftDate >= DATEADD(day, -13, CAST(SYSDATETIME() AS date))
GROUP BY ShiftDate, ShiftId
ORDER BY ShiftDate DESC, ShiftId;

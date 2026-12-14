USE MES;
GO
SET NOCOUNT ON;
GO

/* ============================================================================
   105_MachineManufactureDate.sql
   Them cot Thang/Nam san xuat (ManufactureDate nvarchar(10), vd. '05/2018')
   vao dbo.Machine va cap nhat dbo.vw_EquipKpiMonthly. Idempotent.
   ============================================================================ */

IF COL_LENGTH(N'dbo.Machine', N'ManufactureDate') IS NULL
BEGIN
    ALTER TABLE dbo.Machine ADD ManufactureDate nvarchar(10) NULL;
END
GO

UPDATE dbo.Machine
SET ManufactureDate = CAST(ManufactureYear AS nvarchar(10))
WHERE ManufactureDate IS NULL AND ManufactureYear IS NOT NULL;
GO

CREATE OR ALTER VIEW dbo.vw_EquipKpiMonthly
AS
SELECT
    k.YearMonth,
    k.MachineId,
    m.Code AS MachineCode,
    m.Area,
    m.DriveType,
    m.ClampTon,
    m.ManufactureYear,
    m.ManufactureDate,
    m.EquipStatus,
    k.PlannedSec,
    k.RunSec,
    k.StdRunSec,
    k.TotalParts,
    k.RejectParts,
    k.BreakdownCount,
    k.RepairActionCount,
    k.RepairSec,
    k.WaitPartsSec,
    k.WaitPartsEventCount,
    k.MinorStopCount,
    k.MinorStopSec,
    k.PmSec,
    k.PartsCostVnd,
    k.MesOnlinePct,
    k.IsLocked,
    CASE WHEN k.PlannedSec > 0 THEN CAST(CASE WHEN k.RunSec * 1.0 / k.PlannedSec > 1.0 THEN 100.0 ELSE k.RunSec * 100.0 / k.PlannedSec END AS decimal(6,2)) ELSE NULL END AS AvailabilityPct,
    CASE WHEN k.RunSec > 0 AND k.StdRunSec > 0 THEN CAST(CASE WHEN k.StdRunSec / k.RunSec > 1.0 THEN 100.0 ELSE k.StdRunSec * 100.0 / k.RunSec END AS decimal(6,2)) ELSE NULL END AS PerformancePct,
    CASE WHEN k.TotalParts > 0 THEN CAST((k.TotalParts - CASE WHEN k.RejectParts > k.TotalParts THEN k.TotalParts ELSE k.RejectParts END) * 100.0 / k.TotalParts AS decimal(6,2)) ELSE NULL END AS QualityPct,
    CASE WHEN k.BreakdownCount > 0 THEN CAST((k.RunSec / 3600.0) / k.BreakdownCount AS decimal(10,1)) ELSE NULL END AS MtbfHours,
    CASE WHEN k.RepairActionCount > 0 THEN CAST((k.RunSec / 3600.0) / k.RepairActionCount AS decimal(10,1)) ELSE NULL END AS MtbrHours,
    CASE WHEN (k.BreakdownCount + k.MinorStopCount) > 0 THEN CAST((k.RunSec / 3600.0) / (k.BreakdownCount + k.MinorStopCount) AS decimal(10,1)) ELSE NULL END AS MtbiHours,
    CASE WHEN k.BreakdownCount > 0 THEN CAST((k.RepairSec / 3600.0) / k.BreakdownCount AS decimal(10,1)) ELSE 0.0 END AS MttrHours,
    CASE WHEN k.WaitPartsEventCount > 0 THEN CAST((k.WaitPartsSec / 3600.0) / k.WaitPartsEventCount AS decimal(10,1)) ELSE 0.0 END AS MwtHours
FROM dbo.EquipKpiMonthly k
INNER JOIN dbo.Machine m ON m.MachineId = k.MachineId;
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT ON dbo.vw_EquipKpiMonthly TO mes_app;
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.vw_EquipKpiMonthly TO mes_grafana;
IF DATABASE_PRINCIPAL_ID(N'mes_agent_ro') IS NOT NULL
    GRANT SELECT ON dbo.vw_EquipKpiMonthly TO mes_agent_ro;
GO

-- =====================================================================
-- InjectionMES – 92_LyDoDungTuNoiTre.sql (09/12/2026)
-- Cập nhật view dbo.vw_DowntimePending24h (cùng luật web gói 2026-12-09e):
-- đoạn chưa có lý do nằm SAU một đoạn đã có lý do trong cùng lần dừng không tính
-- NoReason – usp_InheritStopReason sẽ tự nối (trễ ≤ 20 giây), tránh máy hiện rồi mất.
-- Giữ luật 91: đoạn đang mở cuối máy không tính nếu lần dừng đã có lý do.
-- Script idempotent.
-- =====================================================================
USE MES;
GO
SET QUOTED_IDENTIFIER ON;
GO
CREATE OR ALTER VIEW dbo.vw_DowntimePending24h AS
WITH cfg AS (
    SELECT
        ISNULL(TRY_CAST(JSON_VALUE((SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'Downtime'), '$.minMinutes') AS int), 5) AS MinMin,
        ISNULL(TRY_CAST(JSON_VALUE((SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'Downtime'), '$.runSec') AS int), 120) AS RunSec,
        CASE WHEN LOWER(ISNULL(JSON_VALUE((SELECT TOP (1) Value FROM dbo.WebSetting WHERE Name = N'System'), '$.dtIncludeOffline'), N'true')) IN (N'1', N'true', N'yes') THEN 1 ELSE 0 END AS IncOff
),
e AS (
    SELECT e.Id, e.MachineId, e.StartTime, e.Status, e.ReasonCode,
           ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME()) AS EndTime,
           CASE WHEN LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id) IS NULL THEN 1 ELSE 0 END AS IsOpen,
           cfg.MinMin, cfg.RunSec, cfg.IncOff
    FROM dbo.StatusEvent e
    CROSS JOIN cfg
    WHERE e.StartTime >= DATEADD(hour, -36, SYSDATETIME())
),
s AS (
    SELECT *, DATEDIFF(second, StartTime, EndTime) AS Sec FROM e
),
g AS (
    SELECT *, SUM(CASE WHEN Status = 1 AND Sec >= RunSec THEN 1 ELSE 0 END)
              OVER (PARTITION BY MachineId ORDER BY StartTime, Id ROWS UNBOUNDED PRECEDING) AS Grp
    FROM s
),
k AS (
    SELECT *,
           MAX(CASE WHEN ReasonCode IS NOT NULL THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId, Grp) AS GrpHasReason,
           MAX(CASE WHEN ReasonCode IS NOT NULL THEN 1 ELSE 0 END) OVER (PARTITION BY MachineId, Grp ORDER BY StartTime, Id ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PrevHasReason
    FROM g
    WHERE Status IN (2, 3) OR (IncOff = 1 AND Status = 0)
),
a AS (
    SELECT MachineId, Grp,
           MIN(StartTime) AS StartTime,
           MAX(EndTime)   AS EndTime,
           SUM(Sec)       AS StopSec,
           SUM(CASE WHEN ReasonCode IS NULL AND NOT (IsOpen = 1 AND GrpHasReason = 1) AND ISNULL(PrevHasReason, 0) = 0 THEN 1 ELSE 0 END) AS NoReason,
           MAX(MinMin)    AS MinMin
    FROM k
    GROUP BY MachineId, Grp
)
SELECT a.MachineId, a.StartTime, a.EndTime, a.StopSec, a.NoReason
FROM a
WHERE a.EndTime >= DATEADD(hour, -24, SYSDATETIME())
  AND a.StopSec >= (CASE WHEN a.MinMin < 1 THEN 1 ELSE a.MinMin END) * 60
  AND a.NoReason > 0;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT SELECT ON dbo.vw_DowntimePending24h TO mes_app;
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
    GRANT SELECT ON dbo.vw_DowntimePending24h TO mes_grafana;
GO
PRINT N'92_LyDoDungTuNoiTre: xong';
GO

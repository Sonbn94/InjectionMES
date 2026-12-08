/* 71_ViewLyDoDungChuaNhap.sql – (04/12/2026) View dùng chung cho Grafana 01-tong-quan-xuong (B2.3):
   Đếm các lần dừng đã gộp trong 24 giờ qua chưa nhập lý do, dùng đúng luật cấu hình hiện tại của MesWeb:
   - minMinutes / runSec từ dbo.WebSetting (Name = N'Downtime', mặc định 5 phút / 120 giây)
   - dtIncludeOffline từ dbo.SysSetting (mặc định true)
   Chạy lại nhiều lần không sao. Cấp SELECT cho mes_app và mes_grafana. */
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
    SELECT * FROM g
    WHERE Status IN (2, 3) OR (IncOff = 1 AND Status = 0)
),
a AS (
    SELECT MachineId, Grp,
           MIN(StartTime) AS StartTime,
           MAX(EndTime)   AS EndTime,
           SUM(Sec)       AS StopSec,
           SUM(CASE WHEN ReasonCode IS NULL THEN 1 ELSE 0 END) AS NoReason,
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
PRINT N'71_ViewLyDoDungChuaNhap: xong';
GO

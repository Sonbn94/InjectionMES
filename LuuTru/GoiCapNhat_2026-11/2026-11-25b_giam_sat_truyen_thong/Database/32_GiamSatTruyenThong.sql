/* 32_GiamSatTruyenThong.sql – (24/11/2026) Giám sát truyền thông máy đúc và máy chủ (specs\005-giam-sat-truyen-thong).
   - dbo.CommStat: mỗi (máy, phút) 1 dòng: số lần đọc / lỗi, độ trễ đọc FOCAS (ms: TB, lớn nhất), lần kết nối / lỗi / độ trễ kết nối
     (do dịch vụ InjectionCollector ghi), ping mạng tới máy (ms, % mất gói – do MesWeb ghi).
   - dbo.SysStat: mỗi phút 1 dòng cho máy chủ: CPU, RAM, ổ C / E còn trống, thời gian SQL trả lời, thời gian web trả lời, tuổi dữ liệu collector.
   - View cho Grafana: vw_CommStatFlat, vw_SysStatFlat, vw_CommOutage (mỗi lần mất kết nối: bắt đầu, kết thúc, số phút).
   Giữ 45 ngày (MesWeb tự dọn). Chạy lại nhiều lần không sao. */
USE MES;
GO
IF OBJECT_ID(N'dbo.CommStat') IS NULL
BEGIN
    CREATE TABLE dbo.CommStat (
        MachineId     int          NOT NULL CONSTRAINT FK_CommStat_Machine REFERENCES dbo.Machine(MachineId),
        At            datetime2(0) NOT NULL,                 -- đầu phút
        Polls         int          NULL,                     -- số lần đọc (collector)
        Fails         int          NULL,                     -- số lần đọc lỗi
        ReadAvgMs     int          NULL,                     -- thời gian đọc trung bình (ms)
        ReadMaxMs     int          NULL,
        ConnTries     int          NULL,                     -- số lần thử kết nối
        ConnFails     int          NULL,
        ConnAvgMs     int          NULL,
        PingMs        int          NULL,                     -- ping mạng trung bình (ms) – MesWeb ghi
        PingLossPct   tinyint      NULL,                     -- % gói ping mất trong phút
        CONSTRAINT PK_CommStat PRIMARY KEY (MachineId, At)
    );
    CREATE INDEX IX_CommStat_At ON dbo.CommStat (At);
END
GO
IF OBJECT_ID(N'dbo.SysStat') IS NULL
BEGIN
    CREATE TABLE dbo.SysStat (
        At              datetime2(0) NOT NULL CONSTRAINT PK_SysStat PRIMARY KEY,
        CpuPct          tinyint      NULL,
        MemPct          tinyint      NULL,
        MemFreeMB       int          NULL,
        DiskCFreeGB     decimal(9,1) NULL,
        DiskEFreeGB     decimal(9,1) NULL,
        SqlPingMs       int          NULL,
        WebAvgMs        int          NULL,
        WebReqs         int          NULL,
        CollectorAgeSec int          NULL                    -- giây từ lần cập nhật MachineLive mới nhất
    );
END
GO
CREATE OR ALTER VIEW dbo.vw_CommStatFlat AS
SELECT c.At, c.MachineId, m.Code AS Machine, c.Polls, c.Fails,
       CASE WHEN c.Polls > 0 THEN CAST(100.0 * c.Fails / c.Polls AS decimal(5,1)) END AS FailPct,
       c.ReadAvgMs, c.ReadMaxMs, c.ConnTries, c.ConnFails, c.ConnAvgMs, c.PingMs, c.PingLossPct
FROM dbo.CommStat c JOIN dbo.Machine m ON m.MachineId = c.MachineId;
GO
CREATE OR ALTER VIEW dbo.vw_SysStatFlat AS
SELECT At, CpuPct, MemPct, MemFreeMB, DiskCFreeGB, DiskEFreeGB, SqlPingMs, WebAvgMs, WebReqs, CollectorAgeSec FROM dbo.SysStat;
GO
CREATE OR ALTER VIEW dbo.vw_CommOutage AS
SELECT e.Id, e.MachineId, m.Code AS Machine, e.StartTime,
       LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id) AS EndTime,
       DATEDIFF(second, e.StartTime, ISNULL(LEAD(e.StartTime) OVER (PARTITION BY e.MachineId ORDER BY e.StartTime, e.Id), SYSDATETIME())) / 60.0 AS Minutes,
       e.Status
FROM dbo.StatusEvent e JOIN dbo.Machine m ON m.MachineId = e.MachineId;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CommStat TO mes_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.SysStat TO mes_app;
    GRANT SELECT ON dbo.vw_CommStatFlat TO mes_app;
    GRANT SELECT ON dbo.vw_SysStatFlat TO mes_app;
    GRANT SELECT ON dbo.vw_CommOutage TO mes_app;
END
GO
IF DATABASE_PRINCIPAL_ID(N'mes_grafana') IS NOT NULL
BEGIN
    GRANT SELECT ON dbo.vw_CommStatFlat TO mes_grafana;
    GRANT SELECT ON dbo.vw_SysStatFlat TO mes_grafana;
    GRANT SELECT ON dbo.vw_CommOutage TO mes_grafana;
END
GO
PRINT N'32_GiamSatTruyenThong: xong';
GO

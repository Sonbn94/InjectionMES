/* 20_ShotKhuon.sql – (18/11/2026) Shot khuôn: số đếm bộ đếm khuôn khi lắp / tháo (kèm ảnh), lịch sử, cảnh báo bảo dưỡng.
   - dbo.MoldCounter: mỗi lần đọc bộ đếm khuôn = 1 dòng (Mount / Unmount / Check / Maint). Ảnh lưu file (MesWeb PhotoDir), ở đây chỉ giữ tên file.
   - dbo.Mold: NoCounter (khuôn không có bộ đếm), MaintIntervalShots (chu kỳ bảo dưỡng, NULL = 50 000).
   - vw_MoldShotInterval: mỗi lần lắp khuôn: shot máy đếm, số đếm khuôn lúc lắp / tháo, shot dùng tính bảo dưỡng (= lớn hơn của 2 cách đếm).
   - vw_MoldShotStatus: mỗi khuôn: số đếm gần nhất, số ước tính hiện tại, shot từ lần bảo dưỡng, mức cảnh báo.
   Chạy lại nhiều lần không sao. */
USE MES;
GO
IF COL_LENGTH(N'dbo.Mold', N'NoCounter') IS NULL
    ALTER TABLE dbo.Mold ADD NoCounter bit NOT NULL CONSTRAINT DF_Mold_NoCounter DEFAULT (0);
IF COL_LENGTH(N'dbo.Mold', N'MaintIntervalShots') IS NULL
    ALTER TABLE dbo.Mold ADD MaintIntervalShots int NULL;
GO
IF OBJECT_ID(N'dbo.CK_Mold_MaintInterval') IS NULL
    ALTER TABLE dbo.Mold WITH CHECK ADD CONSTRAINT CK_Mold_MaintInterval CHECK (MaintIntervalShots IS NULL OR MaintIntervalShots > 0);
GO
IF OBJECT_ID(N'dbo.MoldCounter') IS NULL
BEGIN
    CREATE TABLE dbo.MoldCounter (
        Id            int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MoldCounter PRIMARY KEY,
        MoldId        int           NOT NULL CONSTRAINT FK_MoldCounter_Mold REFERENCES dbo.Mold(MoldId),
        Kind          varchar(10)   NOT NULL CONSTRAINT CK_MoldCounter_Kind CHECK (Kind IN ('Mount', 'Unmount', 'Check', 'Maint')),
        MoldChangeId  int           NULL,          -- dòng MoldChange (lần lắp / tháo) đã tạo ra số đọc này
        IntervalId    int           NULL,          -- lần lắp (MoldChange.Id) mà số đọc thuộc về: Mount = chính lần lắp, Unmount = lần lắp vừa kết thúc
        MachineId     int           NULL,
        ReadAt        datetime2(0)  NOT NULL,
        CounterValue  bigint        NULL,          -- NULL = không ghi được số (khuôn không có bộ đếm / bỏ qua)
        IsReset       bit           NOT NULL CONSTRAINT DF_MoldCounter_IsReset DEFAULT (0),   -- bộ đếm đã thay / về 0
        MachineShots  bigint        NULL,          -- Unmount: shot máy đếm trong lần lắp
        ExpectedValue bigint        NULL,          -- số dự kiến (để so)
        Deviation     bigint        NULL,          -- số đọc − số dự kiến
        Status        varchar(10)   NOT NULL CONSTRAINT DF_MoldCounter_Status DEFAULT ('OK')
                      CONSTRAINT CK_MoldCounter_Status CHECK (Status IN ('OK', 'Pending', 'Confirmed', 'Missing')),
        Reason        nvarchar(100) NULL,          -- lý do lệch
        PhotoFile     nvarchar(260) NULL,          -- tên file ảnh (tương đối trong PhotoDir)
        Note          nvarchar(300) NULL,
        CreatedBy     nvarchar(50)  NULL,
        CreatedAt     datetime2(0)  NOT NULL CONSTRAINT DF_MoldCounter_CreatedAt DEFAULT (SYSDATETIME()),
        ConfirmedBy   nvarchar(50)  NULL,
        ConfirmedAt   datetime2(0)  NULL,
        ConfirmNote   nvarchar(300) NULL
    );
    PRINT N'20_ShotKhuon: đã tạo bảng dbo.MoldCounter';
END
ELSE PRINT N'20_ShotKhuon: bảng dbo.MoldCounter đã có';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldCounter_Mold' AND object_id = OBJECT_ID(N'dbo.MoldCounter'))
    CREATE INDEX IX_MoldCounter_Mold ON dbo.MoldCounter (MoldId, ReadAt) INCLUDE (Kind, CounterValue, Status);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldCounter_Interval' AND object_id = OBJECT_ID(N'dbo.MoldCounter'))
    CREATE INDEX IX_MoldCounter_Interval ON dbo.MoldCounter (IntervalId, Kind) INCLUDE (CounterValue, IsReset);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldCounter_Change' AND object_id = OBJECT_ID(N'dbo.MoldCounter'))
    CREATE INDEX IX_MoldCounter_Change ON dbo.MoldCounter (MoldChangeId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldCounter_Status' AND object_id = OBJECT_ID(N'dbo.MoldCounter'))
    CREATE INDEX IX_MoldCounter_Status ON dbo.MoldCounter (Status, MoldId);
GO

/* Mỗi lần lắp khuôn: shot máy đếm + số đếm khuôn lúc lắp / tháo.
   UsedShots (dùng tính bảo dưỡng) = lớn hơn của shot máy và chênh số đếm khuôn:
   không tính thiếu khi tháo bộ đếm (giai đoạn đầu MP) hoặc khi máy chưa kết nối thu thập. */
CREATE OR ALTER VIEW dbo.vw_MoldShotInterval AS
SELECT x.*, CASE WHEN x.CounterShots > x.MachineShots THEN x.CounterShots ELSE x.MachineShots END AS UsedShots
FROM (
    SELECT i.Id AS IntervalId, i.MachineId, i.MoldId, i.StartTime, i.EndTime,
           ISNULL(s.Shots, 0) AS MachineShots,
           rm.CounterValue AS MountValue, ru.CounterValue AS UnmountValue,
           CASE WHEN rm.CounterValue IS NOT NULL AND ru.CounterValue IS NOT NULL AND ru.IsReset = 0 AND ru.CounterValue >= rm.CounterValue
                THEN ru.CounterValue - rm.CounterValue END AS CounterShots
    FROM dbo.vw_MoldInterval i
    OUTER APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh
                 WHERE sh.MachineId = i.MachineId AND sh.Ts >= i.StartTime AND sh.Ts < ISNULL(i.EndTime, SYSDATETIME())) s
    OUTER APPLY (SELECT TOP (1) c.CounterValue FROM dbo.MoldCounter c
                 WHERE c.IntervalId = i.Id AND c.MoldId = i.MoldId AND c.Kind = 'Mount' AND c.CounterValue IS NOT NULL ORDER BY c.Id DESC) rm
    OUTER APPLY (SELECT TOP (1) c.CounterValue, c.IsReset FROM dbo.MoldCounter c
                 WHERE c.IntervalId = i.Id AND c.MoldId = i.MoldId AND c.Kind = 'Unmount' AND c.CounterValue IS NOT NULL ORDER BY c.Id DESC) ru
    WHERE i.MoldId IS NOT NULL AND i.StartTime <= SYSDATETIME()
) x;
GO

/* Trạng thái shot của từng khuôn.
   EstValue      = số đếm khuôn ước tính bây giờ = số đọc gần nhất + shot máy đếm trên khuôn này sau lần đọc đó.
   ShotsSinceMaint: tính từ lần bảo dưỡng gần nhất; chưa có mốc bảo dưỡng => từ lần đầu khuôn có dữ liệu (NoMaintBase = 1).
   MaintLevel    : 0 bình thường · 1 sắp đến hạn (≥ 90 %) · 2 quá hạn (≥ 100 %). */
CREATE OR ALTER VIEW dbo.vw_MoldShotStatus AS
WITH b AS (
    SELECT md.MoldId, md.Code, md.Model, md.Item, md.MoldNo, md.ProductName, md.Cavity, md.Active, md.NoCounter,
           ISNULL(md.MaintIntervalShots, 50000) AS MaintIntervalShots,
           lr.CounterValue AS LastValue, lr.ReadAt AS LastReadAt, lr.Kind AS LastKind,
           mt.ReadAt AS MaintAt, mt.CounterValue AS MaintValue,
           cur.MachineId AS MountedMachineId, cur.StartTime AS MountedSince,
           (SELECT MIN(t) FROM (SELECT MIN(c.ReadAt) AS t FROM dbo.MoldCounter c WHERE c.MoldId = md.MoldId
                                UNION ALL SELECT MIN(mc.StartTime) FROM dbo.MoldChange mc WHERE mc.MoldId = md.MoldId) z) AS FirstAt
    FROM dbo.Mold md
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
    OUTER APPLY (SELECT SUM(n.Shots) AS Shots FROM dbo.vw_MoldInterval i
                 CROSS APPLY (SELECT SUM(CAST(sh.ShotDelta AS bigint)) AS Shots FROM dbo.Shot sh
                              WHERE sh.MachineId = i.MachineId
                                AND sh.Ts >= CASE WHEN i.StartTime > b.LastReadAt THEN i.StartTime ELSE b.LastReadAt END
                                AND sh.Ts < ISNULL(i.EndTime, SYSDATETIME())) n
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
       CASE WHEN e.ShotsSinceMaint >= e.MaintIntervalShots THEN 2
            WHEN e.ShotsSinceMaint >= e.MaintIntervalShots * 0.9 THEN 1 ELSE 0 END AS MaintLevel
FROM e;
GO

IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
BEGIN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.MoldCounter TO mes_app;
    GRANT SELECT ON dbo.vw_MoldShotInterval TO mes_app;
    GRANT SELECT ON dbo.vw_MoldShotStatus TO mes_app;
END
GO
DECLARE @n int = (SELECT COUNT(*) FROM dbo.MoldCounter);
PRINT N'20_ShotKhuon: xong (MoldCounter có ' + CAST(@n AS nvarchar(10)) + N' dòng)';
GO

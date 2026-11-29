/* 09_MoldMount.sql – Tháo khuôn + kiểm tra lắp khuôn (17/11/2026).
   - MoldChange.MoldId cho phép NULL = THÁO KHUÔN (máy không lắp khuôn từ thời điểm đó).
   - vw_MoldInterval: mỗi lần lắp/tháo kèm thời điểm kết thúc (= lần thay khuôn kế tiếp trên cùng máy).
   - vw_MachineOverview: tháo khuôn cũng làm Shot item đếm lại.
   - In ra các trường hợp 1 khuôn đang/đã lắp trên 2 máy cùng lúc trong dữ liệu cũ (để sửa tay).
   Chạy lại được nhiều lần. */
USE MES;
GO
SET NOCOUNT ON;
GO
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.MoldChange') AND name = N'MoldId' AND is_nullable = 0)
BEGIN
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldChange_Machine_Start' AND object_id = OBJECT_ID(N'dbo.MoldChange'))
        DROP INDEX IX_MoldChange_Machine_Start ON dbo.MoldChange;
    IF OBJECT_ID(N'dbo.FK_MoldChange_Mold') IS NOT NULL ALTER TABLE dbo.MoldChange DROP CONSTRAINT FK_MoldChange_Mold;
    ALTER TABLE dbo.MoldChange ALTER COLUMN MoldId int NULL;
END
GO
IF OBJECT_ID(N'dbo.FK_MoldChange_Mold') IS NULL
    ALTER TABLE dbo.MoldChange WITH CHECK ADD CONSTRAINT FK_MoldChange_Mold FOREIGN KEY (MoldId) REFERENCES dbo.Mold(MoldId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldChange_Machine_Start')
    CREATE INDEX IX_MoldChange_Machine_Start ON dbo.MoldChange (MachineId, StartTime DESC) INCLUDE (MoldId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MoldChange_Mold')
    CREATE INDEX IX_MoldChange_Mold ON dbo.MoldChange (MoldId, StartTime) INCLUDE (MachineId);
GO

/* Khoảng thời gian của từng lần lắp / tháo khuôn */
CREATE OR ALTER VIEW dbo.vw_MoldInterval AS
SELECT mc.Id, mc.MachineId, mc.MoldId, mc.StartTime,
       LEAD(mc.StartTime) OVER (PARTITION BY mc.MachineId ORDER BY mc.StartTime, mc.Id) AS EndTime,
       mc.Note, mc.CreatedBy, mc.CreatedAt
FROM dbo.MoldChange mc;
GO

CREATE OR ALTER VIEW dbo.vw_MachineOverview AS
SELECT m.MachineId, m.Code AS MachineCode, m.Name, m.Brand, m.Model, m.Area, m.SortOrder,
       ISNULL(l.Status, 0) AS Status,
       ISNULL(sn.Name, N'Chưa có dữ liệu') AS StatusName,
       l.StatusSince,
       DATEDIFF(minute, l.StatusSince, SYSDATETIME()) AS StatusMinutes,
       l.ShotCount, l.LastShotTime, l.LastCycleSec, l.AlarmText, l.LastError, l.LastUpdate,
       md.Code AS MoldCode, md.ProductName, md.StdCycleSec, md.Cavity,
       o.ShiftDate, o.ShiftId, o.Shots AS ShiftShots, o.TotalParts AS ShiftParts,
       o.Availability, o.Performance, o.Quality, o.OEE,
       md.Model AS MoldModel, md.Item AS MoldItem, md.MoldNo, cm.StartTime AS MoldStart,
       its.ItemStart,
       CASE WHEN its.ItemStart IS NULL THEN NULL ELSE ISNULL(ish.Shots, 0) END AS ItemShots,
       o.PlannedSec, o.PlannedStopSec, o.RunSec, o.StdRunSec, o.RejectParts
FROM dbo.Machine m
LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId
LEFT JOIN dbo.StatusName sn ON sn.Status = l.Status
OUTER APPLY (SELECT TOP (1) mc.MoldId, mc.StartTime FROM dbo.MoldChange mc
             WHERE mc.MachineId = m.MachineId AND mc.StartTime <= SYSDATETIME()
             ORDER BY mc.StartTime DESC, mc.Id DESC) cm
LEFT JOIN dbo.Mold md ON md.MoldId = cm.MoldId
/* lần gần nhất máy chạy khuôn thuộc ITEM KHÁC hoặc bị THÁO khuôn */
OUTER APPLY (SELECT MAX(mc.StartTime) AS DiffStart FROM dbo.MoldChange mc LEFT JOIN dbo.Mold x ON x.MoldId = mc.MoldId
             WHERE md.MoldId IS NOT NULL AND mc.MachineId = m.MachineId AND mc.StartTime <= SYSDATETIME()
               AND (mc.MoldId IS NULL OR x.ItemKey <> md.ItemKey)) pd
/* lần thay khuôn đầu tiên sau đó = bắt đầu chạy item hiện tại */
OUTER APPLY (SELECT MIN(mc.StartTime) AS ItemStart FROM dbo.MoldChange mc
             WHERE md.MoldId IS NOT NULL AND mc.MachineId = m.MachineId AND mc.StartTime <= SYSDATETIME()
               AND mc.StartTime > ISNULL(pd.DiffStart, '19000101')) its
OUTER APPLY (SELECT SUM(CAST(s.ShotDelta AS bigint)) AS Shots FROM dbo.Shot s
             WHERE s.MachineId = m.MachineId AND s.Ts >= its.ItemStart) ish
OUTER APPLY (SELECT TOP (1) x.* FROM dbo.OeeShift x
             WHERE x.MachineId = m.MachineId AND x.ShiftStart <= SYSDATETIME()
             ORDER BY x.ShiftStart DESC) o
WHERE m.Enabled = 1;
GO
PRINT N'09_MoldMount: xong';
GO
/* Kiểm tra dữ liệu cũ: 1 khuôn lắp trên 2 máy trong cùng khoảng thời gian */
SELECT a.Id AS IdA, ma.Code AS MayA, b.Id AS IdB, mb.Code AS MayB, md.Code AS Khuon,
       CONVERT(varchar(16), a.StartTime, 120) AS TuA, CONVERT(varchar(16), a.EndTime, 120) AS DenA,
       CONVERT(varchar(16), b.StartTime, 120) AS TuB, CONVERT(varchar(16), b.EndTime, 120) AS DenB
FROM dbo.vw_MoldInterval a
JOIN dbo.vw_MoldInterval b ON b.MoldId = a.MoldId AND b.MachineId <> a.MachineId AND a.Id < b.Id
     AND b.StartTime < ISNULL(a.EndTime, '99991231') AND ISNULL(b.EndTime, '99991231') > a.StartTime
JOIN dbo.Machine ma ON ma.MachineId = a.MachineId
JOIN dbo.Machine mb ON mb.MachineId = b.MachineId
JOIN dbo.Mold md ON md.MoldId = a.MoldId;
IF @@ROWCOUNT = 0 PRINT N'   Không có khuôn nào bị lắp trùng trên 2 máy.'
ELSE PRINT N'   [CẦN SỬA] Các dòng trên: 1 khuôn lắp trên 2 máy cùng lúc – vào trang Thay khuôn ghi Tháo khuôn hoặc xóa dòng sai.';
GO

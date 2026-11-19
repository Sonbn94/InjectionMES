/* 08_MoldItem.sql – Quản lý khuôn theo Model / Item / Số # khuôn + đếm shot từ khi đổi sang item khác (17/11/2026).
   - Khuôn cùng Model + Item = cùng mặt hàng; số # phân biệt các khuôn của cùng 1 item.
   - ItemShots (vw_MachineOverview): tổng shot từ lần thay khuôn sang ITEM KHÁC gần nhất.
     Thay sang khuôn khác số # của cùng Model + Item: KHÔNG đặt lại bộ đếm.
   Chạy lại được nhiều lần. */
USE MES;
GO
SET NOCOUNT ON;
GO
IF COL_LENGTH(N'dbo.Mold', N'Model') IS NULL  ALTER TABLE dbo.Mold ADD Model  nvarchar(50) NULL;
IF COL_LENGTH(N'dbo.Mold', N'Item') IS NULL   ALTER TABLE dbo.Mold ADD Item   nvarchar(50) NULL;
IF COL_LENGTH(N'dbo.Mold', N'MoldNo') IS NULL ALTER TABLE dbo.Mold ADD MoldNo nvarchar(10) NULL;
GO
/* Mã khuôn dài hơn để chứa mã tự tạo Model-Item#Số */
IF COL_LENGTH(N'dbo.Mold', N'Code') < 200
BEGIN
    ALTER TABLE dbo.Mold DROP CONSTRAINT UQ_Mold_Code;
    ALTER TABLE dbo.Mold ALTER COLUMN Code nvarchar(100) NOT NULL;
    ALTER TABLE dbo.Mold ADD CONSTRAINT UQ_Mold_Code UNIQUE (Code);
END
GO
/* Khóa mặt hàng: Model|Item; khuôn chưa khai báo Model/Item thì mỗi khuôn là 1 mặt hàng riêng.
   Cột tính toán KHÔNG persisted, không index (tránh yêu cầu SET QUOTED_IDENTIFIER khi ghi). */
IF COL_LENGTH(N'dbo.Mold', N'ItemKey') IS NULL
    ALTER TABLE dbo.Mold ADD ItemKey AS (CASE WHEN Model IS NULL AND Item IS NULL THEN N'#' + Code
                                             ELSE UPPER(LTRIM(RTRIM(ISNULL(Model, N'')))) + N'|' + UPPER(LTRIM(RTRIM(ISNULL(Item, N'')))) END);
GO
/* Tính tổng shot theo máy + khoảng thời gian nhanh hơn */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Shot_Machine_Ts')
    CREATE INDEX IX_Shot_Machine_Ts ON dbo.Shot (MachineId, Ts) INCLUDE (ShotDelta);
GO

/* Tổng quan xưởng: giữ nguyên các cột cũ (Grafana dùng), thêm cột khuôn/item */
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
       CASE WHEN its.ItemStart IS NULL THEN NULL ELSE ISNULL(ish.Shots, 0) END AS ItemShots
FROM dbo.Machine m
LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId
LEFT JOIN dbo.StatusName sn ON sn.Status = l.Status
OUTER APPLY (SELECT TOP (1) mc.MoldId, mc.StartTime FROM dbo.MoldChange mc
             WHERE mc.MachineId = m.MachineId AND mc.StartTime <= SYSDATETIME()
             ORDER BY mc.StartTime DESC, mc.Id DESC) cm
LEFT JOIN dbo.Mold md ON md.MoldId = cm.MoldId
/* lần gần nhất máy chạy khuôn thuộc ITEM KHÁC */
OUTER APPLY (SELECT MAX(mc.StartTime) AS DiffStart FROM dbo.MoldChange mc JOIN dbo.Mold x ON x.MoldId = mc.MoldId
             WHERE mc.MachineId = m.MachineId AND mc.StartTime <= SYSDATETIME() AND x.ItemKey <> md.ItemKey) pd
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
PRINT N'08_MoldItem: xong';
GO

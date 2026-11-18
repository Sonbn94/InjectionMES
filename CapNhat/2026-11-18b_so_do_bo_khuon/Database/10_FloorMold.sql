/* 10_FloorMold.sql – ĐÃ BỎ (18/11/2026 theo yêu cầu anh Sơn): sơ đồ xưởng KHÔNG hiện khuôn / shot item nữa.
   File này giữ tên cũ để ghi đè bản trước; chạy nó sẽ: xóa view vw_FloorCell, trả vw_FloorStatus về đúng như 07_FloorMap.sql.
   Chạy lại được nhiều lần. */
USE MES;
GO
SET NOCOUNT ON;
GO
DROP VIEW IF EXISTS dbo.vw_FloorCell;
GO
CREATE OR ALTER VIEW dbo.vw_FloorStatus AS
SELECT x.MachineId, x.MachineCode, x.Pos, x.Kind, x.Mins, x.AlarmText, x.StatusSince,
       CASE x.Kind WHEN 1 THEN N'CHẠY'
                   WHEN 2 THEN N'DỪNG ' + x.Dur
                   WHEN 3 THEN N'ALARM ' + x.Dur
                   WHEN 0 THEN N'MẤT KẾT NỐI'
                   ELSE N'TẮT' END AS Txt
FROM (
    SELECT m.MachineId, m.Code AS MachineCode,
           UPPER(REPLACE(REPLACE(m.Code, N'-', N''), N' ', N'')) AS Pos,
           k.Kind, d.Mins, l.AlarmText, l.StatusSince,
           CASE WHEN d.Mins < 60 THEN CAST(d.Mins AS nvarchar(10)) + N''''
                ELSE CAST(d.Mins / 60 AS nvarchar(10)) + N'h' + RIGHT(N'0' + CAST(d.Mins % 60 AS nvarchar(2)), 2) END AS Dur
    FROM dbo.Machine m
    LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId
    CROSS APPLY (SELECT CASE WHEN m.Enabled = 0 THEN 9
                             WHEN l.MachineId IS NULL OR l.LastUpdate < DATEADD(second, -90, SYSDATETIME()) THEN 0
                             ELSE l.Status END AS Kind) k
    CROSS APPLY (SELECT ISNULL(DATEDIFF(minute, l.StatusSince, SYSDATETIME()), 0) AS Mins) d
) x;
GO
PRINT N'10_FloorMold (bỏ khuôn/shot): vw_FloorCell đã xóa, vw_FloorStatus như 07';
GO

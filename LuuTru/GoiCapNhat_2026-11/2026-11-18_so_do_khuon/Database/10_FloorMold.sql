/* 10_FloorMold.sql – Sơ đồ xưởng (Grafana "0. Sơ đồ xưởng") hiện thêm KHUÔN ĐANG CHẠY + SHOT ITEM (18/11/2026).
   - vw_FloorStatus: giữ nguyên các cột cũ, thêm MoldCode, MoldModel, MoldItem, MoldNo, MoldStart, MoldText, ItemShots, ShiftShots
     (lấy từ vw_MachineOverview – chỉ máy đang bật thu thập mới có khuôn/shot).
   - vw_FloorCell: mỗi máy 3 dòng để ô sơ đồ hiện dạng bảng:  1 = "A04 CHẠY" | 2 = khuôn | 3 = "966 shot".
     Cell = <mã màu>|<chữ>; mã màu 1 Chạy, 2 Dừng, 3 Alarm, 0 Mất kết nối, 9 Tắt (Grafana tô màu theo mã rồi chỉ hiện phần chữ).
   Chạy lại được nhiều lần. */
USE MES;
GO
SET NOCOUNT ON;
GO
CREATE OR ALTER VIEW dbo.vw_FloorStatus AS
SELECT x.MachineId, x.MachineCode, x.Pos, x.Kind, x.Mins, x.AlarmText, x.StatusSince,
       CASE x.Kind WHEN 1 THEN N'CHẠY'
                   WHEN 2 THEN N'DỪNG ' + x.Dur
                   WHEN 3 THEN N'ALARM ' + x.Dur
                   WHEN 0 THEN N'MẤT KẾT NỐI'
                   ELSE N'TẮT' END AS Txt,
       x.MoldCode, x.MoldModel, x.MoldItem, x.MoldNo, x.MoldStart,
       CASE WHEN x.MoldCode IS NULL THEN NULL
            WHEN x.MoldItem IS NOT NULL AND LTRIM(RTRIM(x.MoldItem)) <> N'' THEN x.MoldItem + ISNULL(N' #' + NULLIF(x.MoldNo, N''), N'')
            ELSE x.MoldCode END AS MoldText,
       x.ItemShots, x.ShiftShots
FROM (
    SELECT m.MachineId, m.Code AS MachineCode,
           UPPER(REPLACE(REPLACE(m.Code, N'-', N''), N' ', N'')) AS Pos,
           k.Kind, d.Mins, l.AlarmText, l.StatusSince,
           CASE WHEN d.Mins < 60 THEN CAST(d.Mins AS nvarchar(10)) + N''''
                ELSE CAST(d.Mins / 60 AS nvarchar(10)) + N'h' + RIGHT(N'0' + CAST(d.Mins % 60 AS nvarchar(2)), 2) END AS Dur,
           ov.MoldCode, ov.MoldModel, ov.MoldItem, ov.MoldNo, ov.MoldStart, ov.ItemShots, ov.ShiftShots
    FROM dbo.Machine m
    LEFT JOIN dbo.MachineLive l ON l.MachineId = m.MachineId
    LEFT JOIN dbo.vw_MachineOverview ov ON ov.MachineId = m.MachineId
    CROSS APPLY (SELECT CASE WHEN m.Enabled = 0 THEN 9
                             WHEN l.MachineId IS NULL OR l.LastUpdate < DATEADD(second, -90, SYSDATETIME()) THEN 0
                             ELSE l.Status END AS Kind) k
    CROSS APPLY (SELECT ISNULL(DATEDIFF(minute, l.StatusSince, SYSDATETIME()), 0) AS Mins) d
) x;
GO
CREATE OR ALTER VIEW dbo.vw_FloorCell AS
SELECT f.MachineId, f.Pos, v.R,
       CAST(CASE WHEN f.Kind IN (0, 1, 2, 3) THEN f.Kind ELSE 9 END AS nvarchar(2)) + N'|' + v.T AS Cell
FROM dbo.vw_FloorStatus f
CROSS APPLY (VALUES
    (1, f.Pos + N' ' + f.Txt),
    (2, ISNULL(f.MoldText, N'(chưa lắp khuôn)')),
    (3, CASE WHEN f.ItemShots IS NULL THEN N'– shot'
             ELSE REPLACE(CONVERT(nvarchar(30), CAST(f.ItemShots AS money), 1), N'.00', N'') + N' shot' END)
) v(R, T);
GO
PRINT N'10_FloorMold: xong';
GO

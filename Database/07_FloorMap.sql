/* 07_FloorMap.sql - So do xuong tren TV (Grafana "0. Sơ đồ xưởng").
   Moi may 1 dong: Pos = ma may bo dau '-' (A-01 -> A01), Kind 1 Chay / 2 Dung / 3 Alarm / 0 Mat ket noi / 9 Tat.
   Mat ket noi khi dich vu thu thap khong cap nhat qua 90 giay (binh thuong 5 giay/lan). */
USE MES;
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
PRINT N'07_FloorMap: xong';

-- Kiểm tra gói 2026-11-25e: Collector ghi shot bình thường sau khi cài (5 phút gần nhất), nhật ký bù shot / lỗi SQL tạm
USE MES;
SELECT m.Code, COUNT(s.Id) AS Shot5Phut, MAX(s.Ts) AS ShotCuoi FROM dbo.Machine m LEFT JOIN dbo.Shot s ON s.MachineId = m.MachineId AND s.Ts > DATEADD(minute, -5, SYSDATETIME()) WHERE m.Enabled = 1 GROUP BY m.Code ORDER BY m.Code;
SELECT TOP 20 Ts, Level, MachineId, Message FROM dbo.CollectorLog ORDER BY Ts DESC;

-- Kiểm tra gói 2026-11-27j
USE MES;
SELECT TOP 2 s.Ts, JSON_VALUE(s.Params, '$.ClampForceAct') AS LucKep_tf FROM dbo.Shot s WHERE s.MachineId = 34 ORDER BY s.Id DESC;

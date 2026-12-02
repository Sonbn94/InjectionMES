USE MES;
-- B-05: OEE ca 27/11 sau khi sua (truoc: ~5 %)
SELECT ShiftDate, ShiftId, Availability, Performance, OEE, RunSec, IdleSec, AlarmSec FROM dbo.OeeShift WHERE MachineId = (SELECT MachineId FROM dbo.Machine WHERE Code = N'B-05') AND ShiftDate >= '2026-11-27' ORDER BY ShiftDate, ShiftId;
-- Canh bao pin thap ghi thanh canh bao (khong con la Loi)
SELECT TOP 5 StartTime, EndTime, Message FROM dbo.AlarmLog WHERE MachineId = (SELECT MachineId FROM dbo.Machine WHERE Code = N'B-05') ORDER BY StartTime DESC;

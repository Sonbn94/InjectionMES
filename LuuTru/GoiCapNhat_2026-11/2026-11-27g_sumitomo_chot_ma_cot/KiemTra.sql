-- Kiểm tra gói 2026-11-27g
USE MES;
SELECT ParamName, GroupName, Label FROM dbo.ParamLabel WHERE ParamName IN (N'ChargeEnd_mm', N'S301_mm', N'InjPressPeak', N'TempH307');
SELECT JSON_VALUE(ConfigJson, '$.Tags[10].Unit') AS DonViP300, JSON_VALUE(ConfigJson, '$.Tags[10].Scale') AS HeSoP300 FROM dbo.MachineTemplate WHERE Code = N'SUMITOMO-III';
SELECT TOP 3 m.Code, s.Ts, JSON_VALUE(s.Params, '$.InjPressPeak') AS ApPhunDinh_kgf FROM dbo.Shot s JOIN dbo.Machine m ON m.MachineId = s.MachineId WHERE m.TemplateCode = N'SUMITOMO-III' ORDER BY s.Id DESC;

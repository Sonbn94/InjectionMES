-- Kiểm tra gói 2026-11-27g
USE MES;
SELECT ParamName, GroupName, Label FROM dbo.ParamLabel WHERE ParamName IN (N'ChargeEnd_mm', N'S301_mm', N'InjPressPeak', N'TempH307');
SELECT JSON_VALUE(ConfigJson, '$.Tags[10].Unit') AS DonViP300 FROM dbo.MachineTemplate WHERE Code = N'SUMITOMO-III';

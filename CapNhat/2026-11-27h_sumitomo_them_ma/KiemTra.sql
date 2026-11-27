-- Kiểm tra gói 2026-11-27h
USE MES;
SELECT COUNT(*) AS SoTag FROM dbo.MachineTemplate m CROSS APPLY OPENJSON(m.ConfigJson, '$.Tags') WHERE m.Code = N'SUMITOMO-III';
SELECT COUNT(*) AS SoTenSet FROM dbo.ParamLabel WHERE ParamName LIKE N'Set%';

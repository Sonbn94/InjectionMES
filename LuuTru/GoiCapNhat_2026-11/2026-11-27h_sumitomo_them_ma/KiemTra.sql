-- Kiểm tra gói 2026-11-27h
USE MES;
SELECT COUNT(*) AS SoTag FROM dbo.MachineTemplate m CROSS APPLY OPENJSON(m.ConfigJson, '$.Tags') WHERE m.Code = N'SUMITOMO-III';
SELECT COUNT(*) AS SoTenSet FROM dbo.ParamLabel WHERE ParamName LIKE N'Set%';
SELECT JSON_QUERY(ConfigJson, '$.PushItemList') AS GuiChoMay, (SELECT COUNT(*) FROM OPENJSON(ConfigJson, '$.ItemList')) AS SoMaGui FROM dbo.MachineTemplate WHERE Code = N'SUMITOMO-III';

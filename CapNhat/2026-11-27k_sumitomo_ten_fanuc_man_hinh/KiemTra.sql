-- Kiểm tra gói 2026-11-27k
USE MES;
SELECT JSON_VALUE(ConfigJson, '$.PushItemList') AS GuiMoiMay, (SELECT COUNT(*) FROM OPENJSON(ConfigJson, '$.Tags')) AS SoTag FROM dbo.MachineTemplate WHERE Code = N'SUMITOMO-III';
SELECT m.Code, COUNT(*) AS SoCaiDat FROM dbo.ParamCurrent p JOIN dbo.Machine m ON m.MachineId = p.MachineId WHERE m.TemplateCode = N'SUMITOMO-III' AND p.Kind = 'Setpoint' GROUP BY m.Code;

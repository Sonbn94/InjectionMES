-- Kiểm tra gói 2026-11-26l
USE MES;
SELECT Code, Name, Protocol, LEN(ConfigJson) AS DoDai FROM dbo.MachineTemplate;
SELECT Code, Protocol, TemplateCode, ScrewDiameter, LEN(ConfigJson) AS CauHinhRieng, LEN(dbo.fn_MachineConfig(MachineId)) AS CauHinhThat FROM dbo.Machine ORDER BY Code;
SELECT COUNT(*) AS SoMayDaSaoLuu FROM dbo.MachineConfigBackup;

-- Kiểm tra gói 2026-11-26n
USE MES;
SELECT COUNT(*) AS CotCuConLai FROM sys.columns
WHERE (object_id = OBJECT_ID(N'dbo.Machine') AND name IN (N'Protocol', N'PollIntervalMs', N'ConfigJson'))
   OR (object_id = OBJECT_ID(N'dbo.MachineTemplate') AND name = N'Active');
SELECT t.Protocol, m.TemplateCode, COUNT(*) AS SoMay, SUM(CAST(m.Enabled AS int)) AS BatThuThap
FROM dbo.Machine m LEFT JOIN dbo.MachineTemplate t ON t.Code = m.TemplateCode GROUP BY t.Protocol, m.TemplateCode;
SELECT TOP (50) Code, Note, SavedAt FROM dbo.MachineConfigBackup WHERE Note LIKE N'SQL 39%' ORDER BY Id DESC;

-- Kiểm tra gói 2026-11-26m
USE MES;
SELECT definition AS GiaoThucChoPhep FROM sys.check_constraints WHERE name = N'CK_Machine_Protocol';
SELECT Code, Protocol, (SELECT COUNT(*) FROM OPENJSON(ConfigJson, '$.Tags')) AS SoTag FROM dbo.MachineTemplate ORDER BY Code;
SELECT Code, IpAddress, Enabled FROM dbo.Machine WHERE Protocol = 'SumitomoIII';

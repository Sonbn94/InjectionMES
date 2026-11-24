-- Kiểm tra gói 2026-11-23b: bảng check sheet đã tạo và mẫu đang có
USE MES;
SELECT name FROM sys.tables WHERE name LIKE N'Cs%' ORDER BY name;
SELECT t.Id, t.Name, t.TargetKind, t.Active, (SELECT COUNT(*) FROM dbo.CsSheet s WHERE s.TemplateId = t.Id) AS Phieu FROM dbo.CsTemplate t;

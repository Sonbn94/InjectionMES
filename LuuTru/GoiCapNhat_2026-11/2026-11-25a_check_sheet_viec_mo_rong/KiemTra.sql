-- Kiểm tra gói 2026-11-25a: bảng việc, view Grafana, mẫu sau thay khuôn
USE MES;
SELECT COUNT(*) AS Viec FROM dbo.CsAction;
SELECT COUNT(*) AS Mau FROM dbo.CsTemplate;
SELECT TOP 3 * FROM dbo.vw_CsActionFlat;

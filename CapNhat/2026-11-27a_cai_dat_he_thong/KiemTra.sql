-- Kiểm tra gói 2026-11-27a
USE MES;
SELECT (SELECT COUNT(*) FROM dbo.ParamLabel) AS TenThongSo, (SELECT COUNT(*) FROM dbo.ParamGroup) AS NhomThongSo, (SELECT COUNT(*) FROM dbo.RejectKind) AS LoaiPhe,
       CASE WHEN OBJECT_ID(N'dbo.CK_Reject_Kind') IS NULL THEN 'da bo CK' ELSE 'CON CK' END AS RangBuocKind;
SELECT MaintLevel, COUNT(*) AS SoKhuon FROM dbo.vw_MoldShotStatus GROUP BY MaintLevel;

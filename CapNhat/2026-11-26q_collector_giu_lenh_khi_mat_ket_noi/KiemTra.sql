-- Kiểm tra gói 2026-11-26q: máy cập nhật trong 1 phút qua
USE MES;
SELECT COUNT(*) AS MayCapNhat1Phut, MAX(LastUpdate) AS MoiNhat FROM dbo.MachineLive WHERE LastUpdate > DATEADD(minute, -1, SYSDATETIME());

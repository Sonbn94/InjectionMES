-- Gói 2026-11-19b chỉ đổi web; kiểm tra cột dùng để tìm khuôn có đủ
SELECT COUNT(*) AS SoKhuon, SUM(CASE WHEN AssetCode IS NOT NULL THEN 1 ELSE 0 END) AS CoMaTaiSan FROM dbo.Mold;

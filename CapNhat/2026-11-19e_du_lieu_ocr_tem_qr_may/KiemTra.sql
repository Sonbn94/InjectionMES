-- Gói 2026-11-19e: cột dữ liệu huấn luyện OCR + view bộ dữ liệu
SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.MoldCounter') AND name IN (N'CounterSerial', N'CropFile', N'Glare', N'Sharp', N'Geo');
SELECT COUNT(*) AS SoMau, SUM(CASE WHEN CropFile IS NOT NULL THEN 1 ELSE 0 END) AS CoAnhVungSo FROM dbo.vw_OcrDataset;

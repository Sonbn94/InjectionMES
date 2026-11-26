-- Kiểm tra gói 2026-11-26o: mọi đường dẫn ảnh phải bắt đầu bằng tên mục
USE MES;
SELECT 'MoldCounter.PhotoFile' AS Cot, LEFT(PhotoFile, CHARINDEX('\', PhotoFile + '\') - 1) AS Muc, COUNT(*) AS SoAnh FROM dbo.MoldCounter WHERE PhotoFile IS NOT NULL GROUP BY LEFT(PhotoFile, CHARINDEX('\', PhotoFile + '\') - 1)
UNION ALL SELECT 'MoldCounter.CropFile', LEFT(CropFile, CHARINDEX('\', CropFile + '\') - 1), COUNT(*) FROM dbo.MoldCounter WHERE CropFile IS NOT NULL GROUP BY LEFT(CropFile, CHARINDEX('\', CropFile + '\') - 1)
UNION ALL SELECT 'CsPhoto.FileName', LEFT(FileName, CHARINDEX('\', FileName + '\') - 1), COUNT(*) FROM dbo.CsPhoto GROUP BY LEFT(FileName, CHARINDEX('\', FileName + '\') - 1)
UNION ALL SELECT 'Reject.PhotoFile', LEFT(PhotoFile, CHARINDEX('\', PhotoFile + '\') - 1), COUNT(*) FROM dbo.Reject WHERE PhotoFile IS NOT NULL GROUP BY LEFT(PhotoFile, CHARINDEX('\', PhotoFile + '\') - 1);

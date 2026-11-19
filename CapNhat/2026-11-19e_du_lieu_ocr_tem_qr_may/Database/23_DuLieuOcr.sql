/* 23_DuLieuOcr.sql – (19/11/2026) Lưu dữ liệu ảnh bộ đếm để huấn luyện mô hình đọc số offline (phương án PHUONG_AN_OCR_BO_DEM.md).
   Mỗi lần ghi số đếm khuôn có ảnh: web tìm tem QR của bộ đếm (ShotLine) trong ảnh → cắt riêng vùng màn số → gửi kèm.
   Thêm cột vào dbo.MoldCounter:
   - CounterSerial : nội dung QR của bộ đếm (số serial, VD CSC2621J80096)
   - CropFile      : file ảnh cắt vùng màn số (tương đối trong PhotoDir, đuôi _so.jpg – KHÔNG bị xóa sau 3 năm)
   - Glare / Sharp : tỉ lệ điểm lóa trong vùng số (0–1) / độ nét (phương sai Laplace)
   - Geo           : JSON tọa độ góc QR + vùng số trong ảnh gốc (để cắt lại khi cần)
   Nhãn = CounterValue (số người nhập). Chạy lại nhiều lần không sao. Cần 20_ShotKhuon.sql trước. */
USE MES;
GO
SET NOCOUNT ON;
IF OBJECT_ID(N'dbo.MoldCounter') IS NULL
BEGIN
    RAISERROR(N'23_DuLieuOcr: chưa có bảng dbo.MoldCounter – chạy 20_ShotKhuon.sql trước.', 16, 1);
    RETURN;
END
GO
IF COL_LENGTH(N'dbo.MoldCounter', N'CounterSerial') IS NULL ALTER TABLE dbo.MoldCounter ADD CounterSerial varchar(60) NULL;
IF COL_LENGTH(N'dbo.MoldCounter', N'CropFile') IS NULL ALTER TABLE dbo.MoldCounter ADD CropFile nvarchar(260) NULL;
IF COL_LENGTH(N'dbo.MoldCounter', N'Glare') IS NULL ALTER TABLE dbo.MoldCounter ADD Glare decimal(6,4) NULL;
IF COL_LENGTH(N'dbo.MoldCounter', N'Sharp') IS NULL ALTER TABLE dbo.MoldCounter ADD Sharp decimal(12,1) NULL;
IF COL_LENGTH(N'dbo.MoldCounter', N'Geo') IS NULL ALTER TABLE dbo.MoldCounter ADD Geo nvarchar(600) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MoldCounter_Serial' AND object_id = OBJECT_ID(N'dbo.MoldCounter'))
    CREATE INDEX IX_MoldCounter_Serial ON dbo.MoldCounter (CounterSerial, MoldId);
GO
/* Bộ dữ liệu huấn luyện: mỗi dòng = 1 ảnh có nhãn. NhanTinCay = 1 khi số không bị đánh dấu lệch chờ xác nhận. */
CREATE OR ALTER VIEW dbo.vw_OcrDataset AS
SELECT r.Id, r.MoldId, md.Code AS MoldCode, md.AssetCode, r.Kind, r.ReadAt, r.CounterValue AS Label, r.IsReset,
       r.ExpectedValue, r.Status, CASE WHEN r.Status IN ('OK', 'Confirmed') THEN 1 ELSE 0 END AS NhanTinCay,
       r.PhotoFile, r.CropFile, r.CounterSerial, r.Glare, r.Sharp, r.Geo, r.CreatedBy, r.CreatedAt
FROM dbo.MoldCounter r JOIN dbo.Mold md ON md.MoldId = r.MoldId
WHERE r.PhotoFile IS NOT NULL AND r.CounterValue IS NOT NULL;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL GRANT SELECT ON dbo.vw_OcrDataset TO mes_app;
GO
PRINT N'23_DuLieuOcr: xong.';

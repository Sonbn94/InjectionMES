-- ============================================================================
-- 100_LyDoDungKhuVuc.sql  (11/12/2026)
-- Thêm cột dbo.StopReason.Area (Kỹ thuật / Vận hành) để Quản trị tự chọn lý do dừng
-- thuộc cụm nào trên bảng chọn lý do dừng (Danh mục → Lý do dừng → cột Khu vực).
-- Điền sẵn theo cách chia cũ: MAYHONG, KHUON, KHUONKH, CHATLUONG = Kỹ thuật, còn lại = Vận hành.
-- Idempotent, UTF-8 BOM, CRLF.
-- ============================================================================
USE MES;
GO
IF COL_LENGTH(N'dbo.StopReason', N'Area') IS NULL
    ALTER TABLE dbo.StopReason ADD Area nvarchar(20) NULL;
GO
UPDATE dbo.StopReason SET Area = CASE WHEN Code IN ('MAYHONG', 'KHUON', 'KHUONKH', 'CHATLUONG') THEN N'Kỹ thuật' ELSE N'Vận hành' END
WHERE Area IS NULL;
GO
PRINT N'100: đã thêm cột StopReason.Area (Khu vực) và điền giá trị mặc định';
GO

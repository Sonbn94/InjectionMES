-- 103_LyDoDungChuanAI.sql (14/12/2026)
-- Bo sung 2 ma ly do dung chuan (NHANSU, THUKHUON) giam nhom KHAC, lam sach du lieu cho OEE & Tro ly AI.
-- Chay lai nhieu lan khong doi ket qua (idempotent).
USE MES;
GO

SET NOCOUNT ON;

IF NOT EXISTS (SELECT 1 FROM dbo.StopReason WHERE Code = 'NHANSU')
BEGIN
    INSERT INTO dbo.StopReason (Code, Name, Category, IsPlanned, Icon, SortOrder, Active, Area)
    VALUES ('NHANSU', N'Thiếu người / Nghỉ ăn ca', N'Vận hành', 0, 'users', 85, 1, NULL);
    PRINT N'Đã thêm lý do dừng NHANSU.';
END
ELSE
    PRINT N'Lý do dừng NHANSU đã tồn tại – bỏ qua.';

IF NOT EXISTS (SELECT 1 FROM dbo.StopReason WHERE Code = 'THUKHUON')
BEGIN
    INSERT INTO dbo.StopReason (Code, Name, Category, IsPlanned, Icon, SortOrder, Active, Area)
    VALUES ('THUKHUON', N'Thử khuôn / Test R&D', N'Kế hoạch', 1, 'flask', 86, 1, NULL);
    PRINT N'Đã thêm lý do dừng THUKHUON.';
END
ELSE
    PRINT N'Lý do dừng THUKHUON đã tồn tại – bỏ qua.';
GO
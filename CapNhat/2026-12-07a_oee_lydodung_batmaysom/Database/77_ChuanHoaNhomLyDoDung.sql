-- =============================================================================
-- 77_ChuanHoaNhomLyDoDung.sql  (07/12/2026)
-- Chuan hoa danh muc dbo.StopReason theo thuc te xuong KB Tech:
--   - Them ma THUKHUON (Thu khuon moi / Test R&D, IsPlanned = 1 – khong tru OEE)
--   - Chuyen KHUONKH (Thay khuon theo ke hoach) sang IsPlanned = 0 (tru HS thoi gian)
--   - Mo rong ten hien thi cac nhom MAYHONG, KHUON, CHATLUONG, VATLIEU, NHANSU, KHONGKH, BAOTRI
--     de gom het cac ghi chu thuc te dang do vao KHAC (khong doi Code, giu nguyen lich su).
-- Idempotent: chay nhieu lan an toan.
-- =============================================================================
USE MES;
GO

IF OBJECT_ID(N'dbo.StopReason', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.StopReason WHERE Code = 'THUKHUON')
        INSERT INTO dbo.StopReason (Code, Name, IsPlanned)
        VALUES ('THUKHUON', N'Thử khuôn mới / Test R&D', 1);
    ELSE
        UPDATE dbo.StopReason SET Name = N'Thử khuôn mới / Test R&D', IsPlanned = 1 WHERE Code = 'THUKHUON';

    UPDATE dbo.StopReason SET Name = N'Không có KHSX / Nghỉ ca', IsPlanned = 1 WHERE Code = 'KHONGKH';
    UPDATE dbo.StopReason SET Name = N'Bảo trì định kỳ (PM)', IsPlanned = 1 WHERE Code = 'BAOTRI';
    UPDATE dbo.StopReason SET Name = N'Thay khuôn theo kế hoạch', IsPlanned = 0 WHERE Code = 'KHUONKH';
    UPDATE dbo.StopReason SET Name = N'Hỏng máy / Robot / Jig phụ trợ', IsPlanned = 0 WHERE Code = 'MAYHONG';
    UPDATE dbo.StopReason SET Name = N'Sự cố khuôn / Vệ sinh / Gate', IsPlanned = 0 WHERE Code = 'KHUON';
    UPDATE dbo.StopReason SET Name = N'Lỗi chất lượng / Chờ QC', IsPlanned = 0 WHERE Code = 'CHATLUONG';
    UPDATE dbo.StopReason SET Name = N'Vật liệu / Nhựa / Linh kiện (SUS)', IsPlanned = 0 WHERE Code = 'VATLIEU';
    UPDATE dbo.StopReason SET Name = N'Nhân sự / Thay máy / Giải lao', IsPlanned = 0 WHERE Code = 'NHANSU';
    UPDATE dbo.StopReason SET Name = N'Lý do khác (ngoại lệ)', IsPlanned = 0 WHERE Code = 'KHAC';
END
GO

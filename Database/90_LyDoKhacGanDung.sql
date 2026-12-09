-- =====================================================================
-- InjectionMES – 90_LyDoKhacGanDung.sql (09/12/2026)
-- 1. Thêm chip lý do dừng cấp 2 cho MAYHONG: Máy phụ trợ (nước nóng / bơm mỡ / băng tải).
-- 2. Dọn StatusEvent.UpdatedBy bị lặp/cắt cụt đuôi " (tự nối)".
-- Script idempotent.
-- =====================================================================
USE MES;
GO
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.StopReasonL2', N'U') IS NOT NULL
BEGIN
    INSERT dbo.StopReasonL2 (ReasonCode, Name, SortOrder)
    SELECT 'MAYHONG', N'Máy phụ trợ (nước nóng / bơm mỡ / băng tải)', 80
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.StopReasonL2
        WHERE ReasonCode = 'MAYHONG'
          AND Name = N'Máy phụ trợ (nước nóng / bơm mỡ / băng tải)'
    );
    -- anh Sơn 09/12: tẩy nòng / làm sạch trục vít là nguyên nhân chấm đen, lỏng màu → nhóm Chất lượng
    INSERT dbo.StopReasonL2 (ReasonCode, Name, SortOrder)
    SELECT 'CHATLUONG', N'Tẩy nòng / Làm sạch trục vít', 55
    WHERE NOT EXISTS (SELECT 1 FROM dbo.StopReasonL2 WHERE ReasonCode = 'CHATLUONG' AND Name = N'Tẩy nòng / Làm sạch trục vít');
END
GO

IF OBJECT_ID(N'dbo.StatusEvent', N'U') IS NOT NULL
BEGIN
    UPDATE dbo.StatusEvent
    SET UpdatedBy = LEFT(LEFT(UpdatedBy, CHARINDEX(N' (tự n', UpdatedBy) - 1), 41) + N' (tự nối)'
    WHERE UpdatedBy LIKE N'% (tự n%'                       -- chỉ đuôi (tự nối) bị lặp / cắt cụt
      AND UpdatedBy NOT LIKE N'Tự động%'
      AND UpdatedBy NOT LIKE N'%(tự gán thay khuôn)%'      -- giữ nguyên dấu vết gán theo thay khuôn
      AND (UpdatedBy LIKE N'% (tự nối) (tự%' OR UpdatedBy NOT LIKE N'% (tự nối)');
    PRINT N'90_LyDoKhacGanDung: đã dọn ' + CAST(@@ROWCOUNT AS nvarchar(20)) + N' dòng StatusEvent.UpdatedBy';
END
GO

PRINT N'90_LyDoKhacGanDung: xong';
GO

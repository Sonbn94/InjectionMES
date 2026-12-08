-- =============================================================================
-- 76_QuyenXoaLichSuDung.sql  (06/12/2026)
-- Cap quyen DELETE tren dbo.DowntimeReasonLog cho mes_app de xoa/thay the gon
-- lich su nhap ly do dung khi Sua/Xoa; dong thoi don cac dong NewReason rong.
-- Idempotent: chay nhieu lan an toan.
-- =============================================================================
USE MES;
GO

IF OBJECT_ID(N'dbo.DowntimeReasonLog', N'U') IS NOT NULL
BEGIN
    IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
        GRANT DELETE ON dbo.DowntimeReasonLog TO mes_app;

    -- Don cac dong cu cung lan dung voi dong (Da xoa) NewReason = '' (neu co)
    DELETE l
    FROM dbo.DowntimeReasonLog l
    WHERE EXISTS (
        SELECT 1
        FROM dbo.DowntimeReasonLog c
        WHERE c.NewReason = ''
          AND c.MachineId = l.MachineId
          AND c.StartTime = l.StartTime
          AND c.Ts >= l.Ts
    );

    DELETE FROM dbo.DowntimeReasonLog WHERE NewReason = '';
END
GO

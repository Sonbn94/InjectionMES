/* 118_CheckSheetXoaPhieu.sql – (16/12/2026) Cấp quyền DELETE trên dbo.CsShiftRun cho mes_app (nút Xóa phiếu của Quản trị).
   Idempotent, chạy lại nhiều lần không lỗi. */
USE MES;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL AND OBJECT_ID(N'dbo.CsShiftRun') IS NOT NULL
    GRANT DELETE ON dbo.CsShiftRun TO mes_app;
GO
PRINT N'118_CheckSheetXoaPhieu: xong';
GO

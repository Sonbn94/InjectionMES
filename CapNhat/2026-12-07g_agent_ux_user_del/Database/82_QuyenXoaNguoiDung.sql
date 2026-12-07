/* 82_QuyenXoaNguoiDung.sql – (07/12/2026) Cấp quyền DELETE trên dbo.AppUser cho mes_app
   để Quản trị có thể xóa tài khoản người dùng trên giao diện Web MES.
   Các bảng phụ thuộc (LoginToken, PushSubscription, NotificationUser) đã có ON DELETE CASCADE.
   Chạy lại nhiều lần an toàn (idempotent). */
USE MES;
GO
IF DATABASE_PRINCIPAL_ID(N'mes_app') IS NOT NULL
    GRANT DELETE ON dbo.AppUser TO mes_app;
GO
PRINT N'82_QuyenXoaNguoiDung: xong';
GO

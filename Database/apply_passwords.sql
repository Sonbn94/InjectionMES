/* =====================================================================
   InjectionMES – apply_passwords.sql
   Đặt lại mật khẩu 3 tài khoản SQL theo MatKhau.txt.
   KHÔNG chạy trực tiếp trong SSMS – chạy Scripts\doi_mat_khau.bat (truyền biến MK_*).
   ===================================================================== */
USE master;
GO
IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'mes_collector')
    ALTER LOGIN mes_collector WITH PASSWORD = '$(MK_COLLECTOR)';
IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'mes_app')
    ALTER LOGIN mes_app WITH PASSWORD = '$(MK_APP)';
IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'mes_grafana')
    ALTER LOGIN mes_grafana WITH PASSWORD = '$(MK_GRAFANA)';
GO
PRINT N'Đã đặt lại mật khẩu mes_collector, mes_app, mes_grafana';
GO

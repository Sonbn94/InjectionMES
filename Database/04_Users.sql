/* =====================================================================
   InjectionMES – 04_Users.sql
   Tạo tài khoản SQL:
     mes_collector : dịch vụ thu thập + MesAdmin (đọc/ghi, chạy thủ tục)
     mes_grafana   : Grafana (CHỈ ĐỌC)
   YÊU CẦU: SQL Server bật chế độ "SQL Server and Windows Authentication mode"
            (SSMS → chuột phải server → Properties → Security), rồi khởi động lại dịch vụ SQL.
   MẬT KHẨU lấy từ MatKhau.txt (biến sqlcmd MK_COLLECTOR, MK_GRAFANA do install_database.bat truyền vào).
   Không chạy trực tiếp trong SSMS. Tài khoản đã có thì mật khẩu được đặt lại theo MatKhau.txt.
   ===================================================================== */
USE master;
GO
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'mes_collector')
    CREATE LOGIN mes_collector WITH PASSWORD = '$(MK_COLLECTOR)', CHECK_POLICY = OFF, DEFAULT_DATABASE = MES
ELSE
    ALTER LOGIN mes_collector WITH PASSWORD = '$(MK_COLLECTOR)';
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'mes_grafana')
    CREATE LOGIN mes_grafana WITH PASSWORD = '$(MK_GRAFANA)', CHECK_POLICY = OFF, DEFAULT_DATABASE = MES
ELSE
    ALTER LOGIN mes_grafana WITH PASSWORD = '$(MK_GRAFANA)';
GO
USE MES;
GO
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'mes_collector')
    CREATE USER mes_collector FOR LOGIN mes_collector;
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'mes_grafana')
    CREATE USER mes_grafana FOR LOGIN mes_grafana;
GO
ALTER ROLE db_datareader ADD MEMBER mes_collector;
ALTER ROLE db_datawriter ADD MEMBER mes_collector;
GRANT EXECUTE ON SCHEMA::dbo TO mes_collector;
ALTER ROLE db_datareader ADD MEMBER mes_grafana;
GO
/* Tác vụ sao lưu đêm (Task Scheduler chạy bằng tài khoản SYSTEM) */
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'NT AUTHORITY\SYSTEM')
    CREATE LOGIN [NT AUTHORITY\SYSTEM] FROM WINDOWS;
GO
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'NT AUTHORITY\SYSTEM')
    CREATE USER [NT AUTHORITY\SYSTEM] FOR LOGIN [NT AUTHORITY\SYSTEM];
GO
ALTER ROLE db_backupoperator ADD MEMBER [NT AUTHORITY\SYSTEM];
ALTER ROLE db_datareader ADD MEMBER [NT AUTHORITY\SYSTEM];
ALTER ROLE db_datawriter ADD MEMBER [NT AUTHORITY\SYSTEM];
GRANT EXECUTE ON SCHEMA::dbo TO [NT AUTHORITY\SYSTEM];
GO
PRINT N'04_Users: xong';
GO

SET NOCOUNT ON;
PRINT '==== SQL SERVER';
SELECT CAST(SERVERPROPERTY('ProductVersion') AS varchar(20)) AS Version, CAST(SERVERPROPERTY('ProductLevel') AS varchar(10)) AS Level,
       CAST(SERVERPROPERTY('Edition') AS varchar(40)) AS Edition, CAST(SERVERPROPERTY('Collation') AS varchar(40)) AS Collation,
       CASE SERVERPROPERTY('IsIntegratedSecurityOnly') WHEN 1 THEN 'Windows only' ELSE 'Mixed' END AS AuthMode,
       CONVERT(varchar(19), SYSDATETIME(), 120) AS GioServer, DATEDIFF(MINUTE, SYSUTCDATETIME(), SYSDATETIME()) AS LechUTC_phut;
SELECT name, CAST(value_in_use AS int) AS value_in_use FROM sys.configurations WHERE name IN ('max server memory (MB)','min server memory (MB)','max degree of parallelism','backup compression default');
SELECT cpu_count, CAST(physical_memory_kb/1024 AS int) AS RAM_MB, CAST(committed_kb/1024 AS int) AS SQL_dang_dung_MB, CONVERT(varchar(19), sqlserver_start_time, 120) AS SQL_khoi_dong FROM sys.dm_os_sys_info;
GO
PRINT '==== DATABASE MES';
SELECT name, recovery_model_desc, compatibility_level, collation_name, state_desc, CONVERT(varchar(19), create_date, 120) AS create_date FROM sys.databases WHERE name = 'MES';
SELECT name, type_desc, physical_name, CAST(size*8/1024.0 AS decimal(10,1)) AS size_MB,
       CASE WHEN is_percent_growth = 1 THEN CAST(growth AS varchar(10)) + '%' ELSE CAST(growth*8/1024 AS varchar(10)) + ' MB' END AS growth,
       CASE max_size WHEN -1 THEN 'unlimited' ELSE CAST(CAST(max_size AS bigint)*8/1024 AS varchar(20)) + ' MB' END AS max_size
FROM MES.sys.database_files;
SELECT CAST(SUM(size)*8/1024.0 AS decimal(10,1)) AS TongDungLuong_MB, 51200 AS GioiHanExpress_MB FROM MES.sys.database_files WHERE type = 0;
GO
PRINT '==== SO DONG TUNG BANG';
SELECT t.name AS Bang, SUM(p.rows) AS SoDong FROM MES.sys.tables t JOIN MES.sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0,1) GROUP BY t.name ORDER BY t.name;
GO
PRINT '==== MAY (dbo.Machine)';
SELECT * INTO #m FROM MES.dbo.Machine;
ALTER TABLE #m DROP COLUMN ConfigJson;
SELECT * FROM #m ORDER BY 1;
SELECT COUNT(*) AS SoMay, SUM(CASE WHEN Enabled = 1 THEN 1 ELSE 0 END) AS DangBat FROM MES.dbo.Machine;
SELECT Code, LEN(ConfigJson) AS DoDaiConfigJson, CASE WHEN ISJSON(ConfigJson) = 1 THEN 'JSON hop le' ELSE 'LOI JSON' END AS KiemTra FROM MES.dbo.Machine ORDER BY Code;
GO
PRINT '==== CA LAM VIEC';
SELECT * FROM MES.dbo.Shift;
GO
PRINT '==== TAI KHOAN SQL';
SELECT sp.name, sp.type_desc, sp.is_disabled, CONVERT(varchar(19), sp.modify_date, 120) AS modify_date, ISNULL(dp.name,'(chua map vao MES)') AS user_trong_MES
FROM sys.server_principals sp LEFT JOIN MES.sys.database_principals dp ON dp.sid = sp.sid WHERE sp.name LIKE 'mes[_]%';
SELECT dp.name AS UserMES, r.name AS Role FROM MES.sys.database_role_members m JOIN MES.sys.database_principals r ON r.principal_id = m.role_principal_id JOIN MES.sys.database_principals dp ON dp.principal_id = m.member_principal_id WHERE dp.name LIKE 'mes[_]%';
GO
PRINT '==== SAO LUU GAN NHAT';
SELECT TOP 5 CONVERT(varchar(19), backup_finish_date, 120) AS Luc, CAST(backup_size/1048576.0 AS decimal(10,1)) AS MB, type FROM msdb.dbo.backupset WHERE database_name = 'MES' ORDER BY backup_finish_date DESC;
SELECT name, enabled FROM msdb.dbo.sysjobs;
GO

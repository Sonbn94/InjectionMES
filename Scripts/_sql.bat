@echo off
REM Cau hinh SQL Server dung chung cho cac script InjectionMES (dat 17/11/2026).
REM Server ehs-pc-001: SQLEXPRESS = SQL 2005 cua phan mem cham cong Wise Eye -> KHONG DUNG.
REM MES chay tren SQL Server 2025 Express, instance SQLEXPRESS01.
set SQLSERVER=.\SQLEXPRESS01
REM sqlcmd ban 2025 (ODBC 18) bat buoc ma hoa -> them -C (tin chung chi tu ky cua may nay).
set "SQLCMD=C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE"
set SQLOPT=-C
if not exist "%SQLCMD%" (set "SQLCMD=sqlcmd" & set SQLOPT=)
exit /b 0

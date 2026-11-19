@echo off
REM Chan doan loi install_database: ghi toan bo ket qua vao C:\InjectionMES\chan_doan_sql.txt
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
set OUT=C:\InjectionMES\chan_doan_sql.txt
cd /d C:\InjectionMES\Database
echo ==== %date% %time% > "%OUT%"
echo ==== WHERE SQLCMD >> "%OUT%"
where sqlcmd >> "%OUT%" 2>&1
sqlcmd -? 2>&1 | findstr /i "Version" >> "%OUT%"
echo ==== CAC INSTANCE SQL >> "%OUT%"
reg query "HKLM\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL" >> "%OUT%" 2>&1
reg query "HKLM\SOFTWARE\WOW6432Node\Microsoft\Microsoft SQL Server\Instance Names\SQL" >> "%OUT%" 2>&1
sc query state= all | findstr /i "SERVICE_NAME.*SQL" >> "%OUT%"
for %%i in (SQLEXPRESS SQL2019 BARTENDER) do (
  echo ==== .\%%i >> "%OUT%"
  sqlcmd -S .\%%i -E -l 10 -W -h -1 -Q "SET NOCOUNT ON; SELECT @@VERSION; SELECT name FROM sys.databases; SELECT AuthMode= + CASE SERVERPROPERTY(IsIntegratedSecurityOnly) WHEN 1 THEN Windows only ELSE Mixed END" >> "%OUT%" 2>&1
)
echo ==== CHAY LAI INSTALL (.\SQLEXPRESS) >> "%OUT%"
call "C:\InjectionMES\Scripts\_doc_matkhau.bat" >> "%OUT%" 2>&1
for %%f in (01_Schema.sql 02_Oee_Views.sql 03_SeedData.sql 04_Users.sql 05_Upgrade_v2.sql 06_Update_FanucConfig.sql) do (
  echo === %%f >> "%OUT%"
  sqlcmd -S .\SQLEXPRESS -E -b -f 65001 -i %%f -v MK_COLLECTOR="%MK_COLLECTOR%" MK_APP="%MK_APP%" MK_GRAFANA="%MK_GRAFANA%" >> "%OUT%" 2>&1
  if errorlevel 1 (echo LOI khi chay %%f >> "%OUT%" & goto :xong)
)
:xong
echo Da ghi ket qua vao %OUT% - bao Claude doc file nay.
pause

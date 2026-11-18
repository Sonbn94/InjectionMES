@echo off
REM DOI MAT KHAU SAU KHI DA CAI. Chay bang "Run as administrator".
REM   1. Sua MatKhau.txt (thu muc goc InjectionMES) va luu.
REM   2. Chay file nay: dat lai mat khau 3 tai khoan SQL, khoi dong lai 2 dich vu, cap nhat Grafana (neu co).
call "%~dp0_sql.bat"
call "%~dp0_doc_matkhau.bat" || (pause & exit /b 1)

echo === Dat lai mat khau tai khoan SQL ===
"%SQLCMD%" %SQLOPT% -S %SQLSERVER% -E -b -f 65001 -i "%~dp0..\Database\apply_passwords.sql" -v MK_COLLECTOR="%MK_COLLECTOR%" MK_APP="%MK_APP%" MK_GRAFANA="%MK_GRAFANA%"
if errorlevel 1 (echo [LOI] Khong doi duoc mat khau SQL. Chua chay bang Run as administrator? & pause & exit /b 1)

echo === Khoi dong lai dich vu ===
for %%s in (InjectionCollector MesWeb) do (
  sc query %%s >nul 2>&1 && (net stop %%s >nul 2>&1 & net start %%s)
)

set GF=%ProgramFiles%\GrafanaLabs\grafana
if exist "%GF%\conf\provisioning\datasources\mes-mssql.yaml" (
  echo === Cap nhat Grafana ===
  set "GF_SRC=%~dp0..\Grafana\provisioning\datasources\mes-mssql.yaml"
  set "GF_DST=%GF%\conf\provisioning\datasources\mes-mssql.yaml"
  powershell -NoProfile -Command "$t=[IO.File]::ReadAllText($env:GF_SRC,[Text.Encoding]::UTF8).Replace('__MK_GRAFANA__',$env:MK_GRAFANA); [IO.File]::WriteAllText($env:GF_DST,$t,(New-Object Text.UTF8Encoding $false))"
  net stop Grafana >nul 2>&1
  net start Grafana
)
echo.
echo Xong. Mat khau moi da co hieu luc.
pause

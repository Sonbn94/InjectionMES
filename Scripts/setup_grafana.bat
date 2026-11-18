@echo off
REM Nap nguon du lieu + dashboard InjectionMES vao Grafana (da cai bang Windows installer). Run as administrator.
REM Mat khau mes_grafana lay tu MatKhau.txt (dong GRAFANA=).
set GF=%ProgramFiles%\GrafanaLabs\grafana
if not exist "%GF%\conf" (echo Khong tim thay Grafana tai %GF% & pause & exit /b 1)
call "%~dp0_doc_matkhau.bat" || (pause & exit /b 1)
call :write_datasource || (pause & exit /b 1)
copy /Y "%~dp0..\Grafana\provisioning\dashboards\injectionmes.yaml" "%GF%\conf\provisioning\dashboards\"
REM Mo cong 3000 cho may trong mang van phong xem dashboard
netsh advfirewall firewall delete rule name="Grafana 3000" >nul 2>&1
netsh advfirewall firewall add rule name="Grafana 3000" dir=in action=allow protocol=TCP localport=3000 >nul
net stop Grafana
net start Grafana
echo.
echo Mo trinh duyet: http://localhost:3000  (lan dau: admin / admin, doi mat khau ngay)
pause
exit /b 0

:write_datasource
REM Chep mes-mssql.yaml sang Grafana, thay __MK_GRAFANA__ bang mat khau (ghi UTF-8 khong BOM)
set "GF_SRC=%~dp0..\Grafana\provisioning\datasources\mes-mssql.yaml"
set "GF_DST=%GF%\conf\provisioning\datasources\mes-mssql.yaml"
powershell -NoProfile -Command "$t=[IO.File]::ReadAllText($env:GF_SRC,[Text.Encoding]::UTF8).Replace('__MK_GRAFANA__',$env:MK_GRAFANA); [IO.File]::WriteAllText($env:GF_DST,$t,(New-Object Text.UTF8Encoding $false))"
if errorlevel 1 (echo [LOI] Khong ghi duoc %GF_DST% & exit /b 1)
echo Da ghi nguon du lieu Grafana: %GF_DST%
exit /b 0

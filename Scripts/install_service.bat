@echo off
REM Cai dat / cap nhat 2 dich vu Windows tren SERVER. Chay bang "Run as administrator".
REM   InjectionCollector : thu thap du lieu may duc          -> C:\InjectionMES\Collector
REM   MesWeb             : giao dien web (cong 8080)          -> C:\InjectionMES\Web
REM File .config da co o thu muc dich duoc GIU NGUYEN. Mat khau SQL nam o MatKhau.txt, khong nam trong .config.
set ROOT=%~dp0..
if /i not "%~dp0"=="C:\InjectionMES\Scripts\" (echo [LOI] Thu muc chuong trinh phai la C:\InjectionMES ^(hien tai: %~dp0^). Chep lai cho dung roi chay lai. & pause & exit /b 1)
REM Kiem tra file mat khau truoc (dich vu doc C:\InjectionMES\MatKhau.txt khi khoi dong)
call "%~dp0_doc_matkhau.bat" || (pause & exit /b 1)
if not exist "%ROOT%\bin\Release\Collector\InjectionCollector.exe" (echo Chua build. Chay Scripts\build.bat truoc. & pause & exit /b 1)
if not exist "%ROOT%\bin\Release\Web\MesWeb.exe" (echo Chua build MesWeb. Chay Scripts\build.bat truoc. & pause & exit /b 1)

call :install InjectionCollector "%ROOT%\bin\Release\Collector" C:\InjectionMES\Collector InjectionCollector.exe "InjectionMES Collector" "Thu thap du lieu may duc (FOCAS / Euromap 63 / Modbus) vao SQL Server MES"
call :install MesWeb "%ROOT%\bin\Release\Web" C:\InjectionMES\Web MesWeb.exe "InjectionMES Web" "Giao dien web InjectionMES (http://server:8080)"

REM Mo cong 8080 cho cac may trong mang noi bo
netsh advfirewall firewall delete rule name="InjectionMES Web 8080" >nul 2>&1
netsh advfirewall firewall add rule name="InjectionMES Web 8080" dir=in action=allow protocol=TCP localport=8080 remoteip=LocalSubnet >nul

echo.
echo Xong. Mo trinh duyet:  http://localhost:8080   (may khac: http://192.168.70.250:8080)
echo Nhat ky: C:\InjectionMES\Collector\Logs  va  C:\InjectionMES\Web\Logs
pause
exit /b 0

:install
REM %1 ten dich vu, %2 thu muc nguon, %3 thu muc dich, %4 file exe, %5 ten hien thi, %6 mo ta
sc query %1 >nul 2>&1 && (echo Dung dich vu %1 ... & sc stop %1 >nul & timeout /t 5 /nobreak >nul)
if not exist %3 mkdir %3
if exist "%3\%4.config" (
  robocopy %2 %3 /E /XF %4.config /NFL /NDL /NJH /NJS >nul
) else (
  robocopy %2 %3 /E /NFL /NDL /NJH /NJS >nul
)
sc query %1 >nul 2>&1
if errorlevel 1 (
  sc create %1 binPath= "\"%3\%4\"" start= delayed-auto DisplayName= %5 >nul
  sc description %1 %6 >nul
  sc failure %1 reset= 86400 actions= restart/60000/restart/60000/restart/60000 >nul
)
sc start %1 >nul
sc query %1 | find "STATE"
exit /b 0

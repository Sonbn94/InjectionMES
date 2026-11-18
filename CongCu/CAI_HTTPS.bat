@echo off
REM BAT HTTPS (cong 8443) cho web MES - de cai app len dien thoai Android/iPhone
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\Scripts\CaiHttps.ps1"
echo.
echo Xong - bao Claude doc C:\InjectionMES\KetQua\Https_ketqua.txt
pause

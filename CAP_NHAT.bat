@echo off
REM CAP NHAT TU DONG InjectionMES: cai goi moi nhat trong C:\InjectionMES\CapNhat\
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Scripts\CapNhat.ps1" %*
echo.
echo Xong - bao Claude doc C:\InjectionMES\KetQua\CapNhat_ketqua.txt
pause

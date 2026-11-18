@echo off
REM KIEM TRA cong HTTPS 8443 cua web MES (chi doc, khong thay doi gi)
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\Scripts\KiemTraHttps.ps1"
echo.
echo Xong - bao Claude doc C:\InjectionMES\KetQua\KiemTraHttps_ketqua.txt
pause

@echo off
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\Scripts\KiemTra_MoiTruong.ps1"
echo.
echo Xong - bao Claude doc C:\InjectionMES\KetQua\KiemTra_MoiTruong.txt
pause

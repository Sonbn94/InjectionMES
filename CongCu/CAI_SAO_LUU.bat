@echo off
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\Scripts\CaiSaoLuu.ps1"
echo.
echo Xong - bao Claude doc C:\InjectionMES\KetQua\SaoLuu_ketqua.txt
pause

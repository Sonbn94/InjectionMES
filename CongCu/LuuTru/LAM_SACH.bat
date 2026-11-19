@echo off
REM LAM SACH SERVER SAU XAM NHAP - doc canh bao tren man hinh, go Y moi thuc hien
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\..\Scripts\LuuTru\LamSach.ps1"
echo.
echo Xong - bao Claude doc C:\InjectionMES\KetQua\LamSach_ketqua.txt
pause

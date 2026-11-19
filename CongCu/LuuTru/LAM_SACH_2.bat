@echo off
REM LAM SACH BUOC 2 - xoa file ma doc con sot trong C:\Windows
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\..\Scripts\LuuTru\LamSach2.ps1"
echo.
echo Xong - KHOI DONG LAI MAY, roi chay CongCu\KIEM_TRA_NGHI_VAN.bat va bao Claude
pause

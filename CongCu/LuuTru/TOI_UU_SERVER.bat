@echo off
REM TOI UU SERVER DOT 2 - go FortiClient/van tay/EPSON/Nmap, tat dich vu + khoi dong + tac vu thua, Grafana chi nap MSSQL
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\..\Scripts\LuuTru\ToiUuServer2.ps1"
echo.
echo Xong - ket qua: C:\InjectionMES\KetQua\ToiUu2_ketqua.txt - bao Claude
pause

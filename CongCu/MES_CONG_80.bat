@echo off
REM Mo MES bang dia chi http://192.168.70.250 (cong 80) - xem truoc, go Y moi thuc hien
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\Scripts\MesCong80.ps1"
echo.
echo Xong - bao Claude doc C:\InjectionMES\KetQua\Cong80_ketqua.txt
pause

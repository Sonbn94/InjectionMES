@echo off
REM DON DEP thu muc C:\InjectionMES (liet ke truoc, go Y moi thuc hien)
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Scripts\DonDep.ps1"
echo.
echo Xong - bao Claude doc C:\InjectionMES\KetQua\DonDep_ketqua.txt
pause

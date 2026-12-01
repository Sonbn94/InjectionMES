@echo off
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0CanhUltraViewer.ps1" -CheDo CaiDat
echo.
echo Da cai xong. Nhat ky: C:\ProgramData\CanhUltraViewer\nhatky.txt
pause

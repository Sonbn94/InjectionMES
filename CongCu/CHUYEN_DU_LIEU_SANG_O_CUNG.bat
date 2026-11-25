@echo off
REM Chuyen anh + bao cao + sao luu sang o cung du lieu (D:) va dat lai lich sao luu 02:00. Khong xoa gi.
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\Scripts\ChuyenDuLieuSangODCung.ps1"
pause

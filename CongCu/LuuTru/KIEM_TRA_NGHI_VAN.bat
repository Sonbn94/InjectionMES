@echo off
REM KIEM TRA CHUONG TRINH NGHI VAN (chi doc, khong xoa/dung gi)
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\..\Scripts\LuuTru\KiemTra_NghiVan.ps1"
echo.
echo Xong - bao Claude doc C:\InjectionMES\KetQua\NghiVan_ketqua.txt
pause

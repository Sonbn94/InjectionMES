@echo off
REM CAI InjectionMES LEN MAY CHU MOI (hoac cai lai) - chay 1 lan la xong. Huong dan: TaiLieu\HUONG_DAN_CAI_DAT.md
REM Can san: thu muc C:\InjectionMES, SQL Server 2025 Express (instance SQLEXPRESS01), MatKhau.txt da dien.
REM Hoi tren man hinh: khoi phuc tu file sao luu .bak (chuyen may) hay tao database moi; co cai Grafana khong.
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Scripts\CaiDatMayChuMoi.ps1" %*
pause
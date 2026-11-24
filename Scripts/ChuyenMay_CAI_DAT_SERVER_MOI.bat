@echo off
REM CAI DAT MAY CHU MES MOI - chuot phai -> Run as administrator. Khong hoi gi, chay lai duoc.
REM Tu cai: SQL Server 2025 Express, Git, Grafana, chuong trinh MES, khoi phuc du lieu tu may cu.
REM Ket qua: C:\InjectionMES\KetQua\CaiServerMoi_ketqua.txt
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
if not exist "%~dp0InjectionMES\Scripts\CaiServerMoi.ps1" (
  echo Thieu thu muc InjectionMES canh file nay - chep NGUYEN thu muc goi tu may cu.
  pause
  exit /b 1
)
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0InjectionMES\Scripts\CaiServerMoi.ps1" -Goi "%~dp0."
pause
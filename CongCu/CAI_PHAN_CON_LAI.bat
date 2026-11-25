@echo off
REM Cai Git + Grafana va kiem tra RAID o D: sau khi chuyen may. Ket qua: KetQua\CaiPhanConLai_ketqua.txt
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\Scripts\CaiPhanConLai.ps1"
pause

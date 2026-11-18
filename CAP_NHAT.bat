@echo off
REM CAP NHAT TU DONG InjectionMES - chay 1 lan la xong:
REM   1. keo ban moi tu GitHub (an toan: khong ghi de chuong trinh dang chay, giu file nhat ky)
REM   2. cai LAN LUOT moi goi moi trong C:\InjectionMES\CapNhat\
REM Chuot phai -> Run as administrator.   "CAP_NHAT.bat nogit" = bo qua buoc keo GitHub.
net session >nul 2>&1
if %errorlevel% neq 0 (
  if "%~1"=="" (powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs") else (powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -ArgumentList '%~1' -Verb RunAs")
  exit /b
)
REM Ca khoi ( ... ) duoi day duoc doc 1 lan: buoc 1 co cap nhat chinh file nay cung khong sao.
(
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Scripts\CapNhatTatCa.ps1" %1
  echo.
  echo Xong - bao Claude doc C:\InjectionMES\KetQua\CapNhat_TatCa_ketqua.txt
  pause
  exit /b
)

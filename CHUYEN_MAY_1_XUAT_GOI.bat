@echo off
REM CHUYEN MAY CHU - BUOC 1 (chay tren MAY CU): xuat goi gom chuong trinh + phan mem + du lieu.
REM Hoi: noi luu goi (USB / o mang), chuyen chinh thuc (dung MES may cu) hay thu.
REM Buoc 2: chep NGUYEN thu muc goi sang may moi -> chuot phai CAI_DAT_SERVER_MOI.bat -> Run as administrator.
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Scripts\XuatChuyenMay.ps1" %*
pause
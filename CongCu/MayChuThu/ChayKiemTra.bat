@echo off
chcp 65001 >nul
REM Kiem tra giao dien tren MAY CHU THU (MES_THU, cong 8099) – khong dung toi ban that.
REM Bat/dong bo may chu thu roi chay KiemTra.mjs. Tham so them chuyen thang cho KiemTra.mjs, vd:
REM   ChayKiemTra.bat --trang=oee,users --co=375x812 --anh
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0MayChuThu.ps1" DongBo
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0MayChuThu.ps1" TrangThai | findstr /C:"HTTP 200" >nul || powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0MayChuThu.ps1" Bat
if errorlevel 1 exit /b 2
node "%~dp0KiemTra.mjs" %*
exit /b %errorlevel%

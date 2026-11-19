@echo off
REM QUET HE THONG (CHI DOC, khong sua gi) - tien trinh, dich vu, khoi dong, tac vu, ung dung, SQL, IIS, cong, chu ky so
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\..\Scripts\LuuTru\QuetHeThong.ps1"
echo.
echo Xong - ket qua: C:\InjectionMES\KetQua\QuetHeThong_ketqua.txt - bao Claude "da quet xong"
pause

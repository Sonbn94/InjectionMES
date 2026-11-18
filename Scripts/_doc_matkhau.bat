@echo off
REM Doc MatKhau.txt (thu muc goc InjectionMES) -> bien MK_COLLECTOR, MK_APP, MK_GRAFANA va kiem tra hop le.
REM Dung trong script khac:   call "%~dp0_doc_matkhau.bat" || (pause & exit /b 1)
set "MK_FILE=%~dp0..\MatKhau.txt"
if not exist "%MK_FILE%" (echo [LOI] Khong tim thay file mat khau: %MK_FILE% & exit /b 1)
set "MK_COLLECTOR="
set "MK_APP="
set "MK_GRAFANA="
for /f "usebackq eol=# tokens=1,* delims== " %%a in ("%MK_FILE%") do set "MK_%%a=%%b"
for %%v in (COLLECTOR APP GRAFANA) do (
  call :check %%v || exit /b 1
)
echo Da doc mat khau tu %MK_FILE%
exit /b 0

:check
call set "MK_V=%%MK_%1%%"
if not defined MK_V (echo [LOI] MatKhau.txt thieu dong %1=... & exit /b 1)
powershell -NoProfile -Command "exit [int](-not ($env:MK_V -cmatch '^[A-Za-z0-9@#_.\-]{8,64}$'))"
if errorlevel 1 (
  echo [LOI] Mat khau dong %1 trong MatKhau.txt khong hop le.
  echo       Chi dung chu khong dau, so va @ # _ . -   dai 8-64 ky tu, khong co dau cach.
  set "MK_V="
  exit /b 1
)
set "MK_V="
exit /b 0

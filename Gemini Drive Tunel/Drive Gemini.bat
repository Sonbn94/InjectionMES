@echo off
chcp 65001 >nul
cd /d C:\InjectionMES

set "INBOX="
if exist "E:\My Drive\InjectionMES_Inbox" set "INBOX=E:\My Drive\InjectionMES_Inbox"
if exist "E:\Drive của tôi\InjectionMES_Inbox" set "INBOX=E:\Drive của tôi\InjectionMES_Inbox"

if "%INBOX%"=="" (
  echo [LOI] Khong tim thay thu muc InjectionMES_Inbox tren o E:
  echo Hay kiem tra lai Google Drive Desktop hoac doi chu o dia trong file .bat.
  pause
  exit /b 1
)

if not exist "%INBOX%\DaApDung" mkdir "%INBOX%\DaApDung"

set "FOUND=0"
for %%F in ("%INBOX%\*.patch") do (
  set "FOUND=1"
  echo ========================================
  echo Dang kiem tra: %%~nxF
  git apply --check "%%F"
  if errorlevel 1 (
    echo [LOI] Patch xung dot voi code hien tai, KHONG ap dung: %%~nxF
  ) else (
    git apply "%%F"
    move /Y "%%F" "%INBOX%\DaApDung\" >nul
    echo [OK] Da ap dung xong: %%~nxF
  )
)

if "%FOUND%"=="0" (
  echo Khong co file .patch nao moi trong %INBOX%.
) else (
  echo.
  echo --- Cac file da thay doi ---
  git status -s
  git diff --stat
)
echo.
pause
@echo off
REM Tao / nang cap database MES tren SQL Server Express (chay voi quyen Administrator).
REM Chay cac file trong THU_TU_CAI_DAT.txt co pham vi "*" (chay lai nhieu lan khong sao).
REM Mat khau cac tai khoan SQL lay tu file MatKhau.txt (thu muc goc InjectionMES). Instance + sqlcmd: Scripts\_sql.bat
REM Cai may chu moi day du (DB + dich vu + HTTPS + sao luu): dung CAI_DAT_MAY_CHU_MOI.bat o thu muc goc.
call "%~dp0..\Scripts\_sql.bat"
cd /d %~dp0
call "%~dp0..\Scripts\_doc_matkhau.bat" || (pause & exit /b 1)
for /f "usebackq eol=# tokens=1,2" %%a in ("%~dp0THU_TU_CAI_DAT.txt") do (
  if "%%b"=="*" (
    echo === %%a ===
    "%SQLCMD%" %SQLOPT% -S %SQLSERVER% -E -b -f 65001 -i %%a -v MK_COLLECTOR="%MK_COLLECTOR%" MK_APP="%MK_APP%" MK_GRAFANA="%MK_GRAFANA%"
    if errorlevel 1 (echo LOI khi chay %%a & pause & exit /b 1)
  )
)
echo.
echo Xong. Database MES da san sang (nap danh sach khuon cua xuong: chay them 11_DanhSachKhuon.sql va 22_NapMaTaiSan.sql).
pause
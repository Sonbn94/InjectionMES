@echo off
REM Tao database MES tren SQL Server Express (chay voi quyen Administrator)
REM Mat khau cac tai khoan SQL lay tu file MatKhau.txt (thu muc goc InjectionMES).
REM Instance + duong dan sqlcmd: Scripts\_sql.bat
call "%~dp0..\Scripts\_sql.bat"
cd /d %~dp0
call "%~dp0..\Scripts\_doc_matkhau.bat" || (pause & exit /b 1)
for %%f in (01_Schema.sql 02_Oee_Views.sql 03_SeedData.sql 04_Users.sql 05_Upgrade_v2.sql 06_Update_FanucConfig.sql 07_FloorMap.sql 08_MoldItem.sql 09_MoldMount.sql 12_MoldCondition.sql 14_TrucVit_DiaChiMoi.sql) do (
  echo === %%f ===
  "%SQLCMD%" %SQLOPT% -S %SQLSERVER% -E -b -f 65001 -i %%f -v MK_COLLECTOR="%MK_COLLECTOR%" MK_APP="%MK_APP%" MK_GRAFANA="%MK_GRAFANA%"
  if errorlevel 1 (echo LOI khi chay %%f & pause & exit /b 1)
)
echo.
echo Xong. Database MES da san sang.
pause

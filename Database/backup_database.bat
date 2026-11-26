@echo off
REM Sao luu database MES ra o cung rieng, giu 30 ban gan nhat.
REM Dat lich chay moi dem bang CongCu\CAI_SAO_LUU.bat (Scripts\CaiSaoLuu.ps1)
call "%~dp0..\Scripts\_sql.bat"
REM O luu = o cung CO DINH (E: -> D: -> o khac -> C:), khong dung USB (Scripts\OLuuTru.ps1)
set DATADRV=C:
for /f %%d in ('powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\Scripts\OLuuTru.ps1"') do set DATADRV=%%d
set BACKUPDIR=%DATADRV%\MES_Backup
if not exist "%BACKUPDIR%" mkdir "%BACKUPDIR%"
for /f %%i in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd_HHmm"') do set TS=%%i
"%SQLCMD%" %SQLOPT% -S %SQLSERVER% -E -b -Q "BACKUP DATABASE MES TO DISK = N'%BACKUPDIR%\MES_%TS%.bak' WITH INIT, COMPRESSION, CHECKSUM"
if errorlevel 1 (
  REM Ban Express cu khong ho tro COMPRESSION -> thu lai khong nen
  "%SQLCMD%" %SQLOPT% -S %SQLSERVER% -E -b -Q "BACKUP DATABASE MES TO DISK = N'%BACKUPDIR%\MES_%TS%.bak' WITH INIT, CHECKSUM"
)
REM Xoa ban sao luu cu hon 30 ngay
forfiles /p "%BACKUPDIR%" /m MES_*.bak /d -30 /c "cmd /c del @path" 2>nul
REM Xoa du lieu cu theo Cai dat he thong tren web (He thong -> Cai dat he thong -> Luu tru du lieu; SQL 42)
"%SQLCMD%" %SQLOPT% -S %SQLSERVER% -E -d MES -Q "EXEC dbo.usp_PurgeOldData"

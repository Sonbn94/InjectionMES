@echo off
REM Sao luu database MES ra o cung rieng, giu 30 ban gan nhat.
REM Dat lich chay moi dem bang CongCu\CAI_SAO_LUU.bat (Scripts\CaiSaoLuu.ps1)
call "%~dp0..\Scripts\_sql.bat"
set BACKUPDIR=E:\MES_Backup
REM May chu khong co o E: (24/11/2026) -> C:\MES_Backup
if not exist E:\ set BACKUPDIR=C:\MES_Backup
if not exist "%BACKUPDIR%" mkdir "%BACKUPDIR%"
for /f %%i in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd_HHmm"') do set TS=%%i
"%SQLCMD%" %SQLOPT% -S %SQLSERVER% -E -b -Q "BACKUP DATABASE MES TO DISK = N'%BACKUPDIR%\MES_%TS%.bak' WITH INIT, COMPRESSION, CHECKSUM"
if errorlevel 1 (
  REM Ban Express cu khong ho tro COMPRESSION -> thu lai khong nen
  "%SQLCMD%" %SQLOPT% -S %SQLSERVER% -E -b -Q "BACKUP DATABASE MES TO DISK = N'%BACKUPDIR%\MES_%TS%.bak' WITH INIT, CHECKSUM"
)
REM Xoa ban sao luu cu hon 30 ngay
forfiles /p "%BACKUPDIR%" /m MES_*.bak /d -30 /c "cmd /c del @path" 2>nul
REM Xoa du lieu shot qua 2 nam (giu database duoi gioi han ban Express)
"%SQLCMD%" %SQLOPT% -S %SQLSERVER% -E -d MES -Q "EXEC dbo.usp_PurgeOldData @KeepShotDays = 730"

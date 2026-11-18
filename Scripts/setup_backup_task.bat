@echo off
REM Dat lich sao luu database MES luc 02:00 moi dem. Chay bang "Run as administrator".
REM Sua BACKUPDIR trong Database\backup_database.bat neu doi o dia (server ehs-pc-001 khong co o D:)
set BACKUPDIR=E:\MES_Backup
if not exist "%BACKUPDIR%" mkdir "%BACKUPDIR%"
REM Cho phep tai khoan dich vu SQL Server ghi vao thu muc sao luu
icacls "%BACKUPDIR%" /grant "NT Service\MSSQL$SQLEXPRESS01":(OI)(CI)M
schtasks /Create /TN "InjectionMES Backup" /TR "\"C:\InjectionMES\Database\backup_database.bat\"" /SC DAILY /ST 02:00 /RU SYSTEM /RL HIGHEST /F
echo.
echo Chay thu ngay: schtasks /Run /TN "InjectionMES Backup"
pause

@echo off
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0GuiKakaoLenServer.ps1" 2>>"%~dp0run.log"
exit /b %ERRORLEVEL%

@echo off
chcp 65001 >nul
REM Giao viec cho Gemini 4 Hydrogen chay nen - xem GiaoViec.py / README.md
set PYTHONUTF8=1
"C:\Tools\mcp-servers\.venv\Scripts\python.exe" "%~dp0GiaoViec.py" %*
exit /b %errorlevel%

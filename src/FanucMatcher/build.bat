@echo off
REM Build FanucMatcher (Release x86, .NET Framework 4.7) - can Visual Studio / Build Tools 2017+
cd /d %~dp0
set MSBUILD=
if exist "D:\DQS_DuLieu\VisualStudio\MSBuild\Current\Bin\MSBuild.exe" set MSBUILD=D:\DQS_DuLieu\VisualStudio\MSBuild\Current\Bin\MSBuild.exe
set VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
if "%MSBUILD%"=="" if exist "%VSWHERE%" for /f "usebackq tokens=*" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set MSBUILD=%%i
if "%MSBUILD%"=="" (echo Khong tim thay MSBuild.exe & pause & exit /b 1)
"%MSBUILD%" FanucMatcher.sln /p:Configuration=Release /p:Platform=x86 /m /v:minimal
if errorlevel 1 (pause & exit /b 1)
echo.
echo Xong: %~dp0bin\Release\FanucMatcher.exe
pause

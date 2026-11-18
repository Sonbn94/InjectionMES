@echo off
REM Build InjectionCollector + MesWeb (Release, .NET Framework 4.7). Can Visual Studio 2017+ hoac Build Tools.
cd /d %~dp0..
set VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
if not exist "%VSWHERE%" (echo Khong tim thay Visual Studio / Build Tools 2017+ & pause & exit /b 1)
for /f "usebackq tokens=*" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set MSBUILD=%%i
if "%MSBUILD%"=="" (echo Khong tim thay MSBuild.exe & pause & exit /b 1)
"%MSBUILD%" InjectionMES.sln /p:Configuration=Release /p:Platform=x86 /m /v:minimal
if errorlevel 1 (pause & exit /b 1)
echo.
echo Xong:
echo   bin\Release\Collector\InjectionCollector.exe   (dich vu thu thap)
echo   bin\Release\Web\MesWeb.exe + wwwroot           (dich vu web)
pause

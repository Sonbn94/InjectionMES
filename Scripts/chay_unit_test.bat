@echo off
chcp 65001 >nul
set "MSB=C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
if not exist "%MSB%" set "MSB=C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe"
if not exist "%MSB%" (
    echo Khong tim thay MSBuild.exe
    exit /b 1
)
"%MSB%" "%~dp0..\src\MesUnitTests\MesUnitTests.csproj" /p:Configuration=Release /p:Platform=x86 /m /v:minimal
if errorlevel 1 exit /b 1
"%~dp0..\bin\Release\Tests\MesUnitTests.exe"
exit /b %errorlevel%

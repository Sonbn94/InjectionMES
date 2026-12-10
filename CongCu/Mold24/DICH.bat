@echo off
rem Bien dich cong cu thu giao thuc FANUC MOLD 24i (C# 7.3, .NET Framework 4.8)
if not exist "%TEMP%\cc_mold24" mkdir "%TEMP%\cc_mold24"
"C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe" /nologo /langversion:7.3 /platform:anycpu /target:exe /out:"%TEMP%\cc_mold24\ThuMold24.exe" "%~dp0ThuMold24.cs"
if errorlevel 1 (
    echo [LOI] BUILD
    exit /b 1
)
echo [OK] BUILD
exit /b 0

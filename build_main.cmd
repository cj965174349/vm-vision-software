@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_main_log.txt"
echo ============ STEP 1 : VM.Start ============ > "%LOG%"
"%MSB%" "01Main\VM.Start\VM.Start.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
set RC1=%ERRORLEVEL%
echo RC1=%RC1% >> "%LOG%"

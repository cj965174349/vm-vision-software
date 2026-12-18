@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_tmp_log.txt"
set "OUT=%~dp0_tmpout"
if not exist "%OUT%" mkdir "%OUT%"
echo ============ Plugin.YoloCls -> _tmpout ============ > "%LOG%"
set "PLG="
for /d %%D in ("02Plugins\015*") do if exist "%%D\Plugin.YoloCls\Plugin.YoloCls.csproj" set "PLG=%%D\Plugin.YoloCls\Plugin.YoloCls.csproj"
if not defined PLG echo [ERROR] plugin csproj not found >> "%LOG%" & goto :done
"%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /p:OutputPath=!OUT! /m /v:m /nologo >> "%LOG%" 2>&1
echo RC=!ERRORLEVEL! >> "%LOG%"
:done

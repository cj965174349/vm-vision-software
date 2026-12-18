@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_log.txt"
echo ============ STEP 1 : VM.Start ============ > "%LOG%"
"%MSB%" "01Main\VM.Start\VM.Start.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
set RC1=%ERRORLEVEL%
echo. >> "%LOG%"
echo ============ STEP 2 : Plugin.YoloCls ============ >> "%LOG%"
set "PLG="
for /d %%D in ("02Plugins\015*") do if exist "%%D\Plugin.YoloCls\Plugin.YoloCls.csproj" set "PLG=%%D\Plugin.YoloCls\Plugin.YoloCls.csproj"
if not defined PLG goto :noplg
"%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
set RC2=!ERRORLEVEL!
goto :done
:noplg
echo [ERROR] plugin csproj not found >> "%LOG%"
set RC2=1
:done
echo RC1=%RC1% RC2=%RC2% >> "%LOG%"

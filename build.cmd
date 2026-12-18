@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"

set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_log.txt"

if not exist "%MSB%" goto :nomsb

echo ============================================================
echo  Step 1/2 : VM.Start       [main program, crash logging]
echo  Step 2/2 : Plugin.YoloCls
echo  Log file : build_log.txt
echo ============================================================
echo.

echo ============ STEP 1 : VM.Start ============ > "%LOG%"
"%MSB%" "01Main\VM.Start\VM.Start.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
set RC1=%ERRORLEVEL%

echo. >> "%LOG%"
echo ============ STEP 2 : Plugin.YoloCls ============ >> "%LOG%"
set "PLG="
for /d %%D in ("02Plugins\015*") do if exist "%%D\Plugin.YoloCls\Plugin.YoloCls.csproj" set "PLG=%%D\Plugin.YoloCls\Plugin.YoloCls.csproj"

if not defined PLG goto :noplg
echo Plugin project = !PLG! >> "%LOG%"
"%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
set RC2=!ERRORLEVEL!
goto :show

:noplg
echo [ERROR] Plugin.YoloCls.csproj not found under 02Plugins\015* >> "%LOG%"
set RC2=1

:show
type "%LOG%"
echo.
echo ============================================================
if "%RC1%"=="0" (echo  STEP 1  VM.Start        OK) else (echo  STEP 1  VM.Start        FAILED rc=%RC1%)
if "%RC2%"=="0" (echo  STEP 2  Plugin.YoloCls  OK) else (echo  STEP 2  Plugin.YoloCls  FAILED rc=%RC2%)
echo ============================================================
echo  Full log: build_log.txt   - send this file if it failed
echo ============================================================
pause
exit /b 0

:nomsb
echo [ERROR] MS Build not found:
echo   %MSB%
pause
exit /b 1

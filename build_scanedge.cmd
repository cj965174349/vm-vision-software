@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_scanedge_log.txt"

echo ===== STEP1 Plugin.ScanEdge ===== > "%LOG%"
set "PLG="
for /d %%D in ("02Plugins\002*") do if exist "%%D\Plugin.ScanEdge\Plugin.ScanEdge.csproj" set "PLG=%%D\Plugin.ScanEdge\Plugin.ScanEdge.csproj"
echo PROJECT=!PLG! >> "%LOG%"
if not exist "!PLG!" (
  echo PROJECT NOT FOUND >> "%LOG%"
  echo PROJECT NOT FOUND
  exit /b 1
)
"%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
set RC1=%ERRORLEVEL%

echo. >> "%LOG%"
echo RC1=!RC1! >> "%LOG%"
echo RC1=!RC1!

@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_loadsolution_log.txt"

echo ===== Plugin.LoadSolution ===== > "%LOG%"
set "PLG="
for /d %%D in ("02Plugins\007*") do if exist "%%D\Plugin.LoadSolution\Plugin.LoadSolution.csproj" set "PLG=%%D\Plugin.LoadSolution\Plugin.LoadSolution.csproj"
echo PROJECT=!PLG! >> "%LOG%"
if not exist "!PLG!" (
  echo PROJECT NOT FOUND >> "%LOG%"
  echo PROJECT NOT FOUND
  exit /b 1
)
"%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
set RC=%ERRORLEVEL%
echo RC=%RC% >> "%LOG%"
echo RC=%RC%

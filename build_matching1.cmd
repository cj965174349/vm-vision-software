@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_matching1_log.txt"

echo ===== Plugin.Matching1 ===== > "%LOG%"
set "PLG="
for /d %%D in ("02Plugins\002*") do if exist "%%D\Plugin.Matching1\Plugin.Matching1.csproj" set "PLG=%%D\Plugin.Matching1\Plugin.Matching1.csproj"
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

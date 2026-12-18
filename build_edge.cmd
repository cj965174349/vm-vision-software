@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_edge_log.txt"
set "PLG="
for /d %%D in ("02Plugins\009*") do if exist "%%D\Plugin.Edge\Plugin.Edge.csproj" set "PLG=%%D\Plugin.Edge\Plugin.Edge.csproj"

echo ===== Plugin.Edge Build ===== > "%LOG%"
if not exist "!PLG!" (
  echo PROJECT NOT FOUND >> "%LOG%"
  echo NOTFOUND
  goto :eof
)
echo PROJECT=!PLG! >> "%LOG%"

"%MSB%" "!PLG!" /t:Build /p:Configuration=Debug /p:Platform=AnyCPU /p:OutputPath=..\..\_edge_tmp /m:1 /v:m /nologo >> "%LOG%" 2>&1
set "RC=!ERRORLEVEL!"
echo. >> "%LOG%"
echo RC=!RC! >> "%LOG%"
echo RC=!RC!
if exist "02Plugins\_edge_tmp\Plugin.Edge.dll" (
  echo DLL OK
) else (
  echo DLL MISSING
)

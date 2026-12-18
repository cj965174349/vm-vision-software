@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_yolocls_tmp_log.txt"
set "PLG="
for /d %%D in ("02Plugins\015*") do if exist "%%D\Plugin.YoloCls\Plugin.YoloCls.csproj" set "PLG=%%D\Plugin.YoloCls\Plugin.YoloCls.csproj"
echo ===== Plugin.YoloCls (tmp out) ===== > "%LOG%"
if not exist "!PLG!" (
  echo PROJECT NOT FOUND >> "%LOG%"
  echo NOTFOUND
  goto :eof
)
"%MSB%" "!PLG!" /t:Build /p:Configuration=Debug /p:Platform=AnyCPU /p:OutputPath=..\..\_yolocls_tmp /m:1 /v:m /nologo >> "%LOG%" 2>&1
set "RC=!ERRORLEVEL!"
echo RC=!RC! >> "%LOG%"
echo RC=!RC!
if exist "02Plugins\_yolocls_tmp\Plugin.YoloCls.dll" ( echo DLL OK ) else ( echo DLL MISSING )

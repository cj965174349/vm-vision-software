@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_saveimg_tmp_log.txt"
set "PLG="
for /d %%D in ("02Plugins\001*") do if exist "%%D\Plugin.SaveImage\Plugin.SaveImage.csproj" set "PLG=%%D\Plugin.SaveImage\Plugin.SaveImage.csproj"
echo ===== Plugin.SaveImage (tmp out) ===== > "%LOG%"
if not exist "!PLG!" (
  echo PROJECT NOT FOUND >> "%LOG%"
  echo NOTFOUND
  goto :eof
)
"%MSB%" "!PLG!" /t:Build /p:Configuration=Debug /p:Platform=AnyCPU /p:OutputPath=..\..\_save_tmp /m:1 /v:m /nologo >> "%LOG%" 2>&1
set "RC=!ERRORLEVEL!"
echo RC=!RC! >> "%LOG%"
echo RC=!RC!
if exist "02Plugins\_save_tmp\Plugin.SaveImage.dll" ( echo DLL OK ) else ( echo DLL MISSING )

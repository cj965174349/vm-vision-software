@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_saveimg_log.txt"
echo ===== Plugin.SaveImage ===== > "%LOG%"
set "PLG="
for /d %%D in ("02Plugins\001*") do if exist "%%D\Plugin.SaveImage\Plugin.SaveImage.csproj" set "PLG=%%D\Plugin.SaveImage\Plugin.SaveImage.csproj"
"%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
echo RC=!ERRORLEVEL! >> "%LOG%"
echo RC=!ERRORLEVEL!

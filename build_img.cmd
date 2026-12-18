@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_img_log.txt"
echo ============ STEP 1 : Plugin.GrabImage ============ > "%LOG%"
set "PLG="
for /d %%D in ("02Plugins\001*") do if exist "%%D\Plugin.GrabImage\Plugin.GrabImage.csproj" set "PLG=%%D\Plugin.GrabImage\Plugin.GrabImage.csproj"
if not defined PLG goto :noplg
"%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
set RC1=%ERRORLEVEL%
echo. >> "%LOG%"
echo ============ STEP 2 : Plugin.SaveImage ============ >> "%LOG%"
set "PLG2="
for /d %%D in ("02Plugins\001*") do if exist "%%D\Plugin.SaveImage\Plugin.SaveImage.csproj" set "PLG2=%%D\Plugin.SaveImage\Plugin.SaveImage.csproj"
if not defined PLG2 goto :noplg
"%MSB%" "!PLG2!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
set RC2=%ERRORLEVEL%
echo RC1=%RC1% RC2=%RC2% >> "%LOG%"
goto :done
:noplg
echo [ERROR] plugin csproj not found >> "%LOG%"
:done

@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_grab_log.txt"
set "PLG="
for /d %%D in ("02Plugins\001*") do if exist "%%D\Plugin.GrabImage\Plugin.GrabImage.csproj" set "PLG=%%D\Plugin.GrabImage\Plugin.GrabImage.csproj"
if not defined PLG goto :noplg
echo Plugin project = !PLG! > "%LOG%"
"%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
echo RC=%ERRORLEVEL% >> "%LOG%"
goto :done
:noplg
echo [ERROR] Plugin.GrabImage.csproj not found > "%LOG%"
:done

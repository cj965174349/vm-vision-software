@echo off
setlocal
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_hik_log.txt"
echo ============ Plugin.CameraHikVision ============ > "%LOG%"
"%MSB%" "04Camera\Plugin.CameraHikVision\Plugin.CameraHikVision.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
set RC=%ERRORLEVEL%
echo RC=%RC% >> "%LOG%"

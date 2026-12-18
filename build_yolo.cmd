@echo off
setlocal
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_yolo_log.txt"
echo ============ YoloOnnx ============ > "%LOG%"
"%MSB%" "03ThirdPartyDll\YoloOnnx\YoloOnnx.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
echo RC=%ERRORLEVEL% >> "%LOG%"

@echo off
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
"%MSB%" "01Main\VM.Start\VM.Start.csproj" /t:Build /p:Configuration=Debug /p:Platform=AnyCPU /p:BuildProjectReferences=false /m /v:m /nologo > build_check_log.txt 2>&1
echo RC=%ERRORLEVEL% >> build_check_log.txt

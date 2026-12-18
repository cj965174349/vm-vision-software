@echo off
setlocal
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_roihandle_log.txt"
echo ===== STEP1 VM.Halcon ===== > "%LOG%"
"%MSB%" "03ThirdPartyDll\VM.Halcon\VM.Halcon.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
set RC1=%ERRORLEVEL%
echo. >> "%LOG%"
echo ===== STEP2 VM.Start ===== >> "%LOG%"
"%MSB%" "01Main\VM.Start\VM.Start.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /p:BuildProjectReferences=false /m:1 /v:m /nologo >> "%LOG%" 2>&1
set RC2=%ERRORLEVEL%
echo. >> "%LOG%"
echo RC1=%RC1% RC2=%RC2% >> "%LOG%"
echo RC1=%RC1% RC2=%RC2%

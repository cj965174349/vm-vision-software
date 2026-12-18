@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_roifix_log.txt"
echo ===== STEP1 VM.Halcon ===== > "%LOG%"
"%MSB%" "03ThirdPartyDll\VM.Halcon\VM.Halcon.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
set RC1=%ERRORLEVEL%

echo. >> "%LOG%"
echo ===== STEP2 Plugin.GrabImage ===== >> "%LOG%"
set "PLG="
for /d %%D in ("02Plugins\001*") do if exist "%%D\Plugin.GrabImage\Plugin.GrabImage.csproj" set "PLG=%%D\Plugin.GrabImage\Plugin.GrabImage.csproj"
"%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
set RC2=%ERRORLEVEL%

echo. >> "%LOG%"
echo ===== STEP3 Plugin.Blob ===== >> "%LOG%"
set "PLG2="
for /d %%D in ("02Plugins\001*") do if exist "%%D\Plugin.Blob\Plugin.Blob.csproj" set "PLG2=%%D\Plugin.Blob\Plugin.Blob.csproj"
"%MSB%" "!PLG2!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
set RC3=%ERRORLEVEL%

echo. >> "%LOG%"
echo RC1=!RC1! RC2=!RC2! RC3=!RC3! >> "%LOG%"
echo RC1=!RC1! RC2=!RC2! RC3=!RC3!

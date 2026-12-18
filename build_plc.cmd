@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_plc_log.txt"
echo ===== PLC: VM.Start + Plugin.PLCRead + Plugin.PLCWrite ===== > "%LOG%"

"%MSB%" "01Main\VM.Start\VM.Start.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
set RC1=!ERRORLEVEL!
echo RC_VMSTART=!RC1! >> "%LOG%"
echo RC_VMSTART=!RC1!

for /d %%D in ("02Plugins\010*") do call :BUILD "%%~fD"
echo DONE >> "%LOG%"
echo DONE
exit /b 0

:BUILD
set "DIR=%~1"
if exist "%DIR%\Plugin.PLCRead\Plugin.PLCRead.csproj" (
  "%MSB%" "%DIR%\Plugin.PLCRead\Plugin.PLCRead.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
  echo RC_READ=!ERRORLEVEL! >> "%LOG%"
  echo RC_READ=!ERRORLEVEL!
)
if exist "%DIR%\Plugin.PLCWrite\Plugin.PLCWrite.csproj" (
  "%MSB%" "%DIR%\Plugin.PLCWrite\Plugin.PLCWrite.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
  echo RC_WRITE=!ERRORLEVEL! >> "%LOG%"
  echo RC_WRITE=!ERRORLEVEL!
)
exit /b 0

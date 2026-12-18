@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_plc_tmp_log.txt"
echo ============ PLC plugins (tmp out) ============ > "%LOG%"
for %%N in (Plugin.PLCRead Plugin.PLCWrite) do (
  set "PLG="
  for /d %%D in ("02Plugins\010*") do if exist "%%D\%%N\%%N.csproj" set "PLG=%%D\%%N\%%N.csproj"
  if defined PLG (
    echo ---- %%N ---- >> "%LOG%"
    "%MSB%" "!PLG!" /t:Build /p:Configuration=Debug /p:Platform=AnyCPU /p:OutputPath=..\..\_plc_tmp\ /m:1 /v:m /nologo >> "%LOG%" 2>&1
    echo %%N RC=!ERRORLEVEL! >> "%LOG%"
  ) else (
    echo %%N PROJECT NOT FOUND >> "%LOG%"
  )
)

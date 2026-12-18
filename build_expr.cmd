@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_expr_log.txt"

echo ===== ExpressionView plugins ===== > "%LOG%"
set FAILCNT=0
for %%P in (Plugin.If Plugin.VarDefine Plugin.VarSet) do (
  set "PLG="
  for /d %%D in ("02Plugins\*") do if exist "%%D\%%P\%%P.csproj" set "PLG=%%D\%%P\%%P.csproj"
  echo. >> "%LOG%"
  echo ===== %%P >> "%LOG%"
  if not exist "!PLG!" (
    echo   PROJECT NOT FOUND >> "%LOG%"
    echo   NOTFOUND %%P
    set /a FAILCNT+=1
  ) else (
    "%MSB%" "!PLG!" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m:1 /v:m /nologo >> "%LOG%" 2>&1
    set "RC=!ERRORLEVEL!"
    if "!RC!"=="0" ( echo   OK %%P ) else ( echo   FAILED rc=!RC! %%P & set /a FAILCNT+=1 )
  )
)
echo.
echo FAILCNT=!FAILCNT!

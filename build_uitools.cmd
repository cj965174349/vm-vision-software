@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_uitools_log.txt"

echo ===== UI Resize Build ===== > "%LOG%"
set FAILCNT=0
set OKCNT=0

for %%P in (Plugin.Delay Plugin.MovePoint Plugin.SingleAxisMove Plugin.DiplayData Plugin.If Plugin.LoadSolution Plugin.RunProject Plugin.While Plugin.SystemTime Plugin.TableOutPut Plugin.QueueIn Plugin.QueueOut Plugin.StrFormat Plugin.VarDefine Plugin.VarSet Plugin.HKSetOutPut Plugin.ReceiveStr Plugin.SendStr Plugin.AssignmentStr) do (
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
    if "!RC!"=="0" (
      echo   OK >> "%LOG%"
      echo   OK %%P
      set /a OKCNT+=1
    ) else (
      echo   FAILED rc=!RC! >> "%LOG%"
      echo   FAILED rc=!RC! %%P
      set /a FAILCNT+=1
    )
  )
)

echo. >> "%LOG%"
echo OKCNT=!OKCNT! FAILCNT=!FAILCNT! >> "%LOG%"
echo OKCNT=!OKCNT! FAILCNT=!FAILCNT!

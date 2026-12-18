@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"

set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_paint_log.txt"
if not exist "%MSB%" goto :nomsb

echo ============ PAINT FIX PLUGINS ============ > "%LOG%"

call :build "02Plugins\001图像处理\Plugin.Blob\Plugin.Blob.csproj"
call :build "02Plugins\002检测识别\Plugin.Matching\Plugin.Matching.csproj"
call :build "02Plugins\002检测识别\Plugin.Matching1\Plugin.Matching1.csproj"
call :build "02Plugins\002检测识别\Plugin.ScanEdge\Plugin.ScanEdge.csproj"
call :build "02Plugins\002检测识别\Plugin.CreateROI\Plugin.CreateROI.csproj"

echo. >> "%LOG%"
echo ALL DONE >> "%LOG%"
type "%LOG%"
exit /b 0

:build
if not exist "%~1" (
  echo [SKIP] not found: %~1 >> "%LOG%"
  goto :eof
)
echo. >> "%LOG%"
echo ===== %~1 ===== >> "%LOG%"
"%MSB%" "%~1" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /v:m /nologo >> "%LOG%" 2>&1
echo RC=!ERRORLEVEL! >> "%LOG%"
goto :eof

:nomsb
echo [ERROR] MSBuild not found
exit /b 1

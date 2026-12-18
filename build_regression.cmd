@echo off
setlocal
cd /d "%~dp0"
set "MSB=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
set "LOG=%~dp0build_regression_log.txt"
echo ==== RegressionTool Build ==== > "%LOG%"
"%MSB%" "RegressionTool\RegressionTool.csproj" /t:Rebuild /p:Configuration=Debug /p:Platform=AnyCPU /m /v:m /nologo >> "%LOG%" 2>&1
echo RC=%ERRORLEVEL% >> "%LOG%"
exit /b %ERRORLEVEL%

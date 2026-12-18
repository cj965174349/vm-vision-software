@echo off
cd /d "%~dp0"
set "CSC=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
copy /y "..\00Exe\Apps.Communication.dll" . >nul
copy /y "..\00Exe\VM.Start.exe" . >nul
"%CSC%" /nologo /target:exe /out:plctest.exe /r:System.Core.dll /r:Apps.Communication.dll /r:VM.Start.exe Program.cs
if errorlevel 1 (
  echo COMPILE FAILED
  exit /b 1
)
plctest.exe

@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /warnaserror ^
  /out:"%~dp0HoldemCalculator.exe" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  "%~dp0Program.cs" "%~dp0PokerEngine.cs" "%~dp0MainForm.cs"
if %errorlevel% neq 0 (
  echo Build failed!
  pause
  exit /b %errorlevel%
)
echo Build succeeded: %~dp0HoldemCalculator.exe

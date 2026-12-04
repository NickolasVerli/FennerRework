@echo off
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
taskkill /im FennerControl.exe /f >nul 2>&1
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:FennerControl.exe /win32icon:fenner.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll src\Program.cs > build-log.txt 2>&1
if errorlevel 1 (
  echo ERRO >> build-log.txt
  type build-log.txt
  pause
  exit /b 1
)
echo OK >> build-log.txt
start "" "%~dp0FennerControl.exe"

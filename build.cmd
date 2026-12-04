@echo off
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\csc.exe" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
taskkill /im FennerControl.exe /f >nul 2>&1
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:FennerControl.exe /win32icon:fenner.ico ^
  /lib:"%FW%\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  /resource:src\Theme.xaml,FennerControl.Theme.xaml ^
  src\Core.cs src\Model.cs src\Ui.cs src\MainWindow.cs src\App.cs > build-log.txt 2>&1
if errorlevel 1 (
  echo ERRO >> build-log.txt
  type build-log.txt
  pause
  exit /b 1
)
echo OK >> build-log.txt
start "" "%~dp0FennerControl.exe"

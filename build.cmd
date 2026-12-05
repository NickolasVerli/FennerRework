@echo off
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\csc.exe" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
if not exist dist mkdir dist
taskkill /im FennerControl.exe /f >nul 2>&1
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:dist\FennerControl.exe /win32icon:fenner.ico ^
  /lib:"%FW%\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  /resource:src\Theme.xaml,FennerControl.Theme.xaml /resource:fenner.ico,FennerControl.fenner.ico ^
  src\AssemblyInfo.cs src\Core.cs src\Model.cs src\Ui.cs src\MainWindow.cs src\App.cs > build-log.txt 2>&1
if errorlevel 1 (
  echo ERRO >> build-log.txt
  type build-log.txt
  pause
  exit /b 1
)
echo OK >> build-log.txt
echo.
echo Executavel gerado em: %~dp0dist\FennerControl.exe
start "" "%~dp0dist\FennerControl.exe"

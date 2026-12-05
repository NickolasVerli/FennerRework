@echo off
setlocal
cd /d "%~dp0"
set SRC=%~dp0dist\FennerControl.exe
if not exist "%SRC%" (
  echo Nao encontrei dist\FennerControl.exe. Rode o build.cmd primeiro.
  pause
  exit /b 1
)
set DEST=%LOCALAPPDATA%\Programs\Fenner Control
taskkill /im FennerControl.exe /f >nul 2>&1
timeout /t 1 /nobreak >nul
if not exist "%DEST%" mkdir "%DEST%"
copy /y "%SRC%" "%DEST%\FennerControl.exe" >nul
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$w=New-Object -ComObject WScript.Shell;" ^
  "foreach($p in @([Environment]::GetFolderPath('Programs'),[Environment]::GetFolderPath('Desktop'))){" ^
  " $s=$w.CreateShortcut((Join-Path $p 'Fenner Control.lnk'));" ^
  " $s.TargetPath='%DEST%\FennerControl.exe'; $s.WorkingDirectory='%DEST%'; $s.Description='Gerenciador do mouse PCYES Fenner 8K'; $s.Save()}"
echo Fenner Control instalado em "%DEST%"
echo Atalhos criados no Menu Iniciar e na Area de Trabalho.
start "" "%DEST%\FennerControl.exe"

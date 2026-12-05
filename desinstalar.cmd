@echo off
setlocal
set DEST=%LOCALAPPDATA%\Programs\Fenner Control
taskkill /im FennerControl.exe /f >nul 2>&1
timeout /t 1 /nobreak >nul
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v FennerControl /f >nul 2>&1
powershell -NoProfile -Command ^
  "foreach($p in @([Environment]::GetFolderPath('Programs'),[Environment]::GetFolderPath('Desktop'))){ Remove-Item -LiteralPath (Join-Path $p 'Fenner Control.lnk') -ErrorAction SilentlyContinue }"
if exist "%DEST%" rmdir /s /q "%DEST%"
echo Fenner Control removido. Seus perfis continuam em %APPDATA%\FennerControl.
pause

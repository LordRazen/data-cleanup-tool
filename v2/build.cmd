@echo off
setlocal
rem UTF-8 console, otherwise German messages of MSBuild show broken umlauts.
for /f "tokens=2 delims=:." %%a in ('chcp') do set OLDCP=%%a
chcp 65001 >nul
rem Builds bin\PhotoSorter.exe with the MSBuild that ships with Windows. Nothing to install.
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "%~dp0PhotoSorter.csproj" /nologo /v:minimal /t:Rebuild /p:Configuration=Release /p:CopyRetryCount=1
set RESULT=%ERRORLEVEL%
rem Windows holds back every new exe for about 10 seconds at its first start. Done here, the user does not wait later.
if exist "%~dp0obj\Release\PhotoSorter.exe" "%~dp0obj\Release\PhotoSorter.exe" --check
rem Creates the shortcut with icon. It starts Start.cmd minimized, so that a newer build is still taken over.
set "APPDIR=%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$d=$env:APPDIR; $s=(New-Object -ComObject WScript.Shell).CreateShortcut($d+'Foto-Sortierer.lnk'); $s.TargetPath=$d+'Start.cmd'; $s.WorkingDirectory=$d; $s.IconLocation=$d+'src\App.ico,0'; $s.WindowStyle=7; $s.Description='Fotos und Videos sortieren'; $s.Save()"
chcp %OLDCP% >nul
exit /b %RESULT%

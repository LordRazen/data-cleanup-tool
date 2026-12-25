@echo off
setlocal
rem UTF-8 console, otherwise German messages of MSBuild show broken umlauts.
for /f "tokens=2 delims=:." %%a in ('chcp') do set OLDCP=%%a
chcp 65001 >nul
rem Builds bin\PhotoSorter.exe with the MSBuild that ships with Windows. Nothing to install.
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "%~dp0PhotoSorter.csproj" /nologo /v:minimal /t:Rebuild /p:Configuration=Release /p:CopyRetryCount=1
set RESULT=%ERRORLEVEL%
chcp %OLDCP% >nul
exit /b %RESULT%

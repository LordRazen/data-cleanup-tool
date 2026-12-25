@echo off
rem Starts the app. Builds it first if there is no exe yet.
if not exist "%~dp0bin\PhotoSorter.exe" call "%~dp0build.cmd"
rem Takes over a newer build that could not be copied while the app was open.
if exist "%~dp0obj\Release\PhotoSorter.exe" xcopy /D /Y /Q "%~dp0obj\Release\PhotoSorter.exe" "%~dp0bin\" >nul 2>&1
if not exist "%~dp0bin\PhotoSorter.exe" (
  echo Das Programm konnte nicht gebaut werden. Die Meldungen stehen oben.
  pause
  exit /b 1
)
echo Foto-Sortierer wird gestartet ...
echo Nach einer Aktualisierung kann das einmalig etwa 15 Sekunden dauern. Bitte nicht noch einmal starten.
start "" "%~dp0bin\PhotoSorter.exe" %*

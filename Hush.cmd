@echo off
setlocal
if not exist "%~dp0dist\Hush.exe" (
  echo Hush is not built. Follow the publish command in README.md.
  pause
  exit /b 1
)
cd /d "%~dp0"
start "" "%~dp0dist\Hush.exe"

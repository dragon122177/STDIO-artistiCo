@echo off
setlocal
cd /d "%~dp0"
if not exist ".venv\Scripts\python.exe" (
  echo Ejecuta Instalar-Editor.bat primero.
  pause
  exit /b 1
)
".venv\Scripts\python.exe" studio.py
set "RESULT=%ERRORLEVEL%"
if not "%RESULT%"=="0" pause
exit /b %RESULT%

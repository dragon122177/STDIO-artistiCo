@echo off
setlocal
cd /d "%~dp0"
if exist ".venv\Scripts\python.exe" (
  ".venv\Scripts\python.exe" -c "import sys,struct,tkinter; assert sys.version_info[:2] in ((3,12),(3,13)) and struct.calcsize('P')==8" >nul 2>&1
  if not errorlevel 1 goto existing
)
py -3.13 -c "import struct,tkinter; assert struct.calcsize('P')==8" >nul 2>&1
if not errorlevel 1 goto py313
py -3.12 -c "import struct,tkinter; assert struct.calcsize('P')==8" >nul 2>&1
if not errorlevel 1 goto py312
echo Python 3.13 o 3.12 de 64 bits con Tk no encontrado.
echo Instala una de esas versiones desde python.org.
set "RESULT=1"
goto finish
:existing
".venv\Scripts\python.exe" bootstrap.py %*
set "RESULT=%ERRORLEVEL%"
goto finish
:py313
py -3.13 bootstrap.py %*
set "RESULT=%ERRORLEVEL%"
goto finish
:py312
py -3.12 bootstrap.py %*
set "RESULT=%ERRORLEVEL%"
:finish
if /i "%~1"=="--check" exit /b %RESULT%
if not "%RESULT%"=="0" pause
exit /b %RESULT%

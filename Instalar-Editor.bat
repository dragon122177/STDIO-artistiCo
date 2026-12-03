@echo off
setlocal
cd /d "%~dp0"
if not exist ".venv\Scripts\python.exe" (
  py -3.12 -m venv .venv
  if errorlevel 1 goto fail
)
".venv\Scripts\python.exe" -m pip install --only-binary=:all: --no-binary=tpk-ar -r requirements.txt
if errorlevel 1 goto fail
".venv\Scripts\python.exe" preflight.py
if errorlevel 1 goto fail
echo Editor instalado. Abre Start-VH-Studio-Art.bat.
pause
exit /b 0
:fail
echo Error de instalacion. Instala Python 3.12 con Tk y revisa los mensajes anteriores.
pause
exit /b 1

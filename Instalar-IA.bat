@echo off
cd /d "%~dp0"
if not exist ".venv\Scripts\python.exe" (
  echo Run Instalar-Editor.bat first.
  pause
  exit /b 1
)
".venv\Scripts\python.exe" -m pip install --only-binary=:all: -r requirements-ai.txt
if errorlevel 1 (
  echo AI dependency installation failed.
  pause
  exit /b 1
)
".venv\Scripts\python.exe" -c "import onnxruntime, numpy; print(onnxruntime.__version__)"
set "RESULT=%ERRORLEVEL%"
pause
exit /b %RESULT%

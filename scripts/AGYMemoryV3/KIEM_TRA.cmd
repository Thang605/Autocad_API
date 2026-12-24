@echo off
setlocal
if not exist "%LOCALAPPDATA%\AGYMemoryV3\Save.ps1" (
  echo May nay chua cai AGYMemory V3.
  pause
  exit /b 1
)
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "%LOCALAPPDATA%\AGYMemoryV3\Save.ps1" -Mode Check
if exist "%LOCALAPPDATA%\AGYMemoryV3\LastStop.json" (
  type "%LOCALAPPDATA%\AGYMemoryV3\LastStop.json"
  echo.
) else (
  echo Chua co bao cao Stop. Mo lai du an va thu mot luot chat binh thuong.
)
pause

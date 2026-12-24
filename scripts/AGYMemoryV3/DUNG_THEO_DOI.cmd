@echo off
setlocal
if not exist "%LOCALAPPDATA%\AGYMemoryV3\WatchPilot\Watch.ps1" (
  echo May nay chua cai ban thu theo doi 3.1.
  pause
  exit /b 1
)
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "%LOCALAPPDATA%\AGYMemoryV3\WatchPilot\Watch.ps1" -Mode Stop
pause

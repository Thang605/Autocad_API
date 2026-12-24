@echo off
setlocal
if not exist "%LOCALAPPDATA%\AGYMemoryV3\Merge.ps1" (
  echo May nay chua cai AGYMemory V3. Xem README.md.
  pause
  exit /b 1
)
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "%LOCALAPPDATA%\AGYMemoryV3\Merge.ps1" -Open
set "rc=%errorlevel%"
pause
exit /b %rc%

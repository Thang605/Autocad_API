@echo off
setlocal
if exist "%LOCALAPPDATA%\AGYMemoryV3\WatchPilot\Watch.ps1" (
  echo AGYMemory 3.1 - Theo doi phien. Xem Running, Current va LastSaved.
  "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $r= & (Join-Path $env:LOCALAPPDATA 'AGYMemoryV3\WatchPilot\Watch.ps1') -Mode Check; $r | ConvertTo-Json -Depth 4"
  pause
  exit /b
)
if not exist "%LOCALAPPDATA%\AGYMemoryV3\Save.ps1" (
  echo May nay chua cai AGYMemory V3.
  pause
  exit /b 1
)
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "%LOCALAPPDATA%\AGYMemoryV3\Save.ps1" -Mode Check
if exist "%LOCALAPPDATA%\AGYMemoryV3\LastStop.json" (
  "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $r=Get-Content -LiteralPath (Join-Path $env:LOCALAPPDATA 'AGYMemoryV3\LastStop.json') -Encoding UTF8 -Raw | ConvertFrom-Json; $r | Select-Object LocalTime,Version,Status,Reason,HasProject,HasSession,Messages,Filtered,ReplyKept,File | Format-List; if(!$r.Version){'Bao cao cu: can mot luot chat moi de co ma ly do.'}"
  echo.
) else (
  echo Chua co bao cao Stop. Mo lai du an va thu mot luot chat binh thuong.
)
pause

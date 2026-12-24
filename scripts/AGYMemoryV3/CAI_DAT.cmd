@echo off
setlocal
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "%~dp0Install.ps1"
set "rc=%errorlevel%"
if not "%rc%"=="0" echo Chua cai duoc. Kiem tra AGYMemory V2 va thu muc du an tren may nay.
pause
exit /b %rc%

@echo off
setlocal
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "%~dp0Upgrade-V3.ps1" -CheckOnly
set "rc=%errorlevel%"
if not "%rc%"=="0" (
  echo Kiem tra nang cap that bai. Khong co thay doi nao.
  pause
  exit /b %rc%
)
echo.
echo Neu ket qua tren cho thay can nang cap, hay chay lai lenh nay trong phien Antigravity chinh cua du an.
choice /C YN /M "Tiep tuc nang cap bao toan ngay bay gio"
if errorlevel 2 exit /b 0
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "%~dp0Upgrade-V3.ps1"
set "rc=%errorlevel%"
pause
exit /b %rc%

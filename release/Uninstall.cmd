@echo off
setlocal
if not exist "%~dp0files\install.ps1" (
    echo Extract the whole zip first: right-click it and choose "Extract All". Then run Uninstall.cmd in the new folder.
    pause
    exit /b 1
)
rem PowerShell 7 sets this, and Windows PowerShell cannot use its modules.
set "PSModulePath="
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0files\install.ps1" -Uninstall %*
set "result=%errorlevel%"
echo.
pause
exit /b %result%

@echo off
setlocal
powershell.exe -NoProfile -File "%~dp0scripts\desktop.ps1" %*
if errorlevel 1 (
    echo Desktop command failed. See the error above.
    if "%~1"=="" pause
    exit /b 1
)
exit /b 0

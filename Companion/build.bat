@echo off
setlocal
cd /d "%~dp0" || exit /b 1
if "%~1"=="" (
    powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "%~dp0Build-Companion.ps1"
) else (
    powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "%~dp0Build-Companion.ps1" -OutputPath "%~1"
)
exit /b %ERRORLEVEL%

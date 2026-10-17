@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0backup_to_drive.ps1" %*
set "backupExitCode=%ERRORLEVEL%"
echo.
if "%backupExitCode%"=="0" (echo Backup completed successfully.) else (echo Backup failed. Check the log above.)
pause
exit /b %backupExitCode%

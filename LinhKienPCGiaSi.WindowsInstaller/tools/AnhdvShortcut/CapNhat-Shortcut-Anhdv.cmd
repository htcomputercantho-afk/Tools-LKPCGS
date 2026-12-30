@echo off
title Cap nhat Shortcut Tools LKPCGS len Desktop Anhdv Boot
>nul 2>&1 "%SYSTEMROOT%\system32\fltmc.exe"
if not errorlevel 1 goto :run
echo Dang yeu cau quyen Administrator...
powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
exit /b

:run
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0AnhdvShortcut\Update-AnhdvShortcut.ps1"
echo.
pause

@echo off
title Them Tools LKPCGS vao Menu Apps Anhdv Boot
>nul 2>&1 "%SYSTEMROOT%\system32\fltmc.exe"
if not errorlevel 1 goto :run
echo Dang yeu cau quyen Administrator...
powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
exit /b

:run
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0AnhdvMenu\Install-Menu.ps1"
echo.
pause

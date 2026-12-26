@echo off
title AstLibra Watcher (20x)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0watcher.ps1" -Multiplier 20
echo.
pause

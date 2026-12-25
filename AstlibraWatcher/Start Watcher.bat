@echo off
title AstLibra Watcher (read-only)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0watcher.ps1"
echo.
pause

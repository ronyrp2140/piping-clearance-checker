@echo off
title Clearance Checker 1.1.0.0
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"
if errorlevel 1 exit /b 1
pause

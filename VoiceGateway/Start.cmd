@echo off
setlocal
set "DISTRO="
if defined DISTRO (
  wsl.exe -d "%DISTRO%" --cd "%~dp0." --exec /usr/bin/python3 ./gateway.py start
) else (
  wsl.exe --cd "%~dp0." --exec /usr/bin/python3 ./gateway.py start
)
if errorlevel 1 pause

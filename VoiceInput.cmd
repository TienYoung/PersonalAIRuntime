@echo off
cd /d "%~dp0"
dotnet build Desktop\VoiceInput.csproj -c Release --nologo
if errorlevel 1 (
  pause
  exit /b 1
)
start "" "Desktop\bin\Release\net10.0-windows\VoiceInput.exe"

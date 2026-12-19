@echo off
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET SDK not found. Install the .NET 8 SDK:
  echo   winget install Microsoft.DotNet.SDK.8
  echo or download it from https://dotnet.microsoft.com/download/dotnet/8.0
  pause
  exit /b 1
)

echo Building Devil's Advocate...
dotnet publish DevilsAdvocate.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish > build.log 2>&1
if errorlevel 1 (
  type build.log
  echo.
  echo BUILD FAILED. The full output is in build.log.
  pause
  exit /b 1
)

echo.
echo Built: %~dp0publish\DevilsAdvocate.exe
echo Starting it now. Ctrl+Shift+F9 shows or hides it, Ctrl+Shift+F10 quits.
start "" "%~dp0publish\DevilsAdvocate.exe"

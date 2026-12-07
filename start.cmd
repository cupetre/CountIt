@echo off
title Pantry start
rem Starts Pantry for this laptop and your phone. Close the window named "Pantry" to stop it.
cd /d "%~dp0"

docker info >nul 2>&1 && goto ready
echo Starting Docker Desktop. This can take a minute...
start "" "%ProgramFiles%\Docker\Docker\Docker Desktop.exe"
:wait
ping -n 4 127.0.0.1 >nul
docker info >nul 2>&1 || goto wait

:ready
docker compose -f docker-compose.dev.yml up -d --wait
echo.
echo Building the app. This takes about half a minute...
call npm run build --prefix web >nul
if errorlevel 1 (
  echo The app didn't build. Run "npm run build --prefix web" to see why.
  pause
  exit /b 1
)
start "Pantry" /min cmd /k dotnet run --project api\src\Pantry.Api -- --urls "http://localhost:5080;https://0.0.0.0:4443"

:up
ping -n 3 127.0.0.1 >nul
curl -s -o nul http://localhost:5080/api/health || goto up
start "" http://localhost:5080
call "%~dp0phone.cmd"

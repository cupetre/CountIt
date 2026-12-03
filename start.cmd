@echo off
rem Starts Pantry: database, API and web app. Close the two windows it opens to stop.
cd /d "%~dp0"

docker info >nul 2>&1 && goto ready
echo Starting Docker Desktop. This can take a minute...
start "" "%ProgramFiles%\Docker\Docker\Docker Desktop.exe"
:wait
ping -n 4 127.0.0.1 >nul
docker info >nul 2>&1 || goto wait

:ready
docker compose -f docker-compose.dev.yml up -d --wait
start "Pantry API" /min cmd /k dotnet run --project api\src\Pantry.Api
start "Pantry web" /min cmd /k npm start --prefix web -- --open

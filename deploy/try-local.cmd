@echo off
rem Runs the live version of Pantry on this laptop, exactly as it would run on a server.
rem It has its own empty database, separate from the one start.cmd uses. Stop it with: docker compose -p pantry-local down
cd /d "%~dp0"
if exist local.env goto run
set /p OWNER=Your email, the only one allowed to create the account: 
powershell -NoProfile -Command "$pw = -join ((48..57) + (97..122) | Get-Random -Count 32 | ForEach-Object { [char]$_ }); \"DOMAIN=localhost`nOWNER_EMAIL=%OWNER%`nPOSTGRES_PASSWORD=$pw`nHTTP_PORT=8088`nHTTPS_PORT=8443`nPANTRY_IMAGE=pantry-local:latest\" | Set-Content local.env -Encoding ascii"
:run
echo Building and starting. The first time takes a few minutes...
docker compose --env-file local.env -p pantry-local up -d --build
echo.
echo Open https://localhost:8443 and create your account. The browser warns about the certificate, because
echo Caddy made it for "localhost". On a real server with a domain, Caddy gets a proper one by itself.
start "" https://localhost:8443
pause

@echo off
rem Opens Pantry to phones on the same Wi-Fi. Run start.cmd first. Close this window to stop.
cd /d "%~dp0web"
set IP=
for /f %%i in ('powershell -NoProfile -Command "(Get-NetIPConfiguration | Where-Object IPv4DefaultGateway | Select-Object -First 1).IPv4Address.IPAddress"') do set IP=%%i
if "%IP%"=="" echo No network found. Connect to your Wi-Fi first. & pause & exit /b 1
echo.
echo   On your phone, open:  https://%IP%:4443
echo.
echo   The browser warns about the certificate, because this laptop made it itself. Continue anyway.
echo   Use this only on a Wi-Fi network you trust.
echo.
npx ng serve --host 0.0.0.0 --port 4443 --ssl

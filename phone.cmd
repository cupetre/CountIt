@echo off
title Pantry phone
rem Opens Pantry to your phone, over Wi-Fi or a USB cable. Run start.cmd first. Close this window to stop.
cd /d "%~dp0web"
echo.
echo   On your phone, open the address for how it is connected:
echo.
powershell -NoProfile -Command "$n = Get-NetIPConfiguration | Where-Object IPv4DefaultGateway; if (-not $n) { '  No network found. Connect to Wi-Fi, or plug in your phone with USB tethering on.' }; foreach ($c in $n) { $how = if ($c.InterfaceDescription -match 'USB|NDIS') { 'USB cable' } else { $c.InterfaceAlias }; '  {0,-12} https://{1}:4443' -f ($how + ':'), $c.IPv4Address.IPAddress }"
echo.
echo   The browser warns about the certificate, because this laptop made it itself. Continue anyway.
echo   Use this only on a network you trust. Don't click inside this window: that pauses it.
echo.
npx ng serve --host 0.0.0.0 --port 4443 --ssl
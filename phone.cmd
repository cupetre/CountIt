@echo off
rem Shows the addresses to open Pantry on your phone. start.cmd runs this too.
echo.
echo   On this laptop:  http://localhost:5080
echo.
echo   On your phone, open the address for how it is connected:
powershell -NoProfile -Command "$n = Get-NetIPConfiguration | Where-Object IPv4DefaultGateway; if (-not $n) { '  No network found. Connect to Wi-Fi, or plug in your phone with USB tethering on.' }; foreach ($c in $n) { $how = if ($c.InterfaceDescription -match 'USB|NDIS') { 'USB cable' } else { $c.InterfaceAlias }; '  {0,-12} https://{1}:4443' -f ($how + ':'), $c.IPv4Address.IPAddress }"
echo.
echo   The phone warns about the certificate, because this laptop made it itself. Continue anyway.
echo   Use it only on a network you trust.
echo.
pause

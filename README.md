# Pantry

Scan grocery receipts, see what's in your fridge, freezer and pantry, and eat what expires first.

**Works now:** login, receipt scanning and review, barcode scanning, adding food by hand, inventory with expiry dates and
nutrition, weekly fridge check, and recipes from links, pasted text and screenshots.
**Next:** gym macros and meal logging, then recipe suggestions and shopping lists. See the
[plan](docs/superpowers/plans/2026-12-02-pantry.md).

## Run it

You need .NET 10, Node 24 and Docker Desktop. Install the web packages once:

```powershell
npm ci --prefix web
```

Then double-click `start.cmd`. It starts the database, builds the app and starts Pantry, which serves both this laptop
(http://localhost:5080) and your phone. It opens the app here and shows the phone addresses. To stop, close the
minimised window named "Pantry".

## On your phone

Connect your phone to the same Wi-Fi, or by USB cable with USB tethering on, and open the address `start.cmd` shows.
`phone.cmd` shows the addresses again. The first time, Windows asks to let Pantry through the firewall. Use it only on
a network you trust.

## For development

`npm start --prefix web` runs the web app with live reload at http://localhost:4200, next to the API.
## Product catalogue

Barcodes and name suggestions use our own copy of [Open Food Facts](https://openfoodfacts.org) (Open Database License):
products sold in Slovenia, Croatia and North Macedonia, at Lidl or Spar, or under their brands. Fill or update it with:

```powershell
dotnet run --project api/src/Pantry.Api -c Release -- import-catalogue
```

Plain foods such as bananas and rice come from USDA FoodData Central and are added by themselves when the API starts.

## Real receipts

Receipts are read by Claude when there is an Anthropic API key. It costs about a cent or two each. Without a key, your
phone reads clear digital receipts by itself, and the prices must add up before they are trusted. Photos of paper
receipts and recipe screenshots need the key. With a key, Claude Haiku also sorts pasted captions and recipe pages that
publish no recipe data, for a fraction of a cent each. Store it outside the repo and restart the API:

```powershell
dotnet user-secrets set "Claude:ApiKey" "your-key" --project api/src/Pantry.Api
```

## Going live

Everything needed is in `deploy/`: one image with the app, PostgreSQL, and Caddy for HTTPS.

**Try it on this laptop first:** double-click `deploy/try-local.cmd`. It runs the live version with its own empty
database at https://localhost:8443.

**On a server** (a small Hetzner Cloud server with Ubuntu is enough):

1. Point a domain or subdomain at the server's IP address.
2. On the server, install Docker, then copy `deploy/docker-compose.yml`, `deploy/Caddyfile` and `deploy/backup.sh` to
   `/opt/pantry`. Copy `deploy/.env.example` to `/opt/pantry/.env` and fill it in, with your domain and email.
3. Run `docker compose up -d` in `/opt/pantry`. Caddy gets the HTTPS certificate by itself.
4. Fill the product catalogue once: `docker compose run --rm app import-catalogue`.
5. Back up every night: `crontab -e`, then add `0 3 * * * /opt/pantry/backup.sh`.

Every push to `main` that passes the tests builds a new image on GitHub. To update the server by itself too, add the
repository secrets `SSH_HOST`, `SSH_USER` and `SSH_KEY`.

## Tests

```powershell
dotnet test api
```

```powershell
npm test --prefix web -- --watch=false
```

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

Then double-click `start.cmd`. It starts the database, the API and the web app, and opens http://localhost:4200.
To stop, close the two minimised command windows it opened.

## On your phone

With the app running, double-click `phone.cmd` and open the address it shows on a phone on the same Wi-Fi. Windows asks
once to allow Node.js through the firewall. Use it only on a network you trust, and close its window when you're done.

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
receipts and recipe screenshots need the key. Store it outside the repo and restart the API:

```powershell
dotnet user-secrets set "Claude:ApiKey" "your-key" --project api/src/Pantry.Api
```

## Tests

```powershell
dotnet test api
```

```powershell
npm test --prefix web -- --watch=false
```

# Pantry

Scan grocery receipts, see what's in your fridge, freezer and pantry, and eat what expires first.

**Works now:** login, receipt scanning and review, inventory with expiry dates, "Ate it", item details, weekly fridge check.
**Next:** gym macros and meal logging, then recipes and shopping lists. See the [plan](docs/superpowers/plans/2026-12-02-pantry.md).

## Run it

You need .NET 10, Node 24 and Docker Desktop. From this folder, with each of the last two in its own terminal:

```powershell
docker compose -f docker-compose.dev.yml up -d
```

```powershell
dotnet run --project api/src/Pantry.Api
```

```powershell
npm start --prefix web
```

Run `npm ci --prefix web` once first, then open http://localhost:4200 and create your account.

## Real receipts

Without an Anthropic API key, every upload is read as the same sample receipt. To read real ones, store a key outside
the repo and restart the API:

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

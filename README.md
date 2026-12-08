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

## Restaurant dishes

Dishes from places we eat at (in Koper, and Que Pasa's student menu in Ljubljana) and everyday dishes such as pad thai,
sushi or burek live in `api/src/Pantry.Api/Nutrition/restaurant-meals.json`: each cut down to its main ingredients for one
portion, with amounts guessed, and each with an English name. They are added as the owner's shared meals. Run it again
after changing the file: dishes from the list are updated, unless someone corrected them in the app. Someone's own meal
that happens to have a dish's name is never touched.

```powershell
dotnet run --project api/src/Pantry.Api -- import-meals
```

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

**On a Hetzner server:**

1. Make an SSH key on this laptop, if you don't have one: `ssh-keygen -t ed25519 -C hetzner` (press Enter three
   times). Show it with `Get-Content $env:USERPROFILE\.ssh\id_ed25519.pub` and paste that line into Hetzner under
   Security > SSH keys.
2. Create the server: Ubuntu 24.04, an x86 CX22 is plenty, pick your SSH key, and leave the rest.
3. Connect from this laptop: `ssh root@<server-ip>`. Then, on the server:

   ```sh
   curl -fsSL https://raw.githubusercontent.com/cupetre/CountIt/main/deploy/setup-server.sh -o setup.sh
   sh setup.sh you@example.com
   ```

   It installs Docker, opens only SSH and the web in the firewall, makes a random database password, sets up a
   nightly backup, and starts the app at `https://<server-ip-with-dashes>.sslip.io`. With a domain of your own, point
   it at the server's IP and add it after your email.
4. Open the address on your phone and create your account with the email you gave. Then More > Invite people.
5. For AI reading: `nano /opt/pantry/.env`, paste the key after `CLAUDE_API_KEY=`, save, and run
   `cd /opt/pantry && docker compose up -d`. Each person gets `CLAUDE_DAILY_LIMIT` readings a day (20 to start).
6. Optional, for scanning branded products: `cd /opt/pantry && docker compose run --rm app import-catalogue`.
7. Optional, for restaurant dishes in Meals: `cd /opt/pantry && docker compose run --rm app import-meals`. With the
   server updating itself (below), this runs on every update.

**Who sees what:** everyone shares one food list, and corrections to it are for everyone. Each person's pantry,
receipts, meals, recipes, profile and weight are their own.

Every push to `main` that passes the tests builds a new image on GitHub. To update the server by itself too, add the
repository secrets `SSH_HOST`, `SSH_USER` and `SSH_KEY`; it then also runs `import-meals`. Without them, update by hand
on the server: `cd /opt/pantry && docker compose pull && docker compose up -d`.

Setting it up, once:

1. On your computer, make a key only for this: `ssh-keygen -t ed25519 -f pantry-deploy -N '""' -C pantry-deploy`.
2. Let it in on the server: `type pantry-deploy.pub | ssh root@<server-ip> "cat >> ~/.ssh/authorized_keys"`.
3. On GitHub, Settings > Secrets and variables > Actions > New repository secret: `SSH_HOST` is the server's IP,
   `SSH_USER` is `root`, and `SSH_KEY` is the whole content of the file `pantry-deploy` (the one without `.pub`).
4. Delete `pantry-deploy` from your computer if you like; GitHub keeps its copy.

## Tests

```powershell
dotnet test api
```

```powershell
npm test --prefix web -- --watch=false
```

#!/bin/sh
# Sets up Pantry on a fresh Ubuntu server. Run it as root on the server:
#   curl -fsSL https://raw.githubusercontent.com/cupetre/CountIt/main/deploy/setup-server.sh -o setup.sh
#   sh setup.sh you@example.com [your.domain]
# Without a domain, the app gets the free address <server-ip>.sslip.io.
# To let people sign up right away:  INVITE_EMAILS="ana@example.com,bo@example.com" sh setup.sh you@example.com
set -eu

OWNER_EMAIL="${1:?Give your email: sh setup.sh you@example.com [your.domain]}"
IP="$(curl -fsS4 https://api.ipify.org)"
DOMAIN="${2:-$(echo "$IP" | tr . -).sslip.io}"
SOURCE=https://raw.githubusercontent.com/cupetre/CountIt/main/deploy
DIR=/opt/pantry

echo "== Updating the server and installing Docker"
apt-get update -q
DEBIAN_FRONTEND=noninteractive apt-get upgrade -yq
DEBIAN_FRONTEND=noninteractive apt-get install -yq unattended-upgrades ufw
command -v docker >/dev/null || curl -fsSL https://get.docker.com | sh

echo "== Firewall: only SSH and the web"
ufw allow OpenSSH
ufw allow 80/tcp
ufw allow 443/tcp
ufw --force enable

echo "== Pantry files in $DIR"
mkdir -p "$DIR"
cd "$DIR"
for f in docker-compose.yml Caddyfile backup.sh; do curl -fsSL "$SOURCE/$f" -o "$f"; done
chmod +x backup.sh

if [ ! -f .env ]; then
  cat > .env <<EOF
DOMAIN=$DOMAIN
OWNER_EMAIL=$OWNER_EMAIL
INVITE_EMAILS=${INVITE_EMAILS:-}
POSTGRES_PASSWORD=$(openssl rand -hex 24)
CLAUDE_API_KEY=
CLAUDE_DAILY_LIMIT=20
USDA_API_KEY=
PANTRY_IMAGE=ghcr.io/cupetre/pantry:latest
EOF
  chmod 600 .env
fi

echo "== Nightly backup at 03:00"
( crontab -l 2>/dev/null | grep -v pantry/backup.sh; echo "0 3 * * * $DIR/backup.sh" ) | crontab -

echo "== Starting Pantry"
docker compose pull
docker compose up -d

echo
echo "Done. Open https://$DOMAIN on your phone and create your account with $OWNER_EMAIL."
echo "To turn on AI reading: nano $DIR/.env, paste your key after CLAUDE_API_KEY=, then: cd $DIR && docker compose up -d"

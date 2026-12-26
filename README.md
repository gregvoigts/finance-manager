# Finance Manager

A self-hosted web app for one person that shows account balances and transactions from imported bank statements. The UI is German.

## No HTTPS

The app itself offers no HTTPS. Your login and financial data cross the home network unencrypted unless you put a reverse proxy with HTTPS in front of it. Do not expose the app to the internet.

## Installation

You need Docker with the Compose plugin on an x86 machine.

1. Create the configuration and set `POSTGRES_PASSWORD` in it:

   ```sh
   cp .env.example .env
   ```

2. Start the app:

   ```sh
   docker compose up -d --build
   ```

3. Open `http://<server>:8080`. To use another port, change `APP_PORT` in `.env`.

4. Set your name and password on the page that appears. Do this right away: the first visitor becomes the admin.

To update, get the new version of the code and repeat step 2. The app updates its database on startup.

All data is in the Docker volume `finance-manager_db-data` and survives replacing the containers. `docker compose down -v` deletes it. Only the app is reachable from the network; Postgres is not.

## Resetting the password

Run this in the directory with `compose.yaml` while the app is running, and enter the new password when asked:

```sh
docker compose exec app dotnet FinanceManager.dll reset-password
```

It also shows your user name and logs out all browsers.

## Backup and restore

The backup is a plain SQL dump of the database, made with `pg_dump` inside the `db` container.

**Warning:** A backup contains all financial data, the password hashes, the session signing keys (with them, someone can log in without a password), and the AI API key. The API key is stored unencrypted in the database. Keep backups where only you can read them, do not copy them to shared drives, and never commit them to the repository.

### Back up

Create the backup folder once, readable only by you:

```sh
mkdir -p ~/backups && chmod 700 ~/backups
```

Make a backup. Replace `/path/to/finance-manager` with the directory that contains `compose.yaml`:

```sh
cd /path/to/finance-manager
umask 077
docker compose exec -T db pg_dump -U postgres financemanager > ~/backups/finance-$(date +%F).sql.tmp && mv ~/backups/finance-$(date +%F).sql.tmp ~/backups/finance-$(date +%F).sql || { rm -f ~/backups/finance-$(date +%F).sql.tmp; false; }
```

The dump is written to a `.sql.tmp` file and renamed only when `pg_dump` succeeds. A failed dump leaves no backup behind. The file is readable only by you (`umask 077`).

To back up every night, add this line with `crontab -e`, at 03:30 in this example:

```cron
30 3 * * * cd /path/to/finance-manager && umask 077 && docker compose exec -T db pg_dump -U postgres financemanager > ~/backups/finance-$(date +\%F).sql.tmp && mv ~/backups/finance-$(date +\%F).sql.tmp ~/backups/finance-$(date +\%F).sql || { rm -f ~/backups/finance-$(date +\%F).sql.tmp; false; }
```

- Cron has no terminal, so `-T` is required.
- Cron treats `%` as a special character, so it must be written as `\%`.
- Cron runs with a minimal `PATH`. If `docker` is not found, use its full path, for example `/usr/bin/docker`. The user must be allowed to run Docker.
- Old backups are not deleted. Remove them yourself when you no longer need them.

### Restore

Restore only into an empty database. The app creates its tables when it starts, so it must stay stopped until the dump is loaded. The steps below delete the current database. Run them in the project directory:

```sh
cd /path/to/finance-manager
docker compose stop app
docker compose up -d --wait db
docker compose exec -T db dropdb -U postgres financemanager
docker compose exec -T db createdb -U postgres financemanager
docker compose exec -T db psql -v ON_ERROR_STOP=1 -U postgres financemanager < ~/backups/finance-2026-12-26.sql
docker compose up -d app
```

Use the name of your backup file in the `psql` command. `--wait` returns once the database accepts connections, which a new volume needs. `ON_ERROR_STOP=1` stops the restore at the first error. Stop if any command prints an error. The app must not start on a half-restored or empty database: start again at `dropdb`.

Open `http://<server>:8080` (or your `APP_PORT`) to check that your data is there.

## Development

You need the .NET SDK 10 or newer, Node.js 24 or newer, and Docker.

Run the backend tests from the repository root. They start a temporary Postgres in Docker:

```sh
dotnet test
```

Run the app with live reload:

```sh
# Once: a development database
docker run -d --name finance-manager-dev-db -e POSTGRES_PASSWORD=dev -p 127.0.0.1:5432:5432 postgres:18-alpine

# Backend on http://localhost:5080
dotnet run --project backend/FinanceManager

# Frontend on http://localhost:5173, in a second terminal
cd frontend
npm install
npm run dev
```

Check types and build the frontend with `npm run build`.

After changing the data model, add a migration. The app applies it on the next start:

```sh
dotnet tool restore
dotnet ef migrations add <Name> --project backend/FinanceManager --output-dir Data/Migrations
```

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

   This builds the app from the code. To use the image of the latest release instead, run `docker compose pull app && docker compose up -d`.

3. Open `http://<server>:8080`. To use another port, change `APP_PORT` in `.env`.

4. Set your name and password on the page that appears. Do this right away: the first visitor becomes the admin.

To update, get the new version of the code and repeat step 2. Every GitHub release publishes its image as `ghcr.io/gregvoigts/finance-manager`, tagged with the release's tag and `latest`. The app updates its database on startup.

All data is in the Docker volume `finance-manager_db-data` and survives replacing the containers. `docker compose down -v` deletes it. Only the app is reachable from the network; Postgres is not.

## Resetting the password

Run this in the directory with `compose.yaml` while the app is running, and enter the new password when asked:

```sh
docker compose exec app dotnet FinanceManager.dll reset-password
```

It also shows your user name and logs out all browsers.

## AI categorization

The app can use any server with an OpenAI-compatible chat completions API. Enter it on the page "KI-Einstellungen", save, and select "Verbindung testen".

The same page sets how many of your own categorizations accompany each transaction as examples (0 sends none), how many transactions the AI categorizes with one request, and how many minutes the app waits for an answer.

After each import, the app asks the AI in the background for a category for every transaction without one. A button on the page "Umsätze" does the same on demand, for example after an error or a restart. That page also shows the last error, and a hint if the app could not read some of the answers. In that case, lower "Umsätze pro Anfrage", or try another model if it is already 1.

If you enter a cloud service, your transaction data leaves your home network. With a local model in LM Studio or Ollama, it does not. The cloud models that Ollama also offers do send it out.

| | LM Studio | Ollama |
| --- | --- | --- |
| Adresse, server on the same machine as the app | `http://host.docker.internal:1234/v1` | `http://host.docker.internal:11434/v1` |
| Adresse, server on another machine | `http://<its IP address>:1234/v1` | `http://<its IP address>:11434/v1` |
| Modell | The model identifier shown in LM Studio | A name from `ollama list` |
| API-Schlüssel | Empty, unless you turned on authentication in its server settings | Empty |

### Access from inside the container

The app runs in a container, where `localhost` means the container itself. `host.docker.internal` is the machine that runs Docker; `compose.yaml` sets this name up for Linux, too.

By default, both servers accept connections only from their own machine, which excludes containers on Linux. Change the listen address:

- **LM Studio:** turn on "Serve on Local Network" in the server settings, or run `lms server start --bind 0.0.0.0`.
- **Ollama as a Linux service:** run `sudo systemctl edit ollama.service` and add:

  ```ini
  [Service]
  Environment="OLLAMA_HOST=0.0.0.0:11434"
  ```

  Then run `sudo systemctl daemon-reload` and `sudo systemctl restart ollama`. On macOS and Windows, set the same variable as described in the [Ollama FAQ](https://docs.ollama.com/faq).

**Warning:** With `0.0.0.0`, every device in your network can use the AI server. By default, neither server asks for a password. Limit the port with a firewall if you do not want that. On Linux, you can instead listen only on Docker's own address, which other devices normally cannot reach: `docker network inspect bridge --format '{{(index .IPAM.Config 0).Gateway}}'` prints it, usually `172.17.0.1`. The `ollama` command then needs the same `OLLAMA_HOST` value in your terminal.

If the test reports after about 10 seconds that the service is not reachable, a firewall on the server's machine probably blocks the connection. With ufw on Linux, allow the port for Docker's networks, which usually lie in this range (LM Studio uses port 1234):

```sh
sudo ufw allow from 172.16.0.0/12 to any port 11434 proto tcp
```

The message that the service did not answer in time means that the server was reached but the model needed longer than the time limit, 10 minutes by default. Raise "Zeitlimit in Minuten" on the page "KI-Einstellungen", lower "Umsätze pro Anfrage", or try a smaller model.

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

Lint, check types and build the frontend with `npm run build`.

After changing the data model, add a migration. The app applies it on the next start:

```sh
dotnet tool restore
dotnet ef migrations add <Name> --project backend/FinanceManager --output-dir Data/Migrations
```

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

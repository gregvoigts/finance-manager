# Running and Checking

How to test, run and look at the app without touching the user's data.

## Off limits

This machine also runs the user's own copy of the app with real bank data: the containers `finance-manager-app-1` and `finance-manager-db-1`, the volume `finance-manager_db-data` and port 8080. `docker compose` in this repository acts on exactly these, so use the throwaway setup below instead. `.env` and the `*.csv` files at the root are real too: work with invented data only.

## Sandbox

These need a Bash call outside the sandbox (`dangerouslyDisableSandbox: true`):

- `dotnet build` and `dotnet test`: in the sandbox the build stalls for minutes and fails without an error message, and the tests cannot reach Docker.
- Everything that talks to a server or container started by another call, such as the browser checks.
- `git worktree add` and `remove`.

npm works inside it with `npm_config_cache=$TMPDIR/npm`, because `~/.npm` is read-only there.

## Checks

| Command | Checks |
| --- | --- |
| `dotnet test FinanceManager.slnx` | Style, documentation comments and tests of the backend, about a minute |
| `npm run build` in `frontend/` | Rules of React, types and the build. There are no frontend tests |
| `dotnet format style FinanceManager.slnx --diagnostics IDE0008 --severity warn` | Nothing: it replaces a wrong `var`. Repeat it until it changes nothing |

## Browser checks

Pick unused ports and names, so that several agents can work at once. From the root of your worktree:

1. Database: `docker run -d --name fm-<task>-db -e POSTGRES_PASSWORD=dev -p 127.0.0.1:<db port>:5432 postgres:18-alpine`
2. Backend: `ConnectionStrings__Database="Host=localhost;Port=<db port>;Database=financemanager;Username=postgres;Password=dev" ASPNETCORE_ENVIRONMENT=Development dotnet run --no-launch-profile --project backend/FinanceManager --urls http://localhost:<backend port>`
3. Frontend: `npm ci` in `frontend/`, then there `node ../tools/browser/vite-dev.mjs <port> <backend port>`
4. `npm ci` in `tools/browser/`. Write your script to a temporary directory and import the helpers by absolute path:

   ```js
   import { importStatement, launch, login } from '<worktree>/tools/browser/lib.mjs'

   const base = 'http://127.0.0.1:<port>'
   const browser = await launch('dark')
   try {
     const page = await browser.newPage()
     await login(page, base)
     await importStatement(page, 'Giro', 'DE02120300000000202051', [
       { date: '27.11.26', counterparty: 'Bäckerei', purpose: 'Brot', amount: '-3,00' },
     ])
     await page.goto(`${base}/umsaetze`)
     await page.waitForSelector('tbody tr')
     await page.screenshot({ path: '<temporary directory>/list.png' })
   } finally {
     await browser.close()
   }
   ```

5. Look at the screenshots, in light and dark mode. `page.setViewport({ width, height })` changes the size.
6. Stop the processes you started, by their ids: `dotnet run` starts the app as a child process, which must be stopped too. Then `docker rm -f -v fm-<task>-db`.

## Migrations

README.md has the command that adds one. Two things it does not say:

- **A merge brings in another migration:** delete your own, take the model snapshot of the other branch, and generate yours again. It then comes last, and its designer file contains both changes.
- **A new required column:** EF writes `defaultValue: 0` or `""` for existing rows. Set the right value in the migration by hand, and leave it out of the model: with a default in the model, EF replaces a saved 0 by that default.

Check a migration by starting the old version on a throwaway database, adding data, and starting the new version on it.

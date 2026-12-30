# Finance Manager: initial version

Approved by the owner on 2026-12-26. Terms follow [GLOSSARY.md](../../GLOSSARY.md).

## Goal

A self-hosted web app for one person that imports bank statements, keeps account balances correct, recognizes transfers between the person's own accounts, and categorizes transactions with a local LLM.

It must answer three questions:

1. How much money is in each account, and in total?
2. Which transactions match a given search or filter?
3. What came in and went out each month, by category?

## Out of scope

- Other statement formats and configurable column mapping
- Entering individual transactions by hand, or splitting one across categories
- Splitting a transfer back into two transactions
- Budgets, forecasts and detection of recurring payments
- User management, roles, invitations and accounts shared between users
- UI languages other than German
- HTTPS termination and automated backups

## Architecture

- **Backend:** .NET 10, ASP.NET Core, EF Core with PostgreSQL. It also serves the built frontend.
- **Frontend:** React, TypeScript, Vite, and Mantine for UI and charts.
- **Deployment:** Docker Compose on x86 with two containers, app and Postgres. Only the app is reachable from the network, over plain HTTP. Postgres data and the session signing keys survive container replacement.
- **Money:** exact decimals in the database and backend, never floating point. EUR only.
- **Ownership:** every account, category and AI setting belongs to a user, and every query filters by that user. Transfers only connect accounts of the same user.
- **Language:** German UI; English code and documentation.

## Login

- While no user exists, the site shows only the setup page, where the first visitor sets the admin's name and password. Once a user exists, setup is refused permanently, including for simultaneous requests.
- Everything else requires a login, except the login page and its static files.
- Passwords are stored hashed. Sessions use an `HttpOnly`, `SameSite=Strict` cookie, and repeated failed logins are slowed down.
- A command run inside the app container resets the password and ends existing sessions.

## Accounts

- An account has a name, an optional IBAN and at least one reported balance with its date. An IBAN is unique per user; comparison ignores spaces and case.
- Accounts can be created by hand or during import, and can be renamed. An account without an IBAN cannot receive imports or automatic transfers.
- The user can enter further reported balances by hand.
- When an account is created, existing transactions whose counterparty IBAN matches it become transfers and lose their category.

### Balances

- The newest reported balance is authoritative. The booked balance on any other date is calculated forward or backward from it, using booked movements by booking date.
- The projected balance adds all pending movements. The UI shows both figures for each account and for the total.
- When consecutive reported balances do not match the booked movements between them, the account shows a warning with the difference and period. The warning stays until the gap is closed.

### Deleting an account

After an explicit warning, the account's transactions are deleted. Its transfers become uncategorized transactions on the other account, so that account's balance does not change.

If the other account's own statement had not yet confirmed such a movement, a later import matches it using the transfer rules below instead of adding it again.

## Statement format

UTF-8, with or without BOM; semicolon-separated and quoted.

```
"Girokonto";"<own IBAN>"
"Zeitraum:";"01.09.2026 - 22.12.2026"
"Kontostand vom 22.12.2026:";"200,55 €"
""
"Buchungsdatum";"Wertstellung";"Status";"Zahlungspflichtige*r";"Zahlungsempfänger*in";"Verwendungszweck";"Umsatztyp";"IBAN";"Betrag (€)";"Gläubiger-ID";"Mandatsreferenz";"Kundenreferenz"
```

- The account type in the first line may be any text.
- Dates in rows are `dd.MM.yy`; dates in the header are `dd.MM.yyyy`.
- Amounts use German notation. Decimals may be missing (`-27`), and thousands separators are accepted.
- `Umsatztyp` sets the direction: `Eingang` is incoming, `Ausgang` is outgoing. A contradicting sign makes the row invalid.
- `IBAN` is always the other side. For card payments it appears to be a bank-internal account, so merchants are identified by name.
- The counterparty is the payer for incoming rows and the payee for outgoing rows.
- `Status` is `Gebucht` or `Vorgemerkt`. Any other value makes the row invalid.

## Import

The user uploads one statement. If its own IBAN is unknown, the app offers to create the account and asks only for a name. It never offers this for IBANs in rows.

An import is all or nothing. If any part is invalid, nothing is saved, and the app names the line and reason. Imports for the same user run one at a time.

### Matching

Each row is used once and matches at most one existing movement. Steps run in this order:

1. **Already known.** Rows are compared with the movements already seen in this account's statements, including this account's side of transfers. All columns except `Status` must be equal. Matching is by count: two identical rows in the file and one in the database add exactly one.
2. **Pending.** A remaining row updates a pending movement on the same account with the same direction, amount and counterparty IBAN, and a booking date at most 10 days apart. If several match, the same counterparty name wins, then the nearest date. The row's values overwrite the old ones; the category stays.
3. **Transfer.** If the row's IBAN belongs to another registered account, it completes a half-known transfer with the same accounts, direction and amount whose booking dates are at most 5 days apart. The nearest date wins. Without a match, it creates a half-known transfer.
4. **New.** Every other row becomes a new transaction.

A match in step 1 also updates `Status` from pending to booked, but never from booked to pending.

### Transfers

- A transfer is one record, as decided in [ADR 0001](../../docs/adr/0001-store-transfers-as-one-record.md). It holds the amount, both accounts and, per side, the booking date, value date, status and original row values.
- A half-known transfer counts toward both accounts. The unknown side uses the known side's dates and status.
- Transfers have no category and never count as income or expense.
- The user can select two entries and merge them into one transfer. They must have equal amounts, opposite directions and different accounts. Two half-known transfers can be merged only if they connect the same accounts in the same direction and each lacks the side the other knows. The date limit does not apply.

### Pending movements

- A pending movement is deleted when a newer statement covers its booking date but does not contain it.
- For a transfer whose other side is known, only the missing pending side is reset to unknown.
- Pending rows are skipped when the statement is older than the newest one already imported for that account. Otherwise an old file could bring back movements that have since been booked or dropped.

### Summary

After an import, the app lists the counts of new, already known, newly booked, skipped pending and transfer rows; the deleted pending movements; and any balance warning.

## Categories

- Two levels at most. A transaction has at most one category, from either level.
- A new user starts with about ten editable categories, such as Wohnen, Lebensmittel, Mobilität and Gehalt.
- Deleting a category in use asks for confirmation and leaves its transactions uncategorized. Its subcategories move to the top level.

## AI categorization

### Settings

- Endpoint URL, model, optional API key, confidence threshold (default 70%), and a button to test the connection.
- One client for the OpenAI-compatible chat completions API covers both LM Studio and Ollama.
- The API key is never sent back to the browser. It is stored unencrypted in the database, so backups contain it.
- The page states that transaction data leaves the home network if a cloud service is entered.

### Behaviour

- Runs in the background after each import, and on demand for all uncategorized transactions. An import never waits for it or fails because of it.
- The request contains the counterparty, purpose, amount, direction, the user's categories, and examples of the user's own categorizations for similar counterparties. The app adds no IBANs or balances. The purpose text is sent as is and may itself contain an IBAN.
- The answer is a category from the list, or none, plus a confidence from 0 to 100%. Anything else counts as no answer, and the transaction stays uncategorized.
- The category is applied immediately and marked as set by the AI. Below the threshold it is also marked uncertain. The marking blocks nothing.
- The AI never creates categories and never replaces a user's categorization, including one made while it is running.
- If the endpoint fails, transactions stay uncategorized and the UI shows the error.

## Views

1. **Overview:** both balances per account and in total, with balance warnings.
2. **Transactions:** all transactions and transfers, with text search and filters for account, period, category, uncategorized, set by AI, uncertain and pending. The user sets categories and merges transfers here. Pending entries are visibly marked. With an account filter, transfers show the direction for that account.
3. **Monthly report:** income and expenses by category for each month.
   - The booking date sets the month. Pending transactions count; transfers do not.
   - Refunds reduce their category's expenses: a €50 purchase and a €20 refund give €30.
   - Uncategorized transactions form their own group.
   - Accounts can be shown or hidden. Joint accounts count in full.

Also needed: import, categories, accounts and settings.

## Tests

Integration tests run against a real Postgres. The AI endpoint is replaced by a local fake. Fixtures contain invented data only. At minimum:

- The format above, including BOM, `-27`, thousands separators, and rejection of the whole file for one invalid row
- Importing the same file twice, overlapping periods, and two identical purchases on one day
- A transfer imported from either side first, then the other, then both again
- Pending to booked with changed date and text, a dropped pending movement, and an old statement imported late
- Balances forward and backward, half-known transfers, pending movements, and a gap warning
- Creating an account that converts old transactions, and deleting an account with transfers
- AI answers that are invalid, uncertain, unavailable, or late after a user's change
- Setup refused once a user exists, and one user unable to reach another's data

## Documentation

The README covers installation, password reset, and backup and restore with `pg_dump`, including an example cron job. It states that the app itself offers no HTTPS, so login and financial data cross the home network unencrypted unless a proxy adds it.

## To verify with a real export

- Pending rows: the exact `Status` text, and which fields change on booking
- Whether the reported balance excludes pending movements, as assumed here
- Whether movements booked later on the reported balance's day cause false gap warnings
- Whether both sides of a transfer carry the other account's IBAN

## Before the first commit

Real statements must not enter the repository: `.gitignore` excludes `*.csv` except test fixtures.

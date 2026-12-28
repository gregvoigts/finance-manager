# Several IBANs per account

Status: ready-for-agent

Terms follow [GLOSSARY.md](../../GLOSSARY.md). Extends the [initial version](../finance-manager/spec.md) and the [transaction details](../transaction-details/spec.md). Where they differ, this spec wins; the differences are listed under Further Notes.

## Problem Statement

The user's savings account uses one IBAN for deposits and another for withdrawals. The app knows only one IBAN per account, so it recognizes only some of the movements between the checking and the savings account as transfers. The others appear as income or expenses and distort the monthly report.

If the statements of both accounts are imported, such a movement can even exist twice: as a transaction of the checking account, and as a half-known transfer created from the savings account's statement. It then counts twice toward the checking account's balance.

An account's IBAN also cannot be changed after the account is created.

## Solution

An account can have any number of IBANs, all of equal standing. Each of them assigns a statement to the account and turns other accounts' movements with it into transfers.

The user adds and removes IBANs on the accounts page. Adding one also corrects what is already imported: transactions with this IBAN become transfers, and movements that exist twice are merged into one transfer. Removing one undoes the conversion as long as only one statement has shown the transfer.

## User Stories

### Managing IBANs

1. As the user, I want to add another IBAN to an account, so that the app knows every IBAN my bank uses for it.
2. As the user, I want to add as many IBANs as I need, so that no bank's scheme is a problem.
3. As the user, I want to add an IBAN to an account that has none, so that it can receive imports and automatic transfers from then on.
4. As the user, I want to see all IBANs of each account on the accounts page, so that I can check them.
5. As the user, I want to type an IBAN with or without spaces and in any case, so that I can paste it from anywhere.
6. As the user, I want an invalid IBAN to be refused with a reason, so that I notice a typing error.
7. As the user, I want an IBAN that already belongs to one of my accounts to be refused, so that every movement has one clear account.
8. As the user, I want to remove an IBAN, so that I can correct a mistake.
9. As the user, I want to be asked before an IBAN is removed, so that I do not do it by accident.
10. As the user, I want to be able to remove the last IBAN, so that I can correct a mistake there too.
11. As the user, I want creating an account to stay as simple as it is, with one optional IBAN, so that the usual case takes no extra effort.
12. As the user, I want to manage IBANs with the keyboard and a screen reader, so that I do not need a mouse.
13. As one of several users, I want my IBANs to be independent of those of others, so that two of us can both register a joint account.

### Importing

14. As the user, I want a statement to be assigned to the account whichever of its IBANs it names, so that I do not have to think about it.
15. As the user, I want a movement to become a transfer whichever of the other account's IBANs it names, so that deposits and withdrawals are both recognized.
16. As the user, I want the two sides of a transfer to be recognized as one even if the statements name different IBANs of an account, so that it does not count twice.
17. As the user, I want this to work whichever account's statement I import first, so that the order does not matter.
18. As the user, I want to import the same statements again without adding anything, so that overlapping exports stay harmless.
19. As the user, I want a statement with an IBAN no account has to offer a new account as before, so that nothing is assigned by guessing.

### Correcting what is already imported

20. As the user, I want existing transactions with a newly added IBAN to become transfers, so that past months are correct too.
21. As the user, I want to be told before adding that these transactions lose their category, so that I am not surprised.
22. As the user, I want a movement that exists twice to be merged automatically, so that my balance is correct without merging by hand.
23. As the user, I want only movements with equal amounts, opposite directions and close dates merged, so that unrelated ones stay separate.
24. As the user, I want to merge the remaining ones by hand as before, so that I can handle unusual cases.
25. As the user, I want half-known transfers to become transactions again when I remove the IBAN that caused them, so that a wrong IBAN does no lasting damage.
26. As the user, I want complete transfers to stay when I remove an IBAN, so that I do not lose what both statements have confirmed.

### Details of a transfer

27. As the user, I want the panel to show all IBANs of both accounts, so that I see what belongs to each account.
28. As the user, I want to copy each IBAN separately, so that I can use the one I need.

## Implementation Decisions

### Data

- IBANs move from the account to a table of their own. Each belongs to one account and is stored normalized as today. The database guarantees that an IBAN is unique per user, also for simultaneous requests.
- A migration moves every existing IBAN to the new table before the old column is removed. No data may be lost.
- Deleting an account deletes its IBANs.
- ADR 0001 is unaffected: a transfer remains one record with two sides.

### API

- The account overview and the details of an entry return a list of IBANs per account instead of a single one, in the order they were added. The list is empty for an account without any.
- Creating an account still accepts one optional IBAN.
- New endpoints add an IBAN to an account and remove one from it. An invalid IBAN is answered with 400, one the user already has on any account, including this one, with 409, and an unknown account or IBAN, or another user's, with 404. Messages are German.
- Adding and removing take the same per-user lock as imports, account creation and merging, and save completely or not at all.

### Import

- The statement's own IBAN may be any of an account's IBANs.
- A row creates a half-known transfer if its IBAN is any of those of another account of the user. A row that names an IBAN of the statement's own account remains a transaction.
- A row completes a half-known transfer if its IBAN is any of the other account's IBANs. The IBAN remembered on the unknown side must keep working as well: transfers merged by hand and transactions left over from a deleted account depend on it. Amount, direction, the limit of 5 days and "the nearest date wins" stay as they are.
- Steps 1 (already known) and 2 (pending) of the matching stay unchanged.

### Adding an IBAN

- It follows the rule for creating an account, and both use the same code: transactions of the user's other accounts that name this IBAN become transfers with this account and lose their category, including one set by the user.
- Transactions of the account itself that name this IBAN stay transactions. This case cannot occur when an account is created, so the existing code does not handle it.
- Each transfer that results is then compared with the half-known transfers between the same two accounts that only this account's statement has shown. If amount and direction agree and the booking dates are at most 5 days apart, the two become one transfer. The nearest date wins, and each entry is used once.
- A merged transfer keeps both sides as their own statements showed them, as when merging by hand, so that later imports recognize both rows.
- Transfers without a match stay half-known. Half-known transfers that existed before and do not involve this IBAN are not merged with each other.

### Removing an IBAN

- A transfer becomes a transaction of the other account without a category if the other account's side names this IBAN and no statement of this account has shown its side.
- Complete transfers stay, whether an import, adding the IBAN or the user completed them.
- The last IBAN can be removed. The account then behaves like any account without one.

### User interface

- The accounts page lists all IBANs of an account, or "Ohne IBAN".
- Each account gets an action "IBANs verwalten" beside "Umbenennen". It opens a dialog with the IBANs, a button to remove each, and a field to add one.
- The dialog always shows: "Vorhandene Umsätze mit dieser IBAN werden zu Umbuchungen und verlieren ihre Kategorie."
- Removing asks for confirmation and says that incomplete transfers with this IBAN become transactions without a category.
- The dialog stays open after a change and shows the new state. Errors appear in it.
- The hint that an account without an IBAN allows no imports now says that one can be added later.
- The detail panel shows all IBANs of each account, each with a copy button whose accessible name tells them apart.

## Testing Decisions

- A good test imports statements and calls the API as the browser does, then checks the list, balances and details. It does not look at tables or call matching code directly, so it survives a different implementation.
- There is one seam, and it exists already: the HTTP API with a real database, through the test project's app fixture and its helpers for statements. No new seam is needed.
- Prior art: the transfer tests cover both import orders, the 5-day limit, conversion on account creation, merging and deletion; the account tests cover simultaneous creation, spelling variants and access by other users; the transaction details tests cover the returned sides.
- To test, each with checking and savings accounts where savings has two IBANs:
  - Deposit and withdrawal name different IBANs. Either import order gives one transfer each, and importing both again adds nothing.
  - A statement is accepted under either IBAN.
  - Adding an IBAN converts transactions, removes categories set by the user, and corrects balances.
  - Adding an IBAN merges movements that exist twice, at 5 but not at 6 days apart, with the nearest date first. Importing both statements again adds nothing.
  - An account's own transaction that names the added IBAN stays a transaction.
  - Removing an IBAN reverts half-known transfers and keeps complete ones.
  - Transfers merged by hand and transactions left over from a deleted account are still recognized. The existing tests cover this and must stay green.
  - Invalid, duplicate and simultaneously added IBANs, and another user's account, are refused.
- The migration is checked once by hand: a database from before the change, with accounts with and without an IBAN, keeps all IBANs.
- The frontend has no test setup, and this feature adds none. The dialog and the panel are checked in the running app, including by keyboard.

## Out of Scope

- A main IBAN, or labels such as "deposits" and "withdrawals"
- Entering several IBANs while creating an account
- Assigning an unknown IBAN to an existing account during an import
- A preview of how many transactions adding an IBAN converts
- Restoring categories that were lost by adding an IBAN
- Splitting a complete transfer back into two transactions
- Recognizing transfers without an IBAN, for example by name

## Further Notes

- This replaces two statements of the initial version: that an account has one optional IBAN, and that a row must name the one IBAN of the other account to complete a transfer.
- That the savings account's statements always name the same IBAN in their header is the user's information. The feature does not depend on it.
- That movements exist twice today follows from the code. It was not checked against the user's data.
- Step 2 of the matching still requires equal IBANs. If the bank changed the IBAN between a pending and its booked version, the pending one would be dropped by the next statement and the booked one added. No such case is known.

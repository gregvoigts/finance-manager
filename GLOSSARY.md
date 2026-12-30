# Finance Manager

Personal finance overview built from imported bank statements. The UI is German, code and documentation are English; the German UI term follows each canonical term.

## Language

### Accounts

**Account** (UI: Konto):
A bank account owned by the user and registered in the app. It has any number of IBANs, all of equal standing, and shares none of them with another account.
_Avoid_: Using "account" for a login or a counterparty's bank account

**Reported Balance** (UI: gemeldeter Kontostand):
An account's balance on a given date as stated by the bank or entered by the user. It is the fixed point from which all other balances are calculated.
_Avoid_: Opening balance

**Booked Balance** (UI: Kontostand):
An account's balance on any date, calculated from a reported balance and the booked movements between the two dates.
_Avoid_: Calculated balance

**Projected Balance** (UI: Kontostand inkl. Vormerkungen):
The booked balance plus all pending movements.
_Avoid_: Available balance, which at a bank may include an overdraft limit

### Money movements

**Transaction** (UI: Umsatz):
A single movement of money between one account and an external counterparty.
_Avoid_: Booking, payment

**Transfer** (UI: Umbuchung):
A single movement of money between two registered accounts. It is neither income nor expense and has no category.
_Avoid_: Überweisung, which also covers payments to external counterparties

**Income** (UI: Einnahme):
A transaction whose top-level category, including its subcategories, has a surplus in the calendar month of the booking date, counted over the accounts being viewed. Without a category, a transaction that brings money in.
_Avoid_: Incoming, which only describes the sign of an amount

**Expense** (UI: Ausgabe):
A transaction that is not income. A refund is therefore usually an expense with a positive amount, because it reduces the expenses of its category.
_Avoid_: Outgoing, which only describes the sign of an amount

**Counterparty** (UI: Gegenüber):
The external person or organization on the other side of a transaction.

**Booking Date** (UI: Buchungsdatum):
The day the bank recorded a movement on an account. A transfer has one for the sender and one for the recipient.

**Value Date** (UI: Wertstellung):
The day from which the bank counts a movement for interest. Balances and reports use the booking date instead. A transfer has one for the sender and one for the recipient.

**Pending** (UI: vorgemerkt):
Announced by the bank but not final, so its details may still change.

**Booked** (UI: gebucht):
Final, as recorded by the bank.

**Half-known Transfer** (UI: unvollständige Umbuchung):
A transfer seen in only one of its two accounts' statements so far. It counts toward both accounts' balances, using the known side's dates for both.

### Import

**Statement** (UI: Umsatzliste):
A bank's CSV export for one account and period, including a reported balance.

**Import** (UI: Import):
The act of adding a statement's movements to the app without duplicating those already known.

### Categorization

**Category** (UI: Kategorie):
A user-defined label for the purpose of a transaction, optionally placed under one parent category. It has a name and an icon, neither of which has to be unique. A transaction has at most one.
_Avoid_: Tag, class

**Categorization** (UI: Zuordnung):
The assignment of a category to a transaction, made either by the user or by the AI. The AI never replaces one made by the user.
_Avoid_: Classification

**Example** (UI: Beispiel):
A categorization made by the user that is shown to the AI as guidance for a transaction with a similar counterparty. The AI's own categorizations are never examples.

**Confidence** (UI: Konfidenz):
The AI's own estimate of how likely its categorization is correct.

**Uncertain** (UI: unsicher):
Describes an AI categorization whose confidence is below the user's threshold. It is a hint only: the categorization counts like any other.

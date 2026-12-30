# 07: Detail panel for a transfer

Status: resolved
Blocked by: 06

Spec: [spec.md](../spec.md), sections: Details endpoint, Detail panel

## What to build

The user clicks a transfer and sees both sides of it in the panel, as in the designs "Umbuchung im Detail" and "Umbuchung, ein Auszug fehlt".

## Acceptance criteria

- [x] The panel shows "Umbuchung", the amount without a sign and "Von … an …"
- [x] The sections "Sender" and "Empfänger" follow each other, each with account, IBAN, booking date and value date
- [x] Status and purpose appear once if both sides agree, otherwise per account
- [x] An IBAN can be copied; an account without one shows "Nicht hinterlegt" and no copy button
- [x] The original rows are in tabs named after the accounts, which also work with the arrow keys
- [x] A half-known transfer has only the known side's tab and names the account whose statement is missing
- [x] Instead of a category, the panel says that transfers have none and do not count in the report
- [x] API tests cover a complete transfer with different dates per side and a half-known transfer, with the sender first

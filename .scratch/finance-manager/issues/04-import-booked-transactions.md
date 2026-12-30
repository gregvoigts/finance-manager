# 04: Import booked transactions

Status: resolved
Blocked by: 03

Spec: [spec.md](../spec.md), sections: Statement format, Import, Matching steps 1 and 4, Balances, Summary

## Goal

The user uploads a statement and sees its transactions and the resulting balance. Until ticket 05, a statement with pending rows is refused with a clear message. Until ticket 06, transfers are ordinary transactions.

## Acceptance criteria

- [x] All format rules are tested, including BOM, `-27`, thousands separators and a direction that contradicts the sign
- [x] One invalid row rejects the whole file and names the line and reason
- [x] An unknown own IBAN offers to create the account, asking only for a name; IBANs in rows never do
- [x] Importing twice adds nothing; overlapping periods add only what is new; two identical purchases on one day are both kept
- [x] Two imports for the same user cannot run at the same time
- [x] The original row values are kept, because later matching needs them
- [x] The booked balance is correct before and after the reported balance's date
- [x] The transaction list has text search and filters for account and period
- [x] The import summary shows new and already known rows

# 04: Import booked transactions

Status: ready-for-agent
Blocked by: 03

Spec: [spec.md](../spec.md), sections: Statement format, Import, Matching steps 1 and 4, Balances, Summary

## Goal

The user uploads a statement and sees its transactions and the resulting balance. Until ticket 05, a statement with pending rows is refused with a clear message. Until ticket 06, transfers are ordinary transactions.

## Acceptance criteria

- [ ] All format rules are tested, including BOM, `-27`, thousands separators and a direction that contradicts the sign
- [ ] One invalid row rejects the whole file and names the line and reason
- [ ] An unknown own IBAN offers to create the account, asking only for a name; IBANs in rows never do
- [ ] Importing twice adds nothing; overlapping periods add only what is new; two identical purchases on one day are both kept
- [ ] Two imports for the same user cannot run at the same time
- [ ] The original row values are kept, because later matching needs them
- [ ] The booked balance is correct before and after the reported balance's date
- [ ] The transaction list has text search and filters for account and period
- [ ] The import summary shows new and already known rows

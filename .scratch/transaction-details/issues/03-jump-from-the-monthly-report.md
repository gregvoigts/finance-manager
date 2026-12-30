# 03: Jump from the monthly report to the list

Status: resolved
Blocked by: 01, 02

Spec: [spec.md](../spec.md), sections: Monthly report, Address, Testing Decisions

## What to build

The user clicks an amount in the monthly report and sees exactly the transactions it consists of. Back returns to the same report.

## Acceptance criteria

- [x] Every amount is a link, including those under "Gesamt", except "–" and the whole "Übrig" row
- [x] Each kind of row sets the filters from the table in the spec, plus the period and, if any account is hidden, the visible accounts; everything else is at its default
- [x] The address of the report holds the year and the hidden accounts; changing them replaces the history entry
- [x] One Back returns from the list to the report with the same year and accounts
- [x] The links work with the keyboard, and their accessible names state the row, the period and the amount
- [x] API tests show for each kind of clickable row, by month and by year, that the list adds up to the amount, using the test data described in the spec

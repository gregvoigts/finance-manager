# 05: Pending movements

Status: ready-for-agent
Blocked by: 04

Spec: [spec.md](../spec.md), sections: Matching steps 1 and 2, Pending movements, Balances

## Goal

Pending rows are imported, shown as such, and replaced once booked. The rule for transfers with a pending side belongs to ticket 06.

## Acceptance criteria

- [ ] A pending movement becomes booked when date and text changed, within the 10-day limit
- [ ] Several candidates are resolved by counterparty name, then nearest date
- [ ] A booked movement never becomes pending again
- [ ] A pending movement missing from a newer statement that covers its date is deleted and listed in the summary
- [ ] Pending rows from a statement older than the newest imported one are skipped and counted
- [ ] The overview shows balances with and without pending movements, per account and in total
- [ ] Pending entries are marked in the list and can be filtered

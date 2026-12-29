# 06: Several transactions per AI request

**What to build:** The AI categorizes several transactions with one request. The user sets how many, and is told if answers were unreadable.

Spec: [spec.md](../spec.md), sections: AI settings, AI request, AI answer

**Blocked by:** 05 (larger requests need the longer time limit)

**Status:** ready-for-agent

- [ ] Transactions per request default to 10, also for existing settings, and can be any whole number from 1; other values are refused with a German message
- [ ] A run sends all uncategorized transactions in requests of that size; the last one may be smaller
- [ ] Transactions are numbered within the request; internal ids and other data that the spec does not allow are not sent
- [ ] Each transaction gets its own examples up to the limit; the request contains them in one list without repeated pairs
- [ ] Settings and categories are read again for each request
- [ ] Code fences and reasoning around the answer are still tolerated
- [ ] Valid entries are saved even if others are invalid, missing, unknown or repeated; those assign nothing
- [ ] A change by the user during a request wins and affects only that transaction
- [ ] After an unreadable answer the run continues; within a run, no request is repeated because of its answer
- [ ] After a run with unreadable answers, the transaction list shows a hint to send fewer transactions per request, or to try another model if the setting is already 1; it is not shown as a failed run and disappears with the next run without unreadable answers
- [ ] Repeated triggers, shutdown and a failing endpoint behave as before
- [ ] API tests with the fake AI endpoint cover the points above
- [ ] Type check and build pass; checked in the browser

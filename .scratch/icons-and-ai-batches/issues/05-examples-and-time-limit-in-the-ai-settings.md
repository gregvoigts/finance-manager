# 05: Examples and time limit in the AI settings

**What to build:** The user sets in the AI settings how many examples accompany a transaction and how long the app waits for an answer. No example is sent twice. The AI is still asked about one transaction at a time.

Spec: [spec.md](../spec.md), sections: AI settings, AI request

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [ ] Examples per transaction default to 5 and can be any whole number from 0; the time limit defaults to 10 minutes and can be any whole number from 1
- [ ] Both are free number inputs; values that are too small, or too large for the number type or the timer, are refused with a German message
- [ ] Existing settings get the defaults through the migration; checked once by hand with a database from before the change
- [ ] A request contains at most the configured number of examples, and none for 0
- [ ] Equal pairs of counterparty and category count once, before the limit applies; the order stays as before
- [ ] The time limit applies to categorization and connection test, and the message about a timeout mentions the setting
- [ ] An unreachable service is still reported after 10 seconds at most
- [ ] API tests cover defaults, saving, refusal, the examples and the time limit, without waiting a whole minute
- [ ] Type check and build pass; checked in the browser

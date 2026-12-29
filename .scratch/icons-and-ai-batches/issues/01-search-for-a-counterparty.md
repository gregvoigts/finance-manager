# 01: Search for a counterparty

**What to build:** A search icon behind the counterparty in the transaction list opens an Ecosia search for the complete name in a new tab. This adds Tabler Icons as a dependency, which the category icons use later.

Spec: [spec.md](../spec.md), sections: Search for a counterparty, Icons in general

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [ ] The icon appears in the full and the compact list, also on pending transactions
- [ ] Transfers and transactions without a counterparty name have no icon
- [ ] The link searches for the complete name and nothing else, also with characters such as "&", "#" and umlauts
- [ ] It opens a new tab and passes on neither the opener nor the address of the app
- [ ] Using it by mouse or keyboard does not open the detail panel
- [ ] Its accessible name contains the counterparty
- [ ] The build contains only the icons in use
- [ ] Type check and build pass; checked in the browser in light and dark mode

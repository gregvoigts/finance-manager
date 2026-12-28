# 06: Detail panel for a transaction

Status: resolved
Blocked by: 01

Spec: [spec.md](../spec.md), sections: Details endpoint, Detail panel, Address

## What to build

The user clicks a transaction and sees everything known about it in a panel beside the list, as in the design "Umsatz im Detail". The category can be changed or confirmed there. Opening transfers follows in ticket 07; until then their rows do not open.

## Acceptance criteria

- [x] A click on the row or its name opens the panel; checkboxes, menus and buttons in the row do not
- [x] The panel shows all parts of the design except the arrows and the position, which follow in ticket 08
- [x] The open row is highlighted and the list is compact; on narrow screens the panel lies over the list
- [x] The button and Escape close the panel; focus moves into the panel on opening and back to the row on closing
- [x] The address holds the open entry without adding a history entry, and a reload opens it again
- [x] Changing or confirming a category updates the panel and the list, and the panel says who assigned it and with what confidence
- [x] The IBAN can be copied over plain HTTP too; a missing one is explained
- [x] The original row can be shown and hidden, with numbered columns and "leer" for empty cells; if there is none, the panel says so
- [x] If the entry does not exist, the panel shows the endpoint's message and can be closed
- [x] API tests cover a transaction, an unknown number and another user's entry
- [x] The panel is checked in the browser in light and dark mode

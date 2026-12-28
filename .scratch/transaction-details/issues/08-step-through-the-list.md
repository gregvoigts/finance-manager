# 08: Step through the list in the panel

Status: resolved
Blocked by: 06

Spec: [spec.md](../spec.md), sections: Detail panel, Address

## What to build

The user steps through the filtered list with "Vorheriger Umsatz" and "Nächster Umsatz" while the panel stays open, for example to confirm uncertain categorizations one after another.

## Acceptance criteria

- [x] The panel shows the position among all matches, such as "3 von 120"; the arrows are disabled at the ends of the list
- [x] "Next" after the last loaded entry loads further ones and continues
- [x] An entry that leaves the filtered list stays open and the position reads "Nicht in der gefilterten Liste"
- [x] "Next" then opens the entry that took its place, "previous" the one before it
- [x] If the address opens an entry that is not among the loaded ones while more could be loaded, the panel shows no position and disables the arrows
- [x] With the filter "Nur unsichere", confirming with "Passt" and pressing "next" works repeatedly without closing the panel
- [x] Stepping follows the list's current order and does not add history entries

# 04: Icons in the expense bar of the overview

**What to build:** Every segment of the expense bar shows as much as its real width allows: icon and name, only the icon, or nothing. The list of amounts below the bar shows icon and name and serves as its legend.

Spec: [spec.md](../spec.md), section: Expense bar of the overview

**Blocked by:** 03 (the monthly report returns the icons)

**Status:** ready-for-agent

- [ ] A segment shows icon and name only if both fit completely, otherwise the icon, and nothing if not even that fits
- [ ] This follows a change of the window's size
- [ ] Every segment keeps its tooltip with name and amount
- [ ] The list of amounts below the bar shows icon and name of every segment
- [ ] "Ohne Kategorie" has a question mark and "Übrige Kategorien" three dots, in the bar and in the list
- [ ] "Übrig" has no icon and shows its text only if it fits
- [ ] Categories with the same name have separate segments and list entries, each with its own icon, amount and comparison with the previous month
- [ ] Highlighting by pointing at a segment or list entry affects only that category
- [ ] Type check and build pass; checked in the browser at several widths, in light and dark mode

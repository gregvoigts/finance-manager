# 03: Category icons throughout the app

**What to build:** The user sees a category's icon before its name wherever the app shows a category, and only the icon in the compact transaction list. The expense bar of the overview and the list of amounts below it follow in ticket 04.

Spec: [spec.md](../spec.md), sections: Category icons: data and API, Category icons: user interface

**Blocked by:** 02

**Status:** ready-for-agent

- [ ] Icon and name appear in the full transaction list, the menus that assign or filter by a category, the detail panel, the table of the monthly report, and the overview's lists "Letzte Umsätze" and "Zuordnungen prüfen"
- [ ] The menus can still be searched by the names of category and parent
- [ ] The compact transaction list shows only the icon, with the category's name as tooltip and accessible name
- [ ] There, an uncertain categorization keeps its confidence beside the icon, and transfers and uncategorized transactions keep their text
- [ ] The full transaction list keeps its minimum width and scrolls sideways on narrow screens
- [ ] The monthly report returns the icon of every category and subcategory, covered by an API test
- [ ] Type check and build pass; checked in the browser in light and dark mode

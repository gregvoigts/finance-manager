# 02: Choose an icon for a category

**What to build:** Every category has an icon. The user chooses it from a grid when creating or editing a category and sees it on the category page. Existing categories have one after the update.

Spec: [spec.md](../spec.md), sections: Icons in general, Category icons: data and API, Category icons: user interface

**Blocked by:** 01 (adds the icon package)

**Status:** ready-for-agent

- [ ] The migration gives every category the neutral label icon, and a fitting one to those with a starter name; checked once by hand with a database from before the change that has starter and own categories
- [ ] New users get the starter categories with the same fitting icons
- [ ] Creating and changing a category requires an icon; a missing, too long or malformed one is refused with a German message
- [ ] The category list returns the icon of every category and subcategory
- [ ] The form offers about 50 icons in a grid that works with the keyboard, each with a German accessible name
- [ ] When creating a category, none is preselected; when editing, the current one is
- [ ] Several categories can have the same icon, and subcategories have their own
- [ ] The category page shows icon and name
- [ ] A name that the frontend does not know appears as the neutral label icon
- [ ] The AI request does not contain the icon
- [ ] API tests cover saving, changing, returning and refusing icons, and the starter categories
- [ ] Type check and build pass; checked in the browser in light and dark mode

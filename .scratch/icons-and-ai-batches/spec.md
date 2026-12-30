# Counterparty search, category icons and AI requests in batches

Status: ready-for-agent

Terms follow [GLOSSARY.md](../../GLOSSARY.md). Extends the [initial version](../finance-manager/spec.md) and the [transaction details](../transaction-details/spec.md). Where this spec differs from them, this spec wins.

## Problem Statement

The user often does not recognize a counterparty and has to copy the name into a search engine by hand.

Categories are told apart only by their names. In the expense bar of the overview, a name often does not fit into its segment, so the segment is cut off or says nothing.

The AI is asked about one transaction at a time, always with up to five examples and a time limit of two minutes. The user can adapt none of this to the model. The five examples can also all be the same, which teaches the AI nothing new.

## Solution

An icon behind the counterparty opens a web search for the full name in a new tab.

Every category has an icon chosen by the user. It stands before the name wherever the app shows a category, and alone where the name does not fit.

The AI categorizes several transactions with one request. The AI settings let the user choose how many transactions a request contains, how many examples accompany each of them, and how long to wait for an answer.

## User Stories

### Search for a counterparty

1. As the user, I want a search icon behind the counterparty in the transaction list, so that I can find out who it is with one click.
2. As the user, I want the search to use the complete name, so that the results fit.
3. As the user, I want the search to open in a new tab, so that I keep my place in the list.
4. As the user, I want a click on the icon not to open the detail panel as well, so that only one thing happens.
5. As the user, I want the icon in the compact list too, so that I can search while the detail panel is open.
6. As the user, I want no icon on transfers and on transactions without a counterparty name, so that I never start a pointless search.
7. As the user, I want only the name to be sent, and only when I click, so that purposes and amounts stay private.
8. As the user, I want to reach the icon with the keyboard and hear what it does, so that it works without a mouse.

### Category icons

9. As the user, I want to choose an icon when I create a category, so that I recognize the category at a glance.
10. As the user, I want to be told if I forgot the icon, so that no category is without one.
11. As the user, I want to change a category's icon later, so that I can correct my choice.
12. As the user, I want to choose from a grid of suitable icons, so that I do not have to know any names.
13. As the user, I want subcategories to have their own icons, so that I can tell them apart where only the icon is shown.
14. As the user, I want to use an icon for several categories, so that I am not forced into a poor choice.
15. As the user, I want my existing categories to have an icon after the update, so that I do not have to edit them all at once.
16. As the user, I want the starter categories to have fitting icons, so that they are useful from the start.
17. As the user, I want to see icon and name in the transaction list, menus, category page, detail panel, monthly report and the lists of the overview, so that the icons become familiar.
18. As the user, I want only the icon in the compact transaction list, so that the row stays short.
19. As the user, I want the icon alone in a segment of the expense bar whose name does not fit, so that I still recognize the category.
20. As the user, I want this to depend on the real width, so that it is right on a phone and after resizing the window.
21. As the user, I want a tooltip with the name wherever an icon stands alone, so that I can look it up.
22. As the user, I want distinct icons for "Ohne Kategorie" and "Übrige Kategorien", so that I do not mistake them for categories of my own.
23. As the user, I want two categories with the same name to have separate segments, so that each shows its own icon and amount.
24. As the user, I want icon and name in the list of amounts below the bar, so that it explains the icons in the bar.
25. As the user of a screen reader, I want to hear the category's name where only the icon is shown, so that nothing is lost.

### AI requests

26. As the user, I want several transactions in one request, so that a long list is categorized with fewer requests.
27. As the user, I want to set how many transactions a request contains, so that it suits my model.
28. As the user, I want to be able to set one transaction per request, so that weak models work too.
29. As the user, I want to set how many examples accompany each transaction, so that I can trade accuracy against the size of the request.
30. As the user, I want to switch examples off with 0, so that none of my earlier categorizations are sent.
31. As the user, I want no example to be sent twice, so that the space is used for different ones.
32. As the user, I want to set the time limit for an answer, so that a slow local model can finish.
33. As the user, I want an unreachable service to be reported quickly regardless of that limit, so that I do not wait for nothing.
34. As the user, I want to enter these numbers freely, so that the app does not decide what my model can handle.
35. As the user, I want senseless numbers to be refused with an explanation, so that a typing error does not break the categorization.
36. As the user, I want sensible defaults without saving the settings again, so that everything keeps working after the update.
37. As the user, I want the usable part of an incomplete answer to be saved, so that a single mistake does not cost the whole batch.
38. As the user, I want to be told when whole answers were unreadable and what to change, so that I do not wonder about uncategorized transactions.
39. As the user, I want my own changes during a request to win, so that the AI never replaces my choice.

## Implementation Decisions

### Search for a counterparty

- The icon is a real link to Ecosia with the encoded, complete name as the only search text. It opens a new tab and passes on neither the opener nor the address of the app.
- The search engine is fixed. There is no setting for now.
- It appears only on the transaction list, both in the full and the compact layout. It also appears on pending transactions.
- Its accessible name contains the counterparty.

### Icons in general

- Icons come from the React package of Tabler Icons, a new dependency under the MIT licence. Only the icons in use may end up in the build.
- The search icon comes from the same package.

### Category icons: data and API

- A category stores the name of its icon, which is required.
- The endpoints that create and change a category require the icon. They refuse a missing one with a German message, and one that is too long or cannot be an icon name. They do not know the list of offered icons, so that this list exists only once, in the frontend. The frontend shows the neutral label icon for a name it does not know.
- The category list and the monthly report return the icon of every category and subcategory.
- The migration gives every existing category a neutral label icon, and then a fitting one to those whose name equals a starter name. New users get the starter categories with the same fitting icons.
- The icon is not sent to the AI.

### Category icons: user interface

- The category form offers about 50 icons in a grid that works with the keyboard. Each has a German accessible name. When creating a category, none is preselected.
- Icon and name appear together in the full transaction list, the menus that assign or filter by a category, the category page, the detail panel, the table of the monthly report, and the lists "Letzte Umsätze" and "Zuordnungen prüfen" on the overview.
- The compact transaction list shows only the icon, with the name as tooltip and accessible name. An uncertain categorization keeps its confidence beside the icon. Transfers and uncategorized transactions keep their text.
- The full transaction list keeps its minimum width and scrolls sideways on narrow screens as before.

### Expense bar of the overview

- A segment shows icon and name if both fit completely, otherwise only the icon, and nothing if not even the icon fits. The available width decides, not the share of the amount, and the result follows a change of the window's size.
- The tooltip with name and amount stays on every segment.
- "Ohne Kategorie" has a question mark and "Übrige Kategorien" three dots. These two and the neutral label are not interchangeable. "Übrig" has no icon and shows its text only if it fits.
- Segments belong to categories, not names. Categories with the same name are no longer added up. The comparison with the previous month follows the same rule.
- The list of amounts below the bar shows icon and name of every segment and so serves as the legend of the bar. This includes the icons of "Ohne Kategorie" and "Übrige Kategorien".

### AI settings

| Setting | Default | Smallest value |
| --- | --- | --- |
| Examples per transaction | 5 | 0 |
| Transactions per request | 10 | 1 |
| Time limit in minutes | 10 | 1 |

- All three are free number inputs for whole numbers. There is no upper limit for reasons of the domain; a value beyond what the number type or the timer can represent is refused like any other invalid one, with a German message.
- Existing settings get the defaults through the migration.
- The time limit covers a whole request and also applies to the connection test, because the test may have to wait for the model to load. The limit of 10 seconds for establishing a connection stays.
- The message about a timeout mentions the setting.

### AI request

- A request contains up to the configured number of uncategorized transactions, in the same order as before, the categories, and the examples. The last request of a run may contain fewer.
- Transactions are numbered within the request, and the answer refers to these numbers. Internal ids of transactions are not sent.
- Examples are selected for each transaction as before: the same first word, exactly the same name first, then the newest. Equal pairs of counterparty and category count once, before the limit applies. The request contains one common list, in which a pair needed by several transactions also occurs once.
- Still only the user's own categorizations are examples, and the rules on what is sent stay as they are.
- Settings and categories are read again for each request.

### AI answer

- The answer has one entry per transaction with its number, the category or none, and the confidence. Code fences and reasoning around it are still tolerated.
- Every entry is judged on its own by the existing rules. An invalid entry, a missing one, an unknown number, or a number that occurs more than once assigns nothing.
- Every valid entry is saved separately under the existing rule that a change made meanwhile wins.
- Transactions without a valid entry stay uncategorized until the next run. Within a run, no request is repeated because of its answer.
- An answer in which no list of entries can be read at all is unreadable. The run continues with the next transactions.
- If at least one answer of a run was unreadable, the status contains a hint once the run has ended. It recommends fewer transactions per request, or another model if the setting is already 1. It is shown as a hint, not as a failed run, and disappears with the next run without unreadable answers.
- A failing or too slow endpoint ends the run with an error as before.

## Testing Decisions

- Good tests check what a user of the app or the AI endpoint can observe, not how it is built.
- The seams are the existing ones: the HTTP API against a real database, and the local fake that replaces the AI endpoint. Prior art: the tests of categories, the monthly report, AI settings and AI categorization.
- Categories: the icon is saved, changed and returned; a missing or malformed one is refused; new users get starter categories with icons; the monthly report returns icons.
- AI settings: defaults, saving, and refusal of values that are too small or too large. The time limit is observed with an answer that never comes; the test must not wait a whole minute for it.
- AI request: the number of transactions per request including a smaller last one, the limit of examples per transaction, 0 examples, no repeated pairs, and the existing check that nothing else is sent.
- AI answer: partly valid, missing, repeated and unknown entries; an unreadable answer followed by a readable one, with the hint; a change by the user during a request affecting only that transaction.
- The migration is checked once by hand with a database from before the change that has starter categories, own categories and AI settings.
- The frontend has no test setup, and this feature does not add one. The type check and build must pass, and these are checked in the browser in light and dark mode: the search link by mouse and keyboard, the icon grid, both layouts of the list, and the expense bar at several widths.

## Out of Scope

- Choosing the search engine
- The search icon in the detail panel, on the overview and on the import page
- Uploading own icons, emojis, or a colour per category
- Icons in the chart of the monthly report
- A different layout of the transaction list on narrow screens
- Adapting the size of a request automatically, or asking again after an unusable answer
- Several requests at the same time
- Frontend test infrastructure

## Further Notes

All code follows `docs/agents/code-guidelines.md`.

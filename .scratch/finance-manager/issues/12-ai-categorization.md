# 12: AI categorization

Status: resolved
Blocked by: 07, 11

Spec: [spec.md](../spec.md), sections: AI categorization: Behaviour, Views (transactions)

## Goal

Uncategorized transactions get a category and confidence in the background.

## Acceptance criteria

- [x] It runs after each import and on demand; an import succeeds even when the endpoint is down
- [x] Work interrupted by a restart can be picked up again with the on-demand button
- [x] The request contains only the data the spec allows; a test checks its contents
- [x] Unknown categories, invalid confidences and malformed answers leave the transaction uncategorized
- [x] A category set by the user while the AI is running is kept
- [x] The list marks categories set by the AI and uncertain ones, and can filter by both
- [x] The UI shows the last endpoint error
- [x] Tests use a local fake endpoint

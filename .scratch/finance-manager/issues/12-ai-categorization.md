# 12: AI categorization

Status: ready-for-agent
Blocked by: 07, 11

Spec: [spec.md](../spec.md), sections: AI categorization: Behaviour, Views (transactions)

## Goal

Uncategorized transactions get a category and confidence in the background.

## Acceptance criteria

- [ ] It runs after each import and on demand; an import succeeds even when the endpoint is down
- [ ] Work interrupted by a restart can be picked up again with the on-demand button
- [ ] The request contains only the data the spec allows; a test checks its contents
- [ ] Unknown categories, invalid confidences and malformed answers leave the transaction uncategorized
- [ ] A category set by the user while the AI is running is kept
- [ ] The list marks categories set by the AI and uncertain ones, and can filter by both
- [ ] The UI shows the last endpoint error
- [ ] Tests use a local fake endpoint

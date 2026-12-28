## Code guidelines

Before writing, changing or reviewing any C# or TypeScript/React code, read `docs/agents/code-guidelines.md`: complete documentation comments on every class and method, Microsoft's C# conventions, the Rules of React, and when `useEffect` is right.

## Agent skills

### Issue tracker

Issues and specs live as local markdown files under `.scratch/<feature>/`. See `docs/agents/issue-tracker.md`.

### Triage labels

The five default roles, recorded as a `Status:` line: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.

Hand mechanical work to a haiku subagent, and go only deep yourself on hard tasks
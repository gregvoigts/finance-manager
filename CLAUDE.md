## Code guidelines

Before writing, changing or reviewing any C# or TypeScript/React code, read `docs/agents/code-guidelines.md`: complete documentation comments on every class and method, Microsoft's C# conventions, the Rules of React, and when `useEffect` is right.

## Running and checking

Before running tests, starting the app, checking something in the browser, or adding or merging a migration, read `docs/agents/running-and-checking.md`. It also names the containers and files with the user's real data.

## Delegation

Hand mechanical work to a subagent on the haiku model: work whose result a command or a quick look at the diff can verify, such as renaming across files, adding missing documentation comments or wrapping long lines. Do design, debugging, reviews and changes to behaviour yourself.

## Agent skills

### Issue tracker

Issues and specs live as local markdown files under `.scratch/<feature>/`. See `docs/agents/issue-tracker.md`.

### Triage labels

The five default roles, recorded as a `Status:` line: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.
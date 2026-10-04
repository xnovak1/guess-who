# Guidance for agents

See [README.md](README.md) for the repository layout, how to run the app and how CI works.

## Branch names

Name every feature branch after the change it carries, not with a random or generated name.

- Format: `<type>/<short-kebab-case-summary>`, e.g. `feature/admin-delete-person`, `fix/guess-matcher-diacritics`, `docs/claude-md`.
- Types: `feature`, `fix`, `refactor`, `docs`, `test`, `chore`, `ci`.
- Keep it short (2 to 5 words) and specific enough that the branch list explains itself.
- If you were handed a generated branch name (like `claude/confident-keller-wvr2ds`), create a descriptive branch for the work instead, unless the user tells you to use the given one.

## Screenshots in pull requests

Every pull request that changes what the user sees (anything under `src/frontend/` that affects rendering: templates, styles, layout, copy, new pages or dialogs) must show screenshots in its description.

- Run the app (see README) and capture the changed screens with Playwright. Chromium is preinstalled in cloud sessions; do not run `playwright install`.
- Show the states the change touches: before/after when an existing screen changes, plus dialogs, empty, error and loading states where relevant.
- Include a phone-width screenshot (about 390px wide) as well as desktop, since the layout is responsive.
- To embed them, commit the PNGs to `docs/pr-screenshots/`, push, and reference them in the PR body by raw URL pinned to that commit's SHA (`https://github.com/<owner>/<repo>/raw/<sha>/docs/pr-screenshots/<file>.png`). Then remove the folder in a follow-up commit so the images don't land in `main`; the SHA-pinned links keep working.
- Give each screenshot a short caption saying what it shows.
- If a screenshot can't be taken (for example the app won't start in the environment), say so in the PR description and explain why.

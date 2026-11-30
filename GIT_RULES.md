# Git Rules

This repository follows strict branch, commit, and merge discipline.

## Identity

- Configure author and committer locally in the repository only (never modify global Git configuration):
  ```bash
  git config --local user.name 'YASSERRMD'
  git config --local user.email 'arafath.yasser@gmail.com'
  ```
- Never add AI author or co-author trailers, bot impersonation, or fabricated authorship metadata.
- Never bypass required authentication, branch protection, or commit signing rules.

## Branching and Commits

- **Never commit directly to `main`.**
- Create one phase branch per phase from the latest merged `origin/main`:
  - Naming: `phase-NN-short-slug` (for example, `phase-01-foundation`).
  - Standard phase cadence: **11 genuine atomic commits**, each independently reviewable and buildable.
  - Commit subject format: `phase NN: short task name`.
  - Never pad commit history with empty, cosmetic, or artificially split commits. If genuine work cannot justify 11 commits, document the exception and obtain approval before deviating.
- Bug fixes outside a phase use `fix/<short-slug>` branches and narrowly scoped `fix:` commits reviewed via pull request.
- Always stage files explicitly (`git add path/to/file`); never commit secrets, model weights, private test fixtures, generated build outputs, local caches, or `temp/`.
- Before every commit, inspect `git diff --cached --check` and `git diff --cached --stat`. After every commit, verify `git log -1 --format='%h %an <%ae> | %cn <%ce> | %s'`.

## Pull Requests and Merging

- Open one PR per phase targeting `main`.
- **Merge strategy:** Full PR merge commit only (`--merge`). No squash merges, no rebase merges, no force pushes, and no history rewriting on shared branches.
- Delete the phase branch only after confirmed merge.
- Rollbacks on shared branches use `git revert`, never `git reset`.
- Do not proceed to the next phase until the current phase PR is reviewed, CI is green, and merge is confirmed.
- Create annotated release tags (`vX.Y.Z`) on passing merged `main` commits only after explicit release authorization.

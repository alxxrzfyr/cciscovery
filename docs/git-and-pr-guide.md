# Branching & Pull Request Guide

> **At a Glance:** `dev` is the **default branch**; `prod` is the protected release branch. All core `feat/*` branches are **archived**. Create fresh branches from `dev` using `polish/*`, `fix/*`, `docs/*`, or `qa/*`, run all 5 verification checks, and open a PR against `dev` using [`.github/PULL_REQUEST_TEMPLATE.md`](../.github/PULL_REQUEST_TEMPLATE.md).

| Setting | Value |
| --- | --- |
| **Default / PR Target Branch** | `dev` |
| **Protected Release Branch** | `prod` (PRs from `dev` only; no direct pushes or force-pushes) |
| **Active Branch Prefixes** | `polish/<short-name>`, `fix/<short-name>`, `docs/<short-name>`, `qa/<short-name>` |
| **Archived Branches (Frozen)** | `feat/*`, `chore/m*`, `backup/*`, `release/*` (never checkout or push) |
| **PR Title Format** | `[<TAG>] <Short imperative title>` (`[POLISH]`, `[FIX]`, `[DOCS]`, `[QA]`, `[DOC-X1]`, `[DOC-X2]`, `[QA-CH1]`, `[QA-CH2]`) |

---

## Branching model

| Branch | Purpose | Rule |
| --- | --- | --- |
| `prod` | Protected production and final-demo release branch | Pull requests only from `dev`; protected by GitHub branch ruleset (see below) |
| `dev` | **Default branch** and shared integration branch | Pull requests from fresh polish/fix/docs/QA branches |
| `polish/<short-name>` | Targeted backend or frontend polishments (post-roadmap) | Created fresh from latest `dev` |
| `fix/<short-name>` | Targeted bug fix or QA regression fix | Created fresh from latest `dev` |
| `docs/<short-name>` | Documentation updates (`DOC-X1`, `DOC-X2`, repo docs) | Created fresh from latest `dev` |
| `qa/<short-name>` | QA test plan and usability updates (`QA-CH1`, `QA-CH2`) | Created fresh from latest `dev` |
| `feat/<task-id>-<short-name>` | **Archived** — completed implementation roadmap slices (`BE-L*`, `BE-C*`, `FE-A*`) | **Do not reuse, checkout, or push to legacy `feat/*` branches** |

### `prod` branch protection ruleset (GitHub Settings → Rules → Rulesets)

Keep these protections active on `prod`:

- Restrict deletions and block force pushes.
- Require a pull request before merging (minimum 1 approval, dismiss stale approvals on new commits).
- Require status checks to pass (`build-and-test` from `.github/workflows/ci.yml`) and require branches to be up to date before merging.
- Require conversation resolution before merging.

### Current branch examples (Post-Implementation Phase)

- `polish/events-filter-spacing` (Frontend or backend polishment)
- `fix/attendance-scan-empty-token` (QA bug or regression fix)
- `docs/doc-x1-comp019-alignment` (Documentation alignment)
- `qa/qa-ch1-finals-verification` (QA test plan & usability updates)

---

## Creating a branch per task (step by step)

From the repository root (`cciscovery/`):

```powershell
# 1. Start from the latest dev branch (default branch)
git checkout dev
git pull origin dev

# 2. Create one fresh branch from dev (NEVER reuse archived feat/be-* or feat/fe-* branches)
git checkout -b polish/your-change-name

# 3. Build your change and commit logically as you go
git status
git add <your-scoped-files>
git commit -m "polish: concise description of change"

# 4. Sync with dev before opening the PR
git fetch origin
git rebase origin/dev

# 5. Run all 5 required checks before pushing
dotnet csharpier format .
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
node scripts/verify-docs.mjs

# 6. Push your branch and open a PR into dev titled: [POLISH] Concise imperative title
git push -u origin polish/your-change-name
```

---

## Pull request standard (`pr-style`)

A pull request is an engineering record (**why, what changed, what was proven, and what remains uncertain**), never a raw commit log.

### Title rules

- Format: `[<TAG>] <Short imperative title>` — uppercase tag (`[POLISH]`, `[FIX]`, `[DOCS]`, `[QA]`, `[HOTFIX]`, `[DOC-X1]`, `[DOC-X2]`, `[QA-CH1]`, `[QA-CH2]`), sentence-case, imperative, specific, and no trailing period.
- Examples:
  - `[POLISH] Refine event card spacing and mobile filter layout`
  - `[FIX] Guard empty token submission on attendance check-in`
  - `[DOC-X1] Align architecture and COMP 019 mapping with live code`
  - `[QA-CH1] Record Criteria for Finals manual test results`
- If the title needs **"and"** to cover two unrelated changes, split the PR into two smaller PRs. GitHub Issues are optional for roadmap tasks (used mainly for QA bug reports).

### Required section order

Every PR uses [`.github/PULL_REQUEST_TEMPLATE.md`](../.github/PULL_REQUEST_TEMPLATE.md) in this exact order:

```text
Summary → Changes → [Breaking Changes] → [Screenshots] → Testing & Verification → Additional Notes
```

Do not add extra headings (`Motivation`, `Description`, `What/Why/How`, `Risks`, `Checklist`) and remove empty or unused optional sections before publishing.

| Section | Required? | What to write |
| --- | --- | --- |
| **Summary** | Always | 2–4 sentences covering what the PR accomplishes, why it is needed, and the resulting state. Add `Closes #N` only when every acceptance criterion is met; otherwise use `Related: #N`. |
| **Changes** | Always | Group behavior, boundaries, schema migrations, and operational impact under only applicable labels (`Added`, `Updated`, `Fixed`, `Removed`, `Archived`, `Deprecated`, `Security`). Avoid file lists or commit hashes. |
| **Breaking Changes** | Conditional | Include only when behavior or schema breaks compatibility; include exact migration steps and rollback notes. |
| **Screenshots** | Conditional | Include before/after images at the same viewport for visible UI changes. Redact real names, emails, and student numbers. |
| **Testing & Verification** | Always | Use `- [x]` **only** for checks you actually executed, pairing each command with its real result. |
| **Additional Notes** | Always | State pending acceptance work, unrun checks, schema migrations reviewers must apply, or environment limits. Write `None.` only if nothing applies. |

<details>
<summary>Example filled-in pull request (`[FIX] Guard empty token submission on attendance check-in`)</summary>

```markdown
## Summary

Prevents blank attendance check-in submissions from triggering an ambiguous lookup on the organizer scanner screen and returns a clear validation message instead. This addresses a QA usability finding on mobile scanners without altering live route contracts.

Closes #42

## Changes

- Fixed
  - Trimmed and rejected empty `token` submissions in `AttendanceController.CheckIn` (`POST /Attendance/CheckIn`) with a `TempData["ErrorMessage"]` prompt and focus preserved on the scan input.
- Added
  - NUnit integration test in `AttendanceTests` verifying empty token rejection preserves existing check-in counts.

## Testing & Verification

- [x] `dotnet csharpier check .`: passed; zero formatting diffs.
- [x] `dotnet build CCIScovery.sln --configuration Release /warnaserror`: passed; 0 warnings, 0 errors.
- [x] `dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal`: 270 tests passed under NUnit Adapter.
- [x] `node scripts/verify-docs.mjs`: passed; 0 stubs, 0 broken links.
- [x] Manual verification: Windows 11 + MSSQLLocalDB; submitted empty scanner form as `org.awscc@cciscovery.local` and confirmed the validation toast appeared with zero database writes.

## Additional Notes

- No EF Core migration or configuration change is required.
```

</details>

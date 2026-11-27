# Branching & Pull Request Guide

CCIScovery uses a **one-branch-per-task** (**One Task ID = One Branch = One PR**) workflow paired with [`docs/roadmap.md`](roadmap.md) and a structured pull request template ([`.github/PULL_REQUEST_TEMPLATE.md`](../.github/PULL_REQUEST_TEMPLATE.md)) so every change is reviewable in one sitting and maps cleanly to COMP 019's Git evaluation rubric.

## Branching model

| Branch | Purpose | Rule |
| --- | --- | --- |
| `prod` | Protected production and final-demo release branch | Pull requests only from `dev`; protected by GitHub branch ruleset (see below) |
| `dev` | **Default branch** and shared integration branch for completed features | Pull requests from feature/fix/docs branches |
| `feat/<task-id>-<short-name>` | One Task ID from `docs/roadmap.md` (backend Stage 1 or frontend Stage 2) | Created from latest `dev` |
| `fix/<short-name>` | Targeted bug fix (optionally referencing a QA bug issue) | Created from latest `dev` |
| `docs/<task-id>-<short-name>` | Documentation or QA Task ID updates | Created from latest `dev` |

### `prod` branch protection ruleset (GitHub Settings → Rules → Rulesets)

Apply these rules on `prod` once the remote repository is created:
- Restrict deletions and block force pushes.
- Require a pull request before merging (minimum 1 approval, dismiss stale approvals on new commits).
- Require status checks to pass (`build-and-test` from `.github/workflows/ci.yml`) and require branches to be up to date before merging.
- Require conversation resolution before merging.

### Example feature branch names (2-stage parallel workflow)

- `feat/be-l1-registrations-create-cancel` (Levy Delos Reyes: Track A student registration and seat updates)
- `feat/be-c1-org-draft-create-edit` (Charles Galano: Track B organization `Draft` event creation and editing)
- `feat/be-c3-admin-events-moderation` (Charles Galano: Track B administrator approval and return workflow)
- `feat/be-l5-attendance-qr-checkin` (Levy Delos Reyes: Track A QR ticket and organizer check-in scanner)
- `feat/fe-a1-design-shell` (Alex Berin: Stage 2 shared design system, `_Layout.cshtml`, `wwwroot/css/`, and `wwwroot/js/`)
- `feat/fe-a2-events-discovery` (Alex Berin: Stage 2 Event Discovery & Details UI polish)

## Creating a branch per task (step by step)

From the repository root (`cciscovery/`):

```powershell
# 1. Start from the latest dev branch (default branch)
git checkout dev
git pull origin dev

# 2. Create one branch for your assigned Task ID
git checkout -b feat/be-l1-registrations-create-cancel

# 3. Build your feature and commit logically as you go
git status
git add src/CCIScovery.Web/Controllers/RegistrationsController.cs src/CCIScovery.Web/Models/ViewModels/RegistrationViewModels.cs tests/CCIScovery.Tests/Integration/RegistrationsTests.cs
git commit -m "feat(be-l1): add student event registration create and cancel"

# 4. Sync with dev before opening the PR
git fetch origin
git rebase origin/dev

# 5. Run all 5 required checks before pushing
dotnet csharpier format .
dotnet csharpier check .
dotnet build CCIScovery.sln --configuration Release /warnaserror
dotnet test CCIScovery.sln --no-build --configuration Release --verbosity normal
node scripts/verify-docs.mjs

# 6. Push your feature branch and open a PR into dev titled: [BE-L1] Add student registration create and cancel
git push -u origin feat/be-l1-registrations-create-cancel
```

## Pull request standard (`pr-style`)

A pull request is an engineering record (**why, what changed, what was proven, and what remains uncertain**), never a raw commit log.

### Title rules

- Format: `[<TASK-ID>] <Short imperative title>` — uppercase Task ID in square brackets, sentence-case, imperative, specific, and no trailing period.
- Examples:
  - `[FE-A1] Implement design system foundation and shared shell`
  - `[BE-L1] Add student registration create and cancel`
  - `[BE-C1] Add organization dashboard and draft event CRUD`
- If the title needs **"and"** to cover two unrelated features, split the PR into two smaller PRs. GitHub Issues are optional for roadmap tasks (used mainly for QA bug reports).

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
<summary>Example filled-in pull request</summary>

```markdown
## Summary

Adds student event registration so signed-in students can register for approved events and cancel existing registrations. This completes the core student participation step and enforces real-time seat updates on the Event Details page.

Closes #14

## Changes

- Added
  - Student registration creation (`POST /Registrations/Create`), cancellation (`POST /Registrations/Cancel/{id}`), and personal list (`GET /Registrations/Mine`) in `RegistrationsController` and `Views/Registrations/`.
  - Cryptographic `CheckInToken` generation per confirmed registration.
  - Integration tests covering registration, seat decrement, duplicate rejection, cancellation, and cross-user denial.
- Updated
  - Enabled the live registration form button on `Views/Events/Details.cshtml` for authenticated students.

## Testing & Verification

- [x] `dotnet csharpier check .`: passed; 57 files checked, 0 diffs.
- [x] `dotnet build CCIScovery.sln --configuration Release /warnaserror`: passed; 0 warnings, 0 errors.
- [x] `dotnet test CCIScovery.sln --no-build --configuration Release`: 56 tests passed.
- [x] `node scripts/verify-docs.mjs`: passed; 0 stubs, 0 broken links.
- [x] Manual verification: Windows 11 + MSSQLLocalDB; registered as `student@cciscovery.local`, verified seats left dropped from 39 to 38, and verified a second submit showed a duplicate warning.

## Additional Notes

- No new EF Core migration is required; uses existing `Registrations` table and `UNIQUE (UserId, EventId)` index.
- QR ticket rendering is deferred to the `Attendance` feature (#16).
```

</details>

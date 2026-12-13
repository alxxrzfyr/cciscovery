## Summary

<!--
PR Title format: [<TAG>] <Short imperative title>
Examples:
- [POLISH] Refine event card spacing and mobile filter layout
- [FIX] Guard empty token submission on attendance check-in
- [DOC-X1] Align architecture and COMP 019 mapping with live code
- [QA-CH1] Record Criteria for Finals manual verification results

Two to four sentences:
- What does this PR accomplish?
- Why is it needed?
- What is the resulting state?

Describe the PR as a whole. Do not repeat the Changes section.
GitHub Issues are optional for roadmap tasks (used mainly for QA bug reports). Open as a draft if the PR is not ready.
-->

[Concise summary.]

<!-- Optional:
Closes #123
Related: #123
-->

## Changes

- Added
  - [New functionality, capability, validation, tests, documentation, or infrastructure.]
- Updated
  - [Meaningful changes to existing behavior, architecture, workflows, or implementation.]
- Fixed
  - [Previously incorrect behavior that is now correct.]
- Removed
  - [Functionality, code, data, dependencies, or documentation intentionally removed.]

<!--
Keep only categories that apply.
Added: something new exists.
Updated: intended existing behavior changed.
Fixed: previous behavior was incorrect.
Removed: something no longer exists.
Deprecated, Archived and Security: add only when genuinely applicable.
Mention schema changes (new migration name) and any new seed data here.
-->

<!-- Optional for compatibility-breaking changes (for example a migration that needs a database reset):

## Breaking Changes

- [What breaks and who or what is affected.]
- Migration: [Required migration or upgrade steps.]
-->

<!-- Optional for visible UI changes:

## Screenshots

### Before

[Image or recording]

### After

[Image or recording]

Use the same viewport for both. Redact real names, emails and student numbers.
-->

## Testing & Verification

- [x] `dotnet csharpier check .`: passed; zero formatting diffs.
- [x] `dotnet build CCIScovery.sln --configuration Release /warnaserror`: passed; [result].
- [x] `dotnet test CCIScovery.sln --no-build --configuration Release`: [N] tests passed.
- [x] `node scripts/verify-docs.mjs`: passed; zero stub markers or broken links.
- [x] Manual verification: [environment, scenario, and observed result].

<!--
Record only what was actually performed. Use [x] only for completed checks.
Prefer: check + outcome + useful evidence.

Do not mark work complete if it was not performed.
Put pending or unavailable verification under Additional Notes.
-->

## Additional Notes

- [Remaining acceptance work, limitation, risk, or unverified assumption.]
- [Migration to apply, seed data change, or environment setting reviewers need.]

<!--
Answer: what would someone incorrectly assume was complete if this section did not exist?
Write "None." only when there is genuinely nothing to add.
-->

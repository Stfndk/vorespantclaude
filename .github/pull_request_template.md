<!--
  Vores Pant — Pull request
  Keep this short. Use the checkboxes to show you've thought about each angle.
-->

## What
<!-- One paragraph. What does this PR change? -->

## Why
<!-- Link the driver: journey (JRN-NNN), task (TASK-NNN), bug id, or incident. -->
Closes:

## How
<!-- Notable design choices, deviations from the task spec, or files that reviewers should look at first. -->

## Screenshots / recordings
<!-- Required for any user-visible change (web portal or mobile). Delete if not applicable. -->

## Checklist
- [ ] Code follows `implementation/standards/coding-conventions.md`
- [ ] New/changed code has matching tests
- [ ] Tests pass locally (`dotnet test` or `npm test`)
- [ ] Docs updated where touched (service `docs/`, `docs/adr/`, runbooks)
- [ ] No new warnings from lint / CSharpier / ESLint
- [ ] Feature flags / config toggles documented in `docs/configuration.md`
- [ ] No secrets, connection strings, or PII in the diff
- [ ] If DB: migration added under `db/migrations/` and is reversible (or marked irreversible with reason)
- [ ] If infra: Bicep `az bicep build` is clean and `what-if` reviewed in PR comments
- [ ] CODEOWNERS resolved to the right reviewer

## Rollout
<!-- Anything ops needs to know: env-specific config, backfill scripts, comms, feature flag defaults. -->

## Definition of done
<!-- Reference `implementation/standards/definition-of-done.md` — if this PR doesn't meet DoD, explain why. -->

# Runbook — CI is stuck

**When to use:** a PR's CI run hasn't progressed in > 5 minutes, or a specific job is repeatedly failing for reasons that don't match the code change.

**Owner:** The PR author runs steps 1–3; escalate to platform-lead if not resolved.

## 1. Re-read the failing job's logs

Every job ends with a clear error most of the time. Check in this order:

- **Red "Setup .NET" step** → composite action in `.github/actions/setup-dotnet` is broken or the cache is corrupt. Re-run with "Re-run all jobs" first.
- **Red "Lint" step** → run `dotnet csharpier services` locally, commit the changes.
- **Red "Unit tests"** → run the failing test locally; if it's flaky, open a ticket and tag with `ci-flake`.
- **Red "Integration tests"** → the SQL service container may not be healthy. Check the "Initialize containers" step logs in the workflow output.
- **Red "Image · api" Trivy step** → a new HIGH/CRITICAL vuln was published against the base image. Update the base image in `services/*/Dockerfile` (usually bumping to the latest `aspnet:8.0-alpine` tag).
- **Red "security"** → gitleaks or semgrep caught something. If it's a false positive, add it to `.gitleaks.toml` allowlist with a comment, or add a `// nosemgrep: <rule-id>` directive.

## 2. The job is "Queued" forever

- Check org-level runner availability. Free minutes may be exhausted on the DRS account — ask platform-lead to confirm the billing dashboard.
- Cancel the run and re-trigger with **empty commit**:

  ```bash
  git commit --allow-empty -m "chore: nudge CI" && git push
  ```

## 3. The job starts but hangs on a specific step

- `npx playwright install --with-deps` hanging: the action cache may be stale. Add `actions/cache` skip on the next push by bumping its key suffix.
- `az acr build` hanging: ACR might be mid-rotation on a replication. Re-run once.
- `azure/login` hanging: confirm the GitHub Environment still has the right `AZURE_CLIENT_ID` variable — if someone recreated the App Registration, the client-id changes.

## 4. Escalate

If none of the above: ping `@drs-dk/vorespant-platform` in Teams with:

1. PR link
2. Workflow run URL
3. Which step is stuck/failing
4. Any recent repo-config changes (Environments, secrets, branch protection)

## 5. Nuclear option

A full CI reset, only with platform-lead approval:

```bash
gh run cancel <run-id>
gh cache delete --all           # wipes actions caches (will re-warm)
gh run rerun <run-id>
```

Never force-merge a PR by disabling branch protection — escalate instead.

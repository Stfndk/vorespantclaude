# Repository setup — vorespant monorepo

This page covers the one-off GitHub configuration that can't be committed as code:
repo creation, branch protection, GitHub Environments, and required status checks.
Run through it once per environment when bootstrapping, then keep this page updated
if the rules ever change.

## Prereqs

- Owner or admin on the `drs-dk` GitHub organisation
- [`gh`](https://cli.github.com/) CLI logged in (`gh auth login`)
- Commit signing configured for every contributor (see `docs/devops/signed-commits.md`)

## 1. Create the repository

```bash
gh repo create drs-dk/vorespant \
  --private \
  --description "Vores Pant — modular monolith + apps + infra monorepo" \
  --gitignore "VisualStudio" \
  --disable-wiki \
  --confirm
```

Then push the initial scaffold:

```bash
cd vorespant
git init && git branch -M main
git add . && git commit -m "chore: initial scaffold"
git remote add origin git@github.com:drs-dk/vorespant.git
git push -u origin main
```

## 2. Teams

Create the following GitHub teams under `drs-dk` and grant them write access to
the repo. CODEOWNERS references these team slugs exactly.

| Team | Members | Purpose |
|------|---------|---------|
| `vorespant-platform` | Platform lead + senior backend | Default reviewer, infra owner |
| `vorespant-backend`  | Backend engineers | Service code reviews |
| `vorespant-web`      | Web engineers | `apps/web/` reviews |
| `vorespant-mobile`   | Mobile engineers | `apps/mobile/` reviews |
| `drs-integration`    | Integrations squad | DIS adapter co-owner |

## 3. Branch protection — `main`

```bash
gh api -X PUT "repos/drs-dk/vorespant/branches/main/protection" -f required_pull_request_reviews.required_approving_review_count=1 \
  -f required_pull_request_reviews.require_code_owner_reviews=true \
  -f required_pull_request_reviews.dismiss_stale_reviews=true \
  -f required_status_checks.strict=true \
  -F required_status_checks.contexts='["ci / changes","ci / dotnet (api)","ci / dotnet (dis-adapter)","ci / dotnet (notifications-worker)","ci / dotnet (jobs)","ci / web","ci / mobile","ci / infra","ci / security","codeql / Analyze (csharp)","codeql / Analyze (javascript-typescript)"]' \
  -f enforce_admins=true \
  -f required_signatures.enabled=true \
  -f required_linear_history.enabled=true \
  -F allow_force_pushes=false \
  -F allow_deletions=false
```

Rules enforced:

- At least 1 code-owner review required, stale reviews dismissed on new pushes
- All status checks in `required_status_checks.contexts` must be green
- Signed commits required
- Linear history required (no merge commits — use squash or rebase)
- Admins are **not** exempt (matches security standard)
- No force pushes, no branch deletions

## 4. GitHub Environments

Three environments — each gets its own `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`,
`AZURE_SUBSCRIPTION_ID` as **Variables** (not Secrets — they are not credentials).

| Environment | Deployment branch | Required reviewers | Wait timer |
|-------------|-------------------|--------------------|------------|
| `dev` | any | none | 0 |
| `staging` | `main` only | none (auto) | 0 |
| `production` | `main` only | tech-lead + platform-lead (2 of 2) | 5 min cooldown |

Set these via `gh api`:

```bash
gh api -X PUT repos/drs-dk/vorespant/environments/staging \
  -f deployment_branch_policy.protected_branches=true

gh api -X PUT repos/drs-dk/vorespant/environments/production \
  -f deployment_branch_policy.protected_branches=true \
  -F wait_timer=300 \
  -F reviewers='[{"type":"Team","id":<tech-lead-team-id>},{"type":"Team","id":<platform-lead-team-id>}]'
```

## 5. Security

```bash
# Dependabot — config lives in .github/dependabot.yml (already committed)
gh api -X PUT repos/drs-dk/vorespant/vulnerability-alerts
gh api -X PUT repos/drs-dk/vorespant/automated-security-fixes

# CodeQL — enabled via the codeql.yml workflow. Default alerts go to the Security tab.

# Secret scanning
gh api -X PATCH repos/drs-dk/vorespant \
  -F security_and_analysis.secret_scanning.status=enabled \
  -F security_and_analysis.secret_scanning_push_protection.status=enabled
```

## 6. PR settings

- Default merge strategy: **Squash** (produces a linear history, one commit per PR on `main`)
- Auto-delete merged branches: on
- Allow auto-merge: on (so a PR can wait for status checks then self-merge)

```bash
gh api -X PATCH repos/drs-dk/vorespant \
  -F allow_squash_merge=true \
  -F allow_merge_commit=false \
  -F allow_rebase_merge=false \
  -F delete_branch_on_merge=true \
  -F allow_auto_merge=true
```

## 7. Verify

1. Open a draft PR from a feature branch
2. Confirm that CODEOWNERS requests the correct team as reviewer
3. Confirm that the PR cannot be merged until all required checks pass
4. Confirm an unsigned commit is rejected on push

If any step fails, fix the config and re-run the corresponding `gh api` call — the
branch-protection API is idempotent.

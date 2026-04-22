# CI/CD overview

Single source of truth for how code gets from a PR to production.

## Pipelines

| Workflow | Trigger | Purpose |
|----------|---------|---------|
| `ci.yml` | PR, push to main | Quality gate: lint, type, unit, integration, Bicep what-if, image build + Trivy scan, gitleaks, semgrep |
| `codeql.yml` | PR, push, weekly | CodeQL security analysis for C# and TypeScript |
| `deploy.yml` | Push to main, manual | Build → what-if → migrate → update ACA → smoke → Teams/PagerDuty notification |
| `rollback.yml` | Manual | Image-swap rollback with smoke verification |
| `pr-preview.yml` | PR (`apps/web/**`) | Azure Static Web Apps preview per PR |
| `hello.yml` | Manual | WIF smoke test against dev/staging/prod |

## Flow — PR to prod

```
PR opened  ─►  ci.yml  (all checks required) ─►  review + approve
                                                      │
                                                      ▼
                                                   merge
                                                      │
                                                      ▼
                                     deploy.yml :: build-push (ACR)
                                                      │
                                                      ▼
                                     deploy.yml :: bicep-what-if (staging)
                                                      │
                                                      ▼
                                     deploy.yml :: migrate-staging  (ACA Job)
                                                      │
                                                      ▼
                                     deploy.yml :: deploy-staging  (az containerapp update)
                                                      │
                                                      ▼
                                     deploy.yml :: smoke-staging  (curl + Playwright)
                                                      │
                                                      ▼
                        ⏳  GitHub Environment approval (tech + platform lead)  ⏳
                                                      │
                                                      ▼
                                     deploy.yml :: migrate-prod + deploy-prod + smoke-prod
                                                      │
                                                      ▼
                                              Teams #vorespant-alerts
```

## Runtime targets

| Stage | Target |
|-------|--------|
| `ci.yml` total wall time (warm) | < 12 min |
| Merge → staging live | < 10 min |
| Staging approved → prod live | < 30 min |
| Rollback (manual trigger → healthy) | < 5 min |

If a run consistently breaches these, escalate to platform-lead and cut a ticket.

## Required status checks on `main`

Configured by `docs/devops/repo-setup.md`. The consolidated `ci / status` job is the single gate — it passes only if every upstream job succeeded or was correctly skipped.

## Secrets, variables, and tokens

| Kind | Location | Example |
|------|----------|---------|
| Azure creds | **None stored** — WIF | `vars.AZURE_CLIENT_ID_*`, `vars.AZURE_TENANT_ID` |
| SWA deploy token | Key Vault | `kv-vorespant-staging-we/SwaDeploymentToken-Preview` |
| Teams webhook | GitHub Secret | `secrets.TEAMS_VORESPANT_ALERTS_WEBHOOK` |
| PagerDuty routing key | GitHub Secret | `secrets.PAGERDUTY_ROUTING_KEY` |
| Staging smoke creds | GitHub Secret (Env: staging) | `secrets.STAGING_SMOKE_USER`, `secrets.STAGING_SMOKE_PASSWORD` |

Everything else comes from Key Vault at container start via Bicep.

## Caching

- NuGet: `~/.nuget/packages` keyed by csproj + lockfile hashes (composite action).
- `.dotnet/tools`: keyed by `.config/dotnet-tools.json`.
- npm: built-in to `actions/setup-node` via `cache: 'npm'`.
- ACR build: uses BuildKit's inline cache when available.

## Troubleshooting

- **`AADSTS70021`** on `azure/login` — federated credential subject mismatch. Check `docs/devops/workload-identity.md`, verify branch name and Environment name match exactly.
- **Trivy fails on a known vuln** — check the CVE against the Trivy output, update the base image in the service's Dockerfile, and re-run. If truly unfixable, annotate `.trivyignore` with justification + expiry (max 30 days).
- **`az containerapp update` timeout** — revision provisioning can take 2–3 min on cold env. Our retries wait up to 5 min. Anything longer is usually ACR pull auth or broken probe configuration.

See `docs/devops/ci-triage.md` for the CI-stuck runbook.

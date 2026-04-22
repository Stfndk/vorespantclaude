# Front Door WAF — exclusions and tuning log

Every entry in the Front Door WAF that deviates from the Microsoft-shipped defaults is
documented here with **who added it**, **why**, and **when it expires**. The PR check
`scripts/audit-waf-exclusions.ps1` fails if any expired exclusions are still present.

**Default posture.** `Microsoft_DefaultRuleSet 2.1` + `Microsoft_BotManagerRuleSet 1.0`
with mode `Prevention` in prod and `Detection` in non-prod. Baseline rules block;
exclusions are the exception, not the rule.

---

## Current exclusions

### (none on first deploy)

We ship the WAF with zero policy-level exclusions. Every future exclusion must be raised
via PR with the below template.

---

## Rule overrides (sub-rule tuning)

### DefaultRuleSet / SQLI / 942110 — "SQL Injection via URI"

- **Current action:** `Log` (both prod and non-prod)
- **Reason:** Rule fires on URL-encoded single-quote characters in legitimate query
  strings (e.g. `O'Brien` in a store-name search). Pure-block produces a 403 with no
  clear diagnostic for the user.
- **Replacement mitigation:** The API accepts store-name filters only from authenticated
  calls, and the Entity Framework query surface is parameterised — SQLI via query string
  is not reachable even when the WAF doesn't block the input pattern.
- **Review date:** 2026-07-01 (ADR-007 will move this to `Block` once we have enough
  telemetry to tune exclusions for known false positives).

---

## Custom rule reference

### RateLimitAuth (priority 10)
- 600 requests per IP per 5-minute window against `/api/v1/auth/*`.
- Block on threshold breach.
- Rationale: auth endpoints are the highest-value attack surface — credential stuffing,
  token-forge attempts. 600/5min is >10× the highest legitimate per-user traffic we've
  seen in load tests.

### RateLimitGlobal (priority 20)
- 6000 requests per IP per 5-minute window across all endpoints.
- Block on threshold breach.
- Rationale: catches crawlers and scripted probing before they exhaust origin capacity.
  Legitimate web browsers produce well under 1000 req / 5 min even in heavy use.

### GeofenceEEA (priority 30)
- Allow-list of 30 EEA country codes.
- Block requests from any other country.
- Rationale: the product only serves Danish stores; there is no legitimate cross-Atlantic
  traffic. Exceptions are handled case-by-case (e.g. travelling staff) via
  `DRS_VorespPant_Geofence_Bypass` group membership — see identity config.

### PathAllowList (priority 40)
- Allow `/api`, `/api/*`, `/auth-redirect`, `/logout`, `/robots.txt`, `/favicon.ico`,
  and the root `/`.
- Block everything else.
- Rationale: shrinks the attack surface dramatically — fuzzers can't enumerate what
  doesn't respond. Expansion requires a PR against this file + a Bicep change.

---

## Adding a new exclusion (template)

```markdown
### <Rule Set> / <Rule Group> / <Rule Id> — "<Rule name>"

- **Action:** exclusion / override / log / block
- **Owner:** @github-handle
- **Reason:** <what was the false positive, when was it observed>
- **Replacement mitigation:** <how is the underlying attack still prevented>
- **Review date:** YYYY-MM-DD (≤ 6 months from creation)
- **Incident ticket:** <link to ticket that surfaced the issue>
```

Rules of engagement:

1. **Exclusions expire.** Every entry must have a review date no more than 6 months out.
   The audit script fails CI when an expired entry remains.
2. **Add a replacement mitigation.** Never "turn off the rule and move on". Ask: what
   stops the attack the rule was preventing?
3. **Scope the exclusion tightly.** Exclude by URI pattern + match variable + selector,
   not wholesale.
4. **Document the incident.** Every exclusion is tied to a real trigger; the ticket
   link lets future reviewers understand the context.

---

## Tuning workflow

1. Deploy the WAF in `Detection` mode in staging first. Let it collect 2 weeks of
   WAF-log entries.
2. Query `AzureDiagnostics | where Category == "FrontdoorWebApplicationFirewallLog"` to
   surface false-positive candidates.
3. For each candidate, either:
   - Fix the app so it stops tripping the rule.
   - Add a narrow exclusion per the template above.
4. Flip staging to `Prevention` and re-run the integration + smoke test suites.
5. Promote to prod once the staging run is clean for 24 h.

Never skip steps 1–4 on the way to prod — false positives in prod cause pager noise and
customer pain.

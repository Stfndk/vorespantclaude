# Vores Pant — Backend API (COMP-005)

The modular monolith that powers the Vores Pant mobile app, web portal, kiosk, and DRS admin surfaces. Clean Architecture layers: `Vorespant.Domain`, `Vorespant.Application`, `Vorespant.Infrastructure`, `Vorespant.Api`.

## Quick links

- [Getting started](getting-started.md)
- [Configuration (env vars)](configuration.md)
- [Health endpoints](health.md)
- [Authentication](authentication.md)
- [Deployment](deployment.md)

## Modules API reference

- [Visits](api/visits.md) — pickup orders + wash-area visits (JRN-003, JRN-004)
- [RVM](api/rvm.md) — alarms + remote reset (JRN-002, GAP-003 quota)
- [Cases](api/cases.md) — service cases + Tomra mirroring (JRN-002a)

## Modules

Each bounded context lives under `src/Vorespant.Api/Modules/` and mirrors the same shape (`Commands/`, `Queries/`, `DTOs/`, `Validators/`, `Endpoints/`):

- Visits (pickup orders) — JRN-003, JRN-004
- Rvm (alarms + service cases) — JRN-002
- Kpi (dashboards + reports) — JRN-005, JRN-008, JRN-009
- Profile (onboarding + staff invites) — JRN-006
- Approvals (GAP-001 ±10% threshold) — JRN-007
- Content (Learning Universe) — JRN-010
- Notifications (preferences, inbox) — JRN-011
- Admin (DRS back office) — JRN-012

All endpoints live under `/api/v1/{module}/…` and require authentication by default (opt-out via `.AllowAnonymous()`).

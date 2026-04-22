# Vores Pant

B2B pickup-ordering and RVM-service application for Dansk Retursystem (DRS) stores.

**Architecture:** ASP.NET Core 8 modular monolith on Azure Container Apps + React Native (Expo) mobile + Next.js 14 web portal.

See [`requirements-workspace/`](../requirements-workspace/) for the full requirements, architecture, UI designs, and implementation plan that drive this codebase.

## Repository Layout

```
vorespant/
├── apps/
│   ├── mobile/                      Expo (React Native)        — COMP-001
│   └── web/                         Next.js 14                 — COMP-002
├── services/
│   ├── api/                         Backend API (modular)      — COMP-005
│   ├── dis-adapter/                 DIS facade (stubbed)       — COMP-007
│   ├── notifications-worker/        Service Bus consumer       — COMP-006
│   ├── jobs/                        Scheduled ACA jobs         — COMP-008
│   └── shared/                      Vorespant.{Common,Data,Messaging,Cache,Storage}
├── infra/
│   ├── modules/                     Reusable Bicep modules
│   └── environments/{dev,staging,prod}
├── db/
│   ├── migrations/                  DbUp SQL scripts
│   └── runner/                      Vorespant.Db.Runner — DbUp host
├── docs/adr/                        Architecture Decision Records
├── .github/workflows/               CI + deploy
├── docker-compose.yml               Local dev stack
└── README.md
```

## Prerequisites

- **Windows 10/11** with **PowerShell 7+** (recommended). Windows PowerShell 5.1 works too — differences are called out inline.
- **.NET 8 SDK** (see `global.json` for exact version)
- **Node.js 20 LTS** + npm 10
- **Docker Desktop for Windows** (WSL 2 backend)
- **Azure CLI** + Bicep extension (for infra work): `winget install Microsoft.AzureCLI`
- **Expo CLI** for mobile: `npm install -g expo`

Verify the toolchain before going further:

```powershell
dotnet --version        # 8.x
node --version          # 20.x
npm --version           # 10.x
docker --version        # any recent
az --version            # any recent
$PSVersionTable.PSVersion   # 7.x preferred
```

All the commands below assume PowerShell and the repo root (`vorespant\`) as the working directory unless stated otherwise:

```powershell
Set-Location "<path-to-repo>\vorespant"
```

---

## Quick Start — Local Dev

Six steps from a cold clone to a fully interactive stack.

### Step 1 — Start the local infrastructure

```powershell
docker compose up -d
```

This brings up the full dev stack in the background:

| Service | Port(s) | Purpose |
|---|---|---|
| `sqlserver` | 1433 | SQL Server 2022 Developer (SA password `Vorespant!Local1`) |
| `redis` | 6379 | Cache + outbox dispatcher leases |
| `azurite` | 10000–10002 | Azure Storage emulator (blob/queue/table) |
| `api` | 8080 | Backend API |
| `dis-adapter` | 8081 | DIS facade in stub mode |
| `notifications-worker` | — | In-memory stub (no Service Bus locally) |

Check the container health:

```powershell
docker compose ps
```

Every row should show `running` / `healthy` (Azurite reports just `running` — it has no healthcheck).

If any container is `unhealthy` or `restarting`, inspect its logs:

```powershell
docker compose logs --tail 100 sqlserver
docker compose logs --tail 100 api
```

### Step 2 — Apply database migrations

The database is empty on first start. Run all eight migrations (`V0001` → `V0007`) via the DbUp runner:

```powershell
$env:SQL_CONNECTION = "Server=localhost,1433;Database=vorespant;User ID=sa;Password=Vorespant!Local1;Encrypt=False;TrustServerCertificate=True;"
dotnet run --project db\runner\Vorespant.Db.Runner.csproj
```

The variable only lives for the current PowerShell window. If you open a new tab, set it again.

Expected output ends with `Upgrade successful` and the list of applied scripts. Preview what would run without actually applying anything:

```powershell
dotnet run --project db\runner\Vorespant.Db.Runner.csproj -- --list
```

> **Note:** the `api` container in `docker compose` does *not* auto-migrate. Re-run this step whenever a new `V####__*.sql` script lands on `main`.

### Step 3 — Verify the backend is healthy

```powershell
curl.exe http://localhost:8080/health/live
curl.exe http://localhost:8080/health/ready
curl.exe http://localhost:8081/health/live
```

Use `curl.exe` (not bare `curl`) in PowerShell — `curl` is an alias for `Invoke-WebRequest`, which has a different output shape. The `/health/ready` endpoint probes SQL + Redis + Storage and should return `Healthy` once migrations are done.

If you prefer native PowerShell:

```powershell
Invoke-RestMethod http://localhost:8080/health/ready
```

### Step 4 — Run the web portal

```powershell
Set-Location apps\web
Copy-Item .env.example .env.local        # first time only
npm install
npm run dev
```

The portal listens on `http://localhost:3000` and proxies API calls to `http://localhost:8080`. Keep this window open — `Ctrl+C` to stop.

### Step 5 — Run the mobile app

Open a **new** PowerShell window and return to the repo root:

```powershell
Set-Location "<path-to-repo>\vorespant\apps\mobile"
npm install
npx expo start
```

In the Expo dev tools:

- `i` — open the iOS Simulator (macOS only — on Windows use a physical iPhone or Android)
- `a` — open the Android Emulator / connected device
- `w` — open in the browser

On a physical device, scan the QR code with the Expo Go app. The default API base URL is `http://localhost:8080` on simulators; for a physical device you must point it at your machine's LAN IP — see `apps\mobile\docs\dev-setup.md`.

### Step 6 — Optional: hot-reload the API directly

Instead of the compose `api` container, run the API in-process under `dotnet watch` so edits rebuild automatically. Leave the data services in Docker:

```powershell
docker compose stop api
docker compose up -d sqlserver redis azurite dis-adapter
dotnet watch --project services\api\src\Vorespant.Api
```

---

## Tearing the Stack Down

```powershell
docker compose down                  # stops containers, keeps volumes
docker compose down -v               # also wipes SQL data + Azurite blobs
```

Wipe everything and start clean:

```powershell
docker compose down -v
docker system prune -f
```

---

## DIS Adapter — Stubbed Sample Data

Until DRS publishes the DIS integration contract (**GAP-005**), the DIS Adapter (`services/dis-adapter`) serves sample data from in-memory stubs:

- `INavisionFacade` returns canned master-data (stores, chains, SKUs)
- `ITomraFacade` returns simulated RVM telemetry and alarm streams
- `IZylincFacade` returns placeholder case and call-log records
- `ICrmFacade` returns sample contact and preference data

Sample data lives in `services\dis-adapter\src\Vorespant.Dis.Api\Stubs\`. When the real DIS contract lands, replace each facade implementation — the rest of the codebase consumes these interfaces and will not need to change.

---

## Common Commands

All from the repo root in PowerShell.

| Task | Command |
|------|---------|
| Build everything | `dotnet build; Push-Location apps\web; npm run build; Pop-Location; Push-Location apps\mobile; npx tsc --noEmit; Pop-Location` |
| Run all .NET tests | `dotnet test` |
| Run web unit tests | `Push-Location apps\web; npm test; Pop-Location` |
| Run web e2e (Playwright) | `Push-Location apps\web; npm run e2e; Pop-Location` |
| Run mobile tests | `Push-Location apps\mobile; npm test; Pop-Location` |
| Format .NET | `dotnet csharpier .` |
| Format TypeScript | `npx prettier --write "**/*.{ts,tsx}"` |
| Deploy infra to dev | `az deployment sub create -l westeurope -f infra\environments\dev\main.bicep` |
| Tail all container logs | `docker compose logs -f` |
| Tail just the API | `docker compose logs -f api` |
| Restart just the API | `docker compose restart api` |
| Preview pending migrations | `dotnet run --project db\runner\Vorespant.Db.Runner.csproj -- --list` |

> **`&&` chaining:** PowerShell 7 supports `cmd1 && cmd2`. Windows PowerShell 5.1 does **not** — use `;` (runs both regardless) or `if ($?) { cmd2 }` (runs the second only if the first succeeded).

---

## Environment Variables

Every service reads environment variables validated at startup and refuses to boot if any required key is missing. Local dev pulls values from `docker-compose.yml`; production comes from Key Vault references wired in Bicep.

To inspect what each service needs, check the `appsettings.json` or `.env.example` inside the service folder. Shared variables used across services:

| Name | Description |
|------|-------------|
| `ASPNETCORE_ENVIRONMENT` | `Development` / `Staging` / `Production` |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | App Insights sink |
| `SQL_CONNECTION` | Full SQL connection string (Entra auth in cloud) |
| `REDIS_CONNECTION` | Redis connection string |
| `SERVICEBUS_CONNECTION` | Service Bus namespace endpoint |
| `STORAGE_ACCOUNT` | Blob storage account name (cloud) |
| `STORAGE_CONNECTION` | Storage connection string (local, points at Azurite) |
| `KEYVAULT_URI` | Key Vault endpoint (cloud only) |
| `ENTRA_EXTERNAL_TENANT` | `vorespant.ciamlogin.com` |
| `ENTRA_WORKFORCE_TENANT` | `dansk-retursystem.dk` |
| `DIS_BASE_URL` | DIS endpoint (empty → stubs active) |
| `GIT_SHA` | Injected by CI into every image |

Set a variable for the current PowerShell window:

```powershell
$env:SQL_CONNECTION = "Server=localhost,1433;Database=vorespant;User ID=sa;Password=Vorespant!Local1;Encrypt=False;TrustServerCertificate=True;"
```

Persist across windows (only applies to *new* windows):

```powershell
[Environment]::SetEnvironmentVariable("SQL_CONNECTION", "<value>", "User")
```

Clear a variable in the current window:

```powershell
Remove-Item Env:SQL_CONNECTION
```

---

## Troubleshooting

**`docker compose up` hangs or times out on SQL Server startup.** Allocate at least 4 GB of memory to Docker Desktop (Settings → Resources). SQL Server 2022 refuses to start below ~2 GB.

**`dotnet run ... db\runner` fails with `Login failed for user 'sa'`.** The container isn't ready yet. Wait for `docker compose ps` to show `sqlserver` as `healthy`, then retry.

**Migrations run but the API still 500s on every request.** Confirm V0007 was applied: `dotnet run --project db\runner\Vorespant.Db.Runner.csproj -- --list` should show no pending scripts. Without V0007, any call that touches `rvm.ServiceCaseAttachment` will fail.

**Expo can't reach the API from a physical device.** Simulators can talk to `localhost`; physical devices can't. Set the `API_BASE_URL` env var (in `apps\mobile\.env`) to `http://<your-LAN-IP>:8080` and make sure Windows Firewall lets inbound traffic on 8080.

**PowerShell rejects `curl -X POST ...` syntax.** Use `curl.exe -X POST ...` (the real curl binary, shipped with Windows 10+) or switch to `Invoke-RestMethod -Method Post -Uri ...`.

**Port already in use.** Something else is on 8080 / 3000 / 1433. Find it with `Get-NetTCPConnection -LocalPort 8080` and stop that process, or change the port mapping in `docker-compose.yml`.

---

## Contributing

Read `..\requirements-workspace\implementation\standards\coding-conventions.md` and `..\requirements-workspace\implementation\standards\definition-of-done.md` before opening a PR.

Conventional Commits required. One reviewer from CODEOWNERS must approve. Squash-and-merge only.

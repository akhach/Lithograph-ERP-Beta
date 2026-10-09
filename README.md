# Lithograph ERP — beta

Internal browser-based ERP for Lithograph (printing, design, fabrication; Armenia). This workspace is a **separate beta**, built fresh beside the prerelease at `D:\Lithograph ERP`, which is read-only reference material.

## Current stage

**F1 — Repository scaffold: implemented; acceptance incomplete** until the database readiness check passes against the beta databases (see "Local database setup"). There are no business tables, migrations, authentication or application features. See `IMPLEMENTATION_STATUS.md` for the exact state.

## Folder map

```text
D:\Lithograph ERP Beta\
├─ README.md                    this file
├─ AGENTS.md                    operating rules and reading order for coding agents
├─ IMPLEMENTATION_STATUS.md     the single status file: what exists, what does not
├─ global.json                  pins the .NET SDK (10.0.401, latest patch)
├─ backend\
│  ├─ Lithograph.slnx
│  ├─ Directory.Build.props     shared build settings (warnings as errors, NuGet lock files)
│  ├─ Directory.Packages.props  central NuGet versions
│  ├─ src\                      Lithograph.Api, .Application, .Domain, .Infrastructure
│  └─ tests\                    Lithograph.UnitTests, Lithograph.IntegrationTests
├─ frontend\                    React + TypeScript + Vite + Material UI placeholder
└─ docs\
   ├─ spec\                     beta specification (authoritative)
   │  ├─ 00_DOCUMENT_INDEX.md           document map and source precedence
   │  ├─ 01_V1_TO_BETA_RECONCILIATION.md  prerelease rules: preserve/extend/replace/retire; reuse candidates
   │  ├─ 02_ARCHITECTURE_PROPOSAL.md    modules, ownership, dependencies, transactions, money and permission design
   │  ├─ 03_DECISION_REGISTER.md        approved decisions, proposed defaults, open questions
   │  └─ 04_IMPLEMENTATION_PLAN.md      dependency-ordered vertical slices with acceptance and evidence
   └─ beta-blueprint\           supplied blueprint v0.1 — overview and reference material (do not edit)
```

## Requirements

- .NET SDK 10.0.401 (runtime 10.0.x) — the SDK is pinned in `global.json`.
- Node.js 22.12 or later (verified with 24.21) and npm.
- PostgreSQL (verified server: local PostgreSQL 18 service on port 5432) for the readiness check.

## Commands (PowerShell)

Backend, from `backend\`:

```powershell
dotnet restore Lithograph.slnx --locked-mode
dotnet build Lithograph.slnx
dotnet test Lithograph.slnx
dotnet test Lithograph.slnx --filter "Category!=Database"   # everything except database-backed tests
dotnet run --project src/Lithograph.Api                     # http://localhost:5180 (Development)
```

Endpoints: `GET /health/live` (process only, no database) and `GET /health/ready` (database connectivity; 503 when unreachable). Errors use `{ code, message, errors }`.

Frontend, from `frontend\` (use `npm.cmd` in PowerShell):

```powershell
npm.cmd ci
npm.cmd run typecheck
npm.cmd run lint
npm.cmd run build
npm.cmd run dev        # http://localhost:5173, proxies /api and /health to the backend
```

## Configuration and secrets

- Connection strings are **never** stored in tracked files. `appsettings*.json` contain none.
- The API reads `ConnectionStrings:Lithograph` (user secrets of `Lithograph.Api`, or the environment variable `ConnectionStrings__Lithograph`). Startup fails with a message naming the key, never its value. In Development the database must be `lithograph_beta_dev`; in Testing `lithograph_beta_test`; other environments may not use either beta name.
- Integration tests read a **separate** setting, `ConnectionStrings:LithographTest` (user-secrets id `lithograph-beta-integration-tests`, or `ConnectionStrings__LithographTest`). The test guard requires the Testing environment, exactly `lithograph_beta_test`, and a target different from the development database (P-18).
- Nothing runs migrations, `EnsureDeleted` or resets on startup.

## Local database setup (PR-01 — required to finish F1)

Do this yourself; do not paste passwords into chat or documents.

1. Create two login roles and the two databases. Open `psql` as an administrator:

   ```powershell
   & "C:\Program Files\PostgreSQL\18\bin\psql.exe" -h localhost -U postgres
   ```

   ```sql
   CREATE ROLE lithograph_beta_dev_owner LOGIN;
   \password lithograph_beta_dev_owner
   CREATE ROLE lithograph_beta_test_owner LOGIN;
   \password lithograph_beta_test_owner
   CREATE DATABASE lithograph_beta_dev OWNER lithograph_beta_dev_owner;
   CREATE DATABASE lithograph_beta_test OWNER lithograph_beta_test_owner;
   REVOKE CONNECT ON DATABASE lithograph_beta_dev FROM PUBLIC;
   REVOKE CONNECT ON DATABASE lithograph_beta_test FROM PUBLIC;
   \q
   ```

   Separate owners mean the test login cannot touch the development database even if a guard failed.

2. Store the connection strings as user secrets, from `backend\`. This prompts for each password so it does not enter PowerShell history:

   ```powershell
   $plain = [Net.NetworkCredential]::new('', (Read-Host "Dev password" -AsSecureString)).Password
   dotnet user-secrets set "ConnectionStrings:Lithograph" "Host=localhost;Port=5432;Database=lithograph_beta_dev;Username=lithograph_beta_dev_owner;Password=$plain" --project src/Lithograph.Api
   $plain = [Net.NetworkCredential]::new('', (Read-Host "Test password" -AsSecureString)).Password
   dotnet user-secrets set "ConnectionStrings:LithographTest" "Host=localhost;Port=5432;Database=lithograph_beta_test;Username=lithograph_beta_test_owner;Password=$plain" --id lithograph-beta-integration-tests
   Remove-Variable plain
   ```

3. Verify:

   ```powershell
   dotnet test Lithograph.slnx    # DatabaseReadinessTests must report Passed, not Skipped
   dotnet run --project src/Lithograph.Api
   # in a second window:
   Invoke-WebRequest http://localhost:5180/health/ready -UseBasicParsing   # expect 200
   ```

## Next task

Finish the F1 database checks above. After F1 is complete, the next slice is **F2 — Shared UI foundation** (`docs/spec/04_IMPLEMENTATION_PLAN.md`), which needs P-01 and P-17 confirmed. F3 (platform transaction infrastructure and authentication) needs P-05, P-06 and P-24…P-26 accepted or amended.

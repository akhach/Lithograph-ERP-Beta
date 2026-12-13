# Lithograph ERP — beta

Internal browser-based ERP for Lithograph (printing, design, fabrication; Armenia). This workspace is a **separate beta**, built fresh beside the prerelease at `D:\Lithograph ERP`, which is read-only reference material.

## Current stage

**C4 — Formula engine: complete as a pure library.** Templates, the designer, and order calculations are not built. See `IMPLEMENTATION_STATUS.md` for the exact state.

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

Backend, from `backend\`. Full database-backed test runs require explicit `ASPNETCORE_ENVIRONMENT=Testing` and, if set, `DOTNET_ENVIRONMENT=Testing` in the test process before fixture migration or reset (P-18). Use a separate shell from Development. The Office profile is disabled (A-DEP-10).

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
npm.cmd test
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

## File storage and backups

Development image storage is `D:\LithographBetaFiles\dev`, set by `Files:StoragePath` in `appsettings.Development.json` (A-FIL-01). That directory is outside this repository and outside the web root. It is not created by Git. The API creates it on startup and refuses to start if it cannot write a probe file there. Automated tests use a different directory under the system temporary folder and cannot erase the development directory.

Accepted images are JPEG, PNG, and WebP, judged from the file content (A-FIL-02). One image is at most 10,485,760 bytes (A-FIL-03). Uploading the same bytes again creates another file record (A-FIL-04). A file that has never been attached is removed 24 hours after it was uploaded. Detach keeps the bytes and does not give the uploader access again; that file is removed 24 hours after detachment. Cleanup reads a bounded set of database rows when an upload starts. It does not scan the image directory.

Cleanup of files that already have a database row is retryable. A crash that leaves a file in the directory with no metadata row is not found by that cleanup. Those files need a separate reconciliation procedure, which has not been added. A consistent backup is the database and the image directory from the same moment (A-FIL-05). Stop the API, then dump `lithograph_beta_dev` and copy `D:\LithographBetaFiles\dev`. Restore both together, with the API still stopped, before starting it again. Restoring only the dump or only the directory is not a consistent restore. No scheduled backup is installed. A restore drill has not been run.

```powershell
# Stop the API first. Do not put the database password in the command line.
& "C:\Program Files\PostgreSQL\18\bin\pg_dump.exe" -h localhost -U lithograph_beta_dev_owner -d lithograph_beta_dev -F c -f C:\Backups\lithograph_beta_dev.dump
Copy-Item -Recurse D:\LithographBetaFiles\dev C:\Backups\files-dev
```

## Next task

C3 is complete. Supplier quotations and internal rates are on Purchasing → Supplier prices (A-PUR-02, A-PUR-10…17). Reading them uses `purchasing.view_supplier_prices`. Creating and revising them uses `purchasing.manage_supplier_prices`. A quotation is not a cost or a payable. The C3 portions of Q-05, Q-14, and Q-32 are recorded. Recoverable-tax cost treatment stays open for B1. Quantity-break matching and price-basis conversion stay open for C7. Display rounding for currencies other than AMD stays open. Customer agreed prices stay AMD-only (A-PRC-15). Q-10, Q-11, and Q-33 stay open. W8's normal-mouse drag check is still pending. W10 still waits on Q-23.

The calculator review recorded fractional supplier quantities (A-PUR-18) and the calculator rules A-CAL-07…14, which resolve Q-15. The C4–C7 design is in `docs/spec/modules/calculation.md`. **C3a — Fractional supplier quantities** is complete (A-PUR-18). **C4 — Formula engine** is complete as a pure library, engine version 2.0 (A-CAL-07…13, P-39…P-43). **C5 — Calculator templates** is complete as a backend foundation (P-32, A-CAL-15…18). It is not production-ready and has no designer UI. **C6 — Calculator designer** waits on Q-42(a). Q-42, Q-44, Q-06, Q-12, Q-14 matching, and Q-26 stay open.

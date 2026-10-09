# Implementation status — Lithograph ERP beta

Last updated: 9 October 2026 (F1 task).

## Current slice

**F1 — Repository scaffold: implemented; acceptance INCOMPLETE.**

One F1 acceptance check has not run: database readiness against `lithograph_beta_dev` / `lithograph_beta_test`. No beta databases or credentials are configured (PR-01). The test reports **Skipped**, not Passed. F1 is complete only after the steps in `README.md` → "Local database setup" are done and that test passes.

F0 (specification baseline) remains a draft under review. The F1 task corrected the documents (revision 2.1) and authorized F1 only; it did not approve the other proposals or answer open questions.

## F1 acceptance checks

| Check | Result |
|---|---|
| Backend builds (warnings as errors) | Passed — 0 warnings, 0 errors (`dotnet build --no-incremental`) |
| Locked-mode NuGet restore | Passed |
| Frontend type-check, lint (0 warnings allowed), production build | Passed |
| Liveness healthy without a database | Passed — integration test and live Kestrel run (`200 {"status":"Healthy"}`) |
| Readiness unhealthy when the database is unreachable, without leaking connection details | Passed — integration test and live run (`503`, fixed message; log contains exception type only) |
| Startup refuses missing or wrong connection setting without echoing it | Passed — unit tests, integration tests, live run in Development without secrets |
| Test-database guard (Testing environment, separate setting, exact name, not the development database) | Passed — 16 guard test cases |
| Architecture dependency rules | Passed — 10 tests; demonstrated failing with a temporary forbidden `Npgsql` reference in Application, then reverted (diff against staged state empty) |
| Standard error shape (404, 500 without exception detail, 400 validation) | Passed — integration tests and live 404 |
| **Readiness healthy against the beta database** | **Not run — no database or credentials configured (PR-01)** |
| Fresh clone builds | Passed — clone of commit `9deb80d` into a temporary folder: locked restore, build (0 warnings), tests (25 / 23 + 1 skipped), `npm ci`, type-check, lint, build |

Test totals at last run: UnitTests 25 passed; IntegrationTests 23 passed, 1 skipped (`DatabaseReadinessTests`, not configured).

## What exists

| Item | State |
|---|---|
| Git repository on `main` | Initialized in F1; no remote |
| `backend/` | Solution with Api, Application, Domain, Infrastructure, UnitTests, IntegrationTests; liveness/readiness endpoints; error shape; startup configuration validation; test guard; architecture tests |
| `frontend/` | Vite + React + TypeScript + MUI placeholder page; lint, type-check, build scripts |
| Lockfiles | `backend/**/packages.lock.json`, `frontend/package-lock.json` |
| `docs/spec/` | Revision 2.1 (F1 task corrections to `02`, `03`, `04`) |

Pinned versions: .NET SDK 10.0.401; Npgsql 10.0.3; Microsoft.AspNetCore.Mvc.Testing 10.0.12; Microsoft.NET.Test.Sdk 18.10.1; xunit.v3 3.2.2; xunit.runner.visualstudio 3.1.5; react / react-dom 19.3.0; @mui/material 9.5.0; @emotion/react 11.14.0; @emotion/styled 11.14.1; vite 8.3.4; @vitejs/plugin-react 6.1.2; typescript 6.0.3; eslint 10.12.0; @eslint/js 10.0.1; typescript-eslint 8.71.1; eslint-plugin-react-hooks 7.1.1; eslint-plugin-react-refresh 0.5.7; globals 17.13.0; @types/react / @types/react-dom 19.3.0; @types/node 24.19.1.

## What does not exist

- Any business table, schema, migration, seed or `DbContext` (EF Core is not installed yet).
- Authentication, command runner, write-boundary enforcement, idempotency store, module services.
- Theme, navigation, shared components (F2); any Orders screen.
- Browser/component test packages (Vitest, Testing Library, Playwright) — deferred to the slices that need them.
- Beta PostgreSQL databases and credentials (PR-01).

## Prerelease

`D:\Lithograph ERP` was only read (package versions, for compatibility). Nothing was built, run, migrated or modified there; its `git status` still shows only the two untracked launcher scripts.

## Blocking items

- **PR-01** — create the beta databases and store the two connection strings (README). Blocks completion of F1.
- F2 needs P-01 and P-17 confirmed. F3 needs P-05, P-06, P-24…P-26 accepted or amended.
- Open business questions are listed in `docs/spec/03_DECISION_REGISTER.md` §C; none blocks F1 or F2.

## Known limitations

- The architecture and plan are proposals; physical schemas are designed per slice.
- Tracked-write validation (F3) will not cover allow-listed bulk writes and raw DML; those rely on review and their own tests (`02` §5.3).
- Screenshot references were reviewed visually; the final full Orders dashboard and New order layouts are not in the package (Q-02).
- Nothing here is production-ready.

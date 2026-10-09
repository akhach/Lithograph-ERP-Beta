# Agent instructions — Lithograph ERP beta

## Reading order

1. `IMPLEMENTATION_STATUS.md` — what exists now.
2. `docs/spec/00_DOCUMENT_INDEX.md` — document map and source precedence.
3. `docs/spec/03_DECISION_REGISTER.md` — approved rules (§A), proposed defaults (§B), open questions (§C).
4. The slice you are assigned in `docs/spec/04_IMPLEMENTATION_PLAN.md`.
5. `docs/spec/02_ARCHITECTURE_PROPOSAL.md` sections relevant to the slice.
6. Blueprint sections and screenshots the slice cites (`docs/beta-blueprint/`), with `06_DESIGN_REFERENCES.md` for each image's limits.
7. If the slice reuses prerelease code: `docs/spec/01_V1_TO_BETA_RECONCILIATION.md` §4, then the cited files in `D:\Lithograph ERP` (read only).

## Rules

1. Work on one assigned slice. Do not start a slice whose prerequisites or blocking questions are open.
2. Never answer an open question (§C) by assumption. Stop that specific change and ask. Never silently choose project-price authority, tax treatment, currency-conversion rules or the treatment of price reductions below amounts paid. Tenancy is decided (A-TEN-01…04): one company per installation; never add a tenant key or company switching.
3. `D:\Lithograph ERP` is read-only: do not edit, build, run tests in, or run migrations against it, its databases, environment files or secrets. Do not copy secrets, build outputs, `node_modules`, `.git` or local configuration from it.
4. The prerelease `AI_RULES.md` and V1 documentation index do not govern the beta. Only V1 rules re-adopted in `01_V1_TO_BETA_RECONCILIATION.md` apply.
5. Stack and architecture: modular monolith; C#, ASP.NET Core REST, EF Core, PostgreSQL, React, TypeScript, Material UI; one DbContext; module-owned schemas; a module writes only its own schema; cross-module writes only through a coordination workflow calling the owning modules' operations; only the command runner begins or commits transactions; row locks only through the lock helper (`02` §4–§5). No microservices, event buses, generic repositories, CQRS frameworks or extra infrastructure without approval.
6. Authorization is enforced on the backend for actions and fields, including reports and exports. Hidden UI is not security.
7. No package installation, database creation or migration outside what the assigned slice authorizes. Migrations run only against beta databases. Anything touching the test database goes through the test guard (P-18): explicit Testing environment, separate test setting, exactly `lithograph_beta_test`, never the development database. No migration, `EnsureDeleted` or reset on startup.
8. No seeded passwords, default credentials or conversation credentials anywhere.
9. Screenshots are visual references only. Do not implement rejected designs: compact New order drawer, simplified Order details, company live preview, quick-client background editor.
10. Each business rule has one home (`03_DECISION_REGISTER.md` or the module spec it points to). Cite rule IDs; do not restate rules in other files.
11. Do not claim tests passed unless you ran them. Do not call anything production-ready.

## End-of-slice report

- What changed and why; files and migrations.
- Exact commands executed and their results; known failures.
- Browser evidence where the slice has UI.
- Open issues discovered; decisions needed.
- `IMPLEMENTATION_STATUS.md` updated; the next authorized slice.

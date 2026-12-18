# Z1 integrated business day — blocked before fixture setup

Base: `aa0f76126b11b7f94d7c0747577c0976262d3278`. Scope: A-OPEN-01–05,
Finance §30–30.1, P-18. This is not an acceptance result.

From `backend` in Git Bash, using only the existing package cache:

```sh
dotnet restore tests/Lithograph.IntegrationTests --locked-mode -p:NuGetAudit=false --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" --tl:off
ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing dotnet test tests/Lithograph.IntegrationTests --no-restore --tl:off --filter FullyQualifiedName~Z1DatabasePreflight -- xUnit.Explicit=only
```

Restore succeeded. **Database assertion only: 1 passed, 0 skipped.**
`TestDatabaseGuard` approved the separate Testing configuration. The local
connection reported `lithograph_beta_test` and zero other sessions in
`pg_stat_activity` for that database at the instant checked.

**Isolation blocker:** no exclusive window established. A session count
cannot prevent a later fixture from starting. `AccessDatabaseFixture.InitializeAsync`
migrates and resets without acquiring a reservation shared with browser runs;
a lock taken only by Z1 would not exclude it. Reserve the database with all
other users and runners paused through cleanup, repeat the idle check and
revalidate P-18 before each migration/reset.

No migration, reset, synthetic setup, business API call or browser action.
Neither viewport was captured. Opening, order and project activity, settlements,
artwork persistence, confidentiality and retry behavior remain untested.
No expected or actual balances, debts, advances, costs, principal or historical
movement counts were established; no reconciliation is possible.

## Findings

- Blocking financial/data-integrity defects: not evaluated.
- Blocking functional defects: not evaluated.
- Non-blocking usability limitations: not evaluated.
- Deferred functionality and operational activation: no activation authorized;
  Q-24 and wider Z1 gates remain open. The isolation blocker concerns test
  execution, not observed application behavior.

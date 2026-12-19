# Z1 integrated business day — synthetic Testing only

## LocalOperation PM follow-up

`9185279cab628d31e82cca1ed14cddd332f1d75e` on `feat/z1-local-activation` (A-DEP-75…78). The owner reserved `lithograph_beta_test` exclusively through cleanup. All database runs were serial, P-18 guarded, with both environment selections set to `Testing`. The fixture ran `MigrateAsync`; `LocalFinanceBinding` was present and no migration remained pending.

**Local policy exercised on Testing data, not a LocalOperation host.** Three binding cases passed. `LocalFinanceBindingTests` supplies the local policy input only to the module instances using the fixture context and command runner. The Testing host and guarded connection are unchanged. Both the original and a later Director held all ten synthetic role grants in Testing. Those grants yielded none of the ten in the local projection before binding or for the later Director. Even passing the inherited caller directly could not confirm an empty employee/loan draft (`403`). Saving and reviewing it worked. Private module provisioning matched the exact active pair, rejected incorrect links and recorded one audit on repeat. The verified pair confirmed both the empty-section and populated examples in separate runs. Confirmation replay succeeded without duplicating the opening and failed after unlinking. Ordinary account creation returned `409` before any draft, during the unbound draft and after provisioning but before confirmation. The same request succeeded after confirmation. No historical movements.

**Connected Testing host.** 58 opening, allocation, settlement, salary, check and loan regressions passed. Chrome + Vite + Testing Kestrel + PostgreSQL then reproduced the ledger and settlement checks in the table below, including independent customer selection, lost supplier response, replay, restricted reads and artwork. Desk 155,000 + City 1,445,000 = 1,600,000 AMD across 13 movements, difference zero. This day uses Testing fixture roles, **not** local provisioning. Cleanup verified setup required, no users, local anchors, synthetic salary-role permissions, movements, supplier payments, allocations, opening revisions or work orders. Artwork SHA-256 matched. Final standalone preflight saw zero other sessions. A future run requires another reservation.

**Packaged frontend, synthetic HTTP only.** `0.1.0-beta.15` (34 files, 70,659,107 bytes), all five lock hashes matched, 41 release checks passed including reporting/development exclusion. Headless Chrome, disposable profile, loopback server with packaged assets and mocked responses (inline Node/CDP, 1366×768): [before provisioning](../../frontend/evidence/z1-local/unbound-1366.png) the empty-section draft had no confirmation control; [after provisioning](../../frontend/evidence/z1-local/bound-1366.png) explicit acceptance resulted in one CSRF-bearing confirmation POST for revision 1. Salary and advance explanations remained without Testing labels. The pilot designer showed Not found and made no report request. Paired UI tests covered both notice profiles, including checks, loans and both reimbursement forms. Initial UI test failures were incomplete transfer/receipt mocks and an ambiguous salary selector; corrected before the passing run. Existing Vite chunk-size warning. No operational service, Windows maintenance, protected resources or real identities exercised.

Commands (Git Bash, Beta root; database steps require a new exclusive reservation, stop on failure):

```sh
cd backend
dotnet build Lithograph.slnx --no-restore --tl:off -v:q
dotnet test tests/Lithograph.UnitTests --no-build --no-restore --tl:off -v:q --logger 'console;verbosity=minimal'
dotnet test tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~LocalOperationTests.|FullyQualifiedName~WorkTrackingPilotTests.|FullyQualifiedName~TestDatabaseGuardTests.|FullyQualifiedName~TestStorageCleanupTests.|FullyQualifiedName~PackagedFrontendTests.'
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing
idle() { dotnet test tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter FullyQualifiedName~Z1DatabasePreflight -- xUnit.Explicit=only; }
idle
dotnet test tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'Category=Database&FullyQualifiedName~WorkTests.LocalFinanceBinding_' --logger 'console;verbosity=normal'
idle
dotnet test tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'Category=Database&(FullyQualifiedName~FinancialOpening_|FullyQualifiedName~WorkTests.Allocation_|FullyQualifiedName~SupplierPaymentTests|FullyQualifiedName~SupplierPaymentCorrectionTests|FullyQualifiedName~SalaryPeriodTests|FullyQualifiedName~BalanceCheckTests|FullyQualifiedName~LoanEventTests)'
idle
Z1_TEST_WINDOW=reserved R2_NODE_MODULES="$(cygpath -am ../frontend/node_modules)" dotnet test tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter FullyQualifiedName~Z1BusinessDay -- xUnit.Explicit=only
idle
cd ../frontend
(cd evidence/z1-settlements && sha256sum -c artwork.sha256)
npm run typecheck && npm run lint
npm test -- financeProfile BusinessInitialization CashBankPage LoanEventDialog SalaryWorkspace SalaryAdvance SalaryPayment BalanceCheck ReimbursementPayout ExpenseAdvanceStaff AppRoutes --reporter=dot
```

PowerShell, clean implementation commit at Beta root:

```powershell
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.15'
$env:LITHOGRAPH_TEST_SOURCE='9185279cab628d31e82cca1ed14cddd332f1d75e'
$env:LITHOGRAPH_TEST_RELEASE="$env:DELTA_SCRATCH_DIR\LithographERP-Beta-$env:LITHOGRAPH_TEST_VERSION"
$env:LITHOGRAPH_TEST_MANIFEST='6acb8090f262cd7e7ea38e7c06929c1d312991c804127bdf1ffbad788348ec06'
node scripts/release.mjs build $env:LITHOGRAPH_TEST_VERSION
node scripts/release.mjs verify $env:LITHOGRAPH_TEST_RELEASE $env:LITHOGRAPH_TEST_VERSION $env:LITHOGRAPH_TEST_SOURCE $env:LITHOGRAPH_TEST_MANIFEST
node --test --test-reporter=spec scripts/release.test.mjs
```

## Connected settlement verification — Z1-01 and Z1-02 passed

Tested `a0650f25c635870ca72fc45e89d5015a61155b08` on `fix/z1-settlement-workflows`.
The owner confirmed a new exclusive reservation through cleanup. P-18 approved
only local `lithograph_beta_test`. **30/30 focused integrations and both connected
day runs passed, no skips.** Chrome used React dev, Testing Kestrel and PostgreSQL,
not mocked responses. No application fixes were needed. The second run changed
only the screenshot scroll position to show all three document labels.

- **Z1-01:** [Initial receipt](../../frontend/evidence/z1-settlements/allocation-choices-1920.png)
  showed standalone Poster and Prior customer invoice at **50,000 AMD each**,
  plus project Season launch at 300,000. Selected the independent invoice by
  reference. Of 20,000 received into City, applied 10,000 immediately and
  10,000 subsequently, then [released](../../frontend/evidence/z1-settlements/allocation-release-1920.png)
  and reapplied 5,000. The invoice ended at 30,000; Poster stayed at 50,000.
  Season stayed at 300,000 until its own payment. Only the receipt moved cash.
- **Z1-02:** [Board supplier · Prior supplier invoice](../../frontend/evidence/z1-settlements/supplier-payment-1920.png)
  started at 60,000. Chrome discarded the successful 30,000 payment response.
  [Recovery by original key](../../frontend/evidence/z1-settlements/supplier-recovered-1920.png)
  showed 30,000 outstanding and City 1,130,000. One payment, one application,
  one outgoing 30,000 movement; replay returned the same payment ID without
  another movement. The opening stayed at 60,000. The focused suite also
  covered full settlement and replacement correction.
- **Access:** [Work-only session](../../frontend/evidence/z1-settlements/restricted-1366.png)
  saw status and artwork, not financial amounts. Obligation discovery, supplier
  debt list/detail, opening, accounts, salary periods and loans returned 403.
  Integrations checked both selectors without Work access, denied debt reads
  without purchase visibility and allowed a delegated payer without opening access.

`ReconcileDay` matched each signed database leg and both account API balances.
The extra 20,000 receipt is the only change to the historical ledger below.

| AMD | Expected | Actual | Difference |
|---|---:|---:|---:|
| Desk (5 movements) | 155,000 | 155,000 | 0 |
| City (8 movements) | 1,445,000 | 1,445,000 | 0 |
| **Combined (13 movements)** | **1,600,000** | **1,600,000** | **0** |
| Receivable | 80,000 | 80,000 | 0 |
| Payable | 60,000 | 60,000 | 0 |
| Allocated cost (two purchases) | 245,000 | 245,000 | 0 |

**Cleanup verified:** setup required; movements, supplier payments, receipt
allocations, opening revisions and work orders empty. The final standalone
preflight found zero other sessions. Any future run requires a new reservation.

Commands (Git Bash, `backend`, existing build; run serially, stop on failure):

```sh
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing
idle() { dotnet test tests/Lithograph.IntegrationTests --no-build --tl:off --filter FullyQualifiedName~Z1DatabasePreflight -- xUnit.Explicit=only; }
idle
dotnet test tests/Lithograph.IntegrationTests --no-build --tl:off --filter 'FullyQualifiedName~FinancialOpening_|FullyQualifiedName~WorkTests.Allocation_|FullyQualifiedName~SupplierPaymentTests|FullyQualifiedName~SupplierPaymentCorrectionTests'
idle
Z1_TEST_WINDOW=reserved R2_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules' dotnet test tests/Lithograph.IntegrationTests --no-build --tl:off --filter FullyQualifiedName~Z1BusinessDay -- xUnit.Explicit=only
idle
(cd ../frontend/evidence/z1-settlements && sha256sum -c artwork.sha256)
```

Repeated the last four commands for the final captures. All five standalone idle
checks passed, as did each day's internal preflight, cleanup and artwork check.

## Settlement follow-up — offline checks only

`fix/z1-settlement-workflows` from fetched `origin/main` at `85e58e1c10dc0b4ef5d1d13ef045de3b7e0b54b3`.
**Historical offline phase, before the new reservation.** No database access, idle
preflight, integration execution, connected Chrome day or cleanup in this follow-up.
The original results and screenshots below describe the earlier code only.

- **Z1-01** (A-FIN-20…22, A-OPEN-02/04): Cash & Bank → Transactions → Record
  receipt and Receipt → Allocate/Release use the same document labels. The
  customer-money read projects the independent debt reference, not the opening
  review. Work number and title require Work view too. A missing reference
  cannot be selected; changing customers clears the previous allocation.
- **Z1-02** (A-FIN-26…35, Finance §30): Cash & Bank → Accounts → Independent
  supplier debts → supplier, reference and date. Testing-only list/detail
  reads require payment or correction authority. The dialog uses the existing
  supplier payment, current-tip correction and recovery commands. It refreshes
  both the payable and accounts; a failed refresh after confirmation retries
  reads only. No purchase creation, opening edit, grant, migration or new write path.

**UI evidence, not ledger evidence:** `node offline-chrome.mjs` (temporary
loopback fixture, Vite dev with `VITE_R2_SYNTHETIC_TESTING=true`, headless
Chrome, mocked session and API responses) exercised the `settlements()` steps
from `scripts/z1-day.mjs`. [Initial selection](../../frontend/evidence/z1-settlements-mock/allocation-choices-1920.png):
Poster and Prior customer invoice each 50,000 AMD. A 20,000 receipt applied
10,000 initially and 10,000 later to the invoice, then [released](../../frontend/evidence/z1-settlements-mock/allocation-release-1920.png)
and reapplied 5,000. Invoice 30,000, Poster still 50,000. [Supplier debt](../../frontend/evidence/z1-settlements-mock/supplier-payment-1920.png):
60,000, one 30,000 POST, response discarded by Chrome, [recovered](../../frontend/evidence/z1-settlements-mock/supplier-recovered-1920.png)
by key, 30,000 remaining. This cannot establish PostgreSQL effects or authorization.

Final offline checks (Git Bash, existing Beta caches):

```sh
node --check scripts/z1-day.mjs
cd backend
for project in tests/Lithograph.IntegrationTests tests/Lithograph.UnitTests; do
  dotnet restore "$project" --locked-mode -p:NuGetAudit=false --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" --tl:off
done
dotnet build tests/Lithograph.IntegrationTests --no-restore --tl:off
dotnet test tests/Lithograph.UnitTests --no-restore --tl:off --filter 'FullyQualifiedName~Finance|FullyQualifiedName~Architecture'
cd ../frontend
CI=1 npm test -- CashBankPage SupplierPaymentDraft SupplierPaymentCorrectionDraft BusinessInitialization PurchasesPage --reporter=dot
npm run typecheck
npm run lint
CI=1 npm run build
```

Passed: 48 backend unit tests, 63 frontend tests, integration build (0 warnings/errors),
syntax, typecheck, lint and production build (chunk-size warning). Checked production
JS for the independent-debt label, debt route and opening API path: absent.

**Plan at that point (now completed above):** obtain a fresh exclusive `lithograph_beta_test` window
through cleanup before any database command. Use P-18 and the idle check
below before focused `FinancialOpening_`, `WorkTests.Allocation_`,
`SupplierPaymentTests` and `SupplierPaymentCorrectionTests` regressions.
Repeat the idle check before the explicit `Z1BusinessDay` run. Verify cleanup
and the final idle state. Connected captures now go to `frontend/evidence/z1-settlements/`.
The updated scenario expects **13 movements**, including exactly one outgoing
30,000 for the independent supplier payment even after replay. The new
20,000 receipt adds one City leg. Expected only: Desk 155,000 + City 1,445,000
= 1,600,000 AMD; receivables 80,000, payables 60,000, allocated cost 245,000.
**No new reconciliation difference measured.**

## Historical connected run — before the corrections

**Ledger matched; two staff workflows blocked.** A passing characterization
test includes reproduction of the ambiguous allocation choices. It does not
mean staff can complete this day entirely in the UI.

Base: `aa0f76126b11b7f94d7c0747577c0976262d3278`. Scope: A-OPEN-01–05,
Finance §30–30.1, P-18. The owner reserved `lithograph_beta_test` through
cleanup after the initial idle-only preflight. Do not run without a new
exclusive window. This test resets the synthetic database.

From `backend` in Git Bash, using only the existing package cache:

```sh
dotnet restore tests/Lithograph.IntegrationTests --locked-mode -p:NuGetAudit=false --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" --tl:off
ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing dotnet test tests/Lithograph.IntegrationTests --no-restore --tl:off --filter FullyQualifiedName~Z1DatabasePreflight -- xUnit.Explicit=only
ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing Z1_TEST_WINDOW=reserved R2_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules' dotnet test tests/Lithograph.IntegrationTests --no-restore --tl:off --filter FullyQualifiedName~Z1BusinessDay -- xUnit.Explicit=only
```

Restore succeeded. **Preflight: 1 passed. Connected day: 1 passed. No skips.**
`TestDatabaseGuard` approved the separate Testing configuration. The local
connection reported `lithograph_beta_test` and zero other sessions in
`pg_stat_activity` for that database at the instant checked.

`Z1BusinessDay` repeats this check before `AccessDatabaseFixture` migration,
rechecks the approved setting before both resets and verifies setup-required
and empty opening, movement and order tables after cleanup.
`scripts/z1-day.mjs` runs the unchanged React source with Vite
dev (`VITE_R2_SYNTHETIC_TESTING=true`) and Chrome against the Testing
Kestrel host on loopback. No business responses are supplied by the driver.
`node --check scripts/z1-day.mjs` (root) and `sha256sum -c artwork.sha256`
(`frontend/evidence/z1-day`) passed. No full regression suite.
Earlier harness iterations rejected an incompatible formula unit, raced page
loads and exited early on stdin close. The final test uses a typed AMD rate,
waits for ready controls and requires both browser checkpoints and DB assertions.

## Scenario and evidence

- **Fixture:** random per-run logins, company profile, two customers, supplier,
  two order types, Poster, Season launch and its Season insert child. The
  Director is linked to the reviewer, distinct from the technician. Reused the
  synthetic opening grants; the worker has Work view only. Published and linked
  a calculator with an AMD unit constant and released selling-price output;
  no external rate catalog required.
- **UI:** saved accounts, left for Orders and [resumed](../../frontend/evidence/z1-day/resumed-1366.png).
  Entered both contracts, their receipts, Board purchase, recoverable tax,
  allocation, prior supplier payment, independent debts and advances on both
  sides, four employee positions and two loans with the same lender.
  [Reviewed revision 2](../../frontend/evidence/z1-day/review-1920.png).
  CDP discarded the real HTTP 200 confirmation response at the browser.
  [Inspected revision 3](../../frontend/evidence/z1-day/uncertain-1920.png)
  and retried the unchanged request. **API/DB:** completed, three revisions,
  exact opening totals, zero movements, cash 300,000 and bank 1,200,000.
- **API only:** applied customer credit to independent debt and supplier
  advance and employee-held funds to Board. Still zero movements. Paid Board
  residual, submitted partial independent supplier payment twice with the same key
  (one effect). These actions do not prove UI support. All ordinary cash
  events used 2026-10-16 as the synthetic business date, not the host clock.
- **UI:** created Z1 cards, added a PNG through the file picker, saved
  100 copies × 1,200 AMD and accepted the calculated selling price including
  tax. Recorded and allocated 40,000. Bought 100 sheets × 450 with Paid now
  15,000, [allocated 45,000](../../frontend/evidence/z1-day/purchase-1920.png),
  changed status to In production, finished while outstanding, then recorded
  and allocated 80,000. Checked the calculation link and settlement by GET.
- **UI:** [linked loan split](../../frontend/evidence/z1-day/loan-1920.png),
  cash return, new expense advance, [reimbursement](../../frontend/evidence/z1-day/payout-1920.png),
  explicit salary advance application to September arrears,
  [salary payment](../../frontend/evidence/z1-day/salary-1920.png) and new salary advance.
  Settled Season while still unfinished; confirmed its child had no agreed price or
  receivable and settlement was `not_applicable`. Finished the child, then
  [the project](../../frontend/evidence/z1-day/project-1920.png).
- **Fresh profiles:** reopened [completed cards](../../frontend/evidence/z1-day/completed-1920.png)
  and [opening positions](../../frontend/evidence/z1-day/positions-1920.png).
  Uncached authenticated file GET matched the original [PNG](../../frontend/evidence/z1-day/cards.png)
  SHA-256 `8ad371cb7e82d504bb50c4974545f76e0184022d1ab978dbc6789b5a038ee67c`.
  [Worker](../../frontend/evidence/z1-day/restricted-1366.png) saw completion and artwork
  but not the price. Order GET omitted financial values; opening, account,
  salary-period and opening-loan GETs each returned 403.

## Independent AMD ledger

Source amounts are fixed in the driver, not derived from displayed totals.
`ReconcileDay` compares each signed PostgreSQL leg as a multiset, checks
account openings, then compares the calculated sums to the account API.
Opening remainders come from a new GET, not the starting totals.
**12 movements; combined 1,580,000 AMD; difference 0.** No extra payment,
salary, purchase, allocation or loan event appeared on replay or reload.

| Position | Calculation | Expected = actual |
|---|---|---:|
| Desk | 300,000 + 5,000 return − 8,000 expense advance − 10,000 reimbursement − 120,000 wages − 12,000 salary advance | 155,000 |
| City | 1,200,000 − 40,000 Board − 30,000 old debt + 40,000 deposit − 15,000 paper + 80,000 final + 300,000 Season − 110,000 loan | 1,425,000 |
| Trade receivable | Poster 150,000 − 100,000; independent 90,000 − 40,000; Season and cards settled | 100,000 |
| Trade payable | Board 240,000 − 150,000 − 20,000 − 30,000 − 40,000; independent 60,000 − 30,000; paper 45,000 − 15,000 | 60,000 |
| Allocated cost | Poster 240,000 − 40,000 recoverable; cards 45,000 | 245,000 |
| Customer / supplier advances | 40,000 and 20,000 applied explicitly | 0 / 0 |
| Held / reimbursement | 50,000 − 30,000 − 5,000 + 8,000; 30,000 − 10,000 | 23,000 / 20,000 |
| Salary advance / September arrears | 40,000 − 25,000 + 12,000; 180,000 − 25,000 − 120,000 | 27,000 / 35,000 |
| Loan A / B | 700,000 − 100,000 principal; 10,000 interest separate; B untouched | 600,000 / 100,000 |

## Findings

- **Blocking financial/data-integrity risk Z1-01:** Cash & Bank → Transactions
  → Record receipt → Poster client shows [two identical “Remaining 50,000 AMD”
  buttons](../../frontend/evidence/z1-day/allocation-choices-1920.png). The
  obligations GET matched different IDs for Poster and the independent invoice.
  No safe way to distinguish them; no selection or POST made. This can settle
  the wrong debt without changing cash totals. `EligibleObligationItem`
  (`ReceiptContracts.cs:157`) has no source reference; `CashBankReceipts.tsx:396,626`
  uses amounts. Provide authorized document type/reference in both selectors
  and retest equal balances. No persisted corruption observed.
- **Blocking functional defect Z1-02:** the [independent supplier position](../../frontend/evidence/z1-day/positions-1920.png)
  offers correction, not payment. The only React supplier-payment caller
  (`SupplierPaymentDraft.tsx:144`) requires purchase detail. Independent debt
  has no Purchasing record. The existing endpoint accepted the opening
  `sourceId` in `purchaseId` (Finance §30); a staff settlement route is missing.
  Do not invent a purchase or correct the opening to represent payment.
- **Non-blocking usability limitation:** the review mixes starting totals and
  current remainders on a long scrolling page. The original totals do not
  refresh into live balances. Use account and position reads for reconciliation.
- **Deferred / activation:** no read-only confirmation attribution by request
  key after loss of the local retry; no inferred loan splits or schedules.
  Testing-only grants and UI, Q-24 and wider Z1 gates remain. PM review and
  targeted fixes/reverification only; no activation or merge.

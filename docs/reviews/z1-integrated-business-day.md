# Z1 integrated business day — synthetic Testing only

## Settlement follow-up — offline checks only

`fix/z1-settlement-workflows` from fetched `origin/main` at `85e58e1c10dc0b4ef5d1d13ef045de3b7e0b54b3`.
**No new exclusive database window was confirmed.** No database access, idle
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

**Still required:** obtain a fresh exclusive `lithograph_beta_test` window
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

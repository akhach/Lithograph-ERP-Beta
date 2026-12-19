# Implementation status — Lithograph ERP beta

## Z1 LocalOperation — PM follow-up and guarded verification passed

`feat/z1-local-activation` from `7dc0bbf`, implementation `9185279`. A-DEP-78, Finance §30. Local confirmation requires the active provisioned pair even for empty sections; preparation stays available. The package uses the session profile for finance notices. [Evidence, scope and commands](docs/reviews/z1-integrated-business-day.md#localoperation-pm-follow-up).

789 unit, 89 selected non-database integration, 3 binding, 58 financial regression, 153 frontend and 41 release tests passed. Existing `20261219093714_LocalFinanceBinding` verified current via guarded fixture migration; no new migration. Connected Testing day: 13 movements, 1,600,000 AMD, zero difference. Cleanup and final idle check passed. This closes the pending synthetic checks below, not operational approval. Next: PM review; Q-24 and wider Z1 gates remain. No deployment or merge.

## Z1 LocalOperation — software integration, offline verification

`feat/z1-local-activation`, base `88023828cf51b826668462b9eb12be2dc55ec18e`, implementation `431add0f92cfd2c53ec3bb6573a800ad867750f0`. A-DEP-75…77; [private provisioning and recovery checks](docs/reviews/local-operation.md#local-finance-binding), Finance §§27–30. `LocalFinanceAccess` joins the protected installation anchor to the active Director and employee, separately from catalog grants. `LockHelper` checks posting admission. Packaged settings, Cash & Bank and salary use the existing commands. No dependency changes.

**Offline results:** 789 unit, 223 selected non-database integration and 109 focused frontend tests passed. Build, typecheck, lint, PowerShell parser and EF model check passed. Reviewed `20261219093714_LocalFinanceBinding` SQL: two nullable columns, no data changes or grants. Not applied. Scratch package `0.1.0-beta.14` built and verified (34 files; all five lock hashes matched; existing Vite size warning). The release suite initially lacked its required package inputs; passed with the pinned package below.

**Browser:** [packaged opening review](frontend/evidence/z1-local/review-1366.png). Headless Chrome 1366×768, scratch profile, loopback static package with synthetic HTTP responses via inline Node/CDP. Checked employee and loan steps, review, one CSRF-bearing confirm POST for revision 1, completed display, independent debt and loan controls, and route denial without the profile indication. Supplier-deposit listing was not mocked and showed a request error; not settlement evidence.

**Pending:** no fresh exclusive `lithograph_beta_test` reservation. No database access, connected provisioning test, business-day reconciliation, physical maintenance, real grants or installation. Next: PM review and separately reserved P-18 verification including `WorkTests.LocalFinanceBinding_RequiresVerifiedPair_AuditsOnce_AndNeverGrantsTestingRoles`, opening and settlement regressions and [connected day](docs/reviews/z1-integrated-business-day.md). Q-24 and wider Z1 gates remain open. No merge or deployment.

```sh
# Git Bash, Beta root; cached inputs. EF design time only, no connection.
cd backend
dotnet restore Lithograph.slnx --locked-mode -p:NuGetAudit=false --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" --tl:off
dotnet build Lithograph.slnx --no-restore --tl:off -v:q
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing LITHOGRAPH_MIGRATION_TARGET=Testing ConnectionStrings__LithographTest='Host=127.0.0.1;Port=1;Database=lithograph_beta_test'
ef=~/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll
# Already scaffolded: dotnet "$ef" migrations add LocalFinanceBinding --no-build --project src/Lithograph.Infrastructure -o Persistence/Migrations
dotnet "$ef" migrations has-pending-model-changes --no-build --project src/Lithograph.Infrastructure
dotnet "$ef" migrations script OpeningEmployeesLoans LocalFinanceBinding --no-build --project src/Lithograph.Infrastructure
unset ASPNETCORE_ENVIRONMENT DOTNET_ENVIRONMENT LITHOGRAPH_MIGRATION_TARGET ConnectionStrings__LithographTest
dotnet test tests/Lithograph.UnitTests --no-build --no-restore --tl:off -v:q --logger 'console;verbosity=minimal'
dotnet test tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~LocalOperationTests.|FullyQualifiedName~WorkTrackingPilotTests.|FullyQualifiedName~OfficeIncidentHttpTests.|FullyQualifiedName~OfficeHealthHttpTests.|FullyQualifiedName~OfficeHttpsHttpTests.|FullyQualifiedName~OfficeServiceHostTests.|FullyQualifiedName~OfficeAdmissionHttpTests.|FullyQualifiedName~OfficeSetupHttpTests.|FullyQualifiedName~TestDatabaseGuardTests.|FullyQualifiedName~TestStorageCleanupTests.|FullyQualifiedName~PackagedFrontendTests.' --logger 'console;verbosity=minimal'
cd ../frontend
npm ci --offline --ignore-scripts --no-audit --no-fund
npm test -- BusinessInitialization CashBankPage LoanEventDialog SalaryWorkspace SalaryAdvance SalaryPayment BalanceCheck --reporter=dot
npm run typecheck && npm run lint
npm run build
```

```powershell
# Clean implementation commit, Beta root
node scripts/release.mjs build 0.1.0-beta.14
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.14'
$env:LITHOGRAPH_TEST_SOURCE='431add0f92cfd2c53ec3bb6573a800ad867750f0'
$env:LITHOGRAPH_TEST_RELEASE="$env:DELTA_SCRATCH_DIR\LithographERP-Beta-$env:LITHOGRAPH_TEST_VERSION"
$env:LITHOGRAPH_TEST_MANIFEST='19b408782e314bd62710baed1dd3b7cb52a7baa44c6db8bae200078062ce04db'
node scripts/release.mjs verify $env:LITHOGRAPH_TEST_RELEASE $env:LITHOGRAPH_TEST_VERSION $env:LITHOGRAPH_TEST_SOURCE $env:LITHOGRAPH_TEST_MANIFEST
node --test --test-reporter=dot scripts/release.test.mjs
```

## Z1-01 / Z1-02 — Connected synthetic verification passed

`fix/z1-settlement-workflows` at `a0650f2`. [Connected report, Chrome screenshots and commands](docs/reviews/z1-integrated-business-day.md#connected-settlement-verification--z1-01-and-z1-02-passed).
30/30 focused integrations and the connected business day passed. Equal 50,000 AMD balances: only the independent invoice received 20,000. The supplier payment recovered after response loss and replayed without duplication: 60,000 → 30,000, one outgoing movement. Restricted reads passed. Exactly 13 movements; Desk 155,000 + City 1,445,000 = 1,600,000 AMD, difference zero. P-18 exclusive Testing window, cleanup and final idle state verified. Next: PM review; no operational activation or merge. Q-24 and wider Z1 gates remain.

## Z1-01 / Z1-02 — Earlier offline implementation checkpoint

`fix/z1-settlement-workflows` from `85e58e1`. Both receipt selectors use authorized document references. Cash & Bank → Accounts → Independent supplier debts reuses the supplier payment and correction forms with Testing-only debt discovery and live balance refresh. No new financial writes, schema, dependencies, grants or activation. [Verification report and mocked Chrome evidence](docs/reviews/z1-integrated-business-day.md#settlement-follow-up--offline-checks-only).

48 backend unit and 63 frontend tests passed; integration build, script syntax, typecheck, lint and build passed (Vite chunk warning). No database access in this phase. The subsequent reservation and connected results are recorded above.

## Z1 — Connected synthetic business day: ledger matched, staff workflows blocked

[Evidence, reproduction and findings](docs/reviews/z1-integrated-business-day.md). The owner reserved the test database through cleanup. P-18 preflight and opt-in connected day each passed 1/1. React dev + Chrome, Testing Kestrel and PostgreSQL: opening confirmation response loss and identical retry, zero historical movements, new work through settlement, project/child completion, purchasing, employee money, loans, fresh-session artwork and restricted reads. Selected historical settlements were API-only. Twelve movements matched: cash 155,000 + bank 1,425,000 AMD, difference zero. Cleanup verified.

**Not UI acceptance:** equal customer balances produce indistinguishable allocation choices (Z1-01); independent supplier debt lacks a staff payment route (Z1-02). Next: PM review and separately authorized corrections. No application changes, new migrations, activation or merge.

## Assignment 3 — PM review: uncertain opening saves

`feat/business-initialization-ui` follow-up to `da52316` (A-OPEN-01…02, Finance §30). `BusinessInitialization` retains the unresolved submission while the operator inspects a separate GET snapshot. `OpeningReview` in read-only mode shows server amounts and history without confirmation or correction controls. Retry is explicit and uses the original request. A failed inspection cannot authorize exit. After a successful inspection, the operator can explicitly acknowledge the risk, discard the local retry and resume from the inspected server state. A new inspection resets the acknowledgement. Authorization loss clears the workspace.

**Contract limit:** `OpeningAudit` does not expose a request key, and there is no opening receipt-by-key GET. Neither matching history, a later revision nor a rejected retry establishes the original outcome. Definitive read-only attribution would require an authorized key-to-revision lookup. Manual exit does not cancel an in-flight command or mark the save successful.

**Verification** (`frontend`, cached dependencies): `npm test -- BusinessInitialization` passed 12/12, including lost responses followed by 409 and 400 retries, changed and unchanged history, failed inspection, deliberate exit, successful identical retry and inspection authorization loss. `npm run typecheck`, `npm run lint` and `npm run build` passed (Vite chunk-size warning). Production JS excluded the inspection label and opening API path. Mocked frontend only; no new browser capture, backend change or database access.

## Assignment 3 — Business initialization frontend (synthetic only)

`feat/business-initialization-ui` from fetched `origin/main` `94be5fd22818161b28a1c63d0d6cf15aa3890218`. A-OPEN-01…05, [Finance §30–30.1](docs/spec/modules/finance.md#30-manual-opening--m1m5-backend-testing-only). No backend, permissions, schema, dependency or deployment changes.

Settings → Business initialization (`/settings/business-initialization`) and opening-loan selection in Cash & Bank require a development build with `VITE_R2_SYNTHETIC_TESTING=true`. The API's Testing restriction and authorization remain authoritative. `frontend/src/app/settings/` contains the six steps, typed opening requests, entity lookups, review, positions and history. `SalaryWorkspace` supports component-free opening arrears. `LoanEventDialog` links a selected reference and matching lender without inferring a split or matching standalone events.

**Browser evidence:** isolated headless Chrome with synthetic session, opening and salary lookup responses, API proxy pointed at an unused loopback port. Ran `VITE_R2_SYNTHETIC_TESTING=true LITHOGRAPH_API_PROXY=http://127.0.0.1:1 npm run dev -- --port 5217 --host 127.0.0.1` from `frontend`, then `node opening-browser.mjs` (temporary Chrome DevTools capture script). Loaded a saved draft and navigated through loans to review; checked viewport width and expected content. Screenshots: [accounts 1366×768](frontend/evidence/opening/accounts-1366.png), [1920×1080](frontend/evidence/opening/accounts-1920.png); [two loans, same lender 1366×768](frontend/evidence/opening/loans-1366.png), [1920×1080](frontend/evidence/opening/loans-1920.png); [review 1366×768](frontend/evidence/opening/review-1366.png), [1920×1080](frontend/evidence/opening/review-1920.png).

**Final checks** (`frontend`, cached Beta dependencies): `npm test -- BusinessInitialization SalaryWorkspace LoanEventDialog SalaryAdvance SalaryPayment` — 72 passed in 5 files, none failed or skipped. Includes guided selection, payloads, save/resume, CSRF, confirmation, correction, stale revision, response loss, denial, arrears and explicit loan linking. `npm run typecheck`, `npm run lint` and `npm run build` passed; Vite reported a chunk-size warning. Checked `dist/assets/*.js` for the opening route, API path, confirmation and loan selector labels: absent.

**Limits:** Mocked frontend verification, not connected HTTP or database evidence. A complete valid draft can be saved between steps; unfinished edits and unresolved requests are held only in the mounted authorized workspace. Opening has no receipt-by-key GET. Retry explicitly using the unchanged body/key; after session loss verify the current server review and history. The initial read distinguishes two 404s by the server's `No opening draft.` message. Entity labels are live lookups, not historical name snapshots. Earlier partial confirmations are not promoted. Next: PM review and separately authorized guarded connected testing, not activation.

## Financial opening — M7–M10 backend for synthetic review

`feat/financial-opening-employees-loans` from fetched `origin/main` `2f10400dc61df3de443d4238bc7d551aeab088d0`. Decisions A-OPEN-01…05, A-FIN-58…99 in their applicable scopes. See [Finance §30.1](docs/spec/modules/finance.md#301-m7m10-in-the-same-confirmation) and `04_IMPLEMENTATION_PLAN.md`. The first assignment's stage and exclusions below are historical.

Single Testing-only confirmation, no new session or operational activation. `20261218170041_OpeningEmployeesLoans` adds carried employee sources, a salary arrears marker, linked loan payments, effective views and guards. No permission grants or data reconstruction. Explicit synthetic fixture permissions are separate from Director catalog synchronization.

**Final verification:** build succeeded with 0 warnings/errors; EF reported no pending model changes. 780 unit tests and 90 selected integration tests passed, 0 failed or skipped. Includes five new connected cases and the nine Part 1 opening cases.

**Connected AMD example** (`FinancialOpeningEmployeeTests.cs`): the Part 1 example plus 50,000 held expenses, 30,000 reimbursement, 40,000 salary advance, August/September salary arrears 50,000/180,000, two loans of 700,000/100,000 with one lender. Confirmation: cash 300,000, bank 1,200,000, no movements or personal contributions. Applying 30,000 to the purchase left 60,000 payable. Applying 25,000 specifically to September moved no cash. Returning 5,000, paying 10,000 reimbursement and settling 120,000 oldest-first left cash 175,000, held and salary advances each 15,000, reimbursement 20,000, August zero and September 85,000. A 110,000 bank payment (100,000 principal, 10,000 interest) and 5,000 interest-only left principal 600,000 and 100,000 respectively. M9 saved bank 1,085,000 with zero difference. Five movements total.

Separate checks cover draft completeness, stale revision, rollback after employee rows were flushed, permission loss, self and unlinked identity, replay/recovery, account-only responses, linked corrections, reductions below effective settlements, a two-account principal race, insufficient-funds rollback and direct PostgreSQL rejections. Competing HTTP results do not prove every interleaving. The database suite uses `AccessDatabaseFixture` with P-18 before migration/reset (`lithograph_beta_test` only).

```sh
# Git Bash, backend; existing cached manifest tool
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing LITHOGRAPH_MIGRATION_TARGET=Testing
ef=~/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll
# Scaffolding already performed and SQL reviewed before fixture migration:
# dotnet "$ef" migrations add OpeningEmployeesLoans --no-build --project src/Lithograph.Infrastructure -o Persistence/Migrations
dotnet build --no-restore --tl:off -v:q
dotnet "$ef" migrations has-pending-model-changes --no-build --project src/Lithograph.Infrastructure
dotnet test tests/Lithograph.UnitTests --no-build --tl:off -v:q
dotnet test tests/Lithograph.IntegrationTests --no-build --tl:off --filter 'Category=Database&(FullyQualifiedName~FinancialOpening_|FullyQualifiedName~ExpenseAdvanceTests|FullyQualifiedName~PersonalContributionTests|FullyQualifiedName~SalaryPeriodTests|FullyQualifiedName~BalanceCheckTests|FullyQualifiedName~LoanEventTests|FullyQualifiedName~AccountTests|FullyQualifiedName~WorkTests.CreditRelease_|FullyQualifiedName~PurchaseCorrectionTests|FullyQualifiedName~SupplierAdvanceTests)'
```

**Limits:** not full integration, migration downgrade, browser or deployment evidence. Previous synthetic Part 1 confirmations remain partial, not silently completed. No automatic matching of standalone loan events, schedules or payment corrections. Testing-only grants and Q-24/wider Z1 requirements still preclude real use. Next: PM review, no frontend authorized.

## Financial opening — PM review: original document capacity

On `e1e7001`, all three new regression cases returned HTTP 200 instead of 400: replacing 100,000 with 180,000 after a 150,000 → 200,000 AMD order increase, and two installments exceeding the original order or purchase by 10,000. See A-OPEN-03 and Finance §30. `20261218093635_GuardOpeningPaymentCapacity` adds a shared SQL calculation, insert guard and upgrade check; no model or data rewrite. `OpeningPosting` retains the live checks and owner locks. No clamping or credit creation in `Totals`.

Final build clean, no pending model changes. 48 focused unit and 20 integration tests passed, none failed or skipped. Both direct SQL probes rejected overpayment without retaining the revision or replacement. Exact-limit corrections succeeded after reducing a sibling installment; later full live settlement independently blocked increases. Cash, bank, movement counts and separate advances were checked. Not a full-suite or operational verification. Next: PM review only.

Guarded synthetic checks (`backend`, Git Bash; `TestDatabaseGuard`, `lithograph_beta_test` only):

```sh
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing
dotnet test tests/Lithograph.IntegrationTests --no-restore --tl:off --filter 'FullyQualifiedName~FinancialOpening_LaterPriceIncrease|FullyQualifiedName~FinancialOpening_CorrectionsRespect'
export LITHOGRAPH_MIGRATION_TARGET=Testing
ef=~/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll
# Already scaffolded: dotnet "$ef" migrations add GuardOpeningPaymentCapacity --no-build --project src/Lithograph.Infrastructure -o Persistence/Migrations
dotnet build --no-restore --tl:off -v:q
dotnet "$ef" migrations has-pending-model-changes --no-build --project src/Lithograph.Infrastructure
dotnet test tests/Lithograph.UnitTests --no-build --tl:off -v:q --filter 'FullyQualifiedName~Finance|FullyQualifiedName~Architecture'
dotnet test tests/Lithograph.IntegrationTests --no-build --tl:off --filter 'Category=Database&(FullyQualifiedName~WorkTests.FinancialOpening_|FullyQualifiedName~WorkTests.CreditRelease_|FullyQualifiedName~PurchaseCorrectionTests|FullyQualifiedName~SupplierPaymentTests.PaymentsAndCorrections_)'
```

## Financial opening — M1–M5 backend, for synthetic review only

`feat/financial-opening-positions` from fetched `origin/main` `4ecf2d7d0ea7a5ba07c165d6c3ffc7ed08df1b74`. See A-OPEN-01…05 in `docs/spec/03_DECISION_REGISTER.md`, [Finance §30](docs/spec/modules/finance.md#30-manual-opening--m1m5-backend-testing-only) and the first opening section of `04_IMPLEMENTATION_PLAN.md`.

`FinancialOpeningController` and `FinancialOpeningWorkflow` coordinate the existing Work, Purchasing and Finance operations with `OpeningPosting`. `20261218085738_FinancialOpening` adds sealed `finance.opening_revisions` and `finance.opening_facts`, effective projections, conditional historical sources, supplier-owner integrity and capacity checks. The runner and lock helper coordinate first-draft admission with ordinary postings. No seed or import. No operational completion.

**Synthetic AMD evidence.** `FinancialOpeningTests.cs` exercises signed-in HTTP requests and direct database checks through the guarded fixture. At starting date 2026-10-15: 300,000 cash, 1,200,000 bank, zero movements. Standalone price 150,000 (100,000 prior), project 800,000 (500,000 prior), independent client debt 90,000 and separate credit 40,000. Purchase 240,000 with 40,000 confirmed recoverable: 200,000 actual cost allocated once, 150,000 paid previously. Supplier debt 60,000 and advance 20,000. Project receipts 100,000 then 200,000 changed outstanding to settled. Explicitly applying both advances moved no money. Paying 70,000 on the purchase and 30,000 on independent supplier debt left 1,400,000 bank and four movements. Independent debts remained 50,000 and 30,000. Original price and cost survived.

Separate cases cover Director denial and account-only visibility, duplicate keys and references, stale review, competing saves, confirmations and payments, rollback after a bad allocation target, replacement links and credit release, cash floor and settlement caps. Direct PostgreSQL probes rejected unbacked historical sources, allocation beyond corrected credit and a payable below historical payments. Competing HTTP outcomes are not proof of deterministic lock overlap.

**Final verification:** locked offline restore succeeded; build 0 warnings and 0 errors; no pending EF model changes. 780 unit and 133 selected database integration tests (including six opening cases) passed, 0 failed or skipped. Commands below use Git Bash in `backend`, SDK 10.0.401 and the cached manifest tool, no new dependencies.

```sh
dotnet restore Lithograph.slnx --locked-mode --source "$DELTA_SCRATCH_DIR" -p:NuGetAudit=false
dotnet build --no-restore --tl:off -v:q
dotnet test tests/Lithograph.UnitTests --no-build --tl:off -v:q
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing LITHOGRAPH_MIGRATION_TARGET=Testing
ef=~/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll
# Scaffolding only, already done before reviewing and extending the migration:
# dotnet "$ef" migrations add FinancialOpening --no-build --project src/Lithograph.Infrastructure -o Persistence/Migrations
dotnet "$ef" migrations has-pending-model-changes --no-build --project src/Lithograph.Infrastructure
dotnet test tests/Lithograph.IntegrationTests --no-build --tl:off --filter 'Category=Database&(FullyQualifiedName~AccountTests|FullyQualifiedName~Transfer|FullyQualifiedName~ReceiptTests|FullyQualifiedName~WorkTests.Allocation|FullyQualifiedName~WorkTests.CreditRelease|FullyQualifiedName~WorkTests.Settlement|FullyQualifiedName~Supplier|FullyQualifiedName~PurchaseRecordingTests|FullyQualifiedName~PurchaseAllocationTests|FullyQualifiedName~PurchaseCorrectionTests|FullyQualifiedName~PaidNowTests|FullyQualifiedName~JobCostTests|FullyQualifiedName~WorkTests.FinancialOpening_|FullyQualifiedName~WorkTests.AgreedPrice_|FullyQualifiedName~WorkTests.CancellationDecision_)'
```

The fixture runs `TestDatabaseGuard` before migration/reset on `lithograph_beta_test` only. A temporary `ReapplyEmptyTestOpening` fixture case (`dotnet test tests/Lithograph.IntegrationTests --no-restore --tl:off -v:q --filter 'FullyQualifiedName~ReapplyEmptyTestOpening'`, removed) reset the synthetic fixture and verified empty-section down/up to `20261204195452_AddAllocatedCostTemplates` and back. Initial confirmation exposed PostgreSQL subtransaction `xmin` under EF savepoints; the final migration uses the posting transaction ID instead. A concurrent build encountered Windows testhost file locks; the separate final build succeeded.

**Limits:** not the full integration suite, a clean-database deployment, frontend, browser, restore exercise or real-use approval. Confirmed corrections are amount-only; unmatched references require manual overlap review. Next: review this backend section. M7–M10 opening, operational completion, Q-24 and wider Z1 remain outside this assignment.

## Z1 — Local backup and recovery (software only)

**PM review follow-up to `118ed23` on the same branch.** Confirmed that volume pins
did not prove physical separation, that runtime and pairing failures preceded attempt
recording, and that `Status` always returned zero on readable evidence. `RecoveryVolume`
now requires an independent cluster/storage review and matching Windows disk evidence
for the internal destination. `LocalRecovery` records attempts in the trusted locked
vault before live-pair preflight. `RecoveryStore` retains last success independently,
checks internal point integrity and evaluates working-hour and external deadlines.
The launcher passes unhealthy status through as exit 2; unsafe checks stop with 1.
[Policy fields and Scheduler-only failure cases](docs/reviews/local-recovery.md#mandatory-independent-disk-preflight).

Review checks: **193 passed** (188 unit including 28 new synthetic cases, 5 isolated
integration; 0 failed/skipped). Repeated the locked restore, solution build (0 warnings
or errors), PowerShell parser and diff checks below. Focused filters for this revision:

```sh
dotnet test backend/tests/Lithograph.UnitTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~OfficeRecoveryTests.|FullyQualifiedName~OfficeInstallationTests.|FullyQualifiedName~OfficeStorageTests.|FullyQualifiedName~OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.Architecture.' --logger 'console;verbosity=quiet'
dotnet test backend/tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~LocalOperationTests.|FullyQualifiedName~TestStorageCleanupTests.' --logger 'console;verbosity=quiet'
```

No physical inspection, database connection, task, credential, configuration or installation
work. No new dependencies or migrations. Independent disk inventory and sign-off, policy
and working calendar approval, live provider checks and the prerequisites below remain
open. Next: repository review only.

### Initial software and verification

Isolated `feat/z1-local-backup-recovery` from fetched `origin/main` `28dbbf08967785dc58a7ee73b854eca1d04b7b49`.
[A-DEP-71…74](docs/spec/03_DECISION_REGISTER.md#a-dep--local-backup-and-recovery) and
[review contract, physical gates and recovery checks](docs/reviews/local-recovery.md).
The maintenance launcher and separate API command dispatch Infrastructure's `LocalRecovery`,
`RecoveryDatabase`, `RecoveryVolume`, `RecoveryStore` and `AmdEvidence`. Exported PostgreSQL
snapshot and content-addressed artwork, read-back before publication, protected external
copy, status and retention, isolated replacement with a pending/complete receipt and
machine-specific reprovisioning. Reserved login/path guards extended. No schema, migration,
package, UI, rehearsal change or automatic activation.

**528 focused passes** (448 unit including 23 recovery cases, 80 isolated integration;
0 failed/skipped). Locked offline restore and standard build passed, 0 warnings/errors.
PowerShell parsed only. Development builds caught a span across `await` and xUnit2029;
both corrected. The new tests use disposable byte streams and supplied observations,
not actual PostgreSQL archives, production storage, a restored financial workflow or
an independent verifier. No full suite, browser or release repetition. No machine
survey, credential/certificate work, database connection, physical backup/restore,
registration, installation, configuration or legacy access.

Final checks from the isolated root (Git Bash):

```sh
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true DOTNET_GENERATE_ASPNET_CERTIFICATE=false NUGET_CERT_REVOCATION_MODE=offline
mkdir -p "$DELTA_SCRATCH_DIR/empty"
dotnet restore backend/Lithograph.slnx --locked-mode --source "$(cygpath -w "$DELTA_SCRATCH_DIR/empty")" -p:NuGetAudit=false -v:q --tl:off
export MSBUILDTERMINALLOGGER=off
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
dotnet test backend/tests/Lithograph.UnitTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~OfficeRecoveryTests.' --logger 'console;verbosity=quiet'
dotnet test backend/tests/Lithograph.UnitTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~Lithograph.UnitTests.Office|FullyQualifiedName~Lithograph.UnitTests.Architecture.|FullyQualifiedName~OfficeInitializationTests.|FullyQualifiedName~InstallationPairingTests.|FullyQualifiedName~DatabaseOptionsValidatorTests.|FullyQualifiedName~FileStorageRulesTests.' --logger 'console;verbosity=quiet'
dotnet test backend/tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~LocalOperationTests.|FullyQualifiedName~TestDatabaseGuardTests.|FullyQualifiedName~TestStorageCleanupTests.|FullyQualifiedName~PackagedFrontendTests.' --logger 'console;verbosity=quiet'
git diff --check
git diff --cached --check
```

```powershell
$e=$null; [void][System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path scripts/office-maintenance.ps1),[ref]$null,[ref]$e); if ($e) { $e; exit 1 }
```

Next: repository review only. The read-only backup authority and task identity, encrypted
SSD/provider support and independent key custody, capacity, working schedule, replacement
host, staffing and separately authorized timed physical exercises are outstanding.
No achieved RPO/RTO, Q-24 closure, Z1 completion, four-PC activation or real-use approval.

## Z1-D6b — Single-PC operation (software review only)

Isolated `feat/z1-d6b-local-operation` from fetched `origin/main` `c879cd8dc41dcd4f4acc03f3812cec14caa6ab41`. Clean implementation and release source `361c13ab94de45786ba7866b7b3bfda181b28c36`; only this evidence follows. [A-DEP-67…70](docs/spec/03_DECISION_REGISTER.md#a-dep--single-pc-priority-z1-d6b) and [installation prerequisites, approval boundary and controlled transition](docs/reviews/local-operation.md). **No physical approval, deployment or real use. Ordinary Office startup remains disabled.**

`LocalServiceHost` and `LocalInstallation` compose the Microsoft Windows lifetime, explicit loopback Kestrel endpoint, pinned certificate, D2 packaged shell and shared API pipeline. The D6a plan hash binds the profile; protected approval evidence is separate from completed installation, service start and continuing readiness. The local composition uses the verified runtime connection and artwork directory, not development validators or startup writers. It reuses D3–D5 admission, shutdown, monitoring and Director diagnostics. Existing authorized functionality including finance is available in this profile; the network pilot and Testing-only endpoint guards remain intact. `scripts/launch-local.cmd` is a separate optional Chrome shortcut target. No schema, migrations, package, lock or frontend source changes.

**Verification:** locked offline restore, standard build (0 warnings/errors), **785 .NET passed** (561 unit, 223 isolated integration, 1 relocated TestServer), **40 Node passed**. No final failures or skips. Local synthetic coverage includes profile and approval mismatches, protected resource registration, shared lifetime, admission, peer, host, origin, session, CSRF, setup denial, authorized financial dispatch versus employee denial, diagnostics and report exclusions. Development checks caught xUnit public helper methods and an unnecessary generic health publisher; made lifetime methods explicit and kept generic health registration on the non-operational path only.

Offline `0.1.0-beta.13`: 294 cached npm packages, existing Vite >500 kB chunk warning, framework-dependent Release publish, 34 files / 69,876,515 bytes. All five lock hashes matched. Independent verification passed before and after relocation tests. Local TestServer returned the packaged index for work, projects, cash, salaries and System Status plus the referenced assets; API misses stayed JSON. No browser, service registration/dispatch, listener, certificate, credential, physical reader, database, provisioning, migration, persistence/restore exercise or full suite run. Real machine suitability, trust and renewal, effective ACLs/grants, automatic boot, physical workflows and recovery remain unverified. Next: Project Manager repository review only. Q-24 and wider Z1 gates remain open; no D8.

Final commands (Git Bash; empty scratch source; telemetry, advertising and certificate generation disabled):

```sh
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true DOTNET_GENERATE_ASPNET_CERTIFICATE=false NUGET_CERT_REVOCATION_MODE=offline
mkdir -p "$DELTA_SCRATCH_DIR/empty"
dotnet restore backend/Lithograph.slnx --locked-mode --source "$(cygpath -w "$DELTA_SCRATCH_DIR/empty")" -p:NuGetAudit=false -v:q --tl:off
export MSBUILDTERMINALLOGGER=off
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
s=$(cygpath -w "$DELTA_SCRATCH_DIR")
dotnet test backend/tests/Lithograph.UnitTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~Lithograph.UnitTests.Office|FullyQualifiedName~Lithograph.UnitTests.Architecture.|FullyQualifiedName~OfficeInitializationTests.|FullyQualifiedName~InstallationPairingTests.|FullyQualifiedName~DatabaseOptionsValidatorTests.|FullyQualifiedName~CookieSecurityTests.|FullyQualifiedName~Lithograph.UnitTests.Work.|FullyQualifiedName~AccessAdministrationRulesTests.|FullyQualifiedName~Lithograph.UnitTests.Finance.' --results-directory "$s" --logger 'trx;LogFileName=d6b-unit.trx' --logger 'console;verbosity=quiet'
dotnet test backend/tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~LocalOperationTests.|FullyQualifiedName~WorkTrackingPilotTests.|FullyQualifiedName~OfficeIncidentHttpTests.|FullyQualifiedName~OfficeHealthHttpTests.|FullyQualifiedName~OfficeHttpsHttpTests.|FullyQualifiedName~OfficeServiceHostTests.|FullyQualifiedName~OfficeAdmissionHttpTests.|FullyQualifiedName~OfficeSetupHttpTests.|FullyQualifiedName~TestDatabaseGuardTests.|FullyQualifiedName~TestStorageCleanupTests.|FullyQualifiedName~PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=d6b-http.trx' --logger 'console;verbosity=quiet'
git diff --check
git diff --cached --check
git diff --check origin/main...HEAD
```

PowerShell, clean source, independent tools and working directory in scratch:

```powershell
node scripts/release.mjs build 0.1.0-beta.13
$s=$env:DELTA_SCRATCH_DIR
New-Item -ItemType Directory "$s\review-cwd","$s\review-tools" | Out-Null
Copy-Item scripts/release.mjs,scripts/release-inventory.mjs,scripts/release.test.mjs "$s\review-tools"
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.13" "$s\d2b-relocated" -Recurse
$m=Get-Content -Raw "$s\LithographERP-Beta-0.1.0-beta.13\release-manifest.json" | ConvertFrom-Json
foreach ($p in $m.locks.PSObject.Properties) {if ((Get-FileHash $p.Name).Hash -ne $p.Value) {throw 'Lock mismatch'}; $p.Name}
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.13'
$env:LITHOGRAPH_TEST_SOURCE='361c13ab94de45786ba7866b7b3bfda181b28c36'
$env:LITHOGRAPH_TEST_MANIFEST='6ed75c7467393c03c655bcfb293d8942db7427e4d7f71ead2c9874e0f9cdbfd1'
Set-Location "$s\review-cwd"
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.13 361c13ab94de45786ba7866b7b3bfda181b28c36 6ed75c7467393c03c655bcfb293d8942db7427e4d7f71ead2c9874e0f9cdbfd1
node --test --test-reporter=dot "$s\review-tools\release.test.mjs"
```

Separate Git Bash process from repository root with the .NET settings above, then repeat independent PowerShell verify:

```sh
export LITHOGRAPH_TEST_RELOCATED_FRONTEND=1
s=$(cygpath -w "$DELTA_SCRATCH_DIR")
dotnet test backend/tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=d6b-relocated.trx'
```

## Z1-D7 — Temporary pilot enforcement (software review only)

Isolated `feat/z1-d7-pilot-enforcement` from fetched `origin/main` `9ea0103845dc9493968cb11bd19256d36a365d33`. [Owner decision A-DEP-64…66](docs/spec/03_DECISION_REGISTER.md#a-dep--temporary-option-a-enforcement-z1-d7). **Office startup remains unconditionally refused.**

`WorkTrackingPilot` is selected once from the exact Office host environment, not request or reloadable settings. `PilotApi` checks routed operations and query names before dispatch, with strict MVC input and explicit projections for mixed records. Access filters displayed permissions and guards role edits without changing the catalog, membership checks or protected role. Partners scopes creation and duplicate matching. Work scopes order queries, locked writes and artwork ownership; the existing command runner, image coordination and idempotent replay through `OrderView` remain in place. No schema, migration, dependency or frontend changes.

**D8 contract:** `POST /api/auth/login` and `GET /api/auth/me` return `workTrackingOnly: true` in the pilot (property absent otherwise), alongside filtered `permissions`. Use both; shared work permissions do not imply project access. System Status retains its separate navigation hint and per-operation checks. Use `/api/partners/client-selection` and `/api/work/orders?inProgress=false` for customer selection and paged history. Active groups exclude finished work; `derivedStatus` reports `finished` independently of payment. A-ORD-21's `pricing` is a work-state label only. Do not expect settlement, agreed prices, approval, receivables, payment subsections, calculator links or project fields.

**Verification:** locked offline restore, standard build (0 warnings/errors), 113 unit and 104 isolated integration cases passed, none failed/skipped. Nine `WorkTrackingPilotTests` cases include TestServer with synthetic module/runner responses, Director and employee restrictions, customer and artwork workflows, replay, status/finish, field isolation and Development/Testing contrasts. EF `ToQueryString` checked active and full-history search without opening a connection; neither pilot query includes Finance or agreed-price reads. Existing Office refusal, admission, CSRF, HTTPS and protected diagnostics regressions included.

Final commands (Git Bash, empty scratch package source):

```sh
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true DOTNET_GENERATE_ASPNET_CERTIFICATE=false
mkdir -p "$DELTA_SCRATCH_DIR/empty"
dotnet restore backend/Lithograph.slnx --locked-mode --source "$(cygpath -w "$DELTA_SCRATCH_DIR/empty")" -p:NuGetAudit=false -v:q --tl:off
export MSBUILDTERMINALLOGGER=off
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
s=$(cygpath -w "$DELTA_SCRATCH_DIR")
dotnet test backend/tests/Lithograph.UnitTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~Lithograph.UnitTests.Work.|FullyQualifiedName~AccessAdministrationRulesTests.|FullyQualifiedName~OfficeInitializationTests.|FullyQualifiedName~OfficeIsolationTests.OfficeRefusedBeforeApplicationRegistrationBuildOrStart' --results-directory "$s" --logger 'trx;LogFileName=d7-unit.trx' --logger 'console;verbosity=quiet'
dotnet test backend/tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~WorkTrackingPilotTests.|FullyQualifiedName~OfficeSetupHttpTests.|FullyQualifiedName~OfficeIncidentHttpTests.|FullyQualifiedName~OfficeHealthHttpTests.|FullyQualifiedName~OfficeAdmissionHttpTests.|FullyQualifiedName~OfficeHttpsHttpTests.' --results-directory "$s" --logger 'trx;LogFileName=d7-http.trx' --logger 'console;verbosity=quiet'
git diff --check
git diff --cached --check
```

No database, migration, physical installation, browser, full suite or Windows compatibility matrix run. Persistence, real concurrent locking and rollback were not exercised. Next: D7 review only; D8 requires separate authorization. Q-24, recovery staffing and wider Z1 gates remain open.

## Z1-D6a — Project Manager review corrections

Confirmed both findings on `d324cca0d96c9c38947a94d2fe2de7ee4c66f487`. The D1 guard compared each boundary only with Artwork. `OfficePlan` now also applies its bidirectional normalized overlap check to Control and the entire Releases tree against backup, explicit exclusions, temporary and public locations. Existing direct-path, alias, ACL and isolation checks remain.

`OfficeResources.ObserveAsync` previously let integrity-read connection failures reach the permanent provider latch. Integrity now checks independent evidence first and shares the narrow PostgreSQL refusal/reset classification with availability. An interrupted check with otherwise valid evidence pauses admission and reports the database incident, never a successful integrity check. Earlier failures, unknown errors, permissions, security and timeouts still block. Unchanged A-DEP-48 recovery requires two spaced full successes; another interruption resets progress.

**Verification:** standard build 0 warnings/errors; 206 unit and 54 isolated HTTP cases passed, 0 failed/skipped, including 12 new synthetic cases. Corrected one initial test expectation: a sibling under the root is not a descendant of the protected trees. `git diff --check` passed. PowerShell, separate scratch test directories, telemetry/workload advertising and certificate generation disabled:

```powershell
$s=$env:DELTA_SCRATCH_DIR
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
dotnet test backend/tests/Lithograph.UnitTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~OfficeInstallationTests.|FullyQualifiedName~OfficeStorageTests.|FullyQualifiedName~OfficeIsolationTests.|FullyQualifiedName~OfficeReadinessTests.|FullyQualifiedName~OfficeIncidentTests.' --results-directory "$s" --logger 'trx;LogFileName=final-unit.trx'
dotnet test backend/tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~OfficeHealthHttpTests.|FullyQualifiedName~OfficeIncidentHttpTests.' --results-directory "$s" --logger 'trx;LogFileName=http.trx'
```

No release rebuild, full suite or physical operations. The beta.12 evidence below applies to the original implementation only. Office activation remains disabled; D6a review only.

## Z1-D6a — Installation and provisioning software (for review only)

**Office startup remains unconditionally refused.** Isolated `feat/z1-d6a-installation` from fetched `origin/main` `fdc89cb4a9914168c054c2e3c18e138ddeb7bf96`. Clean release source `978ef9db4e37a913fe09a89a37be413bc7b44320`; only this evidence follows. [A-DEP-60…63](docs/spec/03_DECISION_REGISTER.md#a-dep--installation-software-z1-d6a), [procedure, required external preparation and limits](docs/reviews/office-maintenance.md). No new package, lock change, business schema, migration file, frontend, seeded account or deployment.

**Implementation.** `scripts/office-maintenance.ps1` uses the independent D2 verifier and one exact local command in the published API. `Program` returns without creating a host on the maintenance path, including failure. Ordinary host and design-time refusal remain. `Infrastructure/Installation` checks protected Windows inputs, console SID, service isolation, direct paths, ACLs, capacity and release contents. Installation receipts are create-only intents with separate completion hashes; a plan digest and installation UUID bind the sequence. Pair against a protected artwork marker and PostgreSQL database comment, not Access business state. Non-Office guards also reserve the owner login and Office directory.

`Provision` requires independently prepared roles/cluster and vacant resources; `Migrate` and `Update` explicitly apply verified forward EF scripts under `CommandRunner` on the paired open owner connection. Revoke owner CREATEDB after provisioning. History prefix, runtime grants, required tables/columns and Access reads are not proof of all constraints, triggers or effective OS/database policy. `Director` uses private input and the existing Access command, rechecking through schema and first-run eligibility under the Director lock before catalog changes. Pending Director submission can only be reconciled against committed initialization; other partial operations require intervention. No automatic resume.

`OfficeResources` supplies startup, initialization and continuing evidence, including restricted runtime identity, PostgreSQL, artwork, package, capacity and Windows HTTPS checks. `OfficeServiceHost.InstalledChecks` connects these to the existing bounded host, readiness and incident model with a five-second scheduling tick. It is not dispatched by `Program`, never grants admission and has no listener. No new diagnostics surface, actual notification, renewal or Director entitlement. Only connection refusal/reset is specifically classified as temporary by this provider; ambiguous failures block. Physical applicability of the narrow provider and all external preparation remain unverified.

**Evidence.** Cached locked restore; standard build 0 warnings/errors. **613 .NET passed** (402 unit including 24 installation cases, 210 isolated including the monitor/closed-admission case, one relocated TestServer case); **40 Node checks passed**. No failures or skips in final selections. PowerShell parser and `git diff --check` passed. Development corrections included nullable SID checks and Npgsql's `ScramSHA256` setting (the first synthetic parse rejected `scram-sha-256`). Offline `0.1.0-beta.12`: 294 npm packages from cache, existing Vite >500 kB warning, framework-dependent Release publish, 34 files / 69,851,427 bytes. All manifest lock hashes matched source. Independent relocated verification passed before and after tests.

Final commands (Git Bash restore with an empty local source; PowerShell thereafter, separate processes with telemetry/workload advertising and ASP.NET certificate generation disabled; fresh per-test `TEMP`/`TMP` under `$s = $env:DELTA_SCRATCH_DIR`):

```sh
dotnet restore backend/Lithograph.slnx --locked-mode --source "$(cygpath -w "$DELTA_SCRATCH_DIR/empty")" -p:NuGetAudit=false -v:q --tl:off
```
```powershell
$s=$env:DELTA_SCRATCH_DIR
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
dotnet test backend/tests/Lithograph.UnitTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~Lithograph.UnitTests.Office|FullyQualifiedName~Lithograph.UnitTests.Architecture.|FullyQualifiedName~Lithograph.UnitTests.Access.OfficeInitializationTests.|FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=final-unit.trx'
dotnet test backend/tests/Lithograph.IntegrationTests --no-build --no-restore --tl:off --filter 'FullyQualifiedName~Lithograph.IntegrationTests.OfficeIncidentHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeHealthHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeHttpsHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeServiceHostTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeAdmissionHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeSetupHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.|FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=final-isolated.trx'
$e=$null; [void][System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path scripts/office-maintenance.ps1),[ref]$null,[ref]$e)
node scripts/release.mjs build 0.1.0-beta.12
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.12" "$s\d2b-relocated" -Recurse
# Copied release.mjs, release-inventory.mjs and release.test.mjs to scratch review-tools.
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.12'
$env:LITHOGRAPH_TEST_SOURCE='978ef9db4e37a913fe09a89a37be413bc7b44320'
$env:LITHOGRAPH_TEST_MANIFEST='b83f4f1f032a1fead6ec95ab917c4044c62ad80e512506afc4c70ad997240db1'
Set-Location "$s\review-cwd"
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.12 978ef9db4e37a913fe09a89a37be413bc7b44320 b83f4f1f032a1fead6ec95ab917c4044c62ad80e512506afc4c70ad997240db1
node --test "$s\review-tools\release.test.mjs"
# Separate process from repository root. Repeat independent verify above afterward.
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

**Not run:** installer or published executable, physical readers, machine survey, service registration/dispatch, credentials, certificate or DNS work, database connection, SQL, migrations, Access creation, live listeners, backup/restore, browser or full suite. No verification of physical suitability, ACL inheritance, native key access, transactional migration compatibility or operational recovery. Next: D6a repository review only; no D6b, D7, employee use or Option A expansion.

## Z1-D5b.2 — Employee availability and Director System Status (synthetic, for review)

**Office remains unconditionally refused.** Isolated `feat/z1-d5b2-system-status-ui` from fetched `origin/main` at `fcc9a260c82c6b38e3eea0a72aa10397257656e6`. Scope: A-DEP-43…59, A-ACC-10, D5b.1 contract below. No migration, database access, new permission, dependency or operational configuration.

**Composition and access.** `OfficeHttpsRequests` marks admitted Office requests only after the minimal health short circuit. Successful login and `/api/auth/me` use `OfficeStatusEndpoints` to return a no-store `X-Office-View` navigation hint. This adds a membership lookup at session projection, not to health traffic. Missing/failed membership gives employee navigation; roles, names and permissions are not consulted. The hint can age until session refresh; it never authorizes anything. Status reads and writes retain their own live backend checks. The packaged document allowlist adds `/settings/system-status` only in Office; non-Office still returns 404. No changes to Program, startup, transport checks, health bodies, setup or admission.

**Shell.** The session client carries the hint in memory. `AppShell` mounts `AvailabilityNotice` only for Office sessions. One same-origin `GET /health/ready` at a time, credentials omitted, no cache or redirects, five-second timeout, next check 15 seconds after success or five after interruption. Only exact 200 `ready` clears an interruption. Initial readiness is silent; the dismissible recovery notice explicitly separates readiness from save outcome. Polling can miss short interruptions and browser timer throttling can delay notices. No liveness inference, session restore, navigation, page reload, command or recovery-key manipulation. `SessionGate` initial restore/offline and existing operation-specific handling remain unchanged.

**Settings.** `AppRoutes` and `SettingsFrame` expose the page only for the Director hint. `SystemStatusPage` shows the last protected snapshot, not live telemetry. Active and recent lists preserve server ordering, severity, evidence, UTC times, shared seen state and run-local history limits. `systemStatus.ts` accepts bounded labels and uses the existing API/CSRF client. Explicit acknowledgement submits only occurrence and revision; 204 and 409 both reread rather than editing locally or resubmitting. Failure removes details and controls, without rendering server messages. An interruption unmounts only the diagnostics report, invalidating late results; recovery requires a fresh authorized GET. No background authenticated interval or persisted report.

**Browser evidence.** Installed headless Chrome 159, new temporary profile, built `dist` served via DevTools Fetch interception at `https://synthetic.invalid` (no listening API or Office startup). `cd frontend && node "$DELTA_SCRATCH_DIR/browser.mjs"` used a disposable Node/CDP harness with synthetic session, branding, readiness, project and incident responses. Actual HTTPS enforcement and membership are separate TestServer checks, not proven by the browser simulation. PNG dimensions verified and no document horizontal overflow at either viewport.

| Scenario | 1366×768 | 1920×1080 |
|---|---|---|
| Employee direct status URL not found; Director sees concurrent capacity and certificate warnings, shared seen time and recovered database incident | [Status](frontend/evidence/z1-d5b2/status-1366.png) | [Status](frontend/evidence/z1-d5b2/status-1920.png) |
| Held project POST across readiness loss, then 503; revised title with original retry guidance | [Interrupted](frontend/evidence/z1-d5b2/interruption-1366.png) | [Interrupted](frontend/evidence/z1-d5b2/interruption-1920.png) |
| Readiness restored; same mounted input, later edits and uncertain-save instructions | [Recovery](frontend/evidence/z1-d5b2/recovery-1366.png) | [Recovery](frontend/evidence/z1-d5b2/recovery-1920.png) |

Browser assertions: one project POST through recovery; only a manual retry sent a second, byte-identical body with the same nonempty idempotency key. Director acknowledgement included CSRF and exact target; 409 refreshed escalated severity without a second POST, explicit second click received 204 and displayed the reread seen time. Subsequent 403 removed details. Initial harness check used case-sensitive HTTP header lookup; repeated with normalized header names. Browser coverage is representative, not every business form.

**Verification** (Git Bash, cached dependencies only; `$DELTA_SCRATCH_DIR/empty` was an empty local package source):

```sh
cd frontend
npm ci --offline --ignore-scripts --no-audit --no-fund
npm test -- SystemStatusPage AppRoutes SessionGate NewOrderPage orderCreateRecovery ProjectsPage
npm run typecheck
npm run lint
npm run build
cd ..
dotnet restore backend/Lithograph.slnx --locked-mode --source "$(cygpath -w "$DELTA_SCRATCH_DIR/empty")" -p:NuGetAudit=false
dotnet test backend/tests/Lithograph.IntegrationTests --no-restore --filter 'FullyQualifiedName~OfficeIncidentHttpTests|FullyQualifiedName~OfficeHealthHttpTests|FullyQualifiedName~PackagedFrontendTests|FullyQualifiedName~OfficeHttpsHttpTests|FullyQualifiedName~OfficeSetupHttpTests|FullyQualifiedName~OfficeAdmissionHttpTests' --tl:off
dotnet test backend/tests/Lithograph.UnitTests --no-restore --filter 'FullyQualifiedName~OfficeRefusedBeforeApplicationRegistrationBuildOrStart|FullyQualifiedName~OfficeIncidentTests' --tl:off
```

**Results:** 294 packages from cache. 38/38 frontend tests (six files), including malformed readiness, late diagnostics, 401/403/503, conflict, CSRF, and project recovery. Typecheck, lint and production build passed after moving unsupported MUI layout props into `sx`; existing Vite >500 kB chunk warning remains. Locked offline restore succeeded. 140/140 synthetic integration tests and 18/18 unit cases passed, none skipped, including Office refusal and the non-Office document miss. No full suite, live installation, real notifications or release export. Next: D5b.2 review only. D6, operational work and wider Z1 acceptance remain separately deferred.

## Z1-D5b.1 — Operational incidents and protected diagnostics (synthetic, for review)

**Office remains unconditionally disabled.** A-DEP-52…59 and A-ACC-10. Base `1e31dbc19d6df6c217afd8e347205404ff48f289`; clean implementation and release source `dbcdd846c024a297bbb734e61c868ac85134d8b5`. Only this evidence follows the verified source.

**Model.** `OfficeHealthPolicy` produces bounded findings from the same accepted facts, including separate integrity failures. `OfficeReadiness` passes per-domain decisions, not the dominant snapshot, to one run-local `OfficeIncidents` under the existing gate. Only D5a decides readiness. The corrected maintenance schedule, two complete spaced recovery successes, authorization, deadlines and stop precedence remain intact. Database and artwork interruptions resolve at the actual qualification transition. A fresh safe capacity reading or confirmed renewal can resolve its own warning independently; unknown renewal cannot. No event asserts overall ERP recovery or a business transaction outcome.

One active occurrence per domain/category. Repeated confirmation advances last observation (UTC decision time), not first detection or revision. Preserve peak severity until resolution; escalation increments revision and clears acknowledgement. Certificate expiry progresses Warning/Urgent/Critical/Blocking at 21/7/3 days and expiry. `Unavailable` indicates temporary interruption. `Confirmed`, `Unverified`, `AwaitingRecovery` and `InterventionRequired` distinguish current, last-known, pending and still-latched conditions. A later healthy sample cannot resolve a terminal block. `Recovered` advances revision and enters a separate newest-first queue of 100, ordered by transition rather than clock uniqueness. Recurrence gets a fresh random UUID. Active, seen and pending keys are finite; restart loses all records and acknowledgements, never restores admission or implies recovery.

**D5b.2 contract.** Only isolated Office `UseOfficeHttps` maps these routes. Direct HTTPS and ordinary admission precede session authentication. Each operation verifies current `IDirectorMembership` outside the gate, then rechecks readiness under it. Session or authority failure denies access; no fallback during outages. Normal API session activity and antiforgery apply, unlike the unchanged minimal health paths.

- `GET /api/system-status` → 200 no-store JSON `{availability, active, recent}` only while admitted. Active sorted by domain/category. Each item: `occurrenceId`, `revision`, `domain`, `category`, `severity`, `evidence`, `firstDetectedUtc`, `lastObservedUtc`, nullable `acknowledgedUtc` and `recoveredUtc`, `guidance` (`Review` + domain). Copies serialize outside the gate. No actor, resource identifiers, raw facts or provider messages.
- `POST /api/system-status/acknowledge` with existing CSRF and JSON `{occurrenceId, revision}` → 204, including repeats. Shared first seen time only. Invalid input 400; unknown, resolved or stale target 409 (refresh); authentication/authorization or CSRF 401/403; unavailable membership/admission 503. No check, repair, replay or readiness override.

**Delivery.** Immutable Opened/Escalated/Recovered/Recurred notices reference the exact occurrence revision. Reads still enforce time limits but only monitoring publishes pending time failures. One off-lock synthetic delivery and 32 FIFO waiting places; drop incoming overflow, absent-sink events and pending work at stop. No retries or coalescing beyond transition deduplication. Only explicit success counts; false/throw count as failures. Per-call cancellation registrations expire with delivery. Stop requests cancellation without joining the provider; `Drained` retains ownership through late completion and callback faults without extending the 30-second stop budget. A wedged provider may retain resources indefinitely. No guaranteed delivery or persistence.

**Acceptance evidence (executed unless noted).**

| Cases | Evidence |
|---|---|
| I1–10, I11–20 | `OfficeIncidentTests`: simultaneous warnings/outages and integrity findings, repeated samples, superseded tickets, timeout/late results, stale reads, exact certificate thresholds, renewal uncertainty, capacity latch, maintenance, interrupted recovery, recurrence and restart. I4 also repeated TestServer reads. |
| I21–35 | `OfficeIncidentHttpTests`: anonymous/forged, employee, all-permissions administrator, current and lost membership, failed validators, session expiry/revocation, CSRF, two Directors, conflicts, held verification across recovery/closure, transport and admission. Unit acknowledgement races and escalation test I29–33. |
| I36–40 | 102 tied-time resolutions with active warning retained, restart and sentinel checks in both suites, `OfficeHealthHttpTests` minimal responses and zero session/probe calls. Synthetic logs, headers, projections and notices only; not application-wide logging assurance. |
| I41–49 | Incident transition counts, failed and held synchronous/asynchronous sends, overflow and late outcomes; `OfficeServiceHostTests.DeliveryAndThrowingCancellationCallbackRetainOwnershipButNotHostStop` verified deferred one-time disposal. |
| I50–55 | All `OfficeReadinessTests` and `OfficeServiceHostTests` including six D5a and five dispatcher corrections. Held uncertain submission remained pending through incident recovery, submitted once. Setup, HTTPS, admission, route absence, actual `Program.BuildApplication` refusal after acknowledgement/recovery, package checks below. |

Source inspection only: real Access authentication/activity, membership and role synchronization, database-backed fixtures, frontend restore/offline, order/project drafts, dashboard movement, purchase and financial reconciliation. No frontend, database, schema, permission catalog, dependency or packaging changes. D5b.2 presentation and D6 physical readers, independent monitoring, actual notifications, retention, installation and deployment require separate authorization. No personnel or recipients assigned; recovery staffing remains unmet. Option A, open questions and wider Z1 acceptance unchanged.

**Verification.** Standard build 0 warnings/errors. Final filtered results: **587 selected/executed/passed, 0 failed/skipped** (378 unit, 208 isolated integration, 1 relocated). Original runner summaries for the first two; their scratch TRX files did not survive interruption. Same 16 staged files, no later source edits; inspected relocated TRX. Probes excluded. An intermediate test-only compile error was fixed by placing the sink in the already linked scenario fixture. Exact commands, separate PowerShell processes with the D5a process-local suppression settings below:

```powershell
$s=$env:DELTA_SCRATCH_DIR
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\final-unit").FullName
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeIncidentTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeReadinessTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeHttpsTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeCoordinationTests.|FullyQualifiedName~Lithograph.UnitTests.Architecture.|FullyQualifiedName~Lithograph.UnitTests.OfficeLifecycleTests.|FullyQualifiedName~Lithograph.UnitTests.Access.OfficeInitializationTests.|FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=final-unit.trx'
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\final-isolated").FullName
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.OfficeIncidentHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeHealthHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeHttpsHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeServiceHostTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeAdmissionHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeSetupHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.|FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=final-isolated.trx'
```

**Offline beta.11** — 34 files, 69,755,068 bytes. Initial assembly exited 1 during scratch stage cleanup (EPERM after package rename); excluded. Unchanged command in fresh disposable space exited 0. Same D5a scratch verifier-copy setup, locked offline preparation, RID-neutral framework-dependent publication, Windows service payload and notices. All five manifest lock digests matched source and the exact D5a hash table below. Independent verification passed before and after tests; **40 Node checks passed, 0 failed/skipped**. No published app startup or distribution.

```powershell
$s=$env:DELTA_SCRATCH_DIR
$env:DELTA_SCRATCH_DIR=(New-Item -ItemType Directory "$s\delta-scratch-retry").FullName
node scripts/release.mjs build 0.1.0-beta.11
Copy-Item "$s\delta-scratch-retry\LithographERP-Beta-0.1.0-beta.11" "$s\d2b-relocated" -Recurse
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.11'
$env:LITHOGRAPH_TEST_SOURCE='dbcdd846c024a297bbb734e61c868ac85134d8b5'
$env:LITHOGRAPH_TEST_MANIFEST='62493a81df79dadad7ce33ff71e7c7b37c48f028ad7986d8b437d86cd7f1a8f4'
Push-Location "$s\review-cwd"
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.11 dbcdd846c024a297bbb734e61c868ac85134d8b5 62493a81df79dadad7ce33ff71e7c7b37c48f028ad7986d8b437d86cd7f1a8f4
node --test "$s\review-tools\release.test.mjs"
Pop-Location
# Separate test process using original scratch root. Repeat independent verify afterward.
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\relocated").FullName
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

## Z1-D5a — review correction: evidence maintenance during recovery

**Office remains unconditionally disabled.** Reviewed `f939bcf5626c761ad186ece6de4da6a58b023490`; clean correction and release source `c16f50d4d559fcc331bbad03f53a18d11cb2896e`. Only `OfficeReadiness` scheduling and its unit tests changed before this evidence entry. A-DEP-43…51, all freshness limits, deadlines, lifecycle and ownership rules are unchanged.

**Confirmed before correction.** With only regression tests added, all three reproductions failed. The old `PollAsync` returned early during recovery spacing, suppressing ordinary due checks. With a database observation at t=31 and an artwork-only temporary failure dispatched at 60 and completed at 62, one-second polling from 63 through 91 still latched `Stale` at 91. Both fixed 30-second driver cases also missed the due database refresh at 60 after a temporary result at 32.

**Correction and driver contract.** Per-domain maintenance remains due from the previous dispatch. Only full recovery qualification waits 30 seconds from completion of the last round with a temporary fault or the last full recovery round. Successful maintenance refreshes evidence but neither counts as recovery nor moves that boundary. A new temporary result in any round resets progress and spacing. Only two distinct complete successful five-domain revalidations can reopen admission under the original authorization. Genuine staleness, unresolved failures, revocation and stop still prevail.

Call the synthetic `PollAsync` immediately after startup and keep ticking throughout pauses, independently of requests. Use a short driver interval (for example, at most 5 seconds between ticks including scheduling jitter), not a 30-second sleep after each result. Ticks during active work coalesce; call again promptly after it settles. With healthy batches completing in under 10 seconds, even a due time just missed by an in-flight batch allows another tick and a full check within the shortest 30-second due-to-stale margin (under 10 + 5 + 10 seconds). A fixed 30-second grid with two-second checks also passed, but a 30-second interval is not a general guarantee for arbitrary offsets or jitter. Check and freshness equality still fail closed. No driver or production registration was added.

**After correction.** Six targeted cases passed. Database maintenance at 63 prevented the false block; full successes at 92 and 122 restored admission only at 122. On the 30-second grid, the checks at 60 and 120 maintained evidence; two complete rounds at 90–92 and 150–152 recovered. A temporary fault during the 120–122 maintenance round instead required new full successes at 180–182 and 240–242. Missing the 120 refresh still blocked at 150; revocation and stop also prevented reopening. Controlled barriers verified that concurrent polls join the active round.

**Commands and evidence.** Reused the process-local telemetry, workload-update and certificate suppression settings and exact `unit.trx`, `isolated.trx` and `relocated.trx` commands in the original D5a entry below, with fresh disposable directories. Ran `dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q` before and after correction (0 warnings/errors both times). Targeted probes, each in a separate process:

```powershell
$s=$env:DELTA_SCRATCH_DIR
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\red").FullName
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeReadinessTests.OffsetArtworkOutage|FullyQualifiedName~Lithograph.UnitTests.OfficeReadinessTests.FixedCadence' --results-directory "$s" --logger 'trx;LogFileName=red.trx'
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\green").FullName
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeReadinessTests.OffsetArtworkOutage|FullyQualifiedName~Lithograph.UnitTests.OfficeReadinessTests.FixedCadence|FullyQualifiedName~Lithograph.UnitTests.OfficeReadinessTests.MaintenanceCannotOverride' --results-directory "$s" --logger 'trx;LogFileName=green.trx'
```

Final TRX inspection excluding probes: **544 selected, 544 executed, 544 passed, 0 failed, 0 skipped** (361 unit including 62 readiness, 182 isolated integration, 1 relocated TestServer). Existing in-flight recovery races, Office refusal, bounded shutdown and deferred ownership regressions passed. No real database, storage, certificate, DNS, service, listener or notification activity.

**Clean release.** Same cached offline process and scratch verifier-copy setup as below. `0.1.0-beta.10`: **34 files, 69,726,396 bytes** (+2 bytes vs beta.9), unchanged five lock digests, dependency layout and notice checks. Existing Vite chunk-size warning only. Relocated inventory and checksums verified independently before and after testing. **40 Node checks passed, 0 failed/skipped**. Only `IMPLEMENTATION_STATUS.md` changed after the release source.

```powershell
node scripts/release.mjs build 0.1.0-beta.10
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.10" "$s\d2b-relocated" -Recurse
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.10'
$env:LITHOGRAPH_TEST_SOURCE='c16f50d4d559fcc331bbad03f53a18d11cb2896e'
$env:LITHOGRAPH_TEST_MANIFEST='7a1075d428c0a570943d2123bf74c8e43a616f15d7e09031e476a6e9684bd2a7'
Push-Location "$s\review-cwd"
Get-FileHash "$s\d2b-relocated\release-manifest.json" -Algorithm SHA256
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.10 c16f50d4d559fcc331bbad03f53a18d11cb2896e 7a1075d428c0a570943d2123bf74c8e43a616f15d7e09031e476a6e9684bd2a7
node --test "$s\review-tools\release.test.mjs"
Pop-Location
# Run the original relocated.trx command below separately, then repeat the independent verify above.
```

## Z1-D5a — continuing readiness and safe admission (synthetic, for review)

**Actual Office startup remains unconditionally disabled.** [A-DEP-43…51](docs/spec/03_DECISION_REGISTER.md#a-dep--continuing-readiness-and-safe-admission-z1-d5a) record the approved scope. Base `4c6938106a1f6ce374c0162969337c05a0602164`; clean implementation and release source `aa95f47031912ddac7da50bf968140088f2b6991`. No production provider, scheduler, endpoint registration, listener, incident handling, notifications or activation mechanism.

**Readiness and evidence (R1–R6, R16–R26).** One `OfficeReadiness` belongs to the successful `OfficeLifecycle` run. Process responsiveness, Windows status, startup prerequisites, continuing health and separate business authorization remain distinct. No startup-only grace period for business admission: all five domains need new observations before authorization. `InitialEvidence` means not yet established, not an outage. Missing or invalid results are blocks. Immutable snapshots report Blocked before TemporarilyUnavailable before Warning before Available; only the last two permit a lease. Stop/terminal lifecycle state overrides the snapshot. Among concurrent blocks the higher `ReadinessIssue` ordinal wins, independent of completion order. Revocation is permanent for this run; there is no HTTP override.

`OfficeHealthPolicy` compares each result with its exact request object (unique per run, domain and invocation), in-window monotonic timestamp, original protected target and release path. Wrong category, previous ticket, future/old observation, unexpected cancellation, exception or timeout fails closed. Original target equality covers connection, artwork path, expected installation and release digest. Continuing checks reuse `StoragePathGuard.AcceptsOffice` on supplied directory facts, `InstallationPairing.Compare`, `OfficeInitialization.SatisfiesServicePrerequisite` and `OfficeHttps.Evaluate` with pinned D4 selection. Integrity also requires explicit environment selection, verified release, compatible schema and remaining gates. A future reader must actually establish fresh evidence for the selected resources, not relabel cached data. No real reader or independent verification of permissions exists.

Capacity inputs are signed 64-bit absolute bytes: `0 < critical < warning ≤ total`, `0 ≤ free ≤ total`. Direct comparison avoids overflow. Free at or below critical blocks; above critical through warning warns; above warning clears the warning. Missing, contradictory or impossible measurements block. Only explicit temporary storage interruption with still-approved path/permissions and no capacity claim can pause instead. Fixture thresholds are synthetic examples, not operational values. Read-only facts do not prove actual write capability. No preparation, disk enumeration, cleanup or repair operation exists in the reader contract. Expiration warnings use UTC time remaining (inclusive 21/7/3 days, most severe first); optional renewal Unknown, Confirmed and Problem are distinct. A confirmed problem warns independently. D4 validity is enforced on every snapshot/admission, including between hourly checks. Expiry or invalid transport latches closed.

**Synthetic schedule and supervision (R7–R15).** `PollAsync` is an explicitly driven scheduling tick, not a registered background loop. It schedules only due work, coalesces overlapping callers and does not replay missed intervals. No workstation or HTTP request drives checks. The following maximum ages, 10-second check limit, five-minute HTTPS integrity cadence and recovery spacing are engineering choices, not operating commitments:

| Domain | Normal cadence | Stale at age |
|---|---:|---:|
| Database availability | 30 s | 60 s |
| Artwork availability, permissions, isolation and capacity | 60 s | 120 s |
| Installation pairing, release, schema, Director and gates | 5 min | 10 min |
| D4 HTTPS selection, trust and key eligibility | 5 min | 10 min |
| Certificate expiration calculation and renewal status | 1 h | 2 h |

Two intervals allow a scheduled check plus bounded completion margin without indefinite reuse. HTTPS integrity follows installation integrity, not the slower warning calculation. Elapsed time includes scheduling and processing from dispatch, not just time since publication. Equality expires a check or evidence. Clock regression blocks; UTC validity and monotonic age are separate. Deadline timers and synchronous checks at poll, result, status and admission boundaries handle delayed callbacks. Initial freshness limits run from startup until the first observation. A missed freshness limit latches a block even if later reads succeed.

Due domains run independently outside the lifecycle lock, at most one worker and deadline timer per domain. An unresolved worker or cancellation callback retains that domain's slot after the decision, while other categories can still run. Late callbacks cannot publish or replace current evidence. Stop cancels checks asynchronously, prevents new scheduling and includes actual monitor ownership in the existing `Drained` barrier, not a second controlling wait. Repeated stop retains the original 30-second budget. A wedged worker may retain resources indefinitely; bounded decisions depend on runtime scheduling and do not prove termination. Startup deadlines and retry budgets are unchanged.

**Recovery and concurrency (R27–R36).** Only database starting, temporary connectivity loss and explicit temporary artwork loss permit automatic recovery. Negative results close admission immediately under the same lock as lease acquisition and stop. Pause neither cancels already admitted work nor restarts the lifecycle. Recovery requires two consecutive complete, newly dispatched five-domain rounds, each starting at least 30 seconds after the previous round completed. This uses the shortest normal cadence for sustained observations; the synthetic driver must tick sufficiently often to stay inside freshness limits. A repeated read or immediate tick cannot count. Any new temporary fault resets progress; other unsafe conditions latch. The final round must settle without a block, stale evidence, revocation or stop. Prior authorization remains necessary. A lost synthetic response after one submission showed no automatic replay. Existing command runner, order/project drafts, financial lookup, original payload/key and uncertain-result conventions were inspected and not changed; no real business command or transaction ran.

**HTTP boundary (R37–R42).** `OfficeHttpsRequests` handles only exact GET `/health/live` and `/health/ready` with identical raw target and path, no query, base path or prior endpoint. Duplicate guard registration is refused. The reserved segment rejects variants; no generic prefix bypass. D4 direct scheme, authority, optional Origin, binding, port, forwarding and certificate restrictions still apply. The final verified D4 selection permits transport-only status before initial continuing evidence, subject to its freshness limit. Invalid, stale or unestablished transport cannot obtain monitoring content. With safe transport, return `live` (200) or cached `ready` (200) / `unavailable` (503), `no-store`, with no internal detail. No claim that HTTP responses can traverse failed TLS.

The short circuit precedes routing, session handling, CSRF and React fallback. `AllowAnonymous` alone would not prevent `SessionAuthenticationHandler` → `AccessService.ValidateAsync` → conditional `SessionActivity.TouchAsync`. Tests supplied session and CSRF cookies, counted zero session/business invocations and no additional checks, and inspected headers, bodies and captured logs for sensitive sentinels. TestServer does not supply the wire target; the fixture supplies it for literal paths and explicitly tests missing and conflicting targets. Non-Office health registration and contracts were not modified. `HealthEndpointTests` and `DatabaseReadinessTests` were source-inspected **only** because their factories can attempt database access. Existing isolated packaged frontend health tests ran instead.

**Acceptance evidence.** `OfficeReadinessTests` covers R1–R8 and R10–R36 (clock boundaries, cancellation, held workers, old generations, simultaneous faults, capacity extremes, UTC threshold-adjacent ticks, terminal blocks, recovery races and leases). `OfficeHealthHttpTests` covers R9, R37–R41; `PackagedFrontendTests` also covers R40/R42. `OfficeServiceHostTests.HostTimeoutDoesNotReleaseResourcesStillOwnedByMonitor` verifies R14–R15 including eventual one-time release. R20 also rests on inspection of the read-only boundary. R43–R44: all five D3c.2 correction regressions and the registration-only managed lifetime test ran without native dispatch. The real `Program.BuildApplication` refusal was exercised after startup, healthy monitoring, separate authorization and admission; the service collection remained unchanged and unbuilt. R45: unchanged package inputs and independent release checks below.

**Final verification.** Standard solution build exited 0 with 0 warnings/errors; no worktree restore. TRX checks of classes, counters and results: **538 selected, 538 executed, 538 passed, 0 failed, 0 skipped**. Unit 355 = 56 readiness + 299 prior; isolated 182 = 28 monitoring HTTP, 37 service host, 45 packaged frontend, 24 HTTPS HTTP, 15 setup HTTP, 2 admission and 31 guards; relocated HTTP 1. Development probes excluded: corrected ten nullable-Int64 test inputs supplied as Int32 and two missing TestServer raw targets; focused reruns passed. No unfiltered suite. Commands from repository root in separate PowerShell processes with these process-local settings and fresh test directories:

```powershell
$s=$env:DELTA_SCRATCH_DIR
$env:MSBUILDTERMINALLOGGER='off'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q

$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\unit").FullName
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeReadinessTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeHttpsTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeCoordinationTests.|FullyQualifiedName~Lithograph.UnitTests.Architecture.|FullyQualifiedName~Lithograph.UnitTests.OfficeLifecycleTests.|FullyQualifiedName~Lithograph.UnitTests.Access.OfficeInitializationTests.|FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=unit.trx'

$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\isolated").FullName
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.OfficeHealthHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeHttpsHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeServiceHostTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeAdmissionHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeSetupHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.|FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=isolated.trx'
```

**Fresh clean release.** `0.1.0-beta.9`: **34 files, 69,726,394 bytes** (+33,792 vs D4: API +1,024 and Infrastructure +32,768). Same framework-dependent .NET 10 RID-neutral layout without apphost. Cached offline locked npm/NuGet preparation; existing Vite chunk-size warning. Service payload including Windows runtime implementation, notices, safe defaults, frontend, checksums and strict dependency checks preserved. Unchanged verifier passed from an unrelated directory before and after testing. **40 Node checks selected, executed and passed, 0 failed/skipped**. No new settings, secrets, operational monitoring data or generated artifacts tracked. All five release lock SHA-256 values match D4:

```text
frontend/package-lock.json                               760331b37da4e82b6ae0dd2981902addc621f207ec8521f964e8a948dc44cb2c
backend/src/Lithograph.Api/packages.lock.json             e4e2931188e12b568423f4bd2a95fec5c45e057ae99bf0d48a3f1124ec198ac1
backend/src/Lithograph.Application/packages.lock.json     aa1499bc70970569af17a4a60a101ed74b6af2640bd7885f58552626e8f83af2
backend/src/Lithograph.Domain/packages.lock.json          2241481b7e74dcdcd600303146b730ecc12cbd8e49aa55755ef95ee499fe229a
backend/src/Lithograph.Infrastructure/packages.lock.json  0edeee35d0b1bf6732bcba484285fe5c009a9eed89ba5e39871ec4964ef5b5b1
```

```powershell
# Separate release process with original temporary directory settings
$s=$env:DELTA_SCRATCH_DIR
$tools=(New-Item -ItemType Directory "$s\review-tools").FullName
New-Item -ItemType Directory "$s\review-cwd"
Copy-Item scripts/release.mjs,scripts/release-inventory.mjs,scripts/release.test.mjs $tools
node scripts/release.mjs build 0.1.0-beta.9
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.9" "$s\d2b-relocated" -Recurse
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.9'
$env:LITHOGRAPH_TEST_SOURCE='aa95f47031912ddac7da50bf968140088f2b6991'
$env:LITHOGRAPH_TEST_MANIFEST='49a92f2596d48e988ed3acbea896ef4d156d8e755951f011980c607e5700e82c'
Push-Location "$s\review-cwd"
Get-FileHash "$s\d2b-relocated\release-manifest.json" -Algorithm SHA256
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.9 aa95f47031912ddac7da50bf968140088f2b6991 49a92f2596d48e988ed3acbea896ef4d156d8e755951f011980c607e5700e82c
node --test "$s\review-tools\release.test.mjs"
Pop-Location
# Separate .NET test process, opt in only here. Repeat the independent verify above afterward.
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\relocated").FullName
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

Only this status entry changed after the clean release source. No physical monitoring, TLS, DNS, certificate store, database, operational storage, Event Log, service operation, published application execution or alert delivery. Next only with separate authorization: D5b diagnostics, incidents, acknowledgement and notifications. D6 must separately address physical readers, thresholds, permissions, installation and integration. Option A, business decisions, open questions, wider Z1 acceptance and recovery staffing are unchanged; operator, approver, independent verifier and absence cover remain unidentified and the prerequisite unmet.

## Z1-D4 — trusted Office HTTPS synthetic safeguards (for review)

**Office remains unconditionally disabled.** [A-DEP-37…42](docs/spec/03_DECISION_REGISTER.md#a-dep--trusted-office-https-z1-d4) are the authoritative planning facts and decisions. Base `b1c57a3f2ab52f289460bc1ad9341376e0b5b2aa`; clean implementation and release source `126a39c9419f0cb6802af89a4794f0ceb60a531c`. No production evidence reader, listener, certificate material, installation selection or activation route. `Program` and its process, argument, provider, pre/post-build and options safeguards remain unchanged.

**Eligibility (H1–H15).** `OfficeHttps` evaluates supplied facts, not a certificate store or Kestrel configuration. Require one complete endpoint with an HTTPS origin and independent matching, affirmative private binding evidence. Explicit listener port 1–65535 must equal the effective origin port (omission means 443); no padded or signed ports. Require a multi-label ASCII DNS name, labels 1–63 characters, at most 253 overall, alphabetic final label of at least two characters. DNS case is insignificant; reject trailing dots, IDNs including `xn--`, IP hosts, localhost, wildcards, whitespace, userinfo, paths, escapes, queries, fragments and ambiguous authorities. Only canonical dotted-decimal RFC 1918 IPv4 is supported as a candidate local address; reject IPv6 including mapped forms. Neither syntax nor hostname constitutes interface authorization. No actual network range or interface selected.

Require exactly one match for an explicit lowercase 64-hex SHA-256 certificate identifier, Office provenance, non-CA status, exactly one SAN (matching DNS, never inferred from CN), explicit TLS server-authentication usage, valid chain, accepted trust and revocation policies, matching protected private key and authorized runtime usability. Missing, invalid and unknown usage are distinct non-accepting inputs. The provider must establish all facts, including a stable digest of the chain and applicable policies; identifiers are not proof of trust. Injected UTC validity is `[NotBefore, NotAfter)`; boundary tests include offset-equivalent instants. Evidence records suppress protected detail in string representations. Outcomes use bounded categories (`HttpsEndpoint`, `HttpsCertificate`, `SelectionChanged`, or existing failure categories). No cryptography, real chain validation, trust simulation or automated rollover.

**Lifecycle (H16–H24).** Two bounded reads bring a successful attempt to 12 stages: check immediately after protected configuration, before storage/release/availability, and again after remaining deployment gates. Revalidate on every retry and compare immutable canonical endpoint and certificate snapshots, including chain-policy identity. Recheck validity before retry scheduling, successful completion, separate authorization and admission. An authorized lease carries the pinned selection, not request-selected resources. Only the two existing explicit temporary availability results permit the 5/10/20/30-second waits, five attempts maximum. Each HTTPS read participates in the 10-second check limit and the shared monotonic 180-second startup budget; shutdown remains 30 seconds overall. No background monitor. Tests covered changed but valid resources, revoked eligibility, expiry, cancellation during final recheck, non-returning reads, late success, terminal refusal and eventual drainage. Updated trace counts retain the previous gate and deadline assertions.

`OfficeServiceHostTests` showed no host-started callback or admission on invalid HTTPS evidence. Even after successful synthetic checks, service startup and separate authorization, actual `Program.BuildApplication` refused Office with the service collection unmodified and unbuilt. Inspection: modifying preparation, `ValidateOnStart` file probes, hosted catalog/company initialization and ordinary HTTP startup remain outside the synthetic composition. No real setup, transaction, database fixture or business command ran. All five corrected dispatcher-stop regressions passed; the official lifetime test only resolves, inspects managed properties and disposes without dispatch or Event Log access.

**Requests (H25–H33).** `OfficeHttpsRequests` and `OfficeServiceRun.TryAdmitHttps` replace the test-only admission adapter in lifecycle-enabled TestServer composition. Before routing, session handling or antiforgery, require direct HTTPS, one matching Host, matching local address/port and matching Origin when present. Reject forwarding claims, duplicate authority, conflicting pseudo-headers and non-origin-form targets. No proxy, redirect, CORS or cookie-domain expansion. Rejections were empty 400/503 responses, not a final employee-facing policy. Tests with a synthetic Director session and valid identity-bound CSRF recorded no additional session checks or login, logout, setup or file handler calls for invalid requests. Valid same-origin tests covered secure HttpOnly SameSite=Lax host-only cookies at `/`, CSRF bootstrap, missing and stale identity tokens, login, rate limiting, session restoration, logout/deletion, permissions and protected setup denial. The synthetic packaged frontend test exercised document/asset delivery, API errors and protected file routing through the same guard. React's existing relative requests and restoration workflow were inspected, not browser-tested. Non-Office composition, authentication and Rehearsal behavior were not changed.

**Verification (H34–H36).** Standard solution build: exit 0, 0 warnings, 0 errors; existing worktree assets sufficed. A development build's ambiguous test `Endpoint` reference was qualified before final verification. Earlier probes (128 unit, 63 isolated) passed and are excluded from totals. Final TRX counts: **452 selected, 452 executed, 452 passed, 0 failed, 0 skipped**, including 101 additional cases vs corrected D3c.2. Unit 299 = 75 HTTPS, 12 architecture, 18 coordination, 19 lifecycle, 18 initialization, 157 D1. Isolated 152 = 24 HTTPS HTTP, 36 service host, 2 admission, 15 setup HTTP, 31 fixture-independent guards, 44 packaged frontend. Relocated TestServer 1. Disposable preparation regression only; no database-backed fixture, real installation or physical service activity. Exact final commands from the repository root (PowerShell; separate processes with these suppressions and fresh test directories):

```powershell
$s=$env:DELTA_SCRATCH_DIR
$env:MSBUILDTERMINALLOGGER='off'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q

$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\unit").FullName
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeHttpsTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeCoordinationTests.|FullyQualifiedName~Lithograph.UnitTests.Architecture.|FullyQualifiedName~Lithograph.UnitTests.OfficeLifecycleTests.|FullyQualifiedName~Lithograph.UnitTests.Access.OfficeInitializationTests.|FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=unit.trx'

$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\isolated").FullName
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.OfficeHttpsHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeServiceHostTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeAdmissionHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeSetupHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.|FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=isolated.trx'
```

**Fresh offline release.** `0.1.0-beta.8`: **34 files, 69,692,602 bytes**, same file count and +22,528 bytes vs `0.1.0-beta.7` with new API and Infrastructure code. No new payload categories. The unchanged verifier confirmed service DLLs, Windows-specific runtime implementation, notices, safe defaults, frontend, inventory and checksums. Five dependency lock digests matched the previous release. No package declaration, framework, lockfile, release script or frontend change. No real hostname, key or certificate added to configuration, fixtures or payload. Existing Vite chunk-size warning only. Framework-dependent .NET 10 RID-neutral publication without apphost; cached offline preparation, no downloads. Independent relocation verification from an unrelated directory passed before and after testing with the same trusted revision, version and manifest SHA-256. **40 Node checks executed, 40 passed, 0 failed/skipped**. The separate relocated check served the actual verified frontend using the existing D2b in-memory procedure, not the published executable. Only this evidence file changed after verification.

```powershell
# Separate process with original temporary-directory settings
$s=$env:DELTA_SCRATCH_DIR
$tools=(New-Item -ItemType Directory "$s\review-tools").FullName
New-Item -ItemType Directory "$s\review-cwd"
Copy-Item scripts/release.mjs,scripts/release-inventory.mjs,scripts/release.test.mjs $tools
node scripts/release.mjs build 0.1.0-beta.8
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.8" "$s\d2b-relocated" -Recurse
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.8'
$env:LITHOGRAPH_TEST_SOURCE='126a39c9419f0cb6802af89a4794f0ceb60a531c'
$env:LITHOGRAPH_TEST_MANIFEST='c232f86d09411fdd3229ceef9c3f3aa1ffb83d9bbec6f6cb45531fa22765a1ab'
Push-Location "$s\review-cwd"
Get-FileHash "$s\d2b-relocated\release-manifest.json" -Algorithm SHA256
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.8 126a39c9419f0cb6802af89a4794f0ceb60a531c c232f86d09411fdd3229ceef9c3f3aa1ffb83d9bbec6f6cb45531fa22765a1ab
node --test "$s\review-tools\release.test.mjs"
Pop-Location
# Separate .NET test process, opt-in only here. Repeat the same independent verify above afterward.
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\relocated").FullName
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

**Limits.** TestServer scheme, authority and connection facts are synthetic, not a TLS handshake or proof of workstation/Chrome trust, key access or network isolation. No company website/DNS lookup, physical network or certificate/store activity, operational startup, service dispatch or deployment. D5 monitoring, ongoing readiness, alerts and operational diagnostics are next only with separate approval; D6 must separately establish infrastructure, binding, DNS, certificate provisioning and renewal, restricted key access, workstation trust and physical verification. No wider Z1 acceptance, Option A scope, business rule, open question or recovery staffing change. Recovery operator, approver, independent verifier and absence cover remain unidentified; the prerequisite remains unmet.

## Z1-D3c.2 — review correction: native stop during incomplete startup

Reviewed revision `9d329f1e896a479cbd457e2259f74c9379d120f1`; clean correction and release source `a567164de5bd6a3656f3965b85599b9ddf908eb4`. **Office remains unconditionally disabled.** No change to A-DEP-01…36, D3c.1 policy, dependencies, lockfiles, release tooling or ordinary startup.

**Confirmed defect.** In Microsoft runtime v10.0.16, `WindowsServiceLifetime.WaitForStartAsync` registers the stop event on `ApplicationStopped` and launches the service thread before returning its task. `OnStop` and `OnShutdown` call `StopApplication` and then wait using the timeout captured at wait entry. Generic Host links startup to `ApplicationStopping`. If startup is cancelled, `RunAsync` can go straight to provider disposal without the normal `Host.StopAsync` → `NotifyStopped` sequence. Updating the timeout cannot interrupt the existing native wait. Microsoft's `StopAsync` then joins the dispatcher; relying on its `Dispose` to signal the stop event is circular when disposal must follow that join.

**Correction.** Only the official dispatcher receives `DispatcherNotifications`, forwarding the host signals with a private stopped token linked to the real `ApplicationStopped`. After bounded coordination and failure signaling, the join worker also releases that token before requesting the native join. This handles disposal-only stops without publishing a false host-wide stop, disposing the lifetime early or granting a fresh budget. The token registration is released after dispatcher disposal. The handshake worker now distinguishes a queued invocation from a returned native start task: cancellation before entry or synchronous launch failure skips native stop, but cancellation after launch still joins once. Admission closes at the original stop boundary. The 30-second budget, failure detection, late-result protections and independent deferred ownership through `Drained` are unchanged.

**Regression.** Before correction, the new synthetic captured-wait probe on the reviewed code failed 1/1 with `Service coordination failed.` It used the real Generic Host `RunAsync`, held the prerequisite until the simulated native stop had captured 30 seconds, completed it after four simulated seconds, observed neither host started nor stopped, and advanced the remaining 26-second join timer with the wait still blocked. The corrected test explicitly holds dispatcher exit separate from the stop signal, verifies that signal before join and confirms no early disposal. Cooperative cancellation now gives zero failures; the same sequence with a genuine read fault retains one failure. The other three new cases cover queued cancellation before entry (zero starts/stops at the dispatcher boundary), synchronous launch failure (zero stops) and cancellation after entry (one stop). No native service callbacks, physical dispatcher, Event Log, database, listener, package downloads or published application execution. Actual Windows behavior remains unverified.

**Verification commands.** From the repository root, repeated the exact process-local .NET suppression settings, `dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q` and the full `unit.trx` and `isolated.trx` filtered commands in the original D3c.2 entry below, with fresh scratch directories. Build passed with 0 warnings/errors. Development probes below used separate `TEMP`/`TMP` directories (`red`, `green`); the first was the pre-fix single case, the second an intermediate 33/33 pass before expanding coverage. Neither is double counted.

```powershell
$s=$env:DELTA_SCRATCH_DIR
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.OfficeServiceHostTests.NativeStopDuringPrerequisitesReleasesCapturedWaitOnRunAsyncDisposal' --results-directory "$s" --logger 'trx;LogFileName=red.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.OfficeServiceHostTests.' --results-directory "$s" --logger 'trx;LogFileName=green.trx'
```

Final TRX inspection: **351 selected, 351 executed, 351 passed, 0 failed, 0 skipped**. Unit 224; isolated 126 (35 service-host, 2 admission, 15 protected setup, 31 guards, 43 packaged frontend); relocated 1. The actual Office refusal and existing non-cooperative join, incomplete shutdown and ownership tests passed. No database fixtures selected.

**Clean release.** Unchanged offline assembly, same scratch setup and verifier-copy procedure as below. `0.1.0-beta.7`: **34 files, 69,670,074 bytes**, all five lock digests match the previous release. Existing Vite chunk-size warning only. Independent verification passed both before and after **40/40 Node checks** (0 failed/skipped) and the relocated TestServer test, with the same trusted source, version and digest. Only this status file changed after verification.

```powershell
node scripts/release.mjs build 0.1.0-beta.7 > "$s\assembly.log"
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.7" "$s\d2b-relocated" -Recurse
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.7'
$env:LITHOGRAPH_TEST_SOURCE='a567164de5bd6a3656f3965b85599b9ddf908eb4'
$env:LITHOGRAPH_TEST_MANIFEST='3e2fa3c831ca7a9e9f82d3339b3a8dafcbf42125af476e3843b87455e1e89656'
Push-Location "$s\review-cwd"
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.7 a567164de5bd6a3656f3965b85599b9ddf908eb4 3e2fa3c831ca7a9e9f82d3339b3a8dafcbf42125af476e3843b87455e1e89656
node --test "$s\review-tools\release.test.mjs"
Pop-Location
# Separate .NET test process; opt-in only here.
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\relocated").FullName
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

## Z1-D3c.2 — controlled Microsoft Windows service hosting and release compatibility (for review)

**Actual Office startup remains unconditionally disabled.** [A-DEP-31…36](docs/spec/03_DECISION_REGISTER.md#a-dep--controlled-windows-service-hosting-z1-d3c2). Base `f87c539db2cf2347238d36e7ff5d6e87c6d5e52b`; clean implementation and release source `4f2aeb6794af3106c7d4ee7003c2095e08e4081f`. `Program` and the actual Office refusal, non-Office startup, authentication, health, persistence, command runner and frontend are unchanged. No service was installed or dispatched. No Windows Event Log, database, operational resource, real application listener, setup or published executable was exercised.

**Hosting.** The internal API `OfficeServiceHost` is not selected from `Program`, arguments or settings. Windows support, supplied service context and exact unambiguous Office selection are separate requirements. The embedding boundary checks `AppContext.BaseDirectory` against the supplied verified `<release>\app` before creating an empty Generic Host with an explicit content root. No default CWD selection, argument/environment overlays, secrets, JSON, reload or default Event Log providers. The adapter rechecks effective selection and pins the release root into D3a validation from the first attempt. Physical release trust, selection inputs and installation facts are not discovered here. `OfficeServiceRun` exposes only host coordination, timing and sanitized results, not construction, readers or an admission switch.

Inspection of Microsoft runtime v10.0.16 (`WindowsServiceLifetime`, its extension, `ServiceBase`, Generic Host, `ApplicationLifetime` and `HostingAbstractionsHostExtensions`) informed the composition. Directly construct the official lifetime behind the `IHostLifetime` adapter, without the context-aware convenience extension. Disable `AutoLog`; give only the native lifetime a null logger factory to prevent its content-root message. The isolated registration test resolved the actual implementation, checked provider absence, in-memory configuration, service status property and `AutoLog`, then disposed without starting. All tests that start a Generic Host substitute only the dispatcher boundary. Synthetic blocked/failed results and dispatcher failures signal non-success once (official service `ExitCode` 1064); this is neither a process exit nor evidence of SCM status delivery or recovery. Clean cancellation and intentional stop remain distinct from failure.

**Ordering and time.** Generic Host awaits the lifetime before startup validation. D3c.1 now owns the one-shot handshake inside its 180-second overall startup budget, followed by the unchanged ten read-only stages, 10-second check limits and finite pinned retries. This composition registers no modifying validators, catalog/company initialization, HTTP server or provisioning. Startup success never opens business admission. Even after successful synthetic host startup and separate admission, `Program.BuildApplication` refused Office with the service collection unchanged and unbuilt. D3b protections and direct-request regressions passed. No business transactions were executed.

`ApplicationStopping` explicitly initiates D3c.1 stop even after the startup token is detached. A hosted drain joins it before `ApplicationStopped` releases Microsoft's native wait. This is not the startup gate. Repeated calls share coordination. Native `OnStop`/`OnShutdown` wait for `ApplicationStopped`; the eventual `WindowsServiceLifetime.StopAsync` dispatcher join does not honor cancellation throughout. The adapter limits the native wait, suppresses a second wait on final join, supervises the join off the caller using only the remainder of the same 30-second budget and rechecks elapsed time. A synthetic join after 28 seconds got two seconds, not 30. The adapter reports failure on incomplete coordination and observes late completion separately. These are application-level bounds subject to runtime scheduling, not physical termination or an SLA.

**Ownership.** Generic Host `RunAsync` disposes its provider even after startup failure. The adapter retains its dispatcher separately through the actual join, and a dedicated resource owner independent of host DI through `Drained`. Disposal starts or joins stopping without synchronously awaiting drainage. The detached resource-release result reports cleanup failure without exposing details or reversing a terminal decision. Tests covered blocked handshake, timed-out reads, late faults, throwing/blocking callbacks, outstanding work, repeated disposal and cleanup. No automatic command repetition or rollback inference after one uncertain submission. Uncooperative operations can retain resources indefinitely. This does not protect arbitrary future container services; their ownership and physical stop behavior still require explicit verification.

**Dependencies.** SDK `10.0.401`, `net10.0`, `latestPatch`, warnings-as-errors, framework references, solution structure and locked CI policy retained. Only the API references `Microsoft.Extensions.Hosting.WindowsServices` directly, centrally set to `10.0.16`. Only three project locks changed. API: that direct package plus transitive `System.ServiceProcess.ServiceController` 10.0.16. IntegrationTests: same two via the API, root `CentralTransitive`. ASP.NET Core shared-framework pruning removes the other 28, including the Event Log chain. UnitTests lacks the same direct framework coverage; its API edge resolves the root centrally transitively and 29 transitives, all 10.0.16:

- Existing `Microsoft.Extensions.` names updated from 10.0.12: `Configuration.Abstractions`, `DependencyInjection`, `DependencyInjection.Abstractions`, `Logging`, `Logging.Abstractions`, `Options`, `Primitives`.
- Added `Microsoft.Extensions.` names: `Hosting.WindowsServices`, `Hosting`, `Hosting.Abstractions`, `Configuration`, `Configuration.Binder`, `Configuration.CommandLine`, `Configuration.EnvironmentVariables`, `Configuration.FileExtensions`, `Configuration.Json`, `Configuration.UserSecrets`, `Diagnostics`, `Diagnostics.Abstractions`, `FileProviders.Abstractions`, `FileProviders.Physical`, `FileSystemGlobbing`, `Logging.Configuration`, `Logging.Console`, `Logging.Debug`, `Logging.EventLog`, `Logging.EventSource`, `Options.ConfigurationExtensions`.
- Added `System.Diagnostics.EventLog` and `System.ServiceProcess.ServiceController`. Other locks (including `backend/packages.lock.json`), existing unrelated identities and versions unchanged.

**Acquisition evidence.** None of the 30 approved 10.0.16 identities had a global cache metadata marker. Read the official NuGet.org index, used its `v3-flatcontainer` HTTPS endpoint for the root then only exact allowlisted missing identities reported by isolated resolution (1 + 3 + 22 + 4 successful package downloads). Scratch `review.config` cleared inherited package/fallback sources, used only the scratch feed for packages and `https://api.nuget.org/v3/index.json` for audit. Initial partial-feed NU1101/NU1102 results were resolved by expanding only that feed and using `--force-evaluate`. Audit mode `all` completed without findings; isolated HTTP cache contained vulnerability index/base/update data. Verified 30 author and 30 repository signatures with offline revocation mode (not a fresh online revocation check); checked MIT declarations, cached package bytes against the downloads, lock content hashes against NuGet metadata and all changed identities/edges against the approved graph. A signed archive's raw SHA-512 is not NuGet's lock content hash. Repeated locked restores against an empty local source with an isolated cleared `offline.config` left the lock diff unchanged. No source settings persisted. Existing offline release assembly's `NuGetAudit=false` was not used for acquisition review.

**Commands and results.** PowerShell from the repository root, fresh per-process scratch settings. Acquisition commands below show the per-file invocation with `$id` restricted to the selected lowercase identity. Local configuration files, missing-ID list and all generated evidence were disposable.

```powershell
$s=$env:DELTA_SCRATCH_DIR
$env:MSBUILDTERMINALLOGGER='off'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:NUGET_CERT_REVOCATION_MODE='offline'
$env:NUGET_HTTP_CACHE_PATH="$s\http"
$file="$id.10.0.16.nupkg"
curl.exe -fsS --max-time 45 "https://api.nuget.org/v3-flatcontainer/$id/10.0.16/$file" -o "$s\feed\$file"
dotnet restore backend/Lithograph.slnx --force-evaluate --configfile "$s\review.config" --source "$s\feed" -p:RestoreAdditionalProjectSources= -p:NuGetAudit=true -p:NuGetAuditMode=all --nologo -v:q
dotnet nuget verify "$s\feed\*.nupkg" --all --configfile "$s\review.config" --verbosity normal
dotnet restore backend/Lithograph.slnx --locked-mode --force --configfile "$s\offline.config" --source "$s\empty" -p:RestoreAdditionalProjectSources= --nologo -v:q
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
dotnet publish backend/src/Lithograph.Api/Lithograph.Api.csproj -c Release --no-restore --self-contained false -p:UseAppHost=false -p:DebugType=none -p:DebugSymbols=false -o "$s\payload" --nologo -v:q
```

The publish probe identified the SDK layout; final release evidence below is from the subsequent clean commit. An intermediate CA1416 error was fixed by registering the official factory inside the supported Windows guard, not by suppression. Final standard build: **0 warnings, 0 errors**. TRX selection and result counts: **346 selected, 346 executed, 346 passed, 0 failed, 0 skipped**. Unit 224 (12 architecture, 18 D3c.1, 19 D3a, 18 D3b, 157 D1); isolated 121 (30 new service, 2 admission, 15 setup HTTP, 31 guards, 43 packaged frontend); relocated 1. Earlier 27-case service probe excluded from totals. No database fixture selected.

```powershell
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\unit").FullName
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeCoordinationTests.|FullyQualifiedName~Lithograph.UnitTests.Architecture.|FullyQualifiedName~Lithograph.UnitTests.OfficeLifecycleTests.|FullyQualifiedName~Lithograph.UnitTests.Access.OfficeInitializationTests.|FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=unit.trx'
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\isolated").FullName
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.OfficeServiceHostTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeAdmissionHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeSetupHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.|FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=isolated.trx'
```

**Clean release.** `0.1.0-beta.6`, **34 files / 69,670,586 bytes**, +4 files / 261,967 bytes versus D3c.1. Actual `.deps.json` target `.NETCoreApp,Version=v10.0`; runtime configuration requests `Microsoft.NETCore.App` and `Microsoft.AspNetCore.App` 10.0.0, no RID/apphost. The three service DLLs and identical full third-party notice from both signed packages account for 238,801 new bytes. Remaining net growth 23,166 bytes across existing files including application assemblies, metadata, attribution and inventory. No separate Event Log payload. New paths and sizes:

- `app/Microsoft.Extensions.Hosting.WindowsServices.dll` 28,968
- `app/System.ServiceProcess.ServiceController.dll` 34,640
- `app/runtimes/win/lib/net10.0/System.ServiceProcess.ServiceController.dll` 91,984 (RID `win`, asset type `runtime`)
- `notices/dotnet-10.0.16-THIRD-PARTY-NOTICES.txt` 83,209; `notices/managed.txt` updated with MIT attribution. Existing EF, Npgsql, SkiaSharp and frontend notices retained.

All five SHA-256 lock entries matched an independent `git archive` export of the same revision. Raw Git blob hashes differed due only to Windows line-ending conversion; LF-normalized contents matched. Export hashes:

```text
frontend/package-lock.json                               760331b37da4e82b6ae0dd2981902addc621f207ec8521f964e8a948dc44cb2c
backend/src/Lithograph.Api/packages.lock.json             e4e2931188e12b568423f4bd2a95fec5c45e057ae99bf0d48a3f1124ec198ac1
backend/src/Lithograph.Application/packages.lock.json     aa1499bc70970569af17a4a60a101ed74b6af2640bd7885f58552626e8f83af2
backend/src/Lithograph.Domain/packages.lock.json          2241481b7e74dcdcd600303146b730ecc12cbd8e49aa55755ef95ee499fe229a
backend/src/Lithograph.Infrastructure/packages.lock.json  0edeee35d0b1bf6732bcba484285fe5c009a9eed89ba5e39871ec4964ef5b5b1
```

Fresh offline locked assembly in a separate process with original temporary settings passed (existing Vite chunk-size warning). Independent verification from an unrelated scratch working directory passed before and after testing with the same trusted SHA, version and digest. **40 Node checks executed and passed, 0 failed/skipped**, including rebuilt inventories with missing or corrupted binaries/notices, missing Windows assets, invalid metadata, cache paths and unknown dependencies. No publisher authentication claim.

```powershell
$s=$env:DELTA_SCRATCH_DIR
$tools=(New-Item -ItemType Directory "$s\review-tools").FullName
New-Item -ItemType Directory "$s\review-cwd"
Copy-Item scripts/release.mjs,scripts/release-inventory.mjs,scripts/release.test.mjs $tools
node scripts/release.mjs build 0.1.0-beta.6 > "$s\assembly.log"
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.6" "$s\d2b-relocated" -Recurse
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.6'
$env:LITHOGRAPH_TEST_SOURCE='4f2aeb6794af3106c7d4ee7003c2095e08e4081f'
$env:LITHOGRAPH_TEST_MANIFEST='15af3e51fc9553bace5b781c5c7ac4a1b736e74a371790d7b9e17a8391e15c93'
Push-Location "$s\review-cwd"
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.6 4f2aeb6794af3106c7d4ee7003c2095e08e4081f 15af3e51fc9553bace5b781c5c7ac4a1b736e74a371790d7b9e17a8391e15c93
node --test "$s\review-tools\release.test.mjs"
Pop-Location
# Separate .NET test process, opt-in only here.
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\relocated").FullName
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

**Deferred.** D4 trusted office HTTPS is next only with separate owner authorization. D5 monitoring, diagnostics, notifications and availability policy; D6 installation, physical Windows service registration/identity/permissions, operational configuration, provisioning, protected initialization and physical verification remain outstanding. No change to Option A, Director authority, A-ACC-06, tenancy, files, open decisions or wider Z1 gates including A–J. Recovery operator, approver, independent verifier and absence cover remain unidentified; staffing prerequisite unmet.

## Z1-D3c.1 — bounded service lifecycle and availability coordination (for review)

**Office remains unconditionally disabled.** [A-DEP-25…30](docs/spec/03_DECISION_REGISTER.md#a-dep--bounded-coordination-and-availability-z1-d3c1) govern this synthetic checkpoint. Base `efda899e1f4000661891ad0302ac10efa6da685e`; clean implementation and release source `d55b3f1fe1efed79b7bf97d648ec5f0d2b0447a5`. No operational registration or production request adapter. The actual `Program.BuildApplication` refusal still left the service collection unchanged and unbuilt even after synthetic admission succeeded.

**Coordination.** One `OfficeLifecycle` owns one evaluation worker. The first start sets a monotonic 180-second budget including scheduling, all attempts and retry waits. Each of the ten ordered D3a/D3b stages (environment, configuration, storage, release, availability, database identity, artwork identity/pairing, schema, initialization, remaining gates) gets at most 10 seconds or the remaining startup budget, whichever is shorter. This includes synchronous work, reads, validation and continuation to the next transition; all storage inspections share one stage. Only the two A-DEP-15 temporary outcomes permit the 5/10/20/30-second waits. A retry revalidates the pinned selection. No timeout is retried.

One rearmed watchdog and checks under the state lock use `TimeProvider` timestamps, not tick ordering. At a transition, elapsed time at or beyond the limit fails closed: `StartupTimeout` before `CheckTimeout`, then controlling cancellation before progress. Timely stop or cancellation replaces startup supervision with one 30-second shutdown budget; no further success is possible. Repeated callers join without extending time. Shutdown includes the active evaluator or delay, cancellation callbacks and every outstanding work lease. Before expiry, a genuine rejection or failure survives stop; a callback fault takes precedence as `Unclassified`. At expiry `ShutdownIncomplete` is a failure even if the last release beats the timer callback. Terminal failures never restart.

**Ownership and admission.** Evaluation runs off the caller; `CancelAsync` signals without running reader callbacks on the controlling path. The coordination result need not wait for non-cooperative work. `Drained` separately tracks final release after stop/failure; the worker and callback observer consume late faults, and token sources remain owned until their users finish. No replacement operation. This bounds decisions, **not** physical execution: a worker, callback or lease may remain outstanding indefinitely, and timer delivery still requires runtime scheduling. No process termination, real-time guarantee or proof of rollback.

Admission starts closed. Only separate synthetic authorization after `PrerequisitesSatisfied` permits leases. Admission and stop share a lock; each lease releases once. The isolated TestServer adapter acquires before session handling and links request cancellation to stopping. Direct file, session, login and setup requests while closed returned synthetic 503 without invoking those operations. When open, authentication, permission and CSRF checks remained active; a Director with valid CSRF still received 403 on setup with zero setup calls. A synthetic lost response after one submission caused no replay. This is not a health or employee-facing response policy.

**Verification.** Standard solution build exited 0, zero warnings/errors, no worktree restore. Final TRX inspection: **316 executed, 316 passed, 0 failed, 0 skipped**. Unit 224 = D3c.1 coordination 18, architecture 12, D3a 19, D3b initialization 18, D1 regressions 157. Isolated 91 = D3c.1 admission 2, D3b HTTP 15, fixture-independent guards 31, D2b synthetic frontend 43. Relocated package 1. Earlier development probes (52 unit, 17 HTTP) passed and are not added again. Commands from the repository root (PowerShell; independent process-local settings, fresh scratch subdirectories):

```powershell
$s=$env:DELTA_SCRATCH_DIR
$env:MSBUILDTERMINALLOGGER='off'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q

$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\unit").FullName
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeCoordinationTests.|FullyQualifiedName~Lithograph.UnitTests.Architecture.|FullyQualifiedName~Lithograph.UnitTests.OfficeLifecycleTests.|FullyQualifiedName~Lithograph.UnitTests.Access.OfficeInitializationTests.|FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=unit.trx'

$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\isolated").FullName
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.OfficeAdmissionHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.OfficeSetupHttpTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.|FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=isolated.trx'
```

**Fresh D2a/D2b release.** In a separate process with the original temporary-directory settings, the unchanged assembler used offline npm and locked offline NuGet preparation in a disposable export. Existing Vite chunk-size warning. Framework-dependent .NET 10, RID-neutral `0.1.0-beta.5`: **30 files, 69,408,619 bytes**. Independently checked the relocated manifest hash, file count and bytes, and verified inventory/checksums before and after testing. Node **21 passed, 0 failed, 0 skipped**. No published application execution or distribution.

```powershell
$s=$env:DELTA_SCRATCH_DIR
$tools=(New-Item -ItemType Directory "$s\review-tools").FullName
New-Item -ItemType Directory "$s\review-cwd"
Copy-Item scripts/release.mjs,scripts/release-inventory.mjs,scripts/release.test.mjs $tools
node scripts/release.mjs build 0.1.0-beta.5 > "$s\assembly.log"
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.5" "$s\d2b-relocated" -Recurse
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.5'
$env:LITHOGRAPH_TEST_SOURCE='d55b3f1fe1efed79b7bf97d648ec5f0d2b0447a5'
$env:LITHOGRAPH_TEST_MANIFEST='f2c3727677ef8e052d6c1985520c2cf5faac8b47f42d12600c5e3c376ee3ffe3'
Push-Location "$s\review-cwd"
Get-FileHash "$s\d2b-relocated\release-manifest.json" -Algorithm SHA256
Get-ChildItem "$s\d2b-relocated" -File -Recurse | Measure-Object -Property Length -Sum
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.5 d55b3f1fe1efed79b7bf97d648ec5f0d2b0447a5 f2c3727677ef8e052d6c1985520c2cf5faac8b47f42d12600c5e3c376ee3ffe3
node --test "$s\review-tools\release.test.mjs"
Pop-Location

# Separate test process with the .NET settings above; opt in only here.
$env:TEMP=$env:TMP=(New-Item -ItemType Directory "$s\relocated").FullName
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

**Limits and next checkpoint.** Office registration and preparation, hosted catalog/company initialization, Access atomicity, transaction and idempotency paths were inspected, not executed. The file preparation regression used only disposable temporary storage. Future Office composition must gate even `ValidateOnStart` before modification; registering a hosted service first is insufficient. No database fixtures, live resources, real listener or Windows service tests. D3c.2 requires separate owner authorization for official Windows hosting, dependency/package review and native lifecycle behavior including outstanding work. D5 diagnostics and D6 authority, provisioning, persistent evidence and protected setup remain deferred. No change to Option A, authority, tenancy, files, unresolved decisions or wider Z1 acceptance including A–J. Recovery operator, approver, independent verifier and absence cover remain unidentified; staffing is unmet.

## Z1-D3b — protected initial Director setup (synthetic safeguards for review)

**Office startup remains unconditionally disabled.** [A-DEP-19…24](docs/spec/03_DECISION_REGISTER.md#a-dep--protected-initial-director-setup-z1-d3b) record the approved boundary. No Director, employee or operator was provisioned or assigned. No real credential, setup command, installation-authority mechanism, production initialization reader or activation route was added.

**Policy and lifecycle.** `OfficeInitialization` classifies supplied evidence without writing anything. Only affirmative new provisioning, verified prerequisites through schema, a confirmed absent or uninitialized Access row, zero users/directors, no outstanding attempt and separate local setup authority yield protected-setup-only eligibility. Ordinary application access and technical preparation alone do not qualify. A missing row is not proof of newness. Only a consistent existing, initialized installation with a positive active protected Director count and no unresolved result passes the service initialization check. The count means distinct active users assigned the system `DIRECTOR` role, not administrators by permission. Unknown, partial, conflicting or impossible evidence fails closed. A possibly submitted command with a lost response or cancellation requires authoritative reconciliation, never automatic repetition or recovery.

The D3a coordinator now evaluates typed facts after pairing and schema, not an approval boolean. Tests showed zero initialization reads after pairing/schema rejection, no remaining gate after initialization rejection, one simulated delay only for the preceding temporary outage, and no late success after stop. Even a valid result followed by successful synthetic lifecycle checks left `Program.BuildApplication` refusing Office before registration.

**HTTP evidence.** The real `AuthController`, authentication, authorization, antiforgery, error middleware and ephemeral TestServer composition used synthetic sessions, Access operations and initialization readers. `POST /api/auth/setup` produced 403 `CSRF_VALIDATION_FAILED` without valid CSRF and 403 `FORBIDDEN` with valid CSRF for anonymous, ordinary and Director sessions, including synthetic loopback. Office setup invocation count stayed zero across new, initialized, missing and inconsistent facts, with no setup-created session or automatic sign-in. A valid `GET /api/auth/setup-status` returned only `{"requiresSetup":false}`; unverified state or an unavailable/throwing reader returned 503 `HTTP_ERROR` without an invitation. Submitted and reader sentinels were absent from checked responses and captured logs. Explicit synthetic login and session restoration succeeded. Development, Testing and Rehearsal each retained their first-run invitation and delegated a valid request once to a counting fake (204, no session). No Rehearsal configuration or live host was used. Inspection of `sessionClient.restore` and `SessionGate` confirmed non-success stops restoration before the setup view; no frontend changes or browser execution.

**Inspection, not live verification.** The existing Access command, password validation/hasher, catalog application under the Director advisory lock, closure check, role assignment, singleton `InitializedAt`, command-runner transaction and rollback, and last-Director protections were inspected and not changed. Database-backed concurrency, membership queries and rollback tests were not run. Supplied facts are not proof of persistent state or authority. D6 must establish the trusted evidence source and Windows authority, provide tooling and private Director password entry, provision the database and metadata, and revalidate eligibility under authoritative concurrency protection before modification through the Access-owned atomic operation. D6 must also reconcile actual committed state after uncertainty. Emergency recovery is undecided.

**Standard verification:** clean implementation `0ffe914a0204459aad03fbf631d2d0356b8757ff`, base `c5c9a15eb4e0b80cacde8228640c796887dd774a`. Existing worktree assets; build 0 warnings, 0 errors. **33 new** (18 policy/lifecycle, 15 HTTP) plus **251 regressions** (188 D1, 43 D2b synthetic, 1 relocated TestServer, 19 D3a): **284 .NET cases selected, executed and passed; 0 failed, 0 skipped**. **21 D2a Node checks passed, 0 failed or skipped**. The fresh disposable `0.1.0-beta.4` export used offline npm CI and locked offline NuGet restore, no downloads or dependency changes. Vite reported the existing >500 kB chunk warning. The relocated copy (30 files, 69,404,523 bytes) passed independent version/source/digest verification before the HTTP check. No published executable was launched or distributed.

Commands from the repository root except the scratch verifier runs below. Separate disposable `TEMP`/`TMP` folders were used for each .NET test process, with telemetry and workload advertising disabled. The three D2a verification scripts were copied to scratch `review-tools`; `review-cwd` was a separate empty directory.

```powershell
$s=$env:DELTA_SCRATCH_DIR
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.Access.OfficeInitializationTests.' --results-directory "$s" --logger 'trx;LogFileName=policy.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.OfficeSetupHttpTests.' --results-directory "$s" --logger 'trx;LogFileName=http.trx'
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeLifecycleTests.' --results-directory "$s" --logger 'trx;LogFileName=lifecycle.trx'
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=unit.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.' --results-directory "$s" --logger 'trx;LogFileName=guards.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=synthetic.trx'
node scripts/release.mjs build 0.1.0-beta.4
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.4" "$s\d2b-relocated" -Recurse
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.4'
$env:LITHOGRAPH_TEST_SOURCE='0ffe914a0204459aad03fbf631d2d0356b8757ff'
$env:LITHOGRAPH_TEST_MANIFEST='d9587ddb8b9821af9be5cc679256babd9a5baf718b09b080813d8938a3a60322'
Push-Location "$s\review-cwd"
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.4 0ffe914a0204459aad03fbf631d2d0356b8757ff d9587ddb8b9821af9be5cc679256babd9a5baf718b09b080813d8938a3a60322
node --test "$s\review-tools\release.test.mjs"
Pop-Location
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

**Next, only after separate authorization:** D3c official Microsoft Windows service integration and release compatibility, including bounded startup and shutdown deadlines because D3a cancellation is cooperative. No service or D6 work started. Option A remains work tracking only; Director authority, A-ACC-06, tenancy and file rules remain unchanged. Q-24, Q-30, Q-17 and broader Q-16 remain open, P-16 proposed, and unresolved parts of Q-10, Q-19, Q-20, Q-21 and Q-25 remain open. All wider Z1 gates including A–J remain. The primary operator, restore approver, independent verifier and absence cover are unidentified; the recovery staffing prerequisite is unmet.

## Z1-D3a — synthetic service lifecycle and controlled stop (for review)

**Office startup remains unconditionally disabled.** [A-DEP-14…18](docs/spec/03_DECISION_REGISTER.md#a-dep--service-lifecycle-z1-d3) govern this checkpoint. `OfficeLifecycle` is internal and unregistered. It accepts only a `TimeProvider` and read-only prerequisite checks. `PrerequisitesSatisfied` is not business readiness. Even after that result, the actual `Program.BuildApplication` refusal test found the application service collection unchanged and unbuilt. No listener, setup, hosted initialization or package hosting was enabled.

**Progression and ordering.** One run per instance: `NotStarted` → `Starting` → `PrerequisitesSatisfied`, `Blocked` or `Failed`. Only the explicit database-starting and temporary-connectivity outcomes enter `WaitingForDependency` and then return to `Starting`. Traces checked environment → protected configuration (including expected identity validity and D1a database rules) → D1a artwork isolation → release → availability → D1b database and artwork pairing → schema → initialization → remaining gates. An early rejection stops later reads. Each retry repeats the earlier checks and rejects selection changes, including otherwise valid substitutions of connection, artwork, installation identity, release digest or release path. Only supplied synthetic facts were checked; no live probes or persistent identity sources were added.

**Failure and stop evidence.** A manually advanced `TimeProvider` recorded 5, 10, 20 and 30 seconds. Tests passed on the fifth allowed attempt and separately exhausted five attempts with exactly four delays and no final wait. Invalid configuration, denied access, unsafe storage, release, pairing, schema and gate failures did not retry. Unknown outcomes and exceptions failed closed. Results contain only state, issue and attempt count; credential, identity and exception sentinels were absent. Tests cancelled before start, in an active read, during delay and at the next-attempt boundary. Overlapping starts and stops joined one run: `Stopping` persisted until the outstanding check and cancellation callbacks completed, one cancellation signal was recorded, and late success yielded `Stopped`, not readiness. Unrelated cancellation and throwing callbacks remained failures. Stops after terminal failure preserved that outcome. No command runner, resource preparation, initializers or write-capable service appears in the lifecycle contract. A stop does not establish whether an already-submitted business command committed; transaction and uncertain-response handling are unchanged.

**Standard verification** on clean implementation `390d1bc0e41b15e7be418c02c90c325e0c782652`, base `3481fbfe5e9f842faf9c01a5121e266bc4a9ddbc`: existing worktree assets, build **0 warnings / 0 errors**. **19 new D3a tests**, **188 D1 regressions** (157 unit + 31 guards), **43 D2b synthetic tests** and **1 verified relocated-package TestServer test**: **251 .NET passed, 0 failed, 0 skipped**. Separately **21 D2a Node checks passed, 0 failed, 0 skipped**. No dependencies or lockfiles changed. The optional disposable `0.1.0-beta.3` release (30 files, 69,397,867 bytes) used D2a's fresh export with locked offline NuGet and offline npm CI, not a service build. Vite reported its existing >500 kB chunk warning. The copy was independently verified against the build's digest before the relocated test; no application executable or Windows service was started.

Commands from the worktree root; .NET runs used separate disposable `TEMP`/`TMP` folders, with telemetry and workload updates disabled. The Node verifier and tests were copied with `release-inventory.mjs` to scratch `review-tools` and run from a separate scratch working directory:

```powershell
$s=$env:DELTA_SCRATCH_DIR
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeLifecycleTests.' --results-directory "$s" --logger 'trx;LogFileName=lifecycle.trx'
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=unit.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.' --results-directory "$s" --logger 'trx;LogFileName=guards.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=synthetic.trx'
node scripts/release.mjs build 0.1.0-beta.3
Copy-Item "$s\LithographERP-Beta-0.1.0-beta.3" "$s\d2b-relocated" -Recurse
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.3'
$env:LITHOGRAPH_TEST_SOURCE='390d1bc0e41b15e7be418c02c90c325e0c782652'
$env:LITHOGRAPH_TEST_MANIFEST='ad5bca5eb9592b59f714ec4330a9e1848fd3dc28d1c6064e388881a1574cf66b'
Push-Location "$s\review-cwd"
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.3 390d1bc0e41b15e7be418c02c90c325e0c782652 ad5bca5eb9592b59f714ec4330a9e1848fd3dc28d1c6064e388881a1574cf66b
node --test "$s\review-tools\release.test.mjs"
Pop-Location
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

**Limits and next checkpoints.** Cancellation is cooperative; a non-returning check can delay completion. No physical shutdown, service-control behavior, request draining, live transactions, PostgreSQL, operational installation, deployment or recovery exercise was tested. D3b protected initial Director setup and D3c official Microsoft Windows service integration/package compatibility remain separate, unstarted authorizations. Detailed operational diagnostics remain for D5. Option A stays work tracking only; Director and employee authority, tenancy, files, open questions, proposed P-16 and all wider Z1 gates including A–J are unchanged. The primary operator, restore approver, independent verifier and absence cover remain unidentified; the staffing prerequisite is unmet.

## Z1-D2b — package-relative frontend delivery and routing (for review)

**Office startup is still unconditionally disabled.** No running profile selects this component. `Program`, D1 host and pairing gates, authentication, business endpoints and Development/Testing/Rehearsal routing are unchanged. Rehearsal still uses its approved repository `frontend/dist` and its existing resource pairs; only the underlying Windows final-path helper was factored to also check an already-open file handle. No Rehearsal host or tools ran.

`PackagedFrontend` defaults to `AppContext.BaseDirectory` (`<release>/app`), not the working directory or SDK static-web-asset metadata. It snapshots only the compiled index and flat, inventoried JS/CSS under `wwwroot`, checks hashes, sizes, direct directories, handle paths and link counts, and never translates an HTTP request into a filesystem path. Unlisted files are not served. [Release procedure and limits](docs/reviews/release-packaging.md#d2b-in-memory-http-verification-only). Navigation is restricted to GET/HEAD on the production React page list with GUID entity IDs and explicit `text/html` preferred over JSON. Query strings are preserved; HEAD omits the content. New React paths need corresponding review. Normal endpoints take precedence. Routing misses return 404 without an anonymous catch-all. The developer gallery, Vite source routes and opt-in designer are not public routes.

**Source and package:** clean `b3bfbe7d03d11d77fe0c091391b86ba20137625b` on base `2da6b513a0534e7e4939f0993c18f6baef9f5749`. `0.1.0-beta.2`: **30 files / 69,384,043 bytes**, manifest SHA-256 `8682440d4d825c79518b6b5d22b325e82c3d4cbe0827b62309a7641c62f04fc7`. Existing worktree assets supported the standard build (0 warnings/errors). D2a's clean export used offline npm CI (294 packages, scripts disabled), production `npm.cmd run build`, locked offline NuGet restore and framework-dependent .NET 10 Release publish without restore. No dependency changes or downloads. Vite warned about the minified chunk exceeding 500 kB. The unchanged verifier confirmed the relocated package against the independently recorded source, version and digest before and after HTTP checks. Inventory retained 10 managed assemblies and four native SkiaSharp assets. **21 D2a package checks passed**, including mutation, exclusion, path and dependency tests.

**HTTP evidence:** 43 synthetic D2b cases passed, including Windows disposable junction/hard-link rejection, changed bytes, missing or inconsistent inputs and Development/Testing fallback checks. The in-memory composition uses the real routing, controllers, session authentication, permission and fallback authorization, antiforgery, login limiter, error and health middleware. Session/employee/caller/access services, file bytes and readiness are synthetic; data-protection keys are ephemeral. No database service or readiness probe is registered. Initial checks caught a separator mismatch (now compare canonical paths against the open handle) and an incorrect assumption about the controller's final cache header. The test now compares against the same pipeline without package hosting. Final results:

| Request or condition | Observed response |
|---|---|
| Direct navigation and repeat GET/HEAD on 20 page patterns; approved JS and CSS | 200 `text/html`, `text/javascript`, `text/css`; `nosniff`, matching bytes, HEAD body empty |
| JSON-preferred or non-document navigation, missing/unlisted assets, prohibited files, API and health misses including case variants | 404 `application/json`, `NOT_FOUND`; no private sentinel or shell |
| Setup status, CSRF bootstrap, synthetic login and rate limit | 200 JSON, 204 with CSRF token, 200 JSON, 429 JSON; Secure/HttpOnly/SameSite=Lax cookies |
| Anonymous or expired protected request, insufficient permission, missing CSRF | 401, 403, 403 respectively, standard JSON codes; CSRF precedes unsafe API method rejection |
| Unsupported methods | 405 JSON when authenticated; selected anonymous method rejections returned 401 JSON under fallback authorization |
| Validation / unhandled error probes | 400 / 500 JSON, no exception details |
| Authenticated file response | 200 `image/png`, inline, `nosniff`, final no-cache/no-store matched ordinary pipeline |
| Liveness / simulated readiness | 200 JSON / 200 or 503 JSON |

**Actual package:** one additional TestServer case passed against a fresh relocated copy outside the checkout. `/`, `/orders/new?from=refresh` and `/projects` returned the exact 346-byte packaged HTML; `/assets/index-Di5I3ra_.js` returned the exact 1,282,019-byte JavaScript; `/api/missing` remained 404 JSON. CSS was tested synthetically, not emitted separately in this build. These checks use the component from the test build, not a running release executable or browser. **D1 regressions:** 157 unit + 31 fixture-independent guard cases passed, including both unconditional construction refusal and refusal after successful synthetic pairing. **232 .NET tests and 21 Node tests passed; 0 failed, 0 skipped** in the final runs.

Commands from the repository root except the copied Node verifier/tests run from a separate scratch working directory. Each .NET test process used disposable scratch `TEMP`/`TMP`; telemetry and workload advertising were disabled. The relocated test flag exists only in the test assembly.

```powershell
$s=$env:DELTA_SCRATCH_DIR
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=unit.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.' --results-directory "$s" --logger 'trx;LogFileName=guards.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.PackagedFrontendTests.' --results-directory "$s" --logger 'trx;LogFileName=synthetic.trx'
node scripts/release.mjs build 0.1.0-beta.2
# Fresh scratch copy: d2b-relocated; copied verifier, inventory and tests: review-tools
$env:LITHOGRAPH_TEST_RELEASE="$s\d2b-relocated"
$env:LITHOGRAPH_TEST_VERSION='0.1.0-beta.2'
$env:LITHOGRAPH_TEST_SOURCE='b3bfbe7d03d11d77fe0c091391b86ba20137625b'
$env:LITHOGRAPH_TEST_MANIFEST='8682440d4d825c79518b6b5d22b325e82c3d4cbe0827b62309a7641c62f04fc7'
Push-Location "$s\review-cwd"
node "$s\review-tools\release.mjs" verify "$s\d2b-relocated" 0.1.0-beta.2 b3bfbe7d03d11d77fe0c091391b86ba20137625b 8682440d4d825c79518b6b5d22b325e82c3d4cbe0827b62309a7641c62f04fc7
node --test "$s\review-tools\release.test.mjs"
Pop-Location
$env:LITHOGRAPH_TEST_RELOCATED_FRONTEND='1'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.IntegrationTests.RelocatedFrontendTests.VerifiedReleaseServesItsOwnIndexAndReferencedAssets' --results-directory "$s" --logger 'trx;LogFileName=relocated.trx'
```

**Limits / next checkpoint:** No listener, database access, real artwork, operational host, browser, installation or distribution. Local consistency checks do not authenticate a publisher. D3 scope and authorization remain for separate review; no service integration, HTTPS/network configuration or activation has begun. Persistent pairing and provisioning remain deferred under A-DEP-13. Option A, existing authority and open questions, wider Z1 gates including A–J, and all four unidentified recovery staffing entries remain unchanged. The staffing prerequisite is unmet.

## Z1-D2a — independent release assembly (for review)

**Assembly only; Office startup remains unconditionally disabled.** [A-DEP-11…13](docs/spec/03_DECISION_REGISTER.md#a-dep--independent-application-releases-z1-d2) record Aram's approved strategy and checkpoint boundary. See the [local procedure](docs/reviews/release-packaging.md) for offline assembly, independent verification and the manifest/checksum convention. No application source, startup, HTTP routing, dependency manifest or lockfile changed.

**Verified release:** `0.1.0-beta.1` from clean source `439e81334efa35994471ed41521a7d85a70df1ba`, built at `2026-12-13T18:48:08.424Z`, **30 files / 69,362,021 bytes**. Trusted manifest digest for that local verification: `2c4450f00119e06d54556c76cc0d0493e93e21f6f4a416b69240c56360c2abdb`. The directory contains `app/` (10 managed assemblies, SDK metadata, safe defaults, four native SkiaSharp libraries, and `wwwroot/` with the compiled index and one JS asset), `notices/` (7 files), `release-manifest.json`, `SHA256SUMS` and `RELEASE-INFO.txt`. The manifest hashes the five existing application dependency lockfiles. Package size includes the RID-neutral SDK's Windows x86/x64/Arm64 and macOS native image assets; retaining those assets does not certify a host architecture. Static inspection confirmed all three Windows PE machine IDs. No native decode or physical host compatibility was tested.

**Build evidence:** standard solution build succeeded with existing worktree assets. The fresh committed export isolated both builds from ignored worktree inputs; its npm and NuGet locked offline preparation succeeded without downloads, lifecycle scripts, package changes or extra runtime packs. An earlier standalone npm preflight failed when pointed at the same disposable file for both global and user configuration; distinct files fixed the preflight and the package build uses distinct files. The SDK also emitted Development/Rehearsal settings, IIS configuration and SkiaSharp native PDBs; those were excluded, not assumed absent. The SDK publish output, dependency map, runtime configuration, frontend references, notice files and payload hashes were checked.

```powershell
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
node scripts/release.mjs build 0.1.0-beta.1
# In the fresh export, the assembler runs:
npm.cmd ci --offline --ignore-scripts --no-audit --no-fund --include=dev --include=optional
npm.cmd run build
dotnet restore backend/src/Lithograph.Api/Lithograph.Api.csproj --locked-mode --configfile "$cfg" --source "$empty" --packages "$cache" -p:RestoreAdditionalProjectSources= -p:NuGetAudit=false --nologo
dotnet publish backend/src/Lithograph.Api/Lithograph.Api.csproj -c Release --no-restore --self-contained false -p:UseAppHost=false -p:DebugType=none -p:DebugSymbols=false -o "$publish" --nologo
```

`$cfg`, `$empty` and `$publish` were disposable scratch paths; `$cache` was the existing NuGet global package directory. With the package and verifier separately copied under Delta scratch, verification ran from a third, unrelated working directory:

```powershell
node "$tools\release.mjs" verify "$relocated" 0.1.0-beta.1 439e81334efa35994471ed41521a7d85a70df1ba 2c4450f00119e06d54556c76cc0d0493e93e21f6f4a416b69240c56360c2abdb
node --test "$tools\release.test.mjs"
```

**Package checks:** 21 passed, 0 failed, 0 skipped. Mutated copies rejected missing index/referenced asset, missing module/runtime metadata/managed dependency/native library, same-size edits, extras, forbidden settings/dump/map, malformed manifest, inconsistent checksums, wrong version/source/digest, traversal, case-duplicate paths, a redirected directory and incomplete staging. A repeat `build` for the same version refused the existing destination. A separate negative `dotnet <package>\app\Lithograph.Api.dll` invocation from an empty scratch directory with only `Office` selected in the child environment reached the existing pre-construction refusal and exited nonzero; the directory stayed empty. No listener, initialization or database was reached.

**Regression evidence:** standard filtered `dotnet test` from the worktree, with disposable `TEMP`/`TMP` and TRX files in Delta scratch, passed **157 unit cases** and **31 fixture-independent guards** (188 total; 0 failed, 0 skipped).

```powershell
$s=$env:DELTA_SCRATCH_DIR
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.|FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=release-unit.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.' --results-directory "$s" --logger 'trx;LogFileName=release-guards.trx'
```

No package was distributed and no operational resources, database connection, migrations, backup or rehearsal were used. **Next, only after separate approval:** D2b package-relative same-origin frontend hosting, navigation fallback, API separation and routing/security tests. Relocation verified files and the negative startup boundary, not HTTP hosting or ordinary operation. Persistent identity provisioning remains deferred to D6. Option A, open questions, wider Z1 gates and the unmet recovery staffing prerequisite remain unchanged.

## Z1-D1b — synthetic installation pairing and read-only validation (for review)

**Office startup remains unconditionally disabled.** Under [A-DEP-05…10](docs/spec/03_DECISION_REGISTER.md#a-dep--office-isolation-and-pairing-z1-d1), `InstallationIdentity` accepts only a nonzero UUID in lowercase `D` form (8-4-4-4-12), without trimming. `InstallationPairing` compares three independent results against protected configuration. Missing, unavailable, invalid, ambiguous, failed or mismatching results cannot establish a match. Diagnostics identify the stage and issue, not the values or reader exceptions. No identity is generated, adopted or repaired.

`OfficePairingValidator` is an internal synchronous check of supplied facts, not a registered service. It reuses D1a selection, database and storage checks in that order, then reads configuration, database and artwork identities. Recorded test traces (configuration/database/artwork reads): resource rejection **0/0/0**; invalid expected identity **1/0/0**; failed or mismatched database **1/1/0**; artwork failure, mismatch or match **1/1/1**. Null readers are unavailable. The coordinator has no write operations or startup dependencies. After a synthetic match the actual construction boundary still rejected Office with the service collection unchanged and unbuilt; separate options validation left a nonexistent disposable path absent. No request pipeline, hosted initialization or Director setup ran.

**D1b standard verification** on base `cc94a95e20e77076dc863f2116568ee7f0f4b216`: existing assets sufficed; **no restore**. Standard solution build exited 0 with no warnings or errors reported. Filtered `dotnet test` runs and TRX class counts: **28 new** (21 identity/policy, 7 coordination/refusal) and **160 D1a regressions** (128 unit, 1 temporary-directory preparation, 31 fixture-independent guards); **188 passed, 0 failed, 0 skipped**. Commands from the repository root, with telemetry and workload updates disabled and separate process-local `TEMP`/`TMP` directories under Delta scratch:

```powershell
$s=$env:DELTA_SCRATCH_DIR
dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.InstallationPairingTests.|FullyQualifiedName~Lithograph.UnitTests.OfficePairingValidatorTests.' --results-directory "$s" --logger 'trx;LogFileName=d1b.trx'
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.UnitTests.OfficeIsolationTests.|FullyQualifiedName~Lithograph.UnitTests.OfficeStorageTests.|FullyQualifiedName~Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests.|FullyQualifiedName~Lithograph.UnitTests.Authentication.CookieSecurityTests.' --results-directory "$s" --logger 'trx;LogFileName=d1a-unit.trx'
dotnet test backend/tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-build --no-restore --filter 'FullyQualifiedName=Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath' --results-directory "$s" --logger 'trx;LogFileName=d1a-directory.trx'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~Lithograph.IntegrationTests.TestDatabaseGuardTests.|FullyQualifiedName~Lithograph.IntegrationTests.TestStorageCleanupTests.' --results-directory "$s" --logger 'trx;LogFileName=d1a-guards.trx'
```

**Limits and proposed next checkpoint:** Review the persistent identity and provisioning contract separately before any implementation. Real protected configuration, authoritative boundary inventory, database metadata, artwork marker format, read-only source binding, credentials and maintenance grants remain unspecified and unverified. Pairing must be possible before first-run Director setup; Access `InstallationState` (singleton ID 1 and `InitializedAt`) remains solely a setup guard. No database connection, SQL, migration, physical installation resource, deployment, backup or rehearsal was used. Trusted HTTPS, deployment, operational access and recovery remain separate prerequisites. No D2 work has begun.

Option A remains work tracking only. A-ACC-06, Director authority, tenancy and file rules are unchanged. Q-24, Q-30, Q-17 and broader Q-16 remain open; P-16 is proposed; unresolved portions of Q-10, Q-19, Q-20, Q-21 and Q-25 remain open. The operator, restore approver, independent verifier and absence cover are unidentified. Recovery staffing is unmet and all wider Z1 gates, including A–J, remain.

## Historical Z1-D1a standard verification — `cc94a95e20e77076dc863f2116568ee7f0f4b216`

After publication of the corrected D1a commit, a separately authorized **locked offline restore** succeeded using only cached packages and a disposable offline NuGet configuration. This resolved the earlier missing-assets limitation for that checkout. Standard `dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q` succeeded with no warnings or errors reported. Standard filtered `dotnet test --no-build --no-restore` passed 128 cases in four unit classes, 1 isolated temporary-directory preparation case and 31 fixture-independent guards: **160 passed, 0 failed, 0 skipped**. No tracked modifications, dependency changes, database access, migrations or operational provisioning occurred. This was a separate D1a run, not D1b evidence. The earlier direct Roslyn results and limitations follow unchanged.

## Z1-D1a — follow-up to review of `024696d85501172347eae3f185d22eb8554a0757`

**Office startup remains unconditionally disabled.** Two corrections implement the existing A-DEP-05…10 contract; neither installs resources nor begins D1b.

1. **Storage:** The policy previously required a development drive, checkout and backup location to exist. Supplied facts now distinguish an existing component, confirmed absence (including a disconnected volume) and unknown resolution. Checkout and backup may explicitly have no applicable location. Known paths remain reserved even when absent; existing parents must resolve directly. Missing facts, contradictory declarations, access failures, redirects and missing artwork still fail. Synthetic tests include a C:-only Office host without D:, checkout or rehearsal, a disconnected backup, ambiguous or unreadable boundaries, overlap and independent siblings. No real inventory is inferred or provisioned.
2. **Design-time migration isolation:** The interceptor previously excluded Office but allowed other named substitutions. It now retains the selected target and endpoint/login, revalidates the primary configuration and checks the actual connection at creation and both opening callbacks. API and EF share argument checks before fallback. Tests cover all four correct selections, both directions of Development/Testing and rehearsal pair substitution, arbitrary/legacy databases, both Office identities, sanitized failures and EF `SetConnectionString` changes. Only a distinct provider connection to `postgres` with pooling and multiplexing off and a matching endpoint/login can use the maintenance exception; the primary must still pass its selected rules.

**Follow-up evidence:** Repeated the exact build, direct compiler and three filtered xUnit commands in the original D1a entry below with fresh scratch inputs. `dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q` still stopped at NETSDK1004 (missing assets). No restore or package changes. Direct Roslyn compilation succeeded for all six source sets; **128 + 1 + 31 = 160 passed**, zero failures/skips. This is not a standard MSBuild or `dotnet test` pass. `git diff --check` and `git diff --cached --check` passed.

Separately inspected the cached Npgsql EF provider 10.0.3 `CreateAdminConnection` implementation. A disposable probe (`dotnet "$s\clones.dll"`) created provider secondaries from invented settings for all four targets and invoked the guard callbacks directly: all four accepted, primary and secondary connections closed throughout. No connection was opened, no database fixture, command, migration or reset ran, and no installed resource or physical drive layout was checked. Live provider behavior and deployment remain unverified. Authoritative inventory and installation pairing are still unavailable; D1b requires separate approval after review and landing.

## Z1-D1a — Office environment and resource isolation (for review)

**Office is unavailable.** [A-DEP-05…10](docs/spec/03_DECISION_REGISTER.md#a-dep--office-isolation-and-pairing-z1-d1) record Aram's complete D1 contract. D1a checks host inputs before framework precedence can hide Office, then checks the effective host and configuration providers before application registration and again after build. The unconditional stop precedes `ValidateOnStart` (including the file probe), hosted catalog and company initialization, request handling and setup. There is no enable switch.

The shared Npgsql rules reserve the two identities; the design-time target list has no Office entry and a connection interceptor checks late overrides. The test fixture now requires an explicit Testing process **before** migration instead of supplying a constant on behalf of a not-yet-built host. Test cleanup, including the two opt-in browser fixtures, is restricted to direct, generated temporary leaves. Non-operational preparation checks existing ancestors before creating anything and rechecks before a create-new probe. The independent Office storage policy accepts supplied Windows directory and boundary facts only; the running application does not infer these facts or prepare Office storage.

**Verification from `22da7a719920d63f1104482bd4f9cc87b6e2615e` plus this change.** `dotnet build backend/Lithograph.slnx --no-restore --nologo -v:q` stopped with NETSDK1004 (no `obj/project.assets.json` in the isolated checkout). No restore or installation. Instead, a disposable PowerShell harness generated response files, implicit usings, friend declarations, runner entry points and runtime configs in Delta scratch. It used .NET 10.0.12 reference packs, installed source generators and cached locked assemblies (including xUnit v3 3.2.2). Direct compilation of the six source sets succeeded, not an MSBuild or `dotnet test` pass. Final compiler invocation per response file and runner commands (PowerShell; scratch inputs are transient):

```powershell
$s=$env:DELTA_SCRATCH_DIR
foreach ($name in 'Lithograph.Domain','Lithograph.Application','Lithograph.Infrastructure','Lithograph.Api','Lithograph.UnitTests','Lithograph.IntegrationTests') {
    dotnet "C:\Program Files\dotnet\sdk\10.0.401\Roslyn\bincore\csc.dll" "@$s\$name.rsp"
}
$env:TEMP=$env:TMP=$s
dotnet "$s\Lithograph.UnitTests.dll" -class Lithograph.UnitTests.OfficeIsolationTests -class Lithograph.UnitTests.OfficeStorageTests -class Lithograph.UnitTests.Persistence.DatabaseOptionsValidatorTests -class Lithograph.UnitTests.Authentication.CookieSecurityTests
dotnet "$s\Lithograph.UnitTests.dll" -method Lithograph.UnitTests.Files.FileStorageRulesTests.Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath
dotnet "$s\Lithograph.IntegrationTests.dll" -class Lithograph.IntegrationTests.TestDatabaseGuardTests -class Lithograph.IntegrationTests.TestStorageCleanupTests
```

**120 + 1 + 31 passed, zero failures or skips.** An earlier combined class/method filter selected zero; the separate runs above are the evidence. The empty-host test verifies refusal with valid synthetic resource inputs before application services are registered or built; no listener or database was started. The file tests exercised disposable paths and simulated redirections, not real junctions. Migration checks used selection and interceptor calls on a closed connection only. `git diff --check` and `git diff --cached --check` passed.

**Limits.** No database fixture, migration, readiness probe, reset, browser, operational/legacy resource, installation, backup or restore was used. `scripts/rehearsal.ps1` was source-inspected only: fixed pairs and targets, not proof of live path safety. In particular backup/copy relies on the integrity of its parent and contents. No protected installation inventory exists to identify arbitrary future aliases, remapped temp directories across accounts or paths swapped after checks. Provisioning must independently establish physical boundaries, permissions and separation of database authority. No PostgreSQL grants, hardware, network or deployment were verified.

**Next proposed checkpoint:** after review and landing, separately authorize Z1-D1b for read-only installation identity matching and startup ordering, not operational enablement. Option A remains work tracking only; no authority, permission, finance, tenancy, open-question or wider Z1 gate changes (including A–J; see Z1-D0 below). Q-24 remains open. The operator, restore approver, independent verifier and absence cover remain unidentified; the recovery staffing prerequisite is unmet.

## Z1-D0 — office deployment direction approved for planning

Aram approved the planning direction recorded at [A-DEP-01…04](docs/spec/03_DECISION_REGISTER.md#a-dep--lithograph-office-deployment-planning-z1-d0); the [owner packet](docs/reviews/z1-q24-owner-decision-packet.md) retains the existing scope, recovery and workload inputs and their evidence limits. Z1-D0 is documentation only: Z1-D1 and subsequent implementation are unstarted and need separate authorization. No equipment, deployment mechanism, access change, operational deployment or recovery rehearsal is authorized or verified.

Option A remains work-tracking-only; its technical enforcement requires a separate owner decision and does not alter A-ACC-06, Director authority or employee permissions. Q-24, Q-17, broader Q-16 and Q-30 remain open; Q-10 remains partially unresolved, P-16 remains proposed, and unresolved portions of Q-19, Q-20, Q-21 and Q-25 remain open. Z1's wider gates, including all A–J scenarios, are unchanged. This is not deployment readiness or operational approval. No tests, builds, machine or network inspection, database access, backup, restore or rehearsal were performed for this record. Next: review this branch.

## M10 loan-only checkpoint — accepted for synthetic testing only

Aram approved the implemented loan-only checkpoint for **synthetic testing** under [A-FIN-17 and A-FIN-96–99](docs/spec/03_DECISION_REGISTER.md), [Finance §29](docs/spec/modules/finance.md#29-m10-loan-event-api-testing-only) and the [M10 plan](docs/spec/04_IMPLEMENTATION_PLAN.md#m10--other-money-purposes).

- **Recording and classification:** One event records principal already received into one existing AMD account, or a documented principal-only, interest-only or combined loan payment. Each event has exactly one economic account movement. Explicit principal and interest portions reconcile exactly to the payment total; no split is estimated or inferred. Recording describes an already-made event and does not initiate a bank transfer. Principal received is distinct from customer receipts and sales; principal repaid is distinct from supplier payments and purchase expenses; interest remains separately identifiable in authorized loan details. This is not a general ledger or an automatic outstanding-loan calculation.
- **Integrity:** Whole-AMD amounts and required business dates are validated. Incomplete, inconsistent or invalid payment portions are rejected, and historical account balances protected. Permanent same-key duplicate protection and recovery apply; a changed payload under a committed key is rejected. Prior tests observed competing-command outcomes and integration with M9's inclusive cutoff balance calculation.
- **Permissions and privacy:** Loan recording, loan-detail visibility and account visibility are separate, with current authority required on posting, replay and recovery; Director status alone does not confer recording authority. Account history uses generic incoming and outgoing classifications, omitting protected lender, purpose, split and private loan-event identifiers from account-only reads. Private loan-detail reads do not grant account visibility.

**Previously verified worked example:** From an opening account balance of **0 AMD**, principal received was **1,000,000 AMD** and a documented payment comprised **100,000 AMD** principal repayment plus **10,000 AMD** interest, one **110,000 AMD** outgoing movement. Closing cash was **890,000 AMD**. There were exactly **two economic account movements, two private loan facts and two durable command claims**. The 890,000 AMD is net cash movement, **not outstanding loan principal**: the application does not calculate or certify remaining principal, a debt balance or a repayment schedule.

**Prior evidence and limits, not new verification:** Signed-in integration tests, independent PostgreSQL observations, frontend component tests, the successful historical browser workflow, the rejected-retry browser follow-up and implementation inspection are distinct evidence. The incoming-label correction addressed an inference issue: its [raw-response regression](backend/tests/Lithograph.IntegrationTests/LoanEventTests.cs) directly compared the generic incoming loan-receipt and employee-cash-return rows after excluding their distinct movement IDs. This equivalence is not a direct test of outgoing-label equivalence; outgoing labeling rests on implementation and other workflow evidence. No exhaustive confidentiality guarantee or dedicated connected cross-module isolation fixture is claimed.

Same-key protection does not identify a duplicate real-world bank event across workflows; the recorder's completion and recorded-elsewhere declarations remain necessary. Previously observed competing requests do not establish deterministic PostgreSQL overlap for every case or general stress-test coverage. No new verification was performed.

**Excluded:** loan repayment schedules, outstanding principal or verified debt-balance calculation, automatic interest calculation, loan-event corrections or reversals, owner funding and capital accounting, lease-specific recording, equipment classification, cross-workflow duplicate-event detection or linking, general ledger and operational use.

Option A remains work-tracking-only; Q-10 remains partially unresolved, Q-17 and Q-24 remain open, broader Q-16 remains open, P-16 remains proposed and Z1's wider acceptance requirements are unchanged. Unresolved portions of Q-19, Q-20, Q-21 and Q-25 remain open. This record is documentation only; no tests or database access were performed. Next: review this branch.

## M9 balance checks — accepted for synthetic testing only

Aram approved the implemented M9 check-only workflow as a separate **synthetic-only acceptance checkpoint** under [A-FIN-18 and A-FIN-92–95](docs/spec/03_DECISION_REGISTER.md), [Finance §28](docs/spec/modules/finance.md#28-m9-check-only-api-testing-only) and the [M9 plan](docs/spec/04_IMPLEMENTATION_PLAN.md#m9--balance-checks).

- **Comparison:** One selected AMD cash or bank account is compared with a physical cash count or comparable statement balance at an explicit inclusive end-of-business-date cutoff, from account opening through company today. The opening is counted once with effective history through the cutoff. The signed difference is observed minus recorded, distinguishing positive, negative and zero.
- **Preservation:** Preview and explicit save are separate. Saving creates no account movement, artificial income, expense or automatic adjustment. The original observation, reviewed ledger, signed difference, actor and timestamp are preserved; historical checks cannot be overwritten or deleted. A later comparison is separately labeled and does not replace the observation. A saved check does not freeze the ledger.
- **Concurrency and retry:** A changed cutoff balance invalidates the reviewed comparison and requires a fresh preview; an intervening history change with the same net cutoff balance does not invalidate a balance-only review. Identical same-key retries and authorized recovery return the existing check without duplication; changed requests on a committed key are rejected.
- **Permissions:** Reading independently requires account visibility and balance-check visibility. Saving, replay and recovery also require check-save authority; Director status alone does not confer check authority. Loss of authority while waiting for the account lock prevents an unauthorized save. Protected check information and underlying movement details retain their approved visibility boundaries.

**Previously verified example:** Desk cash's ledger was **250,000 AMD** and observed cash **247,000 AMD**, a **−3,000 AMD** original discrepancy. One immutable check was saved without a new account movement. A later legitimate backdated debit reduced the cutoff ledger to **247,000 AMD**; the separately labeled later comparison was zero while the original **−3,000 AMD** observation remained.

**Controlled competing-command outcomes:** When an account posting won first, the stale save returned **409**, with no check or completed save claim. When the check save won first, the original check remained, the subsequent account posting succeeded and the later comparison was calculated separately.

**Prior evidence and limits:** Previously recorded signed-in HTTP integration tests, PostgreSQL checks, frontend component tests and historical Chrome evidence are distinct. A positive bank discrepancy was verified at **API preview** level: observed **1,250 AMD** against recorded **1,000 AMD** produced **+250 AMD**. No dedicated positive-discrepancy browser capture or persisted positive bank-check assertion is claimed. The [historical Chrome workflow](frontend/evidence/m9/balance-checks/03-desk-cash-later-comparison.png) resumed after a harness issue, not as one uninterrupted session. No general stress testing, exhaustive transaction-order coverage or new verification is claimed.

Dedicated discrepancy investigation, automatic or manual financial adjustment implementation, check correction or void, transaction matching, full bank reconciliation, overdraft-policy changes and operational use are excluded. Option A remains work-tracking-only; Q-10 remains partially unresolved, Q-17 and Q-24 remain open, broader Q-16 remains open, P-16 remains proposed and Z1's wider gates are unchanged. Unresolved portions of Q-19, Q-20 and Q-25 remain open. This record is documentation only; no tests or database access were performed. Next: review this branch.

## M8 manual salary periods — accepted for synthetic testing only

Aram approved the implemented M8 checkpoints for **synthetic testing only** under [A-FIN-14, A-FIN-16 and A-FIN-75–91](docs/spec/03_DECISION_REGISTER.md), [Finance §27](docs/spec/modules/finance.md#27-manual-salary-draft-and-approval) and the [M8 plan](docs/spec/04_IMPLEMENTATION_PLAN.md#m8--manual-salary-periods).

- **Preparation and approval:** Manual base pay, overtime hours and rate, additive job-based pay, bonuses and deductions produce an exact positive whole-AMD net. A draft creates neither an obligation nor a movement; explicit approval seals exactly one salary obligation. Duplicate employee-month and stale approval are protected. Preparation, approval and detail visibility are separate; the approver's identity is verified and self-approval is prevented.
- **Salary advances:** An already-paid advance records one outgoing movement. Its partial or full application is explicit, to an eligible approved period of the same employee, never automatic and without another movement. Available-advance and unpaid-salary caps apply; reviewed balances are validated and stale reviews rejected. Salary advances remain separate from M7 expense advances and reimbursements.
- **Salary payments:** Already-made payments can partially or fully settle approved periods through oldest-first allocation or an explicitly reviewed manual split. Period identities and arrears remain separate. Excess is rejected without partial posting or automatic conversion to an advance. Historical balances, rollback, duplicate protection and retry recovery are guarded.
- **Confidentiality and competition:** Salary, account and M7 employee-money visibility and action permissions are separate; required actors have verified non-subject employee identities. Unauthorized API responses and discovery omit protected salary information. Account-only history uses generic outgoing descriptions without salary or employee identifiers. Previously verified competing draft, approval, payment and advance-application command outcomes are covered in their respective records, not assumed to demonstrate every execution order.

**Previously verified Scenario E:** One continuous synthetic visible-Chrome workflow opened cash at **500,000 AMD**, with **50,000 AMD** October approved arrears and **300,000 AMD** November approved salary. A **100,000 AMD** advance was issued and explicitly applied to November, leaving November **200,000 AMD** and total outstanding **250,000 AMD** before payment. A **150,000 AMD** salary payment allocated **50,000 AMD** to October and **100,000 AMD** to November. October ended at zero, November at **100,000 AMD**, and cash at **250,000 AMD**. Exactly two outgoing movements were recorded: the advance and salary payment. The prior record includes the [confirmed payment](frontend/evidence/m8/scenario-e/03-confirmed-payment.png) and [account-only history](frontend/evidence/m8/scenario-e/04-account-only-history.png).

The separately verified explicit manual split of **30,000 AMD** to the earlier period and **120,000 AMD** to the later period was **not part of Scenario E**. Other browser sessions, signed-in API integration tests and PostgreSQL competing-command checks are separate evidence. They do not establish additional isolation levels, every possible execution order or general stress testing. No dedicated connected simultaneous M7/M8 balance fixture or dedicated B2 salary-cost preservation test is claimed; no new verification was performed.

**Exclusions and open decisions:** Salary-cost allocation to orders or projects, statutory payroll and automatic tax calculations, administrative salary-period close, salary-basis corrections, salary-payment and salary-advance corrections, genuine returns of unused salary advances, automatic excess-payment classification, individual employee permission assignments and operational use are not accepted here. [A-FIN-77–78](docs/spec/03_DECISION_REGISTER.md) approve policy for close and post-close corrections; that policy is not implementation acceptance. The remaining portions of Q-19 and Q-25 remain unresolved.

Option A remains work-tracking-only; Q-10 remains partially unresolved, Q-17 and Q-24 remain open, broader Q-16 remains open, P-16 remains proposed and Z1's wider acceptance requirements are unchanged. This record is documentation only; no tests or database access were performed. Next: review this branch.

## M7 employee expenses and reimbursements — accepted for synthetic testing only

Aram approved the implemented M7 checkpoints for **synthetic testing only** under [A-FIN-58–74](docs/spec/03_DECISION_REGISTER.md), the [M7 plan](docs/spec/04_IMPLEMENTATION_PLAN.md#m7--employee-expense-advances-and-reimbursements), and [Finance §§23–26](docs/spec/modules/finance.md#23-expense-advances--first-m7-checkpoint).

- **Expense advances:** Company money issued to an employee creates one outgoing movement. Applying an existing advance to an eligible purchase creates neither another account movement nor duplicate purchase cost. Genuinely unused company cash returned creates one incoming movement. Applications and returns cannot exceed money held, and applications cannot exceed the supplier payable remainder.
- **Personal contributions:** An authorized Director confirms an employee's personal payment and atomically creates exactly one linked approved reimbursement obligation. Confirmation settles the applicable supplier remainder without reducing company cash, preserving purchase cost and remaining separate from salary.
- **Reimbursement payouts:** Partial and full payouts apply to one selected approval, preserving separate reimbursement identities and balances. Safeguards cover overpayment, historical account deficits, duplicate financial effects and unauthorized access.
- **Payout corrections:** An authorized active Director may void or replace the current payout with a required reason and explicit confirmation, without changing the employee or reimbursement obligation. Original audit history and correct effective economic history remain; retry recovery does not revive superseded payouts.
- **Boundaries:** Employee-held company money and reimbursement due are independent and not silently netted. Employee-money, account and purchase visibility remain separate; allocated standalone-order actual cost is preserved.

**Previously verified connected example** ([`715ae13` integration record](#m7--employee-reimbursement-correction-and-standalone-order-cost)): company cash opened at **80,000 AMD**. A **50,000 AMD** expense advance was issued; a **60,000 AMD** purchase was fully allocated to one standalone order. Applying the advance and confirming a **10,000 AMD** personal contribution left supplier remaining zero. An original **6,000 AMD** reimbursement payout was replaced with **4,000 AMD**. Replaying the original payout and correction did not duplicate effects or revive the superseded debit. A final new **6,000 AMD** payout made effective reimbursement **10,000 AMD, not 16,000 AMD**. Cash closed at **20,000 AMD**, employee-held money and reimbursement remaining were zero, and purchase and B2 order actual cost stayed **60,000 AMD** with the same allocation identity.

**Separate non-netting fixture:** The same employee held **20,000 AMD** of company money while the company owed that employee **10,000 AMD** on a separate reimbursement; both balances remained distinct. An earlier independent [unused-cash return example](docs/spec/04_IMPLEMENTATION_PLAN.md#m7--employee-expense-advances-and-reimbursements) started with **80,000 AMD**, issued **50,000 AMD**, applied **45,000 AMD**, returned **5,000 AMD**, and closed cash at **35,000 AMD**.

**Evidence limits:** The connected and non-netting cases are separate fixtures. Earlier signed-in browser sessions and database competition tests are distinct evidence from the connected verification. The new verification did not establish additional concurrency, alternative isolation-level, browser or general stress-test coverage. Its documented temporary no-migration fixture preparation was restored before committing. This acceptance records prior results; no new verification is claimed.

Unimplemented expense-advance and personal-contribution correction workflows remain excluded. Genuine employee returns of reimbursement money are distinct from correcting a recording mistake and remain deferred. Employee-held client cash under Q-17, M8 salary workflows and operational use are excluded. Option A remains work-tracking-only; Q-10 remains partially unresolved, Q-17 and Q-24 remain open, broader Q-16 remains open, P-16 remains proposed and Z1's wider gates are unchanged. This record is documentation only; no tests or database access were performed. Next: review this branch.

## M7 — employee reimbursement, correction and standalone order cost

**Passed on synthetic PostgreSQL data** (A-FIN-58–74, Finance §§23–26). `PersonalContributionTests.OrderCost.cs` connects the advance, purchase, allocation, personal contribution, approval, payouts and correction through one signed-in Director session. The cash opening was 80,000 AMD. The issue on 10 October 2026 preceded the purchase on 15 October in both posting order and business date. Paid now was off; recoverable tax was unconfirmed, with no deduction.

| Main case (AMD) | Cash | Held by employee | Supplier remaining | Reimbursement paid / due | B2 actual cost |
|---|---:|---:|---:|---:|---:|
| Issue 50,000 | 30,000 | 50,000 | No purchase or payable | No approval | 0 |
| Post and fully allocate 60,000 | 30,000 | — | 60,000 | — | 60,000 |
| Apply 50,000 | 30,000 | 0 | 10,000 | No approval | 60,000 |
| Confirm personal 10,000 | 30,000 | 0 | 0 | 0 / 10,000 | 60,000 |
| Record 6,000 | 24,000 | 0 | 0 | 6,000 / 4,000 | 60,000 |
| Replace with 4,000 | 26,000 | 0 | 0 | 4,000 / 6,000 | 60,000 |
| Replay each original command with its own key, checked separately | 26,000 | 0 | 0 | 4,000 / 6,000 | 60,000 |
| New 6,000 payout on the same approval | 20,000 | 0 | 0 | 10,000 / 0 | 60,000 |

The purchase total, actual cost and original payable face were each 60,000 AMD. One effective order allocation retained its ID and sequence. The issue was the only cash movement through confirmation. One personal contribution settled the supplier remainder and linked to one approved reimbursement. On 28 November the replacement retained the original cash account, business date and economic sequence. Audit identities preserved the superseded debit and linked offset and replacement. The original payout POST replay returned its original 6,000 receipt with **current** 4,000 paid and 6,000 due. Replaying the correction POST returned the identical correction. Neither replay added an audit row or revived the superseded debit. Final effective history showed only 50,000 issued, 4,000 replaced and 6,000 newly paid: **10,000 reimbursed, not 16,000**.

**Main run IDs:** order `01a26c31-479b-74e5-9324-7b69b8016bf4`, purchase `01a26c31-48ad-7d5c-b926-a946bb389897`, payable `01a26c31-48af-75af-88c3-39c27c04181e`, allocation `01a26c31-48e9-78d0-bd46-785c7c05aa52`, advance `01a26c31-4860-7260-9b8c-62d348b4fb62`, contribution `01a26c31-497e-7227-b269-eff8deb405f4`, approval `01a26c31-497f-774f-9bad-dec765ee0022`, original payout `01a26c31-49e0-7a7e-904c-d9a6bea168b7`, correction `01a26c31-4a55-7149-b5c5-f6d8891be014`, final payout `01a26c31-4b34-7801-b5de-a88cfdeaa759`.

**Independent non-netting case:** a fresh fixture issued 50,000 and applied 30,000 to one purchase. The same employee personally settled a separate 10,000 purchase. Signed-in reads then showed both **20,000 held** and **10,000 owed**, not one net balance. Cash stayed at 30,000 with one outgoing movement. Both cases used HTTP for business commands and financial figures; supplementary read-only EF checks covered global counts, identities and audit links not exposed together by those reads.

**Commands and preparation** (Git Bash, isolated Beta worktree, SDK 10.0.401). Fetched `origin/main` equaled `0a1852d9d1664538134179a0e2079765deb13652`; ancestry passed. For the no-migration build only, temporarily replaced `await db.Database.MigrateAsync();` in `AccessDatabaseFixture.InitializeAsync` (`AccessAuthenticationTests.cs`) with `Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));`. This substitution is required to reproduce the run without migration. P-18 remained unchanged. All database commands used the same prepared binary, explicit Testing and the separate test setting for exactly `lithograph_beta_test`. No migrations were pending or applied.

```sh
git fetch origin main
git merge-base --is-ancestor 0a1852d9d1664538134179a0e2079765deb13652 origin/main && git rev-parse origin/main
git switch --no-track -c test/m7-employee-reimbursement-order-cost origin/main
(cd backend && dotnet restore tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --locked-mode --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" -p:NuGetAudit=false)
# Apply the temporary initializer substitution above. Built twice, including after final test edits.
(cd backend && MSBUILDTERMINALLOGGER=off dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo)
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~PersonalContributionTests.M7_' --logger 'console;verbosity=detailed' --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~ExpenseAdvanceTests.Lookup_PagesOutstandingAdvancesWithoutTheFundingAccount|FullyQualifiedName~PersonalContributionTests.AlreadySettledPurchase_RejectsTheContribution_AndKeepsTheAdvance|FullyQualifiedName~PersonalContributionTests.Payout_TwoApprovalsAndHistoricalFunds_RollbackThenRecover|FullyQualifiedName~PersonalContributionTests.PayoutHistory_TransferAndExpenseAdvanceUseEffectiveCash|FullyQualifiedName~PersonalContributionTests.ReimbursementPayoutCorrection_' --logger 'console;verbosity=normal' --nologo
git diff --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~AccessAuthenticationTests.FreshDatabase_ReportsSetupRequired_AndHasNoUsers' --logger 'console;verbosity=normal' --nologo
# Final database operation above. Restore original initializer, verify no fixture diff, compile only.
git diff --exit-code -- backend/tests/Lithograph.IntegrationTests/AccessAuthenticationTests.cs
(cd backend && MSBUILDTERMINALLOGGER=off dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo)
git diff --check
git add -- IMPLEMENTATION_STATUS.md backend/tests/Lithograph.IntegrationTests/PersonalContributionTests.OrderCost.cs backend/tests/Lithograph.IntegrationTests/PersonalContributionTests.cs
git diff --cached --check
```

**Results and limits:** locked local restore and builds passed (0 warnings, 0 errors), including the compile-only build after restoring the initializer. Focused **2/2**; selected existing regressions **11/11** (advance lookup, settled-purchase rejection, separate approvals and historical funds, two effective-history cases and six correction checks). Final guarded fresh reset **1/1**: setup required, zero users and movements, baseline catalog and grants. Both diff checks passed. No failed or skipped selected checks. Not run: full suites, regressions requiring raw SQL fixture or permission writes, concurrency, alternate isolation, browser, performance or recovery rehearsal. No product, schema or operational changes. Next: review the evidence branch; no acceptance or merge implied.

## M6 cancellation and customer refunds — accepted for synthetic testing only

Aram approved the implemented M6 workflow as a separate **synthetic-only acceptance checkpoint** under [A-FIN-48–57](docs/spec/03_DECISION_REGISTER.md), the [M6 plan](docs/spec/04_IMPLEMENTATION_PLAN.md#m6--cancellation-and-refunds) and [Finance §17](docs/spec/modules/finance.md#17-customer-receipts--m4a-through-m4d-implemented).

- **Cancellation and decision:** Cancelling work does not automatically move money or erase financial history; treatment can remain pending until an authorized active Director explicitly decides it. Agreed-price history is preserved. Standalone orders and projects own their financial decisions; a project child has no independent decision.
- **Retained charge and authorization:** The Director previews and explicitly confirms treatment of underpaid, exactly paid and overpaid cases. Stale previews are rejected and duplicate decisions prevented. Refund commitments are sealed and distinct from reusable customer credit; authorizing a refund creates no account movement.
- **Payouts:** An authorized recorder can record an already-made partial or full payout against the existing authorization, with exactly one outgoing movement per recorded payout. Overpayment, insufficient funds and historical account deficits are guarded; permanent duplicate protection and lost-response recovery apply. Director decision authority and delegated payout-recording authority remain separate.
- **Payout corrections:** An authorized active Director may void or replace the current payout with a required reason and explicit confirmation. Original audit history remains; effective account balances and remaining authorization reflect the correction. Superseded or voided payouts are not revived, and cancelled work is not reopened.

**Previously verified Scenario F:** The original agreed price and allocated customer receipt were each **150,000 AMD**. The Director retained **50,000 AMD**, authorizing **100,000 AMD** for refund. A first **50,000 AMD** payout left **50,000 AMD** still to refund; a second **50,000 AMD** payout left zero. The original **100,000 AMD** commitment remained and the work stayed **Cancelled**. Independently tested underpayment of **30,000 AMD** against the 50,000 AMD retained charge left **20,000 AMD** due and no refund; exactly **50,000 AMD** allocated left neither debt nor refund.

**Previously recorded evidence, not new verification:** The [M6 decision integrity](#previous-slice--m6-decision-integrity) and [payout and correction](#current-slice) entries record signed-in HTTP integration checks; the M6 [plan](docs/spec/04_IMPLEMENTATION_PLAN.md#m6--cancellation-and-refunds) names the corresponding tests. Database-level payout-cap competition was verified under **Read Committed and Repeatable Read** for competing payouts, and separately for a correction versus a new payout. Frontend component tests and the separate decision, payout and correction browser sessions are recorded in the M6 entries; they are not a single continuous end-to-end browser run. The evidence does not establish every execution order, an independently attributed blocking chain or general stress testing.

Correcting a recording mistake is not recording genuine money a customer later sends back after a real refund. The [dedicated linked-return workflow remains deferred](docs/reviews/customer-returned-refund-money.md); that return is not classified as reusable credit and does not automatically increase refund due. Q-10 remains partially unresolved.

This acceptance does not extend to M7, other deferred workflows or operational use. Option A remains work-tracking-only; Q-24 and broader Q-16 remain open, P-16 remains proposed and Z1's wider gates are unchanged. This is a documentation-only record; no new tests, database access or browser verification were performed. Next: review this branch.

## Supplier-settlement card — accepted for synthetic testing only

Aram approved the read-only supplier-settlement card for **synthetic testing only** under [A-FIN-44–47](docs/spec/03_DECISION_REGISTER.md) and the [implementation plan](docs/spec/04_IMPLEMENTATION_PLAN.md#supplier-settlement-card).

An order shows only its own effective allocated purchase cost. A project includes its direct allocations and current child-order allocations exactly once, and lists each linked purchase once. Supplier payable, effective direct payments, net supplier advances applied and remaining payable are **whole-purchase figures**, not debt assigned to an order. Outside allocations, overhead and unallocated cost are excluded from this work's allocated cost. Payment corrections, advance releases and genuine refunds affect only their appropriate figures.

Opening the card writes nothing and changes neither financial records, customer settlement nor work completion. Existing permission boundaries apply: unauthorized allocated costs are omitted; account names and balances are excluded. No linked purchase is distinct from an existing purchase with zero remaining payable.

**Previously verified example:** One purchase has a 100,000 AMD supplier payable, with 60,000 AMD allocated to Order A and 40,000 AMD to Order B. Project allocated cost is 100,000 AMD. Effective direct payments are 50,000 AMD and the supplier advance still applied is 20,000 AMD. The 30,000 AMD remaining on the whole purchase appears once within the project.

**Evidence and limits:** The prior [integration-test record](#previous-slice--supplier-settlement-card) covers the API and its permission and financial cases. The separately recorded frontend component suite covers presentation behavior. The historical browser session in that same record observed the project figures and a work-only user's absence of the card; it did not demonstrate every API case. No new verification is claimed.

This acceptance does not accept M6, M7, refunds of direct supplier payments or operational use. Option A remains work-tracking-only; Q-24 and broader Q-16 remain open, P-16 stays proposed, and Z1's wider gates are unchanged. This is a documentation-only record; no tests or database access were performed. Next: review this branch.

## M5d supplier advances — accepted for synthetic testing only

Aram accepted M5d as a separate synthetic-only checkpoint under [A-FIN-13 and A-FIN-36–39](docs/spec/03_DECISION_REGISTER.md) and [Finance §21](docs/spec/modules/finance.md#21-supplier-advances--m5d). The scope includes recording one supplier advance before a purchase, its one outgoing deposit movement, and partial or full application to eligible purchases without another account movement. It includes advance-balance and payable limits, supplier identity and eligibility enforcement, application release and deposit-correction safeguards, separated permissions, protected account information and retry recovery. Purchase cost and allocated standalone-order cost are preserved.

**Previously recorded dedicated integration verification:** In the separate [standalone-order test at `2c50d53`](#m5d--advance-applied-to-a-fully-allocated-standalone-order-purchase), a 100,000 AMD advance preceded a 70,000 AMD purchase. Cash opened at 200,000 and closed at 100,000 AMD; 70,000 AMD was applied, leaving 0 payable and 30,000 unused advance. B2 standalone-order actual cost was 70,000 AMD, with exactly one original outgoing movement. Identical application replay did not duplicate effects; an extra 1 AMD application was rejected without changing financial records.

The dedicated run used the documented temporary pending-migrations check in place of the fixture's migration initializer; it was restored after the final guarded reset. It did not verify concurrency, alternate isolation levels, releases, corrections or a browser. The separate [earlier M5d integration and browser record](#previous-slice--supplier-advances) covers additional advance behavior; neither record establishes additional deterministic transaction overlap, alternative-isolation coverage or general stress testing.

## M5e supplier refunds — accepted for synthetic testing only

Aram accepted M5e as a separate synthetic-only checkpoint under [A-FIN-13 and A-FIN-40–43](docs/spec/03_DECISION_REGISTER.md) and [Finance §22](docs/spec/modules/finance.md#22-supplier-refunds--m5e), limited to genuine money returned by a supplier against an existing supplier advance and the approved correction safeguards. A refund produces one incoming movement to an eligible account, which may differ from the funding account. The original deposit, purchase actual cost, existing applications and supplier payable remain; the refund cannot exceed the available advance. The scope includes authorized recording, restricted financial visibility and active-Director correction authority, preserved history, rollback, lost-response recovery and duplicate protection. A deposit correction cannot reduce the deposit below the amount still applied plus effective refunds.

**Previously recorded evidence:** The [M5e signed-in integration tests](#previous-slice--supplier-refunds) and the separate historical browser session in that record are distinct. In the browser example, a 50,000 AMD advance had 20,000 AMD net applied to a purchase costing 100,000 AMD; a genuine 15,000 AMD supplier refund left 15,000 AMD available and 80,000 AMD payable. Funding cash was 150,000 AMD; receiving bank increased from 100,000 to 115,000 AMD. There was one original outgoing advance movement and one incoming refund movement. This is not the 100,000 AMD M5d example above.

The M5e integration record covers correction and competing-request cases not exercised in that browser session. Competing-request tests showed safe observed outcomes, but did not independently establish deterministic PostgreSQL transaction overlap or general stress-test coverage. No new verification is claimed.

**Common boundaries:** These are documentation records of previously approved synthetic checkpoints. Neither acceptance extends to refunds of direct supplier payments, customer refunds, supplier-settlement card acceptance or operational use. Option A remains work-tracking-only; Q-24 and broader Q-16 remain open, P-16 remains proposed and Z1's wider gates are unchanged. No tests or database access were performed for this record. Next: review this branch.

## M5d — advance applied to a fully allocated standalone-order purchase

**Passed on synthetic data.** `JobCostTests.StandaloneOrder_AdvanceSettlesPurchaseWithoutAnotherMovementOrCost` used signed-in Director HTTP commands and reads on PostgreSQL (A-FIN-13, A-FIN-36–39, Finance §21). The cash account opened at 200,000 AMD. The 10 October 2026 deposit preceded the purchase in both posting order and business date. The only movement throughout was the original **100,000 AMD outgoing supplier advance**.

| Checkpoint (AMD) | Cash | Available advance | Applied advance | Purchase cost / payable face | Remaining payable | B2 order cost |
|---|---:|---:|---:|---:|---:|---:|
| Deposit, before any purchase | 100,000 | 100,000 | 0 | No purchase or payable | — | 0 |
| 15 October purchase, Paid now off | 100,000 | 100,000 | 0 | 70,000 / 70,000 | 70,000 | No allocation yet |
| Full allocation, before application | — | — | — | — | — | 70,000 |
| Application, replay and rejected extra application (each reread) | 100,000 | 30,000 | 70,000 | 70,000 / 70,000 | 0 | 70,000 |

The deposit created no purchase, payable, cost allocation or direct supplier payment. The purchase supplier total was 70,000 AMD; tax was unconfirmed with no deduction. Exactly one order allocation was effective. `POST /api/finance/supplier-advance-applications` settled the whole purchase. Repeating the same request and key returned the identical application. With 30,000 AMD still available, a **fresh key for 1 AMD** returned HTTP 400, validation on `amount`: “This application is more than the amount still owed.” The test checked the purchase and advance details and lists, account history and B2 after each attempt. Supplementary read-only EF checks covered global counts and links not shown together by the API, including the movement-to-advance and application-to-payable/key identities. No direct supplier payment or duplicate allocation, application or movement appeared.

**Focused-run IDs:** order `01a26b08-d3ac-7a55-ab99-3691d0959412`, advance `01a26b08-d500-7235-b8ef-21ae35afd439`, movement `01a26b08-d531-75b3-8e79-13cd95652d8f`, purchase `01a26b08-d682-7bb4-8f72-80010e451fac`, payable `01a26b08-d6b4-7fa6-9738-27b7d494ff3a`, allocation `01a26b08-d7c9-72fc-9066-48d7c06ac6fb`, application `01a26b08-d827-70ed-a23d-b7f1e44eb809`.

**Commands and no-migration preparation** (Git Bash, isolated Beta worktree, SDK 10.0.401). Fetched `origin/main` was exactly `6eb37397cb5309f91e97f4a5b9bf7926750fe69e`; the ancestry check passed. Before building, temporarily replaced `await db.Database.MigrateAsync();` in `AccessDatabaseFixture.InitializeAsync` (`AccessAuthenticationTests.cs`) with `Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));`. This preparation is required to reproduce the no-migration run. The unchanged P-18 guard approved the separate test setting for exactly `lithograph_beta_test` under explicit Testing. No pending migrations were found and none were applied. The three database commands used the same prepared binary.

```sh
git fetch origin main
git merge-base --is-ancestor 6eb37397cb5309f91e97f4a5b9bf7926750fe69e origin/main && git rev-parse origin/main
git switch --no-track -c test/m5d-advance-standalone-order-cost origin/main
(cd backend && dotnet restore tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --locked-mode --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" -p:NuGetAudit=false)
# Apply the temporary initializer substitution above. Built twice, including after final test edits.
(cd backend && MSBUILDTERMINALLOGGER=off dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo)
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~JobCostTests.StandaloneOrder_AdvanceSettlesPurchaseWithoutAnotherMovementOrCost' --logger 'console;verbosity=detailed' --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~SupplierAdvanceTests.DepositThenApplication_KeepsOneMovementAndThePurchaseCost|FullyQualifiedName~SupplierAdvanceTests.PaidPurchase_RejectsAnApplicationPastTheRemainder|FullyQualifiedName~SupplierAdvanceTests.LostResponses_ReturnTheSameDepositAndApplication' --logger 'console;verbosity=normal' --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~AccessAuthenticationTests.FreshDatabase_ReportsSetupRequired_AndHasNoUsers' --logger 'console;verbosity=normal' --nologo
# Final database operation above. Restore original initializer, verify no fixture diff and compile only.
git diff --exit-code -- backend/tests/Lithograph.IntegrationTests/AccessAuthenticationTests.cs
(cd backend && MSBUILDTERMINALLOGGER=off dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo)
git diff --check
git add -- IMPLEMENTATION_STATUS.md backend/tests/Lithograph.IntegrationTests/JobCostTests.SupplierAdvance.cs backend/tests/Lithograph.IntegrationTests/SupplierAdvanceTests.cs
git diff --cached --check
```

**Results and limits:** locked local restore and builds passed, including the compile-only build after restoring the initializer. Focused **1/1**, selected M5d regressions **3/3** (deposit/application, payable limit, lost responses and replay), final guarded reset **1/1** (setup required, zero users and movements, baseline permission catalog and grants). Both diff checks passed. No failed or skipped selected tests. No concurrency or alternate isolation-level verification, full suite, releases, corrections, supplier refunds, browser, performance or recovery rehearsal. No product or schema changes. Next: review the test and evidence; no operational acceptance or merge.

## M5c supplier-payment correction — accepted for synthetic testing only

Aram approved M5c as a separate **synthetic-only acceptance checkpoint** under [A-FIN-30–35](docs/spec/03_DECISION_REGISTER.md) and [Finance §20](docs/spec/modules/finance.md#20-supplier-payment-correction). The accepted scope covers voiding or replacing the current supplier payment, including one originally entered through Paid now, by an active Director with account-view and purchase-read eligibility. A reason and explicit confirmation are required. Original financial records remain and correction history is append-only; effective account balances and remaining supplier payable reflect the correction. Safeguards reject overpayment and historical account deficits. Retries are idempotent and a lost response can be recovered. Replaying the original Paid now purchase cannot revive a voided payment. Correction creates no additional purchase or allocated order cost.

**Previously recorded evidence, not new verification:** The earlier [signed-in integration and browser record](#previous-slice--supplier-payment-correction) covers correction behavior and its safeguards; it is separate from the [concurrency verification at `8b6bf6e`](#m5c--simultaneous-void-and-replacement-of-one-supplier-payment) below. In each concurrency case, the original payment was 60,000 AMD against a 100,000 AMD purchase fully allocated to one standalone order, and the account opened at 100,000 AMD:

| Winner | Effective payment | Remaining payable | Cash balance |
| --- | ---: | ---: | ---: |
| Void | 0 AMD | 100,000 AMD | 100,000 AMD |
| Replacement | 40,000 AMD | 60,000 AMD | 60,000 AMD |

Both cases preserved the 100,000 AMD order actual cost, the original allocation and payment history, and exactly one successful correction. The competing request was rejected; retries did not duplicate financial effects. The concurrency run exercised only the normal HTTP transaction configuration: alternative isolation levels were not independently measured and general stress testing was not performed. Its documented temporary pending-migrations check was restored before committing.

This acceptance does not extend to supplier advances, supplier refunds, other money workflows or operational use. Option A remains work-tracking-only, Q-24 remains open and Z1's wider gates are unchanged. This record is documentation only; no new tests, database access or browser verification were performed. Next: review this branch.

## M5c — simultaneous void and replacement of one supplier payment

**Both winning orders passed** in `JobCostTests.ConcurrentSupplierPaymentCorrections_OnlyFirstCanCorrectOriginal` (A-FIN-30…35, Finance §20). Each theory case started fresh. Signed-in HTTP created the synthetic parties, standalone order, cash account (100,000 AMD opening), unpaid purchase and full order allocation, then recorded a separate M5a payment on 2026-11-18. Two distinct synthetic Directors in separate cookie sessions targeted that same current payment with different keys and reasons. A requested a void; B requested 40,000 AMD on the original account and date. Both used `POST /api/finance/supplier-payment-corrections` with the declaration confirmed.

| Observed state (AMD) | Effective payment | Whole purchase remaining | Cash balance | B2 order cost | Account history |
|---|---:|---:|---:|---:|---|
| Before either race | 60,000 | 40,000 | 40,000 | 100,000 | One outgoing 60,000 |
| A won (void) | 0 | 100,000 | 100,000 | 100,000 | Empty |
| B won (replace) | 40,000 | 60,000 | 60,000 | 100,000 | One outgoing 40,000 at the original economic sequence |

**Overlap evidence.** A test `ICommandRunner` transaction held the purchase's payable advisory lock. Before starting the rival, the test observed the first request waiting on that lock. Before releasing it, the test observed the rival waiting on the account lock held by the first request. `pg_locks` was filtered to this database and the exact two-part keys; `pg_blocking_pids` identified each blocker. Both HTTP requests were still outstanding. The 10 ms polling interval was not the overlap criterion. The observed PostgreSQL PID chains were:

- **B first:** A `25260` → B `26656` → test `17284`. Payment `01a26afc-f969-7917-83f1-2bf0d57a7205`, correction `01a26afc-fbe7-75c0-9a6e-64caa6de6410`, unchanged allocation `01a26afc-f90e-7a09-84ac-e393a3a2c38b`. A received HTTP 400, `targetPaymentId`: “Only the current record can be corrected, and only once.”
- **A first:** B `17284` → A `26656` → test `25260`. Payment `01a26afc-fefb-726b-91d3-201581089fa2`, correction `01a26afc-ffc0-70b1-beed-1bf4fee5103d`, unchanged allocation `01a26afc-fee3-793b-8be5-2bd888dc5509`. B received HTTP 400, `targetPaymentId`: “A voided record cannot be corrected.”

In each case only the winner returned HTTP 200. Its exact retry returned the same correction; the losing key again returned the same validation rejection. After the race and again after retries, purchase detail and B2 showed the same purchase, original payable, one allocation and 100,000 AMD each for supplier total, purchase cost, payable face and order cost. The original payment remained visible as voided or superseded. Read-only EF checks verified one original payment and application, its completed command, one winning correction and command, and the winning reason, declaration, Director ID, key and timestamp. The audit movements were exactly the original 60,000 debit and its 60,000 offset, plus one 40,000 debit only for replacement. Authorized history showed neither audit offsets nor a second effective debit.

**Commands and preparation** (Git Bash, isolated Beta worktree, SDK 10.0.401). Fetched `origin/main` equaled `4692acc16dd3c861ac00c8c15af0feb778485dd2`; ancestry check passed. Before the integration builds, temporarily replaced `await db.Database.MigrateAsync();` in `AccessDatabaseFixture.InitializeAsync` (`AccessAuthenticationTests.cs`) with `Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));`. This step is required to reproduce the no-migration run. P-18 was unchanged; explicit Testing, the separate test setting and exactly `lithograph_beta_test` were used. No pending or applied migrations in this run. All three database runs used the same prepared binary. Restored the initializer after reset; it is not part of the change.

```sh
git fetch origin main
git merge-base --is-ancestor 4692acc16dd3c861ac00c8c15af0feb778485dd2 origin/main && git rev-parse origin/main
git switch --no-track -c test/m5c-concurrent-payment-corrections origin/main
(cd backend && dotnet restore tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --locked-mode --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" -p:NuGetAudit=false)
# Temporary initializer substitution above; built twice, including after final test edits.
(cd backend && MSBUILDTERMINALLOGGER=off dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo)
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~JobCostTests.ConcurrentSupplierPaymentCorrections_OnlyFirstCanCorrectOriginal' --logger 'console;verbosity=detailed' --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~SupplierPaymentCorrectionTests.Correction_' --logger 'console;verbosity=normal' --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~AccessAuthenticationTests.FreshDatabase_ReportsSetupRequired_AndHasNoUsers' --logger 'console;verbosity=normal' --nologo
# Final database operation above. Restore original initializer before the final build.
git diff --exit-code -- backend/tests/Lithograph.IntegrationTests/AccessAuthenticationTests.cs
(cd backend && MSBUILDTERMINALLOGGER=off dotnet restore tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --locked-mode --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" -p:NuGetAudit=false)
(cd backend && MSBUILDTERMINALLOGGER=off dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj --no-restore --filter 'FullyQualifiedName~EffectiveHistoryTests.SupplierPaymentCorrection_' --logger 'console;verbosity=normal' --nologo)
(cd backend && MSBUILDTERMINALLOGGER=off dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo)
git diff --check
git add -- IMPLEMENTATION_STATUS.md backend/tests/Lithograph.IntegrationTests/JobCostTests.ConcurrentSupplierPaymentCorrections.cs backend/tests/Lithograph.IntegrationTests/SupplierPaymentCorrectionTests.cs
git diff --cached --check
```

**Results and limits:** locked local restores and builds passed, including a compile-only check with the original initializer. Focused **2/2**, existing M5c integration **4/4**, effective-history unit **1/1**, guarded final reset **1/1** (setup required, zero users and movements, baseline catalog and grants). Both diff checks passed. No failing or skipped checks. Only the normal HTTP command transaction configuration was exercised; no isolation level was forced or independently measured. No general stress, full-suite, browser, recovery rehearsal or operational verification. No product or schema changes. Next: review this test and evidence; no merge or acceptance implied.

## M5b Paid now — accepted for synthetic testing only

Aram approved a separate **synthetic-only acceptance checkpoint**: one AMD purchase and one immediate supplier payment against its payable, recorded by a single atomic purchase command with Paid now enabled. The applicable approved rules include [A-PUR-07, A-FIN-13, A-FIN-26 and A-FIN-29](docs/spec/03_DECISION_REGISTER.md).

**Previously demonstrated example:** supplier total and original payable **100,000 AMD**; immediate payment **60,000 AMD**; remaining payable **40,000 AMD**; purchase actual cost **100,000 AMD**, not 160,000 AMD. The funding account opened at **100,000 AMD** and closed at **40,000 AMD**; the payment produced exactly one outgoing supplier-payment movement.

**Prior evidence, not new verification:** The [signed-in M5b integration record](#previous-slice--paid-now-on-record-purchase) covers atomic rollback, permanent duplicate protection, recovery after a lost response, rejection of changed retry payloads and invalid payments, and permission enforcement. Its historical browser session separately observed the example above and **one purchase POST without a second public supplier-payment POST**; it recorded observations without screenshots. The [one-host synthetic walkthrough](docs/reviews/office-rehearsal.md#four-independent-users-on-one-host) is a different run, not part of that browser session. The dedicated [B1/B2 + M5a test](#b1b2--m5a--standalone-order-cost-after-a-later-supplier-payment) concerns a later supplier payment with Paid now off, not M5b. No dedicated M5b-to-B2 standalone-order cost verification beyond the existing evidence is claimed.

This acceptance does not extend to M5c corrections, supplier advances, supplier refunds, other money workflows or operational use. Option A remains work-tracking-only, Q-24 remains open and Z1's wider acceptance requirements are unchanged. This record is documentation only; no new tests, database access or browser verification were performed. Next: review this branch.

## B1/B2 + M5a — accepted for synthetic testing only

Aram approved a separate **synthetic-only acceptance checkpoint**: one AMD purchase fully allocated to one standalone order, followed by one separate M5a supplier payment against its existing payable. **Paid now was off.**

The [previously recorded signed-in integration evidence](#b1b2--m5a--standalone-order-cost-after-a-later-supplier-payment) shows a 100,000 AMD supplier total and original supplier payable. The effective allocation and B2 order actual cost were each 100,000 AMD both before and after a separate 60,000 AMD supplier payment. The payment left 40,000 AMD payable, created exactly one outgoing supplier-payment movement, and reduced the funding account balance from 100,000 to 40,000 AMD. Paying a supplier does **not** create additional job cost: purchase cost, money paid and remaining payable are distinct.

The linked record describes the prior P-18-guarded run and its validation limits: the focused test and selected regressions passed, but full suites, browser checks, correction-dependent and raw-SQL-fixture cases, including the mixed B2 correction test and M5a database backstop, were not run. No new tests, database access or browser verification were performed for this documentation record.

This checkpoint does not accept M5b Paid now, supplier advances, refunds, corrections, other money workflows or operational use. Option A remains work-tracking-only; Q-24 is open and Z1's wider acceptance requirements remain unchanged. Next: review this documentation branch.

## B1/B2 + M5a — standalone order cost after a later supplier payment

**Passed on synthetic PostgreSQL data.** `JobCostTests.StandaloneOrder_ActualCostStaysAllocatedOnce_AfterLaterSupplierPayment` used one signed-in Director session, two distinct synthetic companies, one standalone order and one AMD cash account. Earlier M5a checks used overhead or unallocated cost; the earlier standalone walkthrough used M5b. Here the purchase POST omitted payment fields (Paid now off), with unconfirmed recoverable tax and no deduction. After posting, only the order received an allocation. The test read B2 and account history **before** calling `POST /api/finance/supplier-payments` for money already paid, then reread the purchase including its payable, B2 and history (A-PUR-06, A-PUR-08, A-PUR-20…24, A-FIN-13, A-FIN-26…29).

| AMD unless noted | Before M5a | After M5a |
|---|---:|---:|
| Supplier total / purchase actual cost | 100,000 / 100,000 | 100,000 / 100,000 |
| Effective allocation to this order / B2 order actual cost | 100,000 / 100,000 | 100,000 / 100,000 |
| Original payable face amount | 100,000 | 100,000 |
| Applied / remaining on the whole purchase | 0 / 100,000 | 60,000 / 40,000 |
| Outgoing supplier-payment movements | 0 | 1 × 60,000 |
| Account balance | 100,000 | 40,000 |

The unpaid figures came from the posted purchase; the pre-payment B2 and history reads followed allocation. Order `01a26ae1-a3c6-7384-947c-ebf2661019ba` had exactly one B2 line both times: purchase `01a26ae1-a51f-7d10-b19c-7e8b65e663a3`, allocation `01a26ae1-a649-7283-86a1-db0f45c7f410`. The allocation sequence stayed unchanged, with zero unallocated and no project or overhead row. The total did not become 160,000. Payment `01a26ae1-a6ed-7a6c-8090-06fe63d3da91` applied once to payable `01a26ae1-a559-754a-a54d-794494d299b8`. All business writes and financial reads used authenticated HTTP. Supplementary read-only EF checks found exactly one purchase, allocation, payment, application and movement, and linked the history entry to that payment.

**Commands and isolation** (Git Bash, isolated Beta worktree, .NET SDK 10.0.401). Fetched `origin/main` was exactly `5c01362eb3b485b19c5792f120bbab1ec7a8445a`; the ancestry check passed. Restore used the existing locked local cache. For these runs only, before building, I temporarily replaced `await db.Database.MigrateAsync();` in `AccessDatabaseFixture.InitializeAsync` (`AccessAuthenticationTests.cs`) with `Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));`. This is a required preparation for reproducing the no-migration run: the normal initializer can migrate. All three invocations used that same build, the unchanged P-18 guard, explicit Testing and the separate test setting for exactly `lithograph_beta_test`. No migrations were pending or applied. I restored the initializer after the last reset; no fixture change is included.

```sh
git fetch origin main && git merge-base --is-ancestor 5c01362eb3b485b19c5792f120bbab1ec7a8445a origin/main && git rev-parse origin/main && git switch -c test/b1-b2-m5a-order-cost-after-payment origin/main
cd backend
dotnet restore tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --locked-mode --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" -p:NuGetAudit=false
# Apply the temporary pending-migrations check above before this build.
MSBUILDTERMINALLOGGER=off dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo
cd ..
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~JobCostTests.StandaloneOrder_ActualCostStaysAllocatedOnce_AfterLaterSupplierPayment' --logger 'console;verbosity=detailed' --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~PurchaseRecordingTests.Recording_RollsBack_Replays_AndRecoversTheSamePurchase|FullyQualifiedName~PurchaseAllocationTests.Allocation_|FullyQualifiedName~JobCostTests.AllocatedPurchaseCosts_ThreeIdsAcrossPagesMatchB2_IncludingFinishedAndCancelled|FullyQualifiedName~SupplierPaymentTests.PartialPayments_KeepTheCost_AndRejectAnUnfundedAccount|FullyQualifiedName~SupplierPaymentTests.TwoPurchases_CompeteForOneAccount|FullyQualifiedName~SupplierPaymentTests.BackdatedPayment_RejectsAHistoricalDeficit|FullyQualifiedName~SupplierPaymentTests.Payment_RollsBackRecoversAndRejectsAChangedOrUnauthorizedRetry' --logger 'console;verbosity=normal' --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter 'FullyQualifiedName~AccessAuthenticationTests.FreshDatabase_ReportsSetupRequired_AndHasNoUsers' --logger 'console;verbosity=normal' --nologo
# Restore the original initializer. No more database operations.
git diff --exit-code -- backend/tests/Lithograph.IntegrationTests/AccessAuthenticationTests.cs
(cd backend && MSBUILDTERMINALLOGGER=off dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo)
git diff --check
git add -- IMPLEMENTATION_STATUS.md backend/tests/Lithograph.IntegrationTests/JobCostTests.SupplierPayment.cs backend/tests/Lithograph.IntegrationTests/SupplierPaymentTests.cs
git diff --cached --check
```

**Results:** restore and both builds succeeded (0 warnings, 0 errors); the second build verified compilation with the original initializer and was not run against PostgreSQL. Focused **1/1**, selected regressions **9/9** (one B1 recording, three B1 allocation, one B2 comparison, four M5a), final guarded fresh-database reset **1/1**. Setup required, zero users and movements, baseline permission catalog and grants. Both diff checks passed. No failed or skipped tests or outstanding requested checks. Not run: the full suites, browser checks, or cases requiring corrections or raw SQL fixture writes, including the mixed B2 actual-cost/correction test and the M5a database backstop. No product changes or operational acceptance. Next: review the test and evidence; no merge authorized.

## M4a–M4c single receipt — accepted for synthetic testing only

Aram accepted **one AMD customer receipt and its allocation to one S1-priced standalone order** as a synthetic checkpoint. The agreed price is what the customer owes; the receipt records money received. The receipt's **unapplied** amount is the part not allocated, while the **allocated** amount is the part applied to the order; the order **balance due** is what remains owed after allocation. Recording one receipt creates one incoming account movement; allocating it creates no second movement. Settlement does not finish production.

**Previously recorded evidence, not new verification:**

- The separate signed-in, guarded API checks recorded under [M4b](#m4b--customer-receipt-allocations) and [M4c](#m4c--per-record-customer-settlement) cover receipt/allocation movement counts and settlement, including unfinished work. These are API checks, not the browser sessions below.
- In the [M4b browser session](#m4b--customer-receipt-allocations), a 250 AMD receipt with 40 AMD initially allocated showed 210 AMD unapplied; the account rose by 250 AMD and allocation added no further movement. That session used the Cash & Bank receipt draft, not the order panel.
- In a separate [one-host synthetic walkthrough](docs/reviews/office-rehearsal.md#four-independent-users-on-one-host), one 150,000 AMD receipt was allocated in full to one 150,000 AMD standalone order: unapplied and remaining were zero and the order showed Settled. The later production finish was a separate action. This is not the multi-receipt M4c browser session.

Option A remains work-tracking-only. This verdict grants no access and does not accept credit reuse, refunds, project settlement or operational use. Q-24 stays open and Z1's wider gates remain unchanged. This acceptance record is documentation only; no tests or database access were performed for it. Next: review this branch; further work requires separate authorization.

## S1 standalone AMD pricing — accepted for synthetic testing only

Aram accepted **S1 manual agreed pricing and its linked customer receivable for standalone AMD orders** as a separate synthetic checkpoint. [A-PRC-07–18](docs/spec/03_DECISION_REGISTER.md) govern the applicable rules. Approving an agreed price records what the customer owes; it does **not** record money received.

**Previously recorded evidence, not new runs:** The [S1 browser record](#s1-checks) covered Director approval and restricted price visibility; its screenshots include the [Director](frontend/evidence/s1/director-1920.png), [selling-price user](frontend/evidence/s1/seller-1920.png) and [user without price visibility](frontend/evidence/s1/hidden-1920.png). The same [S1 checks](#s1-checks) record guarded integration coverage of one receivable, later adjustments, rollback and duplicate protection. These are distinct forms of evidence. The separate Option A browser run below left its order unpriced; it did not demonstrate S1 pricing.

Option A remains work-tracking-only. This verdict grants no access and does not authorize M4 receipts, S2 project pricing, calculator-based approval or operational use. Q-24 remains open and Z1's wider gates unchanged. This acceptance record is documentation only: no tests or database access were performed for it. Next: review this branch; further work requires separate authorization.

## Option A work tracking — accepted for synthetic testing only

Aram accepted the demonstrated Option A work-tracking workflow at `d806439b0340cf5875f407e51ecc871ef25dce6c` for **synthetic testing only**. The verdict relies on two separate browser records, not one combined run:

- **W5:** On an existing order, two clipboard pastes and one file-picker addition survived one save. A fresh authorized session retrieved all three files in order with matching hashes. The [W5 record and evidence](#w5--two-clipboard-pastes-and-a-disk-image-survive-one-order-save) are below.
- **Option A:** Staff selected an existing customer, created a standalone order, attached one file, found the order, changed its status and finished work. A fresh authorized session searched with **In progress** turned off and reopened the same order with the expected customer, finished-work marker and matching artwork hash. The [Option A record and evidence](#option-a--synthetic-work-tracking-through-finished-order-search) are below. This run did not create a customer or record a price or receipt. **Awaiting payment** and **Price not set** neither negated the finished-work marker nor established payment.

This verdict is not office acceptance, a performance result, recovery evidence or completion of Z1. Q-24 remains open and Z1's wider requirements are unchanged. This acceptance record is documentation only; no tests or database access were performed for it. Next: review this documentation branch; further work requires separate authorization.

## Option A — synthetic work tracking through finished-order search

**Passed in headless Chrome against the real loopback Testing backend, not an office pilot.** Earlier evidence did not establish the requested sequence on one order: the [one-host rehearsal](docs/reviews/office-rehearsal.md) finished a paid synthetic order but did not record a fresh-session full-history search, while the [W5 check below](#w5--two-clipboard-pastes-and-a-disk-image-survive-one-order-save) started with an API-created order and did not finish it. W7, W2 and W4 screenshot evidence did not join those transitions on the same order.

Using the existing W5 opt-in guarded host and Chrome driver, an editor with synthetic partner/work/upload permissions selected **Synthetic Option A customer** in the UI and created standalone `ORD-2026-000001`. The editor attached one synthetic blue PNG via Add and saved, then searched for that number from the dashboard and reopened it: customer and image matched and work status was **Needs clarification**. The editor changed status to **In production**, saved, and chose **Finish work**. A fresh authorized Chrome profile turned off **In progress**, searched by the same number across the full history and reopened it. The order retained the customer and artwork; an authorized file download matched the submitted PNG SHA-256. Its `workFinishedAt` was set, underlying work state was `in_production`, and the displayed derived status was **Awaiting payment** with settlement **Price not set**. No price or receipt was recorded; finished work is not a claim of payment.

[Created order](frontend/evidence/w5/option-a-workflow/01-created.png), [active order found](frontend/evidence/w5/option-a-workflow/02-found-active.png), [finished order found](frontend/evidence/w5/option-a-workflow/03-found-finished.png), and [sanitized observations and hashes](frontend/evidence/w5/option-a-workflow/result.json). This is one synthetic order, not a performance or office-data check.

**Commands and results** (Git Bash; verified `origin/main` at `41cabb43ad5dccfa0126b850213f2974adc989fc`):

```sh
git switch --no-track -c test/option-a-workflow origin/main
node --check scripts/w5-order-images-browser.mjs
cd backend
dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo
cd ..
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest VITE_R2_SYNTHETIC_TESTING
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing OPTION_A_BROWSER_ACCEPTANCE=1 W5_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules' MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter FullyQualifiedName~W5OrderImagesBrowserTests.CreateFindFinishAndFindAgain --logger 'console;verbosity=normal' --nologo
git diff --check
git diff --cached --check
```

Build and syntax check passed. Initial driver attempts timed out selecting the customer because the harness searched for an `aria-label` where the selector used button text, and selecting the order type before its options loaded; the latter [failure screenshot](frontend/evidence/w5/option-a-workflow/failure.png) is retained. The harness was corrected without changing product code; the focused run then passed **1/1**, including a rerun after explicitly waiting for the order-type option. Each database-using run stopped Chrome, Vite and the Testing host before the existing P-18-guarded reset; the reset and setup-required/zero-users check were the final database operations. No migrations, new packages, office files, full test suite, performance measurement or recovery rehearsal. Q-24 remains open; Z1 is not declared ready.

## W5 — two clipboard pastes and a disk image survive one order save

**Passed on real headless Chrome against the loopback Testing API.** On synthetic standalone order `ORD-2026-000001`, the editor clicked Images once. Chrome delivered trusted Ctrl+V paste events for red A and green B; writing B to the clipboard did not move focus. No second click, intervening control selection or save was needed. [B showed 2 of 2](frontend/evidence/w5/three-images/01-second-paste.png); Previous displayed A again. Add opened the file picker, which supplied blue C from disk. There was exactly one order-save PUT (200).

A fresh Chrome profile signed in as the authorized editor, searched by order number and reopened the result. The order detail contained exactly three image references. Each carousel position matched the corresponding file endpoint. All three authorized, uncached downloads matched the submitted SHA-256 values in A–B–C order. For A/B the baseline was the PNG supplied by Chrome's trusted paste event (also checked against the expected pixel colour); for C it was the disk file. See the [focus, save count and hash pairs](frontend/evidence/w5/three-images/result.json) and [reopened third image](frontend/evidence/w5/three-images/02-reopened-third.png). The previews alone are not the persistence evidence.

**Isolation and cleanup.** The opt-in fixture checks both Testing environment variables and runs P-18 before starting a host. A no-database browser preflight checks that the frontend builds and Chrome can paste twice and select a disk file. The fixture requires the existing, current `lithograph_beta_test` schema, setup-required state and zero users. Setup uses ordinary synthetic HTTP fixtures and grants the editor only work view, work edit and file upload. No reports, report grants, migrations, raw SQL setup, product changes or new packages. After Chrome, Vite and Kestrel stopped, the fixture ran the existing guarded reset without the migration initializer and confirmed setup-required with zero users as the final database check.

**Commands and results** (Git Bash; base: fetched `origin/main` at `5175c488b5355650a6767018bfe26a1c47271bc9`):

```sh
git switch --no-track -c test/w5-browser-images origin/main
cd backend
dotnet restore tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --locked-mode --source "$(cygpath -w "$USERPROFILE/.nuget/packages")" -p:NuGetAudit=false
dotnet build tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-restore --nologo
cd ..
node --check scripts/w5-order-images-browser.mjs
W5_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules' node scripts/w5-order-images-browser.mjs --preflight
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest VITE_R2_SYNTHETIC_TESTING
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing W5_BROWSER_ACCEPTANCE=1 W5_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules' MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --no-build --no-restore --filter FullyQualifiedName~W5OrderImagesBrowserTests.PasteTwiceAddAndReopen --logger 'console;verbosity=normal' --nologo
git diff --check
git diff --cached --check
```

Locked NuGet restore used only the local cache; the baseline build and rebuild with the fixture succeeded. Driver syntax and standalone browser preflight passed. The first real run stopped before persistence verification: the driver opened `/orders` instead of the dashboard index `/` in the fresh profile. It recorded both pastes with focus retained, Previous showing A, and one save, but no verified downloads. After correcting the test driver only, the same focused command passed **1/1**, including final guarded cleanup. No full suite, office files, benchmark or recovery rehearsal. Option A is unchanged and Q-24 remains open.

## Z1 / Q-24 owner decision packet

[The Z1 / Q-24 packet](docs/reviews/z1-q24-owner-decision-packet.md) records Aram's selection of **Option A, work tracking only**, as the first Z1 planning scope: customer selection or creation, standalone order, artwork image, finding the order, status update and work finished. Work finished does not mean customer paid. Pricing, M4 receipts and allocations, project pricing, purchasing and reports are excluded from this exercise. This selection does not answer Q-24, waive the full A–J gate or authorize rehearsal, real users or operational use. The packet separates earlier one-host evidence from the remaining current-build, workstation, LAN and recovery gaps; its proposed synthetic AMD recovery check is outside this scope and has not been run. Z1 remains incomplete, broader Q-16 open and P-16 proposed.

Aram selected the [primary operator plus separate verifier model](docs/reviews/z1-q24-owner-decision-packet.md#2-deployment-and-recovery-ownership) for planning. No one has been identified for any role or absence cover; no access is granted. Q-24 remains open.

Aram approved a [rehearsal staffing prerequisite](docs/reviews/z1-q24-owner-decision-packet.md#2-deployment-and-recovery-ownership), **not yet met**: before an Option A recovery rehearsal may be proposed for execution, its plan must identify the operator, restore approver and independent verifier, and document absence cover. The verifier must differ from the restore operator. All four staffing entries remain not yet identified; no access is granted and meeting the prerequisite would not itself authorize a rehearsal. Recovery estimates are not targets, Q-24 remains open and Z1's wider requirements are unchanged.

Aram estimates staff could reasonably re-enter **10–30 minutes** of recent order and artwork changes after a busy-period failure. This [lost-work planning input](docs/reviews/z1-q24-owner-decision-packet.md#2-deployment-and-recovery-ownership) is not measured, an approved RPO, a backup interval, or an acceptable downtime or RTO. Option A is unchanged and Q-24 remains open.

Separately, Aram estimates that during a busy period, assuming no work is lost, the office could keep working for **about two days** without orders or artwork before jobs would have to wait. [This downtime estimate](docs/reviews/z1-q24-owner-decision-packet.md#2-deployment-and-recovery-ownership) is not specified as business or calendar days. Neither it nor the 10–30 minute re-entry estimate is measured restore performance, an approved recovery target or a backup schedule.

Aram identified a [disconnected external SSD as a candidate](docs/reviews/z1-q24-owner-decision-packet.md#2-deployment-and-recovery-ownership) for a paired order database and artwork backup if the ERP computer fails. Separate from that computer does not mean off-site; location, control, encryption, capacity, any existing backup and recovery verification are unknown. No backup schedule, retention policy or recovery target is implied. Option A is unchanged and Q-24 remains open.

Aram selected [ERP computer failure while the office remains accessible](docs/reviews/z1-q24-owner-decision-packet.md#2-deployment-and-recovery-ownership) as the recovery planning scenario. Office inaccessibility is outside this scope, not a tested or resolved risk. This choice neither establishes the candidate SSD's location nor approves or prohibits off-site storage, and does not establish a usable backup.

Aram reports that another office PC is available as a [candidate replacement host](docs/reviews/z1-q24-owner-decision-packet.md#2-deployment-and-recovery-ownership), distinct from the disconnected SSD candidate for paired database and artwork backup storage. It is not described as a dedicated standby; configuration, compatibility and recovery are unverified. This does not authorize inspecting the PC, installing software, connecting the SSD, copying data or restoring. Option A is unchanged and Q-24 remains open.

Aram selected the [minimum Option A business check](docs/reviews/z1-q24-owner-decision-packet.md#2-deployment-and-recovery-ownership) **for planning; not run**: after restore, a different person signs in freshly, finds a known standalone order by number and matches its customer and work status to the pre-backup record, then downloads artwork and matches its SHA-256 against the original recorded before backup. Both must match; a visible preview alone is insufficient. A future rehearsal requires separate authorization; the earlier one-host rehearsal did not execute this check on the candidate replacement PC. No one is assigned, no backup is declared usable, Z1's wider gates remain, and Q-24 is open.

For Option A, the [browser planning choice](docs/reviews/z1-q24-owner-decision-packet.md#3-supported-office-browsers-and-windows) expects Chrome as primary: maximize on 16:9 monitors, or keep a 16:9 outer window on ultrawide monitors. Plan one normal working-window condition, using 1920×1080 as a usual reference, not a guaranteed CSS viewport or minimum. This is owner-described, not tested, and does not imply Chrome-only support. Actual viewport, zoom, scaling and browser version require a separately authorized check; P-17's sizes remain proposed and Q-24 open.

Aram describes a [busy-period workload](docs/reviews/z1-q24-owner-decision-packet.md#4-measurable-performance-targets) of 4–5 concurrent staff, superseding the earlier 3–4 estimate. They usually work on different orders; rare same-order collaboration involves at most two. An example mixes order entry, artwork and a different order's status update, with a fourth person possibly running reports and a fifth using a price calculator. Those last two are office context outside Option A, not fixed staffing or a choice of application or implementation. The estimate is not measured capacity, a load-test requirement or a response-time target; it does not expand the pilot or answer Q-24.

Aram clarified the [Option A order-search expectation](docs/reviews/z1-q24-owner-decision-packet.md#1-scope-disposition--option-a-work-tracking-only): search covers the full authorized order history, active and finished, not only the current page or recent orders. The expected order count is **not yet known**. This is a planning expectation, not a test against office data, a retention policy, broader access, global ERP search or a benchmark. Option A is unchanged and Q-24 remains open.

Aram prioritizes [artwork attachment for future measurement](docs/reviews/z1-q24-owner-decision-packet.md#4-measurable-performance-targets), considering that wait the most disruptive of the Option A delays discussed during a busy period. Staff either paste a cropped screenshot into the order's artwork preview box or save the crop to a drive and select it for upload into that box. Aram estimates images are typically well under 2 MB; this is not a measured size, upload limit, file-format requirement or benchmark. Proposed timing starts at paste or confirmed file selection respectively and ends when the order shows artwork successfully attached, not merely locally previewed; cropping and saving time are excluded. Neither boundary nor a response-time target is approved or measured. This is not observed slowness or authorization to benchmark; network conditions are not assumed. Option A remains unchanged and Q-24 open.

The acceptable wait for a typical artwork attachment is **not yet known** for either clipboard paste or saved-file upload. Attachment remains the measurement priority, not a claim of an observed delay; the timing boundaries above remain proposals and no threshold is set.

## R2 fixed pilot — accepted for synthetic testing only

Aram accepted the fixed **“Allocated purchase costs by order/project”** R2 pilot at `b6665844075d2c802b6db9d9479415d063c13d1b` for **synthetic testing only**. This verdict does not authorize operational use, new grants, further implementation, R3 or a merge of this documentation branch. [A-RPT-06–13](docs/spec/03_DECISION_REGISTER.md) remain the governing rules; broader Q-16 remains open and P-16 remains proposed.

**Evidence and its limits.** The detailed runs and commands remain in the entries below:

- P-18-guarded Testing-browser checks exercised [creation and reopening](frontend/evidence/r2/create-draft/02-reopened.png), [draft publication and version pinning](frontend/evidence/r2/designer/06-original-v1-after-publish.png), and [sharing and revocation](frontend/evidence/r2/sharing/04-revoked-cleared.png). They used synthetic fixtures against `lithograph_beta_test`, not operational data. The sharing check confirmed the original recipient retained access and a shared user missing a required view could not discover the template.
- Earlier signed-in backend tests covered the pilot's authorization, filter and version behavior, including competing writes, as recorded in the R2 API entry below. The latest focused frontend correction passed **12/12** tests and lint. The pending-recipient isolation regression was mocked HTTP, not a new real-browser or database check; the guarded browser evidence predates that correction.
- The designer and recipient interfaces remain build-time opt-in for the fixed pilot. The default build retains the Reports placeholder; pilot backend routes exist only in exact Testing. Synthetic fixture authority is not an operational grant.

**Not the broader R2 designer.** This acceptance does not approve a general report designer, arbitrary sources or relationships, field selection, grouping, sorting, formulas, mixed-permission templates, designer inventory, user search or recipient directory. It does not approve exports or R3. Broader requirements and unresolved decisions are not completed by this fixed-pilot verdict.

Documentation-only acceptance record: no tests or database operations were run for this record. Next: review this documentation branch; any further slice requires separate authorization.

## R2 sharing review correction — pending recipient isolation

The designer clears an unsubmitted recipient ID when a different template is loaded or created, and when the loaded design is discarded. Server-confirmed recipient sets are unchanged. A focused mocked-HTTP regression opens published A, types an unsubmitted ID, opens published B, verifies B's confirmed recipients and an empty disabled add field with no recipients PUT, then explicitly adds a B recipient using B's revision and preserving its existing recipient. A second test covers discarding and creating a new template.

Checks on `feat/r2-pilot-template-sharing-ui` (Git Bash, existing dependencies):

```sh
cd frontend
npm test -- src/app/reports/PilotDesignerPage.test.tsx src/app/reports/PilotReportsPage.test.tsx
npm run lint
cd ..
git diff --check
```

Frontend tests **12/12**, lint and diff check passed. No database or browser check was run for this correction; the guarded browser evidence in the preceding sharing slice below predates it and does not demonstrate this regression. Builds, full suites and CI were not rerun. No backend, schema, grant or package changes. Next: review the branch; merge is not authorized.

## R2 pilot template sharing — synthetic Testing only

The opt-in designer shows server-confirmed recipient IDs for a loaded published pilot template and allows an explicit single-ID add or removal. Each recipients PUT derives the entire set from the latest confirmed state and uses its revision; a successful response becomes the new state. Sharing is blocked for unsaved draft edits, a mismatched lookup, an outstanding write or a conflict. A 409 requires reopening; denial clears the loaded state. An uncertain failure also requires reopening rather than retrying an obsolete set. Sharing does not change the draft, publish, run or grant data views. A-RPT-10–13 govern the pilot. No user directory or search, product backend, schema, new permission codes or grants, package, R3 or operational use. Default build remains unchanged.

**P-18 browser evidence.** With a published project template containing **20,000 + 100,000 + 140,000 = 260,000 AMD**, the guarded Testing fixture started with an existing shared recipient. In a separate designer session the UI [added a second recipient and a recipient missing the cost view](frontend/evidence/r2/sharing/01-recipients-added.png). The second recipient [opened version 1 and ran 260,000 AMD](frontend/evidence/r2/sharing/02-second-recipient-run.png). The designer [removed only that recipient](frontend/evidence/r2/sharing/03-recipient-removed.png); their next run received 404 and [cleared the open report without zero or reopening](frontend/evidence/r2/sharing/04-revoked-cleared.png). The separately shared user missing the cost view saw [an empty list](frontend/evidence/r2/sharing/05-restricted-list.png); the driver verified `200` with `[]`. The original recipient [still opened version 1 and ran 260,000 AMD](frontend/evidence/r2/sharing/06-original-recipient-run.png). The fixture verified final recipients were the original and the restricted user, the project constraint remained, and published version stayed 1. Screenshots contain only synthetic data and identifiers, not credentials or receipts.

**Commands and results** (Git Bash; existing dependencies):

```sh
git --no-optional-locks status -sb
git fetch origin main
git merge-base --is-ancestor 493dca9f4ebe872747e349e08ccb1e40f40fb371 origin/main
git switch --no-track -c feat/r2-pilot-template-sharing-ui origin/main
git rev-parse HEAD
cd frontend
npm test -- src/app/reports/PilotDesignerPage.test.tsx src/app/reports/PilotReportsPage.test.tsx
npm run lint
npm run build
VITE_R2_SYNTHETIC_TESTING=true npm run build
cd ..
node --check scripts/r2-recipient-browser.mjs
git diff --check
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest R2_CREATE_ACCEPTANCE R2_DESIGNER_ACCEPTANCE
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
export R2_BROWSER_ACCEPTANCE=1 R2_SHARE_ACCEPTANCE=1 R2_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter 'FullyQualifiedName~R2RecipientBrowserTests.RealRecipientBrowser' --nologo
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest R2_BROWSER_ACCEPTANCE R2_CREATE_ACCEPTANCE R2_DESIGNER_ACCEPTANCE R2_SHARE_ACCEPTANCE
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

The checkout was clean, fetched `origin/main` contained `493dca9f4ebe872747e349e08ccb1e40f40fb371`, and that was the branch base. Focused frontend tests **10/10**, lint, default and opt-in builds, script syntax and diff checks passed. Both builds reported a large-chunk warning. The guarded browser check **1/1 passed**. Hosts stopped before the guarded fresh-database reset, the final database operation, which passed **1/1**. No requested check failed. Full suites, CI and a live browser conflict race were not run. Next: review the branch; merge is not authorized.

## R2 create project-scoped draft — synthetic Testing only

The opt-in designer now creates a fixed-pilot draft from a nonblank title and project ID using the existing design POST, with only the project constraint and empty runtime inputs/defaults. A pending creation cannot be resubmitted. A successful response replaces the lookup and loaded editor with the returned ID and revision; a failed request does not claim success. Known-ID editing, explicit publication, conflict and denial behavior remain in place. A-RPT-06–13 govern the pilot. The default build retains the Reports placeholder and omits the designer route. No product backend, schema, grant, package, recipient-management or R3 changes.

**Guarded real-browser evidence.** The existing P-18 fixture approved `lithograph_beta_test` before starting its Testing host. Using separate designer and unshared recipient browser sessions, the designer [created](frontend/evidence/r2/create-draft/01-created.png) and [reopened](frontend/evidence/r2/create-draft/02-reopened.png) a draft at revision 1 with no published version. The fixture read the returned ID through the unchanged design API and verified exactly the project constraint, empty enabled inputs, empty defaults and no recipients. A fresh recipient list was empty [before publication](frontend/evidence/r2/create-draft/03-recipient-before-publish.png) and [after explicit publication](frontend/evidence/r2/create-draft/05-recipient-after-publish.png); [the designer published version 1](frontend/evidence/r2/create-draft/04-published.png), with no share added. The driver verified both list responses were `200` and `[]`. Screenshots contain synthetic identifiers, not credentials, cookies or receipts.

**Commands and results** (Git Bash; existing dependencies):

```sh
git --no-optional-locks status -sb
git fetch origin main
git merge-base --is-ancestor 884e234512f407e11d37d32064af3dab7b40856e origin/main
git switch --no-track -c feat/r2-create-project-draft-ui origin/main
git rev-parse HEAD
cd frontend
npm test -- src/app/reports/PilotDesignerPage.test.tsx src/app/reports/PilotReportsPage.test.tsx
npm run lint
npm run build
VITE_R2_SYNTHETIC_TESTING=true npm run build
cd ..
node --check scripts/r2-recipient-browser.mjs
git diff --check
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest R2_DESIGNER_ACCEPTANCE
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
export R2_BROWSER_ACCEPTANCE=1 R2_CREATE_ACCEPTANCE=1 R2_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter 'FullyQualifiedName~R2RecipientBrowserTests.RealRecipientBrowser' --nologo
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest R2_BROWSER_ACCEPTANCE R2_DESIGNER_ACCEPTANCE R2_CREATE_ACCEPTANCE
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

The checkout was clean; fetched `origin/main` contained `884e234512f407e11d37d32064af3dab7b40856e`, and that was the new branch base. Focused frontend tests **8/8**, lint, both builds, script syntax and diff checks passed. Both builds reported a large-chunk warning. The guarded browser check **1/1 passed**. The hosts stopped, and the guarded fresh-database reset **1/1 passed** as the final database operation. No requested check failed. Full suites and CI were not run. Next: review this branch; merge and operational use are not authorized.

## R2 designer review corrections — synthetic Testing only

On `feat/r2-pilot-designer-ui`, the editor identifies the loaded template ID and blocks both write actions whenever the lookup differs from that ID. A focused regression opens A, changes the lookup to B without opening it, verifies that neither write can be sent, then opens B and verifies its own revision and ID are used for save and publish. The stale-revision and access-denial checks still pass.

The P-18-guarded browser fixture now creates one project with **20,000 AMD** direct and actual child orders A and B with **100,000** and **140,000 AMD** allocations. Separate Chrome profiles keep designer and recipient sessions independent. The recipient was [denied a writable designer draft](frontend/evidence/r2/designer/01-recipient-design-denied.png), then [opened and ran version 1 at 260,000 AMD](frontend/evidence/r2/designer/02-recipient-v1.png). The designer [saved the title and child A constraint](frontend/evidence/r2/designer/03-draft-saved.png); the fixture checked the unchanged project constraint, runtime inputs, defaults and recipient. A [fresh recipient browser tab before publication](frontend/evidence/r2/designer/04-fresh-before-publish.png) still opened and ran version 1 at 260,000 AMD. The designer [explicitly published](frontend/evidence/r2/designer/05-published.png). The [original, still-open interaction reran version 1 at 260,000 AMD without reopening](frontend/evidence/r2/designer/06-original-v1-after-publish.png); a [fresh open ran version 2 at 100,000 AMD](frontend/evidence/r2/designer/07-fresh-v2.png). The driver checked the response version, totals, row amounts and rendered amounts; fixture costs were unchanged. Screenshots contain synthetic report data, not credentials or receipts.

**Checks** (Git Bash, existing dependencies):

```sh
cd frontend
npm test -- src/app/reports/PilotDesignerPage.test.tsx src/app/reports/PilotReportsPage.test.tsx
npm run lint
VITE_R2_SYNTHETIC_TESTING=true npm run build
npm run build
cd ..
node --check scripts/r2-recipient-browser.mjs
git diff --check
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
export R2_BROWSER_ACCEPTANCE=1 R2_DESIGNER_ACCEPTANCE=1 R2_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter 'FullyQualifiedName~R2RecipientBrowserTests.RealRecipientBrowser' --nologo
unset R2_BROWSER_ACCEPTANCE R2_DESIGNER_ACCEPTANCE
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

Focused frontend tests **6/6**, lint, both builds, script syntax and diff checks passed; both builds warned about a large chunk. The real-browser check **1/1 passed** on `lithograph_beta_test`; the guarded fresh-database reset was the final database operation and **1/1 passed**. Full suites and CI were not run; a live browser stale-revision race was not part of this check. No product backend or schema change, grant, package, R3 or operational use. Next: review the branch; merge is not authorized.

## R2 fixed-pilot designer UI — synthetic Testing only

The opt-in build (`VITE_R2_SYNTHETIC_TESTING=true`) exposes `/reports/pilot-designer` for an existing known template ID. It displays the draft revision and latest published version number; the design API does not expose a published definition to the designer. It edits only title and optional order constraint, preserving the remaining settings and recipients, saves a draft separately from explicit publication, and disables writes after a stale-revision conflict until reopened. Design authority remains entirely backend-enforced under A-RPT-10–13; no grant is added. The default build keeps the Reports placeholder and does not register this route. No creation, inventory, recipient management, backend behavior, schema, packages, R3 or operational use is included.

**Real browser evidence.** With the P-18 guard, loopback Testing host, existing synthetic fixture grant and `lithograph_beta_test`, Chrome opened a known shared template as designer, [saved the edited draft](frontend/evidence/r2/designer/01-draft-saved.png), then [explicitly published version 2](frontend/evidence/r2/designer/02-published.png). Before publication, the fixture verified the saved title and order constraint, unchanged project constraint, inputs, defaults and recipient, and confirmed the recipient still opened the original version 1. After publication the recipient signed in and [opened version 2 and ran its empty constrained result](frontend/evidence/r2/designer/03-recipient-version-two.png). The order ID is synthetic and nonmatching. This does not test a live stale-revision race in the browser; the focused frontend test simulates a 409.

**Checks** (Git Bash; existing dependencies; no package installation):

```sh
cd frontend
npm test -- src/app/reports/PilotDesignerPage.test.tsx src/app/reports/PilotReportsPage.test.tsx
npm run lint
VITE_R2_SYNTHETIC_TESTING=true npm run build
npm run build
cd ..
node --check scripts/r2-recipient-browser.mjs
git diff --check
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
export R2_BROWSER_ACCEPTANCE=1 R2_DESIGNER_ACCEPTANCE=1 R2_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter 'FullyQualifiedName~R2RecipientBrowserTests.RealRecipientBrowser' --nologo
unset R2_BROWSER_ACCEPTANCE R2_DESIGNER_ACCEPTANCE
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

Frontend tests **5/5**, lint, both builds, script syntax and diff checks passed; both builds warned about a large chunk. The first browser attempt saved and published successfully but failed while switching to the recipient because navigation raced login; after waiting for sign-in, the guarded browser test **1/1 passed**. A guarded reset preceded the retry and the final database operation was the guarded fresh-database test **1/1 passed**. Initial local dependency-junction creation and a PowerShell npm attempt failed; a corrected junction and Git Bash used the existing dependency tree. Full suites and CI were not run. Next: review this feature branch; no further slice or merge is authorized.

## R2 recipient UI acceptance — real Testing backend

**Passed on `test/r2-recipient-browser-evidence`.** Aram authorized test tooling and browser evidence only. The branch starts at UI commit `eec8d3b4367e9bea29bdf978aa7b115424d751c1`; its backend is identical to `origin/main` at `85e6881b4bbc1ea72c7444d0f904a06f06f444a1`. This check used the unchanged opt-in UI, a signed-in recipient in headless Chrome, real loopback Kestrel and PostgreSQL. The three earlier 123 AMD screenshots below are **mock-only**; none is evidence for this run.

| Browser check | Real response and visible result |
|---|---|
| [Page one](frontend/evidence/r2/real-backend/01-page-one.png) | 50 DOM rows, all ten cells of each row matched the expected allocation/purchase IDs and facts from fixture writes. First: 2026-10-15, Synthetic paper mill, direct project `PRJ-2026-000001`, **1,001 AMD**. Server and UI: **51 allocations, 52,326 AMD**. |
| [Page two](frontend/evidence/r2/real-backend/02-page-two.png) | Exactly the one remaining allocation, **1,051 AMD**, with its expected IDs. Server and UI still reported **51 allocations, 52,326 AMD**; Next disabled. |
| [Authorized empty](frontend/evidence/r2/real-backend/03-authorized-empty.png) | A valid nonmatching supplier UUID returned `200`, zero rows, **0 allocations, 0 AMD**. The opened title, version and enabled supplier input remained visible. |
| [Share removed](frontend/evidence/r2/real-backend/04-share-removed.png) | Clearing the supplier input and running again restored 50 populated rows. With that report open, the designer removed the recipient via the existing recipients `PUT`. The next run returned `404`. Title, version, input, table, paging and total disappeared; the UI showed the unavailable message, **not zero**. Across the interaction: one open, five runs (`200`, `200`, `200`, `200`, `404`); no automatic reopen. |

**Fixture and repeat command** (Git Bash, repo root). Start with the already-migrated, setup-required test database and run the filtered check on its own. `R2RecipientBrowserTests` requires both environments to be `Testing`, then calls `TestDatabaseGuard.Approve` with `TestSettings`' separate test and application settings **before starting the host**. It refuses pending migrations and does not migrate, reset or provision users at startup. The fixture reuses the integration tests' synthetic designer grant, signs users in with per-run passwords and creates 51 purchases and direct project allocations through the supported write APIs (whole AMD amounts 1,001 through 1,051). The designer publishes and shares version 1 via HTTP. No raw SQL fixture writes or product changes.

The browser driver builds with `VITE_R2_SYNTHETIC_TESTING=true` in a temporary directory using existing dependencies and proxies `/api` to that test's actual Kestrel address. There is no request interception. It compares rendered rows with independent write responses, checks the server count and total on each page, and saves only report screenshots. Credentials travel to the browser driver via a private pipe, not arguments or evidence. The opt-in test is skipped by default. `R2_NODE_MODULES` can point to an existing matching dependency tree; `R2_CHROME` can point to a local Chrome binary.

```sh
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
export R2_BROWSER_ACCEPTANCE=1 R2_NODE_MODULES='D:/Lithograph ERP Beta/frontend/node_modules'
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter 'FullyQualifiedName~R2RecipientBrowserTests.RealRecipientBrowser' --nologo
node --check scripts/r2-recipient-browser.mjs
git diff --check
unset R2_BROWSER_ACCEPTANCE
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

Browser acceptance **1/1 passed**, none skipped (Node 24.21.0, Chrome executable 158.0.8127.107, viewport 2200×1000). The script syntax and diff checks passed. Chrome, Vite preview and Kestrel stopped before the final guard-protected reset. That reset **1/1 passed** and was the last database operation: `lithograph_beta_test` required setup, with zero users, templates, versions and shares, and only baseline permissions/grants. No failed acceptance checks. Full suites and CI were not rerun for this evidence-only slice. No package installation, Development/Rehearsal database work, operational use or merge.

## R2 recipient UI — synthetic Testing only

The user authorized merging `c657126` into `main` and a synthetic Testing-only recipient UI, not a designer, grants, exports, operational use, or additional backend/schema work. The backend merge `85e6881` was pushed to GitHub `main`; the recipient UI is on a separate review branch. The recipient page is opt-in at frontend build time with `VITE_R2_SYNTHETIC_TESTING=true`; the default build retains the Reports placeholder. The backend itself maps the pilot routes only in exact Testing. A-RPT-06…13 govern the pilot.

The page opens the latest shared definition, keeps its version and opaque receipt in memory for all runs and pages, exposes only enabled inputs, displays the returned totals, and clears the definition and report on access denial. It does not reopen automatically. Database-backed validation was not performed in this UI work. No further reporting slice is authorized.

Checks in this worktree: `cd frontend && npm test -- src/app/reports/PilotReportsPage.test.tsx` passed 2 tests using mocked HTTP; `VITE_R2_SYNTHETIC_TESTING=true npm run build` and `npm run lint` passed. The initial build failed on two MUI Stack props and passed after correction. The build reported a large-chunk warning. Existing dependencies were used without package installation.

Headless Chrome browser evidence uses a local **mock HTTP server**, not a database or the merged backend. It returned a synthetic 51-row set with a server total of 123 AMD, then an authorized empty set, then a 404 on the next run. The mock verified the receipt header on each of the four runs. Screenshots: [page 2](frontend/evidence/r2/paging.png), [authorized empty](frontend/evidence/r2/authorized-empty.png), and [access loss](frontend/evidence/r2/access-loss.png). The browser showed the same 123 AMD total on page 2, displayed the returned zero for the authorized empty result, and cleared the definition and total after the 404. Browser-to-real-backend integration and live permission revocation have not been checked in this UI slice; the backend's earlier guarded HTTP evidence is recorded below.

## R2 — shared allocated purchase cost definitions (synthetic Testing API only)

Aram separately authorized the backend/API, its schema changes, and P-18-guarded PostgreSQL tests on `lithograph_beta_test` only. Branch `feat/r2-allocated-cost-templates` starts at fetched `origin/main`, `e4c4767aea3cfe88d546f4b471cced4461884047`. [A-RPT-06…13](docs/spec/03_DECISION_REGISTER.md) govern this fixed report. No UI, packages, other sources, exports, operational use or Development/Rehearsal migrations. P-16 is still proposed; this does not decide broader Q-16. `D:\Lithograph ERP` was not used.

**Authority and storage.** Routes exist only in exact `Testing`. All design operations require a signed-in caller with the explicit `reporting.design_allocated_cost_pilot` capability and **both** `work.view_work` and `costs.view_actual`; the handler checks these before binding a design body, and the service rechecks against current grants. No Director shortcut. The capability is absent from `PermissionCatalog`, migrations and startup data. Only the guarded integration fixture creates it and assigns it to a synthetic designer role. Recipient routes always require a current share, including when used by a designer.

Migration `20261204195452_AddAllocatedCostTemplates` adds three tables to `reporting`: `allocated_cost_templates` (mutable draft, edit revision, latest published number), `allocated_cost_versions` (keyed by template and version), and `allocated_cost_shares` (keyed by template and `access.users` ID). Definition JSON stores the server-owned R1 layout plus the designer settings, **never result rows**. PostgreSQL rejects updates and deletes of version rows. Edits, publications and recipient replacement take the same per-template advisory lock through the command runner, check the expected revision and flush only Reporting rows. No previously applied migration changed.

**API.** Base: `/api/reports/allocated-cost-templates`. Unsafe methods use the normal signed-in CSRF protocol. The design state returned by each design route is `{id, revision, publishedVersion, draft, recipients}`. `publishedVersion: 0` means not yet published.

| Method and relative path | Request → result |
|---|---|
| `POST /design` | Settings → new private draft, revision 1 |
| `GET /design/{id}` | Current design state, including the draft |
| `PUT /design/{id}` | `{expectedRevision, settings}` → replace draft only |
| `POST /design/{id}/publish` | `{expectedRevision}` → append an immutable copy, advance latest version |
| `PUT /design/{id}/recipients` | `{expectedRevision, recipients: [userId, …]}` → replace current shares immediately; `[]` removes all. No data grants. |
| `GET /` | Array of eligible published `{id, version, title}` entries; neither drafts nor a count of inaccessible definitions |
| `GET /{id}` | Open latest published → `{id, version, definition, openReceipt}`. `definition` contains `layout` and `settings`; the receipt is opaque. Successful reads use `Cache-Control: no-store`. Listing does not issue a receipt. |
| `GET /{id}/versions/{version}/run` | Send `X-Report-Open-Receipt: <openReceipt>` on **every** run, including each page. The authenticated actor, route template ID and route version must match that open. Returns `{id, version, report}` using the R1 reader. A version number alone is insufficient; there is no fallback or open-by-version endpoint. |

Settings require `title` (1–200 characters, not blank), `constraints` (object), `enabledInputs` (array), and `replaceableDefaults` (object); use empty collections when not needed. Example shape: `{"title":"Project costs","constraints":{"projectId":"<project UUID>"},"enabledInputs":["orderId"],"replaceableDefaults":{}}`. The server supplies the source, columns, ordering and total. The five filter keys are `projectId`, `orderId`, `supplierId`, `purchasedFrom`, `purchasedTo`; values are UUID or `YYYY-MM-DD` strings. Run query keys are case-sensitive and may occur once. An omitted enabled key uses its default; an empty value clears **only** that default. Nonempty overrides replace defaults and intersect constraints. Invalid inputs, conflicting IDs, disabled inputs and inverted intersections are `400`; valid nonmatches are R1 zero results. `page` and `pageSize` are navigation only, with R1 defaults and limits. A stale design revision returns `409 CONCURRENCY_CONFLICT`.

One eligibility query restricts list, open and run to shared, published definitions and active users with both views. An ineligible direct probe and a missing template/version receive the same generic `404 NOT_FOUND`, even with invalid run parameters; not a partial report or a zero total. Design policy denial is generic `403`; signed-out access requires authentication. Run resolves eligibility and the pinned version **before** input validation, in the same runner repeatable-read transaction as the existing Purchasing reader's permission recheck, AMD check, full filtered count and total, and ordered page. Direct R1 HTTP is unchanged; each new request, even on the same version, uses current facts.

**Open-receipt review fix (base `f1e15d6`).** Previously any currently eligible recipient could supply a historical version number without having opened it. Open-latest now protects the actor ID, template ID and actual published version using the existing ASP.NET Core Data Protection key ring and a dedicated R2 purpose. There is no receipt table, package, migration or change to R1. Receipt verification precedes historical lookup and filter validation. Missing, unreadable, modified or mismatched receipts return the same `404 NOT_FOUND` as an unavailable template. A receipt can be reused for a matching interaction while the key remains usable and the actor has current access. It stores neither permissions nor results.

**Signed-in HTTP evidence** (`JobCostTests.AllocatedCostTemplates.cs`, alongside the direct R1 tests):

| Check | Observed result |
|---|---|
| Pinning and draft isolation | P had 20,000 direct + 100,000 child A + 140,000 child B; a fourth 10,000 allocation was outside P. Recipient v1 matched direct R1, including ordered allocation rows and **260,000 AMD**. The unpublished edit left v1 visible. After publication the old pin still returned 260,000; a new open selected v2, child A only, **100,000 AMD**. |
| Two recipients | The second recipient was first shared in **after** v2 publication. The first recipient's genuine v1 receipt still paged the original three-row definition, total **260,000 AMD**. The second opened and ran v2 at **100,000 AMD**. Neither the v2 receipt with a v1 URL nor the first actor's v1 receipt allowed the second actor to run v1. Existing and absent historical probes returned identical raw `404` bodies. A receipt for a different currently shared template was also rejected. |
| Current facts | Revising A from 100,000 to 90,000 without publishing again changed v1 to **250,000** with the same allocation IDs, and v2 to **90,000**. |
| Filter enforcement | Clearing the project default with a one-row page still counted 3 rows / 260,000, excluding the outside 10,000. An outside order returned an authorized empty result. Conflicting project/order IDs, inverted date intersections, disabled or duplicate inputs and oversize pages were rejected. Replacing the supplier default with a nonmatching supplier yielded zero; clearing it retained the saved constraints. |
| Revocation | Removed the share after open, then independently removed each view after open using the same signed-in session. List returned `[]`; detail and pinned, missing, malformed-version and invalid-input probes returned identical raw `404` bodies to nonexistent templates. A non-granted Director and a data-authorized recipient could not design, edit, publish or reshare. |
| Competing writes | Two same-revision publishes, then two same-revision edits, each yielded one success and one `409`; no extra version or lost edit. |

**Receipt-fix validation.** The focused `JobCostTests` command below passed **12/12** after extending the existing signed-in cases, including denial before open and denial of a modified receipt. The full `dotnet test backend/Lithograph.slnx --nologo` run passed **356 unit + 375 integration**, zero failed or skipped. EF reported no pending model changes; both diff checks passed. The P-18 `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` command below was the final database operation: **1/1 passed** on `lithograph_beta_test`, with no users, templates, versions or shares and only baseline grants. No migrations were generated or applied for the fix. No requested checks failed or remain unrun.

**Original slice validation commands** (Git Bash in the isolated Beta worktree; the ignored Beta frontend bundle is input only to the pre-existing startup test):

```sh
git fetch origin main
git merge-base --is-ancestor e4c4767aea3cfe88d546f4b471cced4461884047 origin/main
git switch --no-track -c feat/r2-allocated-cost-templates origin/main
git rev-parse HEAD
MSBUILDTERMINALLOGGER=off dotnet restore backend/Lithograph.slnx --locked-mode --nologo
test -s '/d/Lithograph ERP Beta/frontend/dist/index.html' && git check-ignore frontend/dist/index.html && cp -R '/d/Lithograph ERP Beta/frontend/dist' frontend/dist
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing LITHOGRAPH_MIGRATION_TARGET=Testing MSBUILDTERMINALLOGGER=off
ef="$HOME/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll"
(cd backend && dotnet build src/Lithograph.Infrastructure --no-restore --nologo && dotnet exec "$ef" migrations add AddAllocatedCostTemplates --project src/Lithograph.Infrastructure --output-dir Persistence/Migrations --no-build)
dotnet format whitespace backend/src/Lithograph.Infrastructure/Lithograph.Infrastructure.csproj --no-restore --include backend/src/Lithograph.Infrastructure/Modules/Purchasing/AllocatedPurchaseCosts.cs
dotnet build backend/Lithograph.slnx --no-restore --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter 'FullyQualifiedName~JobCostTests' --nologo
dotnet test backend/Lithograph.slnx --nologo
(cd backend && dotnet exec "$ef" migrations has-pending-model-changes --project src/Lithograph.Infrastructure --no-build)
git diff --check
git diff --cached --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

**Results.** Locked restore, migration scaffolding and solution build succeeded (0 warnings/errors). The focused B2/R1/R2 run passed 11/11 initially and **12/12** after adding unsupported-design coverage and a PostgreSQL delete probe; PostgreSQL rejected both update and delete of the published row. The first full run passed 375/375 integration and 355/356 unit: `CrossModuleForeignKeys_StayRestrictAndHaveNoNavigations` detected the new share-to-user FK missing from its expected inventory. After recording that FK and asserting no user navigation, the exact full suite passed **356 unit + 375 integration**, none skipped. EF reported no pending model changes. Both diff checks passed. Environment discovery found neither `rg` nor a global `dotnet ef` shim; Git/grep and the already cached pinned EF CLI were used instead. No tool or package was installed.

The final database operation was the guarded fresh-database reset (**1/1 passed**): `lithograph_beta_test` required setup, with zero users, drafts, versions and shares, and only the baseline permission catalog and grants. No requested check remains unrun. Browser/UI checks, Development/Rehearsal migration, operational deployment and merge were intentionally not run. Next step: review the feature branch, not a broader reporting slice.

## R2 / Q-16 — pilot template decisions approved

Aram approved choices 1–4 in the [reusable-template decision packet](docs/reviews/r2-template-decisions.md) at `d15ff0366fa7f59d0e0094e799285d4f468859a2` for the fixed synthetic pilot only; [A-RPT-10…13](docs/spec/03_DECISION_REGISTER.md) are the rule home. P-16 remains proposed and broader Q-16 remains open. Documentation only: no implementation, grants, packages, migrations, database work, exports or operational use. R2 implementation requires separate authorization; no implementation slice is authorized by this decision.

## R1 — Allocated purchase costs by order/project (synthetic Testing API only)

Aram separately authorized this bounded read and P-18-guarded tests against `lithograph_beta_test` only. Base: fetched `origin/main` at `0823973e1e89c2ceb7d5bc44b1c9e1e243ab5009`; branch: `feat/r1-allocated-purchase-costs`. [A-RPT-06…09](docs/spec/03_DECISION_REGISTER.md) are the rule home; the [decision packet](docs/reviews/r1-pilot-report-decisions.md) is historical. No change to grants, packages, schema or migrations. No UI, export, template, Development/Rehearsal database work or operational use. `D:\Lithograph ERP` was not used. P-16 remains proposed; broader Q-16 remains open. Next step is branch review, not merge or a further report slice.

**HTTP contract.** `GET /api/reports/allocated-purchase-costs` is mapped only in exact `Testing`. It requires a session with both `work.view_work` and `costs.view_actual`. The middleware checks both before parameter binding; the reader checks active-user role permissions again inside the command runner's repeatable-read snapshot, before reading costs. No Director exception.

| Query parameter (optional, once each) | Meaning |
|---|---|
| `projectId`, `orderId`, `supplierId` | UUIDs; supplied filters intersect. Project includes direct and current-child targets. No work-status restriction. |
| `purchasedFrom`, `purchasedTo` | Inclusive purchase-date bounds (`YYYY-MM-DD`), not an allocation-version cutoff. |
| `page`, `pageSize` | One-based page (default 1); size 1–100 (default 50). The offset must fit a signed 32-bit integer. Purchase date descending, then allocation ID ascending. Each request has its own snapshot; pages do not pin a snapshot across requests. |

`200` returns `totalCount`, `total` (whole AMD as a decimal string), `currency`, `page`, `pageSize`, and `rows`. Each row has `allocationId`, `purchaseId`, `purchasedOn`, `supplierId`, `supplierName`, `targetKind` (`order`/`project`), `targetReference`, `projectReference` (child orders only; otherwise null), `amount` and `currency`. An empty filtered set has `rows: []`, `totalCount: 0`, `total: "0"` and `currency: "AMD"`; an empty *page* retains the full filtered count and total. This is allocated purchase cost, not purchase total, overhead or money due. Invalid queries and unsupported currency in scope return `400`. Missing either view returns generic `403 FORBIDDEN`, not a partial or empty report; unauthenticated access is `401`.

**Implementation and signed-in HTTP evidence.** B2 and R1 now compose the same `EffectivePurchaseAllocations.Query()` in PostgreSQL. `AllocatedPurchaseCosts` joins outward from each fact to at most one order and one project; it never expands a direct project fact across children. `JobCostTests.AllocatedPurchaseCosts.cs` runs cookie-authenticated requests against the Testing API:

- A non-Director with just the two views saw one active direct project allocation (20,000 AMD), a finished child allocation (100,000) and a cancelled child allocation (140,000). The three one-row pages matched B2's exact allocation IDs, in deterministic order. Each page, including empty page four, reported **3 / 260,000 AMD**, not 280,000. An additional overhead allocation did not appear.
- A separate revised order allocation and another purchase's equal-value allocation returned two distinct IDs at 100 each, total 200. The superseded 80 and removed project allocation of 20 did not appear even with a purchase-date upper bound. All four approved filters, inclusive date bounds, intersections, zero results and unsupported parameters were exercised.
- A concurrent revision committed after totals and before page SQL execution. The in-flight HTTP response showed 35 for both total and row, the next request 50 for both.
- The purchase schema supports only AMD. A test-only EF projection substituted USD for the second page's allocation ID, not a stored purchase. The first page was rejected without a total; an order filter excluding that ID succeeded. B2 order/project rejection was also checked. This replaces the old B2 fixture that dropped a constraint and disabled a seal to persist USD.
- Work-only and actual-cost-only sessions got byte-identical raw `403` bodies for matching, absent, malformed, invalid-page-size and unsupported-filter requests: only the generic forbidden code/message, no report data or non-null error details. Anonymous malformed requests got `401`.

**Commands** (Git Bash, isolated beta worktree):

```sh
git fetch origin main
git merge-base --is-ancestor 0823973e1e89c2ceb7d5bc44b1c9e1e243ab5009 origin/main
git rev-parse origin/main
git switch -c feat/r1-allocated-purchase-costs origin/main
export MSBUILDTERMINALLOGGER=off
dotnet build backend/Lithograph.slnx --nologo
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter 'FullyQualifiedName~JobCostTests' --nologo
dotnet test backend/Lithograph.slnx --nologo
# First full run lacked the existing startup test's ignored frontend build:
test -s '/d/Lithograph ERP Beta/frontend/dist/index.html' && git check-ignore frontend/dist/index.html && cp -R '/d/Lithograph ERP Beta/frontend/dist' frontend/dist && test -s frontend/dist/index.html && git diff --exit-code HEAD -- frontend
dotnet test backend/Lithograph.slnx --nologo
git diff --check
git diff --cached --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

**Results.** Build: zero warnings/errors. Focused B2/R1: initially 7/7, then 8/8 including the concurrent snapshot test. First full run: 356/356 unit, 370/371 integration; `StartupConfigurationTests.RehearsalDevelopmentDatabase_PreventsStartup_WithoutEchoingThePassword` encountered missing `frontend/dist/index.html` before database-option validation. With the ignored beta build supplied, the exact full-suite rerun passed **356 unit + 371 integration**, none skipped. No UI build, browser check or frontend test was run.

Both diff checks passed. The final database operation was the guarded fresh-database reset: **1/1 passed**; `lithograph_beta_test` required setup, with zero users and baseline grants. No requested checks remain unrun.

**M10 staff UI review fixes — synthetic testing only.** Aram authorized two frontend fixes on the existing isolated `feat/m10-loan-recording-ui` checkout at `b07886bf15e71ee507a723f1ff1fa8887fdb84d0`. Changing any event fact now clears both declarations, even before the first review. Staff can complete the two declarations in either order. After a validation-rejected identical retry, the original key is held for a read only. If the next lookup finds no receipt, staff can check again or explicitly verify the event against underlying records and discard the held key to return to a blank entry. The lookup miss alone does not establish noncommit. Denial does not offer that path, and a confirmed save with a failed detail read remains confirmed and read-only. No backend, schema, permissions, or scope changes.

**Visible Chrome — rejected retry only.** Local Chrome `158.0.8127.107` (1484×925), Vite `127.0.0.1:15174`, and the existing API in `Testing` at `127.0.0.1:15181`. The scratch fixture used `TestSettings` and `TestDatabaseGuard.Approve` before accessing `lithograph_beta_test`. It found 59 already-applied migrations and an empty test fixture, then created a synthetic recorder with the three §29 test grants and one account with zero opening AMD and no movements. The worked example below was not repeated.

| Action | Observed browser and API result |
|---|---|
| Save a documented 9,000 AMD principal-only payment dated November 24, 2026 | **POST attempt 1** was intentionally dropped by Chrome interception before reaching the API. The UI showed an uncertain result. |
| Check original receipt | The real actor-scoped recovery GET returned `404`. No automatic POST followed. |
| Explicitly retry the identical save | **POST attempt 2** was byte-identical, including the original key. The real API returned validation `400`: “This entry would put the dated account balance outside its limits.” |
| Check the same key again | Real recovery `404`. [Rejected retry and missing receipt](frontend/evidence/m10/loan-events/05-retry-rejected-no-receipt.png) shows the read-only check and the verification required before leaving. |
| Verify and return | [Blank entry](frontend/evidence/m10/loan-events/06-blank-entry-after-rejection.png) shows no reused facts or declarations; returning issued no additional requests or POSTs. |

The passing Chrome run made **2 loan POST attempts, 1 POST reaching the API, 2 recovery GETs, and 0 committed loan events, movements, or loan claims**. Independent guarded PostgreSQL reads verified zero commitments before returning to entry and after Chrome exited. The first Chrome run reached the same actionable state, then its script falsely rejected an empty Material UI select's zero-width display placeholder. It likewise made 2 POST attempts and 2 recovery GETs, with zero commitments; the passing rerun checked the actual input value and reused the same test fixture after rotating only the synthetic recorder password. Only the first POST drop in each browser run was injected; the two `404`s and validation `400` were real. Denial and failed confirmed-detail reads were simulated in Vitest, not in Chrome.

**Review-fix checks** (Git Bash):

```sh
(cd frontend && CI=1 npm test -- src/app/finance/LoanEventDialog.test.tsx src/app/finance/CashBankPage.test.tsx src/app/finance/BalanceChecks.test.tsx --reporter=dot)
(cd frontend && CI=1 npm test -- --reporter=dot --maxWorkers=4)
(cd frontend && npm run lint && npm run typecheck && npm run build)
git diff --check
git diff --cached --check
git diff --check b07886b
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

Focused frontend **52/52**, full frontend **451/451 in 53 files**, lint, typecheck, build, and diff checks passed. The new tests cover each fact change after both declarations and before the first review, both declaration orders, the explicit rejected-retry exit, and denial after rejection. Existing duplicate-key and bundle-size warnings remain. The full backend suite was not rerun.

The **final database operation** was the P-18 fresh reset: **1/1 passed**. It confirmed setup required, zero users, balance checks, loan events, movements, or loan claims, and baseline permissions and grants. All requested final checks passed. Next step: review the feature branch; no merge or operational use.

**M10 loan-only staff UI — synthetic testing only.** Aram authorized this UI slice and P-18-guarded synthetic verification, not operational recording or real-user grants. The clean, isolated Beta worktree fetched `origin/main`, verified it contained `b9a933a067070272f9db00892bd3e73a78efbe44`, and started `feat/m10-loan-recording-ui` at that exact commit. Cash & Bank → Accounts → **Record a loan event** uses the existing [Finance §29](docs/spec/modules/finance.md#29-m10-loan-event-api-testing-only) contract (A-FIN-17, A-FIN-96…99).

`LoanEventDialog` uses the existing account results, treats the review as an unsaved snapshot, and requires a new review and attestations after editing. A confirmed record uses the returned private fact ID, not an account-history row. Uncertain saves are held in memory in the signed-in user's Cash & Bank workspace; there is no browser storage or persistence after leaving it. A same-actor receipt GET must return `404` before an explicit identical retry is available. Denials and grant loss discard the write body and private display state, retaining only a key or fact ID for an authorized read. Confirmed detail has no account fields and the existing account-history projection is unchanged.

**Visible Chrome evidence.** Chrome `158.0.8127.107` (1484×925, no headless mode), Vite `127.0.0.1:15174`, Testing API `127.0.0.1:15181`. The scratch fixture called the repository's `TestSettings` and `TestDatabaseGuard.Approve` before any access to `lithograph_beta_test`. Preflight verified 59 already-applied migrations, latest `20261203224145_AddLoanEvents`, and zero users, accounts, movements, loan facts, loan claims, or loan test permissions. Readiness and setup status returned `200`; setup was required before provisioning. Only synthetic users, explicit test grants and one zero-opening AMD cash account were provisioned. Browser `/api/auth/me` confirmed the recorder had exactly `finance.view_accounts`, `finance.view_loan_details` and `finance.record_loan_event`. After logout, the separately signed-in account viewer had exactly `finance.view_accounts`.

| Checkpoint | Visible result |
|---|---|
| [Confirmed receipt](frontend/evidence/m10/loan-events/01-confirmed-receipt.png) | November 22, 2026: **1,000,000 AMD** principal received, no paid portions. |
| [Reviewed payment](frontend/evidence/m10/loan-events/02-reviewed-payment.png) | November 23, 2026: account, lender, date, **110,000 AMD** total, **100,000 principal + 10,000 interest**, not yet recorded. |
| [Confirmed payment](frontend/evidence/m10/loan-events/03-confirmed-payment.png) | One payment; the private detail GET returned the documented split without an account or movement identifier. |
| [Account-only history](frontend/evidence/m10/loan-events/04-account-only-history.png) | One generic **Incoming payment** and one generic **Outgoing payment**; closing cash **890,000 AMD**. No loan controls or private details in the view, and no lender, split or private fact IDs in the raw history response. |

**Browser requests vs. committed rows.** Chrome issued exactly **2 loan POST attempts** (`200`, `200`), followed by **2 detail GETs** (`200`, `200`) addressed by their respective POST fact IDs. There were no recovery GETs, automatic POSTs or retries, and the account-only browser session made **zero loan requests**. The guarded independent PostgreSQL read found **2 loan facts, 2 movements and 2 durable recorder claims**. The fact IDs differed from their movement IDs. The outgoing movement alone had the 100,000 / 10,000 portions on its fact. A direct SQL sum of the two movements gave **+890,000 AMD** above zero opening cash.

The initial scratch preflight miscounted migrations by counting only designer files and stopped before provisioning. Early Chrome automation attempts failed on the login field or click/selection helpers, with **zero loan POST attempts and zero committed movements/facts**. The successful run resumed the same guarded fixture after rotating only the two synthetic browser passwords; it did not recreate the account or repeat any loan post. No API change was needed.

**Checks** (Git Bash in the isolated Beta worktree):

```sh
MSBUILDTERMINALLOGGER=off dotnet restore backend/Lithograph.slnx --locked-mode --nologo
MSBUILDTERMINALLOGGER=off dotnet build backend/Lithograph.slnx --no-restore --nologo
(cd frontend && npm ci --no-audit --no-fund)
(cd frontend && CI=1 npm test -- src/app/finance/LoanEventDialog.test.tsx src/app/finance/CashBankPage.test.tsx src/app/finance/BalanceChecks.test.tsx --reporter=dot)
(cd frontend && CI=1 npm test -- --reporter=dot --maxWorkers=4)
(cd frontend && npm run lint && npm run typecheck)
(cd frontend && npm run build)
git diff --check
git diff --cached --check
git diff --check origin/main
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

Locked restore, backend build, frontend install, lint, typecheck, frontend build and diff checks passed. Focused frontend **43/43**; full frontend **442/442 in 53 files**, no skips. Incomplete or invalid splits, recording overlap, lost POST responses, recovery `404`, denial, grant/account visibility changes, and failed detail refresh were covered in Vitest. Network failures and denials were simulated in Vitest, not injected into Chrome. An early typecheck found a held-state narrowing error and the first focused run had an ambiguous account-name query; both were fixed before final runs. Vite reported the bundle-size warning and the full suite emitted existing duplicate-key warnings. The full backend suite was not rerun for this UI-only slice.

**Final database operation: guarded fresh-database reset, 1/1 passed.** With Chrome, Vite and the Testing API stopped, the unchanged reset test verified setup required, zero users, balance checks, loan facts, movements or loan claims, and the baseline permission catalog and grants. No requested check remains unrun.

No backend changes, migrations, loan discovery, registers, schedules, balances owed, reports, corrections, cross-workflow links, or other M10 purposes. `D:\Lithograph ERP` was untouched. Next step: review the UI feature branch, not merge or rollout.

**M10 review follow-up — account-only incoming history (A-FIN-99).** On `feat/m10-loan-recording` at `b1f3720`, “Incoming payment” was a loan discriminator: every other purpose in that branch of `AccountAdministration` was outgoing. A customer receipt has an explicit label (A-FIN-20), a transfer has its own label and counterparty (Finance §15), and a supplier refund is labeled in §22. An actual return of unused employee cash is different: A-FIN-58 establishes the incoming movement and A-FIN-60 approves a generic account-only projection. “Expense advance return” in §23 described the implementation, not a label required by A-FIN-60.

The changed [account history projection](backend/src/Lithograph.Infrastructure/Modules/Finance/AccountAdministration.cs) uses one generic incoming row for loan receipts and expense-advance returns. A viewer can distinguish the named employee return here only with **both** purpose views: distinguishing the return otherwise reveals either the employee purpose directly or the loan purpose by elimination. Separate employee-money and loan-detail reads still require only their own view; transfer, customer receipt and supplier refund projections are untouched. No changes to posting, ledger math, DTO fields, permissions, migrations or UI.

**Guarded HTTP evidence:** `ReceiptAndExpenseReturn_HaveTheSamePublicClassification` posted a loan receipt, a documented mixed loan payment, an employee advance from a third account, and its actual cash return. The two receiving accounts each started at zero. On 2026-11-22 their first incoming rows both showed **Incoming payment, 1,000,000 AMD, sequence 1, balance 1,000,000 AMD**. After excluding only the distinct movement UUID, the entire raw JSON rows compared equal, including the null transfer and counterparty fields. That comparison passed with account visibility alone and with either single additional purpose view. With all three views the named employee return was preserved. With only loan-detail visibility the signed-in reader could still read `Synthetic test lender` and the 100,000 principal / 10,000 interest payment. The separate M10 worked example again showed exactly two movements, two loan facts, two durable claims and **+890,000 AMD** net cash.

Review validation commands (isolated Beta worktree, Git Bash):

```sh
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~ReceiptAndExpenseReturn_HaveTheSamePublicClassification --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter 'FullyQualifiedName~LoanEventTests|FullyQualifiedName~ExpenseAdvanceTests' --nologo
dotnet test backend/Lithograph.slnx --nologo
git diff --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

The new test first failed on the original projection: the only difference after removing the movement UUID was `Incoming payment` versus `Expense advance return`. After the projection fix, the focused tests passed **9/9** (including the M10 worked example and M7 fixture). The full suite passed **356 unit and 367 integration tests**, none skipped. `git diff --check` passed. The final database operation was the P-18 fresh reset on `lithograph_beta_test`: **1/1 passed**; setup required, zero users, loan facts, movements and M10 claims, baseline permission catalog and grants. No requested check remains unrun. Review only; no merge or operational rollout.

**M10 loan-only backend/API — synthetic testing only.** Following the [policy decision](docs/reviews/m10-other-money-purposes.md), Aram separately authorized this backend slice, the necessary additive schema change and P-18-guarded tests on `lithograph_beta_test` only. The clean isolated feature branch started at fetched `origin/main`, exactly `2b81a3d62d3c4af744d62692aefbcdac77b08487`. [Finance §29](docs/spec/modules/finance.md#29-m10-loan-event-api-testing-only) documents the API, access boundaries, recorder's overlap declaration and migration `20261203224145_AddLoanEvents`. No UI, real-user grants, operational use, or authorization for any deferred part of Q-21.

`LoanEventTests` used signed-in HTTP clients, a separate database context on the guarded PostgreSQL fixture and an independent SQL sum. The account started at zero:

| Evidence | Observed result |
|---|---|
| Worked example | Exactly two movements: 1,000,000 AMD in on Nov 22 and 110,000 AMD out on Nov 23. Two immutable loan facts; only the outgoing fact had paid portions (100,000 principal, 10,000 interest). Two non-expiring financial claims. Net account change **+890,000 AMD**. No debt balance calculated. |
| Dated integration | M9 cutoffs before, on and after the receipt returned 0, 1,000,000 and 890,000. A later ordinary transfer backdated to Nov 22 could not spend 900,000 because of the Nov 23 payment; it could spend 890,000. |
| Complete split and overlap | Single-portion payments with identical date and total but different documented classifications both posted. Unknown, absent, short, excessive, zero, negative and fractional portions, declared overlap, attempted supplier link, unconfirmed completion, a missing date and insufficient funds left no extra movement, fact or claim. |
| Access and privacy | All seven incomplete grant combinations denied fresh write, replay and recovery. A default Director could not record. Account-only raw JSON contained generic cash labels and totals, not the lender, split or private fact ID. Purpose-only raw JSON contained the documented split and lender, not a funding account or movement ID. PostgreSQL lock observation proved that losing purpose authority while queued aborted the claim and posting. |
| Concurrency and recovery | Two concurrent identical submissions succeeded with one receipt posting. Discarding the bodies and recovering by key returned the replay ID; changed lender returned `422`, another authorized recorder's lookup `404`. Of two distinct 600,000 AMD payments against the same 1,000,000 receipt, exactly one committed. |

Commands (Git Bash in the attached Beta worktree):

```sh
git fetch origin main
git merge-base --is-ancestor 2b81a3d62d3c4af744d62692aefbcdac77b08487 origin/main
git switch --no-track -c feat/m10-loan-recording origin/main
MSBUILDTERMINALLOGGER=off dotnet restore backend/Lithograph.slnx --locked-mode --nologo
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing LITHOGRAPH_MIGRATION_TARGET=Testing MSBUILDTERMINALLOGGER=off
ef="$HOME/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll"
(cd backend && dotnet build src/Lithograph.Infrastructure --no-restore --nologo && dotnet exec "$ef" migrations add AddLoanEvents --project src/Lithograph.Infrastructure --output-dir Persistence/Migrations --no-build)
dotnet build backend/Lithograph.slnx --no-restore --nologo
test -d frontend/dist || cp -R '/d/Lithograph ERP Beta/frontend/dist' frontend/dist
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~LoanEventTests --nologo
dotnet test backend/Lithograph.slnx --nologo
(cd backend && dotnet exec "$ef" migrations has-pending-model-changes --project src/Lithograph.Infrastructure --no-build)
git diff --check
```

The locked restore, build and migration generation passed. No applied migration was edited. The pre-existing ignored Beta frontend bundle was used only as input to existing startup tests. `rg` and global `dotnet ef` were unavailable; Git/grep and the cached pinned EF tool were used instead. The initial focused run passed 4/4; an intermediate expanded run failed to compile due to a missing test namespace import. After repair the expanded focused run passed **5/5**. The full solution passed **356 unit and 366 integration tests**, zero failed or skipped. EF reported no pending model changes; `git diff --check` and `git diff --cached --check` passed.

Final database operation (same Testing environment): `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` — **1/1 passed**. The guard approved only `lithograph_beta_test`; after reset it required setup, with zero users, loan facts, movements and M10 claims, and the baseline permission catalog and grants. No requested checks remain unrun. No UI/browser checks or Development/Rehearsal migrations were run; `D:\Lithograph ERP` was untouched. Next step: review the feature branch, not merge or rollout.

**M9 check-only staff UI — synthetic testing only.** In the clean, isolated beta worktree, `git fetch origin main` succeeded, `git merge-base --is-ancestor 518bb71dfa4f57a3a2971d74ae7d253297219409 origin/main` passed, and `git switch -c feat/m9-balance-check-ui origin/main` started at that exact SHA. Cash & Bank → Accounts → selected account → **Balance checks** uses only [Finance §28](docs/spec/modules/finance.md#28-m9-check-only-api-testing-only), under A-FIN-18 and A-FIN-92…95. The UI separates an unsaved preview, the original saved check and a later comparison. It exposes no ledger write or check correction action.

Both view grants are required before the UI sends any check request or displays facts; saving needs the separate save grant. An uncertain save stays bound to its account, signed-in user and exact request in the open Cash & Bank workspace. Only a recovery `404` can enable a deliberate same-key retry. Denial or loss of write access removes the retry payload. For an uncertain request with no check ID, §28 recovery is a GET but still requires all three grants; only the same authorized user can check that original receipt. A known check ID can be refreshed with both read grants alone. A non-denial refresh failure leaves the confirmed original visible and does not enable another save.

**Visible Chrome acceptance.** Chrome `158.0.8127.107` (1484×925) used Vite `127.0.0.1:15174` and the Testing API `127.0.0.1:15181`. The scratch harness called the repository's `TestSettings` and `TestDatabaseGuard.Approve` before accessing `lithograph_beta_test`. Preflight found 58 applied migrations (latest `20261203171648_AddBalanceChecks`), none pending, and zero users, accounts, checks or movements. Readiness and setup status returned `200` before fixture provisioning. Browser `/api/auth/me` confirmed exactly three grants for the synthetic counter, the two view grants for the synthetic reader, and only account view for the account-only synthetic user.

| Checkpoint | Visible result (AMD) | Independent guarded database read |
|---|---|---|
| Desk cash preview, inclusive cutoff `2026-11-27` | Observed **247,000**, cutoff ledger **250,000**, difference **−3,000**, **Not saved** | 0 checks, 0 movements, 0 check claims |
| Explicitly save that preview | Original remains **−3,000**; synthetic counter and save time shown | 1 check, 0 movements, 1 check claim. Check `01a23d02-02a4-78e8-ac06-82fc7ab9bfc7`, actor `01a23d01-e043-7182-8064-6bf3be61a5ce`, saved `2026-12-03T17:44:31.652358+00:00` |
| Separate fixture transfer, reopen Desk cash check | Original **−3,000**; later ledger **247,000**, difference from original observation **0**, calculated `2026-12-03T17:46:10.5469824+00:00` | Same immutable check and claim; only the two transfer legs, including a **3,000** outgoing on `2026-11-26` |
| Stale cash, separate account, same cutoff; another fixture debit after preview and before save | Save `409 CONCURRENCY_CONFLICT`; fresh explicit preview shows **247,000 / 0**, **Not saved** | No Stale cash check or claim. Totals still 1 check and 1 check claim, with 4 movements from the two transfers only |

**Browser request accounting:** 4 preview POSTs (`200` each), **2 save POST attempts** (`200` Desk cash; `409` Stale cash), **1 committed check**, no automatic save or retry. The counter reopened the original through list and detail GETs. The reader previewed, opened and refreshed it without any save POST; the account-only user made **zero check requests**. The two synthetic Director fixture POSTs to `/api/finance/transfers` (`200` each) were separate from the browser, with transfer authority and no check-save grant. Each recorded a backdated 3,000 AMD outgoing and the corresponding incoming to City bank, not an adjustment. No other ledger writes were introduced by the UI.

[Unsaved Desk cash preview](frontend/evidence/m9/balance-checks/01-desk-cash-unsaved.png) · [Confirmed save](frontend/evidence/m9/balance-checks/02-desk-cash-saved.png) · [Original and later comparison](frontend/evidence/m9/balance-checks/03-desk-cash-later-comparison.png) · [Stale save rejected](frontend/evidence/m9/balance-checks/04-stale-review-rejected.png) · [Fresh zero still unsaved](frontend/evidence/m9/balance-checks/05-fresh-zero-not-saved.png) · [Reader detail](frontend/evidence/m9/balance-checks/06-read-only-detail.png) · [Account-only view](frontend/evidence/m9/balance-checks/07-account-only-no-checks.png)

**Checks** (Git Bash, isolated beta worktree):

```sh
MSBUILDTERMINALLOGGER=off dotnet restore backend/Lithograph.slnx --locked-mode --nologo
MSBUILDTERMINALLOGGER=off dotnet build backend/Lithograph.slnx --no-restore --nologo
(cd frontend && npm ci --no-audit --no-fund)
(cd frontend && CI=1 npm test -- src/app/finance/BalanceChecks.test.tsx src/app/finance/CashBankPage.test.tsx --reporter=dot)
(cd frontend && CI=1 npm test -- --reporter=dot --maxWorkers=4)
(cd frontend && npm run lint && npm run typecheck && npm run build)
git diff --check
git diff --cached --check
git diff --check origin/main
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

Locked restore, backend build, frontend install, lint, typecheck, build and all diff checks passed. Focused frontend **30/30**; full frontend **429/429 in 52 files**, no skips. The tests distinguish preview and save POSTs and cover missing grants, read-only detail and refresh, paging, account/user changes, invalidated and late previews, stale review, lost responses, exact same-key retry and denial. Lost responses and refresh faults were simulated in Vitest, not injected into Chrome. The full backend suite was not rerun for this frontend-only change. Existing duplicate-key test warnings and the Vite bundle-size warning remain.

Intermediate issues: typecheck initially found incompatible MUI `Stack` props and a missing import; an exact required-label query left the first focused run at 29/30. Both checks passed after repair. The first API launch lacked a scratch file-storage path and the first Chrome launch misparsed its Windows path; neither reached fixture provisioning. The first valid browser session stopped after saving and posting the separate Desk cash transfer because the scratch assertion expected `Out` rather than the actual `out`. A separate build output resolved a scratch executable lock; the harness resumed the exact database state in a second visible Chrome session after rotating only the four synthetic fixture passwords. It did not recreate the fixture, repeat the Desk cash save or post that transfer again.

**Final database operation: guarded fresh-database reset, 1/1 passed.** After Chrome, Vite and the Testing API stopped, the first reset cleared users and business rows but failed the baseline catalog assertion: its cleanup did not recognize the scratch browser fixture's module marker. The guarded harness verified the empty business state and removed only the two already unassigned permission rows it had created. Rerunning the unchanged reset test as the last database operation confirmed setup required, zero users, zero balance checks and baseline grants only. No requested checks remain unrun.

No backend changes, new migrations, real-user grants, operational enablement or merge. `D:\Lithograph ERP` was untouched. Next step is review of the UI feature branch, not rollout.

**M9 check-only backend/API — synthetic testing only.** Aram separately authorized this slice, its additive migration and P-18-guarded testing on `lithograph_beta_test` under A-FIN-18 and A-FIN-92…95. The clean isolated beta worktree started at fetched `origin/main` (`98f173605ef5df9267c20c7de464015d995ca8ff`). [Finance §28](docs/spec/modules/finance.md#28-m9-check-only-api-testing-only) documents the routes, review precondition, recovery and migration `20261203171648_AddBalanceChecks`. No UI, real-user grants, operational rollout, investigation, adjustment, transaction matching or ledger freeze. Further scope requires a new authorization.

**Guarded acceptance evidence** (`BalanceCheckTests`, real HTTP requests; independent no-tracking PostgreSQL reads):

| Case | Persisted outcome |
|---|---|
| Desk cash: reviewed 250,000 AMD, counted 247,000 | One original check at −3,000 with the actor, timestamp and one non-expiring claim. Opening and account balance 250,000; zero movement rows. PostgreSQL rejected direct update and delete. |
| Backdated 3,000 debit queued before fresh save | The test observed one, then two PostgreSQL waiters for the specific Desk cash advisory key. The transfer committed its pair; save returned `409`, with **zero checks and zero claims for the save key**. A fresh preview showed 247,000 / 0 and could be saved. |
| Same waiters, save queued before debit | The transfer still committed. Identical POST and actor-scoped recovery returned the same original ID, actor, time and −3,000. Detail separately compared the original count against 247,000 for a zero difference. A new reviewed intent created a different check, not a new movement. |
| Authority | All eight combinations of account visibility, check-view and check-save exercised through HTTP. Catalog sync granted neither capability. Losing save authority while already waiting on the account lock returned `403` and left no check/claim. Detail exposes only original observation and separately labeled balance comparison. |

Validation commands (Git Bash, isolated beta checkout; connection strings read inside guarded tooling, never printed):

```sh
git fetch origin main
git merge-base --is-ancestor 98f173605ef5df9267c20c7de464015d995ca8ff origin/main
git switch --no-track -c feat/m9-balance-checks origin/main
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing LITHOGRAPH_MIGRATION_TARGET=Testing MSBUILDTERMINALLOGGER=off
dotnet restore backend/Lithograph.slnx --locked-mode --nologo
ef="$HOME/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll"
(cd backend && dotnet build src/Lithograph.Infrastructure --no-restore --nologo && dotnet exec "$ef" migrations add AddBalanceChecks --project src/Lithograph.Infrastructure --output-dir Persistence/Migrations --no-build)
dotnet build backend/Lithograph.slnx --no-restore --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~BalanceCheckTests --nologo
cp -R '/d/Lithograph ERP Beta/frontend/dist' frontend/dist
dotnet test backend/Lithograph.slnx --nologo
(cd backend && dotnet exec "$ef" migrations has-pending-model-changes --project src/Lithograph.Infrastructure --no-build)
git diff --check
git diff --cached --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

The locked restore, build and additive migration generation passed. EF reported no pending model changes. The initial focused run passed 6/6; the first full run passed 356 unit and 361 integration tests, none skipped. The ignored beta `frontend/dist` was an input for the existing startup tests only. `rg` was unavailable and `dotnet ef` was not on the global PATH; inspection used Git/grep and EF used the already-installed pinned 10.0.12 DLL. No packages were installed, no browser or frontend tests were requested, and no Development or Rehearsal migration was run. `D:\Lithograph ERP` was not touched.

When the access test was extended to a second synthetic login, an intermediate focused run passed 5/6: the fixture asked Director to assign a role already holding check capabilities, which correctly returned `403`. The fixture now assigns the empty synthetic role before explicitly installing its test grants; no production authority was relaxed. The strengthened cases also exercise a same-date effective debit/credit pair with zero net change and a replacement whose corrected date moves it beyond the cutoff.

**Final results:** focused 6/6; `dotnet test backend/Lithograph.slnx --nologo` 356/356 unit and 361/361 integration, no skips. EF model consistency and `git diff --check` (also staged and against `origin/main`) passed. The guarded fresh-database reset was the **last database operation**: 1/1 passed, setup required, zero users, zero balance checks and baseline grants only. No requested checks remain unrun.

**M9 owner decisions — documentation only.** Aram approved choices 1–4 in the [balance-check packet](docs/reviews/m9-balance-check-decisions.md) at `3ee7034`, clarifying choice 3. [A-FIN-92 through A-FIN-95](docs/spec/03_DECISION_REGISTER.md) record the decisions. Only balance-comparison granularity for the check-only checkpoint is decided in Q-20; other questions remain open. Implementation requires separate authorization; no operational use is authorized.

**M8 Scenario E — passed in visible Chrome (synthetic only).** Resumed `evidence/m8-salary-scenario-e` at `a35ecfa`; the first attempt is preserved below. This was one continuous run for one synthetic salary recipient and one AMD cash account. The temporary harness used the repository’s `TestSettings` and `TestDatabaseGuard.Approve` in `Testing` before opening `lithograph_beta_test`. The read-only preflight found all 57 migrations already applied and no fixture or business records. Chrome `158.0.8127.107` (1484×925, fresh profile) loaded the ERP setup screen through Vite `127.0.0.1:15174` and the Testing API `127.0.0.1:15181`; readiness was healthy and setup status returned `200`, setup required, before any fixture writes. Only users, employees, explicit test grants and the opening account were provisioned. Five separate Chrome sign-ins verified the exact grants for preparation, approval, recording, application and account-only viewing. All salary writes were through the staff UI.

| Checkpoint | October 2026 due | November 2026 due | Unapplied advance | Cash | Outgoing movements |
|---|---:|---:|---:|---:|---:|
| October approved for 50,000 AMD; no payment | 50,000 | — | — | 500,000 | 0 |
| 100,000 AMD advance recorded | 50,000 | — | 100,000 | 400,000 | 1 |
| November approved for 300,000 AMD | 50,000 | 300,000 | 100,000 | 400,000 | 1 |
| Advance explicitly applied to November | 50,000 | 200,000 | 0 | 400,000 | 1 |
| 150,000 AMD payment recorded | 0 | 100,000 | 0 | 250,000 | 2 |

**Browser POST attempts:** 7 salary POSTs, all `200`, no retries: 2 draft saves, 2 approvals, 1 advance recording, 1 application and 1 payment. This excludes fixture setup and sign-ins. The oldest-first preview and confirmed server receipt both allocated **50,000 AMD to October and 100,000 AMD to November**; no explicit split was sent.

**Independent guarded database reads:** 2 approved obligations, unchanged at **50,000 and 300,000 AMD**; 1 advance; 1 application of 100,000 AMD to November only; 1 payment with 2 period allocations; 2 outgoing movements. Neither approval nor application moved cash. The separate account-only viewer saw exactly two **Outgoing payment** entries, **100,000 and 150,000 AMD**, with no employee identity, salary purpose, period or allocation in the history UI or response.

[November application result](frontend/evidence/m8/scenario-e/01-later-month-application.png) · [Oldest-first preview](frontend/evidence/m8/scenario-e/02-oldest-first-preview.png) · [Confirmed payment and final balances](frontend/evidence/m8/scenario-e/03-confirmed-payment.png) · [Account-only history](frontend/evidence/m8/scenario-e/04-account-only-history.png)

**Checks and cleanup:** Locked backend restore, backend build, frontend `npm ci --no-audit --no-fund`, and `git diff --check` passed. The temporary Chrome launcher initially misparsed the Windows executable path before fixture setup; after setup, a harness selector timed out on the required `Salary month` label before any salary POST. Correcting those harness-only issues did not require another fixture or application changes. After Chrome, Vite and the API stopped, the final guarded snapshot confirmed the counts above and the current schema. The last database operation was `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` with both host environments set to `Testing`: **1/1 passed**, setup required, zero users, baseline grants. No migrations were applied. No requested scenario steps remain unrun; full suites were not rerun. No application changes, real-user grants, operational use or merge. `D:\Lithograph ERP` was untouched.

**M8 Scenario E — not verified.** The isolated beta checkout was clean; `git fetch origin main` succeeded, `git merge-base --is-ancestor 9b9ac561caee9959422c4e77c8e2d1af29716486 origin/main` passed, and `evidence/m8-salary-scenario-e` was created at that exact fetched tip. The requested continuous visible-Chrome scenario was not started: a guarded prerequisite fixture and browser-driving session were not established. This is an incomplete setup, not a product discrepancy.

No salary actions, browser POST attempts, fixture writes, database reads or committed scenario records occurred; figures and screenshots are unavailable. The independent database verification and guarded fresh-database reset were not run. The reset was not attempted without first establishing that the test database was safe to reset. No component tests substitute for the requested browser run. `D:\Lithograph ERP` was not touched. No backend or UI changes, migrations, real-user grants or operational use.

**M8 salary-advance staff UI — synthetic testing only.** Aram authorized resuming the existing `feat/m8-salary-advance-ui` worker after the reviewed-balances API landed. The isolated UI checkout saved its original blocker note unchanged at `fe6909e`, fetched `origin/main` at `f0834b8351cdcf0c4a5972c783fbbdc888b66683`, and incorporated it at `e214685`, retaining both status entries below. No backend or migration diff against that base; neither the backend worker’s checkout nor `D:\Lithograph ERP` was used.

**Staff workflow.** In **Salary periods**, recording starts with the eligible-recipient name search, not a salary period. The recording review identifies the employee by full reference, the selected AMD funding account, amount and business date. **View advances and applications** is a separate entry point: a salary viewer can browse, and an authorized applicator can explicitly review and apply an exact amount. Only the recording form reads funding accounts. See A-FIN-76/88…91 and [Finance §27.2](docs/spec/modules/finance.md#272-recording-and-applying-an-already-paid-salary-advance). A stale review rereads the selected pages without substituting another row or reducing the amount. No further POST is possible without another explicit review. If a row moved off the page, staff must locate it again.

**Visible Chrome evidence** (Chrome 158, two isolated visible sessions at 1484×925; Vite `127.0.0.1:5174`, Testing API `127.0.0.1:5181`). A scratch fixture called `TestDatabaseGuard.Approve` against the separate `lithograph_beta_test` setting before API startup, fixture grants and verification. It refused nonempty user/movement/period tables at startup and pending migrations. The recorder had only salary view, account view and recording; the applicator had only salary view and application. Their `/api/auth/me` grants were checked after separate sign-ins. A third fixture login used the existing draft and approval APIs between the two staff actions.

| Checkpoint | Unapplied | Originally approved | Remaining due | Committed records in guarded database |
|---|---:|---:|---:|---|
| Recorder documents 100,000 AMD already paid, Nov 28 | 100,000 | No period | No period | 1 advance, 0 applications, 1 outgoing movement of 100,000 AMD |
| Fixture approves November | 100,000 | 300,000 | 300,000 | 1 advance, 0 applications, same single movement |
| Applicator explicitly applies 100,000 AMD | 0 | 300,000 | 200,000 | 1 advance, 1 application, same single movement |

**Browser POST attempts (excluding fixture setup/approval):** one recording (`200`), one application (`200`), no retries. The application POST sent `"100000"` and `"300000"` as the reviewed balances. Refreshing the confirmed application did not post. Chrome observed **zero funding-account requests by the applicator**; the raw application receipt contained application/advance/period references, amount, unapplied and remaining due, with no funding fields. [Same-name recipients](frontend/evidence/m8/advance/01-eligible-recipients.png) · [Recording review](frontend/evidence/m8/advance/02-recording-review.png) · [Recording receipt](frontend/evidence/m8/advance/03-recording-receipt.png) · [Separate application review](frontend/evidence/m8/advance/04-application-review.png) · [Account-free application result](frontend/evidence/m8/advance/05-application-result.png).

**Checks run** (Git Bash in the isolated UI checkout):

```sh
MSBUILDTERMINALLOGGER=off dotnet build backend/Lithograph.slnx --no-restore --nologo
(cd frontend && CI=1 npm test -- src/app/finance/SalaryWorkspace.test.tsx src/app/finance/SalaryPayment.test.tsx src/app/finance/SalaryAdvance.test.tsx --reporter=dot)
(cd frontend && CI=1 npm test -- --reporter=dot --maxWorkers=4)
(cd frontend && npm run lint && npm run typecheck && npm run build)
git diff --check
git diff --cached --check
git diff --check origin/main
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

Focused **40/40**, full frontend **414/414 in 51 files**, no skips. Tests exercise the independent grant boundaries, partial application and both caps, and 60,000 AMD still fitting when either reviewed balance alone changed (90,000/300,000 or 100,000/290,000). Network-level frontend tests cover each command’s receipt route, identical retry only after `404`, denial followed by read-only recovery, permission/user switches and failed confirmed refresh without another POST. These fault paths were tested in Vitest, not injected into the live Chrome session. Recovery addresses are held only in the current user’s mounted page, not persisted across sign-out or reload.

Backend build, final lint/typecheck/frontend build and diff checks passed. Initial lint flagged a non-component export in the form module; shared review definitions were moved out. A scratch browser-script write was truncated before execution and repaired before fixture setup; no POST was attempted by that failed launch. Existing M6 duplicate-key test warnings and Vite bundle-size warning remain. With both browsers, Vite and the Testing API stopped, the final database operation was the guarded reset: **1/1 passed**, setup required, zero users, baseline catalog and grants. No requested UI check remains unrun. The full backend suite was not rerun for this frontend-only diff. No real grants, corrections, returns, close, job allocation or operational use. UI feature branch only; stop before merge.

**M8 salary-advance staff UI — blocked before implementation.** `akhach` authorized a frontend-only slice and a visible Chrome rehearsal with synthetic users on P-18-guarded `lithograph_beta_test` only. In the clean isolated beta worktree, `git fetch origin main` succeeded, `git merge-base --is-ancestor 11cc7b4ff812a67b1d3bf80c5cc32609a4a83c36 origin/main` passed, and `git switch -c feat/m8-salary-advance-ui origin/main` created the branch at that exact commit. `D:\Lithograph ERP` was untouched.

**API gap:** [Finance §27.2](docs/spec/modules/finance.md#272-recording-and-applying-an-already-paid-salary-advance) supplies the salary-side discovery and both receipt recovery routes. But `POST /api/finance/salary-advances/{advanceId}/applications` accepts only `periodId`, `amount` and `idempotencyKey`, with no reviewed balances or version precondition. It checks the two caps against current balances under lock and accepts the exact amount if it still fits. For example, staff can review applying 60,000 AMD against 100,000 unapplied and 300,000 due; another application of 10,000 AMD to the same period after the final UI read leaves 90,000 unapplied and 290,000 due, and the original 60,000 AMD still commits without fresh review. A pre-submit GET can catch changes already visible at the time of that read, but cannot close the gap between the read and the POST. The success receipt is already after commitment. To guarantee fresh review on any balance change, the API needs a write precondition that compares both reviewed balances inside the application transaction before posting. No backend changes were authorized.

**Checks and evidence:** `(cd frontend && npm ci --no-audit --no-fund)`, `MSBUILDTERMINALLOGGER=off dotnet restore backend/Lithograph.slnx --locked-mode --nologo`, and `git diff --check` passed. No UI was implemented. Focused/full frontend tests, lint, typecheck, build and visible Chrome verification were not run; no screenshots. No test database access, POST attempts, fixtures, or committed records were created by this slice; the guarded reset was not run because the database was not used. No migration, grant, push, or merge was performed.
**M8 reviewed salary-advance balances — Testing API only.** Aram authorized the backend review check on top of `11cc7b4ff812a67b1d3bf80c5cc32609a4a83c36` (exact fetched `origin/main`). A fresh application requires the balances the caller reviewed; see [Finance §27.2](docs/spec/modules/finance.md#272-recording-and-applying-an-already-paid-salary-advance). No schema, migration, grant or UI change. This work used the clean, isolated backend checkout only.
**M8 reviewed salary-advance balances — Testing API only.** Aram authorized the backend review check on top of `11cc7b4ff812a67b1d3bf80c5cc32609a4a83c36` (exact fetched `origin/main`). A fresh application requires the balances the caller reviewed; see [Finance §27.2](docs/spec/modules/finance.md#272-recording-and-applying-an-already-paid-salary-advance). No schema, migration, grant or UI change. This work used the clean, isolated backend checkout only.

Guarded PostgreSQL results (`SalaryPeriodTests.ReviewedBalances.cs`): both cases reviewed **100,000 unapplied / 300,000 due** and requested **60,000 AMD**. The test held the subject lock, observed the intervening command waiting in PostgreSQL, then observed both HTTP commands waiting before releasing the lock.

| Intervening commit | Waiting application | After fresh review |
|---|---|---|
| Apply 10,000 from the same advance to another period | `409`; 90,000 unapplied / 300,000 due; only the intervening application and original movement | **30,000 unapplied / 240,000 due**; two applications total, one movement |
| Pay 10,000 against the selected period | `409`; 100,000 unapplied / 290,000 due; no application, only the issue and payment movements | **40,000 unapplied / 230,000 due**; one application, two movements |

Neither stale request committed a claim (`404` on recovery). After rereading both balances, the corrected request could reuse the uncommitted key; replay and recovery returned the one committed receipt. Changing either reviewed value with that key returned `422`. The legacy fixture used the old three-field fingerprint with a real posted application and durable claim: its original POST and actor-scoped GET both returned the receipt, another actor's GET returned `404`, and revocation denied replay/recovery. A fresh legacy request, partial review or invalid balance did not write or consume the key. Existing matched-review cap, eligibility, identity, funding privacy and rollback cases remained in the focused set.

Commands (Git Bash; P-18 fixture, `lithograph_beta_test` only):

```sh
git fetch origin main
git merge-base --is-ancestor 11cc7b4ff812a67b1d3bf80c5cc32609a4a83c36 origin/main
git switch --no-track -c feat/m8-salary-advance-reviewed-balances origin/main
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~SalaryPeriodTests --nologo
dotnet test backend/Lithograph.slnx --nologo
git diff --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

**Initial validation:** focused salary tests **16/16**; full suite **356/356 unit, 354/355 integration**, none skipped. `StartupConfigurationTests.RehearsalDevelopmentDatabase_PreventsStartup_WithoutEchoingThePassword` failed because the clean checkout lacked `frontend/dist/index.html`: startup stopped before reaching the expected database-configuration error. Both diff checks and the guarded reset passed.

**Full-suite rerun at `0166c76`: 711/711 passed** (356 unit, 355 integration; zero failures or skips). The unchanged frontend was built from this isolated backend checkout using its existing lockfile, not copied from the UI checkout. Vite generated the ignored `dist/index.html` and JS bundle, with a chunk-size warning. No frontend source, dependency file or test changed. The exact commands were:

```sh
(cd frontend && npm ci --no-audit --no-fund && npm run build)
test -s frontend/dist/index.html && git check-ignore frontend/dist/index.html && git diff --exit-code HEAD -- frontend
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/Lithograph.slnx --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

The final P-18 reset passed **1/1** and was the last database operation: `lithograph_beta_test` was setup-required with zero users and baseline grants. No requested checks remain unrun. No operational use or merge.

**M8 salary advances — backend/API, synthetic testing only.** After approving A-FIN-88…91, Aram separately authorized recording and application, their schema changes, and P-18 verification on `lithograph_beta_test` only. The earlier policy-only checkpoint below is historical. The isolated `feat/m8-salary-advance` checkout started from fetched `origin/main`, exactly `883ebe98a02d0daf9290d503a1160feae9978aef`. API contracts, access, serialization and migration `20261202134719_AddSalaryAdvances`: [Finance §27.2](docs/spec/modules/finance.md#272-recording-and-applying-an-already-paid-salary-advance). No change to an applied migration.

**Guarded PostgreSQL evidence** (`SalaryPeriodTests.Advances.cs`, independent synthetic fixtures):

| Case | Verified result (AMD) |
|---|---|
| Advance before approval | From 200,000 cash, recording 100,000 left 100,000 cash, one outgoing movement, one unapplied advance and no obligation. Subsequent approval produced **300,000 due and 100,000 unapplied**. Explicit full application left **200,000 due and 0 unapplied**; approved salary remained 300,000, cash remained 100,000, and there was still only one movement. |
| Partial and payment allocation | Applying 30,000 from 100,000 to the older 50,000 period left 70,000 unapplied and 20,000 due there. Applying 20,001 there, 70,001 to a different eligible period, or 1 to another employee's period failed in full. Explicit payment splits cannot use the old 50,000 due. A 100,000 oldest-first payment took **20,000 + 80,000**, leaving **0 + 120,000** due. |
| Historical funds and rollback | An account funded on Nov 20 could not fund a Nov 19 recording. The failed command left only the funding transfer's two movements, no advance and no claim. A synthetic database constraint then failed a valid application during its epoch write: no application or claim survived, recovery returned `404`, and the same key succeeded after the fault was removed. |
| Two applications, one advance | PostgreSQL reported two waiting HTTP commands before release. Each requested 75,000 of the same 100,000 against a **different** 100,000 period. Detailed focused run: one `200`, one `400`; 25,000 unapplied, dues **100,000 + 25,000**, cash 200,000, one issue movement and one application. No rejected-key claim. |
| Application versus salary payment | Two waiting commands each requested 75,000 against the **same** 100,000 period. In the detailed focused run the application won: due 25,000, unapplied 25,000, cash 200,000, one issue movement, no payment/allocation or rejected-key claim. The test checks the alternate legal winner too: if payment wins, two movements, cash 125,000, due 25,000 and the full 100,000 still unapplied. |
| Visibility and authority | A recorder found the subject before approval without People, M7 or preparation grants. Raw salary-only balance, application, eligible-period and settlement responses, and the account-less applicator's command/replay/recovery receipt contained no account name, ID, balance or movement ID. Account-only history said **Outgoing payment** and contained no salary purpose, subject, advance, application or period. Account-only salary discovery and recovery were denied. Test-only capabilities were not assigned by catalog sync. |
| Lost responses | For each action the fixture discarded the POST response, recovered by actor/key and replayed the same request. One movement and one application; two non-expiring claims. Changed input returned `422`, another actor's recovery `404`. Removing any required grant, relinking to the subject, unlinking or deactivating the actor's employee denied fresh posting, replay and recovery. |

**Validation commands** (Git Bash, beta worktree; no connection strings on the command line):

```sh
git fetch origin main
git merge-base --is-ancestor 883ebe98a02d0daf9290d503a1160feae9978aef origin/main
git switch -c feat/m8-salary-advance origin/main
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export DOTNET_ENVIRONMENT=Testing ASPNETCORE_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off LITHOGRAPH_MIGRATION_TARGET=Testing
dotnet restore backend/Lithograph.slnx --locked-mode --nologo
ef="$HOME/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll"
(cd backend && dotnet build src/Lithograph.Infrastructure --no-restore --nologo)
(cd backend && dotnet exec "$ef" migrations add AddSalaryAdvances --project src/Lithograph.Infrastructure --output-dir Persistence/Migrations --no-build)
dotnet build backend/Lithograph.slnx --no-restore --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~SalaryPayment_PostgresWaitersCompeteAcrossTwoFundedAccounts --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~SalaryPeriodTests --nologo
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~SalaryPeriodTests --nologo --logger 'console;verbosity=detailed'
(cd backend && dotnet exec "$ef" migrations has-pending-model-changes --project src/Lithograph.Infrastructure --no-build)
cp -R '/d/Lithograph ERP Beta/frontend/dist' frontend/dist
dotnet test backend/Lithograph.slnx --nologo
git diff --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

The locked restore succeeded. The initial infrastructure build caught a `User`/`UserAccount` type error; the corrected build and EF generation passed. An intermediate solution build caught a nullable `CommittedResource` access; corrected before running tests. The existing payment-race smoke check passed 1/1; focused salary runs passed **13/13**, including the detailed run after adding the rollback fault and fresh-command denial checks. EF reported no pending model changes. The existing ignored **beta** `frontend/dist` was copied only as an input to the full suite's startup fixture; no frontend work, browser or Rehearsal migration.

The first full run had two failures (355/356 unit, 351/352 integration). `CrossModuleForeignKeys_StayRestrictAndHaveNoNavigations` detected the four new references to Access users and People employees; its explicit inventory was extended without relaxing the restriction or navigation checks. Unchanged `PurchasePrice_CanBeSelectedManually_AndStaysInTheSavedResult` matched its forbidden price substring `9.5` in the timestamp `13:54:49.567685`, not in a price field. Its test and implementation were left unchanged.

**Final results:** the full command passed on rerun: **356 unit + 352 integration = 708**, zero failed or skipped. `git diff --check`, `git diff --cached --check` and `git diff --check origin/main` passed. The last database operation was the guarded fresh-database reset, **1/1 passed**: `lithograph_beta_test` was setup-required, with zero users and only baseline permissions and role grants. No requested check remains unrun.

`D:\Lithograph ERP` was untouched. No real grants, Development migrations, corrections, returns, period close, job allocation, rollout or operational use. Publication is limited to `origin/feat/m8-salary-advance`. No further slice or merge authorized.

**M8 salary-advance policy — synthetic testing only.** Aram approved choices 1–4 in the [owner packet](docs/reviews/m8-salary-advance-decisions.md) at `87b6b08`; A-FIN-88…91 record the decisions. A-FIN-76 is unchanged. Salary-advance issue, application and return remain unimplemented; implementation needs separate authorization. Corrections and real returns remain deferred. Q-25 remains open for individual assignments and remaining grants. This is documentation only: no grants, migrations, database operations or operational use are authorized. No subsequent implementation slice is authorized.

**M8 salary payment UI review fixes — synthetic testing only.** Aram authorized two frontend fixes on `feat/m8-salary-payment-ui` from `d421ce5`. Changes to payment-recording or account-view authority no longer remount the salary draft/approval workflow. An uncertain create or approval stays locked with its original same-user recovery key. Losing payment authority still drops payment drafts, account facts and writable requests, and ignores results arriving under the prior authority. Salary visibility and signed-in user boundaries still apply.

The confirmed receipt matches the outgoing account-history entry by its exact movement ID. Confirmation reads page 1; staff can check one additional page at a time, retry the failed page by GET, or restart the search when no match was found. History pages are separate snapshots and can shift if other entries are posted between reads. A miss or failed read does not undo the confirmed payment. No new API or automatic history scan.

**Visible Chrome evidence:** Chrome `158.0.8127.107` at 1484×925, Vite `127.0.0.1:5174`, Testing API `127.0.0.1:5181`. A scratch fixture used `TestDatabaseGuard.Approve` before starting the API, seeding, and verifying against `lithograph_beta_test`. It refused a nonempty database or pending migrations. It used two approved obligations and 51 synthetic transfers: 50 dated November 20 and one dated November 29. The browser recorded one backdated 150,000 AMD payment for November 28. Page 1 returned 50 unrelated entries; the first page 2 GET was blocked before HTTP. The retry returned `200` and showed **Outgoing payment** on page 2 with the same ID as the receipt, ahead of the November 29 transfer. Chrome counted **one salary-payment POST attempt (`200`)**; the guarded database verified **one committed salary payment, one new outgoing movement**, and allocations of 50,000 and 100,000 AMD. The account had 52 movements including the fixture transfers. The previous explicit-split and excess browser cases were not repeated; permission changes were exercised in frontend regression tests.

- [Page 1 has no match](frontend/evidence/m8/payment-review/01-confirmed-page-one-miss.png) · [Receipt stays visible when page 2 fails](frontend/evidence/m8/payment-review/02-receipt-preserved-page-two-failure.png) · [Exact backdated movement on page 2](frontend/evidence/m8/payment-review/03-exact-backdated-movement-on-page-two.png)

**Validation commands** (Git Bash, isolated beta checkout):

```sh
(cd frontend && CI=1 npm test -- src/app/finance/SalaryWorkspace.test.tsx src/app/finance/SalaryPayment.test.tsx --reporter=dot)
(cd frontend && CI=1 npm test -- --reporter=dot --maxWorkers=4)
(cd frontend && npm run lint && npm run typecheck && npm run build)
git diff --check
git diff --cached --check
```

Focused frontend: **29 passed**. New cases recover lost draft/approval responses after payment grant changes with one submit and one same-key receipt lookup, discard writable payment state on revocation, and exercise exact history matching, page retry, and a no-match result. Lint, typecheck, build and both diff checks passed. The initial full run had 402 passes and one timeout in the unchanged Calculator Designer test “asks before replacing a dirty draft with the published version.” The same command passed on rerun: **403 tests in 50 files**, none skipped. Existing M6 duplicate-key and Vite chunk-size warnings remain.

With Chrome, Vite and the Testing API stopped, the last database operation was the guarded reset: `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo`, with `ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off` and both connection-string overrides unset. **1 passed**, none failed or skipped. `lithograph_beta_test` was left setup-required with zero users and the baseline permission catalog.

No backend source, migrations, real-user grants or new salary workflows. `D:\Lithograph ERP` was not touched. The full backend suite was not rerun. Push only `origin/feat/m8-salary-payment-ui`; stop before merge.

**M8 salary payment staff UI — synthetic testing only.** Aram authorized this frontend slice after the backend landed at `fde778ebd4f9fd622d8b537ad1a50fc80394c71a`. The clean, isolated beta checkout fetched `origin/main`, verified that commit was an ancestor (and the exact fetched tip), and branched `feat/m8-salary-payment-ui` from it. `D:\Lithograph ERP` was not touched. Salary periods reuses period discovery and full employee references, reads approved settlement by employee, and gates the payment form and funding reads separately. The preview is separate from the server receipt; a reviewed explicit split is sent as entered. The page holds one original request for uncertainty, offers identical retry only after a receipt `404`, and keeps only the same user's read-only recovery key after denial. After confirmation, refreshing dues, balance and history does not repeat the write. Existing APIs only: [Finance §§27–27.1](docs/spec/modules/finance.md#27-manual-salary-draft-and-approval), A-FIN-16 and A-FIN-84…87.

**Visible Chrome evidence:** Chrome `158.0.8127.107`, 1484×925 viewport, Vite at `127.0.0.1:5174`, Testing API at `127.0.0.1:5181`. A scratch fixture called `TestDatabaseGuard.Approve` before setup, API start or verification, checked that the database was empty and current, and used only `lithograph_beta_test`. It created six directly approved salary obligations, two AMD accounts opened at 300,000 AMD each, and synthetic identities. The browser recorder had salary view, account view and payment recording, but no prepare or approval grants. No salary advance was used.

| Independent case | Chrome and guarded database result |
|---|---|
| 150,000 AMD, oldest first | Allocated **50,000 + 100,000**; remaining **0 + 100,000**. One outgoing movement; 150,000 AMD cash balance. |
| 150,000 AMD, reviewed explicit split | Allocated **30,000 + 120,000**; remaining **20,000 + 80,000**. One outgoing movement; 150,000 AMD bank balance. |
| 260,000 AMD against 250,000 due | Review blocked; **zero POST attempts** for this case. No payment or partial allocation; the original **50,000 + 200,000** remains due. |

Chrome counted **3 salary-payment POST attempts**, separate from fixture setup: one blocked before HTTP, one byte-identical same-key retry that reached the API (`200`) with the response withheld from the UI, and one explicit-split POST that reached the API (`200`). The oldest-first receipt GETs returned `404` before retry and `200` after it. The first post-confirmation history read was intentionally blocked; the receipt stayed visible, and the read-only retry refreshed all figures with no extra POST. The guarded database read found **2 committed payments, 2 outgoing account movements, and 4 allocations** against the six unchanged obligations. Cash & Bank showed **Outgoing payment**, with no employee, salary purpose or allocation on the history entry. Permission denials and user switching were exercised in frontend tests, not by mutating grants in Chrome.

- [Same-name employee discovery](frontend/evidence/m8/payment/01-same-name-discovery.png) · [Oldest-first review](frontend/evidence/m8/payment/02-oldest-first-review.png) · [Identical retry after receipt 404](frontend/evidence/m8/payment/03-explicit-retry-after-404.png) · [Recovered receipt with failed refresh](frontend/evidence/m8/payment/04-recovered-receipt-refresh-failed.png)
- [Oldest-first confirmation](frontend/evidence/m8/payment/05-oldest-first-confirmation.png) · [Explicit split confirmation](frontend/evidence/m8/payment/06-explicit-split-confirmation.png) · [Excess blocked](frontend/evidence/m8/payment/07-excess-stopped.png) · [Generic cash account history](frontend/evidence/m8/payment/08-generic-cash-account-history.png)

**Validation commands** (Git Bash, isolated beta checkout):

```sh
git fetch origin main
git merge-base --is-ancestor fde778ebd4f9fd622d8b537ad1a50fc80394c71a origin/main
git switch --no-track -c feat/m8-salary-payment-ui origin/main
MSBUILDTERMINALLOGGER=off dotnet restore backend/Lithograph.slnx --locked-mode --nologo
MSBUILDTERMINALLOGGER=off dotnet build backend/Lithograph.slnx --no-restore --nologo
(cd frontend && npm ci --no-audit --no-fund)
(cd frontend && CI=1 npm test -- src/app/finance/SalaryWorkspace.test.tsx src/app/finance/SalaryPayment.test.tsx --reporter=dot)
(cd frontend && CI=1 npm test -- --reporter=dot --maxWorkers=4)
(cd frontend && npm run typecheck && npm run lint && npm run build)
git diff --check
git diff --cached --check
```

Focused frontend: **21 passed**. Full frontend: **395 passed in 50 files**, none skipped. Typecheck, lint, build and both diff checks passed. Existing M6 duplicate-key and Vite chunk-size warnings remain. The initial typecheck caught a Material UI `gap` prop that needed to move to `sx`. Scratch fixture setup needed the application's migration-history configuration and a temporary image storage path; Chrome harness startup needed the Windows executable path and a required field label fix. No payment was attempted in those preliminary runs.

With Chrome, Vite and the Testing API stopped, the last database operation was the guarded reset: `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo`, with `ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off` and both connection-string overrides unset. **1 passed, none failed or skipped**. `lithograph_beta_test` was left setup-required, with zero users and only baseline permissions.

No backend source, migration, real-user grant, salary advance, close, correction, return, job allocation or operational use. The full backend suite was not rerun. Publication target: `origin/feat/m8-salary-payment-ui` only; stop before merge. No subsequent slice is authorized.

**M8 salary payment backend/API — synthetic testing only.** Aram separately authorized the API, migration and P-18 tests after the [decision packet](docs/reviews/m8-salary-payment-decisions.md) and A-FIN-84…87. The earlier authorization was policy-only. [Finance §27.1](docs/spec/modules/finance.md#271-recording-an-already-made-salary-payment) documents the request, receipt, settlement and recovery reads, account-history projection, and `20261130170510_AddSalaryPayments`. Test obligations are approved directly for 50,000 and 200,000 AMD; no salary advance is assumed. No named-user or existing-role grant, UI or browser work, Development/Rehearsal migration, or operational use. Q-25 assignments remain open. No subsequent slice or merge authorized.

**Acceptance evidence** (`SalaryPeriodTests.Payments.cs`, signed-in HTTP clients and guarded PostgreSQL):

| Independent case | Result checked |
|---|---|
| Pay 150,000 AMD, oldest first | Allocated **50,000 + 100,000**; remaining **0 + 100,000**. One outgoing 150,000 movement, two allocations, one permanent claim. Approved amounts unchanged. |
| Pay 150,000 AMD, explicit split | Allocated **30,000 + 120,000**; remaining **20,000 + 80,000**. Same one-movement invariant. |
| Attempt 260,000 AMD against 250,000 due | Sufficient cash but insufficient salary due. Entire entry rejected; no partial allocation, salary movement or claim. |
| Historical funds and rollback | 250,000 funded on Nov 20 cannot cover a Nov 19 payment. The balance check after flush and a separate forced allocation constraint failure leave no salary posting/claim. After retry on Nov 28, a transfer of 100,001 is denied and 100,000 succeeds, leaving zero. |
| Competing payments | Two signed-in recorders, two independently funded accounts, same 200,000 obligation. Both 150,000 commands wait at PostgreSQL advisory locks before release. One `200`, one `400`; one payment, allocation, movement and claim; **50,000 left due**. |
| Privacy and recovery | Salary-only raw settlement includes payment amount/date, allocations and due, not account facts. Account-only history says **Outgoing payment**; discovery and recovery return the same raw `403` for present and absent records. Discarding the POST receipt, recovering and replaying the key does not post again. A changed split is `422`. Removing any required grant, unlinking, deactivating the recorder identity or relinking to the paid employee denies replay and recovery. Another authorized actor cannot recover the original recorder's key. |

**Reproducible commands** (Git Bash, isolated beta worktree, no connection strings on the command line):

```sh
git fetch origin main
git merge-base --is-ancestor a27058c8407dff9b391283aaf693c4f40af494a6 origin/main
git switch -c feat/m8-salary-payment origin/main
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export DOTNET_ENVIRONMENT=Testing ASPNETCORE_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off LITHOGRAPH_MIGRATION_TARGET=Testing
dotnet restore backend/Lithograph.slnx --locked-mode --nologo
ef="$HOME/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll"
(cd backend && dotnet build src/Lithograph.Infrastructure --no-restore --nologo)
(cd backend && dotnet exec "$ef" migrations add AddSalaryPayments --project src/Lithograph.Infrastructure --output-dir Persistence/Migrations --no-build)
dotnet build backend/Lithograph.slnx --no-restore --nologo
cp -R '/d/Lithograph ERP Beta/frontend/dist' frontend/dist
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~SalaryPeriodTests --nologo
dotnet test backend/Lithograph.slnx --nologo
(cd backend && dotnet exec "$ef" migrations has-pending-model-changes --project src/Lithograph.Infrastructure --no-build)
git diff --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

The fetched base was exactly `a27058c8407dff9b391283aaf693c4f40af494a6`. The `dotnet ef --version` shim was unavailable; migration generation and model validation used the pinned 10.0.12 assembly directly. Both builds succeeded. The first focused run failed during fixture setup (`0A000`): the explicit reset inventory did not yet include the new referencing tables. The corrected inventory clears the salary tables and allocation epochs before movements and employees; the focused rerun passed 9/9. The existing ignored beta `frontend/dist` was copied only for the full suite's rehearsal startup-validation fixture, without building or changing the frontend. Database tests use the separate Testing setting and P-18 guard for exactly `lithograph_beta_test`.

**Final results:** 9/9 focused salary tests passed. `dotnet test backend/Lithograph.slnx --nologo` passed **356 unit + 348 integration = 704 tests**, none failed or skipped. EF reported no pending model changes. `git diff --check` and `git diff --cached --check` passed. The P-18 fresh-database reset was the last database check: 1/1 passed, setup required and zero users. No requested check remains unrun. Publication target: `origin/feat/m8-salary-payment` only; stop before merge.

**M8 salary UI review fixes — synthetic testing only.** After a create or approval receipt returns `403`, the page discards salary facts and the request body, but keeps the original command kind and key in memory for the same user. **Check original receipt** sends a GET only. Another denial or a subsequent `404` cannot re-enable resubmission. The key survives a same-user permission refresh while the page remains mounted; leaving the page or switching accounts drops it. This uses the existing actor-scoped Finance §27 recovery API.

The employee picker, selected employee, period results, edit form, and approval detail show the same full **Employee reference** from the salary API. It is not a truncated ID, login identifier, or search-position label. This distinguishes employees with identical names even when their reference prefixes and suffixes match.

**Visible Chrome verification** (158.0.8127.88, 1484×925): Vite `127.0.0.1:5174`, API `127.0.0.1:5181`, synthetic identities only. The scratch fixture used `TestDatabaseGuard.Approve` against `lithograph_beta_test` before starting the Testing API, changing synthetic grants, or reading the outcome. For both one create and one approval, Chrome discarded the committed POST's `200` response. The fixture revoked the respective action grant, producing a real same-key recovery `403`. The page displayed no salary facts or POST control. Restoring the grant for the same signed-in user let the same-key GET recover the receipt (`200`). No extra POST occurred. The database contained two periods for two same-name employees, one 300,000 AMD obligation for the selected employee, and zero cash movements.

- Create: [denied receipt](frontend/evidence/m8/review/03-create-receipt-forbidden.png) · [recovered receipt](frontend/evidence/m8/review/04-create-receipt-recovered.png)
- Approval: [denied receipt](frontend/evidence/m8/review/08-approval-receipt-forbidden.png) · [recovered receipt](frontend/evidence/m8/review/09-approval-receipt-recovered.png)
- Same-name references: [picker](frontend/evidence/m8/review/01-same-name-picker.png) · [selection](frontend/evidence/m8/review/02-selected-reference.png) · [edit](frontend/evidence/m8/review/05-edit-reference.png) · [period results](frontend/evidence/m8/review/06-same-name-period-results.png) · [approval review](frontend/evidence/m8/review/07-approval-review-reference.png)

**Review validation commands** (from `frontend`): `CI=1 npm test -- src/app/finance/SalaryWorkspace.test.tsx --reporter=dot`; `CI=1 npm test -- --reporter=dot --maxWorkers=4`; `npm run typecheck`; `npm run lint`; `npm run build`. The initial focused run passed eight cases and failed the new same-name test because it clicked Edit before the mocked detail resolved; the test now waits for the edit control. No backend, schema, policy, or real-user grant changes. Stop before merge.

Final review checks: 9 focused tests and 383 full-suite tests in 49 files passed, none skipped. Lint, typecheck, build, `git diff --check`, and `git diff --cached --check` passed. Existing duplicate-key and Vite chunk-size warnings remain. With Chrome, Vite and the Testing API stopped, both connection-string overrides unset, and `ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off`, the last database operation was `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo`: 1 passed, none failed or skipped; setup required, zero users. The full backend suite was not rerun.

**M8 manual salary draft and approval UI — synthetic testing only.** Landed through `55ad4b3`. The **Salary periods** workspace uses the existing [Finance §27 APIs](docs/spec/modules/finance.md#27-manual-salary-draft-and-approval); it does not require Cash & Bank, People or Director authority. Viewers can find and open a period. Preparers can select an active employee and save a draft. A separate approver can open the same period independently, review the server's values and attest to the displayed version. A stale review requires a fresh read and another attestation. Approved records have no edit/approval controls.

An uncertain create or approval freezes new submissions and holds the request in page memory. A receipt check either confirms it without another POST or permits an explicit identical retry after `404`; denial clears salary data and removes retry. A confirmed record and an uncertain edit refresh by reads, not by repeating writes. Saving creates no obligation; approving creates one obligation, not a payment (A-FIN-16, A-FIN-79…83).

**Visible Chrome evidence:** Chrome 158.0.8127.88 at 1484×925, Vite `127.0.0.1:5174`, Testing API `127.0.0.1:5181`. A temporary fixture called the existing `TestDatabaseGuard.Approve` with the separate test setting, refused nonempty fixtures, and created only test identities and grants. No salary period was preloaded. The preparer found Nareh, entered the six inputs and saved the October 2026 draft (one create POST, HTTP 200). The separately signed-in approver, with view and approve but not prepare, found it by name and month and checked version 1 showing server net **300,000 AMD**.

- [Preparer's saved draft](frontend/evidence/m8/salary/01-preparer-saved-draft.png) · [Approver's reviewed draft](frontend/evidence/m8/salary/02-approver-reviewed-draft.png)
- [Explicit retry after recovery 404](frontend/evidence/m8/salary/03-approval-retry-after-404.png) · [Recovered approved record](frontend/evidence/m8/salary/04-approved-record.png)

Browser instrumentation dropped **approval POST attempt 1** before HTTP. Recovery returned `404`. **Attempt 2** used the identical body and key, reached the API and got `200`, which the browser instrumentation withheld from the UI. Recovery then returned `200`; the confirmed record refreshed without a third POST. The guarded database read found **one period, one 300,000 AMD obligation, a verified approver linked to a different employee, and zero account movements**. Chrome, Vite and the API were stopped before the final database reset.

**Validation commands** (Git Bash, isolated beta checkout): `git fetch origin main`, `git merge-base --is-ancestor 419b4f4 origin/main`, and `git switch -c feat/m8-salary-draft-approval-ui origin/main` succeeded. From `frontend`:

```sh
npm ci --no-audit --no-fund
CI=1 npm test -- src/app/finance/SalaryWorkspace.test.tsx --reporter=dot
CI=1 npm test -- --reporter=dot
CI=1 npm test -- --reporter=dot --maxWorkers=4
npm run typecheck
npm run lint
npm run build
LITHOGRAPH_API_PROXY=http://127.0.0.1:5181 npm run dev -- --host 127.0.0.1 --port 5174
```

The focused tests passed 7/7, including role gating and access loss, dropped create, stale approval review, committed approval with lost response, forbidden recovery, and uncertain edit. Typecheck, lint and build passed; the initial typecheck caught MUI styling props that needed to move to `sx`. Existing Vite bundle-size and M6 duplicate-key warnings remain. The first full run ran alongside compilation and timed out in four unchanged tests (two Calculator Designer, one Cash & Bank and one Order Details case). The full rerun with four workers passed all 381 tests in 49 files, none skipped.

`git diff --check` and `git diff --cached --check` passed. With both connection-string overrides unset and `ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off`, the last database operation was `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo`: 1 passed, none failed or skipped. `lithograph_beta_test` was left setup-required with zero users and only the baseline permission catalog.

No backend, schema, migration, permission-policy, real-user grant or M7 changes; no payments, advances, close, corrections, job allocation or operational use. No backend suite rerun. Stop before merge; no subsequent slice is authorized.

**M8 read-only salary lookup API — synthetic testing only.** Based on `f581287`, this slice adds the [two paged lookups in Finance §27](docs/spec/modules/finance.md#27-manual-salary-draft-and-approval). Draft preparers can find an active employee by name. Salary viewers, including a separate approver without preparation rights, can find an active employee's period by name and month, then open the existing detail endpoint. The lookups use the current salary access check; neither queries nor returns salary amounts, component values, login links or M7 balances. No change to salary commands, grants, schema or migrations. No UI or browser run.

**Lookup checks** (`SalaryPeriodTests.Lookups.cs`): separate signed-in synthetic clients use the picker and period results, not a known employee ID or the creator's recovery key, to create and open Nareh's 300000 AMD draft. The tests check the exact JSON item fields, draft/approved status, inactive exclusion, current authority after revocation, and identical raw `403` bodies for matching and absent names. A second case pages through 51 same-name employees and their periods, including literal wildcard search, empty pages and invalid filters.

**Commands** (Git Bash, isolated beta checkout): `git fetch origin main`; `git merge-base --is-ancestor f581287d329b78b0fddc13be98b8fa16a5ab65ba origin/main`; `git switch -c feat/m8-salary-lookups origin/main` — succeeded. Database checks use the P-18 fixture against `lithograph_beta_test` only.

```sh
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~SalaryPeriodTests --nologo
dotnet test backend/Lithograph.slnx --nologo
git diff --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

**Lookup results:** focused salary tests 5/5 passed; full backend suite 356 unit + 344 integration = 700 passed, none failed or skipped. `git diff --check` and `git diff --cached --check` were clean. The guarded fresh-database reset ran as the last database check: 1/1 passed, setup required and zero users. The initial focused run stopped at compilation (`CS8620` in a test's JSON tuple assertion); the corrected assertion passed on rerun. No requested check remains unrun.

**Previous slice — M8 salary draft and approval backend/API, synthetic testing only.** Authorized at `3c6f735` under A-FIN-14/16 and A-FIN-79…83. The [API and persistence contract](docs/spec/modules/finance.md#27-manual-salary-draft-and-approval) covers the manual employee-month draft and one reviewed approval. New migration: `20261130070717_AddSalaryDraftApproval`. The only catalog rows or grants for these capabilities were created by guarded test code. No UI, payments, advances, period close, corrections, job allocation, statutory payroll, reports/exports or operational use. No Development or Rehearsal migration.

**Evidence.** `SalaryPeriodTests` uses signed-in HTTP clients and P-18-guarded PostgreSQL. Nareh's components are `250000 + 2.5 × 8000 + 25000 + 10000 − 5000 = 300000` AMD. Before approval there is one draft and no salary obligation. After approval by a linked, different employee, replay and recovery refer to the same approval; the database has one 300000 AMD obligation, zero movements, and unchanged (empty) M7 advances and reimbursements. Removing approval authority, removing the login link or relinking to Nareh denies approval/recovery. The permission matrix exercises raw forbidden responses, including existing versus unknown IDs.

The race test holds the employee lock until both API requests are waiting in PostgreSQL (`pg_locks`). Concurrent employee-month creates, approvals by two different linked employees, and edit versus approval each yield one success and one conflict. A direct duplicate insert violates the unique index. In the stale-review test an edit changes 300000 to 310000 AMD; approval of the original version posts neither. Forcing the subsequent obligation insert to fail rolls back the period version and idempotency claim. Retrying the freshly reviewed version posts 310000 once. Direct mutations of the sealed inputs or obligation are rejected.

**Validation commands** (Git Bash, isolated beta checkout). Source: `git fetch origin main`, `git merge-base --is-ancestor 3c6f735 origin/main`, `git merge-base --is-ancestor ce23aac origin/main`, `git switch -c feat/m8-salary-draft-approval origin/main` — succeeded. All database tests used the integration test secret through the existing guard, not a connection string supplied on the command line.

```sh
unset ConnectionStrings__Lithograph ConnectionStrings__LithographTest
export DOTNET_ENVIRONMENT=Testing ASPNETCORE_ENVIRONMENT=Testing MSBUILDTERMINALLOGGER=off
export LITHOGRAPH_MIGRATION_TARGET=Testing
dotnet restore backend/Lithograph.slnx --locked-mode --nologo
(cd backend && dotnet build Lithograph.slnx --no-restore --nologo)
ef="$HOME/.nuget/packages/dotnet-ef/10.0.12/tools/net8.0/any/dotnet-ef.dll"
(cd backend && dotnet exec "$ef" migrations add AddSalaryDraftApproval --project src/Lithograph.Infrastructure --output-dir Persistence/Migrations --no-build)
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~SalaryPeriodTests --nologo
dotnet test backend/Lithograph.slnx --nologo
(cd backend && dotnet exec "$ef" migrations has-pending-model-changes --project src/Lithograph.Infrastructure --no-build)
git diff --check
dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo
```

**Final results:** focused salary tests 3/3; full solution 356 unit + 342 integration = 698 passed, none failed or skipped. EF found no pending model changes. `git diff --check` and `git diff --cached --check` were clean. The guarded fresh-database reset ran as the last database check: 1/1 passed, `lithograph_beta_test` setup required, zero users, baseline permission catalog only.

**Initial failures.** `dotnet ef --version` had no command shim. Invoking the pinned tool directly first encountered missing restore assets (`NETSDK1004`). Locked restore succeeded; a build then identified conflicting LINQ variable names. After fixing those, build and migration generation succeeded. The first full test run had two failures: the cross-module FK inventory lacked the three new restricted, navigation-free salary references; the existing rehearsal startup-validation test stopped at missing `frontend/dist` before its expected config error. The inventory was updated. For the latter, `cp -R '/d/Lithograph ERP Beta/frontend/dist' frontend/dist` supplied the existing ignored beta build to this isolated checkout; no UI source change, package install, UI build or browser run.

**Boundary for later decisions.** For example, a base of 300000 AMD plus 0.5 hours at 1001 AMD gives 300500.5 AMD. The API rejects it without writing. Accepting it would require Aram to choose a rounding rule; no such rule is presumed. Job pay is an additive manual amount here. A replacement arrangement specifying which pay it replaces needs its own explicit treatment; do not infer one.

**M8 / Q-25 owner decisions — documentation only.** Aram approved choices 1, 2, 4 and 5 in the [salary draft and approval packet](docs/reviews/m8-salary-draft-approval-decisions.md) at `7d0adc4`, and amended choice 3: a preparer may approve another employee's salary, never their own, and approval is blocked if the approver's employee identity cannot be verified (A-FIN-79…83). Q-25 remains open for assignments and other grants. The decision record itself granted no permissions and changed no code or database.

**M8 / Q-19 owner decisions — documentation only.** Aram chose option 1(a) in the [manual salary period packet](docs/reviews/m8-salary-period-decisions.md) at `575e05a` and approved decisions 2–4 as recommended (A-FIN-75…78). Job allocation is deferred; Q-19 remains open for its future cost basis and policy. That packet did not authorize implementation or change code, UI, permissions, migrations or databases.

**30 November 2026 — M7 reimbursement payout correction UI review fixes (synthetic testing only).** After an uncertain correction POST, a recovery 404 now says no receipt was found yet and offers **Check again** and **Retry same correction**. Edits and fresh submission stay locked. The explicit retry sends the held payload and original key. A forbidden recovery removes the retry option, and a confirmed receipt can only refresh figures through reads. The recorder notice now separates routine recording from an eligible Director correcting a bookkeeping mistake and states that money an employee actually returns is not a correction (A-FIN-70…74).

**Browser evidence:** visible Chrome `158.0.8127.88`, 1484×925 viewport, Vite `127.0.0.1:5174`, Testing API `127.0.0.1:5181`, and `TestDatabaseGuard`-approved `lithograph_beta_test`. Chrome blocked only the first correction POST before it reached the API. The same-key recovery GET reached the API and returned 404; the locked draft offered both actions ([retry state](frontend/evidence/m7/correction/06-no-receipt-explicit-retry.png)). After removing interception, clicking **Retry same correction** sent byte-identical JSON with the same key and returned 200. The [receipt](frontend/evidence/m7/correction/07-confirmed-after-explicit-retry.png) showed 4,000 AMD paid on `2026-11-28` and 6,000 AMD remaining on the 10,000 AMD approval. Chrome counted **2 correction POST attempts and 0 new payout POSTs**, excluding fixture setup. Guarded database counts showed **0 → 1 committed corrections** and **1 → 1 original payouts** between the 404 and the receipt. The first harness launch needed a Chrome path fix; the successful browser run captured and verified both states before the harness reported a debugger-close bookkeeping error. Chrome and both hosts were stopped. The previously evidenced failed-refresh browser scenario was not repeated.

- `CI=1 npx vitest run src/app/finance/ReimbursementPayoutCorrection.test.tsx src/app/finance/ReimbursementPayoutStaff.test.tsx src/app/finance/CashBankPage.test.tsx src/app/work/CustomerRefundCorrectionPanel.test.tsx --reporter=dot` from `frontend` — 47 passed in 4 files. The new case verifies two client attempts with identical payload and key, one mocked commit, and zero payout POSTs. The complementary case still recovers a committed correction without another POST and checks that a forbidden lookup removes retry.
- `CI=1 npm test -- --reporter=dot` — 374 passed in 48 files. `npm run lint`, `npm run typecheck`, and `npm run build` passed. Existing M6 React duplicate-key and Vite bundle-size warnings remain.
- Post-browser reset from `backend`, with `ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing` and both connection-string overrides unset: `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` — 1 passed, 0 failed or skipped. `lithograph_beta_test` is setup-required with zero users.

No backend, permission, migration, M8, or real-return changes. Full backend suite not rerun. Stop at feature-branch review; no merge or subsequent slice.

**30 November 2026 — M7 Director reimbursement payout correction UI (synthetic testing only).** The feature branch started from `origin/main` at `2210a3c`. Cash & Bank → Employees can now look up an approval by employee name, including fully paid approvals, and select its current payout entry. The UI follows A-FIN-70…74 and uses the existing [Finance §§25–26 APIs](docs/spec/modules/finance.md#26-correct-an-already-made-reimbursement-payout--backendapi-only). The routine recorder grant does not open the correction form. Void and replacement are ledger corrections, not another payment or a way to record cash actually returned by an employee. A stale tip clears the draft instead of applying it to the newer record. An uncertain or forbidden POST retains the original payload and key, and recovery checks that key and verifies the returned receipt. After confirmation, the page refreshes the reimbursement, account balances, and account history; a failed refresh keeps the receipt and allows only a read-only retry of the correction refresh.

Browser evidence: visible local Chrome `158.0.8127.88`, 1484×955 viewport, temporary profile, Vite `127.0.0.1:5174`, Testing API `127.0.0.1:5181`; the API was launched only after `TestDatabaseGuard` approved the separate `lithograph_beta_test` setting. A synthetic 10,000 AMD reimbursement had 6,000 AMD recorded when only 4,000 AMD was paid. After replacing the same Desk cash entry on the same business date (`2026-11-28`), the visible cash balance rose from 24,000 to 26,000 AMD and the remaining due from 4,000 to 6,000 AMD. The confirmed correction POST returned 200. The browser blocked the first post-commit account-list GET; the receipt stayed visible and the read-only retry refreshed the UI without a reload. Account history showed one effective outgoing payout for 4,000 AMD at sequence 2, replacing the prior 6,000 AMD line. Chrome network events counted **one correction POST and zero payout POSTs** during correction and refresh, excluding the synthetic fixture setup.

- Desk cash and history: [before](frontend/evidence/m7/correction/01-desk-cash-before.png) · [after](frontend/evidence/m7/correction/05-desk-cash-after.png)
- Reimbursement and current payout: [before](frontend/evidence/m7/correction/02-reimbursement-before.png) · [after](frontend/evidence/m7/correction/04-reimbursement-after.png)
- [Confirmed receipt with failed refresh and read-only retry](frontend/evidence/m7/correction/03-confirmed-receipt-refresh-failed.png)

Frontend verification from `frontend`:

- `CI=1 npx vitest run src/app/finance/ReimbursementPayoutCorrection.test.tsx src/app/finance/ReimbursementPayoutStaff.test.tsx src/app/finance/CashBankPage.test.tsx src/app/work/CustomerRefundCorrectionPanel.test.tsx --reporter=dot` — 46 passed in 4 files. The 11 new cases cover the permission boundary, fully paid selection and void, replacement validation, stale tips before and during submit, same-key recovery after a lost or forbidden response, and balance/history refresh failures.
- `CI=1 npm test -- --reporter=dot` — final rerun: 373 passed in 48 files. An earlier run timed out in the unchanged `CalculatorDesignerPage.test.tsx` case “sends a new table and its columns with local parent ids”; it passed on rerun. The existing M6 tests emitted React duplicate-key warnings.
- `npm run lint`, `npm run typecheck`, `npm run build` — all passed on the final code. An earlier lint run caught an unused test parameter; earlier test runs caught the stale Cash & Bank notice assertion and timed out under concurrent validation. The final build emitted the existing Vite chunk-size warning.

Chrome, Vite and the Testing API were stopped before the final guarded reset. From `backend`, with both connection-string environment overrides unset and `ASPNETCORE_ENVIRONMENT=Testing DOTNET_ENVIRONMENT=Testing`: `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` — 1 passed, 0 failed or skipped; `lithograph_beta_test` is setup-required with zero users. The full backend suite was not rerun. No backend, migration, permission, or business-rule changes; no Development or Rehearsal data, employee returns, payroll, or M8 work. Stop at feature-branch review; no subsequent slice or operational use authorized.

**30 November 2026 — M7 payout correction review fixes (backend only).** All 13 posting-validation call sites now use `FinanceLedger.Entries`, the same effective-history calculation as account reads. A proposed posting changes only its own rows in the loaded snapshot; reimbursement payout roots and correction chains stay in the balance walk. Additive migration `20261129231202_RequireReimbursementPayoutCorrectionPurpose` pairs the movement's correction ID with its purpose in both directions, without replacing the existing parent or leg constraints. Applied migrations and A-FIN-70–74 are unchanged.

Verification from the repository root with Testing selected, both connection-string overrides unset, and PostgreSQL guarded to `lithograph_beta_test`:
- `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~PayoutHistory_ --nologo` — 3 passed, 0 failed or skipped. Both a 4,000 AMD original payout and a 6,000 → 4,000 AMD replacement leave 26,000 AMD cash. A 1,000 AMD transfer commits and leaves 25,000; a 25,001 AMD transfer returns the normal source-account balance error without another transfer, movement, or idempotency claim. An expense advance can then use the remaining 25,000. A direct transfer-leg insert carrying an existing payout correction ID fails PostgreSQL check `finance_movements_reimbursement_payout_correction_ck` (`23514`).
- `dotnet test backend/Lithograph.slnx --nologo` — final run: 695 passed, 0 failed, 0 skipped. Initial run: 694 passed, 1 failed (`StartupConfigurationTests.RehearsalDevelopmentDatabase_PreventsStartup_WithoutEchoingThePassword` stopped at missing `frontend/dist`). The rerun used the existing ignored built assets from the beta checkout; no UI build or browser run.
- `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` — 1 passed after each full run; final state is setup-required with zero users.
- EF `migrations has-pending-model-changes --project src/Lithograph.Infrastructure --no-build` from `backend` (pinned `dotnet-ef` 10.0.12, Testing target) — no pending changes. `git diff --check` against the feature base is clean, including the EOF fix in `docs/spec/modules/finance.md`.

Stop for review before merge. No Development or Rehearsal migration, real employee returns, or M8 work.

**30 November 2026 — M7 employee reimbursement payout correction backend/API.** Proposals P1–P5 in the [reviewed packet](docs/reviews/employee-reimbursement-payout-corrections.md) at `78278a7` are approved with the A-FIN-32 ordering clarification for synthetic testing backend/API only (A-FIN-70…74). Real money returned by an employee is deferred (P6). An active Director holding `finance.view_accounts` and `finance.view_employee_money` may void or replace the current tip of an already-recorded reimbursement payout on the same approved reimbursement. `finance.record_reimbursement_payouts` is neither sufficient nor required. The correction appends non-economic offset and replacement legs, mandating a 1–500 char reason and the unchecked recording-mistake confirmation statement. Replacement amount cannot exceed the approved reimbursement when the current tip is excluded. Replaying the original payout key returns the original receipt and cannot revive or recreate a voided/replaced payout. New migration: `20261129223322_AddReimbursementPayoutCorrections`. [Finance §26](docs/spec/modules/finance.md#26-correct-an-already-made-reimbursement-payout--backendapi-only) gives the correction API contract. No UI, M8, or operational-use declaration. Stop for owner review.

Verified from `backend` with Testing selected, both connection-string environment overrides unset, and database tests guarded to `lithograph_beta_test`:
- `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~PersonalContributionTests --nologo` — 17 passed. Covers concrete example (10,000 AMD owed, 4,000 AMD paid, staff recorded 6,000 AMD -> replaced with 4,000 AMD cash, restoring cash from 24,000 to 26,000 AMD, paid from 6,000 to 4,000 AMD, and remaining from 4,000 to 6,000 AMD, with economic sequence preserved); voiding mistaken payouts and reopening due; moving payment from cash to bank; over-remaining and reimbursementId mutation rejections; Director and permission boundary enforcement (non-Director recorder gets 403); and rollback on fault before commit with idempotent recovery on lost response.
- `dotnet test backend/Lithograph.slnx --nologo` — 356 unit and 336 integration passed.
- `dotnet test backend/tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` — 1 passed after the full suite. Test database reset to setup-required, zero users.

**29 November 2026 — M7 employee reimbursement payout staff UI.** The staff interface for recording an already-paid reimbursement is implemented for synthetic testing only (A-FIN-66…69). Cash & Bank → Employees offers “Record reimbursement already paid” to users holding `finance.record_reimbursement_payouts`, `finance.view_employee_money`, and `finance.view_accounts`. Director membership and purchase access are not required. Staff search active employees by name and choose an outstanding reimbursement showing its reference, approval date, and approved/paid/remaining amounts. The selected reimbursement's remaining due is displayed and is not replaced by the employee's aggregate balance. Staff choose an eligible AMD account, enter a positive whole AMD amount and business date, and submit. The server-confirmed receipt displays amount paid, business date, employee, approved amount, total paid, remaining due on that reimbursement, and reference ID.

Recovery and error handling:
- A payout POST that returns 403 retains the exact request and original idempotency key, keeping fresh submissions and edits locked; once authority returns, the committed receipt is recovered via check without another POST.
- An uncertain POST followed by recovery 404 reports “No receipt was found yet. Check again or retry the same request.” (a lookup miss is not proof the original request failed) and offers an explicit retry of the identical payload with the original key, while keeping edits and fresh-key submissions blocked until resolved.
- `CashBankPage.load()` makes account-list refresh failures observable to the payout form without breaking ordinary account searches or creating unhandled rejections. After either recording or recovering a confirmed payout, the receipt is preserved and only a read-only refresh is offered until both reimbursement choices and account balances refresh successfully. The refresh action never sends a POST.
- After a confirmed or recovered payout, Cash & Bank balances and account history refresh automatically. Switching to Accounts without reloading the page shows the reduced balance and the new outgoing movement, while the Employees tab shows the reduced reimbursement due.
- No backend, migration, business-rule, permission, correction, payroll, M8, or operational-use changes.

Evidence:
- Frontend checks: `npm run lint` exited 0; `npm run typecheck` exited 0; `npm test` passed 362 tests in 47 files, 0 failed; `npm run build` exited 0.
- Component cases in `src/app/finance/ReimbursementPayoutStaff.test.tsx`: 9 passed, covering: recording 4,000 AMD from 10,000 AMD due leaving 6,000 AMD remaining; rejecting a subsequent 7,000 AMD attempt without showing it as paid; distinguishing two approvals for one employee without aggregate netting; missing permissions; 403 response retaining request and key without unlocking fresh submission and recovering once authority returns; recovery 404 (“No receipt was found yet. Check again or retry the same request.”) offering explicit retry with identical payload and original key while blocking edits; lost-response recovery restoring receipt with original key without second POST; refresh failure after commit preserving receipt without re-posting; CashBankPage tab integration (30,000 AMD cash and 10,000 AMD due -> record 4,000 -> Accounts shows 26,000 AMD and 1 outgoing movement while reimbursement shows 6,000 AMD due without page reload); and CashBankPage integration regression (starting at 30,000 AMD cash and 10,000 AMD due, confirming 4,000 AMD, letting choices refresh while post-commit account-list GET fails, asserting receipt shows 4,000 AMD paid and 6,000 AMD due with new payout submission blocked, restoring GET and clicking Refresh payout figures, asserting Accounts shows 26,000 AMD and exactly 1 outgoing payout with total payout POST count staying 1).
- Component cases in `src/app/finance/CashBankPage.test.tsx`: 15 passed, including verifying ordinary account search errors are caught without unhandled promise rejections and display the error state.
- Browser check with visible external Chrome 158 (temporary profile, remote debugger on `127.0.0.1:9335`, Vite on `http://127.0.0.1:5174`, Testing API on `http://127.0.0.1:5181` against `lithograph_beta_test` only, not headless or Vitest): signed in as director. Initially, Desk cash opened at 80,000 AMD, 50,000 AMD advance was issued and applied to a 60,000 AMD purchase, and 10,000 AMD personal contribution was confirmed. Desk cash held 30,000 AMD and Nareh Buyer was owed 10,000 AMD approved reimbursement due. On the Accounts tab, Desk cash showed 30,000 AMD. Clicked Employees tab without reload: "Record reimbursement already paid" section appeared. Selected reimbursement (showed remaining 10,000 AMD), selected Desk cash (cash), entered amount 4000, date 2026-11-28, and submitted once. Browser-side request interception allowed the real payout POST and reimbursement-choices GET to succeed, while failing the first post-commit account-list GET (`/api/finance/accounts?page=1&pageSize=50`) without stopping the API or blocking the payout POST. The page kept the confirmed receipt showing amount paid 4,000 AMD, business date 2026-11-28, employee Nareh Buyer, approved 10,000 AMD, total paid 4,000 AMD, remaining due 6,000 AMD, and reference ID, locked form entry, displayed "Payout recorded; current reimbursement figures could not be refreshed.", and offered "Refresh payout figures" (`frontend/evidence/m7/receipt-locked-refresh-available.png`). The GET was restored and "Refresh payout figures" was clicked: choices and account list refreshed, and the alert cleared. Without reloading, switched to Accounts: Desk cash in table and AMD balance summary showed 26,000 AMD. Opened Desk cash details: balance showed 26,000 AMD and history showed `2026-11-28 · Outgoing payment · 4,000 AMD · sequence 2 · balance 26,000 AMD` alongside the opening advance (`frontend/evidence/m7/accounts-refreshed-history.png`). Browser Network log confirmed exactly 1 payout POST across submission and refresh.
- Cleanup: temporary Chrome window, Vite, and Testing API were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed in 3.8 s. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, their backup, and `D:\Lithograph ERP` were untouched.

**29 November 2026 — M7 employee reimbursement payout backend/API.** Choices 1–4 in the [reviewed packet](docs/reviews/employee-reimbursement-payout.md) are approved for synthetic testing only (A-FIN-66…69). The separate recorder grant, per-reimbursement payout, searchable employee-money read and permanent recovery are implemented. [Finance §25](docs/spec/modules/finance.md#25-record-an-already-made-reimbursement-payout--backendapi-only) gives the staff API contract. New migration: `20261129161556_AddReimbursementPayouts`. No UI, correction, payroll or client cash. Stop for owner review; operational use is not declared.

Verified from `backend` with Testing selected, both connection-string environment overrides unset, and database tests guarded to `lithograph_beta_test`:

- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~PersonalContributionTests --nologo` — 11 passed. From cash 30,000 AMD and due 10,000 AMD, a full payout persisted cash 20,000 / due 0; the partial branch persisted 26,000 / 6,000. Each wrote one outgoing; a further 7,000 after the partial wrote none. Purchase cost 60,000 and supplier remaining 0 on both branches. With two approvals, paying the 10,000 left 7,000 / 0 individually and 7,000 total due. Both database isolation races rejected the excess.
- `dotnet test Lithograph.slnx --nologo` — 356 unit and 330 integration passed. The first full run lacked `frontend/dist`, so the existing rehearsal startup-validation test stopped before its expected configuration check. Rerun used the existing ignored built frontend from the reviewed beta checkout; no UI changes.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` — 1 passed after the full suite. Test database reset to setup-required, zero users.

Last updated: 30 November 2026 (M7 reimbursement payout correction backend/API, synthetic testing only). Not production-ready. Q-24 is not answered. Z1 is not complete. Project handoff: `docs/reviews/project-handoff.md`. The review and its dispositions are `docs/reviews/customer-settlement-implementation-review.md`. The supplier-payment review is `docs/reviews/supplier-settlement-foundation-review.md` at `98cfeab`. The approved correction packet is `docs/reviews/supplier-payment-corrections.md`. The rules are A-FIN-30 through A-FIN-35. The supplier-advance packet is `docs/reviews/supplier-advance-foundation.md`. D1 through D4 are approved as A-FIN-36 through A-FIN-39. M5d, including its staff interface, is implemented for synthetic testing. The supplier-refund packet is `docs/reviews/supplier-refund-foundation.md` at `6d11457`. E1 through E4 are approved as A-FIN-40 through A-FIN-43. M5e, including its staff workflow, is implemented for synthetic testing. Decisions 1 through 4 in `docs/reviews/supplier-settlement-card.md` at `e36a5f5` are A-FIN-44 through A-FIN-47. The read-only supplier-settlement card is implemented for synthetic testing. Refunds of direct supplier payments are not started. Choices 1 through 5 in `docs/reviews/customer-cancellation-refunds.md` at `b8b684e` are approved for the decision checkpoint as A-FIN-48 through A-FIN-52. The stored cancellation decision is sealed, and a customer-money receipt shows committed money separately from money still allocated and money still unapplied. The Director decision screen is implemented for synthetic testing. Recording an authorized payout is A-FIN-53, for synthetic testing. The payout cap serializes on one authorization epoch, and a failed refresh of the current payout figures keeps the known authorization. The payout-entry form is implemented for synthetic testing. A forbidden payout POST stays recoverable, and confirming or recovering a decision on the same page reveals the empty form. The payout correction is A-FIN-54 through A-FIN-57, for synthetic testing. The Director correction screen is implemented for synthetic testing. A dedicated workflow for money a customer explicitly returns from a genuine refund is deferred for the beta. The original payout stays, and that return is neither reusable credit nor an increase in the refund due. The later classification, partial versus full treatment, and who may record a linked return stay open. Q-10 is not fully resolved. Example 1 in `docs/reviews/employee-expense-foundation.md` is approved for synthetic testing as A-FIN-58 through A-FIN-62. The first M7 checkpoint is implemented, including the Example 1 staff screens. There is no correction. Example 2 through confirmation is approved for synthetic testing as A-FIN-63 through A-FIN-65. Confirmation and reimbursement approval are one act. The purchase details screen uses that command. Paying the reimbursement, a correction, salary, M8, and employee-held client cash are not included. Q-17 stays open. Q-10 is not resolved.

## Rehearsal profile

Host-only, on `main` after `ab9b6d8`. The environment name is `Rehearsal`. It accepts two pairs and no others: database `lithograph_beta_rehearsal` with `D:\LithographBetaFiles\rehearsal`, and database `lithograph_beta_rehearsal_restore` with `D:\LithographBetaFiles\rehearsal-restore`. Each pair has its own login. Development, Testing, the test reset, Vite, PostgreSQL client rules, and the firewall were not changed. The host serves the built frontend and the API on `https://127.0.0.1:5443` and `https://[::1]:5443`. The browser URL is `https://localhost:5443/`. Commands are in `scripts/rehearsal.ps1` and `docs/reviews/office-rehearsal.md`.

The operator's `Provision -Pair Both` created the Source role, database, directory, and secret, then stopped because `dotnet ef` did not launch the restored `dotnet-ef` 10.0.12 tool. The Restore pair was not created by that command. Source was empty: `platform.__ef_migrations` was absent and the catalog had no user-created objects. The 40 pending migrations were applied with `dotnet exec` of that pinned tool and are current through `20261119025509_AddSupplierPaymentCorrections`. Development and Testing were not migrated. Nothing already created was dropped or regenerated. Provision now requires the pinned tool to launch before its first write, and `Migrate -Pair Source` resumes a partial source without creating or replacing objects. `Provision -Pair Both` still refuses every write when either pair is present. The operator then created Restore with `Provision -Pair Restore`.

The live paired restore has been shown on this host. `ORD-2026-000001`, title `Restore rehearsal — 200 A5 notebooks`, quantity 200, client Rehearsal Print Shop, was restored with its cover. The fresh Restore session downloaded the original PNG, and `Get-FileHash -Algorithm SHA256` matched `1DD63F6DAB40C9039DB24AF3398505A0799AD4944863E2614403691DCBB35882`. At the restore, Source had one order and that same file hash. Source, Restore, and `D:\LithographBetaFiles\rehearsal-backup` were left in place. Start reads the stored database name, login, and password by name; a generic connection builder did not.

Four independent users then ran a second order on this one host, `ORD-2026-000002`. The fixture order, its cover hash, Restore, and the backup were not changed. Four physical computers, LAN HTTPS, remote certificate trust, Q-24, and formal Z1 remain open. The evidence is `docs/reviews/office-rehearsal.md`.

## Current slice

**M6 customer-refund payout. Synthetic testing only. Not production-ready.** Money already paid back is recorded against one sealed cancellation decision (A-FIN-53). One command uses one existing AMD cash or bank account, one positive whole AMD amount, and one explicit business date, and posts one outgoing movement. The funding account may differ from the receipt account. The command does not instruct a bank to send money. The sealed decision is not rewritten. Paying does not release the receipt commitment, create customer credit, change the retained charge, or reopen the work. The work stays Cancelled.

`finance.record_customer_refunds` is delegable. Catalog synchronization grants it to the Director role only. Posting, replay, and recovery also require `finance.view_accounts`, `finance.view_customer_money`, and `work.view_work`. No other existing action permission grants a payout. A delegated recorder can record an already-authorized payout and cannot authorize it or change the amount due. The Director decision read stays restricted to an active Director. The recorder read returns the decision id, the amount originally authorized, the amount paid so far, the amount still to refund, and AMD. It does not return the retained charge, the customer, or the work title.

The existing read-only decision uses the same figures. Zero authorized says “No refund was authorized.” A positive authorization shows the amount authorized, the amount paid back, and the amount still to refund, including after the work is opened again. After a partial or full payout the unpaid sentence is absent. Account history shows the date, the outgoing amount, and “Customer refund”, and does not name the customer or the work.

Migration `20261127213029_AddCustomerRefunds` was added. Applied migrations were not edited. The test host applies it to `lithograph_beta_test` only. Development, both rehearsal pairs, and the backup were not migrated.

Migration `20261127225844_SerializeCustomerRefundCapacity` adds one epoch row per cancellation decision. The capacity trigger updates that row before it sums the payouts for the decision, so the cap holds for two independent transactions and does not depend on the application lock. The sealed decision is not updated. The receipt commitment stays unchanged. Applied migrations were not edited. The test host applies it to `lithograph_beta_test` only.

When recovery finds the recorded decision and the current owner read fails, the panel says “Decision recorded; current payout figures could not be refreshed.” It keeps the known original authorization. It does not show an amount paid back, an amount still to refund, or an unpaid statement. “Refresh the payout figures.” reads the decision again and does not submit it. A permission denial is not shown.

The financial column of a cancelled standalone order or a cancelled project offers “Record customer refund” when the signed-in user has `finance.record_customer_refunds`, `finance.view_accounts`, `finance.view_customer_money`, and `work.view_work`. The form uses the recorder read. It does not use the Director decision read to decide whether it appears. A project child, a missing authorization, a finished authorization, and a caller missing one of those permissions get no payout control and no restricted figures from this panel. Staff choose one existing AMD account and enter a positive whole AMD amount and a business date. Those fields start empty. The form does not ask for the decision id or the request key, and it does not send a client-calculated amount due. One submission sends one POST. A definite validation rejection leaves the draft editable. If the figures changed since the form opened, it refreshes them and keeps the entered amount for review. Ordinary unsaved edits use Stay and Leave. An unresolved submission keeps the work record, decision, request, and key together and blocks navigation that would discard them. “Check whether the refund was recorded.” reads the same key and shows success only when that response matches the held decision and payout. An inconclusive or forbidden lookup does not claim failure and does not send another POST. If the payout is known and the current figures cannot be reread, the panel says “Refund recorded; current payout figures could not be refreshed.” and offers a read-only refresh. A visible Director summary is refreshed without replacing unrelated work edits. A 403 from the payout POST is an unknown outcome (A-FIN-53): the page keeps the original work record, decision, request, and key, blocks a second POST and navigation that would discard recovery, and offers the same read-only check. A forbidden check does not show the response body and does not clear the key. A later matching read shows the recorded payout. A definite amount or date rejection stays editable. A figures read that fails before submit does not send a POST. After a successful POST, a forbidden figures refresh keeps the known payout and does not offer another submission from those stale facts. Confirming or recovering a cancellation decision on the order page or the project page re-reads the recorder facts without leaving the page and without remounting the payout panel. An authorization from that read shows the empty form. No payout is sent automatically. The Director permission and the recorder permission stay independent. An unresolved payout is not discarded by that refresh.

The payout correction is implemented for synthetic testing (A-FIN-54 through A-FIN-57). Migration `20261128010210_AddCustomerRefundCorrections` was added. Applied migrations were not edited. The test host applies it to `lithograph_beta_test` only. Development, both rehearsal pairs, and the backup were not migrated. The Director correction screen uses that command. Money the customer sends back later stays open. The correction does not make the ERP ready for operational use (A-FIN-28). Q-24 is not answered. Formal Z1 is not complete. M7 is not started.

### Staff-form contract

`POST /api/finance/customer-refunds` body: `idempotencyKey`, `decisionId`, `accountId`, `amount`, `businessOn`. There is no field for the amount due. `GET /api/finance/customer-refunds/recoveries/{idempotencyKey}` returns the same response: `refundId`, `decisionId`, `accountId`, `amount`, `currency`, `businessOn`, `authorizedAmount`, `paidAmount`, `remainingAmount`, and `recorded` (“This records money already paid back. It does not instruct a bank to send money.”). `GET /api/finance/customer-refunds/orders/{orderId}` and `GET /api/finance/customer-refunds/projects/{projectId}` return `decisionId`, `authorizedAmount`, `paidAmount`, `remainingAmount`, and `currency`. All four require `finance.record_customer_refunds`, `finance.view_accounts`, `finance.view_customer_money`, and `work.view_work`. The Director decision read remains `GET /api/finance/cancellation-decisions/orders/{orderId}` and `GET /api/finance/cancellation-decisions/projects/{projectId}`. It now also returns `paidAmount`, `remainingAmount`, and `notPaid`.

### Correction contract

`POST /api/finance/customer-refund-corrections` requires `finance.view_accounts`. The command then requires an active Director, `finance.view_customer_money`, and `work.view_work` (A-FIN-54). `finance.record_customer_refunds` is neither sufficient nor required. Body: `idempotencyKey`, exactly one of `targetRefundId` or `targetCorrectionId`, `action` (`void` or `replace`), and for a replacement `accountId`, `amount`, and `businessOn`, plus `reason` and `correctionDeclared`. A supplied `decisionId` is rejected (A-FIN-56). `GET /api/finance/customer-refund-corrections/recoveries/{idempotencyKey}` returns `id`, `action`, `targetRefundId`, `targetCorrectionId`, `refundId`, `decisionId`, `reason`, `declaration`, `recordedAt`, `accountId`, `amount`, `businessOn`, `authorizedAmount`, `paidAmount`, and `remainingAmount`. `GET /api/finance/customer-refund-corrections/orders/{orderId}` and `GET /api/finance/customer-refund-corrections/projects/{projectId}` return the decision, the three figures, AMD, and one entry per payout: `refundId`, the current `targetRefundId` or `targetCorrectionId`, `voided`, and the effective account, account name, amount, and date. A voided entry has no current target. The recorder facts endpoint is unchanged and uses the effective amount paid.

### Correction checks

`CustomerRefundCorrection_VoidsOrReplacesTheCurrentPayoutWithoutReopeningTheWork` on `lithograph_beta_test`, from 100,000 AMD authorized and 50,000 AMD recorded from Desk cash. Void: paid 0 AMD, still to refund 100,000 AMD, Desk cash 80,000 AMD, City bank 150,000 AMD, commitment 100,000 AMD, retained allocation 50,000 AMD, status Cancelled, settlement `unavailable`, and the unpaid sentence returns. Cash history has no “Customer refund” and no “Customer receipt”. Replaying the original payout key returns that payout and does not insert a second payout. Replace with 40,000 AMD cash: paid 40,000 AMD, still to refund 60,000 AMD, Desk cash 40,000 AMD, City bank 150,000 AMD, commitment 100,000 AMD, unpaid sentence absent. A second key for that same payout writes nothing. Replace with 50,000 AMD on City bank: paid and still to refund stay 50,000 AMD, Desk cash returns to 80,000 AMD, City bank is 100,000 AMD, cash history loses the customer-refund line, and bank history has one “Customer refund”. After two 50,000 AMD payouts, voiding only the bank payout leaves paid 50,000 AMD, still to refund 50,000 AMD, Desk cash 30,000 AMD, City bank 150,000 AMD, commitment 100,000 AMD, status Cancelled, and settlement `unavailable`.

`CustomerRefundCorrection_RollsBackRecoversAndRejectsALaterBalanceBreach`: a fault before commit leaves the 50,000 AMD payout and Desk cash at 30,000 AMD, with no correction. A lost response recovers that one void, paid 0 AMD, Desk cash 80,000 AMD, and does not insert a second correction or an incoming receipt. A later outgoing that a backdated 50,000 AMD replacement would drive below zero is rejected: Desk cash stays 30,000 AMD, the later bank stays 20,000 AMD, paid stays 50,000 AMD, and no correction is stored. A recorder with the payout permissions receives 403 on the correction read and command, with no amounts in the body, and can still read paid 50,000 AMD and remaining 50,000 AMD. An account-only history shows “Customer refund” and does not name the customer or the work.

`CustomerRefundCorrection_DatabaseCap_SerializesAReplacementAgainstANewPayout`: from 50,000 AMD paid, replacing that payout with 80,000 AMD while another transaction records 40,000 AMD from the other account. Under Read Committed the loser is the authorization cap. Under Repeatable Read the loser is a serialization failure. The winner is the 80,000 AMD replacement: paid 80,000 AMD, still to refund 20,000 AMD, cash 0 AMD, the other account 150,000 AMD, one payout, one correction, commitment 100,000 AMD, status Cancelled, settlement `unavailable`.

Focused `CustomerRefundCorrection_` tests: 3 passed. Full backend suite on the final code: 356 unit tests passed and 316 integration tests passed. The guarded reset `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed in 214 ms. `lithograph_beta_test` is setup-required with zero users. No UI or browser check was run for that backend checkpoint.

The financial column of a cancelled standalone order or a cancelled project offers “Correct a recorded customer refund” to an active Director with `finance.view_accounts`, `finance.view_customer_money`, and `work.view_work` (A-FIN-54). `finance.record_customer_refunds` is not required. A recorder who is not a Director is not offered the action, and the page does not call the correction read. A project child has no action. A remaining amount of zero does not hide a payout that can still be corrected. The Director selects a payout by the account, amount, and business date returned for the current target. A voided entry has no action. Void sends no replacement facts. Replace requires one AMD account, a positive whole AMD amount, and an explicit date. Both require a reason of 1 to 500 characters and the confirmation, which starts unchecked and clears when the payout or the correction details change (A-FIN-57). The POST sends exactly one `targetRefundId` or `targetCorrectionId` and does not send `decisionId`. A payout corrected by someone else first is reloaded, and the old draft is not applied to the replacement. An ordinary dirty draft offers Stay and Leave when switching payouts or leaving the page. An unresolved POST keeps the original target, request, and key, and blocks another submit and navigation that would discard recovery. A 403 after POST is inconclusive. Recovery reads the same key and accepts it only when it matches the held correction. A forbidden recovery does not show the response body. If the correction is known and the current figures cannot be reread, the panel says “Correction recorded; current payout figures could not be refreshed.” and offers a read-only refresh. It does not show the previous figures as current. Success refreshes the payout list, the paid and remaining amounts, the Director summary, and the visible settlement without replacing unrelated work edits. The work stays Cancelled. The correction does not create an incoming customer receipt.

From `frontend`, in order: `npx vitest run src/app/work/CustomerRefundCorrectionPanel.test.tsx` passed 11 tests; `npm run lint` exited 0; `npm run typecheck` exited 0; `npm test` passed 336 tests in 44 files, 0 failed; `npm run build` exited 0. The production bundle warning about chunk size was the existing Vite notice. The component cases cover replacing 50,000 AMD cash with 40,000 AMD, a stale target, a Director without `finance.record_customer_refunds`, and a recorder without correction authority. No backend suite was rerun. The backend, schema, and permissions were not changed.

`FreshDatabase_ReportsSetupRequired_AndHasNoUsers` was run before the browser hosts: 1 passed, 0 failed, 218 ms. External Chrome used a temporary profile, with the debugger on `127.0.0.1:9335`, Vite on `http://127.0.0.1:5174`, and the Testing API on `http://127.0.0.1:5181` against `lithograph_beta_test` only. Ports 5173 and 5180 were not started. Signed in as director. The cancelled standalone order had 100,000 AMD authorized and two 50,000 AMD payouts, Desk cash and City bank, both dated 2026-11-28. At a 1366×768 page, “Correct a recorded customer refund” was inside the viewport: top 431.5, bottom 468, left 915.5, right 1200.7. Only the City bank payout was voided. The committed POST response was dropped. The page kept the original request, disabled another correction, and offered “Check whether the correction was recorded.” The check showed amount paid back 50,000 AMD, amount still to refund 50,000 AMD, “Voided payout”, payment tracking unavailable, and the work still Cancelled. The correction section had one radio, “Desk cash, 50,000 AMD, 2026-11-28”, and no City bank action. The page sent one correction POST. The correction read returned authorized 100000, paid 50000, remaining 50000, the cash payout still current, and the bank payout voided. The order read returned `derivedStatus` `cancelled` and `settlementState` `unavailable`. Opening that order again showed the same paid and remaining amounts, the voided payout, the cash action, no bank action, and the work still Cancelled.

Those hosts were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed: 1 passed, 0 failed, 212 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

A dedicated workflow for money a customer explicitly returns from a genuine refund is deferred for the beta (`docs/reviews/customer-returned-refund-money.md`). The original payout stays. That return is not classified as reusable credit and does not increase the refund due. A payment explicitly made toward a different job remains an ordinary receipt for that job. The later classification, partial versus full treatment, and the authority to record a linked return stay open. Q-10 is not fully resolved. No rule id was assigned. The completed payout correction is unchanged. Operational use is not declared (A-FIN-28).

The first M7 checkpoint is implemented for synthetic testing (A-FIN-58 through A-FIN-62). Example 1 in `docs/reviews/employee-expense-foundation.md` is the approved scope. One employee, one existing AMD cash account, and one expense advance. `finance.record_expense_advances` covers the issue and the cash return. `finance.apply_expense_advances` covers the application. Catalog synchronization grants both to the Director role only. An active Director membership is not required for a user who holds the grant. Neither permission grants the other. Authority is rechecked on post, replay, and recovery.

From an 80,000 AMD cash opening the example is: issue 50,000 AMD, cash 30,000 AMD, employee holds 50,000 AMD; record a 45,000 AMD purchase with Paid now off, cash unchanged, payable 45,000 AMD, cost 45,000 AMD once; apply 45,000 AMD, employee holds 5,000 AMD, payable remainder 0 AMD, no movement; return 5,000 AMD, cash 35,000 AMD, employee holds 0 AMD. Exactly two account movements. No reimbursement. Salary due and unapplied salary advances stay out of the calculation.

An account-only history shows “Expense advance” and “Expense advance return”, the amounts, and the dates, and does not name the employee or return the advance id. A purchase reader sees the remainder 0 AMD and the cost 45,000 AMD, and does not receive the employee or the application. Employee-money visibility returns issued, applied, returned, and held, and does not return the account or its balances. An already-paid purchase cannot be settled again. A direct payment or a supplier-advance application racing the employee application cannot exceed the payable. A cash return racing an application cannot exceed the advance. The same key recovers one row. Revoking the record grant makes a later post and the recovery 403 and does not add a row.

Migration `20261128032423_AddExpenseAdvances` was added. Applied migrations were not edited. The test host applies it to `lithograph_beta_test` only. Development, both rehearsal pairs, and the backup were not migrated. There is no correction workflow, so the checkpoint is synthetic only (A-FIN-62). Q-17 stays open. M8 is not started. Q-10 is not resolved. Operational use is not declared (A-FIN-28).

The Example 1 staff screens use those commands. Cash & Bank → Employees is available to someone who can view employee money. Someone who can also record an advance and view accounts issues one to an active employee and records unused cash returned, each with an explicit account, a whole AMD amount, and a business date. The page shows the employee and the issued, applied, returned, and still-held amounts. The employee choices come from `GET /api/finance/expense-advances/employees`, which uses the record permission set and does not open the general employee directory. The purchase details panel shows “Held by employee” and “Remaining on purchase” and applies an outstanding advance chosen from `GET /api/finance/expense-advances`. That list uses `finance.view_employee_money` only. It returns the employee name and the four amounts, and it does not return the account or an account balance. An application-only user does not need the issue or return grant, account visibility, or a funding-account lookup. Staff select an employee or an advance; they do not type an identifier. A dirty draft asks Stay or Leave. After submit, the original request and key stay until the outcome is definite. A lost response, a 403, or an inconclusive recovery read does not send another POST. A definite validation rejection leaves the fields editable. A mistaken entry cannot yet be corrected.

`Lookup_PagesOutstandingAdvancesWithoutTheFundingAccount` on `lithograph_beta_test` shows the paged list to an application-only user and to an employee-money reader. The body names the employee and returns issued, applied, returned, and held. It does not contain the funding account id, `accountId`, or the account balance. A fully returned advance drops out of `outstandingOnly` and remains on the full list at held 0. The application-only user is forbidden from `GET /api/finance/expense-advances/employees`. An account-only reader is forbidden from the advance list. The employee choices include an active employee matched by name and omit an inactive employee. That lookup adds no write route and no migration.

From `frontend`, in order: `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 340 tests in 45 files, 0 failed, 49.30 seconds; `npm run build` exited 0. The production bundle warning about chunk size was the existing Vite notice.

`dotnet test Lithograph.slnx --nologo` from `backend`, after clearing `ConnectionStrings__Lithograph` and `ConnectionStrings__LithographTest`, exited 0. Unit tests: 356 passed, 0 failed, 2 seconds. Integration tests: 319 passed, 0 failed, 3 minutes 8 seconds. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` was run before the browser hosts: 1 passed, 0 failed, 224 ms.

External Chrome used a temporary profile, with the debugger on `127.0.0.1:9335`, Vite on `http://127.0.0.1:5174`, and the Testing API on `http://127.0.0.1:5181` against `lithograph_beta_test` only. Ports 5173 and 5180 were not started. Signed in as director. Desk cash opened at 80,000 AMD on 2026-10-01. Nareh Buyer was issued 50,000 AMD on 2026-11-28, and the Employees tab showed still held 50,000 AMD. Paper mill’s purchase on 2026-10-15 was 45,000 AMD with Paid now off: actual cost 45,000 AMD and remaining 45,000 AMD. A user whose only relevant grants are apply expense advances, view employee money, and record purchases signed in fresh. On the purchase, the choice was “Nareh Buyer · held 50,000 AMD”, with “Held by employee: 50,000 AMD” and “Remaining on purchase: 45,000 AMD”. That panel’s text did not include Desk cash or an account field. Applying 45,000 AMD dropped the committed response. The page kept the original request and said “This application may still be finishing. Check the original application before changing it. A second application was not sent.” The check then showed remaining 0 AMD and actual cost 45,000 AMD. The advance list showed one row: issued 50,000 AMD, applied 45,000 AMD, held 5,000 AMD. The director then recorded 5,000 AMD returned on 2026-11-28. After Search refreshed the account list, Desk cash was 35,000 AMD. Its history was “2026-11-28 · Expense advance · 50,000 AMD · sequence 1 · balance 30,000 AMD” and “2026-11-28 · Expense advance return · 5,000 AMD · sequence 2 · balance 35,000 AMD”, with no employee name and no reimbursement. The Employees tab showed still held 0 AMD. The purchase showed already paid 45,000 AMD, remaining 0 AMD, and actual cost 45,000 AMD. At 1366×768, “Apply an employee advance” was inside the viewport at top 374, bottom 395, left 757, right 1318; “Issue expense advance” was top 555, bottom 592, left 16, right 212; “Record returned cash” was top 642, bottom 678, left 16, right 201. At 1920×1080 those were top 530–551 left 1062–1872, top 701–738 left 16–212, and top 954–990 left 16–201. None overflowed horizontally: scroll width matched the client width at both sizes. The apply button itself was no longer offered after the return because no advance still held cash.

Those hosts were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed: 1 passed, 0 failed, 239 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched. Personal contributions, reimbursement, corrections, salary, and client cash held by an employee stay out. Operational use is not declared (A-FIN-28).

`ExpenseAdvanceTests` on `lithograph_beta_test` covers that example, the server visibility of the responses, a delegated user who is not a Director, an already-paid purchase, a direct payment and a supplier-advance application racing the employee application, a cash return racing an application, rollback, same-key recovery, and a revoked permission. Read Committed rejects the loser with the capacity message. Repeatable Read may reject it as a serialization failure. The payable remainder and the amount still held stay within the two limits.

`dotnet test Lithograph.slnx --nologo` from `backend`, after clearing `ConnectionStrings__Lithograph` and `ConnectionStrings__LithographTest`, exited 0. Unit tests: 356 passed, 0 failed, 1 second. Integration tests: 318 passed, 0 failed, 2 minutes 55 seconds. `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` then passed: 1 passed, 0 failed, 245 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

Example 2 through confirmation is implemented for synthetic testing (A-FIN-63 through A-FIN-65). The packet had left open whether confirmation and reimbursement approval are one act. That choice is now one act. No approved rule conflicted with it. A-FIN-58 through A-FIN-62 are unchanged. Example 1 stays as it is. There is no staff screen. Paying the reimbursement, a correction, salary, M8, and employee-held client cash stay out. Q-17 stays open. Q-10 is not resolved. Operational use is not declared (A-FIN-28).

`finance.confirm_personal_contributions` is delegable. Catalog synchronization grants it to the Director role only. Posting, replay, and recovery require that permission, an active Director, `finance.view_employee_money`, and existing purchase-read eligibility. Account visibility is not required. `finance.record_expense_advances` and `finance.apply_expense_advances` do not authorize confirmation. The permission does not authorize a payout, and no payout permission was added. One command records that a named active employee already paid a positive whole AMD amount personally toward one posted purchase and creates one linked approved reimbursement due for the same amount. Both commit or neither does. The purchase cost, the expense-advance balances, and the company accounts stay unchanged. The contribution counts in the existing payable remainder. Purchase details and the supplier-settlement card include it in the amount paid and the remainder. They do not list it as a direct payment or a supplier-advance application. A purchase reader without employee-money visibility does not receive the employee or the reimbursement balance.

From an 80,000 AMD cash opening the persisted example is: issue 50,000 AMD, cash 30,000 AMD; record a 60,000 AMD purchase with Paid now off, cost 60,000 AMD once; apply the 50,000 AMD advance, employee holds 0 AMD, supplier owed 10,000 AMD, approved reimbursement due 0 AMD. After confirming the personal 10,000 AMD: cash 30,000 AMD, supplier owed 0 AMD, employee owed 10,000 AMD, cost 60,000 AMD. The original advance issue is the only company account movement. The reimbursement is not paid.

An already-settled purchase rejects the contribution and keeps the unused advance. A direct payment or a supplier-advance application racing the contribution cannot both consume the remaining 10,000 AMD. A fault between the contribution and the reimbursement leaves neither, and the same key then returns that one pair. Losing the Director membership makes a later post and the recovery 403. The forbidden body does not name the employee or the reimbursement.

Migration `20261128105710_AddPersonalContributions` was added. Applied migrations were not edited. The test host applies it to `lithograph_beta_test` only. Development, both rehearsal pairs, and the backup were not migrated.

`PersonalContributionTests` on `lithograph_beta_test`: 5 passed, 0 failed. `dotnet test Lithograph.slnx --nologo` from `backend`, after clearing `ConnectionStrings__Lithograph` and `ConnectionStrings__LithographTest`, exited 0. Unit tests: 356 passed, 0 failed, 1 second. Integration tests: 324 passed, 0 failed, 3 minutes 4 seconds. `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` then passed: 1 passed, 0 failed, 225 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched. No frontend work and no browser run.

The purchase details screen uses the existing confirmation command. No new financial command, migration, permission, or payout action was added. `GET /api/finance/personal-contributions/employees` returns a page of active employees by name under the confirmation authority. It does not return initials, a login, or an account. The expense-advance employee list is unchanged. On a posted purchase with a positive remainder, an active Director with `finance.confirm_personal_contributions`, `finance.view_employee_money`, and purchase-read eligibility sees “Confirm employee's personal payment.” Account visibility is not required. A non-Director with the action grant does not see it. Staff choose an active employee by name and enter a positive whole AMD amount. The form shows the supplier remainder and says the employee already paid the supplier personally, the company will owe the employee that amount, and no company money moves. A mistaken entry cannot yet be corrected. After the command the screen separates “Personal payment on this purchase,” “Remaining on purchase,” and “Total approved reimbursement due to this employee.” There is no Pay button. A dirty draft asks Stay or Leave. An uncertain POST keeps the purchase, employee, amount, and key, and blocks a second POST. A 403 or a recovery 404 stays inconclusive and hides the response body. A definite validation rejection stays editable. A recorded payment whose purchase details cannot be reread offers refresh only.

`EmployeeLookup_UsesConfirmationAuthority_AndReturnsOnlyTheName` on `lithograph_beta_test` passed. `PersonalContributionForm` tests cover the 10,000 AMD payment against an employee already owed 7,000 AMD: the screen shows a 10,000 AMD personal payment and 17,000 AMD total due.

From `frontend`, in order: `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 352 tests in 46 files, 0 failed, 36.04 seconds; `npm run build` exited 0. The production bundle warning about chunk size was the existing Vite notice.

`dotnet test Lithograph.slnx --nologo` from `backend`, after clearing `ConnectionStrings__Lithograph` and `ConnectionStrings__LithographTest`, exited 0. Unit tests: 356 passed, 0 failed, 2 seconds. Integration tests: 325 passed, 0 failed, 3 minutes 13 seconds. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` was run before the browser hosts: 1 passed, 0 failed, 238 ms.

External Chrome used a temporary profile, with the debugger on `127.0.0.1:9335`, Vite on `http://127.0.0.1:5174`, and the Testing API on `http://127.0.0.1:5181` against `lithograph_beta_test` only. Ports 5173 and 5180 were not started. Desk cash opened at 80,000 AMD. Nareh Buyer was issued 50,000 AMD, and Paper mill’s 60,000 AMD purchase, with Paid now off, had that advance applied. Before confirmation the purchase remaining was 10,000 AMD, the cost was 60,000 AMD, and cash was 30,000 AMD. The Director role’s account-visibility grant was removed before sign-in, so the signed-in Director had confirmation authority and did not have `finance.view_accounts`. The purchase form had no account field. It showed the confirmation sentence and “A mistaken entry cannot yet be corrected.” Nareh Buyer and 10,000 AMD were entered. The committed POST response was dropped. The page kept the original request, disabled another confirmation, and offered “Check whether the personal payment was recorded.” The check showed “Personal payment on this purchase: 10,000 AMD,” “Remaining on purchase: 0 AMD,” and “Total approved reimbursement due to this employee: 10,000 AMD.” The purchase then showed remaining 0 AMD, already paid 60,000 AMD, actual cost 60,000 AMD, and no direct payment. One contribution and one reimbursement of 10,000 AMD were stored, with one movement, purpose `expense_advance`. A purchase reader then opened that purchase and saw remaining 0 AMD and actual cost 60,000 AMD, without the action, the employee name, or the word reimbursement. An account-authorized reader opened Desk cash: balance 30,000 AMD, and one history line, “2026-11-28 · Expense advance · 50,000 AMD · sequence 1 · balance 30,000 AMD,” with no employee name and no reimbursement. At 1366×768 the action on an open purchase began below the fold at top 1042.5, bottom 1079, left 756.8, right 1059.8, and after scrolling into view was top 365.5, bottom 402, left 756.8, right 1059.8. At 1920×1080 it was inside the page at top 365.5, bottom 402, left 1061.5, right 1364.5, and centered at top 521.5, bottom 558. Scroll width matched the client width at both sizes. There was no Pay button.

Those hosts were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed: 1 passed, 0 failed, 235 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched. Paying the reimbursement, a correction, salary, M8, and employee-held client cash stay out. Operational use is not declared (A-FIN-28).

### Checks

`CustomerRefund_ScenarioF_PaysHalfThenTheRestWithoutReleasingTheCommitment` on `lithograph_beta_test`: 150,000 AMD received, 50,000 AMD retained, 100,000 AMD authorized. A direct insert of 60,000 AMD on the receipt account and 50,000 AMD on a second account, in one transaction, is rejected by PostgreSQL and rolls back, leaving no payout. A 50,000 AMD payout dated 2026-10-12 is rejected for a backdated deficit and writes nothing; City bank stays 150,000 AMD. A 50,000 AMD payout from Desk cash on 2026-10-16 leaves paid 50,000 AMD and still to refund 50,000 AMD, one outgoing movement on Desk cash, none on City bank, Desk cash 30,000 AMD, City bank 150,000 AMD, commitment 100,000 AMD, allocated 50,000 AMD, customer remaining 0 AMD, status Cancelled, and settlement `unavailable`. The decision read has an empty unpaid sentence. A further 50,001 AMD is rejected and the cash balance stays 30,000 AMD. A second 50,000 AMD from City bank leaves paid 100,000 AMD, still to refund 0 AMD, two payout rows, one outgoing movement on City bank, City bank 100,000 AMD, commitment still 100,000 AMD, one price version, status Cancelled, and settlement `settled`. Replaying that key returns the same payout. The unpaid sentence is absent.

`CustomerRefund_CompetingPayoutsFromDifferentAccounts_LeaveOneWithinTheAuthorization`: 60,000 AMD from Desk cash is kept and 50,000 AMD from City bank is rejected. Paid is 60,000 AMD, still to refund 40,000 AMD, commitment 100,000 AMD, City bank 150,000 AMD, Desk cash 20,000 AMD.

`CustomerRefund_RollsBackThenRecoversTheSameKeyOnce`: a fault before commit writes nothing and leaves City bank at 150,000 AMD. The same key then records one payout. Recovery and replay return that payout. A changed amount on that key is 422 and does not add a row.

`CustomerRefund_RejectsZeroAuthorizationAChildAndOtherPermissions`: a 1 AMD payout against a zero authorization is rejected and writes nothing, and the decision says “No refund was authorized.” A project child returns no payout facts and no 150,000 or 100,000. Posting the child id as a decision is not found and does not disclose 150,000. A delegated recorder reads authorized 100,000 AMD, paid 0 AMD, and remaining 100,000 AMD, without 150,000, 50,000, or North Press, and can post 50,000 AMD. That recorder cannot read the Director decision. A receipt recorder who can view accounts, customer money, and the work, and who lacks `finance.record_customer_refunds`, is forbidden and receives no figures. Revoking the Director grant blocks another payout and leaves one row.

`CustomerRefund_DatabaseCap_SerializesIndependentTransactions` on `lithograph_beta_test` uses two independent connections and two funded accounts against one 100,000 AMD authorization. A 60,000 AMD payout and a 50,000 AMD payout overlap. Under Read Committed the waiter is rejected with “A customer refund cannot exceed the amount still to refund.” Under Repeatable Read the waiter is rejected with “could not serialize access due to concurrent update.” In both cases one payout commits. The loser leaves no payout and no movement. Paid is 60,000 AMD, still to refund is 40,000 AMD, the cash account is 20,000 AMD, the receipt account is 150,000 AMD, and the commitment stays 100,000 AMD. On a second authorization, two 50,000 AMD payouts both commit: paid 100,000 AMD, still to refund 0 AMD, one movement on each account, cash 30,000 AMD, the receipt account 100,000 AMD, commitment 100,000 AMD, and the work stays Cancelled.

The panel test for a failed refresh starts from a 100,000 AMD authorization with 50,000 AMD already paid. The failed read shows “Decision recorded; current payout figures could not be refreshed.”, the known 100,000 AMD authorization, and “Current customer debt could not be refreshed.” It does not show an amount paid back, an amount still to refund, “This refund has not been paid.”, or “No refund was authorized.” Refresh then shows amount paid back 50,000 AMD and amount still to refund 50,000 AMD. Confirm is not sent again. A denied read whose body names a desk, a customer, and an account shows none of those details, and refresh does not reveal them either.

`dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter "FullyQualifiedName~CustomerRefund_|FullyQualifiedName~CancellationDecision_" --nologo` from `backend`, after clearing `ConnectionStrings__Lithograph` and `ConnectionStrings__LithographTest`, passed 19 integration tests, 0 failed, 11 seconds.

`dotnet test Lithograph.slnx --nologo` from `backend`, after clearing the same two variables, exited 0. Unit tests: 356 passed, 0 failed, 2 seconds. Integration tests: 313 passed, 0 failed, 2 minutes 51 seconds.

From `frontend`, in order: `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 307 tests in 42 files, 0 failed; `npm run build` exited 0. The production bundle warning about chunk size was the existing Vite notice. The failed-refresh behavior above is that panel test. This follow-up did not start Vite or the Testing API.

The IDE browser used Vite on `http://127.0.0.1:5174` and the Testing API on `http://127.0.0.1:5181` against `lithograph_beta_test` only. Ports 5173 and 5180 were not started. Signed in as director. ORD-2026-000002, North Press Poster, stayed Cancelled with payment tracking unavailable. The decision showed charge retained 50,000 AMD, original receivable 150,000 AMD, allocated at the decision 150,000 AMD, debt at the decision 0 AMD, authorized for refund 100,000 AMD, amount paid back 50,000 AMD, amount still to refund 50,000 AMD, and current customer debt 0 AMD, and “The work remains Cancelled.” “This refund has not been paid.” was absent. There was no payout-entry action. Opening that order again showed the same figures. ORD-2026-000001 showed charge retained 150,000 AMD, current customer debt 0 AMD, “No refund was authorized.”, and “The work remains Cancelled.”, without the authorized, paid, or remaining lines and without the unpaid sentence. ORD-2026-000003, Cover on Spring catalog, had no cancellation-decision section, no authorized amount, and no payout action. City bank at 100,000 AMD showed “2026-10-16 · Customer receipt · 150,000 AMD · sequence 1 · balance 150,000 AMD” and “2026-10-16 · Customer refund · 50,000 AMD · sequence 2 · balance 100,000 AMD”. That history did not name North Press or Poster. The other City bank stayed 150,000 AMD. The page total was 250,000 AMD. No separate 1366×768 measurement was taken; this checkpoint did not add a form.

Those hosts were stopped after the payout display. `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` from `backend`, after clearing the connection overrides, then passed: 1 passed, 0 failed, 208 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched. Ports 5173 and 5180 were not started.

From `frontend`, in order: `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 318 tests in 43 files, 0 failed; `npm run build` exited 0. The production bundle warning about chunk size was the existing Vite notice. The payout form tests cover a lost response recovered as 50,000 AMD paid and 50,000 AMD remaining with one POST, a fully paid authorization with no payout action, a project child, a restricted viewer, an over-limit rejection that keeps the typed amount, a changed figure that is not submitted, and a forbidden recovery that does not claim failure. No backend suite was rerun. The backend was not changed.

External Chrome used a temporary profile, with the debugger on `127.0.0.1:9335`, Vite on `http://127.0.0.1:5174`, and the Testing API on `http://127.0.0.1:5181` against `lithograph_beta_test` only. Ports 5173 and 5180 were not started. Signed in as refund-recorder, who is not a Director. The cancelled order showed amount authorized for refund 100,000 AMD, amount paid back 0 AMD, and amount still to refund 100,000 AMD. “Cancellation charge to retain” was absent. At a 1366×768 page, “Record customer refund” was inside the viewport: top 431.5, bottom 468, left 915.5, right 1118.9. Desk cash, 50,000 AMD, and 2026-11-28 were entered. The committed POST response was dropped. The page kept the original request, disabled another POST, and offered “Check whether the refund was recorded.” It did not say the refund failed. The check showed amount paid back 50,000 AMD and amount still to refund 50,000 AMD, with “This records money already paid back. It does not instruct a bank to send money.” The page sent one POST. Opening the order again showed the same two figures and still no cancellation-charge control. The recorder read returned authorized 100000, paid 50000, and remaining 50000. Desk cash history had one outgoing “Customer refund” of 50000.

Those hosts were stopped. `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` from `backend`, after clearing the connection overrides, passed: 1 passed, 0 failed, 225 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

From `frontend`, in order: `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 325 tests in 43 files, 0 failed; `npm run build` exited 0. The production bundle warning about chunk size was the existing Vite notice. No backend suite, migration, or database work was run. The new cases, starting from 100,000 AMD authorized: a 50,000 AMD POST returns 403, the first recovery GET is forbidden, and a later GET succeeds, with one POST, the same key on both checks, 50,000 AMD paid, and 50,000 AMD remaining. A successful POST followed by a forbidden figures refresh keeps the known payout and does not offer another submission. A figures read that fails before submit sends no POST. On the order page, confirming a decision reveals the empty form. On the project page, recovering a decision reveals the empty form. Neither sends a payout.

The payout correction is A-FIN-54 through A-FIN-57. The Director correction screen is implemented for synthetic testing. Money the customer sends back later stays open.

## Previous slice — M6 Director cancellation-decision screen

**M6 Director cancellation-decision screen. Synthetic testing only. Not production-ready.** The existing financial column shows the decision for a cancelled standalone order or a cancelled project that has a customer receivable. An active Director who can view the work and customer money types “Cancellation charge to retain (AMD).”, previews, and confirms with separate buttons. The preview shows the original receivable, the amount allocated, the charge retained, the remaining customer debt, and the amount committed to refund, and it says “Confirming this decision does not pay the refund.” Changing the charge hides that preview. A stale preview or a conflicting change keeps the typed charge and requires a new preview. After confirmation the same column shows the saved decision, including the amount authorized at that time and the current customer debt, and it says the refund has not been paid and the work remains Cancelled. A fresh load reads that decision by the order or project. It does not reuse another actor’s recovery key, browser storage, or a new preview. A lost confirmation keeps the original owner, charge, confirmation, and key, blocks a second POST and navigation away, and offers “Check whether the decision was recorded.” A lookup that cannot yet be matched does not say the decision failed. A project child and a cancellation with no receivable have no action. A work-only read does not receive the refund figures. No payout is posted. No payout permission or payout correction is included. No permission was added. The screen does not make the ERP ready for operational use (A-FIN-28). Q-24 is not answered. Formal Z1 is not complete. M7 is not started.

No migration was added. The narrow reads are `GET /api/finance/cancellation-decisions/orders/{orderId}` and `GET /api/finance/cancellation-decisions/projects/{projectId}`. They use the same work and customer-money checks, and they require an active Director.

### Checks

`CancellationDecision_Read_ShowsTheSavedDecisionAndHidesItFromAWorkViewer` on `lithograph_beta_test`: a second Director session reads the saved decision for the 150,000 AMD order with 50,000 AMD retained. It returns retained 50,000 AMD, receivable before 150,000 AMD, allocated before 150,000 AMD, refund due 100,000 AMD, current remaining 0 AMD, and the unpaid sentence. The City bank balance is unchanged and the order stays Cancelled. The underpaid decision returns refund due 0 AMD and current remaining 20,000 AMD. A pending read is not found and does not contain the amounts. A work-only caller is forbidden, and that response does not contain 100,000, 150,000, 50,000, the customer name, the account name, or the unpaid sentence. A project child is rejected without those figures.

`dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~CancellationDecision_ --nologo` from `backend`, after clearing `ConnectionStrings__Lithograph` and `ConnectionStrings__LithographTest`, passed 14 tests, 0 failed, 8 seconds.

From `frontend`, in order: `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 304 tests in 42 files, 0 failed; `npm run build` exited 0. The production bundle warning about chunk size was the existing Vite notice.

External Google Chrome used a temporary profile, with the debugger on `127.0.0.1:9335`, Vite on `http://127.0.0.1:5174`, and the Testing API on `http://127.0.0.1:5181` against `lithograph_beta_test` only. Ports 5173 and 5180 were not started. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` was run before those hosts: 1 passed, 0 failed, 210 ms. Signed in as director, ORD-2026-000001, North Press Poster, was a cancelled standalone order with an agreed price of 150,000 AMD and one customer receipt of 150,000 AMD on 2026-11-28. At a 1366×768 page, Confirm was inside the financial column: top 431, bottom 467, left 1011, right 1100, and it stayed disabled until the preview matched. Preview of 50,000 AMD showed original receivable 150,000 AMD, amount allocated 150,000 AMD, charge retained 50,000 AMD, remaining customer debt 0 AMD, amount committed to refund 100,000 AMD, and “Confirming this decision does not pay the refund.” Changing the charge to 50,001 AMD removed that preview and disabled Confirm. The confirmation response was then dropped after the server had accepted it. The page kept 50,000 AMD, disabled Confirm, and offered “Check whether the decision was recorded.” It said the decision may still be finishing. It did not say the decision failed. The check showed the saved decision: charge retained 50,000 AMD, original receivable 150,000 AMD, allocated at the decision 150,000 AMD, debt at the decision 0 AMD, authorized for refund 100,000 AMD, current customer debt 0 AMD, “This refund has not been paid.”, and “The work remains Cancelled.” There was no pay action. A fresh load of the same order showed that same read-only decision, the pending-treatment banner was gone, and the order stayed Cancelled. Cash & Bank showed AMD balance 150,000. City bank history had one line, “2026-11-28 · Customer receipt · 150,000 AMD · sequence 1 · balance 150,000 AMD”, and no payout.

The temporary Chrome, Vite on 5174, and the Testing API on 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed: 1 passed, 0 failed, 212 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

Paying the refund is not started.

## Previous slice — M6 decision integrity

**M6 decision checkpoint. Backend only. Synthetic testing only. Not production-ready.** Cancel work is unchanged and may leave financial treatment pending (A-FIN-48). An active Director previews and confirms the whole-AMD charge to retain for one standalone order or one project (A-FIN-49). The server writes the receivable adjustment and, when allocations exceed that charge, commits the excess to a refund-due obligation (A-FIN-50, A-FIN-51). A child has no decision (A-FIN-52). No account movement is posted. No payout command, payout permission, staff screen, or payout correction is included. No permission was added. The checkpoint does not make the ERP ready for operational use (A-FIN-28). Q-24 is not answered. Formal Z1 is not complete. Recording the payout stays open.

Migration `20261127122652_AddCancellationDecisions` was added. Applied migrations were not edited. The test host applies it to `lithograph_beta_test` only. Development, both rehearsal pairs, and the backup were not migrated.

Migration `20261127124951_SealCancellationDecisions` adds the seal and the deferred commitment check. It does not edit the applied migration and does not rewrite stored rows. A committed decision cannot be updated or deleted. At commit, its refund due equals the refund-commitment lines for that decision and receivable. A zero-refund decision needs no lines. A commitment that is orphaned, attached to another decision, or appended later is rejected, and that transaction rolls back. The command still stages its rows in one transaction. The guarded reset disables the seal only while it clears `lithograph_beta_test`, as it does for the other sealed finance tables.

A caller who can already see customer money receives, on the receipt list, detail, and recovery, the money still allocated to the work, the money committed to a cancellation refund, and the money still unapplied. A 90,000 AMD receipt wholly committed returns allocated 0 AMD, commitment 90,000 AMD, unapplied 0 AMD, and effect “Refund commitment”. The mixed 60,000 AMD receipt returns allocated 50,000 AMD, commitment 10,000 AMD, unapplied 0 AMD, and the same effect. An account-only reader still receives the generic receipt: those three amounts are null, and the customer name is absent. No permission and no screen were added.

Two authorized sessions, one valid preview, and different idempotency keys can overlap. One decision, one adjustment, and one commitment set survive. The losing request receives the already-decided response. No account movement is posted. The existing decision-versus-release test remains.

### Checks

`CancellationDecision_` on `lithograph_beta_test` covers three independent orders, each priced at 150,000 AMD, with the Director retaining 50,000 AMD. Allocated 30,000 AMD leaves a receivable of 50,000 AMD, 30,000 AMD allocated, 20,000 AMD still collectible, and no refund. A later allocation of that 20,000 AMD, through the existing receipt command, leaves remaining 0 AMD, refund due 0 AMD, settlement `settled`, and the order Cancelled. Allocated 50,000 AMD leaves a receivable of 50,000 AMD, 50,000 AMD allocated, no remaining debt, and no refund. Allocated 150,000 AMD leaves 50,000 AMD allocated, commits 100,000 AMD, shows unapplied 0 AMD, and changes no movement count and no account balance. A further allocation of that receipt and a correction of it write nothing. An unrelated receipt can still be allocated and voided.

Two receipts, 60,000 AMD posted first and 90,000 AMD posted later, commit 90,000 AMD of the newer receipt and 10,000 AMD of the older. 50,000 AMD stays allocated on the older receipt. Both unapplied amounts stay 0 AMD. A release after preview makes the confirmation stale and writes no decision. A release that waits on the decision lock does not free the 100,000 AMD commitment. A fault before commit writes nothing, and the same key then records one decision. A second key does not record another. A second already-pending cancellation stays pending at 150,000 AMD with no decision row. A project child is rejected without a financial figure. The project decision commits 100,000 AMD on the project receivable and does not add an agreed-price version. A caller who is not an active Director is forbidden, and the response does not contain the stored amounts, the customer name, or the account name.

`dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~CancellationDecision_ --nologo` from `backend`, after clearing `ConnectionStrings__Lithograph` and `ConnectionStrings__LithographTest`, passed 13 tests, 0 failed, 6 seconds. That run includes the seal, the receipt figures, and the overlapping confirms.

`dotnet test Lithograph.slnx --nologo` from `backend`, after clearing the same two variables, exited 0. Unit tests: 356 passed, 0 failed, 1 second. Integration tests: 307 passed, 0 failed, 2 minutes 46 seconds. No frontend command and no browser run.

`dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` then passed: 1 passed, 0 failed, 207 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

Paying the refund is not started.

## Previous slice — Supplier-settlement card

**Supplier-settlement card. Synthetic testing only. Not production-ready.** The card is a read on the existing order and project financial column (A-FIN-44 through A-FIN-47). “Cost allocated to this order” or “Cost allocated to this project” is this work’s effective allocation. “Remaining on the whole purchase” is the purchase remainder. Neither figure assigns a share of supplier debt to the work. A project lists each linked purchase once. A caller who can view the work and record purchases, and who lacks `costs.view_actual`, sees the purchase figures and does not receive the allocated-cost amount. A work-only caller receives neither the card nor the figures. No linked purchase is the sentence “No purchase is allocated to this work.” A remainder of 0 AMD is shown only when that purchase has nothing remaining. The read omits outside work, overhead, unallocated cost, and account names and balances. Opening it writes nothing and does not change customer settlement or work completion.

M5e, including its staff screen, stays implemented. A refund of a direct supplier payment is not started. The M6 decision checkpoint is the current slice above. Paying a customer refund is not started. The card does not make the ERP ready for operational use (A-FIN-28). Q-24 is not answered. Formal Z1 is not complete.

### Checks

`dotnet test Lithograph.slnx --nologo` from `backend`, after clearing `ConnectionStrings__Lithograph` and `ConnectionStrings__LithographTest`, exited 0. Unit tests: 356 passed, 0 failed, 1 second. Integration tests: 294 passed, 0 failed, 2 minutes 41 seconds.

From `frontend`, in order: `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 292 tests in 41 files, 0 failed; `npm run build` exited 0. The production bundle warning about chunk size was the existing Vite notice.

External Google Chrome 158 used a temporary profile, with the debugger on `127.0.0.1:9335`, Vite on `http://127.0.0.1:5174`, and the Testing API on `http://127.0.0.1:5181` against `lithograph_beta_test` only. Ports 5173 and 5180 were not started. The full suite had left that database past setup, so `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` was run before the browser check: 1 passed, 0 failed, 203 ms. The hosts were then started again. Signed in as director, the project Shared job showed one supplier-settlement section: Paper mill, purchased 2026-10-15, cost allocated to this project 100,000 AMD, supplier payable 100,000 AMD, direct payments still in effect 50,000 AMD, advance still applied 20,000 AMD, and remaining on the whole purchase 30,000 AMD once, with the sentence that the remainder belongs to the whole purchase and is not assigned to this project. The page did not show the account name. After logout, cardviewer, who can view work and cannot read a purchase, opened the same project. The supplier-settlement section was absent. The account name was still absent.

The temporary Chrome, Vite on 5174, and the Testing API on 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed: 1 passed, 0 failed, 205 ms. `lithograph_beta_test` is setup-required with zero users. Development, both rehearsal pairs, `D:\LithographBetaFiles\rehearsal-backup`, and `D:\Lithograph ERP` were not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

## Previous slice — Supplier refunds

**M5e supplier refunds. Synthetic testing only. Not production-ready.** A supplier refund records money the supplier has already returned against one existing advance (A-FIN-13, A-FIN-40 through A-FIN-43). It posts one incoming movement to one existing AMD cash or bank account. That account may differ from the funding account. The advance still available is the effective deposit minus the unreleased applications minus the refunds still in effect. The purchase applied amount, the payable remainder, and the actual cost stay. A refund does not create a supplier credit, release an application, or change the payable.

`finance.record_supplier_refunds` is delegable. Catalog synchronization grants it to the Director role only. Posting, replay, and recovery require that permission, `finance.view_accounts`, and purchase-read eligibility. The permission does not record a deposit, apply an advance, record a supplier payment, or release an application. Those existing permissions do not record a refund. Correcting a refund requires an active Director, `finance.view_accounts`, and purchase-read eligibility. The record permission is neither sufficient nor required. A former or inactive supplier can return money on its own advance. That does not permit a new deposit or a new application.

A mistaken refund is voided or replaced only while it is the current refund, on the same advance and supplier. The original stays sealed. The reason and the unchecked A-FIN-33 confirmation are required. The replacement is checked after the old refund’s effect is removed. If voiding the refund would make a later account balance negative, the correction writes nothing. A later deposit correction must stay at or above the money still applied plus the money already refunded. Where no refund is in effect, the floor remains A-FIN-38.

The staff action is “Record supplier refund” on the existing advance detail. It shows the available AMD, the receiving account, the amount, and an explicit date, and it says that this records money already returned. An uncertain submission keeps the same request and key, offers the recovery read, and does not send a second POST. A refund recorder who cannot record a deposit can open the existing deposit list. An application-only read omits the funding account and the receiving account, including in the JSON. The balance is not on those reads.

Opening “Correct this refund” while that new-refund form is dirty asks before discarding it. Stay keeps the receiving account, the amount, and the date. Leave discards that draft and opens the selected correction. A clean form opens the correction directly. While the refund POST or its recovery is unresolved, the switch stays blocked and the original key stays. A recovery lookup that is not found yet says the outcome could not yet be confirmed. It does not say the refund was not recorded or the correction was not saved. Another read-only check uses the same key. A definite validation rejection stays editable.

Migration `20261120101405_AddSupplierRefunds` was added. The earlier finance migrations were not edited. The test host applied it to `lithograph_beta_test` only. This session did not migrate `lithograph_beta_dev`, `lithograph_beta_rehearsal`, or `lithograph_beta_rehearsal_restore`. The rehearsal fixtures `ORD-2026-000001` and `ORD-2026-000002` were not changed. `D:\Lithograph ERP` was not changed.

The order or project supplier-settlement card is proposed in `docs/reviews/supplier-settlement-card.md` and was not approved or started. A refund of a direct supplier payment and M6 customer refunds were not started. Recording a refund does not make the ERP ready for operational use (A-FIN-28). Q-24 is not answered. Formal Z1 is not complete.

`FinishProjectAsync` still returns its read outside the command snapshot. The detail page reloads. `DashboardMove` still receives the unused `unavailable` constant and does not use it to hide cards.

### Checks

`SupplierRefundTests` on `lithograph_beta_test` covers the 50,000 AMD deposit with 20,000 AMD still applied. A 15,000 AMD refund leaves available 15,000 AMD, applied 20,000 AMD, remaining 80,000 AMD, and actual cost 100,000 AMD, with one original outgoing movement and one incoming movement. A new 20,000 AMD refund from that state is rejected. Replacing the 15,000 AMD refund with 20,000 AMD leaves 10,000 AMD available. Reducing the deposit to 35,000 AMD is accepted. 34,999 AMD is rejected. A refund racing an application, two refunds, and a refund racing a deposit correction each leave one writer and one rejection. A fault before commit writes nothing, the same key then records one refund, a changed payload returns 422, and recovery does not add a second incoming movement. Removing `finance.record_supplier_refunds` makes replay and recovery forbidden and does not add a row. The same Director can still correct the refund. A user who holds only the record permission cannot post. A non-director who can record cannot correct. An application-only response omits both account ids and names and has no balance property.

The packet’s ceiling opening, 9,999,999,999,959,999 AMD, is above the legal opening maximum of 999,999,999,999 AMD. It was not created. `EffectiveHistoryTests.BackdatedSupplierRefund_BreachesTheLaterCeiling` starts from the legal running balance `MaximumBalance − 40,000` AMD, adds the 15,000 AMD refund on 2026-11-18 and a later 30,000 AMD receipt on 2026-11-19, and shows balances 9,999,999,999,974,999 AMD then 10,000,000,000,004,999 AMD. `FirstBreach` returns the later figure. The later receipt alone does not breach. That proves the walk. The command’s use of the same walk is the integration case that rejects a void after the receiving account has spent the refund. No constraint was weakened.

- `dotnet test Lithograph.slnx --nologo` from `backend` — exit 0. Unit tests: 356 passed, 0 failed, 2 seconds. Integration tests: 292 passed, 0 failed, 2 minutes 47 seconds.
- From `frontend`, after the last test-type annotation: `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 41 files and 281 tests in 33 seconds at the default timeout; `npm run build` exited 0 (`tsc -b` and `vite build`).
- From `frontend`, for the refund draft and recovery follow-up: `npx vitest run src/app/finance/SupplierRefundDraft.test.tsx` passed 9 tests; `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 41 files and 286 tests in 36 seconds at the default timeout; `npm run build` exited 0 (`tsc -b` and `vite build`). No backend or database command was run.

External Chrome used a temporary profile, with the debugger on `127.0.0.1:9335`, Vite on `http://127.0.0.1:5174`, and the Testing API on `http://127.0.0.1:5181` against `lithograph_beta_test` only. Ports 5173 and 5180 were not started. A 50,000 AMD deposit on Advance cash, opened 2026-11-01 at 200,000 AMD, had 30,000 AMD applied to a 100,000 AMD purchase and 10,000 AMD of that application released. The 15,000 AMD refund to Receiving bank, opened at 100,000 AMD, was posted and its response was dropped. The page kept the original request, disabled another refund POST, and the recovery read restored the one refund. The page sent one refund POST. After recovery: advance available 15,000 AMD, still applied 20,000 AMD, purchase already paid 20,000 AMD, remaining 80,000 AMD, actual cost 100,000 AMD, and no direct payment. Receiving bank history had one entry, `2026-11-27 · Supplier refund · in · 15000`, and the balance was 115,000 AMD. Advance cash history had one entry, `2026-11-10 · Supplier advance · out · 50000`, and the balance was 150,000 AMD. The bank history did not name the supplier. The purchase detail showed the same remaining, cost, available, and net applied figures.

A separate user, `refund-recorder`, held `finance.record_supplier_refunds`, `finance.view_accounts`, and `purchasing.record_purchases`. Cash & Bank showed the existing deposit and the refund form, and did not show “Record supplier deposit” or “Correct this refund”. The advance read included the receiving account name and did not include a balance. At 1366×768 and 1920×1080 the document scroll width matched the client width.

After those hosts were stopped, `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` from `backend` passed: 1 passed, 0 failed, 225 ms. `lithograph_beta_test` is setup-required with zero users.

The development database, Rehearsal Source, Restore, `D:\LithographBetaFiles\rehearsal-backup`, and fixtures `ORD-2026-000001` and `ORD-2026-000002` were not changed. `D:\Lithograph ERP` was not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

The browser did not itself replace the 15,000 AMD refund with 20,000 AMD, race a deposit correction, or sign in as an application-only user. Those cases are in `SupplierRefundTests`. The impossible opening was not posted to an account.

The next unauthorized work is a refund of a direct supplier payment and M6 customer refunds. Neither is started. M6 has a proposal at `docs/reviews/customer-cancellation-refunds.md`. That proposal is not approved. The supplier-settlement card is the current slice above.

## Previous slice — Supplier advances

**M5d supplier advances. Synthetic testing only. Not production-ready.** A deposit paid before a purchase exists is one outgoing movement from one existing AMD account (A-FIN-13, A-FIN-36 through A-FIN-39). Applying that deposit to a later purchase posts no second movement and does not change the actual cost. A mistaken application is undone by a release of a positive whole AMD amount. The original application stays sealed. A further release cannot exceed the remainder of that application. A replacement that stays at or above the amount still applied keeps the applications. A void requires that amount to be zero. A supplier refund is not that correction. The staff interface is included for synthetic testing.

`finance.record_supplier_advances` records the deposit. Posting, replay, and recovery require that permission, `finance.view_accounts`, and purchase-read eligibility. `finance.apply_supplier_advances` applies an existing advance. Posting, replay, and recovery require that permission and purchase-read eligibility. Applying does not require or grant account visibility. Neither permission grants the other. `finance.record_supplier_payments` is neither permission. Catalog synchronization grants both new codes to the Director role only. Releasing an application requires an active Director and purchase-read eligibility, and does not require `finance.view_accounts`. Correcting the deposit follows the payment-correction shape: an active Director, `finance.view_accounts`, and purchase-read eligibility.

The deposit names one active supplier company. An application names a purchase stored for that company. A contact is not eligible. An inactive company, or a company that has lost the Supplier role, is not eligible for a new deposit or a new application. A later correction of an existing deposit does not change the supplier.

A deposit locks the funding account. An application and a release lock the advance, then the payable, and do not lock an account. A correction locks the accounts, then the advance. A direct payment still locks the account, then the payable. The two commands meet on the payable. The unreleased portion of an application counts with effective direct payments. A released portion does not. Account history shows “Supplier advance” and does not show the supplier. Purchase details include that net amount in applied and remaining. The application response and its recovery do not include the funding account. Customer settlement was not changed.

Migrations `20261119203859_AddSupplierAdvances`, `20261120052506_AddSupplierAdvanceReleaseAmounts`, and `20261120064712_MoveSupplierAdvanceReleaseLimit` were added. `20261118192152_AddSupplierPayments` and `20261119025509_AddSupplierPaymentCorrections` were not edited. The test host applied the new migrations to `lithograph_beta_test` only. This session did not migrate `lithograph_beta_dev`, `lithograph_beta_rehearsal`, or `lithograph_beta_rehearsal_restore`. The rehearsal fixtures `ORD-2026-000001` and `ORD-2026-000002` were not changed. The test reset deletes advance rows, with user triggers disabled, before it deletes accounts, and its exception path enables those triggers again before it re-raises. That reset runs only against `lithograph_beta_test`.

Cash & Bank records a supplier deposit that has already been paid. The form shows the supplier, the funding account, a whole-AMD amount, and an explicit business date, and it says that recording the deposit does not create a purchase and does not instruct a bank to send money. Purchase details choose one available advance for that purchase’s supplier and enter the amount to apply. One response supplies the advance available, the purchase remainder, and the net amount already applied. Direct payments stay separate from advance applications. Staff do not paste an id or an idempotency key. A Director releases all or part of one application from that row, which shows the amount still releasable, or voids or replaces the deposit from its detail. Applying and releasing use only the advance routes. An ordinary dirty draft offers Stay or Leave. An uncertain financial submission keeps its key and request, does not send a second POST, and offers the existing recovery read. If the command succeeded and the detail refresh failed, the screen refreshes only.

The reads added for that interface are `GET /api/finance/supplier-advances/suppliers`, `GET /api/finance/supplier-advances`, and `GET /api/finance/supplier-advances/{id}`. Search, supplier, purchase, availability, and pages are applied on the server. Figures shown together come from one snapshot. An application-only caller completes the workflow, and those responses omit the funding account id, name, and balance. The deposit’s supplier list does not use the partner directory or grant account access. Inactive and former suppliers remain on the history and cannot receive a new deposit or application.

Supplier refunds and the order or project supplier-settlement card were not started. Recording an advance does not make the ERP ready for operational use (A-FIN-28). Q-24 is not answered. Formal Z1 is not complete.

`FinishProjectAsync` still returns its read outside the command snapshot. The detail page reloads. `DashboardMove` still receives the unused `unavailable` constant and does not use it to hide cards.

### Checks

The first `SupplierAdvanceTests` run reported Failed 6, Passed 1, Total 7. The six failures were Postgres `23001` in `AccessDatabaseFixture.ResetAsync`, on `DELETE FROM finance.accounts`, constraint `finance_supplier_advances_account_id_fkey`. The reset now deletes releases, applications, corrections, epochs, and advances, with user triggers disabled, before it deletes accounts. The rerun passed.

- `dotnet test tests\Lithograph.UnitTests\Lithograph.UnitTests.csproj --filter FullyQualifiedName~EffectiveHistoryTests --nologo --no-restore` from `backend` — exit 0. 17 passed, 0 failed, 149 ms.
- `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~SupplierAdvanceTests --nologo --no-restore` from `backend` — exit 0. 7 passed, 0 failed, 4 seconds. The seven facts are the 50,000 AMD deposit before a purchase, the 30,000 AMD application that leaves one 50,000 AMD movement and cost 100,000 AMD, the rejected 50,000 AMD application against a payable that already has 60,000 AMD paid, two purchases competing for one advance, a payment racing an application, a lost deposit and a lost application, the release and the correction that waits until the application is released, and the separate authorities and the active supplier company.
- `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter "FullyQualifiedName~SupplierPaymentTests|FullyQualifiedName~SupplierPaymentCorrectionTests|FullyQualifiedName~PaidNowTests|FullyQualifiedName~AccessAuthenticationTests" --nologo --no-restore` from `backend` — exit 0. 31 passed, 0 failed, 12 seconds.
- `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter "FullyQualifiedName~AccountTests|FullyQualifiedName~TransferTests|FullyQualifiedName~TransferCorrectionTests|FullyQualifiedName~PurchaseCorrectionTests" --nologo --no-restore` from `backend` — exit 0. 15 passed, 0 failed, 29 seconds.

The closeout then verified the partial release, the replacement that keeps applications, and the former supplier. Releasing 10,000 AMD of a 30,000 AMD application leaves 20,000 AMD applied, 30,000 AMD available, 80,000 AMD remaining, actual cost 100,000 AMD, and the original 50,000 AMD movement. A further release of 20,001 AMD is rejected by the command and by the database limit on that application. Purchase details show the net. A later 5,000 AMD release leaves 15,000 AMD applied. A direct payment and a purchase correction both count that remainder with the payment: 60,000 AMD paid makes 75,000 AMD applied, 85,001 AMD is rejected, a supplier total of 74,999 AMD is rejected, and 75,000 AMD is allowed. Replacing the 50,000 AMD deposit with 40,000 AMD while 30,000 AMD stays applied leaves 10,000 AMD available and keeps the application. Replacing it with 20,000 AMD, and voiding it, are rejected until 10,000 AMD is released. A move onto another account and date keeps the application, restores the original account, and is rejected when that history would go below zero. An inactive company, and a company that loses the Supplier role, cannot receive a new deposit or a new application. The recorded advance stays visible to an account viewer, and an authorized release and correction of that deposit still succeed. An application-only caller’s apply response, recovery, and purchase details do not contain the funding account id or name.

- `dotnet test Lithograph.slnx --nologo` from `backend` — exit 0. Unit tests: 353 passed, 0 failed, 2 seconds. Integration tests: 284 passed, 0 failed, 2 minutes 39 seconds.
- `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo --no-restore` from `backend` — exit 0. 1 passed, 0 failed, 219 ms. `lithograph_beta_test` is setup-required with zero users.

The staff-interface read `SupplierAdvanceTests.Reads_PageOnTheServer_HideTheAccountFromAnApplier_AndKeepFormerSuppliers` passed on `lithograph_beta_test`.

- `dotnet test Lithograph.slnx --nologo` from `backend` — unit tests passed: 353 passed, 0 failed. The integration run passed 284 and failed 1 of 285. `PurchasePrice_OmitsPurchaseFactsUnlessTheCallerCanReadThePurchase` found `155` inside `recordedAt` `2026-11-20T08:15:14.751554+00:00`. That assertion was not changed in that run. The integration project rerun passed: 285 passed, 0 failed, 2 minutes 58 seconds. The assertion was replaced afterward. Restricted purchase properties must be absent, and a timestamp or an id may contain those digits. `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~PurchasePrice_OmitsPurchaseFactsUnlessTheCallerCanReadThePurchase --nologo` from `backend` passed: 1 passed, 0 failed, 1 second. An authorized reader still sees `sourceLineTotal` `155`. That run reset `lithograph_beta_test` through the test guard and left the rows that test creates. Development, Rehearsal Source, Restore, the backup, and both fixtures were not changed.
- External Chrome on `http://127.0.0.1:5174`, proxying to the Testing API on `http://127.0.0.1:5181` and `lithograph_beta_test` only. A 50,000 AMD deposit was recorded for Paper mill on 2026-11-18 from Advance cash, opened 2026-11-01 at 200,000 AMD. A 100,000 AMD purchase on 2026-11-18 had recoverable tax unconfirmed and Paid now off. The 30,000 AMD application response was dropped after the server committed it. The original recovery read restored one application and did not post a second one. Releasing 10,000 AMD then showed, on the purchase: advance available 30,000 AMD, net applied 20,000 AMD, already paid 20,000 AMD, remaining 80,000 AMD, actual cost 100,000 AMD, and no direct payment. Account history showed one line, `2026-11-18 · Supplier advance · 50,000 AMD · sequence 1 · balance 150,000 AMD`. The history response had one entry, direction `out`, label `Supplier advance`, amount `50000`. The line did not name the supplier. The account balance was 150,000 AMD.
- A separate user, `advance-applier`, held only `finance.apply_supplier_advances` and `purchasing.record_purchases`. `GET /api/finance/accounts` returned 403. The advance selection for the second purchase was `available` `30000`, `purchaseApplied` `0`, `purchaseRemaining` `100000`, `purchaseActualCost` `100000`, with no `accountId`, `accountName`, `balance`, or account name. The application response was `amount` `10000`, `available` `20000`, `applied` `10000`, `remaining` `90000`, and also omitted those account fields. The screen showed the advance, the application, and no funding account. After that application, the first purchase was still applied `20000`, remaining `80000`, actual cost `100000`, payments `0`, one application, and the account still had the one outgoing movement.
- The same Chrome window was measured at 1366×768 and 1920×1080 on the purchase, the cash account, and the application-only purchase. The document did not overflow horizontally and the new controls were not clipped. At 1366 the purchase date wraps in the existing table, and the cash history line starts at the bottom of the account panel.
- After those hosts were stopped, `dotnet test tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --filter FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers --nologo` from `backend` passed: 1 passed, 0 failed, 393 ms. `lithograph_beta_test` is setup-required with zero users.

From `frontend`, after the last interface change: `npx eslint . --max-warnings 0` exited 0; `npx tsc -b --pretty false` exited 0; `npx vitest run` passed 40 files and 277 tests in 36 seconds; `npm run build` exited 0 (`tsc -b` and `vite build`).

The development database, Rehearsal Source, Restore, `D:\LithographBetaFiles\rehearsal-backup`, and fixtures `ORD-2026-000001` and `ORD-2026-000002` were not changed. `D:\Lithograph ERP` was not changed. The untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched. Ports 5173 and 5180 were not started. The temporary Chrome, Vite on 5174, and the Testing API on 5181 were stopped before the final reset.

M5e is the current slice above. The order or project supplier-settlement card stayed outside M5d.

## Previous slice — Supplier-payment correction

**Supplier-payment correction. Not production-ready.** A mistaken supplier payment can be voided, or its account, amount, and business date can be replaced (A-FIN-30 through A-FIN-35). The command is `finance.correct_supplier_payment`. It applies to a payment recorded on its own and to a payment entered through Paid now. The original purchase, its cost, the sealed payment, and the completed purchase or payment command stay. Replaying the original Paid now request after a void returns that purchase and does not recreate the payment. A later supplier-payment command is a different key. Changing the target purchase or supplier is rejected.

Posting, replay, and recovery require an active Director, `finance.view_accounts`, and purchase-read eligibility. `finance.record_supplier_payments` is neither sufficient nor required. The ordinary payment grant does not have to be held.

Migration `20261119025509_AddSupplierPaymentCorrections` was added. `20261118192152_AddSupplierPayments` was not edited. The test host applied the new migration to `lithograph_beta_test` only. This session did not migrate the development database.

A Paid now command can commit and then lose payment authority before its result is read. That response is forbidden and contains no purchase data. The new-purchase form keeps the original request and key, blocks another purchase POST, and offers a read-only check. A forbidden check keeps the key. A check that cannot find the purchase yet does not say the purchase was not recorded. After the authority returns, the same purchase is recovered. A validation failure still clears the key and stays editable. The standalone payment response reads the payable, the payment rows, and the correction chain in one snapshot. Purchase details already had their own snapshot, and this read does not open a second one inside it.

The purchase dialogs on an order and a project use one close path for Close, Escape, and the backdrop. A clean form dismisses. An ordinary unsaved edit asks once to stay or leave. Staying keeps every field. Leaving discards only the purchase draft, including when the order or project title underneath is unsaved. An unresolved supplier payment does not offer Leave, does not discard the original request, and does not send another POST. The next purchase does not keep the previous draft or lock.

Supplier advances are the current slice above. Supplier refunds and the order or project settlement card stay outside it. Recording or correcting a payment does not make the ERP ready for operational use (A-FIN-28).

`FinishProjectAsync` still returns its read outside the command snapshot. The detail page reloads. `DashboardMove` still receives the unused `unavailable` constant and does not use it to hide cards.

### Checks

- Before the purchase-dialog fix, Escape on a dirty new purchase showed no stay-or-leave dialog. Escape on a dirty purchase opened from an order, and from a project, closed that purchase without asking. Escape on an unresolved supplier payment showed no Stay dialog. After the fix, frontend checks exited 0. `npm run lint` had 0 warnings. `npm run typecheck` exited 0. `npm test` exited 0: 38 files, 267 tests, 34.20 seconds. `npm run build` exited 0. The chunk is `dist/assets/index-BKDQLeMd.js`, 1,085.14 kB, gzip 303.18 kB. The existing chunk-size warning remains. No migration and no database reset.

- Before the snapshot fix, `PaymentResponse_KeepsAppliedAndRemainingInOneSnapshot` failed: applied `120000`, remaining `-20000`. The Paid now authority regression passed on the first run: the committed purchase was hidden, and restoring the authority returned that one purchase. After the fix, those two regressions passed. `dotnet test Lithograph.slnx` from `backend` then exited 0. Unit tests: 329 passed, 0 failed, 1 second. Integration tests: 270 passed, 0 failed, 2 minutes 32 seconds. The suite still covers the correction facts: a void of a 60,000 AMD Paid now payment, replay of that purchase command without a second payment, a cash-to-bank replacement, a backdated replacement rejected with nothing written, a rejected change of purchase or supplier, a 100,000 AMD payable with payments of 60,000 and 30,000 where replacing the first with 70,000 is allowed and 80,000 writes nothing, a voided replacement that leaves the applied amount at 0, one correction recovered after a lost response, a rollback before commit, and the Director, account-view, and purchase-read gates.

- Before the form fix, the Paid now permission test showed the server text `Secret mill 90000` and did not keep the check. After the fix, frontend checks ran after the backend suite: `npm run lint` exit 0 with 0 warnings. `npm run typecheck` exit 0. `npm test` exit 0: 38 files, 263 tests, 40.63 seconds. `npm run build` exit 0. The chunk is `dist/assets/index-B7ktmD99.js`, 1,084.91 kB, gzip 303.08 kB. The existing chunk-size warning remains.

- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after those checks: 1 passed, 0 failed, 214 ms. `lithograph_beta_test` is setup-required with zero users. The development database was not migrated or reset.

### Browser session

These observations are the supplier-payment correction check. The recovery follow-up did not open a browser. They are separate from the automated counts above.

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only, hosting environment Testing). External Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1 on port 9333.

Chrome mill was the supplier. Chrome cash and Chrome bank each opened at 100,000 AMD on 2026-10-01. A Paid now purchase dated 2026-10-15 for 100,000 AMD took 60,000 AMD from Chrome cash on 2026-11-18. After the void, the purchase remained. Supplier total 100,000 AMD, actual cost 100,000 AMD, supplier payable 100,000 AMD, already paid 0 AMD, remaining 100,000 AMD. The voided line stayed on the purchase. At 390px width the page text still included that voided line, already paid 0 AMD, and remaining 100,000 AMD. Chrome cash then showed balance 100,000 AMD and “No posted movements.” There was no dated Supplier payment line.

A later Paid now payment of 60,000 AMD from the same cash was replaced with Chrome bank for 60,000 AMD on 2026-11-18. The payable stayed 100,000 AMD, already paid stayed 60,000 AMD, and remaining stayed 40,000 AMD. The purchase showed the replacement onto Chrome bank. Chrome cash returned to balance 100,000 AMD and “No posted movements.” Chrome bank showed balance 40,000 AMD and one history line: `2026-11-18 · Supplier payment · 60,000 AMD · sequence 1 · balance 40,000 AMD`. The combined AMD balance was 140,000.

Earlier attempts in the same browser session created extra purchases before those checks completed. Those rows were on the test database only. The session did not retarget a purchase, and it did not open an advance, a refund, or a settlement card.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. The parent process did not retain `ConnectionStrings__Lithograph`, `ASPNETCORE_ENVIRONMENT`, or `LITHOGRAPH_API_PROXY`. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed: 1 passed, 0 failed, 309 ms. `lithograph_beta_test` is setup-required with zero users. The development database was not reset and this session did not write to it. `D:\Lithograph ERP` was not changed. Ports 5173 and 5180 were down and were not started. The empty untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

Operational restriction: A-FIN-28. Recording or correcting a supplier payment does not make the ERP ready for operational use.

## Previous slice — Paid now on Record purchase

**Paid now on Record purchase. Not production-ready.** Paid now is the optional last step of recording a purchase (A-PUR-07, A-FIN-26…A-FIN-29). It starts off. With it off, the purchase and the supplier payable are recorded and no payment is created. A caller who can record purchases but cannot record a supplier payment can still use that path. With it on, the form requires one existing AMD funding account, a positive whole AMD amount no greater than the supplier payable, and an explicit payment business date. Partial and full amounts are allowed. The page says this records money already paid and does not instruct a bank to send money, that a mistaken payment stays posted in this checkpoint, and that the payment applies to the supplier total, not the actual cost.

One purchase command, one permanent idempotency claim, and one commit. The purchase workflow uses the M5a payment writer after it has taken the locks. It does not call the public supplier-payment command, and the browser does not send a second request. A paid purchase locks the new purchase, then the funding account, then the payable, before the purchase, payable, and payment writes. The unpaid path is unchanged. The historical unpaid fingerprint does not gain payment fields. A paid request adds the account, the amount, the currency, and the payment date. Recovery reads the original command's resource type, `purchase` or `purchase-with-payment`. It does not infer a payment from the purchase's current paid balance, so a later M5a payment does not change an unpaid purchase command.

A forged payment from a caller who cannot pay is rejected before the claim. Replay and recovery of a paid command recheck purchase-recording authority and the three M5a payment gates. Confirmed recoverable tax still requires the Director role. If payment validation or posting fails, the command leaves no purchase, payable, payment, application, movement, or completed claim. The form keeps the lines and the entered payment fields editable. The user can turn Paid now off and submit again. After an uncertain response, the original key and request stay on the page. New purchase and in-app navigation that would discard them are blocked, and the page offers a read-only check. If the purchase is stored and its details cannot be refreshed, the page offers refresh only. A payment recorded against an existing purchase keeps the M5a recovery behavior from `6f23499`.

At this checkpoint a mistaken payment stayed posted. The correction proposal had not been approved. That correction is the current slice above. Supplier advances, supplier refunds, and the order or project settlement card were not started. No migration was added in this checkpoint. `20261118192152_AddSupplierPayments` was not edited.

`FinishProjectAsync` still returns its read outside the command snapshot. The detail page reloads. `DashboardMove` still receives the unused `unavailable` constant and does not use it to hide cards.

### Checks

- `dotnet test Lithograph.slnx` from `backend` — exit 0. Unit tests: 328 passed, 0 failed, 1 second. Integration tests: 264 passed, 0 failed, 2 minutes 33 seconds. An earlier full run failed one movement-order assertion because the frozen clock gave those rows the same timestamp. The assertion now compares the movement amounts, and this rerun passed. The run covers an unpaid purchase, a 60,000 AMD payment on a 100,000 AMD purchase, a full payment, confirmed recoverable tax of 20,000 AMD that leaves actual cost 80,000 AMD while the payable stays 100,000 AMD and 60,000 AMD stays applied, overpayment, insufficient funds, a historical deficit, a recorder forging payment fields, two purchases competing for one account, rollback after the purchase write, the payable write, and the payment write, one purchase and one payment after a dropped response, rejection of a changed account, amount, or payment date on that key, revoked authority, and an unpaid purchase that is paid later by a separate M5a command without changing the original claim.

- Frontend: `npm run lint` exit 0. `npm run typecheck` exit 0. One `npm test`, while the machine was still busy, timed out three existing tests at the default 5000 ms: `asks before replacing a dirty draft with the published version`, `does not carry a correction draft onto the next transfer`, and `does not approve after a failed or conflicting save until the order is loaded again`. The timeout was not raised. The rerun alone passed: 37 files, 260 tests, 35.77 seconds. `npm run build` exit 0. The chunk is `dist/assets/index-C0FPzrnL.js`, 1,078.12 kB, gzip 301.67 kB. The existing chunk-size warning remains.

### Browser session

These observations are separate from the automated counts above.

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only, hosting environment Testing). External Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1 on port 9333. No screenshot was taken.

The new-purchase form was opened with Paid now on. At 1366×768 the document did not overflow horizontally (`scrollWidth` 1351, `clientWidth` 1351). The form's scroll height was 1542. At the top, Save was visible (top 330, bottom 366). Paid now (top 1206), the funding account, the payment amount, and the payment date were below the fold. After scrolling the payment date into view, those four controls were fully visible and Save was above the viewport. At 1920×1080 the document did not overflow horizontally (`scrollWidth` 1905, `clientWidth` 1905). The form's scroll height stayed 1542. At the top, Save was visible and the payment controls were still below the fold. After scrolling the payment date into view, the funding account, amount, and date fit (date bottom 1055) and Save was above the viewport. Both sizes showed “This records money already paid. It does not instruct a bank to send money.”, “A mistaken payment stays posted in this checkpoint. It cannot be corrected here.”, and “This payment applies to the supplier total, not the actual cost.”

A 100,000 AMD purchase paid with 60,000 AMD on 2026-11-18 showed supplier total 100,000 AMD, supplier payable 100,000 AMD, already paid 60,000 AMD, remaining 40,000 AMD, actual cost 100,000 AMD, and one payment line for 60,000 AMD on that cash account. The account row showed balance 40,000 AMD and opening `2026-10-01 · 100,000 AMD`. That save was one purchase POST. No supplier-payment POST was sent.

An overpayment of 100,001 AMD showed “This payment is more than the amount still owed.” The heading stayed “New purchase”. Paid now stayed on. The amount 100001 and the supplier line total 100000 stayed editable. That supplier's purchase count stayed 1.

Chrome then aborted one committed purchase POST for 20,000 AMD. The page showed “This purchase may still be saving. Check the original save before changing it. The purchase and its payment are saved together.” New purchase showed “Stay on this purchase” and “This purchase is still unresolved. Stay on this page until it is confirmed.” The only button was Stay. Cash & Bank showed the same dialog, and the heading stayed “New purchase”. The check restored supplier payable 100,000 AMD, already paid 20,000 AMD, remaining 80,000 AMD, actual cost 100,000 AMD, and one payment line for 20,000 AMD. The supplier then had two purchases. The session sent three purchase POSTs and no supplier-payment POST.

A later history read of the same account, after the recovered payment, showed `2026-11-18 · Supplier payment · 60,000 AMD · sequence 1 · balance 40,000 AMD` and `2026-11-18 · Supplier payment · 20,000 AMD · sequence 2 · balance 20,000 AMD`. The balance on screen was 20,000 AMD. Sequence 1 is the partial payment. Sequence 2 is the recovered purchase.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after the connection overrides were cleared: 1 passed, 0 failed. `lithograph_beta_test` is setup-required with zero users. The development database was not reset and this session did not write to it. `D:\Lithograph ERP` was not changed. Ports 5173 and 5180 were down and were not started. The empty untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

Operational restriction at this checkpoint: A-FIN-28. A mistaken supplier payment stayed posted. The correction is the current slice above.

## Previous slice — M5a one supplier payment

**M5a one supplier payment. Not production-ready.** A caller who holds `finance.record_supplier_payments`, `finance.view_accounts`, and purchase-read eligibility can record money already paid from one existing AMD cash or bank account against one existing purchase payable (A-FIN-26, A-FIN-13, A-FIN-28, A-FIN-29). One command writes one immutable payment, one application to that payable, and one outgoing movement. The purchase total, the payable face amount, the actual cost, and the cost allocations stay unchanged. Several independent payments may settle the same payable. One command does not split its amount across accounts.

A purchase correction that would reduce the supplier total below the amount already applied is rejected and writes nothing. Equality is allowed when A-PUR-27 also passes. The rejection creates no supplier credit (A-FIN-27). The command locks the account, then the same payable lock used by a purchase correction, and rereads. Applications and supplier-total adjustments share `payment_epoch` on that obligation. An insert that would leave the applied sum above the payable is rejected in the database at Read Committed and at Repeatable Read. At commit, the payment, its application, and its movement must agree on amount, currency, account, direction, date, and parent.

The form is on the posted purchase, and on job costs when the caller has all three gates. It shows the supplier, the payable total, the amount already paid, and the amount remaining. It requires a funding account, a positive whole AMD amount, and an explicit business date. The account choices show the name and kind, not the balance. The page says this records money already paid and does not instruct a bank to send money, and that a mistaken payment cannot be corrected here. A purchase reader who cannot view accounts sees the applied and remaining amounts and does not see the funding account or a balance. Cash & Bank history labels the movement “Supplier payment” and does not show the supplier, the purchase, a note, or a link. The running balance stays on that history.

The original request and key are kept when the response is lost. A second submit stays disabled. “Check whether the payment was recorded” reads that same request back. Replay and recovery recheck the actor and all three permissions. A changed payload is rejected and writes nothing. Another actor’s key is not returned.

A mistaken payment stays posted. This checkpoint is for test data. An append-only correction is required before operational use. A supplier refund is not that correction (A-FIN-28). At this M5a checkpoint, Paid now, payment correction, supplier advances, supplier refunds, the order or project settlement card, and M6 were not implemented. The next authorized slice was the rest of M5. Paid now is the previous slice above, and the supplier-payment correction is the current slice.

`FinishProjectAsync` still returns its read outside the command snapshot. The detail page reloads. `DashboardMove` still receives the unused `unavailable` constant and does not use it to hide cards.

### Checks

- Backend, sequential, from `backend`: `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj` — exit 0, 327 passed, 0 failed, 1 second. `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj` — exit 0, 260 passed, 0 failed, 2 minutes 30 seconds. These are the two test projects in `backend\Lithograph.slnx`. The run starts from a 100,000 AMD purchase with actual cost 100,000. A 30,000 AMD cash payment leaves 70,000 AMD. An unfunded 30,000 AMD bank payment is rejected and 70,000 AMD remains. A funded 30,000 AMD bank payment leaves 40,000 AMD, the actual cost stays 100,000 AMD, and each account has one outgoing supplier-payment movement. The same run covers two 60,000 AMD payments from different accounts, a payment racing a supplier-total reduction in both commit orders, two purchases competing for one account, the database backstop at Read Committed and Repeatable Read, a backdated payment that would cause a historical deficit, mismatched and incomplete rows, rollback between the three writes, one financial effect after a dropped response, a changed payload, revoked permissions, and another actor’s recovery attempt.

- Frontend: `npm run lint` exit 0. `npm run typecheck` exit 0. The first `npm test`, while the development migration was also running, timed out the existing order test `does not approve after a failed or conflicting save until the order is loaded again` at 5034 ms. The timeout was not raised. The isolated rerun passed: 37 files, 249 tests, 35.47 seconds. `npm run build` exit 0. The chunk is `dist/assets/index-B98cD6dM.js`, 1,072.63 kB, gzip 300.19 kB. The existing chunk-size warning remains.

### Browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only, hosting environment Testing). External Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1 on port 9333.

A purchase of 100,000 AMD for Browser mill two had actual cost 100,000 AMD. Petty cash two opened at 100,000 AMD. Operating bank two opened at 0. At 1366×768 the document did not overflow horizontally (`scrollWidth` 1351, `clientWidth` 1351). The record button sat below the fold (top 901.5, bottom 938) and was used after scrolling. The form showed “This records money already paid. It does not instruct a bank to send money.”, “A mistaken payment stays posted in this checkpoint. It cannot be corrected here.”, the supplier, payable total 100,000 AMD, already paid 0, remaining 100,000 AMD, and actual cost 100,000 AMD. The account choices were “Operating bank two (bank)” and “Petty cash two (cash)”, with no balance.

Recording 30,000 AMD from Petty cash two on 2026-11-18 left remaining 70,000 AMD, applied 30,000 AMD, payable 100,000 AMD, actual cost 100,000 AMD, and one “Supplier payment” label on the cash account.

An unfunded 30,000 AMD payment from Operating bank two returned HTTP 400. The page showed “Operating bank two: This payment would take the account below zero.” The amount, account, and date stayed filled. Remaining stayed 70,000 AMD, actual cost stayed 100,000 AMD, and the purchase still had one payment.

After a 30,000 AMD transfer from cash to the bank, a 30,000 AMD bank payment left remaining 40,000 AMD, actual cost 100,000 AMD, allocated 0, and one supplier-payment movement on each account. The cash balance was 40,000 AMD. The bank balance was 0.

Chrome aborted one committed response for a further 10,000 AMD cash payment. The record button stayed disabled and “Check whether the payment was recorded.” was shown. The purchase already had three payments and 70,000 AMD applied. The check restored remaining 30,000 AMD. Actual cost stayed 100,000 AMD. The cash account then had two supplier-payment movements. One response was dropped, and the payment was not posted twice.

At 1920×1080 the document did not overflow horizontally (`scrollWidth` 1905, `clientWidth` 1905). The record button was inside the viewport (top 427.5, bottom 464). The page showed remaining 30,000 AMD, actual cost 100,000 AMD, and the meaning sentence. One screenshot was taken at each size and was not retried. Both show the payment form after those payments, already paid 70,000 AMD, remaining 30,000 AMD, and the record button disabled until the fields are filled. The 1920 screenshot also shows actual cost 100,000 AMD and unallocated remainder 100,000 AMD.

Signed in with only `finance.view_accounts`, Petty cash two history showed `2026-11-18 · Supplier payment · 30,000 AMD · sequence 1 · balance 70,000 AMD` and `2026-11-18 · Supplier payment · 10,000 AMD · sequence 3 · balance 30,000 AMD`. The page did not name the supplier, did not show the purchase id, did not show a purchase link, and did not show Record supplier payment. Purchasing did not show the purchase or the account.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after the connection overrides were cleared. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. Migration `20261118192152_AddSupplierPayments` is applied on `lithograph_beta_dev` and on `lithograph_beta_test`, and neither list shows a later pending migration. No sample payment was written to the development database. `D:\Lithograph ERP` was not changed. Ports 5173 and 5180 were not started. The empty untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

Operational restriction at this checkpoint: A-FIN-28. A mistaken supplier payment stayed posted. The correction is the current slice.

### Recovery navigation

An ordinary unsaved payment draft still asks Stay or Leave, and Stay keeps the entered fields. From the first submit until the outcome is definite, the original purchase, idempotency key, and request stay together. New purchase, Close, opening another purchase, a Purchasing tab, and an application link are blocked and explain why. They do not discard the request, and a late response does not replace another purchase. There is no browser storage and no recovery after the browser is closed.

If the payment is stored and the purchase-details read fails, the page says “Payment recorded; purchase details could not be refreshed.” and offers a read-only refresh. That failure does not become a rejected payment and does not send another payment. An inconclusive check says “We couldn’t confirm whether this payment was recorded.” and keeps the same key and the check action. A permission failure or a result for another purchase keeps the request and does not show those details. A validation rejection from the original payment still leaves the fields editable.

- Frontend, after this correction: `npm run lint` exit 0. `npm run typecheck` exit 0. `npm test` at the default timeout exit 0: 37 files, 255 tests, 34.38 seconds. `npm run build` exit 0. The chunk is `dist/assets/index-7ZSeNBjd.js`, 1,074.89 kB, gzip 300.92 kB. The existing chunk-size warning remains. The timeout was not raised. No backend or migration change.

### Recovery browser check

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). External Google Chrome used a new temporary profile. No screenshot was taken.

A 100,000 AMD purchase for Recovery mill had actual cost 100,000 AMD. Recovery cash opened at 100,000 AMD. Chrome aborted one committed 30,000 AMD payment response. “Check whether the payment was recorded.” was shown. New purchase then showed “Stay on this purchase” and “This supplier payment is still unresolved. Stay on this purchase until it is confirmed.” There was no Leave action. The new-purchase form did not open. The check action and Recovery mill remained. Stay, then the check, showed remaining 70,000 AMD for Recovery mill. The stored purchase had one payment, 30,000 AMD applied, 70,000 AMD remaining, and actual cost 100,000 AMD.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after the connection overrides were cleared. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. `D:\Lithograph ERP` was not changed. The empty untracked file `backend/CustomerSettlementAuditReproducers.cs` was left untouched.

## Previous slice — M4d customer credit

**M4d customer credit. Not production-ready.** Superseded as the current slice by M5a above. A Director can confirm a price reduction below effective receipt allocations. The server releases the newest posted allocations first, in part on the last one, and leaves that money unapplied for the same customer (A-PRC-20, A-FIN-19). The price version, the receivable adjustment, and the releases commit together. No account movement is written. Refund due, supplier payments, fees, employee settlements, and reconciliation are not implemented. Charges, receivable write-down, and refund authorization stay open in Q-10. A lost approval response on the manual order form or the project form can be recovered without a second approval. The next checkpoint is M5, and it was not started. The decision packet is `docs/reviews/supplier-settlement-foundation.md`. It does not approve Q-18 and it does not authorize an implementation.

The manual order command, the calculation-sourced order command, and the project command use the same credit path. There is no second price command and no new screen. A tax-only change adds no adjustment and no release. A reduction that stays at or above the allocated sum needs no confirmation. A reduction below that sum without the server's confirmation token is rejected and writes nothing. A token that does not match the plan read after the locks is rejected. The command does not apply a different plan.

The preview is read-only. It shows the current and proposed prices, the effective allocation, the excess, the releases, the customer, and the sentences “The excess will remain as unapplied credit for this customer. No refund will be recorded.” and “No money moves.” Changing the amount, tax, or reason clears the preview and keeps the entered values. Cancel closes the preview and keeps those values. A dirty work draft still blocks approval. Saving work does not approve the price.

The lock plan is the work lock, then the receipts with a positive net, then the obligation. If that receipt set grows while the locks are taken, the command returns 409 and writes nothing. Releases are appended `price_change` rows and are flushed before the adjustment, so the immediate allocation check still sees the previous obligation total. The deferred floor trigger checks both at commit. Those triggers were not changed. No migration was added. `price_change` and the allocation floor already existed.

`FinishProjectAsync` still returns its read outside the command snapshot. The detail page reloads. That read was not changed. `DashboardMove` still receives the unused `unavailable` constant and does not use it to hide cards.

### Checks

- `dotnet test backend\Lithograph.slnx` — exit 0. Unit tests: 325 passed, 0 failed, about 1 second. Integration tests: 251 passed, 0 failed, 2 minutes 44 seconds. This includes the 150,000 / 120,000 / 100,000 release, newest-allocation order, partial release, ordinary reductions, tax-only change, the calculation-sourced path, the project path, stale confirmation, concurrent allocation, rollback at each write, same-key recovery, and the allocation triggers.
- Frontend: `npm run lint` exit 0. `npm run typecheck` exit 0. One `npm test` run while the backend suite was also running timed out the existing Cash & Bank test `does not carry a correction draft onto the next transfer` at 5111 ms. The timeout was not raised. The isolated rerun passed: 36 files, 242 tests, 31.51 seconds. `npm run build` exit 0. The chunk is `dist/assets/index-DHI-wAxD.js`, 1,064.08 kB, gzip 298.05 kB. The existing chunk-size warning remains.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only, hosting environment Testing). External Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1. This was not the embedded browser.

At 1366×768 the director opened a standalone order priced at 150,000 AMD with 30,000 allocated from Desk cash and 90,000 from City bank. Changing the quantity to 9 disabled Approve price and kept the entered 100,000 AMD, Includes tax, and the reason. Discard restored the quantity and kept those fields. Approve price showed the proposal: current 150,000, proposed 100,000, allocated 120,000, excess 20,000, customer North Press, and “Release 20,000 AMD from City bank,” with both credit sentences. Cancel closed that proposal and kept the fields. Confirming it settled the order at 100,000 AMD. The cash receipt stayed 30,000 allocated and 0 unapplied. The bank receipt became 70,000 allocated and 20,000 unapplied. Desk cash stayed 30,000 AMD and City bank stayed 90,000 AMD.

A second standalone order, previewed at 20,000 excess, received another 10,000 allocation before confirmation. The page showed “This credit release changed. Review it again before approving the price.” and a refreshed 30,000 excess. The entered amount and reason stayed. The agreed price stayed 150,000 AMD and the original receipt stayed fully allocated.

At 1920×1080 a project priced at 90,000 AMD with 80,000 allocated from Desk cash was reduced to 70,000 AMD. The proposal released 10,000 AMD from Desk cash. Confirmation settled the project. The receipt became 70,000 allocated and 10,000 unapplied. The cash and bank balances did not change.

The financial column overflowed vertically and not horizontally at both sizes, on the order and on the project. Approve price was reachable after scrolling that column. This session exercised the preview, the stale confirmation, and the committed reductions. Lost-response recovery for the manual and project forms is recorded in the correction below.

After that credit session, the temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after those connection overrides were cleared. `lithograph_beta_test` was left setup-required with zero users. The development database was not reset. `D:\Lithograph ERP` was not changed. The development frontend on port 5173 was left running and returned 200. The Development API was restarted on `http://localhost:5180` from the Release build, hosting environment Development. `/health/live` 200 and `/health/ready` 200.

### Price-approval recovery

The manual order form and the project form keep the original request, idempotency key, and confirmation token when the outcome is uncertain. The price fields stay locked. A second approval is not sent. The Director can retry that request or choose “Check whether the price was approved.” The lookup is the existing price-approval read for the signed-in actor and the command that stored the key. The page applies it only when the returned order or project is the record on screen. A lookup that fails, including a permission failure, or a lookup that names another record, leaves the held request available. A definite validation rejection clears the held request and leaves the amount, tax treatment, and reason editable. A newer local work draft stays in the form. Saving that draft does not approve the price. The server checks the active Director permission again on the lookup and on a retry.

An approval stored before the confirmation joined the fingerprint still matches a retry of that same request when the confirmation is absent. The stored hash is left unchanged, and the retry reads the committed price version. A supplied confirmation, or any other changed payload, on that key is rejected as a reused key and writes nothing. The lookup can still return the approval already stored for that actor, command, and key. A required credit confirmation stays required. The calculation-sourced command uses the same match. Its acceptance form already kept its own request.

After a committed response is dropped and then recovered, that approval has one price version, one set of allocation releases, and no account movement. The integration proof reduces a manual order from 150,000 AMD to 100,000 AMD and releases 20,000 AMD from a 120,000 AMD allocation, then reduces a project from 90,000 AMD to 70,000 AMD and releases 10,000 AMD from an 80,000 AMD allocation. A reader without price authority receives 403 on the lookup and on the retry, and the version, release, and balance counts stay unchanged.

`FinishProjectAsync` still returns its read outside the command snapshot. The detail page reloads. `DashboardMove` still receives the unused `unavailable` constant and does not use it to hide cards. Q-10 charges, receivable write-down, and refund authorization stay open. M5 was not started. No migration was added.

### Recovery checks

- `dotnet test backend\Lithograph.slnx` — exit 0. Unit tests: 325 passed, 0 failed, about 1 second. Integration tests: 254 passed, 0 failed, 2 minutes 21 seconds. The connection overrides were clear. This includes the legacy fingerprint replay for a manual order, a project, and a calculation acceptance, the rejection of a confirmation or a different amount on a legacy key, and the dropped committed response for both credit releases.
- Frontend, after `resolvePriceApproval` was added to `ProjectClient`: `npm run lint` exit 0. `npm run typecheck` exit 0. `npm test` at the default timeout exit 0: 36 files, 245 tests, 33.58 seconds. `npm run build` exit 0. The chunk is `dist/assets/index-CwxazzRO.js`, 1,066.41 kB, gzip 298.66 kB. The existing chunk-size warning remains. The timeout was not raised. The page tests cover a lost order response with a failed lookup and a lookup for another order, a lost project response, a kept local title, and a validation rejection that leaves the project form editable.

### Recovery browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only, hosting environment Testing). External Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1 on port 9333. The viewport was 1366×768. No screenshot was taken.

The director priced a standalone order at 150,000 AMD, allocated 120,000 AMD from City bank, priced a project at 90,000 AMD, and allocated 80,000 AMD from the same account. The account opening was 0, so the balance before the reductions was 200,000 AMD. Chrome aborted the committed approval response for each reduction. On the order, the local title was changed to “Poster revised” and “Check whether the price was approved” restored 100,000 AMD. The title field kept “Poster revised”. The saved order stayed “Poster”, with price versions 1 and 2, and settlement settled. Its receipt was 100,000 AMD allocated and 20,000 AMD unapplied, with kinds `allocate` and `price_change`. On the project, the local title was changed to “Install revised” and the check restored 70,000 AMD. The title field kept “Install revised”. The saved project stayed “Install”, with price versions 1 and 2, and settlement settled. Its receipt was 70,000 AMD allocated and 10,000 AMD unapplied, with the same two kinds. The balance stayed 200,000 AMD. Two committed responses were dropped. This session did not exercise a failed lookup, a validation rejection, a legacy fingerprint, or the calculation acceptance screen. Those paths are in the checks above.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after those connection overrides were cleared. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. `D:\Lithograph ERP` was not changed. Ports 5173 and 5180 were not listening, and this correction did not start them.

## Previous slice — G1–G4 settlement decisions

**G1–G4 settlement decisions. Not production-ready.** Superseded as the current slice by M4d above. Customer credit is now implemented. Refunds, supplier payments, fees, employee settlements, and currency conversion were not implemented here. Charges, receivable write-down, and refund authorization stay open in Q-10.

A-SET-02 keeps settlement `unavailable` while cancellation treatment is pending and the remaining amount is zero. The price, the receivable, and the allocations stay. Cancelled derived status keeps its precedence. A-FIN-24 rejects a receipt replacement that would keep a positive allocation on that receivable, including a same-customer replacement. The command does not release or carry those allocations. An authorized user can release them first. A rejected replacement leaves the original receipt, its allocations, the account history, and the balances unchanged. A-CMP-08 confirms that a caller with the existing finish authority may finish a project explicitly when every child is cancelled. The project is not finished automatically, and that finish does not change the project price, debt, allocations, or settlement. An unfinished non-cancelled child still blocks finish. A-FIN-25 allows a correction to name the customer already stored on the receipt after that customer loses the Client role. A new receipt for an ineligible customer stays rejected. Naming a different customer still uses the current eligibility check. Historical eligibility does not bypass A-FIN-24.

The pending-allocation check runs in `RestateAllocationsAsync` after the work, account, receipt, and receivable locks and after the obligation is reloaded. A fully released receipt has a zero net, and that zero is not written as an allocation row. `RequireCorrectionCustomerAsync` compares the requested customer with the locked receipt. One receipt or transfer read walks only that chain, and the ledger starts from the movements on the requested accounts. The walk uses the existing unique indexes `finance_receipt_corrections_target_receipt_uq`, `finance_receipt_corrections_replacement_receipt_uq`, `finance_transfer_corrections_target_transfer_uq`, and `finance_transfer_corrections_target_correction_uq`. No new index was required and no migration was added. Recognized finance trigger messages map to the matching field validation. An unrecognized `P0001` stays unmapped. `40001` stays the retryable 409 with rollback. The response does not include SQL or the driver text.

`FinishProjectAsync` still returns its read outside the command snapshot. The detail page reloads. That read was not changed. `DashboardMove` still receives the unused `unavailable` constant and does not use it to hide cards.

The untracked file `backend/CustomerSettlementAuditReproducers.cs` is empty. It is outside the integration-test project, so it is not compiled or executed. The tracked regressions are in `backend/tests/Lithograph.IntegrationTests/CustomerSettlementAuditReproducers.cs`. The empty file was left untracked and was not committed. `C5-review-complete.zip` was left untracked.

### Findings

| Finding | Result |
|---|---|
| M1, M3, M4, L1, L2, L3, L5, L6 checkbox, L7 | Fixed in `adc6a9f`. |
| M2, G2 | Fixed. A-FIN-24. |
| G1 | Fixed. A-SET-02. |
| G3 | Fixed. A-CMP-08, existing finish authority. |
| G4, L6 client role | Fixed. A-FIN-25. |
| L4 | Recognized trigger messages are translated. An unrecognized `P0001` stays a database rejection. `40001` is unchanged. |
| L6 correction load | Fixed. The read is the relevant chain, not the whole table. |
| L6 finish read | Deferred. The command result is still read outside its snapshot. |
| L6 unused settlement constant | Deferred. It does not decide dashboard membership. |
| Q-10 charges, write-down, and refunds | Open. |

### Checks

- `dotnet test backend\tests\Lithograph.UnitTests\Lithograph.UnitTests.csproj --filter FullyQualifiedName~ConflictMappingTests` — exit 0. 5 passed, 0 failed. This includes the recognized pending-allocation message and an unrecognized `P0001` that stays the same exception. `40001` stays 409.
- `dotnet test backend\Lithograph.slnx` — exit 0. Unit tests: 322 passed, 0 failed, about 1 second. Integration tests: 245 passed, 0 failed, 2 minutes 24 seconds. This includes the G1–G4 regressions, the release-then-correct path, the unrelated correction chain, the concurrent cancellation, and the earlier audit regressions.
- Frontend, after the correction alert: `npm run lint` exit 0. `npm run typecheck` exit 0. `npm test` at the committed default timeout exit 0: 36 files, 241 tests passed, 32.47 seconds. `npm run build` exit 0. The chunk is `dist/assets/index-ClLE_A9O.js`, 1,060.01 kB, gzip 296.95 kB. The existing chunk-size warning remains. The timeout was not raised.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only, hosting environment Testing). External Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1. This was not the embedded browser. No screenshot set was regenerated.

The director priced Paid then stopped at 10,000 AMD, recorded one fully allocated cash receipt, and cancelled the order. On Cash & Bank the receipt was opened and Replace with corrected facts was filled for Main bank, the same customer, 10,000 AMD, and 2026-10-16. Submit showed the alerts “This obligation is waiting for cancellation treatment.” and “One or more fields are invalid.” The page still said “This record is current.” The receipt read back as current, with a chain of one current entry. Desk cash stayed 10,000 AMD and Main bank stayed 0.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after those connection overrides were cleared. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. `D:\Lithograph ERP` was not changed. The development frontend on port 5173 was left running and returned 200. The Development API was restarted on `http://localhost:5180` from the Release build, hosting environment Development. `/health/live` 200 and `/health/ready` 200.

## Previous slice — customer-settlement audit corrections

**Customer-settlement audit corrections. Not production-ready.** Superseded as the current slice by the G1–G4 decisions above. This does not complete M4 and does not start M4d. Customer credit, refunds, supplier payments, fees, employee settlements, and currency conversion are not implemented. At the end of this slice G1–G4 were open. Those decisions are recorded above.

The corrections close the engineering defects that do not need a business decision. An allocation that waits behind a cancellation reloads the obligation after the receivable lock and returns 400 with the pending-allocation message, for an existing receipt and for a receipt created with an initial allocation. A receipt correction takes the required Work locks, projects before orders, before the account, receipt, and receivable locks, then reads the finished mark again. The outstanding confirmation is cleared when the correction's account, customer, amount, date, note, or reason changes, and when the server no longer asks for it. Checking the box does not clear it. The warning is still only the receipt-correction warning.

An account-only reader sees the effect `Customer receipt` and no unapplied amount. The customer and the allocated amount stay omitted. Account history uses the same label. Recovery of a receipt still requires the recording permission, so that reader receives 403.

The database backstop is migration `20261017043712_SerializeReceiptAllocationCapacity`. It was reviewed and applied to `lithograph_beta_dev` and, through the test host, to `lithograph_beta_test`. It adds `finance.obligations.allocation_epoch` and `finance.allocation_serial`. The allocation trigger updates those non-key rows, which takes `FOR NO KEY UPDATE` and does not upgrade against the insert's foreign-key `FOR KEY SHARE`. Under Read Committed the waiting update sees the committed sum. Under Repeatable Read a change after the snapshot aborts with `40001`, which the command runner returns as 409. A release cannot make one receipt-and-obligation pair negative. A receipt correction cannot commit while that receipt's allocation net is not zero; a release in the same transaction can. The correction command is still the writer of that release. Development business rows were not reset. `D:\Lithograph ERP` was not changed. The earlier migrations were not edited.

Same-customer replacement of a receipt that still allocates cancellation-pending work does not commit. The retained test is `BlockedBusinessQuestion_ReplacingAReceiptAllocatedToACancelledOrder_CommitsNeitherChoice`. It proves neither a preserved allocation nor a released one was written. That question is G2 and is not decided here.

A recorded purchase still creates the expected purchase and payable and does not create an account movement. The movement count is compared before and after. The payable and adjustment assertions stay.

### What remained at the end of that slice

- G1–G4 were open. They are approved and implemented in the current slice.
- M2 was blocked by G2. A-FIN-24 now rejects that replacement in the application.
- Reading every receipt and transfer correction when one record is opened was unchanged. The current slice limits that read to the relevant chain.
- M4d was not started. It is still the next checkpoint.

### Checks

- `dotnet test backend\Lithograph.slnx` — exit 0. Unit tests: 321 passed, 0 failed, about 1 second. Integration tests: 238 passed, 0 failed, 2 minutes 16 seconds. This includes the rewritten audit regressions, the blocked G2 test, the purchase movement count, and the account-only receipt assertions.
- Frontend, after the receipt display and confirmation-reset change: `npm run lint` exit 0. `npx tsc -b --pretty false` exit 0. `npx vitest run` at the committed default timeout exit 0: 36 files, 240 tests passed, 34.81 seconds. `npm run build` exit 0. The chunk is `dist/assets/index-Ce6lrJ8f.js`, 1,059.90 kB, gzip 296.93 kB. The existing chunk-size warning remains. The timeout was not raised.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only, hosting environment Testing). External Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1. This was not the embedded browser.

The director priced a standalone order at 30,000 AMD, recorded one fully allocated cash receipt, and finished the order. An account-only user then opened Cash & Bank. The receipt list showed Customer receipt, Desk cash, and 30,000 AMD, with the effect Customer receipt. The details showed the same date, amount, account, and Customer receipt, and “This record is current.” Neither the list nor the details showed Unapplied, an allocated amount, or the customer. The account history read “2026-10-16 · Customer receipt · 30,000 AMD”. The receipt read from the API had effect Customer receipt, a null unapplied amount, a null allocated amount, and no customer. Recovery of an unknown key returned 403 and did not include the customer, the amount, or Unapplied. The page’s general explanation still says a receipt can stay unapplied. That sentence is not this receipt’s effect or total.

The director opened the same receipt and chose Void this incorrect receipt. The first submit, with the reason “Wrong drawer” and the declaration checked, was sent with the outstanding confirmation false. The page then showed the finished-work confirmation. That box was checked, the reason was changed to “Wrong drawer again”, and the box disappeared. The second submit sent the new reason with the confirmation false. The confirmation came back unchecked, the receipt stayed current, and the void was not recorded.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after those connection overrides were cleared. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. `D:\Lithograph ERP` was not changed. The development frontend on port 5173 was left running and returned 200. The Development API was restarted on `http://localhost:5180` from the Release build, hosting environment Development. Access catalog synchronized. `/health/live` 200 and `/health/ready` 200.

## M4c — per-record customer settlement

**M4c — per-record customer settlement and payment-aware work presentation. Not production-ready.** Superseded as the current slice by the audit corrections above. This does not complete M4. M4d was not started. Customer credit, refunds, supplier payments, fees, employee settlements, and currency conversion are not implemented. The Opus review of this settlement chain is `docs/reviews/customer-settlement-implementation-review.md`.

Settlement is derived per order and per project from that record's customer receivable and its allocation deltas. There is no stored settlement column and no new migration. No agreed price is `not_priced`, including when an unapplied receipt exists. A remainder above zero is `outstanding`, including while cancellation treatment is pending. Remaining zero with cancellation treatment `none` is `settled`. A project child is `not_applicable` and has no receipt control. `unavailable` remains the cannot-answer constant, and it is also returned when a cancellation-pending receivable has remaining zero. That case is not defined as settled. The receivable is not zeroed. The rest of Q-10 stays open.

Completed stays derived. Unfinished work keeps its work state when the receivable is settled. Finished standalone work that is not settled is Awaiting payment. Finished and settled standalone work is Completed. A settled project leaves Awaiting payment until an explicit finish, including when a child is unfinished. It stays on the project list and on its details. The status dashboard still has no production column for projects. That is the existing rule.

`FinishProjectAsync` finishes a project when every non-cancelled child is finished. A cancelled child does not change the project agreed price or receivable. An unfinished non-cancelled child still blocks finish. A receipt correction and an allocation release leave the finished mark. The outstanding confirmation stays only on the receipt correction that would make finished work outstanding.

The receipt and allocation commands are the M4b commands. Nothing allocates an unapplied receipt automatically. A price below the allocated sum is still rejected.

Order details, project details, both lists, partner history, and dashboard classification read that per-owner expression in PostgreSQL before pagination. `ISettlementStateReader` is not used as the list or detail answer. `DashboardMove.Listed` still passes `unavailable`. It does not decide which cards are listed. Detail and list reads use one repeatable-read snapshot for the price, the receivable, and the settlement state.

The Customer payments section shows the settlement label and no amount. `unavailable` keeps “Financial information not available yet” on a standalone order and “Shared customer payments not available yet” on a project. A project child keeps “Payments are managed on the project.” Supplier payments stay reserved. The order and project receipt form is the M4b form. A successful record or recovery reloads the order or project.

Work viewers see the settlement label and the derived status. Customer amounts require `finance.view_customer_money`. Account names and balances require `finance.view_accounts`. Recording and allocation keep their own permissions. At the end of M4c an account-only receipt reader saw the account and the amount, with the customer and the allocated amount omitted, and the effect stayed Unapplied. The audit correction changes that effect to Customer receipt and omits the unapplied amount.

At the end of M4c the deferred trigger locked the receipt row and then the obligation row. Two inserts that committed without that prior lock could deadlock. The audit correction replaces that row lock with the allocation serial and the obligation epoch. The application commands still take their advisory locks first. The near-ceiling fixture was not run.

### Checks

- `dotnet test backend\tests\Lithograph.UnitTests\Lithograph.UnitTests.csproj --nologo` — exit 0. 319 passed, 0 failed, about 1 second. This includes architecture and lock order.
- `dotnet test backend\tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --nologo --filter "FullyQualifiedName~WorkTests|FullyQualifiedName~Receipt|FullyQualifiedName~AccountTests|FullyQualifiedName~TransferTests|FullyQualifiedName~TransferCorrectionTests"` — exit 0. 79 passed, 0 failed, 1 minute 7 seconds. This includes the 150,000 AMD completion, unapplied and unfinished work, project receipts kept off children, cancelled-child finish, pending cancellation, later-page classification, permission omission, competing allocation transactions, price-reduction rejection, and the existing receipt, account, and transfer checks.
- Frontend, after the final payments-label and receipt-refresh change: `npm run lint` (`eslint . --max-warnings 0`) exit 0. `npx tsc -b --pretty false` exit 0. `npx vitest run` at the committed default timeout exit 0: 36 files, 238 tests passed, 32 seconds. `npm run build` exit 0. The chunk is `dist/assets/index-DyykSBlC.js`, 1,059.65 kB, gzip 296.85 kB. The existing chunk-size warning remains. An earlier full run in this slice, before the final change, failed two tests at about 5 seconds: Calculator designer “asks before replacing a dirty draft with the published version” and Cash & Bank “does not carry a correction draft onto the next transfer.” Order details “does not approve after a failed or conflicting save until the order is loaded again” passed in that run. An isolated rerun of those three files at the same 5-second timeout passed. No leaked timer or unfinished request was found. The committed timeout was not raised.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). External Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1. This was not the embedded browser. Screenshots are in `frontend/evidence/m4c/`. DOM measurements are in `measurements.json` and `column-measurements.json`.

Emulated PNGs are 1366×768 and 1920×1080, confirmed from each PNG header.

The director priced Catalog poster at 150,000 AMD. Before any receipt the page showed Payment outstanding, one receipt panel, and neither Awaiting payment nor Completed. A dirty allocation of 10, then the Orders link, asked “Leave this order? Unsaved changes stay in this browser until you save or discard them.” Stay kept 10.

The first receipt, 30,000 AMD cash allocated 30,000, had its response dropped after the server could commit. The page said the receipt may still be saving and offered “Check whether the receipt was recorded.” The check restored “Recorded 30,000 AMD. Allocated 30,000 AMD. Unapplied 0 AMD.” The later receipt list contained one 30,000 row, not two. The 50,000 bank receipt and the final 70,000 cash receipt were then recorded from the same panel. After the 50,000 the page was still Payment outstanding and not Completed. Finish work then showed Awaiting payment and Payment outstanding. The final 70,000 showed “Recorded 70,000 AMD. Allocated 70,000 AMD. Unapplied 0 AMD.”, Completed, and Settled. The receipt list was four rows: 30,000, 50,000, 70,000, and the project receipt of 40,000. Each allocated amount matched its receipt amount.

The script's intermediate status probe returned the previous “Recorded …” sentence because that sentence was already on the page. The receipt list and the status after the final receipt are the measurements for those amounts.

Spring catalog was priced at 40,000 AMD and showed Payment outstanding and one receipt panel. Recording 40,000 left Settled, not Completed, because the project was not finished. Its child Cover showed “Payments are managed on the project.”, no receipt panel, no 40,000, and no Settled label.

A work-only user opened the completed order. The page showed Completed and Settled. It did not show 150,000, 70,000, Desk cash, Agreed price, or a receipt panel.

At 1366×768 the financial column overflowed: `scrollHeight` 1728, `clientHeight` 621. Scrolling that column until Record receipt sat at the top of the column placed the button inside the column (`top` 147, column from 139 to 760) and inside the viewport. Scrolling the column to its maximum, measured earlier, moved that button above the viewport because more content sits below it. The 1366 screenshot `order-receipt-reachable-1366.png` shows Record receipt, Customer payments “Settled”, and the Completed chip. At 1920×1080 the same section read “Customer payments / Settled”. The project section read the same, with the receipt panel still present and the project not Completed.

The browser did not open the dashboard, partner history, or a receipt correction. Those paths are in the integration tests. A real Tab key was not sent.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed, 207 ms. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. `D:\Lithograph ERP` was not changed. The development frontend on port 5173 was left running and returned 200. The Development API was restarted on `http://localhost:5180` after a Release build, hosting environment Development. Access catalog synchronized. `/health/live` 200 and `/health/ready` 200.

## M4b — customer-receipt allocations

**M4b — customer-receipt allocations and the safeguards required when money is allocated. Not production-ready.** Superseded as the current slice by M4c above. At the end of M4b the parameterless reader still returned `unavailable`, so derived status did not become Awaiting payment or Completed from a payment. M4c changes that derivation. Customer-credit price reductions, refunds, supplier payments, fees, and employee settlements were not implemented.

A company-linked contact who is a client can be a personal customer. Representing a company does not make that contact a personal customer. A company receipt does not pay the representative’s personal obligation. An inactive eligible customer may still pay. M4a’s report said a company contact cannot be the customer. That restriction was in the code, not only in the wording. M4b removes it. Matching uses the company or contact stored on the receivable. Allocation does not read Work tables to decide the customer.

Allocation applies effective receipt money to an eligible receivable of the same customer and currency. It does not move account money. A release makes that amount unapplied again. It does not refund it. Project-child targets and receivables waiting for cancellation treatment are rejected for a new allocation. A release of an existing allocation is still allowed. The original allocation rows stay. Changes append history. The posting order is the database sequence `finance.allocation_posting_seq`. A read returns the receipt total, the allocated amount, the unapplied remainder, and the allocation version from one snapshot.

`finance.allocate_customer_receipts` is enforced. It requires `finance.view_customer_money`. It does not grant account visibility. Catalog sync grants it to Director only, and it stays delegable. Transfer permission grants neither recording nor allocation. Recording a receipt with an initial allocation is one command, `POST /api/finance/receipts/with-allocations`. It requires receipt recording, allocation, account visibility, and customer-money visibility. The receipt, the incoming movement, and the initial allocation commit together or not at all. A receipt with no initial allocation still uses `POST /api/finance/receipts`.

Until customer credit exists, every agreed-price path rejects a price below the amount already allocated to that work. The rejected command leaves the price version, the receivable, the allocations, and the idempotency row unchanged. The database trigger is the backstop. Customer credit is not implemented.

An allocated receipt is corrected in the same command as its allocations. A void releases them. A same-customer replacement moves them only when the new amount covers them, or when the request names the kept amounts. A customer change releases the original customer’s allocations and does not copy them. If a correction would leave finished work outstanding, the command asks for confirmation before it writes. That confirmation does not mark the work unpaid and does not clear the finished mark. At the end of M4b it also did not change derived status, because settlement was still unavailable. M4c derives Awaiting payment when that finished work is outstanding again.

Migration `20261016205818_AddCustomerReceiptAllocations` was reviewed and applied to `lithograph_beta_dev` only. It backfills the customer on existing receivables from the work owner and fails if that data is inconsistent. It seeds nothing. Development users and business records were not reset. `D:\Lithograph ERP` was not changed. The guarded test database receives the migration through the test host and is reset after the browser session.

### Endpoints

| Route | Authorization |
|---|---|
| `POST /api/finance/receipts/with-allocations` | `finance.view_accounts`, `finance.view_customer_money`, `finance.record_customer_receipts`, and `finance.allocate_customer_receipts` |
| `GET /api/finance/receipts/obligations` | `finance.view_customer_money` |
| `POST /api/finance/receipt-allocations` | `finance.view_customer_money` and `finance.allocate_customer_receipts` |
| `GET /api/finance/receipt-allocations/recoveries/{idempotencyKey}` | the same two permissions, for the original actor |

The M4a receipt and correction routes remain. A correction body may now name kept allocations and the finished-work confirmation.

### Checks

- `dotnet test backend\tests\Lithograph.UnitTests\Lithograph.UnitTests.csproj --nologo` — exit 0. 319 passed, 0 failed. This includes architecture, the movement-write boundary, lock order, and effective history. The near-ceiling integration fixture was not run. 10,000 × 999,999,999,999 = 9,999,999,999,990,000, which is 9,999 below the ceiling.
- `dotnet test backend\tests\Lithograph.IntegrationTests\Lithograph.IntegrationTests.csproj --nologo --filter "FullyQualifiedName~Receipt|FullyQualifiedName~Allocation_|FullyQualifiedName~TransferTests|FullyQualifiedName~TransferCorrectionTests|FullyQualifiedName~AccountTests|FullyQualifiedName~WorkAgreedPrice|FullyQualifiedName~WorkProjectPrice|FullyQualifiedName~CalculationAcceptance|FullyQualifiedName~AccessAuthenticationTests"` — exit 0. 47 passed, 0 failed, about 59 seconds. This includes company and personal-client identity, a company-linked client, inactive customers, partial allocation, release, no account movement, the combined receipt command, concurrency, the price-reduction rejection, allocated corrections, cancellation-pending refusal, permissions, and recovery.
- Frontend, after the final allocation-form change: `npm run lint` (`eslint . --max-warnings 0`) exit 0. `npx vitest run --maxWorkers 4 --testTimeout 20000` — 36 files, 236 tests passed. `npm run build` (`tsc -b` and the production bundle) exit 0. The chunk is `dist/assets/index-gfS0fyVy.js`, 1,058.47 kB, gzip 296.66 kB. The existing chunk-size warning remains. An earlier full run at the default 5-second timeout failed three unrelated tests at exactly 5 seconds under 36 workers. Those files passed in the 4-worker run. The default-timeout run is not claimed as passed.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). External Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1. This was not the embedded browser. Screenshots are in `frontend/evidence/m4b/`. Measurements are in `measurements.json`.

The physical window, before and after emulation, was `window.innerWidth` 1904, `window.innerHeight` 985, `window.outerWidth` 1920, `window.outerHeight` 1080, device pixel ratio 1. Emulated PNGs are 1366×768 and 1920×1080.

Setup created North Press as a client company, Ani Client as a representative who is also a client, and Office Ani as a representative who is not a client. Searching Ani offered Ani Client and did not offer Office Ani. A standalone order had an agreed price of 150,000 AMD. Desk cash opened at 1,000 AMD on 2026-10-17.

A 250 AMD receipt with an initial allocation of 40 AMD showed Allocated 40 AMD and Unapplied 210 AMD. The screen did not say Paid or Completed. The accounts tab then showed Desk cash at 1,250 AMD, the opening plus the receipt. The 40 AMD allocation did not add a further movement. Releasing 10 AMD left Allocated 30 AMD and Unapplied 220 AMD. A later recovered allocation left Allocated 35 AMD and Unapplied 215 AMD.

A dirty allocation amount of 10, followed by the Orders link, asked “Leave this draft? Unsaved edits will be discarded.” Stay kept 10. A DOM Tab keydown on that field did not move focus. A later Chrome DevTools Tab, sent as a real key, moved focus from the allocation amount to the Allocate button.

Allocating 999,999 AMD was rejected with “This allocation is more than the unapplied receipt.” Allocated stayed 35 AMD and Unapplied stayed 215 AMD.

A lost response was produced by dropping the browser’s view of a committed 5 AMD allocation. Record transfer, Record receipt, and Open were disabled. Check whether the receipt was recorded restored Allocated 35 AMD and Unapplied 215 AMD. That screenshot still shows the uncertain sentence because the form did not clear it. The form now clears that sentence and the amount after a successful check. That cleared state was not photographed again.

At 1920×1080 the receipt panel fit: `scrollHeight` 822 and `clientHeight` 822. A 1366 scroll height was not measured.

An allocation-only user opened Cash & Bank. The page said “You do not have permission to view accounts.” The receipt list showed North Press and 250 AMD, with no Account column, no Desk cash, and no AMD balance. The first capture of that user was the Orders page after sign-in, which only said they cannot view orders. The Cash & Bank capture is `allocator-no-account-1920.png`.

The order and project receipt panel is implemented. This browser session did not open an order or a project and did not click that panel. The combined command was used from the Cash & Bank receipt draft.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after the browser session, 219 ms. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. The development frontend on port 5173 was left running and returned 200. The Development API was restarted on `http://localhost:5180` after a Release build, hosting environment Development. Access catalog synchronized. `/health/live` 200 and `/health/ready` 200.

## M4a — unallocated customer receipts

**M4a — receipt-aware account history, unallocated customer receipts, and corrections of those receipts. Not production-ready.** Superseded as the current slice by M4b above. M4a records the receipt and its one incoming movement. It does not allocate.

A receipt records money already received: one existing AMD cash or bank account, one company or personal-contact customer, one positive whole-AMD amount, and an explicit business date. An inactive customer may pay. One receipt creates one incoming movement. It does not change an agreed price, an obligation amount, a purchase, a cost, work status, or an account opening. At the end of M4a the unapplied amount was the receipt amount. The screen says Unapplied. It does not say Paid, Settled, or Completed.

`finance.record_customer_receipts` is enforced. Catalog sync grants it to Director only, and it stays delegable. Recording, replay, and recovery also require `finance.view_accounts` and `finance.view_customer_money`. Transfer permission, account management, and price approval do not grant it. At the end of M4a, `finance.allocate_customer_receipts` was not in the catalog. M4b adds it. Correcting a receipt requires an active Director plus both view permissions, rechecked on the command, replay, and recovery.

Account-only readers see the amount, the date, and the label Customer receipt. They do not see the payer, the note, or a work link. Customer-money visibility does not reveal account names or balances. The same projection is used for the list, details, search, history, errors, and recovery.

Effective history now includes receipts and receipt corrections. An unknown movement purpose throws. Account balances, totals, account history, ordinary-transfer validation, transfer-correction validation, and receipt validation use that walk. Opening amounts are still counted once. A transfer correction still follows the M3a order. Every affected balance, including the upper bound, is checked inside the transaction after the locks. There is no stored balance column.

One receipt and its incoming movement commit together. Deferred checks reject a missing, duplicate, mismatched, or late movement. A receipt is not an internal transfer. A correction keeps the original and appends a link. A replacement is a new receipt. Only the current receipt can be corrected. A void ends the chain. A wrong customer is a void and a new receipt in the same command, not a refund and not a second real payment. M4a rejected a correction while any allocation was non-zero. M4b replaces that stop with an atomic restatement or release.

M4a’s report said a company contact cannot be the customer. The code rejected a contact solely because a company was linked. M4b allows a company-linked contact who is also a client. A representative who is not a client is still not a personal customer.

Migration `20261016195214_AddUnallocatedCustomerReceipts` was reviewed and applied to `lithograph_beta_dev` only. It seeds nothing. Development users, accounts, and other data were not reset. `D:\Lithograph ERP` was not changed. The guarded test database received the same migration through the test host and was reset afterward.

### Endpoints

| Route | Authorization |
|---|---|
| `GET /api/finance/receipts` | `finance.view_accounts` or `finance.view_customer_money` |
| `GET /api/finance/receipts/{receiptId}` | `finance.view_accounts` or `finance.view_customer_money` |
| `GET /api/finance/receipts/customers` | `finance.view_customer_money` |
| `POST /api/finance/receipts` | `finance.view_accounts`, `finance.view_customer_money`, and `finance.record_customer_receipts` |
| `GET /api/finance/receipts/recoveries/{idempotencyKey}` | the same three permissions, for the original actor |
| `POST /api/finance/receipt-corrections` | both view permissions; the service also requires an active Director |
| `GET /api/finance/receipt-corrections/{correctionId}` | `finance.view_accounts` or `finance.view_customer_money` |
| `GET /api/finance/receipt-corrections/recoveries/{idempotencyKey}` | both view permissions; the service also requires an active Director, for the original actor |

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Debug --nologo` — exit 0. 319 passed, 0 failed. This includes effective history, the unallocated-correction boundary, account rules, the movement-write boundary, lock order, reviewed write sources, and the cross-module foreign-key inventory. The first full run failed the foreign-key inventory because the new receipt relationships were missing from the expected list. The inventory now includes them. The near-ceiling integration fixture in `modules/finance.md` §17.8 was not run. 10,000 × 999,999,999,999 = 9,999,999,999,990,000, which is 9,999 below the ceiling. Ten maximum movements do not approach it.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Debug --nologo --filter "FullyQualifiedName~AccountTests|FullyQualifiedName~TransferTests|FullyQualifiedName~TransferCorrectionTests|FullyQualifiedName~ReceiptTests|FullyQualifiedName~AccessAuthenticationTests"` — exit 0. 32 passed, 0 failed, 33 seconds. Receipt coverage includes one balance effect, an explicit unapplied amount, invalid money and dates, company and personal customers, a rejected representative, mixed transfer history, void and replacement, a historical zero breach, idempotency and recovery, permission omission, and the database shape checks. Obligations, prices, purchases, costs, and work completion stayed unchanged in that test.
- Frontend, after the final list-refresh change: `npm run typecheck`, `npm run lint` (`eslint . --max-warnings 0`), `npm test`, and `npm run build`, from `frontend`. Exit 0. 36 files, 235 tests passed. The build chunk is `dist/assets/index-DuNdTtPT.js`, 1,046.91 kB, gzip 293.79 kB. The existing chunk-size warning remains.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Google Chrome used a new temporary profile. The debugger was bound to 127.0.0.1. Screenshots are in `frontend/evidence/m4a/`. Measurements are in `measurements.json`.

The physical window, before emulation, was `window.innerWidth` 1904, `window.innerHeight` 985, `window.outerWidth` 1920, `window.outerHeight` 1080, device pixel ratio 1. The screenshots use device-metrics emulation in that session. Emulated 1366×768 PNGs are 1366×768. Emulated 1920×1080 PNGs are 1920×1080. After the override was cleared, the window returned to 1904×985.

At the emulated 1366×768 viewport, a 250 AMD receipt from North Print into Desk cash, dated 2026-10-16, showed Unapplied 250 AMD. Desk cash moved from an opening of 1,000 AMD to 1,250 AMD. The AMD total was 1,250. A separate 80 AMD receipt from Ani Personal was voided. The original stayed readable, the effect was Voided, and the balance returned to 1,250 AMD. Searching for Ani offered Ani Personal and did not offer the company contact Office Ani. A dirty amount of 10 asked “Leave this draft? Unsaved edits will be discarded.” Stay kept 10. The amount field took focus. Four Tab presses then stayed on the business-date control. The record panel at 1366 shows a vertical scrollbar. The void-details panel fit: `scrollHeight` 510 and `clientHeight` 510. At 1920×1080 the void-details panel also fit: 843 and 843.

A lost response was produced by dropping the browser’s view of a committed 15 AMD receipt. Record transfer, Record receipt, and Open were disabled, and the original amount stayed in the form. Check whether the receipt was recorded recovered that receipt. The AMD total became 1,265: Desk cash 1,265 and Desk bank 0. That check was repeated on the accounts tab at the emulated 1920×1080 viewport.

An account-only user saw Customer receipt, the amount, the date, and Desk cash. Searching North Print returned no receipts. Searching Desk cash returned the rows without the payer or the note. The details omitted North Print, Ani Personal, and the note, and offered no correction. A clerk with record permission and both views, and without the Director role, saw North Print and the note, could open Record receipt, and was not offered Void or Replace. Those two checks were captured at both emulated sizes.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after the browser session, 222 ms. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. The development frontend on port 5173 was left running and returned 200. The Development API was restarted on `http://localhost:5180` after the migration, hosting environment Development. `/health/live` 200 and `/health/ready` 200.

## M3a — correct one recorded immediate transfer

**M3a — correct one recorded immediate transfer. Not production-ready.** This corrects a recording mistake in an immediate, fee-free AMD transfer. It does not complete M3. Fees, in-transit transfers, customer and supplier payments, employee settlements, opening corrections, and reconciliation are not implemented. A real return is still recorded with Record transfer on the date the money moved.

P-55, P-56, P-57, and P-58 are approved for this scope. A void removes an erroneous record's economic effect. A replacement substitutes the corrected amount, accounts, or business date. The original row stays sealed. Offset legs and superseded rows stay available for audit and are not economic entries. The only economic order is the business date, then the economic sequence. A replacement on the same account and the same business date keeps the substituted leg's place. A replacement on a different account or a different date uses its new append-only posting sequence. There is no third sort key. Every effective balance must stay from 0 through 9,999,999,999,999,999 AMD. A breach rejects the whole command and writes nothing.

Correction requires an active Director and `finance.view_accounts`, rechecked on the command, replay, and recovery. Transfer permission does not authorize it. The reason is 1 to 500 characters. The confirmation starts unchecked and must be the sentence "This corrects a recording mistake. It does not mean the money moved again." Only the current effective transfer or replacement can be corrected, once. A void ends the chain and does not revive an ancestor.

`finance.correct_immediate_transfer` is one financial command. A void writes the correction and two offset legs. A replacement writes those legs and the corrected pair. `AccountMovementWriter` remains the only movement constructor. The command locks every affected account in advisory-key order before the financial re-read. Deferred constraint triggers reject an incomplete pair, a late extra leg, a cycle, and a second correction of the same target. Ordinary transfer pairs, transfer seals, movement seals, and account seals stay in place.

Account list, details, totals, history, ordinary transfer validation, and correction validation use the same effective history. History is server-paged. Each request is one repeatable-read snapshot. A later page can shift if another record is saved between requests. There is no stored balance column.

Migrations `20261016173921_AddImmediateTransferCorrections` and `20261016181500_ClarifyCorrectionShapeFunction` were reviewed and applied to `lithograph_beta_dev` only. The second replaces the correction-shape function after the first migration had already been applied to the test database with an ambiguous PL/pgSQL variable. A fresh database creates the corrected function and then replaces it with the same text. Neither migration seeds data. Development accounts, users, and other data were not reset. `D:\Lithograph ERP` was not changed.

### Endpoints

| Route | Authorization |
|---|---|
| `POST /api/finance/transfer-corrections` | Active Director and `finance.view_accounts` |
| `GET /api/finance/transfer-corrections/{id}` | `finance.view_accounts` |
| `GET /api/finance/transfer-corrections/recoveries/{idempotencyKey}` | Active Director and `finance.view_accounts` |

The command returns the updated transfer chain. A correction is not a second row in the transaction list.

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Debug --nologo --filter "FullyQualifiedName~EffectiveHistoryTests|FullyQualifiedName~AccountRulesTests|FullyQualifiedName~MovementWriteBoundaryTests|FullyQualifiedName~LockPlanTests|FullyQualifiedName~ReviewedWriteSourceTests|FullyQualifiedName~ProjectDependencyTests"` — exit 0. 41 passed, 0 failed, 1 second. The walk covers the 5,000-to-4,000 replacement, a same-day slot, a changed date, a changed account, a void that does not revive an ancestor, an offset that is not an economic incoming near the ceiling, and an earlier balance that a later receipt cannot hide. Those ceiling cases are unit walks of a synthetic ledger. They do not pass through the opening cap or the single-movement cap. Repeated incoming movements of at most 999,999,999,999 can accumulate past that per-movement cap. 10,000 × 999,999,999,999 = 9,999,999,999,990,000, which is 9,999 below 9,999,999,999,999,999 (P-44). Ten maximum movements do not approach the ceiling. A later opt-in integration fixture may seed 10,000 valid transfers on the guarded test database only (`modules/finance.md` §17.8). It was not run. The browser is not used for it.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Debug --nologo --filter "FullyQualifiedName~TransferCorrectionTests"` — the first run failed all 4. The deferred function's variable `correction_id` was ambiguous with the column (`42702`). The migration source now uses `posted_id`, and `20261016181500_ClarifyCorrectionShapeFunction` replaces the function on a database that already applied the first migration. After that, the four correction tests passed. One assertion expected the wrong history balance and was corrected before the regression run.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Debug --nologo --filter "FullyQualifiedName~TransferTests|FullyQualifiedName~AccountTests|FullyQualifiedName~AccessAuthenticationTests|FullyQualifiedName~TransferCorrectionTests"` — exit 0. 27 passed, 0 failed, 27 seconds. This includes the earlier account and transfer regressions.
- Frontend, after the final panel change: `npm run typecheck`, `npm run lint` (`eslint . --max-warnings 0`), `npm test`, and `npm run build`. Exit 0. 36 files, 231 tests passed. The build chunk is `dist/assets/index-laFMHDRp.js`, 1,028.51 kB, gzip 290.64 kB. The existing chunk-size warning remains. An earlier lint run failed on a `setState` inside an effect; the panel now remounts when the selected transfer changes, and this run passed.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 250 ms after the browser session. `lithograph_beta_test` is setup-required with zero users. The development database was not reset.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Google Chrome used a temporary profile. The debugger was bound to 127.0.0.1. Screenshots are in `frontend/evidence/m3a/`. Measurements are in `measurements.json`.

The physical window, before emulation, was `window.innerWidth` 1904, `window.innerHeight` 985, `window.outerWidth` 1920, `window.outerHeight` 1080, device pixel ratio 1. The screenshots use device-metrics emulation in that same debugging session. Emulated 1366×768 PNGs are 1366×768. Emulated 1920×1080 PNGs are 1920×1080. After the override was cleared, the window returned to 1904×985.

At the emulated 1366×768 viewport, the accounts workspace ran from y 52 to 768, height 716, with `overflow-y: hidden`. The replacement panel scrolled internally (`scrollHeight` 1068, `clientHeight` 531). The replacement date started empty. Replacing a 5,000 AMD transfer from Desk cash to Desk bank with 4,000 AMD on the same date left the original 5,000 visible and marked the 4,000 replacement current. A later replacement of 20,000 AMD was rejected because it would take Desk cash below zero, and the 4,000 record stayed. Voiding a separate 1,000 AMD transfer to Desk reserve, after a lost response, recovered the same correction. The original stayed readable, the chain says it is voided, and earlier records were not restored. Desk bank history shows one effective Transfer in of 4,000 AMD, sequence 1, balance 4,000 AMD. The list total stayed 15,000 AMD: Desk cash 6,000, Desk bank 4,000, Desk reserve 5,000.

Dirty Cancel asked “Leave this draft? Unsaved edits will be discarded.” Stay kept the reason. Tab from the replacement date stayed on that date for three Tab presses, then moved to the reason, the confirmation, and Replace with corrected facts. A user named mover, with View accounts and Transfer between accounts and without the Director role, can record a transfer and can read the chain. Void and Replace are not offered. That check was repeated at the emulated 1920×1080 viewport.

Switching from a void draft on one transfer to another transfer cleared the draft in an earlier browser check. That check used an effect. Lint rejected setState in the effect, so the panel remounts when the selected transfer id changes (`key={selected.id}` on `TransferDetails`). A later component test showed that clicking another row's Open discarded a dirty correction draft without asking. That navigation is now guarded before the selection changes.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. The development frontend on port 5173 was left running. The Development API was restarted with `dotnet run --launch-profile http -c Release --no-build` after the previous process was stopped. Hosting environment Development, listening on `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401. The development frontend returned 200.

## M4 preparation

M4a, below this preparation note, implements the unallocated receipt part of this design. M4b, the current slice, implements allocation. The preparation text below is the revision that approved the design. The mechanism is `modules/finance.md` §17. A-PRC-20, A-FIN-19…A-FIN-23, A-CMP-08, P-31, and P-59…P-65 are confirmed for the scopes named there. Q-33 is customer credit and is not implemented. The finish part of Q-10 is A-CMP-08. Charges, receivable write-down, and refund authorization stay open. Refund due is M6. M4c was not started.

Opening another transaction or choosing Record transfer now asks before it discards a dirty new-transfer draft or a dirty correction draft. Stay keeps the selected record and the fields. Leave performs the transition. A clean draft does not ask. While a save is unresolved, those controls are disabled so the original key stays mounted. Close, Cancel, and route leave still use the same sentence.

Frontend, after that change: `npm run typecheck`, `npm run lint` (`eslint . --max-warnings 0`), `npm test`, and `npm run build`, all from `frontend`. Exit 0. 36 files, 234 tests passed. The build chunk is `dist/assets/index-rutBfUZ9.js`, 1,029.46 kB, gzip 290.80 kB. The existing chunk-size warning remains. No browser pass was run for this guard. No backend suite was run. Development servers and development data were not changed.

## Immediate transfer record

**Immediate account transfers. Not production-ready.** This checkpoint follows M1a. It adds the movement foundation and one public workflow: record an immediate, fee-free transfer between two existing AMD accounts. It does not complete M2. Fees, in-transit transfers, and generic movement posting are not implemented. Customer and supplier payments, employee settlements, and reconciliation are not started. Correction of a recorded transfer is the M3a slice above.

P-50, P-51, P-52, P-53, and P-54 are confirmed. The business date is required and is not defaulted. The confirmation starts unchecked. The stored sentence is the user's declaration that the money had already moved with no fee, not a bank confirmation. An optional note is kept on the immutable transfer, up to 500 characters. This checkpoint has no reversal and no correction.

A transfer writes one immutable transfer and two movements: outgoing on the source and incoming on the destination. Both use the same positive whole AMD amount and the same business date. The opening amount stays on the account and is counted once. No purchase, obligation, allocation, agreed price, cost, settlement, or work-completion row changes.

`finance.transfer_between_accounts` is enforced, granted to Director by catalog sync, and delegable. Recording, replay, and recovery require it together with `finance.view_accounts`. `finance.post_account_movements` is still not in the catalog. `AccountMovementWriter` is the only movement constructor. Both account locks are taken, in advisory-key order, before the accounts are reread. Each movement receives the next per-account sequence. Account history is ordered by business date, then that sequence. From the affected date through the latest posting, both balances must stay from 0 through 9,999,999,999,999,999 AMD.

Migration `20261016140655_AddImmediateAccountTransfers` creates `finance.transfers` and `finance.movements`, with row checks, unique posting sequences, Restrict foreign keys, update/delete seals, and a deferred constraint trigger for the committed pair. It seeds nothing. It was applied to `lithograph_beta_dev` only. Development accounts, users, and other data were not reset. `D:\Lithograph ERP` was not changed.

### Endpoints

| Route | Authorization |
|---|---|
| `GET /api/finance/transfers` | `finance.view_accounts` |
| `GET /api/finance/transfers/{transferId}` | `finance.view_accounts` |
| `POST /api/finance/transfers` | `finance.view_accounts` and `finance.transfer_between_accounts` |
| `GET /api/finance/transfers/recoveries/{idempotencyKey}` | `finance.view_accounts` and `finance.transfer_between_accounts` |
| `GET /api/finance/accounts/{accountId}/history` | `finance.view_accounts` |

Account list, details, totals, and history include posted movements. A transfer response contains transfer facts only: no balances and no responsible employee. Transactions are ordered by business date descending, then transfer id descending. That order does not by itself keep an offset page stable across separate requests.

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Debug --nologo --filter "FullyQualifiedName~AccountRulesTests|FullyQualifiedName~MovementWriteBoundaryTests|FullyQualifiedName~AccessAdministrationRulesTests|FullyQualifiedName~ReviewedWriteSourceTests"` — exit 0. 29 passed, 0 failed, 1 second. The balance walk rejects a later negative balance and an intermediate balance above the ceiling. The transfer permission is enforced and is not Director-only. Account locks are ordered by advisory key, and duplicate keys are taken once. `new AccountMovement` and `.Movements.Add` appear only in `AccountMovementWriter.cs`. `finance.post_account_movements` is absent from the catalog.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Debug --nologo --filter "FullyQualifiedName~TransferTests|FullyQualifiedName~AccountTests|FullyQualifiedName~AccessAuthenticationTests"` — exit 0. 23 passed, 0 failed, 18 seconds. Two earlier transfer assertions failed and were corrected before this run. The rejection test had counted every idempotency row, including the account-creation rows, and its backdated outgoing used an account that opened later. The paging test used a zero opening, so a backdated outgoing was below zero before the later incoming movements. After those fixtures were corrected, the combined run covered both legs, rollback after the first leg, replay, recovery, lost permission, malformed committed pairs, sealed rows, concurrent outgoing and opposite transfers, same-day sequence order, backdated lower-bound rejection, movement-aware balances and history, a repeatable-read snapshot, and unchanged obligations, purchases, prices, and work completion.
- Frontend: the first full `npm test` failed. `src/app/AppRoutes.test.tsx` expected Transactions to stay disabled for a user who cannot view accounts. 1 failed, 228 passed, exit 1. Lint and typecheck had already passed in that run; the production build did not run. Transactions is now disabled unless the user can view accounts. The rerun was `npm test` on `AppRoutes.test.tsx` and `CashBankPage.test.tsx` (8 passed), then `npm run lint`, `npm run typecheck`, `npm test`, and `npm run build`. Exit 0. 36 files, 229 tests passed. The build chunk is `dist/assets/index-RwSnRl6U.js`, 1,018.74 kB, gzip 288.59 kB. The existing chunk-size warning remains.
- Migration `20261016140655_AddImmediateAccountTransfers` was reviewed and applied with `LITHOGRAPH_MIGRATION_TARGET=Development` after the connection-string variables were unset. EF reported `Applying migration '20261016140655_AddImmediateAccountTransfers'. Done.` The target is `lithograph_beta_dev`. The test database is migrated by the integration fixture and was reset afterward.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 305 ms after the browser session. `lithograph_beta_test` is setup-required with zero users. The development database was not reset.

Correction of a recorded immediate transfer is the M3a slice above. Fees and in-transit handling stay deferred, so M2 is not complete. M3 beyond transfer-record correction is not authorized. Customer and supplier payments, employee settlements, and reconciliation stay closed. Generic `finance.post_account_movements` stays out of the catalog. Name changes, responsible-employee changes, retirement, and opening corrections are not approved. Q-20, Q-25, and Q-32 stay open except for the portions already approved. A project selling price remains the Director-approved total (A-PRC-19) and is not derived from child calculations.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Google Chrome 155 used a temporary profile. The debugger was bound to 127.0.0.1. The session created the first director and signed in. Screenshots are in `frontend/evidence/transfers/`. Measurements are in `measurements.json`.

The physical window, before emulation, was maximized: `window.innerWidth` 1920, `window.innerHeight` 953, `window.outerWidth` 1920, `window.outerHeight` 1040, device pixel ratio 1. The screenshots use device-metrics emulation in that same debugging session. Emulated 1366×768 PNGs are 1366×768. Emulated 1920×1080 PNGs are 1920×1080. After the override was cleared, the window returned to 1920×953.

At the emulated 1366×768 viewport, the accounts workspace ran from y 52 to 768, height 716, with `overflow-y: hidden`. The transfer panel was 400×531 and scrolled internally (`scrollHeight` 686, `clientHeight` 531). The scrolled form shows the destination, the whole AMD amount, the explicit date, the note, the unchecked-then-checked confirmation, and Record transfer. Recording 1,000 AMD from Browser cash to Browser bank on 2026-10-16 left cash at 9,000 AMD and bank at 1,000 AMD. The total stayed 110,000 AMD. The transfer details name the source, destination, note, both posting sequences, and the declaration, and say it is not a bank confirmation, revenue, or an expense.

An outgoing 9,001 AMD was rejected because it would take Browser cash below zero. A 5,000 AMD transfer dated 2026-10-02 was rejected for the same reason after later movements had already used the earlier balance. Dirty Cancel asked “Leave this draft? Unsaved edits will be discarded.” Stay kept the form. Submitting with the confirmation unchecked showed “Confirm that the money left the source account and arrived in the destination account on this date, with no fee.” Tab moved focus through the destination, amount, business date, note, and confirmation. The date control kept focus for several Tab events.

A response failure after the server had accepted an 11 AMD transfer left the original amount, date, note, and key in place, with “This transfer may still be saving” and “Check whether the transfer was recorded.” Recovery opened that transfer. It did not send a second one. Browser cash history lists the opening once, then Transfer out and Transfer in rows ordered by business date and posting sequence. The 10 October outgoing has sequence 2 and appears before the 16 October movement with sequence 1.

At the emulated 1920×1080 viewport, the account list shows Browser bank 1,010 AMD, Browser cash 99,990 AMD, and Browser reserve 9,000 AMD, total 110,000 AMD. Transactions lists the recorded transfers, newest business date first. A viewer with only `finance.view_accounts` can open Transactions and see the transfers. Record transfer, Add account, and Employees stay unavailable. The same restriction is visible at both emulated sizes.

The temporary Chrome window, Vite on port 5174, and the Testing API on port 5181 were stopped. The development frontend on port 5173 was left running. The Development API was restarted with `dotnet run --launch-profile http -c Release --no-build` after the previous process was stopped. Hosting environment Development, listening on `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401. The development frontend returned 200. The existing user Chrome process was left running.

## M1a record

**M1a — Cash and bank accounts and opening amounts. Not production-ready.** A cash or bank account stores an explicit AMD currency, an opening date, and one opening amount. The opening amount is the balance at the start of that date. It is not a movement, a payment, or revenue. In M1a the balance equals that opening amount, counted once. Transactions and Employees stay unavailable. Movements, transfers, corrections, payments, employee settlements, and reconciliation are not started.

P-44, P-45, and P-46 are confirmed for this slice. `finance.view_accounts` and `finance.manage_accounts` from P-47 are enforced. `finance.post_account_movements` is documented and is not in the catalog. Q-49 and Q-50 are resolved. P-48 is not approved. Q-20's overdraft part is closed for M1 by P-45. Its transfer and reconciliation parts stay with M2 and M9. Q-25 and Q-32 stay open except for the approved portions. B2, including A-CAL-24, is unchanged.

An account has a name, kind `cash` or `bank`, currency `AMD`, opening date, opening amount from 0 through 999,999,999,999 whole drams, and an optional responsible employee. Fractions are rejected and are not rounded. A future opening date is rejected in the company time zone, which defaults to Asia/Yerevan. The responsible employee is informational and grants no permission. Naming one requires `people.view_employees`. Without that permission the request is rejected before the employee is looked up, and the response omits the employee. Creation and the opening fact are one financial command. The same actor, command, key, and payload produce one account. A changed payload is rejected. Replay and recovery recheck both permissions and do not return another actor's result. The account row is sealed: opening amount, opening date, currency, name, kind, and the responsible employee are not edited, and the account is not deleted. Name changes, responsible-employee changes, retirement, and correction of a mistaken opening are not approved.

Migration `20261016101543_AddCashAndBankAccounts` creates `finance.accounts` with the kind, currency, whole-amount, and name checks, Restrict foreign keys, a unique actor-and-key index, and a before-update-or-delete trigger. It seeds nothing and does not rewrite existing rows. It was applied to `lithograph_beta_dev` only. Development data and existing users were not reset. `D:\Lithograph ERP` was not changed.

### Endpoints

| Route | Authorization |
|---|---|
| `GET /api/finance/accounts` | `finance.view_accounts` |
| `GET /api/finance/accounts/{accountId}` | `finance.view_accounts` |
| `POST /api/finance/accounts` | `finance.view_accounts` and `finance.manage_accounts` |
| `GET /api/finance/accounts/recoveries/{idempotencyKey}` | `finance.view_accounts` and `finance.manage_accounts` |

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Release --no-build --nologo --filter "FullyQualifiedName~AccountRulesTests|FullyQualifiedName~AccessModelTests|FullyQualifiedName~AccessAdministrationRulesTests|FullyQualifiedName~ReviewedWriteSourceTests"` — exit 0. 28 passed, 0 failed, 902 ms. The balance equals the opening amount once. The posting permission is not in the catalog. The account lock is the finance account key, distinct from a receivable.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release --nologo --filter "FullyQualifiedName~AccountTests"` — exit 0. 2 passed, 0 failed, 7 seconds. Zero and 999,999,999,999 openings are accepted. Fractions, a negative amount, a 13-digit opening, a future date, and a non-AMD currency are rejected. Cash and bank accounts are created. A viewer can read and cannot create. Manage-only, staff, and purchase or cost permissions do not grant account access. A responsible employee without finance permission receives 403 and no account name. The same key replays one account. A changed payload returns 422. A fault after insert rolls the account and the idempotency row back. Concurrent overlap returns 409, and recovery with the original key returns the same account. Another actor's key returns 404 and does not contain the account name. Losing manage permission makes replay and recovery return 403. Obligation, adjustment, purchase, and work-order counts stay 0. No payments, movements, or transfers table is present. A direct update or delete is rejected by the seal.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release --nologo --filter "FullyQualifiedName~AccountTests|FullyQualifiedName~AccessAuthenticationTests"` — the access cases in that run passed (15). The two account cases failed in that same run with `SESSION_EXPIRED` because the clock was moved before login. They passed in the account run above after the clock was set before login. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed in the access run.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 36 files, 227 tests passed. A viewer sees the cash icon, the opening, and no Add account. A failed save keeps the original key. Cancel on a dirty draft asks before leaving.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-Bl7S5kIN.js`, 1,006.89 kB, gzip 286.26 kB. The existing chunk-size warning remains. Typecheck is the `tsc -b` step of that build.
- Migration `20261016101543_AddCashAndBankAccounts` was reviewed and applied with `LITHOGRAPH_MIGRATION_TARGET=Development` after the connection-string variables were unset. EF reported `Applying migration '20261016101543_AddCashAndBankAccounts'. Done.` The target is `lithograph_beta_dev`. The test database is migrated by the integration fixture.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 203 ms before the browser session and 208 ms after it. `lithograph_beta_test` is setup-required with zero users. The development database was not reset.

This M1a record predates the immediate-transfer checkpoint above. At the time, movements and transfers were not started. The reviewed proposal was later implemented as that checkpoint. Fees, in-transit transfers, corrections, payments, employee settlements, and reconciliation stayed closed here. Name changes, responsible-employee changes, retirement, and opening corrections were not approved. Q-25 and Q-32 stayed open. A project selling price is approved independently by a Director (A-PRC-19). It is not derived from child calculations. A project estimated-cost card stays not derived.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). The session signed in as the first director. DOM measurements are separate from the screenshots.

At 1366×768 the document client size was 1366 by 768. The empty account list ran from x 16 to x 934, y 221, height 178. The empty details panel ran from x 950 to x 1350 and had height 0. Accounts was usable. Transactions and Employees were disabled. The page said transactions and employee settlements are not available, and that an opening amount is not a payment. AMD balance was 0. The 1366 empty-state screenshot shows that view, including Add account.

Submitting an empty draft showed the name, kind, opening-amount, and opening-date messages. The opening-amount message says fractions are not rounded. The list then ran from x 16 to x 919. The create panel ran from x 935 to x 1335, y 221, height 625, bottom 846. Document scroll width was 1351 and scroll height was 862, with no horizontal overflow. Cancel was outlined. The 1366 create screenshot crops the right edge of Cancel and does not show Create account, because the panel extends below the 768-pixel viewport. That capture was not repeated. The vertical overflow is the form height, not a capture error.

The created account is Desk cash, kind Cash, balance 0 AMD, opening 2026-10-16 · 0 AMD, responsible employee None. The details panel says the opening amount is the balance at the start of that date and is not a payment or revenue. There is no Record payment control.

At 1920×1080 the document client size was 1920 by 1080 and the scroll width was 1920, with no horizontal overflow. The list ran from x 16 to x 1488, y 221, height 183. The details panel ran from x 1504 to x 1904, y 221, height 273, bottom 494. Close was outlined. The cash icon was 20 by 20. An empty create panel at the same width ran from x 1504 to x 1904, height 556, bottom 777, inside the viewport. The 1920 screenshot shows the list through the Responsible column and does not show the Open button or the details panel. The DOM measurements place both inside the 1920 viewport. That capture was not repeated.

Typing a name and choosing Cancel asked “Leave this draft? Unsaved edits will be discarded.” Leave discarded the draft and left Desk cash in the list. The device-metrics override was cleared afterward. The Testing API and Vite on port 5174 were stopped. Port 5173 was not listening at that point, and it was not restarted. The test database was then returned to setup-required. The Development API was restarted with `dotnet run --launch-profile http -c Release --no-build`. Hosting environment Development, listening on `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401.

### Account panel correction

The first 1366 measurement was right about the geometry: with validation messages, the create panel was 625 px tall and its bottom was at 846. The page could still scroll. At the maximum page scroll of 94 px, Create account and outlined Cancel were both fully inside the 768 px viewport, and Tab moved focus to Create account. The actions were reachable, but only by scrolling the whole page, and the first screenshot did not show Create account.

The accounts workspace now uses the same height as the order workspace, `calc(100vh - 52px)`, and does not scroll the page. The list and the account panel scroll inside that height. Account creation, permissions, idempotency, opening amounts, and the sealed account are unchanged.

At a real Chrome window of 1366×768 (`window.innerWidth` 1366, `window.innerHeight` 768, device pixel ratio 1), the workspace ran from y 52 to 768. The panel ran from y 221 to 752, height 531, with `overflow-y: auto`. Its content height was 625, so it scrolled 94 px. There was no horizontal overflow. At the panel's scroll start, outlined Cancel and every validation message were inside the viewport and Create account was not. At scroll 94, Cancel, the validation messages, and Create account were all inside the viewport. Tab from Account name reached Kind, Opening amount, Opening date, Responsible employee, and Create account. The date control took several tabs. Create account had a solid 2 px outline and was fully visible after the panel scrolled. Typing a name and choosing Cancel asked whether to leave the draft. Stay kept the name. Leave closed the draft. Creating Panel cash, cash, opening 0 AMD on 2026-10-16, showed that account and outlined Close. The opening text says it is not a payment or revenue.

The 1366 screenshots are `frontend/evidence/m1a/create-1366-top.png`, `frontend/evidence/m1a/create-1366.png`, and `frontend/evidence/m1a/details-1366.png`. Each PNG is 1366×768. Chrome was Google Chrome 155 in a temporary profile, in its own window. The debugger was bound to 127.0.0.1.

The display is 1920×1080. A normal window reached an inner size of 1920×1005; Windows clamped the outer height at 1100. The 1920×1080 checks use that same Chrome window's layout viewport at scale 1. `window.innerWidth` was 1920 and `window.innerHeight` was 1080. The PNGs `frontend/evidence/m1a/create-1920.png` and `frontend/evidence/m1a/details-1920.png` are 1920×1080. The validated create panel was 843 px tall and ended at y 1064. Create account and outlined Cancel were both fully visible without scrolling the panel. Close on the details panel was fully visible. There was no horizontal overflow. On the real 1924×1005 window, Tab again reached Create account with a solid outline.

- `npm run lint`, `npm run typecheck`, `npm test`, and `npm run build` — exit 0. 36 files, 228 tests passed. The build chunk is `dist/assets/index-DQHenxgM.js`, 1,007.20 kB, gzip 286.34 kB. The chunk-size warning remains.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 228 ms after this browser session. `lithograph_beta_test` is setup-required. The development database was not reset.
- The development frontend was not listening on port 5173. It was started with `npm run dev -- --port 5173 --strictPort --host 127.0.0.1`, using the default proxy to `http://localhost:5180`. The Development API on port 5180 was left running. The temporary Chrome window and the test servers were closed. The existing Chrome process was left running.

## Previous slice

This is the completed B2 record. The current slice is immediate account transfers. The M1a record is above.

**B2 — Cost information on Order details and Project details, with one optional estimated-cost designation (A-CAL-24). Not production-ready.** Actual cost is unchanged: it is the sum of effective allocations. An order shows its order-target allocations. A project shows its direct project allocations plus allocations to its current child orders, once each. Overhead and an unallocated purchase amount are excluded. Paying a purchase is not a cost event.

A template version may designate at most one calculated number as its total estimated cost. The designation is optional and starts unset. It is not the `estimated_cost` visibility class (A-CAL-20) and it is not `ForCustomerPrice` (A-CAL-15). The card does not infer a total from a label, choose the first cost field, or add intermediate results. Draft validation and publication reject an input, a non-numeric field, and more than one designated field. A published version, a retired version, and a saved result are not modified. A rename keeps the stable field id. The release fingerprint changes only when the designation is set on a field inside that output's dependency closure, so an existing authorization stays valid until then. The numerical engine stays 3.0.

The order card reads the designated output from the latest saved calculation and the template version pinned by that calculation. It does not evaluate again. `saved` returns the exact stored text and that field's unit. It does not round, convert, or assume AMD. `missing`, `previous_order_type`, `undesignated`, and `unavailable` have no amount. Zero is `saved` with amount `0`. `unavailable` covers a missing output, a missing state, an error state, or a stored text that is not an exact decimal, and it includes no field id, formula, code, or message. A project card stays `not_derived` and does not add child estimates (A-PRC-19). The order type, result, designation, and output are read in one repeatable-read snapshot.

`costs.view_estimated` and `costs.view_actual` are enforced independently. `calculation.use`, `sales.view_selling_price`, `purchasing.view_supplier_prices`, and `costs.view_actual` do not grant estimated-cost visibility. A permitted total does not include the supplier rates behind it. Q-06, quantity-break matching, and basis conversion stay open.

The designer shows Total estimated cost on a calculated number, in the existing field settings. The order and project workspaces keep three independently scrolling columns. An unsaved calculator draft does not replace the saved card. Add purchase and the actual-cost section are unchanged. Cash & Bank and payments are not started.

The reserved financial area in column 3 holds the Estimated cost and Actual cost sections. Allocation lines stay paged in PostgreSQL at 50 or 100 rows. The actual-cost totals are the full sums from one repeatable-read snapshot. Add purchase still opens the shared purchase panel and does not allocate. An empty allocation set is 0 AMD. A non-AMD allocation refuses the actual-cost total. Actual-cost amounts stay exact whole AMD. Migration `20261016081312_AddEstimatedCostDesignation` adds `calculation.template_elements.for_estimated_total`, default false, plus a check and a partial unique index. It does not update existing rows. It was applied to `lithograph_beta_dev` only. Development business data was not reset. `D:\Lithograph ERP` was not changed.

### Endpoints

| Route | Authorization |
|---|---|
| `GET /api/purchasing/orders/{orderId}/actual-cost` | `work.view_work` and `costs.view_actual` |
| `GET /api/purchasing/projects/{projectId}/actual-cost` | `work.view_work` and `costs.view_actual` |
| `GET /api/calculation/orders/{orderId}/estimated-cost` | `work.view_work` and `costs.view_estimated` |
| `GET /api/calculation/projects/{projectId}/estimated-cost` | `work.view_work` and `costs.view_estimated` |

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Release` — exit 0. 285 passed, 0 failed, about 1 second. An undesignated field keeps its release fingerprint. Designating the released output, or a field it references, changes that fingerprint. Designating an unreferenced field does not. The designation does not by itself require a Director release.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release` — exit 0. 200 passed, 0 failed, 1 minute 38 seconds. The earlier actual-cost cases still pass. A template with no designation stays `undesignated` and has no amount. Designation on an input is rejected. Two designations are rejected. A result saved before the designation stays undesignated after a later publication, and its stored outputs are unchanged. Renaming the designated field keeps its field id. The next save returns `saved`, amount `12.125`, unit `USD`, sequence 2. The labeled intermediate field value 14 is not selected. Zero is `saved` with amount `0`. A division-by-zero output and a missing input are `unavailable`, with no amount, no zero, and no error text. A later order type is `previous_order_type` with no amount. A project stays `not_derived`. Calculator use plus selling-price and supplier-price visibility, and actual-cost visibility, receive 403 and no amount. Agreed-price, obligation, purchase, and allocation counts stay unchanged, and the order and project actual costs stay 0. A paused read keeps sequence 1, amount 14, and order type Poster while another session changes the order type and saves amount 6. The following read is sequence 2, amount 6, order type Card.
- `npm run typecheck` (`tsc -b`) — exit 0.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 35 files, 225 tests passed. The designer sends the designation on one calculated number and clears it on the others. The order card shows `12.125 USD` and a saved zero, and an unavailable output is not shown as zero.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-Dkar3v9m.js`, 997.03 kB, gzip 283.81 kB. The existing chunk-size warning remains.
- Migration `20261016081312_AddEstimatedCostDesignation` was reviewed and applied to `lithograph_beta_dev`. It adds a non-null boolean with default false, a check, and a partial unique index. It does not rewrite rows.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 212 ms after the browser session. `lithograph_beta_test` is setup-required with zero users. The development database was not reset.
- Development API restarted with `dotnet run --launch-profile http -c Release --no-build`. Hosting environment Development, listening on `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401. Vite on port 5173 was left running. The Testing API on port 5181 and Vite on port 5174 were stopped.

Cash & Bank and payments are not started. Q-06, quantity-break matching, and basis conversion stay open. A project selling price is still not derived (A-PRC-19).

### Isolated browser session for the designation

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Vite on port 5173 was left running. The session used one published template, Browser estimate, and standalone order ORD-2026-000001, Browser poster. The designated field is Foreign total, a calculated USD field whose formula reads a USD constant of 12.125. A separate calculated field is labeled Estimated cost and is not designated. The saved calculation used width 7, so that undesignated field is 14.

DOM measurements are separate from the screenshots. At 1366×768 the designer viewport was 1366 by 768. Components, Template layout, and Field settings each had `overflow-y: auto` and a client height of 401. Field settings had a scroll height of 787. Setting its scroll position to 240 left the other two columns at 0. The Total estimated cost button had the contained style and was disabled because the opened version is published. Its helper text says the designation is one calculated number and is separate from the estimated-cost visibility class and the customer-price output. The 1366 screenshot shows the three designer columns and that button.

On the order, the three columns had `overflow-y: auto`, tops at 172, and widths 410, 472, and 452. The financial column's scroll height was 1380 against a client height of 589. Scrolling it to 791 left the other columns at 0. The estimated-cost region read “Saved calculation 1. Estimated cost: 12.125 USD.” Actual costs read “Allocated cost: 0 AMD.” Agreed price still said none was set. Typing 3 into the unsaved draft changed the draft line to “Estimated cost: 6” and left Foreign total at 12.125 USD. The cost card stayed on the saved 12.125 USD, and Save calculation became enabled. The order Save button stayed disabled. The 1366 screenshots show the unsaved draft and, after scrolling only the financial column, the saved estimate and the 0 AMD actual cost.

At 1920×1080 the order viewport was 1920 by 1080. The columns were 581, 668, and 639 wide, starting at 8, 597, and 1273. The financial column's scroll height was 1380 against 901. Scrolling it to 400 left the team column at 0. The card text was unchanged. The designer columns were 240, 1236, and 380 wide, starting at 24, 272, and 1516, each with `overflow-y: auto`. Field settings scrolled to 74 and Template layout stayed at 0. The designation button was still contained and disabled. The 1920 screenshots show the wider order and designer layouts, and the capture frame does not include the right-hand column that the DOM measurements place inside the 1920 viewport. The device-metrics override was cleared afterward.

### Earlier actual-cost browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Vite on port 5173 was left running. The session used isolated data: project PRJ-2026-000001 Parent job, child orders ORD-2026-000001 Child banner one and ORD-2026-000002 Child banner two, and one purchase from Cost mill on 2026-10-15 allocated 140,000 AMD and 100,000 AMD to those children, 20,000 AMD directly to the project, and 30,000 AMD to overhead. These are DOM measurements. No screenshot was captured. The first Vite process on 5174 had no API proxy and the page said it could not reach the server. It was restarted with the proxy pointed at port 5181, and the checks below used that process. This session predates A-CAL-24, so its estimate text is the undesignated status.

A Director opened the order. Estimated cost read “Saved calculation 1 has no designated estimated-cost output. This is not zero.” Actual costs read “Allocated cost: 140,000 AMD.” The line was “This order. Cost mill. Purchased 2026-10-15. Allocated 140,000 AMD.” The page did not contain 290,000 or 30,000. The calculator section still showed the saved fields “Estimated cost: 14” and “Foreign estimate: 3 USD” because this account can see those calculator fields. The cost card did not add them. Changing the title to “Unsaved banner” and opening Add purchase stayed on the order URL. The panel said “Recording this purchase does not allocate its cost to this order. Allocation stays a separate step.” The title stayed “Unsaved banner”. Cancel closed the panel and the title remained. Discard restored “Child banner one”. Open purchase opened the existing purchase details, which still show that purchase's supplier total, payable, and allocation draft. The order card stayed at 140,000 AMD. The details were closed without saving. The cost sections have no Paid now, payment, or warehouse control. Customer payments still say they are managed on the project. Supplier payments still say financial information is not available yet.

At 1366×768 the order document client width and scroll width were both 1366, and the client height and scroll height were both 768. The header sat outside the columns, from top 52 to bottom 164. Three columns used `overflow-y: auto`, from top 172 to bottom 760. The financial column's scroll height was 1005 against a client height of 589. Scrolling it set the column scroll positions to 0, 0, and 416. The header stayed at top 52 and the page scroll stayed 0. Actual costs were then inside the viewport, at top 360. At 1920×1080 both widths were 1920 and both heights were 1080. The header ran from top 52 to bottom 191. The columns ran from top 199 to bottom 1072, with widths 581, 668, and 639. The financial column's scroll height was 990 against 874. Scrolling it left the other columns at 0 and moved only that column, to 116. The header stayed at top 52.

A Director opened the project. Estimated cost read “A project estimate is not taken from its child orders. No project estimated-cost output is designated. This is not zero.” Actual costs read “Direct costs: 20,000 AMD.”, “Child-order costs: 240,000 AMD.”, and “Actual cost: 260,000 AMD.” The lines were the 20,000 AMD direct allocation and the two child allocations of 140,000 AMD and 100,000 AMD. The page did not contain 290,000, 30,000, margin, or profit. Add purchase stayed on the project URL and said recording does not allocate the cost to this project. The unsaved title “Unsaved project banner” stayed while the panel was open. Cancel and Discard restored “Parent job”. Supplier payments still say project costs are not available yet. That placeholder is the reserved payments area, not the actual-cost section.

At 1920×1080 the project client and scroll sizes were both 1920 by 1080. The header ran from top 52 to bottom 206 and was outside the columns. The columns ran from top 214 to bottom 1072. The financial column's scroll height was 1202 against 859. Scrolling it left the other columns at 0 and moved that column to 343. The header stayed at top 52. At 1366×768 both widths were 1366 and both heights were 768. The columns ran from top 214 to bottom 760, with widths 410, 472, and 452. The financial column's scroll height was 1202 against 547. Scrolling it to 600 left the other columns at 0, kept the header at top 52, and brought Actual costs to top 214 inside the viewport. The page did not scroll.

A seller with calculator use, work visibility, and selling-price visibility, and without either cost permission, opened both pages. Each cost section said the account does not have permission to view that class. The project page did not contain 260,000, 240,000, 20,000, 140,000, 14, USD, Open purchase, or Add purchase. The order calculator showed Width 7 and did not show the estimated-cost field or the USD constant. It had no purchase actions.

An estimated-cost viewer without calculator use and without actual-cost visibility opened the order. Estimated cost repeated that saved calculation 1 has no designated output and is not zero. Actual costs refused permission. The calculator said the account cannot use it. The page did not contain 140,000, USD, or a purchase action. The same account on the project saw the not-derived estimate and the actual-cost refusal, with no 260,000, 140,000, 14, or Poster.

A previous-type estimate, a missing estimate, a mixed-currency refusal, an allocation reduction, and a correction were checked by the integration tests and were not repeated in the browser. The browser opened Add purchase and cancelled it. It did not post a purchase. The integration test covers a recorded purchase that adds no allocation. The screenshot tool was not used, and the viewport figures above are DOM measurements after a device-metrics override. That override was cleared afterward.

The test servers were stopped afterward and the test database was reset. No development purchase was created.

## A-PUR-30 record

**Purchase price as a manual calculator source (A-PUR-30). Not production-ready.** A rate slot may be a supplier quotation, a purchase price, or an internal rate. The designer adds Purchase price to the existing source control. A published template stays immutable. Changing its source is a draft revision and a new publication. A relevant source change invalidates release authorization. That includes a source named only in the untaken branch of a conditional formula, because the stored formula still contains both keys and the release fingerprint includes the rate source kind. The engine stays 3.0. Adding this source is template configuration. It does not change the formula language, a value, or a state of an existing program. Raising the major would refuse every published calculator that records major 3 (`RateSelectionRules` refuses a different engine major).

Selection requires `calculation.use` and `purchasing.view_supplier_prices`. There is no automatic ranking, selection, conversion, or replacement of a saved result. `GET /api/calculation/rate-options/purchase-prices` is searchable and paged in PostgreSQL. It lists every stored version of a purchase-sourced price, including an earlier version. An option shows the permitted supplier identification, amount, currency, basis, quantity unit, batch or range, tax label, and version. The B1d visibility rule still applies: without purchase access (`costs.view_actual` or `purchasing.record_purchases`), the option omits the purchase id, line id, purchase date, and specification, and search does not use the stored specification. A purchase date is not a validity period and is not stored as `validFrom` or `validTo`.

The server reads the immutable version. A client-supplied amount is ignored. A batch total stays a batch total. Currency, basis, quantity-unit confirmation, and unclear-cost-basis confirmation reuse the existing checks. Tax is not calculated. Units and currencies are not converted.

A saved rate row stores `purchase_price_version_id` and copies the amount, currency, basis, batch, range, tax label, and supplier already stored for a selected rate. The quantity unit stays on the sealed price version. A later purchase correction or a later price revision does not change that snapshot. Quotations and internal rates stay on their existing columns. Historical templates, releases, and results were not rewritten.

P-34 stays in force. A caller who cannot view supplier prices may calculate with a valid server-owned previous selection on the same order and the same order type. The server reloads the stored version only when the element's source kind still matches that row. That caller cannot send an arbitrary hidden version or reuse another order's authorization. The response omits the restricted amount, identifiers, and source details. A released selling-price output still requires `sales.view_selling_price`. A formula that returns the hidden rate itself as that selling-price output will show the number to a selling-price viewer. The rate field stays hidden.

A purchase-price slot requires `supplier_price` sensitivity, including through dependencies and both conditional branches. Purchase totals, allocations, payables, customer agreed prices, receivables, and payments stay unchanged. B2, payments, and warehouse functionality are not started. Quantity-break matching, basis conversion, and Q-06 stay open.

Migration `20261016023249_AddPurchasePriceCalculatorSource` adds nullable `calculation.result_rates.purchase_price_version_id`, index `IX_result_rates_purchase_price_version_id`, and Restrict foreign key `calculation_result_rates_purchase_price_version_id_fkey` to `purchasing.purchase_supplier_price_versions`. It widens `calculation_elements_rate_ck` and `calculation_result_rates_source_ck` to accept source `purchase`. The quotation and internal-rate branches now also require `purchase_price_version_id` to be null, so existing rows stay valid. It seeds nothing. It was reviewed and applied to `lithograph_beta_dev` only. The development database was not reset and was not re-counted. The last recorded development counts remain those from C7a. `D:\Lithograph ERP` was not changed.

### Endpoint

| Route | Authorization |
|---|---|
| `GET /api/calculation/rate-options/purchase-prices` | `calculation.use` and `purchasing.view_supplier_prices` |

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Release` — exit 0. 284 passed, 0 failed, about 1 second, including the cross-module foreign-key list with `calculation.result_rates.PurchasePriceVersionId`.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release` — exit 0. 196 passed, 0 failed, 1 minute 48 seconds. That run includes manual purchase-price selection, historical versions, exact `12.125` and output `24.250`, currency and batch rejection, a forged version, a purchase version sent as a quotation, an ignored client amount, cross-order reuse rejected, authorized reuse of the same order without the hidden amount or source facts, a snapshot that stays `24.250` / `12.125` after a price revision and a purchase correction, quotation and internal-rate behavior, release invalidation when a draft changes another slot's source, engine major 3 minor 0, and unchanged obligation and agreed-price counts. The payable stayed `32` after the calculation save and became `40` only after an explicit correction.
- `npm run typecheck` (`tsc -b`) — exit 0.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 34 files, 220 tests passed. One purchase-price dialog assertion needed `findByRole` because the search waits 400 ms.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-C8VLSwAr.js`, 990.12 kB, gzip 281.80 kB. The existing chunk-size warning remains.
- The reviewed migration SQL adds the nullable column, the index, the Restrict foreign key, and the widened checks. It does not seed rows. `dotnet ef database update` applied `20261016023249_AddPurchasePriceCalculatorSource` to `lithograph_beta_dev` only.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 211 ms before the browser seed and 236 ms after the browser session. `lithograph_beta_test` is setup-required with zero users. The development database was not reset and was not re-counted.
- Development API restarted with `dotnet run --launch-profile http -c Release --no-build`. Hosting environment Development, listening on `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401. An earlier start in this finish step passed `--no-launch-profile` and listened on port 5000; that process was stopped before this listener started. Vite on port 5173 was left running. The Testing API on port 5181 and Vite on port 5174 were stopped.

The next slice is not started. B2, payments, and warehouse functionality remain out of scope. Q-06, quantity-break matching, and basis conversion stay open.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Vite on port 5173 was left running. The session used isolated data on that database: order `01a1429b-888a-7934-bd8d-95bc167bef43`, reference ORD-2026-000001, customer Poster client, supplier Price mill, purchase date 2026-10-15, specification mill-secret-paper, unit price 12.125 AMD, and a saved calculation with width 2 and selling price 24.250 AMD. These are DOM measurements. No screenshot was captured.

A Director opened Choose purchase price. The dialog title was Purchase prices, with “A recorded purchase date is not a validity period. The calculation uses the version you select.” The option included the specification and “Purchased 2026-10-15. That date is not a validity period.” because a Director can read the purchase. After selecting that version, confirming Quantity unit and Calculation cost basis, and entering width 2, the draft showed “Price mill, version 1, 12.125 AMD, per sheet, quantity unit sheet, tax excluded. A purchase date is not a validity period.”, “Width: 2”, “Bought rate: 12.125 AMD”, and “Selling price: 24.250 AMD”. Agreed price stayed “No agreed price yet.” At 1366×768 the document client width and scroll width were both 1366, and the client height and scroll height were both 768. The draft selling-price line was inside the viewport, top 733.40625, bottom 754.40625, left 915.484375, right 1330. At 1920×1080 both widths were 1920 and both heights were 1080. The same line was inside the viewport, top 733.40625, bottom 754.40625, left 1281.984375, right 1884.

A supplier-price viewer without purchase access, signed in as viewer, opened Purchasing → Supplier prices → Purchase prices. The list, detail, and history showed Source: Purchase, Price mill, and 12.125 AMD, with basis per sheet, quantity unit sheet, and tax Excluded. The page did not contain mill-secret-paper, 2026-10-15, Purchased, or Open purchase. At 1366×768 the history line was inside the viewport, top 477, bottom 519, with client and scroll widths 1366 and heights 768. At 1920×1080 the history line was inside the viewport, top 477, bottom 498, with client and scroll widths 1920 and heights 1080. On the same order, Choose purchase price listed “Price mill, version 1, 12.125 AMD, per sheet, quantity unit sheet, tax excluded.” The dialog repeated that a recorded purchase date is not a validity period and did not show the specification or a purchase date. At 1366×768 the dialog ran from top 261.9375 to bottom 506.0625. At 1920×1080 it ran from top 417.9375 to bottom 662.0625. Both fit the viewport, with no horizontal overflow. The saved calculation showed Bought rate 12.125 AMD to this viewer, who can see supplier prices, and did not show the selling-price output.

A restricted calculator user, signed in as seller, opened the same order. Choose purchase price was absent. Saved calculation 1 showed Width 2 and Selling price 24.250 AMD. Entering width 2 produced the same draft selling price from the authorized previous selection. The page did not contain 12.125, Price mill, mill-secret-paper, or the purchase date. At 1366×768 the selling-price line was inside the viewport, top 290.625, bottom 311.625, left 915.484375, right 1330, with client and scroll widths 1366 and heights 768. At 1920×1080 the same line was inside the viewport, top 290.625, bottom 311.625, left 1281.984375, right 1899, with client and scroll widths 1920 and heights 1080.

The designer publication path, forged selections, cross-order reuse, and the snapshot after a correction were checked by the integration tests and were not repeated in the browser. The seller's financial sections said financial information was not available, which matches that account's permissions. The test servers were stopped afterward and the test database was reset. No development purchase was created.

## B1d record

**B1d — An explicit supplier-price record sourced from a posted purchase line. Not production-ready.** The user opens Save as supplier price on an original purchase line, reviews the amount, currency, price basis, quantity unit, optional batch and quantity range, and tax label, then submits them. The stored amount is the submitted amount. A batch quantity is stored beside it and is not used to divide it. Recoverable tax does not set Included, Excluded, or Unknown. A purchase that already has a correction leaves the amount blank and says the line is an original fact, so the submitted amount is reviewed. The source is `purchase`, with Restrict references to the purchase and its original line, plus the original line context. It is not a supplier quotation and not an internal machine or labor rate. A later correction does not rewrite a recorded version. A later explicit save appends a version and keeps the earlier one. Saving changes none of the purchase figures, allocations, supplier payable, payments, saved calculation snapshots, or agreed customer prices. B2, payments, and warehouse functionality are not started. Quantity-break matching, basis conversion, and Q-06 stay open.

`purchasing.save_purchase_supplier_price` is one financial command. The command runner owns the transaction. The idempotency record uses the existing financial class, so it does not expire. The same actor, key, and payload returns the stored price. A different payload returns 422 `IDEMPOTENCY_KEY_REUSED`. An overlap returns 409 `IDEMPOTENCY_IN_PROGRESS`. A lost response keeps the original key, and an authorized recovery reads that key. The submitted amount uses the existing supplier-price scale: positive, at most six decimal places. A whole-AMD purchase total does not become a whole-number rule for this amount. The submitted currency must be the purchase currency, which for a purchase is AMD.

Creation and revision require `purchasing.manage_supplier_prices` and purchase access (`costs.view_actual` or `purchasing.record_purchases`). The check runs on the API and in the owning service, including replay and recovery. Recording a purchase or allocating cost does not grant it. Reading the stored price uses `purchasing.view_supplier_prices` or management. That read does not grant purchase access. Without purchase access, list, detail, history, and recovery omit the purchase and line identifiers and the copied purchase facts, and search does not use the stored specification. The stored version still keeps them. The Purchase prices view shows those facts, and an Open purchase action, only when the response includes them and the caller may open the purchase. This record does not add a purchase price to calculator selection. The following slice does that under A-PUR-30.

The purchase line opens a compact panel. The source purchase, line, original quantity, unit price, basis, and line total stay visible with the submitted amount and basis. Quantity unit, batch, range, and tax treatment are separate fields. The helpers say a batch does not divide the amount, a range is not converted, and recoverable tax does not set the tax label. Save supplier price and outlined Cancel supplier price are in the panel. A dirty draft asks before it is left. While a save is in flight the fields are locked and the button says it is saving. An uncertain response keeps the original key. Supplier prices has a Purchase prices view. Its rows and history say Source: Purchase. Quotations stay a separate view.

Migration `20261015194238_AddPurchaseSupplierPrices` adds `purchasing.purchase_supplier_prices` and `purchasing.purchase_supplier_price_versions`. The version checks keep source `purchase`, the six-decimal amount, AMD, the tax labels, and the batch and range quantity rules. The copied source line total stays whole AMD. One price belongs to one purchase line. Foreign keys are Restrict, including the supplier and the actor. The migration seals update and delete of a version. The parent version counter stays mutable. It was reviewed before it was applied to `lithograph_beta_dev`. It seeds nothing. The development database was not reset and was not re-counted. The last recorded development counts remain those from C7a. `D:\Lithograph ERP` was not changed.

### Endpoints

| Route | Authorization |
|---|---|
| `GET /api/purchasing/purchase-prices` | `purchasing.view_supplier_prices` or `purchasing.manage_supplier_prices` |
| `GET /api/purchasing/purchase-prices/{id}` | same read |
| `GET /api/purchasing/purchase-prices/{id}/versions` | same read |
| `GET /api/purchasing/purchase-prices/by-line/{lineId}` | supplier-price management and purchase access |
| `GET /api/purchasing/purchase-prices/recoveries/{idempotencyKey}` | same, rechecked before lookup |
| `POST /api/purchasing/purchase-prices` | same, rechecked on the command and on replay |

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Release` — exit 0. 284 passed, including the cross-module foreign-key list.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release --no-build` — exit 0. 194 passed, 0 failed, about 1 minute 49 seconds. That run includes the three purchase-price facts: the submitted amount and source context stay exact and the purchase, payable, allocation, quotation, calculation, and agreed price stay unchanged; the same key replays and a changed payload is rejected; management plus purchase access is required, and record or allocate permission alone is refused. A quotation stays a quotation.
- `dotnet build src/Lithograph.Api/Lithograph.Api.csproj -c Release` — exit 0. 0 warnings, 0 errors. This was the build before the migration was applied.
- `npm run typecheck` (`tsc -b`) — exit 0.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 34 files, 217 tests passed.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-CtT4J-SK.js`, 987.03 kB, gzip 281.12 kB. The existing chunk-size warning remains.
- The reviewed migration SQL creates the two tables, their checks, Restrict foreign keys, and the version seal. It does not seed rows. `dotnet ef database update` without `--no-build` applied `20261015194238_AddPurchaseSupplierPrices` to `lithograph_beta_dev` only. An earlier `--no-build` attempt stopped on `PendingModelChangesWarning` because that assembly was older than the snapshot. It was not applied that way.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 207 ms before the browser session and 206 ms after it. `lithograph_beta_test` is setup-required with zero users. The development database was not reset and was not re-counted.
- Development API restarted with `dotnet run --launch-profile http -c Release --no-build`. Hosting environment Development, listening on `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401. No development purchase was created. Vite on port 5173 was left running.

B2, payments, and warehouse functionality remain out of scope. Q-06, quantity-break matching, and basis conversion stay open.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Vite on port 5173 was left running. The session created a director, the supplier Board mill, and one purchase on that database only: quantity 2, unit price 1.5 AMD, basis sheet, supplier line total 3 AMD. The supplier payable was 3 AMD.

Save as supplier price identified Source: Purchase, Board mill, purchased 2026-10-15, line 1. The amount started at 1.5, the currency at AMD, the basis and quantity unit at sheet, the batch empty, and the tax label blank. Saving before a tax label showed “Enter the amount, currency, price basis, quantity unit, and tax treatment.” Changing the amount to 1.25 and choosing Cancel opened “You have unsaved changes”; Stay kept 1.25. Cancel supplier price is outlined: a 1px solid border and a transparent background. The saved price was 1.5 AMD with batch quantity 4 and tax Unknown. The purchase line stayed at unit price 1.5 AMD and line total 3 AMD, and the payable stayed 3 AMD. While the save was in flight the fields were disabled and the button read “Saving the supplier price…”.

Purchase prices listed “Source: Purchase” and “1.5 AMD · Batch total”, with batch quantity 4 and basis sheet on separate lines. The detail repeated the original line total of 3 AMD. History read “Current version 1” and “Source: Purchase.” Quotations said “No supplier quotations yet.”

A Director correction then changed the supplier total from 3 AMD to 5 AMD. The original line stayed at 3 AMD and the payable became 5 AMD. Opening Save as supplier price again left the amount empty, showed that the line is an original purchase fact and is not taken from a corrected total, and still showed the previously submitted amount of 1.5 AMD.

A Recorder role with only Record purchases, and a recorder account in that role, could open the purchase and see the 5 AMD payable and the original 3 AMD line. Save as supplier price was not shown. Correct purchase was not shown. Supplier prices said “You do not have permission to view supplier prices.”

At 1366×768 the document content width was 1366 and the scroll width was 1366. The page scroll height was 768 against a 768 client height. The current-version history line was inside the viewport, from top 527 to bottom 569. At 1920×1080 the content width was 1920 and the scroll width was 1920. The page scroll height was 1080 against a 1080 client height. The history line was inside the viewport, from top 506 to bottom 548. These are DOM measurements. No screenshot was captured. A lost response was not induced in the browser; the integration tests cover same-key retry, a changed payload, overlap, and recovery.

The test servers were stopped afterward and the test database was reset. No development purchase was created.

## B1c record

**B1c — Immutable purchase corrections and later recoverable-tax confirmation. Not production-ready.** Only an active Director may post a correction or confirm recoverable tax. The check runs on posting, replay, and recovery. A correction is appended. The original purchase and its original lines stay. Current supplier total, tax state, recoverable amount, and actual cost come from the latest correction, or from the original purchase when none exists. The unallocated remainder is that actual cost minus the effective allocations. Existing allocation amounts are not redistributed, removed, or scaled. A correction whose actual cost would fall below the allocated total is rejected and tells the caller to reduce the allocations explicitly first. A supplier-total change adjusts the existing supplier payable by the new total minus the previous total and links that one adjustment to the correction. A tax-only confirmation changes actual cost and writes no payable adjustment. AMD-only whole supplier totals and recoverable amounts stay. Confirmed recoverable tax may be zero and cannot exceed the supplier total. Unconfirmed stays distinct from confirmed zero. Quotation semantics, saved calculation snapshots, and customer agreed prices are unchanged. B1d, B2, and payments are not started. Quantity-break matching, basis conversion, and Q-06 stay open.

`purchasing.correct_purchase` is one financial command. Purchasing appends the correction. Finance adjusts the existing payable only when the supplier total changes. Both commit or roll back together. The command runner owns the transaction. The same permanent idempotency key and payload returns the stored purchase. A different payload returns 422 `IDEMPOTENCY_KEY_REUSED`. An overlapping request returns 409 `IDEMPOTENCY_IN_PROGRESS`. A lost response keeps the original key, and recovery looks up that key. A stale expected correction sequence returns 409 `CONCURRENCY_CONFLICT`. After the purchase and cost-allocation locks, the command re-reads the current figures and the effective allocations. The finance payable lock is taken only when the supplier total changes, and it follows those purchasing locks. Allocation saves use the same purchase and cost-allocation locks and cap the allocated total against the current actual cost.

Purchase list and detail reads take one repeatable-read snapshot in the command runner. That snapshot covers the purchase, its lines, its corrections, the effective allocations, the allocation sequence, and, for a detail, the supplier payable and the correction deltas. The B1b pause still sits between the allocation rows and the allocation sequence, inside that snapshot. A details read paused across a tax-only correction stays on the earlier supplier total, actual cost, allocated total, remainder, payable, and history. The later read shows the confirmed actual cost and the new correction sequence.

The Purchases details panel keeps the original lines labeled as original facts. A Director opens Correct purchase in that panel. The draft shows the current and proposed supplier total, recoverable-tax state and amount, actual cost, allocated total, remainder, and payable change. A reason is required. Tax-only confirmation uses this same draft. Confirm correction opens an explicit dialog, and Post this correction sends the original key. Cancel correction is outlined. A dirty draft asks before the details are closed. While a correction is saving, the draft is locked and the button says it is saving. An uncertain response keeps the original request and offers retry and an authorized lookup. There is no Paid now, payment, refund, purchase-sourced price, or order or project cost card.

Migration `20261015180649_AddPurchaseCorrections` adds `purchasing.purchase_corrections` and a nullable `finance.obligation_adjustments.correction_id`. The correction checks keep whole AMD supplier totals, actual cost within that total, the two tax states, a required reason, and a positive sequence. Foreign keys are Restrict. One adjustment can link to one correction. The migration also seals update and delete of purchases, purchase lines, purchase corrections, and payable adjustments. It was reviewed before it was applied to `lithograph_beta_dev`. It seeds nothing and does not convert existing purchases. The development database was not reset and was not re-counted. The last recorded development counts remain those from C7a. `D:\Lithograph ERP` was not changed.

### Endpoints

| Route | Authorization |
|---|---|
| `GET /api/purchasing/purchases/correction-recoveries/{idempotencyKey}` | active Director, rechecked before lookup |
| `POST /api/purchasing/purchases/{purchaseId}/corrections` | active Director, rechecked on the command and on replay |

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Release` — exit 0. 284 passed, including architecture, lock-plan, purchase validation, and allocation validation tests.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release --filter "FullyQualifiedName~PurchaseCorrectionTests|FullyQualifiedName~PurchaseAllocationTests|FullyQualifiedName~PurchaseRecordingTests"` — exit 0. 8 passed. The first run of that filter failed in reset because the new seals reject delete. The guarded reset now disables those user triggers for its own delete and enables them again, as it already does for sealed calculation rows. A recording fixture that stores a historical line without a quantity unit or price basis disables only `purchasing_purchase_lines_seal` for that write and enables it again.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release` — exit 0. 191 passed. That run includes the correction, allocation, recording, architecture-sensitive, and lock behavior covered by the integration suite.
- `dotnet build src/Lithograph.Api/Lithograph.Api.csproj -c Release` — exit 0. 0 warnings, 0 errors.
- `npm run typecheck` (`tsc -b`) — exit 0. It was run again after the history-line punctuation fix.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0, including the second run.
- `npm test` — 33 files, 213 tests passed, including the second run after the history-line fix.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-B_NSQ7lJ.js`, 971.23 kB, gzip 278.57 kB. The existing chunk-size warning remains.
- The reviewed migration SQL creates the correction table, its checks, Restrict foreign keys, the nullable correction link, and the update/delete seals. It does not seed or convert rows. `dotnet ef database update` applied `20261015180649_AddPurchaseCorrections` to `lithograph_beta_dev` only.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 226 ms before the browser session and 224 ms after it. `lithograph_beta_test` is setup-required with zero users. The development database was not reset and was not re-counted.
- Development API restarted with `dotnet run --launch-profile http -c Release --no-build`. Hosting environment Development, listening on `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401. No development purchase was created. Vite on port 5173 was left running.

The next slice is not started. B1d, B2, and payments remain out of scope. Q-06, quantity-break matching, and basis conversion stay open.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Vite on port 5173 was left running. The session created a director, the supplier Board mill, and one 100,000 AMD purchase on that database only, then allocated 40,000 AMD to company overhead.

The Director details showed Correct purchase, the original line total of 100,000 AMD, and the sentence that those lines are the original purchase facts. A proposed supplier total of 30,000 AMD showed the alert that corrected actual cost is below the allocated cost and left Confirm correction disabled. Closing that dirty draft opened “You have unsaved changes”; Stay kept the draft. Cancel correction uses the outlined button style. The confirmation dialog’s Cancel is also outlined. Posting 130,000 AMD with the reason “Supplier revised the invoice.” left the original line at 100,000 AMD, the supplier payable at 130,000 AMD, the allocation at 40,000 AMD, and the remainder at 90,000 AMD. The history line shows the 30,000 AMD payable increase. A second correction confirmed 10,000 AMD of recoverable tax with no supplier-total change. The payable stayed 130,000 AMD, actual cost became 120,000 AMD, the allocation stayed 40,000 AMD, and the remainder became 80,000 AMD. The history says there was no payable change. While each post was in flight, the draft fields were disabled, Cancel correction was disabled, and the button read “Saving the correction…”. The page has no Paid now control.

At 1366×768 the document content width was 1351 and the scroll width was 1351, so there was no horizontal overflow. The page scroll height was 1487 against a 768 client height. At 1920×1080 the content width was 1905 and the scroll width was 1905. The page scroll height was 1445 against a 1080 client height. After scrolling, the second correction line was inside the viewport and Correct purchase was still present. These are DOM measurements. No screenshot was captured. A lost response was not induced in the browser; the frontend test and the integration tests cover same-key retry and recovery. A non-director was not signed in during this session; the component test shows that a recorder does not see Correct purchase, and the API still enforces the Director check.

The test servers were stopped afterward and the test database was reset. No development purchase was created.

## B1b record

**B1b — Allocate a purchase's actual cost. Not production-ready.** Allocations use the purchase's current actual cost. Each row has one target: an order, a project, or company overhead. Amounts are positive whole AMD. The effective total cannot exceed actual cost. The unallocated remainder is actual cost minus that total. An optional source line must belong to the same purchase and is not a second cap. Cancelled work and finished work can receive an allocation. An allocation does not change work status, an agreed price, a receivable, the supplier payable, a payment, or a warehouse quantity. A-PUR-26 and A-PUR-27 still govern B1c and are not implemented. B1c, B1d, B2, and payments are not started. Quotation semantics, saved calculation snapshots, and customer agreed prices are unchanged. Quantity-break matching, basis conversion, and Q-06 stay open.

One financial command, `purchasing.allocate_purchase_cost`, appends an allocation revision and the versions for the desired active set. The command runner owns the transaction. The caller sends the sequence it read. A stale sequence returns 409 `CONCURRENCY_CONFLICT` and writes nothing. Reducing an amount or omitting a row appends a version and keeps the earlier amount. The same key and payload returns the stored purchase. A different payload returns 422 `IDEMPOTENCY_KEY_REUSED`. An overlapping request returns 409 `IDEMPOTENCY_IN_PROGRESS`. A lost response keeps the original key. Locks are the Work projects, then the Work orders, then the purchase, its lines, and one cost-allocation lock, in that order. A request accepts at most 50 rows. That cap is technical and is not a business rule.

A purchase-details read returns the allocation rows, allocated total, remainder, and sequence from one repeatable-read snapshot. The sequence is not read in a later autocommit query. Save and recovery responses use that same read, so they carry the same revision. Before this correction, pausing the details read after the allocation rows were loaded and committing another revision produced sequence 2 with the older 30 AMD rows. Submitting that older set with the newer sequence would have replaced the newer allocations. The regression now resumes on the snapshot taken before that commit: sequence 1 with 30 AMD allocated and a 70 AMD remainder. Posting the older draft with expected sequence 1 then returns 409 `CONCURRENCY_CONFLICT`. The newer revision stays at sequence 2, 50 AMD allocated, and a 50 AMD remainder, including on recovery of that save. Permissions, permanent idempotency, purchase locking, target rules, and project aggregation are unchanged. No migration was added.

`purchasing.allocate_purchase_costs` is enforced on the command, on replay, and on recovery. `costs.view_actual` and `purchasing.record_purchases` do not allocate. Target search also requires `work.view_work`. A caller who cannot view work does not receive order or project titles or references. Director receives the enforced permission through the existing catalog sync. No other role was granted it.

An order allocation counts toward that order. A project total is its direct allocations plus allocations to its child orders, once each. Overhead and the unallocated remainder are not job costs. The integration test allocates 140,000 and 100,000 AMD to two child orders and 20,000 AMD directly to their project. The project total is 260,000 AMD. There is no order or project cost card.

The Purchases details panel shows actual cost, the allocated total, and the unallocated remainder. A caller who may allocate and view work edits a draft and saves it. Cancel is outlined. A dirty draft asks before it is discarded. Posted purchase totals, tax, and the supplier payable stay as B1a recorded them.

Migration `20261015153133_AddPurchaseCostAllocations` creates `purchasing.cost_allocation_revisions`, `purchasing.cost_allocations`, and `purchasing.cost_allocation_versions`, with Restrict foreign keys and the one-target check. It was reviewed before it was applied to `lithograph_beta_dev`. It seeds nothing and does not convert existing purchases. The development database was not reset and was not re-counted. The last recorded development counts remain those from C7a. The development API on port 5180 was restarted on this build. `D:\Lithograph ERP` was not changed.

### Endpoints

| Route | Authorization |
|---|---|
| `GET /api/purchasing/purchases/allocation-targets` | `purchasing.allocate_purchase_costs` and `work.view_work` |
| `GET /api/purchasing/purchases/allocation-recoveries/{idempotencyKey}` | `purchasing.allocate_purchase_costs` |
| `POST /api/purchasing/purchases/{purchaseId}/allocations` | `purchasing.allocate_purchase_costs` |

Purchase list and detail reads stay on `costs.view_actual` or `purchasing.record_purchases`. They now include the allocation sequence, the allocated total, the remainder, and the active rows.

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Release` — exit 0. 283 passed. That was the B1b run. This correction ran the purchasing unit tests again: `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Release --filter "FullyQualifiedName~AllocationValidationTests|FullyQualifiedName~PurchaseValidationTests"` — exit 0. 14 passed.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release --filter "FullyQualifiedName~PurchaseRecordingTests|FullyQualifiedName~PurchaseAllocationTests"` — exit 0. 5 passed, including the new read-consistency regression. The earlier B1b run of the same filter passed 4 before that regression existed. The allocation tests cover a partial allocation, a full allocation, overhead, the unallocated remainder, over-allocation, a stale sequence, reduction and removal history, one target per row, a source line from another purchase, the 260,000 AMD project total counted once, a finished child order, a cancelled project, view and record users refused, target search without view work refused, labels hidden from a cost viewer, an agreed price absent from search, unchanged purchase totals, tax, payable, and agreed-price rows, rollback, same-key retry, a changed payload, lost-response recovery, and two concurrent requests. The first two allocation runs failed in the test harness: login ran before the first-run director setup, and removing an order row was rejected because the existence check counted the row being removed. Both were fixed before the B1b passing run. Purchase recording stayed at 2 passed.
- Before the snapshot, `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release --filter FullyQualifiedName~Allocation_ReadDoesNotPairOldRowsWithANewerSequence` — exit 1. The paused details response had allocation sequence 2 and allocated amount 30. The assertion expected 50 for that sequence. After the repeatable-read snapshot, the same regression is one of the 5 passing tests above. No frontend check was run. No frontend file changed.
- `dotnet build src/Lithograph.Api/Lithograph.Api.csproj -c Release` — exit 0. 0 warnings, 0 errors.
- `npm run typecheck` (`tsc -b`) — exit 0.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0. An earlier run failed because an effect wrote the allocation draft during render. The details panel now remounts when the saved sequence changes, and that effect was removed.
- `npm test` — 33 files, 211 tests passed.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-Bf7qxfS4.js`, 961.21 kB, gzip 276.78 kB. The existing chunk-size warning remains.
- The reviewed migration SQL only creates the three allocation tables, their checks, Restrict foreign keys, and indexes. `dotnet ef database update` applied `20261015153133_AddPurchaseCostAllocations` to `lithograph_beta_dev` only. It seeds nothing. The development database was not reset and was not re-counted. This correction adds no migration.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 197 ms before the browser session and 228 ms after it. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. After this correction the same filter passed again in 203 ms. The development database was not reset and was not re-counted.
- Development API restarted with `dotnet run --launch-profile http -c Release`. Hosting environment Development, listening on `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401. No development purchase was created. After this correction the listener on 5180 was stopped so the Release build could replace its files, then started again with `dotnet run --launch-profile http -c Release --no-build`. Hosting environment Development, `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401. No development purchase was created. Vite on port 5173 was left running.

The next slice is not started. B1c, B1d, B2, and payments remain out of scope. Q-06, quantity-break matching, and basis conversion stay open.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Vite on port 5173 was left running. The session created a director, the supplier Board mill, one project, one child order, and one purchase on that database only. The test servers were stopped afterward and the test database was reset. No screenshot was captured.

- A purchase of 100 AMD opened with actual cost 100 AMD, allocated 0 AMD, and unallocated remainder 100 AMD. Save allocations was disabled before a draft. Adding company overhead of 150 AMD showed “This draft is more than the actual cost.” and Save showed “Allocations cannot exceed the actual cost.” The figures stayed at 0 allocated. An amount of 40.5 showed “Enter a whole AMD amount from 1 through 999,999,999,999. Fractions are not rounded.”
- An amount of 40 AMD showed “Draft total: 40 AMD. Unallocated remainder after save: 60 AMD.” and “This draft is not saved.” Cancel is `MuiButton-outlined` and opened “You have unsaved changes.” Stay kept 40. Saving with source line 1 stored allocated 40 AMD and remainder 60 AMD. The supplier payable stayed 100 AMD.
- A second row searched orders for “Banner” and offered `ORD-2026-000001 Banner child (open)`, with no agreed price. Saving 60 AMD on that order, also referencing line 1, stored allocated 100 AMD and remainder 0 AMD. The payable, supplier total, and actual cost stayed 100 AMD. The source-line text says it does not limit the amount.
- Changing the overhead amount from 40 to 20 and discarding the response after the server accepted it left “These allocations may still be saving.” and “Check whether the allocations were saved.” The browser sent one allocation POST. The check refreshed allocated 80 AMD and remainder 20 AMD. The payable stayed 100 AMD.
- A cost viewer, signed in through the page, saw the list remainder of 20 AMD and the same figures, with “Order · 60 AMD” and “Company overhead · 20 AMD.” The page did not show Save allocations, the order reference, or “Banner child.” It also did not show New purchase.
- At an emulated 1366×768 viewport the page reported innerWidth 1366 and innerHeight 768. The purchase heading started at left 757 and the list ended at 731, so they were side by side. The document scroll width was 1351. At an emulated 1920×1080 viewport the page reported innerWidth 1920 and innerHeight 1080. The heading started at left 1070 and the list ended at 1044. The document scroll width was 1920, and the unallocated remainder was inside the viewport.

## B1a record

**B1a — Record a purchase and one supplier payable. Not production-ready.** This record is from before B1b. Q-45…Q-48 are recorded as A-PUR-26…29. B1a implements A-PUR-28 and A-PUR-29. A-PUR-26 and A-PUR-27 govern B1c and are not implemented. This correction adds the quantity unit and price basis required by A-PUR-14 and stores the reference as the exact product required by A-PUR-29. Quotation semantics, saved calculation snapshots, and customer agreed prices are unchanged. Quantity-break matching, basis conversion, and Q-06 stay open. Nothing converts one basis into another.

One financial command, `purchasing.record_purchase`, creates the purchase, its lines, the tax-confirmation state, the server-computed actual cost, and exactly one supplier payable. The command runner owns the transaction. A failure after the purchase write or the Finance write leaves neither row. The idempotency class is financial and does not expire. The same key and payload returns the stored purchase. A different payload returns 422 `IDEMPOTENCY_KEY_REUSED` and writes nothing. An overlapping request returns 409 `IDEMPOTENCY_IN_PROGRESS`. A lost response keeps the original key and is read back by that key.

The server computes the reference amount, the supplier total, the actual cost, and the payable. The client does not send those results. Quantity and unit price stay inside A-PUR-18 and A-PUR-15: positive, at most six decimal places, quantity through 999,999,999,999 and unit price through 999,999,999,999.999999. A new line also stores two texts: what the quantity measures, and what quantity one unit price applies to. Both are required, at most 80 characters, and are part of the idempotency fingerprint. A line stored before those texts existed keeps both empty. The panel says “Quantity unit not recorded” and “Price basis not recorded.” It does not invent a unit.

The reference is the exact product of those operands, kept as a canonical decimal string. `System.Decimal` multiplication of the approved maximum quantity `999999999999` and maximum unit price `999999999999.999999` returns `999999999998999999000000.0000`. The exact product is `999999999998999999000000.000001`. Validation, the internal consistency check, storage, the API, and the page all use that exact string. The supplier line total, recoverable amount, and payable stay whole AMD. A numeric difference between the reference and the line total requires an explicit confirmation and a reason. Nothing is rounded. Unconfirmed recoverable tax is stored as null and actual cost equals the supplier total. Confirmed zero is stored as 0 and stays distinct. Confirmed tax reduces actual cost and does not reduce the payable. Recoverable tax above the supplier total is rejected.

`purchasing.record_purchases` and `costs.view_actual` are enforced. Both are granted to Director and can be delegated. View access does not record or confirm. `purchasing.allocate_purchase_costs` is in the catalog, is not enforced, and has no action. Confirming recoverable tax requires active Director membership on the command, on replay, and on recovery. A non-Director with record permission can post only with tax recovery unresolved. Recording creates no payment, cash movement, or warehouse movement.

The Purchases tab lists supplier, date, supplier total, actual cost, tax state, and the unallocated remainder. At the end of B1a that remainder equalled actual cost. The same panel creates a purchase and shows the posted purchase. The draft states what the quantity measures and what one unit price applies to. Posted amounts are not edited. There is no Paid now, correction, or purchase-to-quotation action. Save, outlined Cancel, and Close use the existing dirty-draft guard.

Migrations `20261015125721_AddPurchases` and `20261015131314_AddPurchaseActorForeignKey` were already applied and were not edited. Migration `20261015140503_RecordPurchaseLineBasis` converts `reference_amount` with `USING reference_amount::text`, adds nullable `quantity_unit` and `price_basis`, and replaces the reference and difference checks. It is applied to `lithograph_beta_dev` only. It seeds nothing. The development database was not reset and was not re-counted. The last recorded development counts remain those from C7a. The development API on port 5180 was restarted on this build. `D:\Lithograph ERP` was not changed.

### Endpoints

| Route | Authorization |
|---|---|
| `GET /api/purchasing/purchases` | `costs.view_actual` or `purchasing.record_purchases` |
| `GET /api/purchasing/purchases/{purchaseId}` | `costs.view_actual` or `purchasing.record_purchases` |
| `GET /api/purchasing/purchases/recoveries/{idempotencyKey}` | The same read permission. A confirmed purchase also requires active Director membership. |
| `GET /api/purchasing/purchases/supplier-options` | `purchasing.record_purchases` |
| `POST /api/purchasing/purchases` | `purchasing.record_purchases`. A confirmed recoverable amount also requires active Director membership. |

### Checks

- `dotnet test tests/Lithograph.UnitTests/Lithograph.UnitTests.csproj -c Release` — exit 0. 282 passed. The first filtered purchase-validation run failed because `999999999999.999999` is above the quantity bound in A-PUR-18. The precision case now uses the permitted maximum quantity `999999999999` and maximum unit price `999999999999.999999`.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Release --filter FullyQualifiedName~PurchaseRecordingTests` — exit 0. 2 passed. The tests cover a missing quantity unit, a blank price basis, the stored unit and basis, a historical row with both texts null, the exact high-precision reference in the response and the stored column, a fingerprint change when the price basis changes, unconfirmed tax, confirmed zero, positive recoverable tax, a forged confirmation, one payable, no payment or warehouse table, rollback, replay, a changed payload, and recovery.
- `npm run typecheck` (`tsc -b`) — exit 0.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 33 files, 209 tests passed.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-BRREtl0X.js`, 949.42 kB, gzip 274.45 kB. The existing chunk-size warning remains.
- The reviewed migration SQL converts `reference_amount` with `USING reference_amount::text`. `dotnet ef database update` then applied `20261015140503_RecordPurchaseLineBasis` to `lithograph_beta_dev` only. It seeds nothing. The development database was not reset and was not re-counted.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, 206 ms before the browser session and 199 ms after it. `lithograph_beta_test` is setup-required with zero users. The development database was not reset.
- Development API restarted with `dotnet run --launch-profile http -c Release`. Hosting environment Development, listening on `http://localhost:5180`. `/health/live` 200, `/health/ready` 200, and anonymous `GET /api/purchasing/purchases` 401. No development purchase was created.

At the end of B1a, B1b, B1c, B1d, and payments were out of scope. Q-06, quantity-break matching, and basis conversion stay open.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). Vite on port 5173 was left running. The session created a director and the supplier Board mill on that database only, then two purchases. The test servers were stopped afterward and the test database was reset. No screenshot was captured.

- Save with a supplier and no quantity unit showed “Enter what the quantity measures.” Save after entering “sheet” and no price basis showed “Enter what one unit price applies to.”
- Quantity 2.5, unit price 10.50, and the texts “sheet” and “per sheet” showed “Quantity measures: sheet,” “One unit price applies to: per sheet,” and “Reference amount: 26.25 AMD.” Save without confirmation showed “Confirm the difference and enter a reason. The difference is not rounded.” After the confirmation and reason, the posted purchase showed those same texts, quantity 2.5, unit price 10.50, reference 26.25 AMD, line total 26 AMD, supplier payable 26 AMD, actual cost 26 AMD, and “Recoverable tax not confirmed.”
- Quantity `999999999999` and unit price `999999999999.999999` showed the browser reference `999,999,999,998,999,999,000,000.000001 AMD`. The posted purchase showed the same reference without grouping, `999999999998999999000000.000001 AMD`, with supplier line total, payable, and actual cost of 1 AMD.
- After the stored texts on that posted line were cleared, reopening it showed “Quantity unit not recorded” and “Price basis not recorded,” and the reference remained `999999999998999999000000.000001 AMD`.
- At an emulated 1366×768 viewport the page reported innerWidth 1366 and innerHeight 768. The purchase heading started at left 765 and the list ended at 739, so they were side by side. The document scroll width was 1366. At an emulated 1920×1080 viewport the page reported innerWidth 1920 and innerHeight 1080. The heading started at left 1070 and the list ended at 1044. The document scroll width was 1920, and the exact reference was inside the viewport.

**C7c acceptance recovery — Not production-ready.** Accepting a saved calculation still uses the existing price workflow. The form now ignores a second submit while the first request is running, and it disables the acceptance fields while that request is in progress. `IDEMPOTENCY_KEY_REUSED` does not start another approval and does not replace the key. The page looks up the existing price approval, checks that it belongs to this order, and refreshes the committed price. A failed or missing lookup stays on the original key and can be checked again. An ordinary validation error stays editable and is separate from an uncertain or already-used request. The acceptance form keeps the original key and request. While that outcome is unresolved, the order calculator refuses to open another saved calculation, so a different result cannot replace the pending request. The page explains that the price approval is still unresolved. A local order edit made while the response is pending, or while it is recovered, stays in the draft.

Whether an earlier calculation, or a calculation for a previous order type, may be accepted is unresolved. C7c temporarily rejects those requests. That rejection is not an approved business rule, and this correction does not change it.

### Checks

- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 31 files, 196 tests passed. The calculator tests cover a delayed double submit, a lost committed response, a reused key followed by the approval lookup, a failed lookup then a successful check, switching saved calculations while acceptance is pending or uncertain, and an ordinary validation error that stays editable.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-LPG06dN3.js`, 931.17 kB, gzip 270.67 kB. The existing chunk-size warning remains.
- Backend behavior did not change, so the backend suite was not run again.
- Isolated lost-response check on `lithograph_beta_test` only, through the Testing API on port 5181 and Vite on port 5174. The development API on port 5180 and Vite on port 5173 were left running. The acceptance request was allowed to commit and the browser was then shown a lost response. The page kept “Approving the price…”, kept the calculation locked, and then offered “Check whether the price was approved”. That check refreshed one price, 150,000 AMD, version 1, Includes tax, with one receivable adjustment of 150,000 AMD. The browser sent one acceptance POST. The test database was reset afterward. No screenshot loop.
- The earlier C7c backend result remains: UnitTests 269 passed, IntegrationTests 183 passed. Those tests still establish one price version and one financial effect for a calculation acceptance.

**C7c — Accept a saved calculation as the agreed price of a standalone order. Not production-ready.** The action reuses the S1 Work and Finance workflow. It does not add a second price or receivable implementation. The request names the saved result and the output field. It does not send an amount, a currency, a release flag, or an authorization. The server reads the immutable result after the existing order lock, rechecks that the caller is an active Director, and rechecks the current release rules. The selected output must be a released selling-price output in state Value, with unit AMD and a whole amount from 1 through 999,999,999,999. Any other amount is rejected and is not rounded. The first acceptance creates the existing receivable. A later amount change creates the existing delta adjustment. A tax-only change creates a price version and no monetary adjustment. Saving or evaluating a calculation still changes no agreed price and no receivable. Manual approval is unchanged.

The price version records `source_kind = calculation`, the result id, and the output field id. The foreign key to `calculation.results` is `ON DELETE RESTRICT`. A manual version keeps `source_kind = manual` and both references null. The Director chooses the tax treatment. A change to an approved price still requires the existing reason. The command type is the existing `work.agree_order_price`, so recovery uses the existing price-approval read. The calculation fingerprint includes the result and output and does not include an amount. The same key and payload returns the one stored version. A different payload with that key returns 422. An uncertain response keeps the original key. A replay or recovery rechecks that the caller is still an active Director. A replay of an already committed acceptance does not read the selling price again. A stale order version or price sequence returns 409. Approval does not increment the order version. A cancelled order is rejected. Finished work can still be priced. A project child is rejected and does not change the project total.

Whether a result that is not the highest sequence, or a result stored for a previous order type, may be accepted is unresolved. C7c temporarily rejects both, with the message “Whether an earlier calculation or a calculation for a previous order type can be accepted is not decided.” The order page does not offer acceptance for those results and does not replace the opened result with a newer one. That temporary rejection is not an approved business rule.

The action is in the saved-result area of Order details column 3. A draft evaluation and New order do not offer it. The form shows the calculation sequence, the selected output, the amount, and the currency. More than one eligible output requires an explicit choice. The eligible flag is set only for a current, same-type, released selling-price value when the caller is an active Director. The amount and unit are still checked on the server, so a fractional or non-AMD released price can be offered and then rejected. Acceptance is disabled while the order draft is dirty or its last save is unconfirmed. Saving the order does not accept a calculation. Migration `20261015061030_AddCalculationPriceSource` is applied to `lithograph_beta_dev`. It seeds nothing. The development database was not reset and was not re-counted. The last recorded development counts remain those from C7a.

### Endpoint

| Route | Authorization |
|---|---|
| `POST /api/work/orders/{orderId}/agreed-price/calculation` | Active Director membership, rechecked on the command, on replay, and on recovery. The body is the expected price sequence, expected order version, calculation result id, output field id, tax treatment, and optional reason. |

`GET /api/work/price-approvals/{key}` is unchanged and finds a committed calculation acceptance because it uses the same command type.

### Checks

- `dotnet test backend/Lithograph.slnx` — exit 0. UnitTests 269 passed. IntegrationTests 183 passed. `CalculationAcceptanceTests` covers the first approval and a later amount change, the selected output, a tax-only change, an unchanged manual approval, fractional, zero, negative, oversized, and non-AMD rejection, missing, error, and unreleased outputs, another order’s result, a project child, a restricted user and loss of Director membership, stale versions, concurrent acceptance, manual approval, and cancellation, rollback after the Work and Finance writes, same-key retry, a changed payload, and uncertain-response recovery. The stored calculation value stays unchanged.
- `dotnet build backend/Lithograph.slnx` — exit 0, 0 warnings, 0 errors, after the API process that had locked the build outputs was stopped.
- `npm run typecheck` (`tsc -b`) — exit 0.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 31 files, 186 tests passed. The calculator tests cover accepting the opened saved output after a 409 refresh, an explicit choice when several outputs are eligible, the dirty-order block, and an uncertain retry that keeps the original key and body.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-Dl60Spix.js`, 929.49 kB, gzip 270.06 kB. The existing chunk-size warning remains.
- `dotnet ef database update` applied `20261015061030_AddCalculationPriceSource` to `lithograph_beta_dev`. That database was not reset and was not re-counted.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, after the isolated browser session. One passed. `lithograph_beta_test` is setup-required with zero users.

The C6 keyboard check is still unobserved. Q-05, Q-06, and the deferred matching and conversion remainder of Q-14 stay open. Purchasing, payments, and the next module are not started. Whether an earlier or previous-type calculation may be accepted is not decided.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). The session created a director, a clerk with calculator, work, and selling-price permission, one published calculator, one order type, one company, and two standalone orders on that database only.

- The director opened the saved result for 150000 AMD and saw “Calculation 1, Selling price, 150000 AMD.” Accepting it with Includes tax stored version 1 at 150,000 AMD, labeled “Saved calculation,” and the activity “Accepted the saved calculation as the agreed price.”
- Editing the order title disabled Accept and showed “Save or discard order changes before approving a price.” Saving the order kept version 1 and enabled Accept again.
- The saved result 10.5 AMD was offered as “Calculation 1, Selling price, 10.5 AMD.” Accepting it showed “Enter a whole AMD amount from 1 to 999,999,999,999.” The page still said “No agreed price yet.”
- The draft area had Save calculation and no Accept control. The clerk saw the 10.5 AMD selling price and Save calculation, and neither Accept nor Approve price. A calculation-acceptance request from that signed-in clerk returned 403.
- At an emulated 1366×768 viewport the three columns were side by side. Column 3 had client height 621 and scroll height 830, and `scrollTop` 180, while columns 1 and 2 stayed at `scrollTop` 0. At an emulated 1920×1080 viewport the same clerk page fit: the columns were 581, 668, and 639 wide, and each scroll height equalled its client height of 933. Adding a 500px child made only column 3 scroll (`scrollTop` 260). The same child did not increase the scroll height of columns 1 and 2, so their independent overflow was not shown again at 1920. The one screenshot file is 1262×733, the IDE pane, not the emulated viewport. It was not retried and is not in the repository.

## C7b record

**C7b — Saved calculation history and the order and New order calculator. Not production-ready.** A save evaluates on the server and stores an immutable result for that order. The highest sequence is the current result. There is no mutable current flag. This record is from before C7c.

The result stores the order, the order type id and name at save, the template version, engine 3.0, the entered, default, and rate inputs with provenance, the selected rate snapshot and its authorization, both confirmations, the raw output states, and whether a matching release existed. A later read projects those states with the current caller's permissions and the stored template version. A caller who cannot view supplier prices does not receive the rate amount, supplier identity, version id, or rate field identity, including on an older result. The same caller can reuse the latest saved selection on this order and this order type by omitting selections. A version id from that caller, or a selection taken from another order, is rejected. A caller who can view supplier prices must choose a version. No template element stores a default rate, and a designer pin is not an order rate. Catalog provenance columns exist; this slice does not bind an order to a catalog item, so a save writes only the provenance the evaluator produces.

Saving uses the command runner and does not change the order, the agreed price, a receivable, finished work, or a payment. Before it evaluates, it takes the same Work advisory locks as an order edit: the project lock and then the order lock for a project child, or the order lock for a standalone order. It re-reads the order after the lock. A stale sequence, order version, or template version returns 409. The unique order-and-sequence index remains the sequence constraint. There is no separate sequence lock. The same idempotency key and payload returns the stored result. A different payload with that key returns 422. An uncertain response keeps the original key. The entity marker and a PostgreSQL trigger reject a later update or delete. A second trigger rejects a later insert into the inputs, rates, or outputs of a committed result. The initial rows are inserted in the same transaction. Migrations `20261014223550_AddCalculationResults` and `20261015052247_SealCalculationResultChildren` are applied to `lithograph_beta_dev` and to `lithograph_beta_test`. They seed nothing.

The existing three-column Order details page keeps the calculator in column 3. Draft evaluation waits 400 ms and ignores a response for older inputs, another order, type, or template, or a closed view. Decimal values stay strings. Save calculation is separate from Save on the order and stays disabled while the order draft is dirty. New order evaluates without creating an order or a history row. After Create order, a compatible draft remains and Save calculation is explicit. An order-type change keeps the earlier result marked with the previous type and does not copy incompatible inputs. When an agreed price exists, the page shows “Order type changed—review agreed price.” A project child can save an estimate and has no customer agreed price; the project total is unchanged.

### Endpoints

| Route | Permission |
|---|---|
| `POST /api/calculation/orders/{orderId}/results` | `calculation.use` and `work.view_work` |
| `GET /api/calculation/orders/{orderId}/results` | `calculation.use` and `work.view_work` |
| `GET /api/calculation/orders/{orderId}/results/{sequence}` | `calculation.use` and `work.view_work` |

The service checks those permissions again. The C7a load, evaluation, and rate-option routes are unchanged.

### Checks

- `dotnet test backend/Lithograph.slnx` — exit 0. UnitTests 268 passed. IntegrationTests 173 passed. This run includes the saved-result, history, reuse, conflict, quotation-revision, order-type, and project-child tests. The frontend rate-slot correction after this run did not change the backend.
- `npm run typecheck` (`tsc -b`) — exit 0, after the rate-slot correction.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 31 files, 182 tests passed. The calculator tests cover draft and saved results, a stale evaluation, a dropped order-type entry, and the `rate_value` selection control. The New order tests cover an unsaved evaluation and a confirmed type change.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-DHzD0A7m.js`, 924.61 kB, gzip 268.77 kB. The existing chunk-size warning remains.
- `dotnet ef database update` for `20261014223550_AddCalculationResults`, with `LITHOGRAPH_MIGRATION_TARGET=Development` — applied. `lithograph_beta_dev` was not reset and was not re-counted. The earlier C7a counts remain the last recorded development counts: 2 calculator templates, 2 drafts, 1 unit code, and 1 active `mm` unit.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0, after the isolated browser session. One passed. `lithograph_beta_test` is setup-required with zero users.

The C6 keyboard check is still unobserved. Q-05, Q-06, and the deferred matching and conversion remainder of Q-14 stay open. C7c had not started when this record was written.

### Integrity correction

Three gaps were reproduced before the fix, on `lithograph_beta_test` only:

- `Save_WaitsForTheOrderEditLock_AndKeepsTheAgreedPrice` failed with `System.TimeoutException: Timed out waiting for the order lock.` The save did not take the order lock, so an order-type change did not wait.
- `SavedPower_RoundTripsTheExactTwentyNineDigitDecimal` evaluated `POWER(2, 95)` as state `value` and text `39614081257132168796771975168`. The save response was state `error`. `RestoreState` used the 28-significant-digit input parser.
- `CommittedResult_RejectsALaterChildInsert` inserted a child input after the result had committed. The exception was null. The existing triggers covered update and delete only.

The save now takes the Work locks and re-reads the order. Stored outputs use an exact decimal parser that accepts every representable `decimal` and rejects a text that would be rounded. Caller inputs and formula literals still stop at 28 significant digits. Migration `20261015052247_SealCalculationResultChildren` adds `calculation.results.creation_xid` and `BEFORE INSERT` triggers on the three child tables. A child row is allowed only in the transaction that inserted its result.

After that change, the same three tests passed. The lock test's first draft expected one input row; the saved result has two, the entered width and the rate. The assertion is two. `dotnet test backend/Lithograph.slnx --filter "FullyQualifiedName~Calculation|FullyQualifiedName~Work|FullyQualifiedName~ReviewedWriteSourceTests|FullyQualifiedName~ProjectDependencyTests|FullyQualifiedName~LockPlanTests|FullyQualifiedName~AccessFoundation|FullyQualifiedName~RateSelection"` — exit 0. UnitTests 185 passed. IntegrationTests 84 passed. `dotnet build backend/Lithograph.slnx` — exit 0, 0 warnings, 0 errors. Frontend checks were not run. No frontend file changed.

`dotnet ef database update` applied `20261015052247_SealCalculationResultChildren` to `lithograph_beta_dev`. That database was not reset and was not re-counted. The integration fixture applied the same migration to `lithograph_beta_test`. Development business data and `D:\Lithograph ERP` were not changed. C7c had not started when this record was written.

### Isolated browser session

`http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). The session created a director, a seller with calculator, work, and selling-price permission, two published calculators, Brochure and Poster, North client, Paper mill, and one quotation on that database only.

- On Cover, the director chose Paper mill at 10.125 AMD per sheet, tax included, recorded from 2026-10-01 to 2026-10-31, confirmed the quantity unit and the calculation cost basis separately, and saw a draft selling price of 20.250 AMD beside “Not saved” and “No saved calculation yet.” Save calculation stored calculation 1. The agreed-price form still said “No agreed price yet.” There is no Accept price control.
- On Review booklet, after the saved type change, the draft asked for Copies and the saved result said “Saved calculation 1 for previous order type Brochure,” with Width 2 and 20.250 AMD. The page showed “Order type changed—review agreed price.” The agreed price remained 150,000 AMD.
- New order evaluated Width 2.5 to 25.3125 AMD while the address was still `/orders/new`, with “Create the order before saving a calculation.” Create order opened the saved order with Width 2.5, the same draft price, and “No saved calculation yet.” The following Save calculation stored the result. The order’s own Save stayed disabled.
- A second save of Cover, made through the API while the page still showed calculation 1, produced calculation 2. The page’s Save calculation then showed “This record was changed by someone else. Reload and try again.” and listed current calculation 2 at Width 4 and 40.500 AMD.
- Cover child showed “Payments are managed on the project.” and Save calculation, with no agreed price and no Approve price. The project price stayed 120,000 AMD at version 1.
- The seller saw saved calculation 2 as Width 4 and selling price 40.500 AMD, and calculation 1 as Width 2 and 20.250 AMD. The page did not show Paper mill, 10.125, or Choose supplier quotation. Entering Width 4 produced a draft selling price of 40.500 AMD.
- At a 1366×768 layout, column 3 had `overflow-y: auto`, client height 589, scroll height 1311, and `scrollTop` 722. Columns 1 and 2 stayed at `scrollTop` 0 and did not overflow. At 1920×1080, column 3 was 901 by 1430 with `scrollTop` 519, and the other columns stayed at 0. The document width matched the viewport at both sizes.

The browser tool’s own screenshots were 1262×733. A DevTools capture at 1366×768 had the correct PNG header and repeated the page across the image, so it is not usable as a viewport record. Those files were not retried and are not in the repository. The C6 keyboard check remains unobserved.

### Previous slice

**C7a — Order-calculator evaluation, permissions, and manual rate selection. Implemented. Not production-ready.** Evaluation writes nothing. `calculation.use` does not reveal estimated costs or supplier prices (A-CAL-20). A required rate with no server-resolved selection stays missing (P-34, P-42). The caller who may view supplier prices selects a version. Quotation options carry the supplier and optional item. Search, count, and paging run in PostgreSQL. A batch total is not divided into a unit rate. A published calculator sealed with an engine major other than 3 is refused. The original C7a checks left the development counts recorded above.

### Endpoints

| Route | Permission |
|---|---|
| `GET /api/calculation/orders/{orderId}/calculator` | `calculation.use` and `work.view_work` |
| `POST /api/calculation/orders/{orderId}/evaluations` | `calculation.use` and `work.view_work` |
| `GET /api/calculation/order-types/{orderTypeId}/calculator` | `calculation.use` |
| `POST /api/calculation/order-types/{orderTypeId}/evaluations` | `calculation.use` |
| `GET /api/calculation/rate-options/quotations` | `calculation.use` and `purchasing.view_supplier_prices` |
| `GET /api/calculation/rate-options/internal-rates` | `calculation.use` and `purchasing.view_supplier_prices` |

The service checks those permissions again. Design permission is not required. An unsaved order-type evaluation does not create an order. Both rate-option routes accept optional `search`, `page`, and `pageSize`.

### Rate-option correction

A quotation option now carries the same supplier and item facts as the quotation summary: supplier id, name, and active flag, and the optional item id and name. The supplier is the partner company stored on the quotation. An inactive company stays listed under its current name with `supplierActive` false, so an old version remains identifiable. The response does not include phone, email, stage, contacts, or catalog parameter values. Partner and catalog directory searches keep their own permissions.

Search is applied before the count and the page. Quotations match supplier name, item name, and price-basis text. Internal rates match rate name and price-basis text. Count and page selection run in PostgreSQL. Ordering is parent id, then sequence, then version id. `IsCurrent` is the highest sequence of that quotation or rate across its full history, including versions outside the page and outside the search. Historical versions stay available. The lists do not choose, rank, convert, or replace a rate, and supplier quotations stay separate from internal rates. No migration. Calculations, agreed prices, obligations, and engine behavior are unchanged.

### Checks

Frontend checks were not rerun. No frontend file changed.

- `dotnet test backend/Lithograph.slnx --filter "FullyQualifiedName~Calculation|FullyQualifiedName~Work|FullyQualifiedName~Purchasing|FullyQualifiedName~Access|FullyQualifiedName~Employee|FullyQualifiedName~ReviewedWriteSourceTests|FullyQualifiedName~ProjectDependencyTests|FullyQualifiedName~LockPlanTests|FullyQualifiedName~RateSelection"` — exit 0. UnitTests 229 passed. IntegrationTests 109 passed. The run includes the rate-option correction, the existing order-calculation tests, calculation, work, purchasing, authorization, architecture, and lock tests. The solution build inside that command succeeded.
- `dotnet test` filter `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — exit 0. One passed. `lithograph_beta_test` is setup-required with zero users.
- `dotnet build backend/Lithograph.slnx` — exit 0. 0 warnings, 0 errors.

Development data was not reset or migrated. This correction did not re-query `lithograph_beta_dev`. The C6 keyboard check is still unobserved: the browser tool's Tab events did not move `document.activeElement`.

### Earlier slice

**C6 — Calculator designer: implemented, corrected, then given one usability pass. Not production-ready.** The Settings → Calculator page is a three-pane designer: components, template layout, and field settings, each scrolling on its own. It reuses the C5 draft, version, unit, binding, permission, and publication mechanisms. The current engine is 3.0 (`modules/calculation.md` §4). A published or retired version keeps the engine major it was published with. Check formula and Test calculation (A-CAL-19) call the server against the identified draft token and write nothing. Sample inputs and results stay in the browser. A dirty draft must be saved or discarded before a test, before a version switch, and before release authorization. Displayed formulas use field keys. Stored formulas keep `{fieldId}`. A key edit follows that field’s identity: clearing and retyping does not rewrite another field’s references, and an empty, duplicate, or reserved key is restored. Server-assigned field ids are unchanged. Saving does not authorize a release. Authorization uses the token returned by the last successful save. A failed or conflicting save marks the draft unconfirmed. Authorize release stays disabled while that mark is set, including after the form is put back to the previously loaded values. Only a successful save or a successful reload or discard clears it. A visible input is part of the test result. An input-only draft no longer comes back with the test flag set and an empty field list. `width * 2` on a millimetre input returns 200 mm. Restricted values stay out of a response the caller cannot see. The usability pass below disables draft-changing controls during Save, Publish, Release, revision creation, and version loading; shows permitted server validation beside the related control; clears a test result when a sample input changes; keeps unit-dialog errors and entered text until the operation succeeds; and saves a new table with its new columns through a request-local parent id. Discard reloads the saved draft. The template-name floating label sits fully in the outline notch.

No new migration. Both beta databases stay at `20261012182239_AllowOrderTypeCalculatorLinks`. Backend release checks and release fingerprinting were not changed.

### Correction

The reviewed checkpoint is `1611b5c240a107edaf0eeebd39567e76b5983a9a`. Three designer defects were reproduced and fixed in the frontend only:

- Clearing the key `width` and typing `span` beside a formula `width * s` used to produce `span * span`. References now follow the renamed field. The displayed result is `span * s`, and the saved formula still cites the original field ids.
- Version buttons asked Stay / Leave before replacing a dirty draft. Stay kept the edits. Leave discarded them and loaded the chosen version. A slower response cannot replace a newer selection.
- Authorize release is disabled while the draft has unsaved changes, with the sentence “Save or discard template changes before authorizing a release.” A successful save does not authorize. The next explicit authorization uses the returned token. A rejected save keeps the edits and leaves authorization disabled. Restoring the previously loaded values does not clear that block. Discard reloads the draft and then authorization can use the loaded token.

### Passed checks after the correction

These commands ran after the unconfirmed-save lock. Backend behavior did not change, so the calculation integration suite was not re-run. An earlier frontend run of 164 tests does not verify this lock.

- `npm run typecheck` (`tsc -b`) — exit 0.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 29 files, 165 tests passed. The designer tests cover the `width` / `s` / `span` rename and reload, cancelled and duplicate keys, a dirty switch to Published, a stale version load, authorization after an explicit save with the returned token, a conflicting save that keeps the edit, and a 409 followed by restoring the original formula. Authorize release stays disabled until Discard reloads the draft, then it uses token 4.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-CkmV_o5C.js`, 902.76 kB, gzip 262.88 kB. The existing chunk-size warning remains.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed after the isolated browser session was stopped: IntegrationTests 1 passed, 0 failed. UnitTests had no matching test. Artifacts stayed under the system temporary directory (`lithograph-c6-reset`). `lithograph_beta_test` is setup-required with zero users. The development database was not reset.

### Isolated browser session

`http://localhost:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). The session created a director, a design-only user, and the template “Identity” on that database only.

- Inputs Width/`width` and Side/`s`, formula `width * s`. Clearing the width key and typing `span` one character at a time left the displayed formula `span * s`. After save, the stored product formula was `{f01a133a530d67deab97ec547ef690bb9} * {f01a133a530d87a59bbcc53a001d44f9e}`.
- Publish retired nothing earlier and opened a published version. Revise opened Draft 2. Editing the name to “Identity edited” and the label to “Breadth”, then choosing Published 1, opened Stay / Leave. Stay kept both edits. Leave loaded the published version: name “Identity”, label “Width”, key `span`. A later clean return to Draft 2 did not prompt.
- While the product formula was unsaved, Authorize release was disabled and showed “Save or discard template changes before authorizing a release.” Saving a formula that mixed AMD with a unitless value was rejected with “The formula combines incompatible units.” The formula stayed on screen and authorization stayed disabled. Clearing the rate unit let the save succeed (“Draft saved.”). That save did not authorize. A later click recorded “Director authorization recorded for this draft.”
- Test calculation with Width and Side empty showed “Product : A required input has no value.” Width `10` and Side `0` showed “Product : Division by zero.”
- The published version, reloaded after the draft had gained a rate and unsaved labels, still had only Width, Side, and Product. Its stored formula remained the multiplication of the original field ids.
- A user in a role with only “Design calculator templates” saw the rate pin as “Restricted”, with no pinned number on the page. Test calculation with Width `10` and Side `2` returned a results region whose text was “Test calculation” and did not include the pin or a derived product amount. Authorize release and Publish were absent.
- With each pane focused, PageDown scrolled only that pane. Measured `scrollTop` values were Components 481, Template layout 0, Field settings 0; then 481, 474, and 0; then 481, 474, and 306. The browser tool’s Tab events did not move `document.activeElement`, so sequential Tab through the controls was not observed.

### Screenshots from the earlier correction

That session's capture is `c:\Users\aramg\AppData\Local\Temp\cursor\screenshots\c6-designer-1366.png`. Its PNG header is 1262×733 pixels, 53,162 bytes. It was not upscaled and it is not in the repository. It does not verify the usability pass. The measured captures are in the usability pass below.

The Development API was started again on `http://localhost:5180` and Vite on `http://localhost:5173` after the test database reset. No connection-string override was set for those processes.

Changed files for the earlier designer correction: `formulaText.ts`, `formulaText.test.ts`, `CalculatorDesignerPage.tsx`, `CalculatorDesignerPage.test.tsx`, this status, and `docs/spec/04_IMPLEMENTATION_PLAN.md`.

### Input test results

Test calculation adds a visible value field only when evaluation has a state for it (A-CAL-19). The engine walked calculated fields and did not store input states. A saved draft with one number input, Width / `width` / mm / 0 decimal places, accepted Width `100` and returned `testCalculation: true` with `fields: []`. The designer then showed the results heading and no rows. The input has no sensitivity class, so the caller can see it. The sample was dropped because the engine stored no state.

The engine now records every input state after the calculated fields, including a sample that nothing else references. The test response still skips a field the caller cannot see. On `lithograph_beta_test` only, the same draft returns Width `100` mm. A second draft, `width * 2` with unit mm, returns Span `200` mm. A Director sees a pinned supplier rate on that draft. A design-only caller does not, and the response body does not contain the pin. Neither test writes a new draft token. The development template and its registered mm unit were not changed. The test database registers its own mm inside the reset fixture. No migration.

Before the engine change, `InputOnlyTest_ReturnsTheSample_AndDoubleWidthReturnsMillimetres` failed at `Assert.Single` because the field list was empty. Creating the draft first required mm on the test database’s unit list.

Checks after this fix, with `ConnectionStrings__Lithograph`, `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_URLS`, `Files__StoragePath`, `NUGET_PACKAGES`, `LITHOGRAPH_MIGRATION_TARGET`, and `LITHOGRAPH_API_PROXY` cleared:

- `dotnet test Lithograph.slnx --artifacts-path backend/.test-out-c6-input --filter "FullyQualifiedName~Lithograph.UnitTests.Calculation|FullyQualifiedName~CalculationTemplateTests"` — UnitTests 81 passed, IntegrationTests 23 passed, 0 failed. That includes the new input and `width * 2` regression and the existing restricted-result test.
- `npm run typecheck`, `npm run lint`, and `npm test` — exit 0. 29 files, 165 tests passed. The frontend was not changed, so those tests do not exercise this API fix.
- `npm run build` — exit 0. The main chunk is still `dist/assets/index-CkmV_o5C.js`, 902.76 kB, gzip 262.88 kB. The existing chunk-size warning remains.
- `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` — IntegrationTests 1 passed. UnitTests had no matching test. `lithograph_beta_test` is setup-required with zero users. The development database was not reset.

Those checks do not verify the usability pass. C7 was not started.

### Usability pass

Reviewed baseline `75febdcc632d8b6339dffb9b66285e164a2d8785`. No new migration. No new calculator business rule. Orders and Projects were not changed. Run test stays explicit (A-CAL-19). There is no live preview (A-CAL-14). Tables stay layout elements.

The current engine is 3.0, major 3 and minor 0. Recording each input's state changes the returned state set, so the existing major rule applies (`modules/calculation.md` §4). The rule was not relaxed to keep 2.0. Saving or publishing a current draft records 3.0. Revising a sealed version copies that version's stored major. A later major needs a new release authorization (A-CAL-17). Published and retired rows are not rewritten. There is no second engine host.

Checks after the last code change. The frontend suite is the one that includes the viewport-fit change. The backend suite is the one that includes engine 3.0 and the request-local parent id. Historical counts of 165 frontend tests, and 81 plus 23 calculation tests, do not verify this pass.

- `npm run typecheck` (`tsc -b`) — exit 0.
- `npm run lint` (`eslint . --max-warnings 0`) — exit 0.
- `npm test` — 29 files, 173 tests passed.
- `npm run build` (`tsc -b && vite build`) — exit 0. The main chunk is `dist/assets/index-DiLholL4.js`, 909.66 kB, gzip 264.88 kB. The existing chunk-size warning remains.
- `dotnet test Lithograph.slnx --artifacts-path .test-out-c6-pass --filter "FullyQualifiedName~Calculation|FullyQualifiedName~Catalog|FullyQualifiedName~Architecture|FullyQualifiedName~LockPlan"` — UnitTests 95 passed, IntegrationTests 34 passed, 0 failed. An earlier run of the same filter failed one integration test before the API forwarded `localId`; that run is not the result.

Isolated browser session on `http://127.0.0.1:5174` against the Testing API on `http://127.0.0.1:5181` (`lithograph_beta_test` only). A director and the draft “Notebook cover width calculation” were created on that database only.

- While Save waited, the template name, version buttons, component buttons, label, key, unit, kind, decimal places, and visibility were disabled. After the response, editing returned and Width / `width` / mm was still on screen. The page alert was “One or more fields are invalid.” The Unit control was invalid and said “Choose a unit code from the unit list.”
- Adding unit code AMD with label millimetre failed inside the Units dialog. Code and Label stayed filled. A following add of mm / millimetre cleared those fields and listed the unit. The template draft stayed open.
- Test calculation with Width 100 showed “Width : 100 mm”. Changing the sample to 250 removed that result before another run.
- One save of a new table Sizes and a new column Span, then reopening Draft 1, still showed Span's table as Sizes. Removing Sizes left Span's table empty. Save was rejected with “Choose a table for this column.” Discard restored Sizes and Span.
- Insert field replaced the selected `2` in `width * 2` with `width`.
- Discard removed an unsaved calculation and left the saved draft. Back to templates on a dirty name opened Stay / Leave. Stay kept the edit. Leave returned to the template list. The saved name was still “Notebook cover width calculation”.
- At 1366×768 the document was 1366×768, with no page overflow. Pane widths were Components 240, Template layout 682, Field settings 380. Scrolling Components to 40 left the other two panes at 0. At 1920×1080 the document was 1920×1080, with no page overflow. Widths were 240, 1236, and 380. The template name field was 720 px wide at both sizes. All three panes use overflow auto.
- Tab reached the template name input. Further Tab events did not move `document.activeElement`, so a full keyboard walk was not observed. Escape closed the open dialogs.

Screenshots, measured from the PNG header and not upscaled. They are not in the repository.

- `c:\Users\aramg\AppData\Local\Temp\cursor\screenshots\c6-designer-1366-full.png` — 1366×768, 61,064 bytes.
- `c:\Users\aramg\AppData\Local\Temp\cursor\screenshots\c6-designer-1920-full.png` — 1920×1080, 68,878 bytes.

The smaller `browser_take_screenshot` files from the same session are 238×221 and are not evidence.

After the session, `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed: IntegrationTests 1 passed, 0 failed. UnitTests had no matching test. `lithograph_beta_test` is setup-required with zero users. The development database was not reset. Its read-only fingerprint before and after the session is `FED7A795AF4E595BE5BC47E356C012AC038E63DBEA20BDB226576D5EA5A7808C` (templates 2, drafts 2, units 1, active mm 1). The Development API was started again with the `http` profile: environment Development, `http://localhost:5180`. `/health/live` returned 200 and `/health/ready` reported the database healthy. Vite is on `http://127.0.0.1:5173/` with no `LITHOGRAPH_API_PROXY`. Its `/health/live` proxy returned 200. C7 is not started.

## C5 — Calculator templates and versions

**C5 — Calculator templates and versions: complete as a backend foundation.** Templates have Draft, Published, and Retired versions. Publishing validates with the current engine major (`modules/calculation.md` §4) and retires the previous published version in the same command. This is not production-ready. C6 later added the designer. There is no order-calculation endpoint.

Recorded approvals: P-32, Q-39, Q-40, Q-41, and Q-43 (A-CAL-15…18), and Q-42(a) (A-CAL-19). Q-42(b), Q-44, Q-06, Q-12, Q-14 matching, and Q-26 stay open. C7 also waits on W4, Q-12, Q-26, Q-44, Q-14 for matching beyond manual selection, Q-42(b), and P-34. S1 is already complete.

`calculation.design_templates` and `calculation.publish_templates` are enforced. Catalog sync grants them only to the protected Director role. An administrator who holds one can grant it later. Unit administration and release authorization require active Director membership. `calculation.use` and `sales.agree_price` stay separate. `calculation.use` is not enforced on these endpoints.

Migrations, reviewed before they were applied to `lithograph_beta_dev` and `lithograph_beta_test` only:

- `20261012180905_AddCalculatorTemplates` creates the `calculation` schema: unit codes, templates, versions, elements, and release authorizations. It adds the order-type foreign key. It does not insert templates, rates, or prices. Database triggers allow a published version to become retired, and reject other changes to published or retired versions, their elements, and their releases. Unit codes cannot be deleted.
- `20261012182239_AllowOrderTypeCalculatorLinks` drops the placeholder check that kept `work.order_types.calculator_template_id` null. `Down` was not run.

Both databases are at `20261012182239_AllowOrderTypeCalculatorLinks`. After the Development API restarted and synchronized the catalog, development still has 1 user and 0 companies, catalog items, orders, projects, agreed prices, quotations, internal rates, obligations, templates, and unit codes. Permissions are 36. The Director role holds the two new permissions. No other role does. `D:\Lithograph ERP` was not changed.

Commands, from `D:\Lithograph ERP Beta\backend`, with `ConnectionStrings__Lithograph`, `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_URLS`, `Files__StoragePath`, `NUGET_PACKAGES`, and `LITHOGRAPH_MIGRATION_TARGET` cleared in the same command:

- `dotnet test Lithograph.slnx --artifacts-path .test-out-c5` — UnitTests 261 passed, IntegrationTests 157 passed, 0 failed, 0 skipped. That includes the engine regressions, the architecture tests, `CatalogParameterTests`, and `CalculationTemplateTests`.
- The Development API was stopped only for the earlier migration build, then started again with `dotnet run --project backend\src\Lithograph.Api\Lithograph.Api.csproj --launch-profile http`. `GET /health/live` returned 200. This pin check did not restart it and did not add a migration.

A catalog version referenced by a draft, published, or retired template is used (A-CAT-03, A-CAL-12). Changing its type or unit through the catalog API saves a new version and leaves the pinned row unchanged. Label, required, and sort order still change on that row. A draft that still pins the older version must be reviewed and rebound before publication. Rebinding changes the release hash, which includes the pinned catalog type and unit, so that output needs a new Director authorization (A-CAL-17). Removing a pinned field archives it. Save, publish, revise, and release take the catalog category lock, then the template lock, then the unit lock. Create takes the catalog category lock and then the unit lock.

The C5 correction, still without a migration, closes four implementation gaps and records Q-42(a) as A-CAL-19. Constant, default, and pinned numbers are returned as invariant fixed-point text, so a value such as `0.00000001` can be saved and submitted again unchanged. A supplier-quotation or internal-rate slot requires `supplier_price` even when its declared class is omitted or weaker, and that requirement follows every dependency and branch (A-CAL-09, P-32). A unit retirement and a first publication of that code take the same unit lock; if retirement commits first, publication rejects the code, and if publication commits first, the published binding stays usable after retirement (A-CAL-16). A release hash includes the engine major. The C5 correction recorded engine 2.0. The C6 usability pass later set the current engine to 3.0 under the same rule (`modules/calculation.md` §4) and did not rewrite published rows. An engine-major change requires a new Director authorization before the affected draft can be published; an already published version keeps its authorization (A-CAL-17). The designer Test calculation button was not built in this correction. C6 later added it.

Commands, from `D:\Lithograph ERP Beta\backend`, with the same environment variables cleared:

- `dotnet test Lithograph.slnx --artifacts-path .test-out-c5 --filter "FullyQualifiedName~Calculation|FullyQualifiedName~Catalog|FullyQualifiedName~Architecture|FullyQualifiedName~LockPlan"` — UnitTests 94 passed, IntegrationTests 30 passed, 0 failed, 0 skipped. That includes the new decimal, rate-source, unit-lock, and engine-major regressions, the earlier template and catalog tests, the engine tests, and the architecture tests.
- `dotnet build Lithograph.slnx --artifacts-path .test-out-c5 --no-restore` — succeeded, 0 warnings, 0 errors.

No database migration was added. Development data was not changed. The Development API was not restarted for this correction. `D:\Lithograph ERP` was not changed.

**C6 is the current slice.** Q-42(a) is recorded as A-CAL-19. Q-42(b), Q-44, the recoverable-tax remainder of Q-05, Q-06, Q-10, Q-11, Q-12, Q-14 matching, Q-26, and Q-33 stay open. W10 still waits on Q-23. W8's normal-mouse drag check is still pending.

## C4 — Formula engine

**C4 — Formula engine: complete as a pure library.** `Lithograph.Application/Modules/Calculation/Engine` compiles and evaluates calculator formulas (A-CAL-07…13, P-39…P-43). Engine version is 2.0. Q-38 is resolved. C5 later added template persistence. The engine itself has no UI.

The C4 correction changes three behaviors, so the major version moved from 1.0 to 2.0 (`modules/calculation.md` §4). Canonical text keeps nested comparisons parenthesized, and a formula whose stored form would exceed 4,000 characters is rejected. Negative-digit rounding uses the exact remainder instead of dividing by the power of ten first. An invalid input keeps that input as its error origin through later fields, and projection hides that origin when the caller cannot see it. A compiled program's evaluation order and a unit's factors are not mutable aliases.

The catalog is the 17 names in A-CAL-07. COUNT is omitted. POWER accepts whole exponents only, within ±1,000. MOD follows the divisor's sign, and `%` is not in the grammar. Calculator number inputs declare 0–8 decimal places and reject excess precision. Other modules keep A-PUR-15, A-PUR-18, and A-PRC-15. Structural limits are checked before evaluation; value-dependent limits are checked during evaluation (`docs/spec/modules/calculation.md` §8). Each calculated field is evaluated at most once per evaluation. SQRT returns `NUMERIC_CONVERGENCE` when it does not converge within 100 steps. Hidden dependencies do not appear in the pure projection: "Awaiting price selection" is used only when the caller may know about that rate input (P-42).

Changed prerelease expectations are listed in `backend\tests\Lithograph.UnitTests\Calculation\CalculationEngineTests.cs`. Template-definition tests and `OrderCalculatorEvaluation` were not ported; template behavior is covered by the C5 tests. The C4 correction run at the time was 77 calculation and architecture unit tests and a backend build. Those tests are included in the C5 suite above.

## C3a — Fractional supplier quantities

**C3a is complete.** Quoted batch quantity and quantity-range bounds follow A-PUR-18. A present quantity is a decimal from 0.000001 through 999,999,999,999 with at most six decimal places. More decimal places, zero, negatives, exponents, and thousands separators are rejected and are not rounded or truncated. The range end still cannot be below the start. Work-order quantities stay whole numbers from 1 through 1,000,000. This is not production-ready.

`20261012142241_AllowFractionalSupplierQuantities` drops and re-adds the three quantity check constraints on `purchasing.supplier_quotation_versions`. It does not change rows, and it does not edit the applied C3 migration. The range-order check is unchanged. `Down` restores the whole-quantity checks and fails if a fractional quantity is stored. It was not run. The SQL was reviewed, then applied to `lithograph_beta_dev` and `lithograph_beta_test`.

Before the migration, both databases were at `20261012123448_AddSupplierQuotations` and had no quotation versions. After it, both are at `20261012142241_AllowFractionalSupplierQuantities`. Development still has one user and no companies, catalog items, orders, projects, agreed prices, quotations, internal rates, or obligations. The test database still has none of those rows. `D:\Lithograph ERP` was not changed.

Purchasing unit tests passed 4, and the purchasing integration tests passed 3, including API rejection of excess precision and a direct SQL insert of `2.5000000` rejected by `purchasing_supplier_quotation_versions_batch_ck`. Frontend typecheck, lint, 152 tests, and the production build passed. Those checks belong to C3a. The formula engine was added later; see the current slice.

## Calculator foundation review (C4–C7) — documents only

No code, migration, database, permission, or development data changed in that review. `D:\Lithograph ERP` was read and not modified, built, or run.

Recorded approvals from the review: fractional supplier quantities (A-PUR-18) and the calculator rules A-CAL-07…14, which resolve Q-15. The C4 task later resolved Q-38 and confirmed P-39…P-43. The C5 task later confirmed P-32 and resolved Q-39, Q-40, Q-41, and Q-43. The C5 correction later resolved Q-42(a) (A-CAL-19). The beta catalog is the 17 names in A-CAL-07. The prerelease source catalog still has 18, including COUNT. C6 has no preview (A-CAL-14). Q-42(b) and Q-44 stay open.

Fractional supplier quantities were implemented afterwards as C3a. The engine was implemented afterwards as C4.

## Previous slice

**C3 — Supplier prices and internal rates: complete.** Purchasing → Supplier prices records manual supplier quotations and separate machine and labor rates (A-PUR-02, A-PUR-10…17). A quotation stores the supplier’s amount, price basis, currency, tax treatment, dates, and quantity facts. Recording it creates no actual cost and no payable. Revising a quotation adds a version and leaves the earlier version in history. Adding a quotation creates a different quotation, so overlapping quotations stay listed and are not ranked. Internal rates have a currency and a price basis and no supplier or supplier tax treatment. This is not production-ready.

C2 was already complete. The C3 portions of Q-05, Q-14, and Q-32 are recorded as A-PUR-10…17. Recoverable-tax cost treatment stays open for B1. Quantity-break matching and price-basis conversion stay open for C7. Display rounding for currencies other than AMD stays open. Customer agreed prices stay AMD-only (A-PRC-15). Q-10, Q-11, and Q-33 stay open. Q-15 was later resolved by the calculator review (A-CAL-07…14). W10 still waits on Q-23. W8's normal-mouse drag check is still pending. C3a later implemented A-PUR-18. C4 later implemented the formula engine. C5 later implemented calculator templates. The C5 correction later resolved Q-42(a) (A-CAL-19). C6 later implemented the designer and the explicit test action, then corrected identity-safe renaming, version switching, and release authorization. The usability pass later recorded measured 1366×768 and 1920×1080 screenshots. B1 still waits on the recoverable-tax remainder of Q-05.

The development director, development business data, and `D:\Lithograph ERP` were not changed. The migration inserts no quotations or rates. Browser evidence used `lithograph_beta_test` only.

### Quotations, rates, and history

The purchasing module owns schema `purchasing`. `purchasing.view_supplier_prices` reads quotations, internal rates, and history. `purchasing.manage_supplier_prices` creates and revises them. A caller with either permission can read. Writes require manage, on the endpoint and again in the service. Catalog synchronization adds the new permission only to the Director role. Existing staff roles are not changed. Anonymous calls are 401. A missing permission is 403.

A quotation needs an active supplier and either a catalog item or a specification. The supplier and item do not change on a later version. Commercial terms can. The only source C3 accepts is `quotation`. A purchase-sourced price is rejected until that link exists. Tax treatment is `included`, `excluded`, or `unknown`, required, with nothing preselected. Unknown is not zero, and C3 does not add or subtract tax. Currency is one of AMD, USD, EUR, RUB, GBP, and CNY. A foreign-currency amount stays in that currency. There is no AMD equivalent and no mixed-currency total.

Amounts are positive decimals with at most six decimal places, up to 999,999,999,999.999999. The API reads the amount as text and rejects excess precision before storage. The column is unconstrained `numeric`, with a check that the value is inside that bound and `scale(amount) <= 6`, so the database does not round a rejected value into a stored one. The same bound applies to internal rates. This is not the whole-AMD customer-total rule (A-PRC-15).

Quoted batch quantity and quantity-range ends, when present, follow A-PUR-18 as implemented in C3a: 0.000001 through 999,999,999,999, at most six decimal places, with no truncation. The work-order cap of 1,000,000 is not reused. A missing range bound means that bound was not recorded. It does not mean an unlimited range. A stored batch quantity makes the amount a batch total. An empty batch quantity makes the amount a unit rate. Nothing converts one into the other. Read-only amounts drop trailing fractional zeros and keep every other digit. The only compact unit wording is the exact basis `per sheet` on a batch quantity and the exact basis `per hour` on a unit rate. Any other basis is shown as recorded.

Valid-from and valid-to are optional inclusive dates. The end cannot precede the start. A missing date is shown as validity that was not recorded. Overlapping quotations are separate rows. The list is ordered by supplier and then quotation, not by amount. Each save inserts a new immutable version. The current version is the highest sequence. The header version is the concurrency token, and a stale save returns 409. An earlier version remains and is labeled as an earlier version.

An internal rate is machine or labor. Editing it adds a version. It has no supplier, tax treatment, source, batch, or quantity range.

A quotation response exposes only the supplier id, supplier name, and whether that supplier is active, plus the item id and item name when a catalog item is attached. It does not include phone, email, stage, contacts, or catalog field values. Supplier and item selectors are not a substitute for partner or catalog permission. Supplier options require `partners.view_partners` and return id, name, and active. Item options require `catalog.view_parameters` or `catalog.manage_parameters` and return id and name. A price filter that names an unknown supplier or item returns an empty page. It does not reveal whether that partner or item exists.

Purchasing → Supplier prices is the second tab of `/purchasing`. Add quotation and Revise quotation are different actions. Cancel discards without saving. Close is a button named Close. A dirty draft asks before another quotation, another rate, another tab, or leaving the page. The Purchases tab is still not built.

### Migration

`20261012123448_AddSupplierQuotations` creates empty `purchasing.supplier_quotations`, `purchasing.supplier_quotation_versions`, `purchasing.internal_rates`, and `purchasing.internal_rate_versions`. Amount and quantity columns are unconstrained `numeric` with the scale and bound checks above. Currency, tax, source, validity order, and range order are checked. Version rows reference their headers with restrict. A quotation references `partners.companies` and, when set, `catalog.catalog_items`, both restrict. The migration inserts no business rows. The SQL was reviewed, then applied to `lithograph_beta_test` and `lithograph_beta_dev`. The test database was already at this migration when `database update` ran. `Down` was not run.

The Development API was restarted on this build. Anonymous `GET /api/purchasing/quotations` returns 401. No development business records were created.

### C3 checks

Backend builds and tests used an artifacts directory because a Development API was running. That directory was removed afterward. The test database was `lithograph_beta_test`.

| Check | Result |
|---|---|
| Unit suite | `dotnet test` on `Lithograph.UnitTests` passed — 182, 0 failed, from an artifacts directory inside `backend` |
| Integration suite | `dotnet test` on `Lithograph.IntegrationTests` passed — 141, 0 failed. Includes fractional and excess-precision rejection, zero and negative rejection, currency rejection, unknown tax, equal and open-ended dates, two overlapping batch quotations kept as different bases, revision history with the earlier version no longer current, a stale save returning 409, an inactive supplier name kept on the existing quotation, internal rates without tax or supplier fields, search past the first page, and 401 and 403 |
| Frontend | Superseded by the C3 correction run below. The first C3 run passed 27 files and 149 tests, then built `dist/assets/index-Be93XRFa.js` at 871.93 kB, gzip 255.21 kB |
| Browser | Replaced by the C3 correction captures below. The earlier captures showed the previous filled buttons and untrimmed amounts |

### Limitations

Purchases, purchase-sourced quotations, payables, payments, warehouse movement, calculator integration, tax calculation, currency conversion, and automatic price comparison are not in this slice. Fractional supplier quantities were added in C3a (A-PUR-18). A future calculation must confirm the cost basis before use (A-PUR-11); that confirmation is not a screen in C3. Display rounding for currencies other than AMD stays open. Not production-ready.

### C3 corrections

Reading and recording are separate permissions. Quotation names are text buttons. Batch totals, unit rates, batch quantities, and applicable ranges are labeled. Trailing zeros are removed only in read-only display. The editor panel scrolls, and Save, outlined Cancel, and Close stay reachable. No quantity migration was added. The formula engine had not been started when these corrections were recorded.

| Check | Result |
|---|---|
| Unit suite | `dotnet test` on `Lithograph.UnitTests` passed — 182, 0 failed |
| Integration suite | `dotnet test` on `Lithograph.IntegrationTests` passed — 141, 0 failed. A view-only user can read quotations, versions, and internal rates, and receives 403 for every create and revise. A manage user can write and still receives 403 for the supplier and item directories without partner or catalog permission |
| Frontend | `npm run typecheck` passed. `npm run lint` passed. `npm test` passed — 27 files, 151 tests. `npm run build` succeeded, with the existing chunk-size warning. The JS chunk is 875.03 kB, gzip 256.15 kB (`dist/assets/index-OPtb5vg8.js`) |
| Browser | Isolated Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174`. The Director list shows `70,000 AMD · Batch total` with `5,000 sheets`, `12.5 AMD · Batch total` with `Batch quantity: 2,500` and `Basis: coated stock`, and `100,000 USD · Batch total` with `10,000 sheets`. Internal rates show `4.5 EUR/hour` and `1.123456 USD · Unit rate`. The stored rate field still contains `4.500000`. At 1366×768 the editor panel scrolls (1539 by 674) and at 1920×1080 it scrolls (1518 by 986). Every field, the history, and the validation message are reachable. Save, outlined Cancel, and Close stay in view. A view-only account sees the amounts and history, with no Add, no Save, and no supplier directory filter |

After those captures, the Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed and left `lithograph_beta_test` setup-required with zero users. The Development API was restarted on this build. `GET /health/live` and `GET /health/ready` returned 200, and an anonymous quotation request returned 401. Vite on port 5173 was left running. The development image directory was not used. `D:\Lithograph ERP` was not modified.

Screenshots, measured with `System.Drawing`: `quotations-1366.png` 1366×768 (68,549 bytes), `quotations-1920.png` 1920×1080 (71,915 bytes), `rates-1366.png` 1366×768 (40,854 bytes), `rates-1920.png` 1920×1080 (44,878 bytes), `quotation-editor-1366.png` 1366×768 (79,648 bytes), `quotation-editor-1920.png` 1920×1080 (94,392 bytes), and `quotations-view-only-1366.png` 1366×768 (77,780 bytes), under `frontend/evidence/c3/`.

At the time of the C3 corrections, Q-15 was open and C4 was not unblocked. The later calculator review changed that; see the top of this file.

## C2 — Materials and services items; parameter designer UI: complete

An item stores its values according to its category (A-CAT-02). Edit values changes the item. Parameter definitions stay on Settings → Parameters; Purchasing does not add a second designer. A paper category filter shows no service rows. Required fields, types, units, choices, and defaults are enforced on the server. An archived field's value stays readable and cannot be edited. A newer field version does not rewrite or reinterpret values stored on the older version (A-CAT-03). No printing catalogue is installed. This is not production-ready. C3 later added supplier prices on the same Purchasing page.

The development director, development business data, and `D:\Lithograph ERP` were not changed. The migration inserts no items. Browser evidence used `lithograph_beta_test` only.

### Items and values

The catalog module still owns schema `catalog`. Reading items uses `catalog.view_parameters` or `catalog.manage_parameters`. Creating and editing items requires `catalog.manage_parameters`, on the endpoint and again in the service. Anonymous calls are 401. A missing permission is 403.

An item is created in one category. That category does not change afterward. A request that names a different category is rejected and leaves the saved values where they are. There is no approved way to move an item's values to another category. The category's kind comes from the category, so a material category cannot list a service item.

Each saved value is stored on the field version that is current when it is saved. One item has at most one value on a version. A later type or unit version leaves the older row on the older version, with that version's unit and choices. The editor shows that older row read-only. Saving onto the older version is rejected. The new version starts without a copied number. Changing the item's current value updates only that current row. It does not rewrite older rows.

An omitted current field with no saved value uses the definition default when that default still matches the current version. An explicit empty value does not substitute the default. A required current field with no value is rejected. An archived field is not required on a later save, and a request that tries to change it is rejected. Its stored value remains.

Numbers, dimensions, text, yes/no, and choices use the same checks as field definitions. A choice must be an active choice on that version. The choice already stored may stay when that choice has been archived. A new selection of an archived choice is rejected.

Item lists and category selectors search and page on the server. The search covers the whole match set, not only the current page. Page size is 50 or 100. Kind and category filters run before the page slice.

All item writes take the same Catalog advisory lock as definition edits, then check the item version. A mismatch is 409 `CONCURRENCY_CONFLICT`. An item save does not change the category version. A definition edit does not change the item version. A category that has items is archived rather than deleted, including when it has no fields.

Purchasing → Materials & services is `/purchasing`. It has the category filter, search, pager, New item, and Edit values. Edit values has an outlined Cancel and a Close button. Cancel restores the saved values and does not save. Choosing another item, closing, or leaving while the draft is dirty asks first, using the same unsaved-changes dialog as orders. Add parameter opens Settings → Parameters. Category and field reorder controls are named buttons. Purchases was still not built in C2. There is no live-preview designer and no drag reorder.

### Migration

`20261012103348_AddCatalogItems` adds nullable `item_id` on `catalog.field_values` and creates empty `catalog.catalog_items`. The item foreign keys are restrict. A partial unique index allows one value per item per field version. Existing values with no item are unchanged. Checks cover the item name length and a version greater than zero. The migration inserts no business rows. The SQL was reviewed, then applied to `lithograph_beta_test` and `lithograph_beta_dev`. `Down` was not run.

The Development API was restarted on this build. It serves the catalog routes. Anonymous calls to the category, item, and category-option routes return 401. No development business records were created.

### C2 checks

Backend builds and tests used an artifacts directory because a Development API was running. That directory was removed afterward. The test database was `lithograph_beta_test`.

| Check | Result |
|---|---|
| Integration suite | `dotnet test` on `Lithograph.IntegrationTests` passed — 139, 0 failed. Includes category filtering that hides a service item, required-field rejection, a default applied when the field is omitted, a partial dimension rejected, an unknown choice rejected, an older version left unchanged when a new unit version is saved, rejection of a save onto that older version, an archived value remaining readable, a category change rejected with the values left in place, a stale item save returning 409, search finding an item that was past the first page, category-option search past the first page, 401, and 403 |
| Unit suite | `dotnet test` on `Lithograph.UnitTests` passed — 179, 0 failed, from an artifacts directory inside `backend` |
| Frontend | `npm run typecheck` passed. `npm run lint` (`eslint . --max-warnings 0`) passed. `npm test` at the default timeout failed 2 existing order-details tests: one reached the 5 second limit, and the next test in that file then saw overlapping typing. That file passed alone (12 tests). `npx vitest run --testTimeout=20000` then passed 26 files, 141 tests. `npm run build` succeeded. The production build reports the existing chunk-size warning. The JS chunk is 844.17 kB, gzip 249.23 kB (`dist/assets/index-D4UAqpZZ.js`) |
| Browser | Isolated Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174`. The Director opened Purchasing → Materials & services, filtered to Paper, and opened Edit values for Offset paper. The list showed Offset paper and Coated paper, both Material / Paper. Wire binding was not in that list. The editor showed Length (archived) as 12 mm · version 1, Weight 80 gsm, Sheet size 640 × 900 mm, Finish Uncoated, and Recycled No, with Save values |

After those captures, the Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed and left `lithograph_beta_test` setup-required with zero users. `GET /health/live` and `GET /health/ready` on the Development API returned 200. Ports 5180 and 5173 were left running. The development image directory was not used.

The order-details suite failure above was a leaked keystroke timer, not an order bug. `userEvent.setup({ delay: null })` in that file removes the per-character timer. A later `npm test` with the default timeout passed 26 files and 142 tests. The same isolated browser pass then confirmed Cancel, Close, and the unsaved-changes dialog, and replaced the two purchasing screenshots. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed again afterward.

Screenshots, measured with `System.Drawing` after Cancel and Close were added: `items-1920.png` 1920×1080 (45,676 bytes) and `items-1366.png` 1366×768 (40,999 bytes), under `frontend/evidence/c2/`. Headless Chrome captured them at those viewport sizes with device scale 1. The workspace ran from 279.5 px to 729 px at both sizes. Save values and Cancel ended at 720 px, and Close stayed inside the top of the editor. At 1366×768 that is inside the viewport. Both show the populated list and the open editor.

### Limitations

Supplier prices, purchases, warehouse movements, calculator formulas, financial changes, and automatic order pricing are not in this slice. An item cannot be moved to another category. Old numeric values are not converted when a new field version uses another unit. Formula and report use is not detected until C5. Item names are not required to be unique. Items are not archived or deleted in this slice. Not production-ready. Stopped after C2.

## C1 — Parameter categories and field definitions: complete

Materials and services use configurable categories and field definitions (A-CAT-01, A-CAT-03). A field keeps its id when its label or order changes. Removing a used field archives the definition and leaves stored values readable. Changing the type or unit of a field version that already has values is rejected unless a new version is saved. Reordering does not change stored values. No printing catalogue is installed. This is not production-ready. C2 later attached these definitions to items.

F4 was already complete. No open §C question blocks C1. At the time of C1, Q-15 still blocked C4. Q-15 and Q-38 were later resolved; see the top of this file. Formula and report dependency checks stay in C5. Item values and the Materials & services tab stay in C2. Q-10, Q-11, Q-33, the supplier part of Q-05, and currencies other than AMD stay open. W10 still waits on Q-23. W8's normal-mouse drag check is still pending. The next slice after C1 was C2.

The development director, development business data, and `D:\Lithograph ERP` were not changed. The migration inserts no categories or fields. Browser evidence used `lithograph_beta_test` only.

### Categories, fields, and stored values

The catalog module owns schema `catalog`. `catalog.view_parameters` reads categories, definitions, and stored values. `catalog.manage_parameters` creates, renames, reorders, and retires them. Both are enforced. A caller with either permission can read. Writes require manage, on the endpoint and again in the service. Anonymous calls are 401. A missing permission is 403.

A category is material or service. That kind does not change after creation. Names are unique per kind among categories that are not archived. A category with no fields can be deleted. A category that has fields is archived instead, and its fields stay readable. Archived categories accept no new fields.

A field id stays stable. Label, required, default, and display order live on the field. Type and unit live on a version. The current version is the one marked current. An in-place type or unit change is allowed only when that current version has no stored values. If it has values, the save is rejected unless it asks for a new version. The new version becomes current, and the old version keeps its type, unit, choices, and values. Changing required, the label, or the order does not create a version and does not rewrite values. There is no automatic conversion of old numbers.

Choices have their own ids. Renaming a choice keeps the id stored on existing values. Removing a choice that a value uses archives the choice. Removing an unused choice deletes it. A choice field needs at least one active choice.

Numbers and dimensions require a unit. Text, choice, and yes/no reject a unit. Dimensions are a width and a height, both greater than 0, in that one unit.

All catalog edits take one Catalog advisory lock, then check the category version. A mismatch is 409 `CONCURRENCY_CONFLICT`. Recording a value takes the same lock and does not change the category version. Values are stored against the field version that was current. The value route is for keeping those rows readable under A-CAT-03. It is not an item editor, and it does not create catalog items.

Settings → Parameters is `/settings/parameters`, in the same light settings frame as the other tabs. Field type starts on “Choose field type”. There is no live-preview designer and no drag reorder. When a used field’s type or unit cannot be saved in place, the page offers “Save as a new version”. Archived fields stay on the page with their stored values.

### Migration

`20261012091834_AddParameterCategories` creates schema `catalog` and the empty tables `parameter_categories`, `field_definitions`, `field_definition_versions`, `field_choices`, and `field_values`. Checks cover kind, field type, unit, name length, numeric range, dimension shape, and exactly one stored value shape. Partial unique indexes keep one current version per field and one active category name per kind. Foreign keys are restrict. The migration inserts no business rows. The SQL was reviewed, then applied to `lithograph_beta_test` and `lithograph_beta_dev`. `Down` was not run.

The running Development API was not restarted. It will grant the two catalog permissions to the Director role the next time it starts and synchronizes the permission catalog. The new tables are empty in the development database.

### C1 checks

Backend builds and tests used an artifacts directory because the running Development API holds the default API output. That directory was removed afterward. The test database was `lithograph_beta_test`.

| Check | Result |
|---|---|
| Integration suite | `dotnet test` on `Lithograph.IntegrationTests` passed — 136, 0 failed. Includes both kinds, all five field types, archive of a used field with the value still readable, rejection of a used unit or type change unless a new version is saved, an unused unit change on the same version, a required change that does not add a version, reorder without changing stored value rows, choice rename keeping the choice id, archive of a used choice, duplicate category name, missing unit, missing choices, 401, 403, and 409 |
| Unit suite | `dotnet test` on `Lithograph.UnitTests` passed — 179, 0 failed, from an artifacts directory inside `backend` |
| Frontend | `npm run typecheck` passed. `npm run lint` (`eslint . --max-warnings 0`) passed. `npm test` passed 25 files, 139 tests. An earlier full run timed out one existing order-details test at 5 seconds; that file passed alone, and the full suite then passed. `npm run build` succeeded. The production build reports the existing chunk-size warning. The JS chunk is 831.11 kB, gzip 246.51 kB (`dist/assets/index-DsQYCDVa.js`) |
| Browser | Isolated Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174`. The Director opened Settings → Parameters. Material showed Length group, the archived number field Length, and the stored value 12 mm on version 1. Field type was on Choose field type. Service had no categories until Labor group was created from the page. Material still showed only Length group |

After those captures, the Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed and left `lithograph_beta_test` setup-required with zero users. `GET /health/live` and `GET /health/ready` on the Development API returned 200. Ports 5180 and 5173 were left running. The development image directory was not used.

Screenshots, measured with `System.Drawing`: `parameters-1920.png` 1920×1080 (42,636 bytes) and `parameters-1366.png` 1366×768 (38,276 bytes), under `frontend/evidence/c1/`. Headless Chrome captured them at those viewport sizes with device scale 1. At both sizes the category card ran from 347.5 px to 671 px, inside the viewport.

### Limitations

Items, supplier prices, purchases, warehouse movements, calculator formulas, and financial changes are not in this slice. A stored value is not yet attached to a catalog item. Formula and report use is not detected until C5. Old numeric values are not converted when a new version uses another unit. The Development API process that was already running does not serve the new routes until it is started again. Not production-ready. Stopped after C1.

## S2 — Project agreed pricing: complete

**S2 — Project agreed pricing: complete.** A Director approves one project total separately from its child orders. Each approval is an immutable version with an explicit tax treatment and no tax calculation. The first approval creates the one customer receivable for that project. A later amount change adds the delta. A tax-only change adds a version and no monetary adjustment. Adding, editing, finishing, or cancelling a child does not change the agreed total or the receivable. Cancelling a priced project keeps the receivable and marks cancellation treatment pending. Settlement stays Payment tracking unavailable. No Paid or Completed state was added. This is not production-ready.

Q-07 is resolved as option B (A-PRC-19) in decision-register revision 2.8. P-38 is the confirmed engineering rule for the shared project lock and the two reviewed versions. Amounts, tax treatment, Director-only approval, separate selling-price and customer-money visibility, and permanent financial idempotency stay on A-PRC-10 and A-PRC-15…18. Q-10, Q-11, Q-33, the supplier part of Q-05, and currencies other than AMD stay open. W10 still waits on Q-23. W8's normal-mouse drag check is still pending. At the end of S2, the next unblocked slice was C1.

The development director, development business data, and `D:\Lithograph ERP` were not changed. The migration inserts no business rows. Browser evidence used `lithograph_beta_test` only.

### Project price and the one receivable

`POST /api/work/projects/{id}/agreed-price` runs `work.agree_project_price`. An active Director is required. `sales.agree_price` on another role does not approve a project price. The request carries the price sequence and the project version the Director reviewed. Both are checked after the Work project advisory lock and before the Finance receivable lock. A mismatch is 409 `CONCURRENCY_CONFLICT`. Approval does not increment the project version. Project save, finish, reopen, child creation, and cancel take that same project lock. Save, finish, and reopen still increment the project version. Cancel does too. Child creation increments it only in the existing case that reopens a finished project.

The amount is a whole AMD value from 1 through 999,999,999,999, stored as `numeric(18,2)`. Tax treatment is required and is not preselected. The first version may omit a reason. A later version requires one. The same amount and the same tax treatment are rejected. The first sequence creates the obligation and one opening adjustment. A later amount change adds one adjustment for the delta. A tax-only change writes a version and no adjustment. There is one customer receivable per priced project. A project order has no receivable and no successful agreed-price route.

Approval is disabled while the project draft is dirty, including after a failed or conflicting save. The price fields stay on the card through a successful project save. That save does not approve the price. The next approval sends the project version returned by the save. A failed or conflicting save does not enable approval against the copy still on screen.

A cancelled project cannot be priced. A finished project can. Cancelling an unpriced project writes nothing in Finance. Cancelling a priced project keeps the amount and sets cancellation treatment pending. Child cancellation and the project-finish eligibility checks are unchanged. Q-10 stays open.

`selling_price` is required to see the project agreed price, the dashboard agreed total, and the partner-history agreed total. `customer_money` is required to see the receivable amount. One is not derived from the other. Child rows omit both. Sorting or filtering by price is rejected. The settlement reader is unchanged.

The project pricing card is the first block in the existing right column when a price exists or the caller can approve. It shows the amount, tax treatment, version history, the pending sentence when cancellation treatment is pending, and the approval form only when the server says the caller can approve. The payment and cost placeholders stay.

### Migration

`20261012082611_AddProjectAgreedPrices` makes `work.agreed_price_versions.order_id` nullable, adds nullable `project_id`, replaces the order-and-sequence unique index with a partial index where `order_id` is not null, adds a partial unique index on `project_id` and sequence, adds check `work_agreed_price_versions_owner_ck` so exactly one owner is set, and adds restrict foreign key `work_agreed_price_versions_project_id_fkey` to `work.projects`. It inserts no business rows and does not change existing price rows except to allow a null order owner. The SQL was reviewed, then applied to `lithograph_beta_test` and `lithograph_beta_dev`. `Down` was not run.

### S2 checks

Backend builds used an artifacts directory because the running Development API holds the default API output. The test database was `lithograph_beta_test`.

| Check | Result |
|---|---|
| Integration suite | `dotnet test` on `Lithograph.IntegrationTests` passed — 131, 0 failed. Includes the four project-price checks and the existing standalone agreed-price checks: first approval, positive and negative deltas, tax-only with no extra adjustment, child create/edit/cancel leaving the project price and receivable unchanged, no successful child agreed-price route, rollback, financial replay, concurrent approvals, edits, and cancellation, Director membership, and field omission |
| Unit suite | `dotnet test` on `Lithograph.UnitTests` passed — 179, 0 failed. A first run from an artifacts directory outside the repository failed 8 architecture tests because they walk upward from the output folder to `Lithograph.slnx`. The rerun used an artifacts directory inside `backend` and then removed that directory |
| Frontend | `npm run typecheck` passed. `npm run lint` (`eslint . --max-warnings 0`) passed. `npm test` passed 24 files, 136 tests. `npm run build` succeeded. The production build reports the existing chunk-size warning. The JS chunk is 816.53 kB, gzip 243.08 kB (`dist/assets/index-Bq8ZtJCG.js`) |
| Browser | Isolated Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174`, with file storage under the system temporary directory. The Director's project showed 180,000 AMD, Includes tax, version 1 at 100,000 AMD, version 2 at 180,000 AMD with the reason "Added the install", an enabled Approve price control, and Payment tracking unavailable. The child order Cover had no agreed price. The reserved "Project pricing not available yet" state was absent |

After those captures, the Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed and left `lithograph_beta_test` setup-required with zero users. `GET /health/live` and `GET /health/ready` on the Development API returned 200. Ports 5180 and 5173 were left running. The development image directory was not used.

Screenshots, measured with `System.Drawing`: `project-pricing-1920.png` 1920×1080 (83,730 bytes) and `project-pricing-1366.png` 1366×768 (72,386 bytes), under `frontend/evidence/s2/`. Headless Chrome captured them at those viewport sizes with device scale 1. At both sizes the agreed-price card started at 214 px and ended at 682 px, inside the viewport.

### Limitations

Payments, calculator integration, refunds, write-downs, and child revenue allocations are not implemented. Customer-money visibility still has no separate screen; the receivable is omitted from the project response when that permission is absent. Cancellation treatment stays pending until Q-10 is decided. The browser capture showed the priced project card. The unsaved-draft gate was checked by the project-details tests, not by a second browser pass. Not production-ready. Stopped after S2.

## S1 — Manual agreed order price and receivable foundation: complete

**S1 — Manual agreed order price and receivable foundation: complete.** A Director can approve a whole AMD agreed price on a standalone order. The price is an immutable version with an explicit tax treatment and no tax calculation. The first approval creates one customer receivable for that amount. A later amount change adds one delta. A tax-only change adds a version and no adjustment. Cancelling a priced standalone order keeps the receivable and marks cancellation treatment pending. Project children cannot be priced and do not get a receivable. Settlement stays unavailable. This is not production-ready.

Aram approved the AMD amount rule, the three tax treatments, Director-only approval, the rejection of `sales.agree_price` on other roles, separate selling-price and customer-money visibility, and tax-only corrections. Those are A-PRC-15…18, with P-35 and P-36 confirmed, in decision-register revision 2.7. P-37 is the engineering rule for the shared order lock, the two reviewed versions, and namespaced lock keys. A-PRC-07…14 from the finance review are unchanged. At the end of S1, Q-07, Q-10, Q-11, Q-33, the supplier part of Q-05, and currencies other than AMD were still open, and S2 had not started. W10 still waits on Q-23. W8's normal-mouse drag check is still pending.

The development director, development business data, and `D:\Lithograph ERP` were not changed. No sample price was written to the development database, and no employee permission was granted. Browser evidence used `lithograph_beta_test` only.

### Price, receivable, and approval

`POST /api/work/orders/{id}/agreed-price` requires an active Director. `sales.agree_price` on another role does not approve a price, and role administration rejects adding that permission to a non-system role. The request carries the price sequence and the order version the Director reviewed. Both are checked after the shared Work order advisory lock. A mismatch is 409 `CONCURRENCY_CONFLICT`. Approval does not increment the order version. The approval action is disabled while the order draft has unsaved changes. A failed or conflicting save keeps it disabled until a successful save or a fresh load returns the order version. Saving the order does not approve the price. The next approval sends the version returned by that save. Save, finish, reopen, move, and cancel take that same order lock before they increment the version. A project order locks the project before the order. A standalone price or cancellation then locks the finance receivable. Lock keys are namespaced by entity type and derived from the full identifier.

The amount is `numeric(18,2)`, currency `AMD`, and a whole number from 1 through 999,999,999,999. Fractions, zero, negatives, and other currencies are rejected and are not rounded. Tax treatment is required and is not preselected: Includes tax, No tax charged, or Tax status not recorded. The agreed amount is the customer-payable total. The first version may omit a reason. A later version requires one. The same amount and the same tax treatment are rejected. A different tax treatment at the same amount creates a version and leaves the receivable unchanged.

Work owns the price versions. Finance owns the receivable and its adjustments. The command runner is the only transaction. A failure after either write rolls both back, including the financial idempotency row. A successful approval is stored with command class `financial` and no expiry. The same key and payload replay the same version after the ordinary seven-day window. A different payload is 422. `GET /api/work/price-approvals/{key}` returns the approving Director's version id, order id, and sequence, and not the amount. Another Director's key is 404. A caller who is no longer a Director gets 403 on replay and lookup.

Cancellation of an unpriced standalone order writes nothing in Finance. Cancellation of a priced standalone order keeps the amount and sets cancellation treatment pending. A project-child cancellation does not call Finance. The order can still be approved while unfinished or finished, and not after cancellation.

### Visibility

`selling_price` is required to see the agreed price, the dashboard agreed total, and the partner-history agreed total. `customer_money` is required to see the receivable amount. One is not derived from the other, and no unit price is inferred. The pending-cancellation flag is a boolean with no amount. At the end of S1, the dashboard and history showed the total only for standalone orders that had one. Projects and children had no price. Sorting or filtering by price is rejected. The settlement reader is unchanged: Payment tracking unavailable. A finished unpaid standalone order stays Awaiting payment.

Order details shows AgreedPriceCard first in column 3 for a standalone order when a price exists or the caller can approve. The card shows the amount, tax treatment, version history, and the pending sentence. The approval form is shown only when the server says the caller can approve. The calculator and payment placeholders remain.

### Migration

`20261011213151_AddAgreedOrderPrices` adds `work.agreed_price_versions`, `finance.obligations`, and `finance.obligation_adjustments`, and allows `price_approved` in the work activity check. Versions and adjustments are immutable. Amounts are `numeric(18,2)` with the AMD whole-number check. Currency is exactly `AMD`. Unique indexes cover order plus sequence, actor plus idempotency key, obligation kind plus owner, and a non-null price version on an adjustment. Cross-schema foreign keys are restrict. The migration seeds nothing and does not change existing business rows. The SQL was reviewed, then applied to `lithograph_beta_test` and `lithograph_beta_dev`. `Down` was not run.

### S1 checks

Backend builds used an artifacts directory because the running Development API holds the default API output. The test database was `lithograph_beta_test`.

| Check | Result |
|---|---|
| Integration suite | `dotnet test` on `Lithograph.IntegrationTests` passed — 127, 0 failed. Includes the agreed-price acceptance checks: one receivable and later deltas, tax-only preservation, invalid amounts, project children, rollback, financial replay after eight days, lookup limited to the approving Director, sequence conflicts, approval racing an edit, an unchanged edit draft, cancellation races, Director membership rather than a reusable role, and separate price and receivable projection |
| Unit suite | `dotnet test` on `Lithograph.UnitTests` passed — 179, 0 failed |
| Frontend | `npm run typecheck` passed. `npm run lint` (`eslint . --max-warnings 0`) passed. `npm test` passed 24 files, 132 tests. `npm run build` succeeded. The production build reports the existing chunk-size warning. The JS chunk is 814.91 kB, gzip 242.55 kB (`dist/assets/index-DAO2LZVR.js`) |
| Browser | Isolated Testing API on `http://127.0.0.1:5181` and Vite on `http://localhost:5174`. In the interactive session the Director approved 150,000 AMD, Includes tax, and the unsaved title edit stayed on the page. The saved title was still Reception cover. A selling-price user saw the amount and history and no approval form. A user without that permission saw no agreed price. After cancellation the amount remained and the page said cancellation treatment is pending. The dashboard card showed 150,000 AMD under Payment tracking unavailable. Company history showed Agreed price 150,000 AMD. The hidden history did not |

After those captures, the Testing API and Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed and left `lithograph_beta_test` setup-required with zero users. `GET /health/live` and `GET /health/ready` on the Development API returned 200. The development image directory was not used.

Screenshots, measured with `System.Drawing`: `director-1920.png` 1920×1080 (71,858 bytes), `director-1366.png` 1366×768 (60,920 bytes), `seller-1920.png` 1920×1080 (54,779 bytes), `seller-1366.png` 1366×768 (47,957 bytes), `hidden-1920.png` 1920×1080 (49,662 bytes), `hidden-1366.png` 1366×768 (45,919 bytes), `cancelled-1920.png` 1920×1080 (59,678 bytes), `cancelled-1366.png` 1366×768 (52,335 bytes), `dashboard-1920.png` 1920×1080 (42,481 bytes), `dashboard-1366.png` 1366×768 (38,751 bytes), `history-1920.png` 1920×1080 (31,019 bytes), `history-1366.png` 1366×768 (27,431 bytes). All are under `frontend/evidence/s1/`. Headless Chrome captured them at those viewport sizes with device scale 1. The two director files were captured again after the tax-selector correction. The other S1 screenshots were not replaced.

### Follow-up — tax selector, cancellation notice, and unsaved order changes

The empty tax selector keeps the label Tax treatment in the outline notch and the placeholder `Choose tax treatment`, with nothing preselected. The validation sentence stays `Choose a tax treatment.` `Cancellation treatment is pending.` is the same sentence, shown only with a visible agreed price, and drawn as a compact notice in the existing conflict-indicator colors.

Approve price is disabled while the order draft is unsaved. The sentence beside it is `Save or discard order changes before approving a price.` The amount, tax treatment, and reason stay in the form while the order is saved. Saving does not call price approval. After a successful save, the next approval sends the order version returned by that save. A failed save, including a conflicting save, leaves approval disabled even if the draft is changed back to the copy on screen. Discard then reloads the order, and a later approval uses that loaded version. Server authorization, the order-version check, the price-sequence check, and idempotency are unchanged. This follow-up did not start S2. Q-07 was still open.

`npm run typecheck` and `npm run lint` passed. `npx vitest run src/app/work/OrderDetailsPage.test.tsx` passed 12 tests. `npm run build` succeeded. The production build reports the existing chunk-size warning. The JS chunk is 815.59 kB, gzip 242.73 kB (`dist/assets/index-IH05p2YJ.js`). The full frontend suite was not rerun.

Headless Chrome on `lithograph_beta_test` only, with a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174`, captured the director order at both viewports. At 1366×768 and 1920×1080 the label was shrunk, the closed field read `Choose tax treatment`, and the label box ended 12px above that text with no overlap. Approve price was enabled on that clean order. After an unsaved quantity change, Save sent the order update and did not send a price approval. The entered amount, tax treatment, and reason were still in the form, the unsaved-changes sentence was gone, and Approve price was enabled. Those processes were then stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed and left `lithograph_beta_test` setup-required with zero users. The development database was not used.

### Limitations

Payments, refunds, write-downs, free orders, calculator-sourced approvals, tax calculation, unit prices, and currencies other than AMD are not implemented. Customer-money visibility has no screen yet. Cancellation treatment stays pending until Q-10 is decided. Project pricing was added later in S2. Not production-ready.

## P3 — Partner details and history: complete

S1, recorded above, later added standalone agreed prices. At the end of P3, pricing and receivables were not implemented.

**P3 — Partner details and history: complete.** Company and contact names on Business partners open a history page. Company details list that company's projects and standalone orders. Contact details keep three separate views: company history for the contact's current company, work that still stores this contact as the representative, and personal work whose customer is this contact. Company work is never listed as that contact's personal work. A representative link stays on the handled view after the contact changes company or becomes inactive. No financial table, price inference, repeat-order action, or new permission was added in P3. No development partners or work were seeded. This is not production-ready.

**Financial foundation review (12 October 2026, documents only).** The user resolved Q-04, the customer part of Q-05, and Q-34, and confirmed P-28, P-29, and the financial part of P-27. They are recorded as A-PRC-07…14 in decision-register revision 2.6. Architecture revision 2.2 adds the S1 design (`02` §8.8), and plan revision 2.2 rewrites S1. Q-07, Q-10, Q-11, Q-33, and the supplier part of Q-05 stay open.

The development director was kept. The P3 browser session used `lithograph_beta_test` only. After that session, `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed and left the test database setup-required with zero users. `GET /health/live` and `GET /health/ready` on the Development API returned 200. `D:\LithographBetaFiles\dev` has 0 files. Ports 5180 and 5173 stayed up. The latest development migration at the end of P3 was `20261011172655_AddProjectFolderLinks`. S1 later applied `20261011213151_AddAgreedOrderPrices`.

### History

`GET /api/work/partner-history` and `GET /api/work/partner-history/projects/{id}/orders` require both `partners.view_partners` and `work.view_work`. A caller with only one of those permissions receives 403, and the error does not include work titles. Partner access alone does not reveal unauthorized work. Search, counts, paging, and expanded children use the same check. Page size is 1–50; the screen asks for 20. Sort is newest first.

Company history is the projects and standalone orders for that company. On a contact, the company view follows the contact's current company and says which company that is. An inactive company is named in that sentence. A contact with no company has the company view disabled, with `This contact is not linked to a company, so there is no company history.` Handled-by uses the stored representative, not the contact's current company. Personal work requires the contact as the customer and no company customer. A project child is not also a top-level row when its project is already in the view. A child whose project is outside the view appears once, labeled as a project order.

The row leads with the name, quantity when the work has one, the stored description as specifications, the order type, the status, and the recorded date. The deadline is shown when one is stored. The reference stays secondary. Projects have no quantity. Nothing is invented for a missing description: the row says `No specifications recorded`. Finished and cancelled work stay in the list with those labels. A finished project child is Finished. A finished standalone order or project can show Awaiting payment because settlement is still unavailable. The history does not show Paid, a zero amount, or a balance.

Search matches the title, reference, description, order type, and a quantity equal to the search text, across the authorized result, including a project whose child matches. Expanding a project pages that project's children on the server. If the project itself did not match and a child did, the expansion shows the matching children. Opening a row uses the existing Order details or Project details workspace. `historyReturn` restores the history view, search, page, and expansion. An order opened from a project still prefers `projectReturn`. The return path is accepted only when it points at a company or contact history address.

Callers who already have `sales.view_selling_price` see `Pricing not available yet`. Callers without it do not receive `pricingNote`, and the screen does not show a price explanation. The permission stays unused by catalog enforcement, so this slice does not rewrite the development permission row or answer Q-34. There is no repeat-order action.

### P3 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174`, with file storage under the system temporary directory. Those processes were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed before the session and again after it (1 test). The session's director, North Press, Nareh Desk, Garen Sargsyan, Brochure, projects, and orders existed only on `lithograph_beta_test`.

| Check | Result |
|---|---|
| Migration | None. The latest development migration remains `20261011172655_AddProjectFolderLinks` |
| `dotnet test --filter FullyQualifiedName~PartnerHistory` | Passed — 2, 0 failed. Covers company versus personal separation, a personal project, representative history after the contact moves company, an inactive contact, search past the first page, project-child expansion, a child that is not listed twice, a project outside the view, partners-only and work-only 403, omission of `pricingNote` without `sales.view_selling_price`, the unavailable-pricing sentence for the director, and page size 51 |
| Frontend | `npm run typecheck` passed. `npm run lint` (`eslint . --max-warnings 0`) passed. `npm test` passed 24 files, 130 tests. `npm run build` (`tsc -b` then Vite) succeeded. The production build reports the existing chunk-size warning. The JS chunk is 810.91 kB, gzip 241.41 kB (`dist/assets/index-DhCZ_unE.js`) |
| Company history | North Press opened from Business partners. The page named that company, showed `Pricing not available yet`, and listed Window graphic, Side signs, and Lobby refresh. Lobby's children included the finished insert and the cancelled directory. Handled piece was not a second top-level row. Garen card was absent. The page text had no Paid, 0.00, or balance |
| Contact views | Nareh Desk opened from the Contacts tab. Company history said the work is for North Press. Handled by this contact showed Lobby refresh, Window graphic, and Handled piece as part of Side signs, and did not show Cover or Garen card. Personal orders said there is no work in that view |
| Search and return | Searching `Insert` left Lobby refresh and hid Window graphic. Expanding it showed Insert and not Cover. Cover's History link returned to the company history with the project still expanded |
| Layout | `scrollWidth` matched `clientWidth` at both sizes. The taller company list used a vertical scrollbar |
| Development data | Development health checks returned 200. `D:\LithographBetaFiles\dev` has 0 files. The test database was returned to setup required |

Screenshots: `frontend/evidence/p3/company-1920.png`, `frontend/evidence/p3/company-1366.png`, `frontend/evidence/p3/contact-1920.png`, and `frontend/evidence/p3/contact-1366.png`. `System.Drawing` and the PNG header both read `company-1920.png` as 1920×1080 (60,172 bytes), `company-1366.png` as 1366×768 (42,398 bytes), `contact-1920.png` as 1920×1080 (52,935 bytes), and `contact-1366.png` as 1366×768 (43,526 bytes). Headless Chrome captured them at those window sizes with device scale 1, against the isolated test database.

### Limitations

P3 did not add agreed prices, receivables, or payments. S1 later added standalone AMD agreed prices and receivables; payments are still unavailable. The history does not calculate a price from quantity. A finished standalone order can still be labeled Awaiting payment because settlement remains unavailable. Specifications are the stored description only. There is no repeat-order action. Q-07, Q-10, Q-11, and Q-33 stay open. Not production-ready. W8's normal-mouse drag check remains pending.

## W9 — Projects workspace: complete

**W9 — Projects workspace: complete.** The Projects placeholder is a searchable, server-paged list. Authorized users can create a project in the full three-column workspace and open that workspace again for an existing project. Q-03 is resolved by A-PRJ-05 and A-PRJ-06 in decision-register revision 2.5. The simplified project layout stays rejected. Pricing, payments, calculators, reports, and Explorer integration were not added in that slice. No development projects were seeded. This is not production-ready.

Q-10 and Q-11 stay open. A cancelled child still blocks project finish, and the screen explains that block. Child orders are not reassigned between projects. P-27 stays a proposal. W10 still waits on Q-23. P3, recorded above, later added partner history.

The development director was kept. A recount through the existing development context, while the Development API was already serving `lithograph_beta_dev`, read 1 user (`director`, active, normalized `DIRECTOR`), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 checklist items, 0 checklist assignments, 0 reference counters, 31 permissions, 31 Director role assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. At the end of W9 that database had 12 applied migrations. The latest then was `20261011172655_AddProjectFolderLinks`. S1 later applied `20261011213151_AddAgreedOrderPrices`. `D:\LithographBetaFiles\dev` has 0 files. `GET /health/live` returned 200 `{"status":"Healthy","checks":[]}`. `GET /health/ready` returned 200 with the database check Healthy. The Development API is `http://localhost:5180`. The user's Vite server on `http://localhost:5173` was left running.

### List and creation

`GET /api/work/projects` requires `work.view_work`. Search matches the title, reference, and client name. Page size is 1–50; the screen asks for 20. Sort is newest first. Each row shows the title, client, the three child counts from A-PRJ-06, the deadline and urgency, and the assignee, including an inactive historical assignee. The reference stays secondary. Settlement stays `Payment tracking unavailable`. A missing view is 403. New project is shown only with `work.create_work`. Titles open `/projects/{id}`. Dashboard project cards in Awaiting payment open the same details route and stay non-draggable.

`POST /api/work/projects` goes through `CreateProjectWorkflow`. The project, active team, folder references, and image attachments commit together. The same idempotency key and payload replays one project. A different payload is `422 IDEMPOTENCY_KEY_REUSED` and does not reveal the reference. `GET /api/work/project-creations/{key}` returns that actor's committed project only when the actor still has `work.view_work`. Images stay temporary until that commit. The company time zone and default deadline time are applied. Quick client creation stays on the draft. Create project and Cancel use the full workspace.

### Details, children, and lifecycle

The header stays fixed (A-PRJ-05): prominent client, smaller title, secondary reference, deadline and flame at the right, Save, and the finish, reopen, and cancel actions the caller is allowed to use. When unfinished or cancelled children block finish, the header shows one summary of those blockers. The existing explanations, and the guidance that cancelling or finishing the project does not cancel or finish its orders, are in a Details disclosure that starts collapsed and lists only the explanations that apply to the current record. A failed action still shows the server message outside that disclosure. Each column has its own scrollbar. The child-order search is named “Search project orders” and its placeholder is “Search project orders…”. Gallery cards show the 28px assignee initials without the adjacent name; the name is the avatar’s accessible label and tooltip. List rows still show the name. The left column is the compact 2×2 team, the image carousel, folder links, and the growing description. The middle column switches child orders between gallery and list, searches them, and offers New order. Child cards show the first saved preview, work status, and assignee. The list has no images. Child orders have no customer payment status. The right column keeps Project pricing, Customer payments, Actual costs, and Supplier payments, with the messages `Project pricing not available yet`, `Shared customer payments not available yet`, and `Project costs not available yet`.

`GET /api/work/projects/{id}/orders` pages children on the server with the same 1–50 bound. The screen asks for 20. The finished, unfinished, and cancelled counts are for the whole project. A percentage, when the screen shows one, follows A-PRJ-06 and states that denominator. The list shows the three counts and says work progress is not payment or full completion. Opening a child stores the project view, search, and page in `projectReturn`. Coming back restores them. New order opens `/orders/new` with this project selected, the client derived, and the active team copied. An inactive project member is not copied. An existing child team is not overwritten when the project team changes. Unsaved project edits are confirmed before that navigation. Creating the child returns to the project and reloads its children. Reassignment between projects was not added.

Finish, reopen, and cancel reuse the existing work rules. Unfinished children block finish with `Finish the open orders in this project before finishing the project.` Cancelled children block finish with `This project has cancelled orders. Finishing it waits until cancelled-order completion is decided.` The screen also says cancelling the project does not cancel its orders, finishing it does not finish them, and no refund is recorded here. Adding or reopening unfinished work still clears a finished project mark. A stale save is 409. The draft stays, with `Someone else saved this record. Your changes were not applied.` Folder path and filename stay separate. Copy folder path copies the folder path only. Historical inactive team rows stay.

### Migration

`20261011172655_AddProjectFolderLinks` makes `work.folder_links.order_id` nullable, adds nullable `project_id`, index `work_folder_links_project_idx` on `(project_id, sort_order)`, check `work_folder_links_owner_ck` so exactly one of order and project is set, and restrict foreign key `FK_folder_links_projects_project_id`. It seeds nothing. The existing order foreign key stays. `Down` would fill a null order id with an empty Guid and was not run. The SQL was reviewed, then applied to the development database with `LITHOGRAPH_MIGRATION_TARGET=Development`. The recount above shows it as the latest applied migration. Tests apply it to `lithograph_beta_test` through the test fixture.

### W9 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174`, with file storage under the system temporary directory. Those processes were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` was run again after the work tests below and passed (1 test). The session's clients, employee, order type, and projects existed only on `lithograph_beta_test`.

| Check | Result |
|---|---|
| Migration | `20261011172655_AddProjectFolderLinks` is the latest of 12 migrations on `lithograph_beta_dev`. Development work tables stayed empty |
| `dotnet test --filter FullyQualifiedName~WorkTests` | Passed — 36, 0 failed, about 19 s. Includes list authorization and paging, atomic create with replay and rollback, child paging past the first page with an independent copied team, and a stale folder save |
| Frontend | `npm run typecheck` passed. `npm run lint` (`eslint . --max-warnings 0`) passed. `npm test` passed 23 files, 125 tests. `npm run build` (`tsc -b` then Vite) succeeded. The production build reports the existing chunk-size warning. The JS chunk is 791.39 kB, gzip 235.55 kB (`dist/assets/index-j43iu_HJ.js`) |
| Projects list | Search left Lobby refresh. The row showed the client, the three counts, `Payment tracking unavailable`, the deadline, urgency, and assignee BA. The reference stayed secondary |
| Create and preselect | The create workspace used Create project and Cancel. After the StrictMode reload, New order showed `PRJ-2026-000001 Lobby refresh. Client North Press`, Project order pressed, and Edit assignee. The inactive project member was not copied |
| Details | Lobby refresh showed 6 unfinished, 1 finished, and 1 cancelled, and `1 of 7 non-cancelled orders finished (14%). Cancelled orders are not in this percentage.` The right column used the unavailable messages above. Child list search `Cover` left one article and no child preview image |
| Navigation | A dirty title `Lobby signs` asked Stay or Leave. Stay kept it. Discard restored `Lobby refresh`. Cover's return path kept `view=list` and `q=Cover`. Order details used a Project back link to that path. The child order said payments are managed on the project |
| Lifecycle copy | Finish stayed blocked, and the page showed both existing block sentences. Cancel explained that orders are left as they are and that no refund is recorded |
| Scroll | At 1920×1080 the left column content was 935 px in an 825 px scroller. The middle and right columns fitted. At 1366×768 all three columns accepted `scrollTop` (80, 80, 79) while the page `scrollTop` stayed 0 and the header stayed at 52 px. `scrollWidth` matched `clientWidth` at both sizes |
| Development data | The recount above. The test database was returned to setup required |

Screenshots: `frontend/evidence/w9/list-1920.png`, `frontend/evidence/w9/list-1366.png`, `frontend/evidence/w9/create-1920.png`, `frontend/evidence/w9/create-1366.png`, `frontend/evidence/w9/details-1920.png`, and `frontend/evidence/w9/details-1366.png`. The compactness check replaced the two project-details files again. `System.Drawing` reads `details-1920.png` as 1920×1080 (104,567 bytes) and `details-1366.png` as 1366×768 (86,721 bytes). The expanded disclosure captures are `details-1920-expanded.png` (1920×1080, 112,440 bytes) and `details-1366-expanded.png` (1366×768, 83,637 bytes). Headless Chrome captured them at those window sizes with device scale 1, against the isolated test database. Each file contains the header and all three columns. Orange lobby pixels form one cluster (x 210–380 at 1920, x 130–300 at 1366). The list and create files from the earlier session remain 534×629.

### Details compactness

The three permanent notice lines were replaced by the summary and collapsed Details control described above. Finish eligibility, cancellation, and Q-10 are unchanged. `ProjectDetailsPage.test.tsx` covers both blockers, unfinished only, Enter and Space on Details, the search name and placeholder, the gallery tooltip, and the list assignee name. `npm run typecheck` passed. `npm run lint` (`eslint . --max-warnings 0`) passed. `npx vitest run src/app/work/ProjectDetailsPage.test.tsx` passed 3 tests. `npm run build` (`tsc -b` then Vite) succeeded with the existing chunk-size warning. The JS chunk is 800.59 kB, gzip 238.77 kB (`dist/assets/index-Ctl0Og-y.js`).

In headless Chrome, with focus emulation on, Enter opened Details, Space closed it, and Enter opened it again. The open region contained both blocker sentences and the project-action guidance. The collapsed header was 154 px tall and the columns started at 214 px, against the earlier 188 px header and 248 px column start. Expanded, the header was 218 px, still at top 52, and the page `scrollTop` stayed 0. At 1366×768 the three columns accepted `scrollTop` of 59, 80, and 45 while the page stayed at 0. At 1920×1080 the three columns fitted (859 px in an 859 px scroller) with `overflow-y: auto`. `scrollWidth` matched `clientWidth` at both sizes. The search placeholder’s last code point was 8230, the ellipsis. Gallery card text showed the initials BA and not the employee name; the accessible name was Ben Assignee.

The isolated Testing API and Vite were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed again (1 test, `--no-build`). Development `GET /health/live` and `GET /health/ready` returned 200. `D:\LithographBetaFiles\dev` still has 0 files. Ports 5180 and 5173 stayed up. No migration was added. P3 had not been started in that session.

### Limitations

The right column does not calculate a price, a payment, or a cost. Work progress is not a payment state and is not project completion (A-CMP-03, A-PRJ-06). Q-10 still blocks finish when a child is cancelled, and Q-11 still blocks moving an order between projects. Copy folder path was covered by the folder-link component test; the browser session did not exercise the clipboard. Attaching one file id to a second owner returns an unhandled unique-constraint failure from `work_image_attachments_file_uq`. The screen does not offer that action. A same-file retry is not a supported save. Not production-ready.

W8's normal-mouse drag still has no `drop` event from Chrome's debugging mouse release. That check remains pending. The drag-event drop recorded under W8 does not complete it.

## W8 — Orders dashboard moves: complete

**W8 — Orders dashboard moves: complete.** An authorized user can drag an unfinished, non-cancelled order between eligible gallery columns, or use the same rules from a compact Move action on a gallery card or a list row. The command is `POST /api/work/orders/{id}/move`. It sends the version, the group mode, the target, and a deadline only when the user confirmed one. It does not send images, checklist, team, or description. Deadline moves and status moves do not change each other (A-ORD-20, A-ORD-21). Q-08's drag targets are resolved. No migration was added. No project details, calculator, pricing, or finance was added. No rows were written to the development database. This is not production-ready.

Q-10, Q-11, Q-12, and Q-23 stay open. Q-03 was later resolved (A-PRJ-05, A-PRJ-06). P-27 stays a proposal. W9 later added the projects workspace.

The development director was kept. A recount after the Testing API was stopped, and before the Development API was started again, matched the W7 figures: 1 user (`director`, active, normalized `DIRECTOR`), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 checklist items, 0 checklist assignments, 0 reference counters, 31 permissions, 31 Director role assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. `D:\LithographBetaFiles\dev` is empty. The latest migration is still `20261011130801_AddWorkChecklist`. The Development API was started again with `dotnet run --project src/Lithograph.Api/Lithograph.Api.csproj --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Move rules

Gallery cards for unfinished orders can be dragged. Project cards, finished orders, and cancelled orders cannot. The Move button is on those same unfinished orders in the gallery and in the list, and it is available to the keyboard. In progress off has no move controls. A same-group drop or menu choice changes nothing and does not reorder the column. Cancelling a date picker changes nothing.

Deadline mode can turn urgency on without changing the deadline, set Today from the preserved time or the company default, or clear both deadline and urgency. Today asks for a remaining time when that preserved time has already passed. Next 7 days, Later, and Past deadline open a picker and clear urgency only after confirmation. The server checks the company time zone and its own clock again. A choice that would land in a different group is rejected and the order stays where it was. Status mode can set Needs clarification, Pricing, In production, or On hold, and leaves the deadline and urgency alone. Awaiting payment and Work finished · Payment pending are never drop targets. The dashboard cannot finish, reopen, cancel, pay, or complete work.

`work.edit_work` is required. A reader is 403. An anonymous call is 401. A project id, a finished order, and a cancelled order are rejected. A stale version is 409 and does not overwrite the other edit. A lost response is reconciled with a read before one retry, and it is not reported as saved when the read cannot confirm it. A committed change writes one activity line.

After a successful move the affected list reloads. Search, filters, group mode, and column scroll positions stay. The order takes whatever place the existing sort and page size give it. A refresh that arrives while a drag or a picker is open is held until that interaction finishes.

### W8 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing, setup required before the session) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. Test file storage stayed under the system temporary directory and was removed afterwards. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed before the session and again after the Testing API and port 5174 Vite server were stopped. The session created the director, a view-only user, Brochure, North Press, and the screenshot orders only on `lithograph_beta_test`. Chrome saved the screenshots below. The user's Vite server on port 5173 was left running. The Development API is back on `http://localhost:5180`.

| Check | Result |
|---|---|
| Migration | None. The latest migration remains `20261011130801_AddWorkChecklist` |
| `dotnet test` DashboardMoveTests | Passed — 16, 0 failed |
| `dotnet test` WorkDashboardMove | Passed — 4, 0 failed. Covers deadline targets, a choice that would change group, status-only changes, payment targets, projects, finished and cancelled orders, view-only and create-only callers, anonymous 401, a stale version, and one activity line |
| Frontend after the invalid-drop correction | `npm run lint` (`eslint . --max-warnings 0`) succeeded. `npm test` passed 19 files, 117 tests. `npm run build` (`tsc -b` then Vite) succeeded. The production build reports the existing chunk-size warning. The JS chunk is 761.07 kB, gzip 230.08 kB (`dist/assets/index-BZpASBuC.js`) |
| Direct API | Anonymous move 401 `UNAUTHENTICATED`. View-only move 403 `FORBIDDEN`. A project id is 404. A finished order returns `Finished work cannot be moved from the dashboard.` Awaiting payment and Work finished · Payment pending return their rejection sentences |
| Keyboard Move | Passed. Catalog cover moved to Urgent, stayed on No deadline, and showed the urgent indicator. The address stayed `/` |
| Drag targets | Passed. Valid columns and the payment-pending subsection were marked during the drag. The Later column scrolled from 0 to 216. The Later picker opened at 19 Oct 2026, 18:00. Cancel left the order in No deadline and did not post |
| Today, past, and same group | Passed. 01:00 today showed `Choose a time later today. This deadline would not stay in Today.` and did not post. 22:15 saved while the server clock was `2026-10-11T16:53:56Z` in Asia/Yerevan. Past deadline saved 10 Oct 2026, 12:00 and cleared urgency. Choosing the current group and cancelling Next 7 days did not post |
| Status | Passed. On hold kept 18 Oct 2026, 18:00 and the urgent indicator. Spring catalog sat under Awaiting payment with no Move control. Finished poster and Cancelled insert had no Move control |
| Navigation | Passed. Enter on the Catalog cover title opened `/orders/01a12bcc-01e5-7f02-ba2e-49ceb62ea840`. Back returned to the dashboard. The Move button is the element under the pointer, so the stretched title link does not cover it |
| Viewports | `gallery-1920.png` is 1920×1080. `gallery-1366.png` and `viewer-1366.png` are 1366×768. At 1366 the page `scrollWidth` was 1366 and all six columns were present. A view-only sign-in showed zero Move buttons |
| Development data | The recount above. The test database was returned to setup required |

Screenshots: `frontend/evidence/w8/gallery-1920.png`, `frontend/evidence/w8/moved-urgent-1920.png`, `frontend/evidence/w8/picker-later-1920.png`, `frontend/evidence/w8/list-1920.png`, `frontend/evidence/w8/status-1920.png`, `frontend/evidence/w8/gallery-1366.png`, and `frontend/evidence/w8/viewer-1366.png`.

The pointer drag marked targets and scrolled the destination column. Chrome's debugging mouse release ended that drag without a `drop` event, so the check completed the drop with the browser's drag-event input. Keyboard Move, the picker, and the title used key events. The lost-response and stale-version behavior was covered by the frontend and integration tests, not by dropping a live response in the browser.

### Limitations

The six columns are narrow at 1366×768, and secondary lines wrap inside the cards. The page does not add a horizontal scrollbar. In progress off has no move controls. A same-group drop does not ask to reorder. The dashboard still cannot finish, reopen, cancel, pay, or complete work, and it cannot show a settled payment state until the settlement reader can return one. Not production-ready. W9 later added the projects workspace. The pointer-drag limitation in the W8 checks is unchanged.

## W7 — New order: complete

**W7 — New order: complete.** Authorized users can open a full New order workspace from the Orders toolbar or from `/orders/new`. It reuses the Order details layout (A-NEW-05). The compact drawer stays rejected (A-NEW-01). After a successful create, the saved order's details open. A follow-up adds safe retry recovery and an optional company contact person on New order and Order details. A later close distinguishes an ordinary validation failure from `IDEMPOTENCY_KEY_REUSED`, stops retries after a payload mismatch, and opens the committed order only through an authorized lookup. No dashboard drag-and-drop, project details, project-creation screen, calculator, pricing, or finance was added. No migration was added. No example orders, clients, or order types were written to the development database. This is not production-ready.

Q-02 is resolved by A-NEW-05. Q-10, Q-11, Q-12, and Q-23 stay open. W8 later resolved the drag-target part of Q-08 (A-ORD-20, A-ORD-21). P-27 stays a proposal.

Needs clarification is the implementation default for a new order's work status. Quantity defaults to 1. Those are not decision-register rules. Finished, Completed, and Cancelled are not offered at creation. When a date is chosen, the time starts as the company default deadline. No date means no deadline.

The development director was kept. W7 adds no permissions, so catalog synchronization did not append an access-history row. The retry, contact-person, and reused-key changes also added none. A recount after this close, before the Development API was started again, matched the earlier figures: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 checklist items, 0 checklist assignments, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The development file directory `D:\LithographBetaFiles\dev` is empty. The latest migration is still `20261011130801_AddWorkChecklist`. The Development API was started again with `dotnet run --project src/Lithograph.Api --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Entry

The Orders toolbar shows New order only when the user has `work.create_work`. The route is `/orders/new`, registered before `/orders/:orderId`. Returning to Orders uses the stored dashboard address and does not change its filters. A successful create goes to `/orders/{id}`. The Orders page loads again when it is opened, so the new order appears in whatever group the current filters already show.

### Client, project, and type

Standalone orders use the existing paged client selector and the existing New client dialog. Create & select keeps the rest of the draft. When that command creates a representative, the draft selects that contact as well as the company. A client created that way stays a partner if the order draft is later cancelled.

A project order searches open projects with `GET /api/work/eligible-projects`. Cancelled projects are excluded. A finished project can be chosen, and the page says that creating the order returns it to production. That reopen behavior already existed and was not changed. The search matches the title, reference, or client name, is paged, and uses page size 1–50 (the page uses 20). No match says `No open project matches that search.` The client is shown read-only from the project. The project's active team is copied as the starting team. Inactive people are not copied, and the page says so. An authorized user can then change that order's team.

Switching kind or project still asks before it replaces a chosen client or team. Title, images, checklist, folders, description, deadline, quantity, type, and status stay. A selected contact person also stays. If that person is not linked to the new client, the page says the contact must be cleared or replaced, and create or save stays blocked until it is.

A company customer, including a project order's company, can have an optional contact person. The control is in the header. An individual customer hides it, because that person is already the client. Eligible contacts come from `GET /api/work/company-contacts`, which allows `work.edit_work` or `work.create_work` and refuses a view-only caller. The search is active contacts of that company, paged at 1–50 (the page uses 20), and does not require a personal Client role. The company remains the customer. The representative is stored on the order's existing `RepresentativeContactId` and does not change payments, history, or client identity. A project order uses the project's company only to decide who is eligible. It stores its own representative and does not copy one from the project. A new or changed selection must be an active contact of the current company. A selection already stored stays readable after the contact becomes inactive or moves to another company, and saving the order does not rewrite it. Order details shows the same control. A representative change is included in the order's update activity. Creating an order with one records `Representative set.` on the created line. There is no contact order-history screen.

New orders offer active order types only. If none exist, the page says an order type must be configured and, for a user with `work.manage_order_types`, links to Settings → Order types. That settings page lists, creates, edits, and activates types through the existing API. It does not install types and has no calculator field.

### One create

`CreateOrderWorkflow` saves the order, reference number, team, folders, checklist, image attachment rows, and the optional representative in one transaction. Temporary images are uploaded through Files first. A failure leaves no order and no attachment change, and it does not delete uploaded bytes. The same idempotency key and the same request replay the one order. A different payload with that key returns 422 and does not create another order. Payload matching and authorization are unchanged.

The page keeps one key for the visit and does not mint another after a failure. A definite rejection, including validation and a rolled-back conflict, leaves the key unused. The user can correct the draft and submit it with that same key. A whitespace title on an unused key is `400 VALIDATION_FAILED`. That is not a reused key.

`IDEMPOTENCY_KEY_REUSED` is the 422 for a payload mismatch: the same actor, command `work.create_order`, and key were already committed for a different payload. The create response contains no order id or reference, and nothing new is executed. The page does not POST that body again. It calls `GET /api/work/order-creations/{key}` once. The lookup reads only that actor's committed row for that command and key. It does not compare fingerprints and does not return another user's result. `work.view_work` is checked again before any id is returned. A match returns the id, reference, and version. The page opens that order, keeps later draft edits unsaved, and says which reference was already saved. Another user, including one who can view work, receives 404 `This save could not be matched to an order.` and the message does not contain the reference. The creator, after view is removed, receives 403 and the message does not contain the reference. An anonymous call is 401. A pending or missing row, or an order that can no longer be read, uses the same 404. The page then says `The saved order could not be found. Recovery did not succeed.` and disables Create order. A 403 says the order cannot be opened with current access and also says recovery did not succeed. A lost lookup response says the saved order could not be checked. The button becomes `Check the saved order` and repeats only the GET. Another 422, such as `UNSUPPORTED_OWNER`, stays an ordinary rejection, so a corrected draft can still be sent with the unused key.

A lost response, a timeout, a server error, or `IDEMPOTENCY_IN_PROGRESS` is uncertain. The page keeps the submitted body and asks for `Retry the original save`. That retry sends the original body and key, even if the draft was edited afterwards. If the original committed, the saved order opens. Later edits stay in the order draft and are not saved yet. A later client or project change is called out because the saved order cannot apply it. If that replay itself returns `IDEMPOTENCY_KEY_REUSED`, the page stops posting and uses the lookup above. It does not claim recovery succeeded when the lookup fails, and it does not create a second order. Project children say `Payments are managed on the project.` There are no prices and no payment controls. The calculator space still says it is not available yet.

`GET /api/work/assignment-candidates` now allows `work.edit_work` or `work.create_work` (`work.assign_team`). A view-only user is still refused. Image lifecycle during create allows the same pair of work permissions. The update path still requires `work.edit_work` before it changes images.

### Shared corrections

Checklist and assignment checkboxes use the shared theme primary color. Discard on Order details and Cancel on New order are outlined. The unsaved-changes sentence is shown only while the draft is dirty.

### W7 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. Test file storage stayed under the system temporary directory and was removed afterwards. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed before the follow-up session and again after the Testing API and port 5174 Vite server were stopped. The follow-up created the director, Brochure, North Press, Fresh Press, one employee, one individual, one project, and the company contacts only on `lithograph_beta_test`. Headless Chrome saved the screenshots below at the requested pixel sizes. The user's Vite server on port 5173 was left running. The Development API is back on `http://localhost:5180`.

| Check | Result |
|---|---|
| Migration | None. The latest migration remains `20261011130801_AddWorkChecklist` |
| `dotnet test` UnitTests | Passed — 163, 0 failed, 0 skipped |
| `dotnet test` IntegrationTests | Passed — 108, 0 failed, 0 skipped. Includes `CreateOrder_ReusesTheKeyAfterARejectedCreate`, `Representative_SelectsACompanyContact_AndKeepsAnOldSelection`, and `QuickCreate_AssignsClientAndActive_AndSavesTheRepresentativeAtomically`. The earlier atomic-rollback and concurrent-retry facts passed in the same run |
| Frontend | `npx eslint . --max-warnings 0` and `npm test` (98 passed) succeeded. `npm run build` (`tsc -b` then Vite) succeeded. The production build reports the existing chunk-size warning. The JS chunk is 745.03 kB, gzip 225.48 kB (`dist/assets/index-Cj6DZYRi.js`) |
| Rejected create, then a correction | Passed in the integration test and the New order component test. A blank title is rejected and does not consume the key. The corrected draft creates one order with that same key |
| Lost response | Passed in the New order component test, which mocks a network error. After that mock, editing the title and choosing retry sends the original body twice with the same key, opens that order, and keeps the later title in the unsaved draft. That component test is not the browser drop below |
| Company contact without a Client role | Passed. The integration test selects Nareh Desk, confirms the contact is not a client, and rejects a contact of another company. An inactive contact and a contact later moved to another company stay readable and are not rewritten by an unrelated save |
| Browser: empty order types | Passed. Settings → Order types said no types are installed and `No order types yet.` Creating Brochure made it available on New order |
| Browser: standalone and quick-create | Passed. Choosing an individual hid the contact selector. North Press contact search reached page 2. New client created Fresh Press with representative Ani Rep and left the title, checklist item, deadline, and quantity in place. The screenshot shows Contact person Ani Rep |
| Browser: project order | Passed. `PRJ-2026-000001 Catalog binding` shows client North Press. The previous representative was reported as not linked, then cleared and replaced with Nareh Desk from page 2. Customer payments said `Payments are managed on the project.` |
| Earlier leave guard and dashboard | The earlier W7 browser session passed Cancel, the unsaved-changes prompt, and both created orders on the dashboard. This follow-up did not repeat those two walks |

Screenshots: `frontend/evidence/w7/order-types-empty-1920x1080.png`, `frontend/evidence/w7/new-order-standalone-1920x1080.png`, `frontend/evidence/w7/new-order-standalone-1366x768.png`, `frontend/evidence/w7/new-order-project-1920x1080.png`, and `frontend/evidence/w7/new-order-project-1366x768.png`. Those screenshots are from the contact-person follow-up. They are not the dropped-response check.

The full UnitTests, IntegrationTests, and frontend suites in the table above were run before the reused-key lookup. This close did not rerun them.

### Reused key and a dropped create

`CreateOrder_ResolvesAReusedKeyWithoutRevealingAnotherActorsOrder` passed (1 test). An unused key with a whitespace title returned `400 VALIDATION_FAILED`. The same key then created one order. The same key with a different title returned `422 IDEMPOTENCY_KEY_REUSED`, and that error did not contain the reference. The creating director's lookup returned that order's id, reference, and version. A different user with only `work.view_work` received 404 and no reference. The creator, signed in with only `work.create_work`, received 403 and no reference. The director could not read the other user's key. An anonymous call received 401. The database had two orders only because the second actor used a different key. The mismatched key did not add one.

The frontend classification and New order tests passed: 2 files, 13 tests. `400 VALIDATION_FAILED` and `422 UNSUPPORTED_OWNER` are rejections. `422 IDEMPOTENCY_KEY_REUSED` is the reused-key case. A mocked network loss followed by that 422 calls the lookup once, opens the returned order, and holds the edited title. A lookup 404 shows `The saved order could not be found. Recovery did not succeed.` and disables Create order. These are component tests, not the browser session.

Browser evidence used a Testing API on `http://127.0.0.1:5181`, Vite on `http://127.0.0.1:5174`, and headless Chrome at 1366×768. Chrome paused `POST /api/work/orders` after the response and aborted one `201` with `ConnectionAborted`. The page showed `Retry the original save`. The title was changed to `Reception cover extra`, and that retry opened `/orders/01a12b95-5a97-73a8-80d9-f6e8e660c4dd`. The saved title stayed `Reception cover`. The field showed `Reception cover extra`. The notice said the order was created from the original save and that later edits were not saved yet. The in-progress list total was 1, and its only reference was `ORD-2026-000001`.

After that recovery, the same viewport was measured on a newly filled New order form: North Press, contact Nareh Desk, type Brochure, quantity 4, and deadline 2026-10-20. The header contained 15 controls, including the title, Create order, Cancel, project, contact, type, status, quantity, deadline date, deadline time, and Urgent. No pair overlapped by more than 1 px. None was clipped or outside the viewport. The header ended at 257 px. No header CSS was changed. The Testing API, the port 5174 Vite server, and that Chrome session were then stopped. Test file storage under the system temporary directory was removed. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed and left `lithograph_beta_test` setup-required. Port 5173 stayed up.

### Limitations

The calculator space is still unavailable. Project children do not collect payments. W7 did not add a project-creation screen. There is still no contact order-history screen. Needs clarification and quantity 1 are implementation defaults. A finished project can be selected, and creating its child still reopens the project. Inactive project members are not copied. A client or project edit made after an uncertain create, or after a reused key is opened, is explained and is not applied to the saved order. Other later edits stay in the unsaved draft. If the committed order cannot be matched, or view was removed, recovery did not succeed, the draft stays, and Create order stays disabled. A new key is not minted. Not production-ready. W8 later added dashboard moves. W9 later added the projects workspace after Q-03 was resolved (A-PRJ-05, A-PRJ-06).

## W6 — Nested checklist: complete

**W6 — Nested checklist: complete.** An order can store a manual checklist tree in the middle column of Order details, above Activity. Each item has text, a completed flag, an optional parent, a sibling sort order assigned by the server, employee assignments, notes, a folder path, and a separate filename. Completing a row does not complete its parent or its children. Completing every row does not finish the order or record a payment (A-CMP-04). Checklist edits, including the checkbox, stay in the existing order draft until Save and are committed with the other order changes. No checklist templates, automatic tasks, New order screen, project details, calculator, finance, or dashboard drag-and-drop were added. No example orders or employees were written to the development database. This is not production-ready.

Q-10, Q-11, Q-12, and Q-23 stay open. Q-02 was still open at the end of W6. W7 later resolved it (A-NEW-05). P-27 stays a proposal.

The development director was kept. W6 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged except for the new empty checklist tables: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 checklist items, 0 checklist assignments, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The development file directory `D:\LithographBetaFiles\dev` is empty. The latest migration is `20261011130801_AddWorkChecklist`. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Checklist

`work.checklist_items` belongs to one order. `work.checklist_assignments` links an item to an employee and grants no permission. A present `checklist` array on an order save replaces that order's tree. Omitting `checklist` leaves the saved tree in place. An empty array removes every item. At the end of W6, create order ignored a checklist. W7 saves a checklist supplied when the order is created. The server assigns sibling order from each item's position among its siblings and does not trust a client sort value. It rejects an empty id, a duplicate id, an id that belongs to another order, a parent that is not in the submitted set, a self-parent, and a cycle. New assignments must be active employees. An assignment already stored on that same item may remain when the employee is later inactive. A person cannot be assigned to one item twice.

Removing a saved item nulls its parent link, removes its assignments, flushes, and then deletes the item, all inside the order-save command, so the restrict self-reference is not violated. An unchanged tree does not bump the order version and does not write activity. A changed tree writes one activity summary that includes `checklist`. When a previously saved item is absent, that same summary also includes `removed checklist items`. Checkbox edits and other keystrokes are not logged until Save.

### Progress

Progress is `completed of total`. Every checkbox row counts once, including nested rows and rows that are collapsed. The empty state is `No checklist items.` with progress `0 of 0`. The per-group counts in the design reference are not this rule.

### Order details

The middle-column placeholder is the checklist. A collapsed row shows the checkbox, the text, and up to four 18 px assignee initials, then `+N`. The checkbox changes completion only. The row body expands or collapses notes, assignments, folder path, filename, and nested items. Add, add sub-item, edit, move earlier, move later, and remove do not toggle completion or expansion. Nested rows indent 12 px per level. The notes field grows with its text and has no scrollbar. Assignments wrap. The middle column is the only scrollbar. A row that has children asks `Remove this item and every nested item under it from the draft? Nothing is deleted until you save.` Cancel leaves the draft unchanged. A leaf row is removed from the draft without that dialog. Discard restores the saved tree. A stale save keeps the draft and uses the existing conflict banner.

New assignment choices come from `GET /api/work/assignment-candidates`, which at the end of W6 required `work.edit_work` and lists active employees. W7 also allows `work.create_work`. An inactive employee who is already assigned stays visible and is labeled inactive. A reader with `work.view_work` can expand the saved notes, path, filename, and assignee names. The checkbox and the editing controls are unavailable, and that reader cannot call the candidate list. Copy folder path copies the folder path only and says `Folder path copied. Explorer was not opened.` It does not append the filename (A-FLD-01, Q-23).

### Technical limits

These are technical defaults, not decision-register rules. A checklist can have at most 100 items. Nesting can be at most 8 levels, counting the root as level 1. Text is at most 200 characters. Notes are at most 2,000 characters and may contain line breaks; other control characters are rejected. The folder path is at most 500 characters. The filename is at most 200 characters and cannot contain `\` or `/`. An item can have at most 20 assignments. The API returns those limits as checklist validation errors.

`Work:MaxImages` in `appsettings.json` is 20. Startup rejects a value outside 1 to 500. That cap is independent of the 20-folder-link cap. The preview says how many images the current cap allows. The file lifecycle is unchanged.

### Migration

`20261011130801_AddWorkChecklist` creates `work.checklist_items` and `work.checklist_assignments` only. Item columns are id, order id, nullable parent id, sort order, text, completed, notes, folder path, and filename. Assignment columns are id, checklist item id, and employee id. Checks reject a self-parent, a negative sort order, empty or over-long text, notes, paths, and filenames, control characters in text and paths, and `\` or `/` in a filename. Notes may contain newlines. Foreign keys are restrict: items to orders, parent items to items, assignments to items, and assignments to `people.employees` (`checklist_assignments_employee_id_fkey`, with no navigation). Assignments are unique per item and employee. Indexes cover `(order_id, parent_id, sort_order)`, parent id, and employee id. The migration seeds nothing. The SQL was reviewed before it was applied with `LITHOGRAPH_MIGRATION_TARGET=Development`. The command applied only this migration. The test database received it through the integration-test fixture. `Down` drops assignments, then items.

### W6 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory and was removed afterwards. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director, company, three employees, and one standalone order were created only on `lithograph_beta_test`. One employee was then deactivated. Headless Chrome saved the screenshots below at the requested pixel sizes. The Testing API and the port 5174 Vite server were stopped afterwards. The integration suite was rerun, and `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed again and returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | `20261011130801_AddWorkChecklist` applied to the development database only by the migration command. `Up` creates the two checklist tables and nothing else |
| `dotnet test` UnitTests | Passed — 163, 0 failed, 0 skipped. Includes sibling sort with independent completion, rejected self-parents, cycles, missing parents, duplicate people, slashed filenames, depth, and item count, and an image cap of 2 that is independent of the folder-link cap |
| `dotnet test` IntegrationTests | Passed — 101, 0 failed, 0 skipped. Includes `Checklist_SavesNestedRows_WithoutFinishingOrPaying`, `Checklist_RejectsCyclesSelfParentsAndOtherOrders`, `Checklist_RollsBackWithTheOrder_AndKeepsAStaleDraftOnTheServer`, and `Checklist_ShowsPermittedContent_AndRejectsReadersWhoCannotEdit` |
| Frontend | `npm run lint` (`eslint . --max-warnings 0`) and `npm test` (84 passed) succeeded. The first `npm run build` then failed in `Checklist.test.tsx` because a mock call was read as an empty parameter list. That assertion was typed and the checklist tests were rerun (11 passed). `npm run build` (`tsc -b` then Vite) then succeeded. The production build reports the existing chunk-size warning. The JS chunk is 708.02 kB (`dist/assets/index-WRleUFk1.js`) |
| Nested editing | Passed in the browser on the isolated order. The expanded parent showed notes, one active assignee, the folder path, a separate filename, and a nested child with its own avatar. A long sibling wrapped and showed the inactive assignee. Progress read `1 of 11` after the parent checkbox. The child stayed incomplete |
| Checkbox and row | Passed. Clicking the parent checkbox checked it and did not reveal the child. Clicking the row kept the check and expanded the details. Space on a focused later checkbox checked that row and left it collapsed |
| Copy folder path | Passed for the string given to `navigator.clipboard.writeText`: it was the folder path and did not include the filename. The notice was `Folder path copied. Explorer was not opened.` Headless `readText` returned an empty string, so the clipboard contents were not read back |
| Scrolling | Passed at 1366×768. The checklist region reported `overflow-y: visible`. The middle column scrolled. The left column did not. The order header stayed at the top of the content area |

Screenshots: `frontend/evidence/w6/order-details-1920x1080.png` and `frontend/evidence/w6/order-details-1366x768.png`. Both show the nested row, the expanded parent, assignee initials including the inactive employee, and the long wrapping item.

### Limitations

Assignments do not grant permissions. Projects have no checklist. There is no checklist template and no automatic task. The 100-item and 8-level limits are technical. A headless browser did not return the copied folder path from `readText` even though the page recorded the path passed to `writeText`. Not production-ready. W7 later added New order.

## W5 — Order and project images: complete

**W5 — Order and project images: complete.** Orders and projects can store an ordered list of image attachments. Work owns the order of those attachments. Files owns the bytes and the file lifecycle, using the existing JPEG, PNG, and WebP checks and the 10,485,760-byte limit (A-FIL-01…05). Reading an image requires permission to view its owning order or project. Changing the list requires `work.edit_work`. Adding a file also requires `files.upload`, and the file must be that caller's temporary upload. The generic file owner endpoints cannot attach or detach an order or project image. Employee photos and other file formats were not added. No example files or orders were written to the development database. This is not production-ready.

Q-10, Q-11, Q-12, and Q-23 stay open. P-27 stays a proposal. W6 later added nested checklists.

The development director was kept. W5 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged except for the new empty image table: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The development file directory `D:\LithographBetaFiles\dev` is empty. The latest migration is `20261011115236_AddWorkImageAttachments`. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Attachments

`work.image_attachments` stores one row per image: the file id, exactly one of order id or project id, and a sort order. The file id is unique. Both owner foreign keys and the file foreign key are restrict. A present `images` array on save replaces that ordered set. Omitting `images` leaves the saved set in place. An empty array removes every attachment. The same file cannot be listed twice. Empty ids are rejected. More than the configured image maximum is rejected. The default is 20 (`Work:MaxImages`), a technical limit independent of the 20-folder-link cap. The decision register does not set an image maximum. W6 records that configuration and the limit message. The file lifecycle is unchanged. At the end of W5, create order and create project ignored an image list. W7 saves images supplied when an order is created. Create project still ignores an image list. Reordering files that stay attached updates their sort order in place. Removed files become retained and keep their bytes. Added files move from temporary to attached in the same command, after the work rows are saved. A lifecycle fault rolls the order version and the file changes back together. A referenced file cannot be deleted, and cleanup does not remove it. Another user's temporary file cannot be attached. The public `POST` and `DELETE` `/api/files/{id}/owner` routes deny owner types `order` and `project`.

### Order details preview

The compact W4 workspace is unchanged around the new preview. The preview sits under the team grid and above the folder links. It shows one image at a time, with Previous, Next, a count such as `2 of 3`, and Add, Earlier, Later, and Remove. The stage is 104 px high. The image uses `object-fit: contain` on a checkerboard, so a transparent PNG keeps its shape and its transparent pixels. Add accepts several JPEG, PNG, or WebP files. The controls have accessible names that include the image number. Upload progress reads `Uploading 1 of N…`. A completed upload says `Image added.` or `N images added.` A rejected file or a failed upload shows the validation or upload message, and a local rejection does not call the upload API.

### Clipboard

The paste handler is on the preview only. There is no document-level paste listener. Text pasted into the description stays in the description. The same paste timestamp is claimed once, so one paste event cannot start two uploads. The preview does not call `navigator.clipboard.read()`. If the browser refuses the clipboard, the page does not report that an image was added.

### Draft and save

Uploads are temporary files first. Additions, removals, and order changes stay in the order draft until Save. Discard restores the saved attachments and does not delete the abandoned temporary files; those follow the existing temporary-file cleanup. A 409 or a failed lifecycle write keeps the draft and leaves the saved images and their order in place. An older session draft that has no `images` field keeps the saved images. An explicit empty list is a real removal. Save sends the draft file ids in order and commits them with the other order changes.

### Dashboard

The first saved image is the only image on that order's gallery card. `previewFileId` is selected inside the existing orders query, not by a request per card. Cards load that image with `loading="lazy"` and `object-fit: contain`. A card with no file says `No image yet`. A file that fails to load says `Image unavailable`. Reordering and saving changes which file the card uses. The list has no image column. Project cards do not show an image, including when a project has saved images.

### Projects

Projects use the same attachment table, owner policy, and save workflow. W9 later added the projects list, creation workspace, and project details on that attachment table.

### Migration

`20261011115236_AddWorkImageAttachments` creates `work.image_attachments` only: id, nullable order id, nullable project id, file id, sort order, the one-owner check, the non-negative sort check, restrict foreign keys to `work.orders`, `work.projects`, and `files.stored_files`, a unique index on `file_id`, and non-unique `(order_id, sort_order)` and `(project_id, sort_order)` indexes. It seeds nothing. The SQL was reviewed before it was applied with `LITHOGRAPH_MIGRATION_TARGET=Development`. The command applied only this migration. The test database received it through the integration-test fixture. `Down` drops the table.

### W5 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director, company, project, and order were created only on `lithograph_beta_test`. Headless Chrome saved the screenshots below at the requested pixel sizes. The Testing API and the port 5174 Vite server were stopped afterwards. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed again and returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | `20261011115236_AddWorkImageAttachments` applied to the development database only. `Up` creates `work.image_attachments` and nothing else |
| `dotnet test` UnitTests | Passed — 154, 0 failed, 0 skipped |
| `dotnet test` IntegrationTests | Passed — 97, 0 failed, 0 skipped. Includes `OrderImages_SaveReorderPreviewAndKeepReferencedBytes`: upload, reorder, the gallery preview query, an omitted image list left in place, stale 409, an injected lifecycle failure that rolls back, another user's temporary file rejected, project images stored with a null project-card preview, attached bytes kept through cleanup, and a removed file becoming retained |
| Frontend | `npm run lint` (`eslint . --max-warnings 0`), `npm test` (78 passed), and `npm run build` (`tsc -b` then Vite) succeeded. The production build reports the existing chunk-size warning. The JS chunk is 697.37 kB (`dist/assets/index-Ct21Af-W.js`) |
| Preview placement | Passed. On the isolated order the Owner label, the Images heading, and Folder links measured tops 172, 276, and 445. The preview stage measured 104 px |
| Upload, reorder, save | Passed. Three real PNGs were added through the file control. Save stored them. Moving the first image later and saving made the former second image first. The gallery card changed from 320×80 to 80×240, and the project card stayed image-free |
| List | Passed. After switching to List, the order title remained a link, the project title remained a heading, and no `/api/files/` image was in the page |
| Draft and stale save | Passed. Removing an image before Save left the stored three file ids unchanged, and Discard restored `1 of 3`. A separate title save made the open draft stale. The following image save showed "Someone else saved this record. Your changes were not applied." and left the stored order and file ids in place |
| Keyboard and description paste | Passed. Focusing the preview and pressing ArrowRight moved `1 of 3` to `2 of 3`. ArrowRight in the description left the count there. A real `Ctrl+V` of text, after `navigator.clipboard.writeText` succeeded, inserted the text into the description and did not upload an image. A synthetic image paste event dispatched on the description did not upload. Discard restored the saved description |
| Image clipboard | Passed on a second headless attempt. The first attempt granted clipboard permission and `navigator.clipboard.write` failed with `NotAllowedError` ("Document is not focused."). That attempt did not add an image. With clipboard permission and focus emulation, the write succeeded and `Ctrl+V` on the focused preview added one image: the count became `of 4`, the notice was "Image added.", and there was no alert. That paste was not saved. The Vitest paste tests dispatch synthetic paste events and are not this browser paste |

Screenshots: `frontend/evidence/w5/order-details-1920x1080.png`, `frontend/evidence/w5/order-details-1366x768.png`, `frontend/evidence/w5/gallery-1920x1080.png`, `frontend/evidence/w5/gallery-1366x768.png`, and `frontend/evidence/w5/list-1920x1080.png`.

### Limitations

There is no image editor, no non-image attachment, and no employee photo. Project details, the calculator, payments, and New order were not built in W5. W6 later added the checklist. The 20-image cap is the configurable `Work:MaxImages` technical default, independent of the folder-link cap. A headless browser can block clipboard image writes until the document is focused; the first attempt did. Not production-ready.

## W4 — Order details workspace: complete

**W4 — Order details workspace: complete.** Gallery cards and list titles for orders open the full Order details workspace. Project entries stay on the dashboard and do not open an order route. Project details remain deferred. The workspace uses the approved full layout: a fixed compact header and three independently scrolling columns. A layout correction then made the team and folder links compact and set the header action hierarchy. The calculator and financial information stay reserved with explicit unavailable states. The checklist was reserved in W4; W6 later filled it. The image area was reserved in W4; W5 later filled it. The simplified financial-card layout was not used. No prices, zero balances, or payment controls were added. No example orders or employees were written to the development database. This is not production-ready.

Q-10, Q-11, Q-12, and Q-23 stay open. Q-23 is the Explorer helper; until it exists, folder links offer Copy folder path and say that Explorer was not opened. P-27 stays a proposal. W5 later added order and project images.

The development director was kept. W4 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged except for the new empty folder table: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The latest migration is `20261011102718_AddOrderFolderLinks`. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Workspace

Order titles in the gallery and the list are links to `/orders/{id}`. A direct URL opens the same page, and browser Back returns to Orders. Search, filters, grouping, page, and view live in the Orders URL, so Back restores them. Gallery column scroll is stored for a query when a column actually overflows; the isolated W4 dashboard groups did not overflow, so that restore was not exercised. At the time of W4, project cards and list titles were headings, not links (A-DET-01). W9 later links those dashboard project titles to `/projects/{id}`.

The header stays outside the three column scrollers (`data-scroll="details-column"`). It shows the client, an editable title, the standalone or project relationship as text, the reference, order type, work status, quantity, the deadline, and the urgency flame. The deadline and flame stay together at the far right. Save is the contained primary action and is enabled when the draft is dirty. Finish work and Reopen work are outlined secondary actions. Cancel order is an outlined danger button. Those three stay disabled while the draft is dirty, with the sentence "Save or discard changes before finishing, reopening, or cancelling this order." Finish still sends no reason. Reopen and cancel require a reason. Client, kind, and project relationship cannot be changed here.

The left column keeps the 2×2 arrangement: Owner beside Participants, then Assignee beside Observers. The closed role shows a small label and 28 px avatars. An empty role shows a compact add control. Clicking the role opens a selector: one choice for Owner and Assignee, checkboxes for Participants and Observers. Escape closes that selector and leaves the order draft in place. Names are in the avatar tooltips and in the selector. An inactive employee who is already assigned stays visible and is labeled inactive in the selector. Participants and Observers accept several employees. At the time of W4 the image area said "Images are not available yet." W5 later replaced that reserved area with the image preview. Folder links sit under it, then the description. The description grows with its content, has no resize handle, and does not use its own scrollbar. Line breaks are allowed. Other control characters are still rejected.

Each folder link is one row: label, the folder path (visually shortened when the column is narrow), an optional file name, and Copy. The stored path is unchanged; the row keeps the exact path, and the tooltip exposes it. Edit expands that link so its label, path, and file name can change, and it can move up, down, or be removed. Add opens a short form. Those edits stay in the order draft until Save or Discard. Omitting folders on a later save leaves the stored links. A present array replaces them and shares the order version, so a stale save is 409 and does not apply. Paths are stored text. Copy folder path copies only the folder path. The button does not claim that Explorer opened.

At the time of W4 the middle column showed the activity recorded for implemented changes, then "Checklist is not available yet." W6 later replaced that reserved line with the nested checklist, still above Activity. The right column keeps Calculations, Customer payments, Actual costs, and Supplier payments, with "Calculator not available yet" and "Financial information not available yet." A later correction shows a project-child order the compact note "Payments are managed on the project." in place of the Customer payments placeholder. Standalone orders keep that placeholder. Neither kind shows a child payment control or a balance.

Ordinary edits stay in the draft until Save. Discard restores the saved order. A 409 keeps the draft and offers Discard and reload. The same draft is held in this browser under `order-draft:{id}` so a reload does not drop it. Leaving through a link asks Stay or Leave. The app uses `BrowserRouter`, so this is a click and history guard rather than `useBlocker`. Urgency changes with the flame are saved with the draft; activity is written on Save.

`GET /api/work/orders/{id}` returns folders, team initials and avatar color, activity actor names, and the company time zone and default deadline time. `GET /api/work/assignment-candidates` requires `work.edit_work` and lists active employees. An inactive employee who is already assigned stays on the team and is labeled inactive in the selector. New assignments must be active employees. Displayed deadline fields use the company zone. Choosing a date without a time fills the company default deadline time. Clearing the date clears the time.

### Migration

`20261011102718_AddOrderFolderLinks` creates `work.folder_links` only: label, folder path, optional file name, sort order, checks, a non-unique `(order_id, sort_order)` index, and a restrict foreign key to `work.orders`. It seeds nothing. It was reviewed and applied with `LITHOGRAPH_MIGRATION_TARGET=Development`. The test database received it through the integration-test fixture. `Down` drops the table.

### W4 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director, employees, project, and orders were created only on `lithograph_beta_test`. The first capture used the same viewport sizes. The layout correction below replaced those screenshots. The Testing API and the port 5174 Vite server were stopped after each session. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | `20261011102718_AddOrderFolderLinks` applied to the development database only. `Up` creates `work.folder_links` and nothing else |
| `dotnet test` UnitTests | Passed — 154, 0 failed, 0 skipped |
| `dotnet test` IntegrationTests | Passed — 96, 0 failed, 0 skipped. Includes folder order, a UNC path stored apart from the file name, omitted folders left in place, stale 409, viewer 403 on update and candidates, editor candidates without `people.view_employees`, an inactive assignee kept, company-zone deadline unchanged when the profile clock changes, and finish/reopen/cancel keeping folders |
| Frontend | `npm run lint`, `npm test` (73 passed), and `npm run build` (`tsc -b` then Vite) succeeded again after the layout correction. The production build reports the existing chunk-size warning. The JS chunk is 691.33 kB (`dist/assets/index-mpY0bY--.js`). Backend tests were not repeated |
| Navigation | Passed. A gallery card and a list title opened `/orders/{id}`. The project row was a heading, not a link, in both views. Back restored `/?search=Reception&groupBy=status`, the search field, and Status grouping. List view stayed in the URL as `view=list` |
| Columns | Passed on the long order. At 1366×768 the three columns scrolled to 140, 80, and 40 while the header stayed at top 52 and the page stayed at 0. `scrollWidth` was 1366. At 1920×1080 the team and activity columns scrolled to 140 and 80, the header stayed at 52, and `scrollWidth` was 1920. The reserved financial column fit at that height, so its scroll stayed 0 |
| Deadline | Passed. The stored `2026-10-20T14:00:00Z` instant is 18:00 in Asia/Yerevan. The capture's time control showed 06:00 PM, the same value in the browser's clock format. Clearing the date cleared the time. Choosing a date with no time filled 18:00 |
| Draft and actions | Passed. A title change enabled Save and Discard and disabled Finish work and Cancel order. Escape closed the team selector and the folder editor and left the draft in place. Discard restored the title. A stale save stayed 409, kept the typed title, and offered Discard and reload. The Orders link still opens Stay / Leave |
| Folders | Copy targeted `\\SERVER\Orders\2026-0148\Spring\Artwork` and did not include `reception-cut.cdr`. The browser denied the clipboard, so the notice was "The folder path could not be copied. Explorer was not opened." |
| Development data preserved | Passed. Counts at the top of this section, taken again after the Development API restart. History is still 6 rows. `work.folder_links` is empty. No development order or employee was stored |

The layout correction was checked on a Testing API at `http://127.0.0.1:5181` and Vite at `http://127.0.0.1:5174`. Isolated orders on `lithograph_beta_test` supplied the typical order (four roles, two folder links, and a description) and a separate long order. Headless Chrome saved the four files below at the requested pixel sizes. Avatars measured 28 px. The owner list and the Artwork editor closed on Escape without clearing the unsaved title. Copy showed "The folder path could not be copied. Explorer was not opened." because the browser denied the clipboard; the path it targeted was the folder path, not the file name. The Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed and returned `lithograph_beta_test` to setup required and zero users. The Development API on port 5180 and the user's Vite server on port 5173 were left running. No development order or employee was stored.

Screenshots: `frontend/evidence/w4/order-details-1920x1080.png`, `frontend/evidence/w4/order-details-1366x768.png`, `frontend/evidence/w4/order-details-long-1920x1080.png`, and `frontend/evidence/w4/order-details-long-1366x768.png`.

### Limitations

The calculator, money workflows, New order, project details, and drag-and-drop were not built in W4. W5 later added images. W6 later added nested checklists. Q-23 stays open. The flame writes activity on Save, not on the click alone. An extra history entry from the leave guard can remain after Save. The native time field shows the company wall time in the browser's clock format; the field value is 18:00. Not production-ready.

## W3 — Orders grouping and independent column scrolling: complete

**W3 — Orders grouping and independent column scrolling: complete.** With In progress on, the Orders dashboard groups by Deadline or Status. Each gallery column has its own vertical scrollbar, and the mouse wheel scrolls the hovered column. The list stacks the same groups in one scrolling area. In progress off stays the ungrouped W2 gallery and list of orders. There is no drag-and-drop, New order control, price, or invented payment. W4 later links order titles to Order details. No example orders were written to the development database. This is not production-ready.

The precedence part of Q-08 and all of Q-35 are resolved in `docs/spec/03_DECISION_REGISTER.md` as A-ORD-14 through A-ORD-19. Drag-and-drop date targets in Q-08 stay open for W8. Q-10 and Q-11 stay open. P-27 stays a proposal.

`docs/beta-blueprint/06_DESIGN_REFERENCES.md` says the final full Orders dashboard screenshot is not in the verified package. There is no approved Orders dashboard image. The screen follows the written Orders rules. It does not copy another screen. The compact New order drawer and the simplified Order details screen stay rejected and were not built.

The development director was kept. W3 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The latest migration is still `20261011070357_AddWorkCore`. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Grouping

- In progress on shows Group by: Deadline (default) or Status. Switching modes keeps the search text, Assigned to me, and the page size, and returns to page 1. In progress off hides Group by. A `groupBy` value sent with In progress off is ignored. With In progress on, a value other than `deadline` or `status` is 400 "Group by must be deadline or status." Omitting `groupBy` while In progress is on means Deadline.
- Deadline columns, in order: Urgent, Past deadline, Today, Next 7 days, Later, No deadline (A-ORD-14, A-ORD-15). A finished standalone order that is not settled is placed first, only under No deadline, in the subsection "Work finished · Payment pending". Its stored deadline and urgency are not rewritten and do not put it in Urgent or Past deadline. An unfinished order goes to Urgent when it is urgent, including when it is also overdue or has no deadline. Otherwise it goes to No deadline, Past deadline (`now` later than the deadline instant; equality has not passed), Today (before the next local midnight), Next 7 days (tomorrow through the company-local date +7 inclusive), or Later.
- Status columns, in order: Needs clarification, Pricing, In production, On hold, Awaiting payment. There is no Fully completed column. Finished unsettled standalone orders are in Awaiting payment. A non-cancelled project whose settlement is not `settled` is a distinct Project card in Awaiting payment, including `unavailable` and `not_priced`, whether or not its child orders are finished (A-ORD-16). A settled project leaves that column even if a child is unfinished. Project children have no payment status. Cancelled orders and projects are absent from every active group.
- Deadline mode lists orders only. Eligible projects appear only in Status mode. Classification uses the company time zone and `TimeProvider`. The list reads `company.profile.time_zone` without taking the profile lock. Today, Past deadline, Next 7 days, and Later sort by deadline time ascending, then id ascending. Urgent orders with a deadline sort the same way, and urgent orders with no deadline follow them. No deadline lists unfinished orders first, newest first, then the payment-pending subsection, newest first. Status groups are newest first.
- Cards and list rows show A-ORD-17 settlement text: "Payment tracking unavailable", "Price not set", "Payment outstanding", "Settled". `not_applicable` shows nothing, which is the project-child case. The payment-pending subsection uses the same text. The API sends the settlement state code and no amount. The product reader still returns `unavailable` for standalone orders and projects and `not_applicable` for project children, so a live row cannot yet be `not_priced`, `outstanding`, or `settled`. Unit tests and the frontend tests cover those labels. `unavailable` and `not_priced` are not Paid and not Completed.
- Gallery headers stay fixed. Each column scrolls on its own. A wheel event over a column scrolls that column only. All six deadline columns stay on screen at 1366×768 and 1920×1080, with no horizontal page scrollbar. Body text stays 14px. Titles, client names, and status labels wrap at word boundaries. Reference numbers stay secondary and hide when a gallery card is narrower than 240px. An unfinished order whose deadline has passed shows the word Overdue with a warning mark, including when Urgent wins the group. Finished work does not. The urgent flame is unchanged. List mode is one table with one header and one vertical scrolling region, `data-scroll="page"`, and no image previews. Cards are articles, not links.

### Grouped pages

Authorization, search, and the active filters run before classification and before the page slice (A-ORD-18, A-ORD-19). PostgreSQL classifies the filtered rows, counts each group, and applies `LIMIT`/`OFFSET` per group. The application reads the aggregate totals and the current page only.

With In progress on, the response `items` list is empty, `groupBy` is set, and `groups` contains every column, including columns whose total is 0. Each group is sliced with the same `page` and `pageSize` (50 or 100). `group.total` is every match in that group. `group.items` is only the current page. The response `total` is the sum of the group totals. The page count follows the largest group total. A requested page past that last page comes back as the last page, and the screen follows it. The size control is labeled Items per group and says that 50 means up to 50 entries in each group. Ungrouped mode keeps the label Page size. A group with total 0 says No matches. A group with matches on another page says No items on this page. A column header says how many of that group's matches are on the page.

With In progress off, the response is the W2 page: `items` filled, `groupBy` null, `groups` null, sorted in SQL by `created_at` descending, then `id` descending. Projects are not added. A page past the end is returned as the last page.

Each entry is `recordType` (`order` or `project`) plus `id`. Assigned to me matches the order assignee for an order and the project assignee for a project. A caller with no linked employee gets empty groups, total 0, and `assignment` `unlinked`. Search of a project entry uses that project's title, reference number, and client name. `%`, `_`, and `\` are escaped. Status mode combines finished standalone orders and eligible projects in Awaiting payment before that group's `LIMIT`/`OFFSET`, so the page is one newest-first slice of both record types.

On a page-2 request for 55 past-deadline orders and 60 orders with no deadline, the captured commands against `work.orders` were one `COUNT(*)` grouped by the deadline `CASE`, plus two item statements with `ORDER BY`, `LIMIT`, and `OFFSET`. The response contained 15 entries. The totals stayed 55 and 60. Empty groups did not add an item query. The count statement still joins the related company, contact, project, and assignee tables, and it returns only the group key and the count.

While In progress is on and the document is visible, the page refetches when the tab regains focus, when visibility changes, and every 60 seconds. That refetch keeps the search, filters, page, and page size. Column scroll positions are kept on that refresh. In progress off does not poll.

### Migration

None.

### W3 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director and the screenshot orders were created only on `lithograph_beta_test`. Headless Chrome saved the six files below. `window-size` alone left the page at 1904×985, so the capture set the viewport to the requested size. The saved PNGs are 1920×1080 and 1366×768, and the pages are not tiled. The same check was repeated after the query and layout correction, with enough isolated orders for Past deadline to show 50 of 55. The wheel check moved Past deadline from scroll 0 to 120 and left Today and the page at 0, at both sizes. Scrolling No deadline reached Work finished · Payment pending. The deadline gallery had six column scrollers and no page scroller. The list had one page scroller, one table, no column scroller, and no images. The status gallery had five columns. The open project appeared in Awaiting payment while an unfinished child remained in production. The finished project child and the cancelled order were absent from both grouped modes. The finished standalone order stayed in "Work finished · Payment pending" with its original deadline and "Payment tracking unavailable", and it was not in Past deadline or Urgent. The Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | None. No `database update` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 149, IntegrationTests 95, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Deadline boundaries | Passed. Urgent plus overdue is only Urgent. Equality with the deadline is not overdue; one second later is Past deadline. Local midnight, the next midnight, local date +7, and local date +8 fall in Today, Next 7 days, or Later as specified. A finished unsettled standalone order stays in No deadline even when it is urgent and overdue |
| Settlement labels | Passed. `unavailable`, `not_priced`, and `outstanding` do not derive Completed. The status list body does not contain paid, completed, or an amount. Frontend tests cover all five A-ORD-17 phrases and no payment line on a project child |
| Projects | Passed. An open project with an unfinished child is in Awaiting payment in Status mode and is absent from Deadline mode. A finished child is absent from the active groups. A cancelled project is absent |
| Search, pages, and assignment | Passed. Classification runs before the slice: one order due today plus 50 newer orders with no deadline reports Today total 1 on page 1, not an empty Today column. A no-deadline group of 120 shows 50, then 50, then 20. A past-deadline group of 55 and a no-deadline group of 60 return 5 and 10 entries on page 2, and page 9 comes back as page 2. Assigned to me returns the order assigned to the caller and, in Status mode, the project assigned to the caller. It does not return an order the caller only owns, a child assigned to someone else, or a cancelled project. Searching the project title returns the project. Searching the shared client returns the project and its child |
| In progress off | Passed. Group by is hidden. `groupBy=deadline` with In progress off stays one ungrouped order page and includes cancelled and finished rows |
| Frontend | `npm run lint`, `npm run typecheck`, `npm test` (62 passed), and `npm run build` succeeded. The production build reports the existing chunk-size warning. The JS chunk is 659.99 kB (`dist/assets/index-CXUzztfP.js`) |
| Browser layout | Passed at 1920×1080 and 1366×768. Six deadline columns and five status columns fit without horizontal page scrolling. Wheel input moved only Past deadline (0 to 120) and left Today and the page at 0. Scrolling the No deadline column reached Work finished · Payment pending. The list has one table, one scrolling area, aligned column edges, and the full word Standalone. Unfinished passed deadlines show Overdue. The finished poster does not |
| Development data preserved | Passed. Counts at the top of this section, taken again after the Development API restart. History is still 6 rows. No development order was stored |

Screenshots: `frontend/evidence/w3/deadline-gallery-1920x1080.png`, `status-gallery-1920x1080.png`, `grouped-list-1920x1080.png`, `deadline-gallery-1366x768.png`, `status-gallery-1366x768.png`, and `grouped-list-1366x768.png`.

### Limitations

Q-10 and Q-11 stay open. Q-08 drag-and-drop date targets stay open and are required before W8. W4 later added Order details. There is no drag-and-drop, New order control, image, checklist, price, or payment in this slice. W3 cards were not links; W4 links order titles. The product settlement reader returns only `unavailable` and `not_applicable`, so a live dashboard cannot yet show "Price not set", "Payment outstanding", or "Settled", and a settled project cannot yet leave Awaiting payment. That constant is folded into the group `CASE`. A later per-record settlement reader has to supply the state in the query. Counting still scans the matching rows in PostgreSQL; it does not send those rows to the application. No timing comparison was measured. Not production-ready.

## W2 — Orders dashboard: complete

**W2 — Orders dashboard: complete.** Orders is the signed-in landing page. It has a compact toolbar, a gallery of order cards, a list, search, In progress and Assigned to me filters, and server-side pages of 50 or 100. W3 later adds grouping. There is no drag-and-drop, price, New order control, or order-details screen. No example orders were written to the development database. This is not production-ready.

`docs/beta-blueprint/06_DESIGN_REFERENCES.md` says the final full Orders dashboard screenshot is not in the verified package. There is no approved Orders dashboard image. The screen follows the written Orders rules. It does not copy another screen. The compact New order drawer and the simplified Order details screen stay rejected and were not built.

The development director was kept. W2 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged from W1: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 work rows, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Project finish

A project cannot be marked work-finished while it has an unfinished, non-cancelled child. That finish is 400 on `projectId`: "Finish the open orders in this project before finishing the project." A project with no children can be finished. A project whose every non-cancelled child is finished, and which has no cancelled child, can be finished. Finishing the last child does not finish the project by itself.

Q-10 stays open. A project that has any cancelled child cannot be finished. The response is 400 on `projectId`: "This project has cancelled orders. Finishing it waits until cancelled-order completion is decided." Cancelled children are not treated as done, and they are not given a completion rule. Cancelling a child of a finished, non-cancelled project is 400 on `orderId`: "Reopen the project before cancelling an order. Cancelled orders do not yet decide whether a finished project stays finished." Cancelling a child of an open or cancelled project is unchanged. Cancelling a project still does not cascade and does not invent a refund.

Adding an unfinished order to a finished, non-cancelled project is allowed. The command takes the reference lock, then the project lock, reloads the project, clears `work_finished_at`, and records activity `reopened` with "Returned the project to open work because an unfinished order was added." That reopen and the order insert commit together. A cancelled project is still rejected with "Choose an open project." A rolled-back create commits neither the number nor the reopen. Reopening a finished child of a finished project also clears the project finished timestamp and records "Returned the project to open work because an order was reopened."

### Dashboard

- The toolbar is search, In progress (on by default), Assigned to me (off by default), Gallery/List, and page size 50 or 100. Gallery is the default. Switching views keeps the search, both filters, the page, and the page size, and does not send another request. Changing search, either filter, or page size returns to page 1.
- Gallery cards show the title, client, derived status, deadline, an Urgent mark when the order is urgent, the reference number in secondary text, and only the assignee avatar. There is no team list and no job title. The image area says "No image yet". It is not a picture and not a link. Cards do not open order details.
- The list has no images. Columns are title and reference, client, status, deadline, assignee name, and project context. A standalone order says Standalone. A project child shows the project title and project reference.
- There is no New order button. Actions whose screens are not built are absent, not disabled controls that look clickable.
- A caller without `work.view_work` sees "You do not have permission to view orders." Loading, error, and empty states reuse the shared components. Assigned to me with no linked employee keeps the toolbar and says "Assigned to me needs an employee link."

### List API

`GET /api/work/orders` requires `work.view_work`. `GET /api/work/orders/{id}` is unchanged. Anonymous calls are 401. A caller without `work.view_work` is 403.

Query parameters are `search`, `inProgress` (omitted means true), `assignedToMe` (omitted means false), `page` (default 1; less than 1 is 400), and `pageSize` (default 50; only 50 or 100, otherwise 400). Search matches the order title, the reference number, and the client name, including rows beyond the current page. `%`, `_`, and `\` are escaped. The client name of a project child is the project's customer. The response total is the matching count. Sort is `created_at` descending, then `id` descending, for both filter modes until W3 adds grouping.

In progress excludes cancelled orders and fully completed orders. A finished project child leaves the active list regardless of payment. A finished standalone order whose settlement is `unavailable` stays visible as `awaiting_payment` and is not Paid or Completed. The current settlement reader never returns `settled`, so every finished standalone stays in that list. When a later finance reader returns `settled` for standalone orders, this query has to change with it. In progress off returns every order, ungrouped, newest first, including cancelled and finished rows.

Assigned to me matches only the team row whose role is assignee and whose employee is the caller's linked employee. Owner, participant, and observer do not match. When the caller has no `people.employees` row, the response is an empty page, total 0, and `assignment` `unlinked`. It does not return every order.

Each item is `id`, `referenceNumber`, `title`, `clientName`, `derivedStatus`, `deadline`, `isUrgent`, `assignee` (`initials`, `avatarColor`, `fullName`, or null), `projectTitle`, and `projectReferenceNumber`. The list does not send price, cost, payment, settlement, the team, activity, description, quantity, or a cancellation reason. A caller who can see selling prices still receives no price, because pricing is not built.

### Migration

None.

### W2 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director and the screenshot orders, including Armenian names and long titles, were created only on `lithograph_beta_test`. Headless Chrome then saved `frontend/evidence/w2/gallery-1920x1080.png`, `list-1920x1080.png`, `gallery-1366x768.png`, and `list-1366x768.png` at those pixel sizes. In the browser, search for Գոհար reduced seven in-progress orders to two and the list kept that search; Assigned to me with no linked employee showed the explanatory empty state; In progress off showed all nine orders, including the cancelled flyer and the finished project child. The Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | None. No `database update` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 116, IntegrationTests 92, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Project finish and reopen | Passed. An open child blocks project finish. A cancelled child blocks project finish and does not decide the rule. Adding an unfinished child, or reopening a finished child, clears the project finished timestamp and records activity in the same command. Cancelling a child of a finished project is rejected |
| Search beyond the page | Passed. 120 matching orders return three pages at size 50. The last title is on page 3. Searching that title returns total 1. Page size 100 returns 100 of the 120. Sort is stable |
| Active and all filters | Passed. In progress hides a cancelled order and a finished project child, and keeps a finished standalone order as `awaiting_payment`. In progress off includes the cancelled and finished rows, newest first |
| Assigned to me | Passed. The filter matches the assignee only. An owner who is not the assignee is excluded. No linked employee returns total 0 and `assignment` `unlinked` |
| Anonymous and unauthorized | Passed. Anonymous `GET /api/work/orders` is 401. A caller without `work.view_work` is 403. The list body has no price, settlement, team, or activity fields |
| Frontend | `npm run typecheck`, `npm run lint`, `npm test` (57 passed), and `npm run build` succeeded. The production build reports the existing chunk-size warning |
| Development data preserved | Passed. Counts at the top of this section, taken again after the Development API restart. History is still 6 rows. No development order was stored |

### Limitations

At the close of W2, Q-10, Q-11, and Q-35 were open, and W3 was blocked on Q-08 and Q-35. W3 later resolves the precedence part of Q-08 and all of Q-35. There is no drag-and-drop, price, payment, image, checklist, New order screen, or order-details screen in W2. Cards do not navigate. The in-progress query treats every finished standalone order as not settled until the settlement reader can return `settled`. Not production-ready.

## W1 — Work core model and API: complete

**W1 — Work core model and API: complete.** Orders and projects can be created, read, updated, finished, reopened, and cancelled through the API. Reference numbers are `ORD-YYYY-NNNNNN` and `PRJ-YYYY-NNNNNN`. W2 later adds the dashboard. There is still no New order screen, calculator, payment, image, or checklist. No example orders or projects were written to the development database. This is not production-ready.

The development director was kept. Startup catalog sync added the seven work permissions to the Director role and appended one `role.catalog_synchronized` row. After the Development API restart: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 1 system role, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. The newest summary lists `work.cancel_work`, `work.create_work`, `work.edit_work`, `work.finish_work`, `work.manage_order_types`, `work.reopen_work`, and `work.view_work`. `work.order_types`, `work.projects`, `work.orders`, `work.team_assignments`, `work.activity`, and `work.reference_counters` are empty. `partners.companies`, `partners.contacts`, and `platform.idempotency_records` are still empty. `company.profile` is still one row: Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running. No frontend files changed, so the frontend was not rebuilt.

### Decisions recorded

Q-09, Q-13, Q-27, and Q-28 are resolved in `docs/spec/03_DECISION_REGISTER.md`.

- A-CMP-07 (Q-09). Finished is an explicit action. A standalone order is Completed only when work is finished and payment is settled. A project child finishes independently of payment. Reopening requires a reason and preserves payment history. Reopening an order sets the stored work state to In production. A project does not store the four production states: reopening clears `work_finished_at`, and the activity text records the return to In production. There is no editable Paid checkbox.
- A-PRJ-04 (Q-13). A new project order copies Owner, Assignee, Participants, and Observers when its team is omitted. An authorized user may then edit that order's team. Later project-team edits do not overwrite it.
- A-GEN-13 (Q-27). No automatic import of previous-version business data. A future import needs its own reviewed plan. Data already in the beta stays.
- A-NUM-01 and A-NUM-02 (Q-28). Separate yearly order and project sequences start at `000001`. The year is the operating company's time zone. A committed number is immutable, unique, and never reused. Gaps are allowed. Identifiers stay secondary. No visible partner number is required.

Q-10, Q-11, and Q-35 stay open. P-27 stays a proposal. The seven-day idempotency expiry now also covers work creation. It is still not a default for financial postings.

### Behavior

- Order types have a name (1–80), an active flag, and a concurrency token. `calculator_template_id` is stored only so the column exists, and a check constraint keeps it null. Sending a template id is 400 "Calculator binding is not available yet." Names are not unique. An inactive type cannot be chosen for a new order or switched to. An order may keep a type that later becomes inactive. There is no delete.
- A project stores one customer party (company or contact, exactly one), an optional representative contact, title, description, deadline, urgency, team, finished and cancelled timestamps, a cancellation reason, and a concurrency token. It does not store the four production states. While it is not finished or cancelled, the derived status is `open`.
- An order is standalone or a project child. It stores title, description, quantity (1 through 1,000,000), order type, one work state (`needs_clarification`, `pricing`, `in_production`, `on_hold`), deadline, urgency, finished and cancelled data, and a concurrency token. A standalone order stores exactly one customer party, and that party must be an active client at create. A project child stores no customer columns. `GET` derives the client from the project. A representative is null when the customer is a contact. When the customer is a company, a newly chosen representative must be an active contact of that company and does not need a personal Client role. One already stored may stay after that contact becomes inactive or moves to another company. W7 does not rewrite that stored selection.
- Titles are 1–200 characters. Descriptions are optional, at most 4000. Reasons are 1–500. Control characters are rejected. The API stores the deadline instant it is given. It does not fill in the company 18:00 default; that default belongs to a later screen.
- Finish, reopen, and cancel are separate authorized operations. Finish does not require a reason. It sets `work_finished_at` and leaves the order's last work state in place. Reopen and cancel require a reason. Reopen of an order clears the finished timestamp and sets the work state to `in_production`. Reopen of a project clears the finished timestamp only. Cancel sets `cancelled_at` and the reason. It does not clear a finished timestamp, does not cascade to child orders, and does not invent a refund. Cancelled work cannot be finished or reopened. Updates are rejected while work is finished or cancelled ("Reopen this work before editing it."). Creating an order on a cancelled project is rejected ("Choose an open project."). W2 changes the finished-project case: an unfinished child reopens that project in the same command, and a project cannot be finished while an unfinished or cancelled child remains.
- Settlement is read through `ISettlementStateReader`. The W1 reader returns `unavailable` for standalone orders and projects, and `not_applicable` for project children. Derived status is computed on read. Cancelled wins. A finished child, and any finished work whose settlement is `not_applicable`, is `finished`. Finished work with `unavailable` or `outstanding` is `awaiting_payment`. `completed` requires finished work and `settled`, which this reader never returns. `unavailable` is not paid and is not Completed. Finish does not write settlement.
- A team has at most one Owner and one Assignee. Participants and Observers may list several employees. The same employee cannot be stored twice in one role. The same person may hold two different roles. New assignments must be active employees. An employee who later becomes inactive stays on an existing assignment. A project order whose team is omitted copies the project's current team, skipping employees who are no longer active, in the same transaction as the order. An explicit team, including an empty array, is stored as sent and is not a copy. A standalone order with an omitted team is empty. Replacing a changed team deletes the old rows before inserting the new ones. A later project-team edit does not rewrite child teams.
- Client, standalone/project kind, and project id cannot be changed on update, even when the body repeats the stored values as a change of a different party. The response is 400 "The client and the standalone or project relationship cannot be changed here." Omitting them, or sending the same customer, kind, and project, is allowed. This is stricter than P-14: financial history is not stored yet, and a move would relocate activity. Reassignment waits for Q-11.
- Reference allocation runs inside the command transaction, after an advisory lock for that kind and year. The year comes from `company.profile.time_zone`, read in that transaction and not written. The profile is ensured in its own command before the work command, because that ensure starts its own transaction. The first committed number in a year is `000001`. A rolled-back transaction does not commit the number, so that value can be used by a later successful command. A committed number is never reused. `2026-12-31T19:59:00Z` is still 2026 in Asia/Yerevan. `2026-12-31T20:00:00Z` and `21:00:00Z` are 2027.
- Create requires an `Idempotency-Key` UUID. Commands are `work.create_project` and `work.create_order`, command class `other`, with the same seven-day lifetime as partner creation. The same key and payload replay the one record and do not allocate another committed number. The same key with a different payload is 422 `IDEMPOTENCY_KEY_REUSED`. A missing key is 400. A failed create does not consume the key or a number. After seven days, reusing the key can create another record and a new number. Replay checks the create permission again. A lock timeout during the claim is 409 `IDEMPOTENCY_IN_PROGRESS`.
- Version starts at 1. A stale update is 409 `CONCURRENCY_CONFLICT` and does not overwrite, including when the rest of the body matches. An equal update does not bump the version or write activity. Activity rows record the actor, exactly one of project or order, the time, and an action (`created`, `updated`, `finished`, `reopened`, `cancelled`) with a summary of at most 500 characters.

### API

W1 has no list or search of orders or projects. W2 adds `GET /api/work/orders`. Anonymous calls are 401. A caller without the action permission is 403. State-changing calls use the existing CSRF check.

| Method and path | Permission |
|---|---|
| `GET /api/work/order-types` | `work.view_work` |
| `POST /api/work/order-types` | `work.manage_order_types` |
| `PUT /api/work/order-types/{id}` | `work.manage_order_types` |
| `POST /api/work/projects` | `work.create_work` and `Idempotency-Key` |
| `GET /api/work/projects/{id}` | `work.view_work` |
| `PUT /api/work/projects/{id}` | `work.edit_work` |
| `POST /api/work/projects/{id}/finish` | `work.finish_work` |
| `POST /api/work/projects/{id}/reopen` | `work.reopen_work` |
| `POST /api/work/projects/{id}/cancel` | `work.cancel_work` |
| `POST /api/work/orders` | `work.create_work` and `Idempotency-Key` |
| `GET /api/work/orders/{id}` | `work.view_work` |
| `PUT /api/work/orders/{id}` | `work.edit_work` |
| `POST /api/work/orders/{id}/finish` | `work.finish_work` |
| `POST /api/work/orders/{id}/reopen` | `work.reopen_work` |
| `POST /api/work/orders/{id}/cancel` | `work.cancel_work` |

### Migration

`20261011070357_AddWorkCore` creates schema `work` and the tables `order_types`, `projects`, `orders`, `team_assignments`, `activity`, and `reference_counters`. It adds checks, unique reference numbers, one filtered unique index so a target has at most one owner and one assignee, and unique team membership per role. Cross-module foreign keys use `ON DELETE RESTRICT` and have no navigations. `Down` drops only the work tables. There is no `INSERT` of an order, project, or order type. The script was reviewed before `database update` and applied to `lithograph_beta_dev`. The test database receives it through the test fixture's `MigrateAsync`. No `EnsureDeleted` and no startup migration.

### W1 checks

No frontend files changed. `npm` was not run. Browser checks were not required.

| Check | Result |
|---|---|
| Migration `20261011070357_AddWorkCore` | Reviewed before apply. Creates the six `work` tables, checks, indexes, and restrict foreign keys above. No work seed. Applied to `lithograph_beta_dev`. The development history's latest migration is `20261011070357_AddWorkCore` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 109, IntegrationTests 89, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Project child client and team copy | Passed. The child stores no customer columns and `GET` returns the project's client. An omitted team copies the project team in the same transaction. A later project-team edit leaves the child team unchanged |
| Invalid teams | Passed. A second owner, a duplicate participant, and an inactive employee on a new assignment are rejected |
| Lifecycle and settlement | Passed. Finish, reopen, and cancel keep history. A finished standalone order with `unavailable` settlement is `awaiting_payment`, never `completed`. A finished project child is `finished` |
| Stale updates and relationships | Passed. A stale version is 409 and the stored title is unchanged. Client and standalone/project changes are 400 |
| Concurrent numbers | Passed. Eight parallel creates produce eight distinct `ORD-YYYY-NNNNNN` values and one counter at 8 |
| Year boundary | Passed with a controlled clock. Asia/Yerevan at `2026-12-31T19:00:00Z` is 2026. `2026-12-31T21:00:00Z` is 2027. After the profile time zone is UTC, the same instant is 2026 and the 2026 sequences continue at `000002` |
| Idempotent create | Passed. A failed create consumes neither the key nor a number. The same key and payload return one order and one committed number. A different payload for that key is 422 |
| Anonymous and unauthorized | Passed. Anonymous read is 401 and anonymous create is 401. A view-only caller cannot create or manage order types. Create cannot finish. Edit cannot cancel |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed after the suite. `lithograph_beta_test` was returned to setup required and zero users |
| Development data preserved | Passed. Counts at the top of this section. No development order or project was stored |
| Frontend | Not rebuilt. No frontend file changed |

The shared test host still allows 100 logins per permit window. That window is 1 second on the shared host only, because the suite now logs in more than 100 times inside 60 seconds. The dedicated login-limit test still uses its own host, permit 2, and the 60-second window. The product setting is unchanged.

### Limitations

Q-10, Q-11, and Q-35 stay open. Cancelling a project does not change its children or a receivable. Client and standalone/project relationship edits are rejected entirely in this slice. W1 has no dashboard. W2 adds the order list and the Orders screen, and still has no calculator, price, payment, image, checklist, or folder link. The API does not apply the company 18:00 deadline default. A work idempotency key can create another record after seven days, and that later record gets a new number. The earlier committed number is not reused. Expired rows are not swept. `unavailable` settlement is not payment tracking. The F6 crash case is unchanged: a file left in the store with no metadata row is not found by pending-row cleanup. Not production-ready.

## P2 — Quick client creation: complete

**P2 — Quick client creation: complete.** A reusable New client dialog creates an active Client, either a company or one standalone individual, and returns that customer party to the caller. A company can include one representative, saved in the same transaction and not given a personal Client role. Likely matches are a warning: the user selects an eligible existing client or explicitly confirms a separate record. Nothing is merged, and Client is not added to an existing supplier. No migration was added. Orders, partner history (P3), balances, and finance were not started. This is not production-ready.

The development director was kept. P2 adds no permissions, so catalog synchronization does not write a new access-history row: a row is written only when the Director role gains a permission. Startup still logs "Access catalog synchronized." The Development API was started again with `dotnet run --project src/Lithograph.Api --launch-profile http`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running. `D:\LithographBetaFiles\dev` was not used for the browser checks.

### Behavior

- The dialog is the central modal from reference 17 only (A-NEW-04). The background order editor in that image is not implemented. There is no New order screen and no production navigation item. The caller is a development-only section on the existing component gallery (`/dev/components` when `import.meta.env.DEV`). It holds a draft title and a draft note and says it is not an order screen.
- Company or Individual. A company requires a company name. An individual requires the person's name and creates one client contact with no company. Phone and email are optional and use the P1 email rule: blank stores null, and `desk` is "Enter a valid email address." The new party is Client, not Supplier, and active. There is no documented stage default, so stage starts unselected and must be Potential or Established. The API does not infer Established. The representative, when present, uses that same chosen stage. The representative name is one field (1–200). There is no first/last name, address, tax, notes, or "More details" accordion, and no migration.
- An optional representative is a linked contact on that company, saved in the same command transaction. The representative is not given a personal Client role (A-PTN-03). A representative phone or email without a name is 400 "Enter the representative's name." An individual with a representative name is 400 "An individual is one contact, not a company with a representative."
- `POST /api/partners/quick-clients` requires both `partners.view_partners` and `partners.create_partners`. A view-only or create-only caller is 403, and the body does not include hidden partner names. Anonymous is 401. Success is 201 `{ party: { kind, id, name, isActive } }` with `Location` `/api/partners/companies/{id}` or `/api/partners/contacts/{id}`. The party is the customer: the company, or the individual contact. The representative is not the returned party. W7 later adds `representative` to that result when the same command created one. Replay returns that same contact. A company created without a representative still returns null, including when someone adds a representative later.
- Duplicate search uses the P1 `ILIKE` substring match on the entered name and on any phone or email supplied, including the representative fields, for companies and contacts. `%`, `_`, and `\` are escaped. Armenian text uses that same search. The result is at most 20 matches, ordered by matched name, match kind, and party id; a 21st match sets `truncated`. A longer typed name does not match a shorter stored name unless a phone or email overlaps. Each match says whether it is a company, a representative, an individual, or another linked contact, with role, active state, stage, and contact details. Selectable matches are active clients only. A representative match selects the company when that company is an active client. Inactive clients are shown as "Inactive. This client cannot be selected for new work." A supplier-only match says "No client role. Creating a separate record does not add Client to this partner." Selecting a match does not write and does not add Client. Confirming a separate record creates a new client and leaves the existing row unchanged.
- The warning is 409 `DUPLICATE_CONFIRMATION_REQUIRED` and does not claim the idempotency key. The command is `partners.quick_create_client`, command class `other`, with the same seven-day partner-creation lifetime as P1. P-27 stays a proposal. That expiry is not a default for financial postings. The confirmed create uses the same `Idempotency-Key`. A retry of that same payload replays the customer party. A different confirmed payload for a committed key is 422 `IDEMPOTENCY_KEY_REUSED`; the dialog mints a new key and asks the user to submit again. It does not auto-resubmit. An unconfirmed payload that does not match the committed fingerprint, and that still has matches, returns the warning instead of 422 so the existing client can be selected. A lock timeout during the claim is 409 `IDEMPOTENCY_IN_PROGRESS`. Replay checks both permissions again. An injected failure after the partner flush rolls back the company, the representative, and the idempotency claim.
- `GET /api/partners/client-selection` without `eligible` is unchanged from P1, including inactive clients. `eligible=new` returns active clients only. `eligible=inactive` returns inactive clients only. Any other value is 400. The gallery selector searches `eligible=new`. "Show inactive clients" lists them as text with no select button. The caller ignores a party that is not active. P1 company and contact filters, search, and pagination are unchanged, including the contact company filter that includes inactive companies.
- Cancel, a validation failure, and Create & select leave the caller's draft title and draft note as they were. Each time New client is opened, the dialog mounts with a new idempotency key. Confirming a separate record keeps that key. A second click while a save is in progress does not send a second create.

### Migration

None. The P1 `partners` and `platform` tables are sufficient.

### P2 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. Files for that API stayed under the system temporary directory. The test database was returned to setup required before the browser session, and the director account was created there. The example company Gallery Press and its representative were created through the gallery on that test API, not on the development database. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then returned `lithograph_beta_test` to setup required and zero users. The Testing API and the port 5174 Vite server were stopped. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | None. No `database update` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 94, IntegrationTests 81, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Company plus representative | Passed. One active client company and one linked representative contact. The contact is not a client and not a supplier. Both use the chosen stage. An individual is one client contact and no company |
| Injected failure | Passed. The failure after the partner flush rolls back the company, the representative, and the idempotency row. The response is the generic 500 and does not include the injected message |
| Retry and concurrency | Passed. The same key and payload, including a replay after the created row would match itself, returns the one party. Two concurrent requests with one key create one company. A different confirmed payload for that key is 422 `IDEMPOTENCY_KEY_REUSED` |
| Duplicate warning | Passed. A similar name returns 409 `DUPLICATE_CONFIRMATION_REQUIRED` with at most 20 matches and `truncated` when more exist. Selecting an eligible client does not write. Confirming a separate record creates a new client and does not add Client to a supplier-only or inactive match. Armenian text is matched by the same substring search |
| Permissions and existing filters | Passed. Anonymous quick create is 401. View-only and create-only are 403, and the forbidden body does not contain the hidden name. Omitting `eligible` still returns inactive clients. `eligible=new` does not. Company and contact list filters are unchanged |
| Stage is explicit | Passed. A missing stage is rejected. The cleaner does not substitute Established |
| `npm.cmd run lint` | Passed (0 warnings), including after the stage label fix |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0), including after the stage label fix |
| `npm.cmd test` | Passed — 54 tests, 9 files. The gallery caller keeps the draft on Cancel, on validation failure, and on Create & select; the duplicate list distinguishes a representative, an inactive client, and a supplier-only company; an individual rotates the key after `IDEMPOTENCY_KEY_REUSED`; a second click during a save sends one create; inactive clients have no select button |
| `npm.cmd run build` | Passed. The JS chunk is 636.27 kB (`dist/assets/index-DcR-gUyy.js`). The size warning was already present. The production bundle has no Component gallery route |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed after the browser session. `lithograph_beta_test` was returned to setup required and zero users |
| Browser: Cancel and validation | Passed on the test database. Opening New client and cancelling left Draft title "Brochure cover" and Draft note "Keep the Friday deadline", with no client selected. Submitting an empty company showed "Enter the company name." and left those drafts |
| Browser: Create & select | Passed on the test database. Creating Gallery Press with representative Nareh Avagyan and stage Potential closed the dialog, showed "Selected client: Gallery Press (Company)", and left both draft fields. The company is an active client. The representative is linked, active, Potential, and not a client |
| Screenshots | `frontend/evidence/p2/company-1920x1080.png`, `company-1366x768.png`, `individual-1920x1080.png`, and `individual-1366x768.png`. Headless Chrome at those viewports. Company mode shows the optional representative. Individual mode says it creates one client contact. Stage starts at Choose |

### Limitations

At the close of P2, Q-28 was still open. W1 later records order and project numbers in A-NUM-01…02 and still requires no partner display number. There is no order history, balance, or permanent delete in P2. The gallery caller writes a real partner on whichever API it is pointed at; the browser checks used the test database. Duplicate search is a bounded substring match, not a reverse match of a longer typed name against a shorter stored name. Expired idempotency rows are not deleted by the replay check; the runner deletes an expired partner-creation row when that same key is retried. W1 later uses the same seven-day lifetime for work creation. The F6 crash case is unchanged: a file left in the store with no metadata row is not found by pending-row cleanup, and no reconciliation procedure was added. Not production-ready.

## P1 — Business partners core: complete

**P1 — Business partners core: complete.** Business partners has two tabs, Companies and Contacts. Each has search, role, stage, and active-state filters, server-side pages, and a compact create/edit panel. The signed-in shell still uses the saved company branding. No business partners were seeded. Order history (P3), Orders, balances, and finance were not started in P1. Quick client creation is the current slice above.

The development director was kept. After the Development API restart and catalog sync: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 1 system role, 24 permissions, and 5 access-history rows, all `role.catalog_synchronized`. The four new enforced permissions are `partners.view_partners`, `partners.create_partners`, `partners.edit_partners`, and `partners.deactivate_partners`, and the system Director role has them. `partners.companies`, `partners.contacts`, and `platform.idempotency_records` are empty. `company.profile` is still one row: Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. Catalog sync updates permission rows and the Director role's assignments. It does not write `access.users` or `access.sessions`. `GET /health/live` and `GET /health/ready` returned 200. `D:\LithographBetaFiles\dev` exists and is empty.

### Behavior

- Companies and contacts are separate records. A contact can stand alone or link to one company. Marking a representative requires that company, and clearing the company clears the representative flag. A representative is not a personal client unless that contact is also marked Client. Company roles are not copied onto its contacts. Deactivating a company changes only that company's active flag. Linked contacts stay linked and keep their own active flag. There is no permanent delete. Names are not unique.
- Client and Supplier are independent, so a record can have either, both, or neither. Stage is `potential` or `established` and is separate from roles. Active is separate from stage and roles. A supplier-only record is absent from client selection. Client selection includes clients that are also suppliers, and inactive clients, at either stage.
- The stored fields are the name, optional phone, and optional email, plus roles, stage, active, and, for a contact, the company link and representative flag. The name is required, 1–200 characters after trim, and may be Armenian. Control characters are rejected. Phone is at most 80 characters and email at most 200. A blank email is stored as null. A nonempty email must contain one `@` and a domain with a dot; `desk` is rejected with "Enter a valid email address." A rejected save leaves the existing address and the other fields as they were. A blank phone is stored as null. There are no tax, banking, accounting, or notes fields.
- Lists return `{ items, page, pageSize, total }`. Page starts at 1. Page size defaults to 50 and cannot exceed 100. Sort is name, then id. Role is `all`, `client`, or `supplier`; a record with both roles appears in each. Stage is `all`, `potential`, or `established`. Active is `active` (the screen default), `inactive`, or `all`. A contact list can filter by one company or by independent contacts, and sending both is 400. Search matches name, phone, and email. A company search also matches linked contact names, and a contact search also matches the company name. `%`, `_`, and `\` are escaped.
- The company table shows Company, Relationship roles, Stage, Main contact, Phone, and Email. Main contact is the representative with the lowest name, then id. It is display only, and more than one representative is allowed. The contact table shows Contact, Company, Relationship roles, Stage, Phone, and Email. The contact subtitle says the roles describe that contact's own relationship. Ids are not shown in the tables. Sort is Name A–Z only. The contact company filter searches companies on the server, including inactive ones, and loads further pages with Load more. An inactive company is labeled "(inactive)".
- The edit panel has an outlined Cancel beside Save. Cancel closes the panel without saving, and opening the record again shows the stored values. The contact editor searches active companies for a new link, again with Load more. The company already linked to that contact stays in the field even when it is inactive or outside the loaded page, and Save keeps that link. An inactive current company is labeled "(inactive)" and is not offered as one of the active choices. A contact response includes `companyIsActive` for that linked company.
- `GET /api/partners/client-selection` requires `partners.view_partners`. Each item is `kind` (`company` or `contact`), `id`, `name`, and `isActive`. The response is `{ items, page, pageSize, total }`. Page size defaults to 50 and cannot exceed 100. Search matches the name. Eligibility is unchanged: clients only, including client-and-supplier and inactive clients, at either stage. Supplier-only and neither-role records are absent. There is no order picker and no order-history panel.
- Create requires `partners.create_partners` and can set the initial roles and active flag. Changing the name, phone, email, roles, stage, company link, or representative flag requires `partners.edit_partners`. Changing active requires `partners.deactivate_partners`. An unchanged field does not require that permission. Reads require `partners.view_partners`. Anonymous calls are 401. Updates send `version`. A stale version is 409 `CONCURRENCY_CONFLICT` ("This record was changed by someone else. Reload and try again."), including when the rest of the body matches. Version starts at 1.

### Identity

Ids are stable GUIDs and are hidden from the tables. This slice stores no partner display number. Order and project numbering was later decided in W1 (A-NUM-01…02). No visible partner number was required. `CustomerParty` is a value type, `company` or `contact`, so a later order can name the customer separately from a representative contact. No order history, balances, or financial summaries were built.

### Idempotency

P-27 stays a proposal. This slice implements that design for partner creation and does not mark the proposal approved.

`POST /api/partners/companies` and `POST /api/partners/contacts` require an `Idempotency-Key` header that is a UUID. A missing or invalid key is 400. The key is scoped to the signed-in user and the command (`partners.create_company` or `partners.create_contact`). The fingerprint is the SHA-256 hex of the bound command. String content is hashed exactly, including spaces, and the stored name is trimmed only after the claim. The same key and the same payload create one record, and a later call returns that record. The same key with a different payload is 422 `IDEMPOTENCY_KEY_REUSED`. The claim is `INSERT … ON CONFLICT DO NOTHING RETURNING` inside the command transaction. When another request already owns the committed key, this request rolls back and reads the row in a new query. A lock timeout while that claim waits is 409 `IDEMPOTENCY_IN_PROGRESS` ("This request is still being saved. Try again."). Replay checks `partners.create_partners` again and rebuilds the response from the current row. Another user's key is not visible. In this slice the seven-day expiry applies to partner creation. W1 later uses it for work creation as well. A partner-creation key expires after 7 days, and only when that same key is retried: the expired row is deleted in its own transaction, then the key can create another record. There is no sweeper. That expiry is not a default for financial postings. Their duplicate protection has to stay for the life of the posting, and this slice does not build it. Updates use `version` and do not take an idempotency key. The create panel keeps one key for that open panel, including a retry, and a newly opened panel gets a new key.

### Migration

`20261011021034_AddBusinessPartners` creates schemas `partners` and `platform` if needed. `partners.companies` has id, name, phone, email, is_client, is_supplier, stage, is_active, version, created_at, and updated_at. Checks limit the name, phone, and email lengths, require stage `potential` or `established`, and require version above 0. Index `partners_companies_name_id_idx`. There is no unique name. `partners.contacts` has the same communication, role, stage, active, and version columns, plus `company_id` and `is_representative`. A representative must have a company. Foreign key `partners_contacts_company_id_fkey` references `partners.companies` with `ON DELETE RESTRICT`. Indexes `partners_contacts_name_id_idx` and `partners_contacts_company_id_idx`. `platform.idempotency_records` stores the actor, command type, key, 64-character fingerprint, command class, resource type and id, status code, created time, and optional expiry. The actor foreign key `idempotency_records_actor_user_id_fkey` references `access.users` with `ON DELETE RESTRICT`. Unique index `idempotency_records_scope_uq` is (actor, command type, key). A financial row must not expire, and any other row must. There is no partner `INSERT`. The only data `INSERT` is the EF migrations-history row. The script was reviewed before `database update` and applied to `lithograph_beta_dev` and `lithograph_beta_test`. No `EnsureDeleted` and no startup migration.

### P1 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. Files for that API stayed under the system temporary directory. Example companies and contacts were created through that API after the test database had been returned to setup required. They were not written to the development database. The user's Vite server on port 5173 was left running. The Testing API and the port 5174 Vite server were then stopped. `dotnet test Lithograph.slnx` ran after that, and `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then returned `lithograph_beta_test` to setup required and zero users. The Development API was started again with `dotnet run --project src/Lithograph.Api --launch-profile http`.

| Check | Result |
|---|---|
| Migration `20261011021034_AddBusinessPartners` | Reviewed before apply. Creates `partners.companies`, `partners.contacts`, and `platform.idempotency_records`, with the checks, indexes, and restrict foreign keys above. No partner seed. The only data `INSERT` is the EF migrations-history row |
| `database update` on `lithograph_beta_dev` and `lithograph_beta_test` | Both applied `20261011021034_AddBusinessPartners`. The development history table contains that migration |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 92, IntegrationTests 74, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Independent roles, stage, and active state | Passed. Client, Supplier, both, and neither are stored separately from stage and active. Two companies can share a name |
| Representative and personal client | Passed. A linked representative without the client role is absent from client selection. Deactivating the company leaves the contact linked. An inactive client still appears in client selection. A standalone contact marked Client appears there |
| Client selection and permissions | Passed. Supplier-only records are excluded. Anonymous client selection is 401. A viewer cannot create. Create can set the initial active flag. Edit cannot change active. Deactivate cannot rename |
| Stale updates | Passed. Two updates of the same version produce one success and one 409 `CONCURRENCY_CONFLICT` |
| Search and page 2 | Passed. Page size 2 returns the second name-sorted page. Armenian text is stored and found. Contact-name search finds the company, company-name search finds the contact, and `_` is escaped |
| Idempotent creation | Passed. The same key and payload, including a retried name that still has a trailing space, creates one company and returns it again. The same key with a different payload is 422. Two concurrent requests with one key create one company and both receive it. The same key from another user creates a second company. A replay after create permission is removed is 403. A key held in an open transaction returns 409 `IDEMPOTENCY_IN_PROGRESS` and does not create the company. A retry after the 7-day expiry creates a second company |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 49 tests, 8 files, after the email and Cancel follow-up |
| `npm.cmd run build` | Passed. The JS chunk is 571.64 kB (`dist/assets/index-BjfolpDG.js`). The size warning was already present before this slice |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed after the suite. `lithograph_beta_test` was returned to setup required and zero users |
| Browser: both tabs and an edit panel | Passed on the test database. Companies and Contacts show the example records, role marks, stage, main contact, and "Showing 1–2 of 2". Navigation stays Orders, Projects, Business partners, Purchasing, Cash & Bank, Reports, and Settings. The Vite dev server also shows the existing development-only Component gallery link; the production build does not. An empty company name shows "Enter the name." The panel says company roles are not copied to contacts |
| Screenshots | `frontend/evidence/p1/companies-1920x1080.png`, `companies-1366x768.png`, `contacts-1920x1080.png`, `contacts-1366x768.png`, `company-edit-1920x1080.png`, and `company-edit-1366x768.png`. Headless Chrome at those viewports. The 1366 edit shot is scrolled so Save and the empty-name error are inside the viewport |
| Development director preserved | Passed. Counts at the top of this section. No development partner or file was stored |
| Selection past 100 | Passed. `dotnet test` UnitTests 92 and PartnerTests 8. Company page 2 at page size 100 contains the 101st company. Searching finds it. Client selection page 2 contains that client, a name search finds it, a supplier-only name is absent, and page size 101 is 400. Deactivating that company leaves the contact linked, with `companyIsActive` false, and a later save keeps the link. `npm.cmd run typecheck` and `npm.cmd run lint` passed. The contact screen loads a later company page, searches, and keeps an inactive company that is not in the loaded results |
| Email and Cancel | Passed. UnitTests 93. PartnerTests 9. Saving `desk` is 400 for a company update, a company create, and a contact create. A stored `desk` is returned as stored, and a rejected rename leaves the name, address, and version unchanged. A blank email is stored as null. The form shows "Enter a valid email address." and does not submit. Cancel discards the edited name, and opening the record again shows the stored name and email. `npm.cmd run typecheck` and `npm.cmd run lint` passed |

### Limitations

At the close of P1, Q-28 was still open. W1 later records order and project numbers and still stores no partner display number. There is no order history, balance, or permanent delete in P1. Quick client creation is recorded in the P2 section above. The seven-day idempotency expiry in P1 is the partner-creation lifetime. W1 later uses that same lifetime for work creation. It must not be reused for financial postings; those need durable duplicate protection, which was not built. A retried partner-creation key can create another record after seven days, and other expired partner-creation rows stay until that key is reused. The fingerprint is the bound command, so an omitted optional string matches a JSON null. The API still accepts a link to an inactive company, so an existing link can be saved; the editor's new-link search lists active companies. The F6 crash case is unchanged: a file left in the store with no metadata row is not found by pending-row cleanup, and no reconciliation procedure was added.

## F7 — Company settings and branding: complete

Settings → Company edits the single operating company: name, logo, primary and accent colors, operational time zone, and default deadline time. Branding is applied after Save. Login and setup keep the default text treatment. Orders were not implemented.

The development director was kept. No logo was written into the development image directory. After the Development API restart and catalog sync: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 1 system role, 20 permissions, and 4 access-history rows, all `role.catalog_synchronized`. The two new enforced permissions are `company.view_settings` and `company.edit_settings`, and the system Director role has them. `company.profile` has one row: Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. Catalog sync updates permission rows and the Director role's assignments. It does not write `access.users` or `access.sessions`. `GET /health/live` and `GET /health/ready` returned 200. `D:\LithographBetaFiles\dev` exists and is empty.

### Behavior

- One company per installation (A-TEN-01…04). There is no tenant key and no company switcher. `company.profile.singleton` must be true, and unique index `company_profile_singleton_uq` rejects a second row. The migration inserts no company row. Startup, and the first read when startup sync is off, insert the defaults only when the table is empty. An existing row is left as it was.
- The form is the company name (1–200 characters), the logo, primary and accent colors as uppercase `#RRGGBB`, an IANA time zone, and a default deadline time. The starting values are Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, and 18:00. There is no dark mode and no live preview of unsaved colors or of a file that has not been saved. The saved logo is shown. Cancel restores the last saved values and does not upload. The server rejects a short hex color, `rgb()`, an unknown time zone, and `24:00`. Changing the time zone or the deadline does not rewrite timestamps that are already stored. The deadline text says it is a default for future entries. No order screen reads it.
- A signed-in user can `GET /api/company/branding` (name, two colors, and the logo file id) without company administration. `GET /api/company/profile` requires `company.view_settings`. `PUT /api/company/profile` requires `company.edit_settings`. A logo change also requires `files.upload`, and the new file must be temporary and uploaded by that caller. Anonymous branding and file content are 401.
- The company owner policy lets any signed-in user read the file the profile currently points at. Attach and detach for owner type `company` require `company.edit_settings` and the single profile id. A different owner id is 404. Owner type `work` stays unregistered and returns 422 `UNSUPPORTED_OWNER`. Responses do not include a storage path.
- Save takes the company advisory lock, then the file locks, in module-rank order. The profile pointer, the new attachment, and the previous detach commit in one transaction. If that transaction fails, the previous logo stays attached and readable and the new upload stays temporary. Detach does not delete bytes. The previous file becomes `retained` and follows the F6 cleanup. Clearing the logo nulls the pointer and retains the old file. A file chosen and then cancelled is not uploaded. An uploaded file that is never saved stays temporary and expires under the existing 24-hour rule.
- The signed-in shell applies the two saved colors to the existing light theme: button fill, wordmark and heading ink, the active underline, and focus. When a chosen color is too light to read on white, ink, button text, and focus use the existing dark text `#1C1C1C`. Status chips and employee avatar colors stay on their own palettes. The header remains 52 px tall. The logo keeps its aspect ratio and transparency, limited to 36 px high and 180 px wide. With no logo, or when the image fails to load, the header shows the company name and clips a long name with an ellipsis. Login and setup do not request the logo.

### Migration

`20261010210458_AddCompanyProfile` creates schema `company` and table `company.profile` (id, singleton, name, primary_color, accent_color, time_zone, default_deadline, logo_file_id, version, updated_at). Checks require `singleton`, a name of 1–200 characters, uppercase `#RRGGBB` colors, a time zone of 1–64 characters, and a version above 0. Unique index `company_profile_singleton_uq`. Index `company_profile_logo_file_id_idx`. Foreign key `company_profile_logo_file_id_fkey` references `files.stored_files` with `ON DELETE RESTRICT`. There is no company-row `INSERT`. The only `INSERT` is the EF migrations-history row. The script was reviewed before `database update` and applied to `lithograph_beta_dev` and `lithograph_beta_test`. No `EnsureDeleted` and no startup migration.

### F7 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. That API stored files under the system temporary directory. The development database and `D:\LithographBetaFiles\dev` were not used for the logo. The user's Vite server on port 5173 was left running. After the browser flow, the backend suite ran, and `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` returned `lithograph_beta_test` to setup required and zero users. The Testing API and the port 5174 Vite server were then stopped. The Development API is `http://localhost:5180`.

| Check | Result |
|---|---|
| Migration `20261010210458_AddCompanyProfile` | Reviewed before apply. Creates `company.profile`, the checks and indexes above, and the restrict logo foreign key. No company seed. The only `INSERT` is the EF migrations-history row |
| `database update` on `lithograph_beta_dev` and `lithograph_beta_test` | Both applied `20261010210458_AddCompanyProfile` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 87, IntegrationTests 67, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Singleton and concurrent edits | Passed. The default row is created once and a second insert is rejected. Two saves of the same version produce one 200 and one 409 `CONCURRENCY_CONFLICT`, and the stored name is one of the two |
| Authorization | Passed. Branding is available to a signed-in user without company administration. Profile read and write follow view and edit. A logo change also requires upload. An editor who did not upload the file cannot attach it. Anonymous branding and content are 401 |
| Logo replacement, removal, and lifecycle | Passed. A fault after both modules flush rolls the profile and the files back, and the previous logo stays readable. The replaced file becomes retained and is removed only after `detached_at` is aged. A cancelled upload stays temporary and is removed by the existing expiry. Removal clears the pointer, keeps the bytes as retained, and neither the reader nor the director can read that file. An untracked file written into the test directory with no row survives cleanup. `D:\LithographBetaFiles\dev` was unchanged |
| Invalid colors, time zone, and deadline | Passed. A bad color, an unknown time zone, and `24:00` are rejected. A save that sets the zone to UTC and the deadline to 09:30 does not change file `uploaded_at`, user `created_at` or `updated_at`, or session `created_at` or `expires_at` |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 39 tests, 7 files |
| `npm.cmd run build` | Passed. The JS chunk is 542.96 kB. The size warning was already present before this slice |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed after the suite. `lithograph_beta_test` was returned to setup required and zero users |
| Browser: defaults, cancel, invalid color | Passed on the test database. The form opened as Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, and no logo. The header stayed the text "Lithograph" in `rgb(0, 0, 50)` while the form held an unsaved name and color. Cancel restored the saved values. `#GG0000` was refused with "One or more fields are invalid." and the header stayed Lithograph |
| Browser: save, refresh, contrast, logo | Passed. Saving `#FFFFFF` kept the button fill white and used `rgb(28, 28, 28)` for the button text, the wordmark, and focus. The later save applied the long name, `#003366`, and `#C2410C` only after Save. Refresh kept those values, Asia/Yerevan, and 18:00. A wide transparent PNG displayed at 180×21 inside the 52 px header. Its image alt is empty and the link name is the company name. Sign-in stayed on the default navy heading and showed no logo. The deadline control draws 18:00 in the browser's locale format |
| Screenshots | `frontend/evidence/f7/company-settings-1920x1080.png`, `company-settings-1366x768.png`, `shell-1920x1080.png`, and `shell-1366x768.png`. Headless Chrome at those viewports, after a test-database director session. At 1366×768, Save and Cancel are inside the viewport. The header logo is the wide test image, not a screenshot of the interface |
| Development director preserved | Passed. Counts at the top of this section. No development file was stored |

### Storage limitation carried from F6

Database-tracked deletion is retryable: a row left in `deletion_pending` is tried again by a later cleanup. A crash after a file is renamed into the store and before its metadata row is inserted leaves a file with no row. Pending-row cleanup does not find those files. They need an explicit reconciliation procedure. That procedure was not added in F7.

## F6 — Image storage: complete

JPEG, PNG, and WebP uploads are stored in a dedicated directory and downloaded only through an authorized API. There is no upload screen. The notes below describe F6 as it finished. F7 later added the company owner policy and the company profile.

The development director was kept. After the F6 Development API restart and catalog sync: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 1 system role, 18 permissions, and 3 access-history rows, all `role.catalog_synchronized`. The added permission is `files.upload`, and the system Director role has it. Catalog sync updates permission rows and the Director role's assignments. It does not write `access.users` or `access.sessions`. `GET /health/live` and `GET /health/ready` returned 200. `D:\LithographBetaFiles\dev` exists and is empty.

### Decisions

Q-22 is resolved as A-FIL-01…05 in `docs/spec/03_DECISION_REGISTER.md`. P-21 is superseded by those decisions. P-07 and the other proposals were not approved.

- A-FIL-01: a dedicated configurable directory outside the public web root and outside Git. Development uses `D:\LithographBetaFiles\dev`.
- A-FIL-02: JPEG, PNG, and WebP only, judged from the file content.
- A-FIL-03: one image is at most 10,485,760 bytes (10 × 1024 × 1024).
- A-FIL-04: uploading the same bytes again creates a separate file record.
- A-FIL-05: a backup is the database and the image directory from the same moment. Restoring only one of them is not consistent.

These are engineering limits, not new decision IDs. A decoded image may be at most 8,192 pixels on an edge and at most 8,388,608 pixels (8 × 1024 × 1024). Header dimensions are checked before a bitmap is allocated. A never-attached file is eligible for removal 24 hours after `uploaded_at`. A file released by its owner is eligible 24 hours after `detached_at`. One cleanup claims at most 100 rows. Cleanup does not scan the storage directory.

### Storage and validation

`Files:StoragePath` is empty in `appsettings.json` and `D:\LithographBetaFiles\dev` in `appsettings.Development.json`. Testing must be an absolute directory under the system temporary path, must not be the development store, and must not sit under a `wwwroot` segment. Startup creates the configured directory, writes and deletes `write-probe`, and fails with "File storage is unavailable or not writable at '{path}'." when that write fails. Any other environment is refused.

The byte limit is enforced while the upload is read. A chunk that would pass 10,485,760 image bytes is not written. The multipart request limit is 10,551,296 bytes so a maximum-size image plus form framing can arrive; the image-byte counter is still 10,485,760. Content is identified from the bytes, not from the extension or the supplied MIME type. Corrupt and unrecognized content is rejected. GIF, BMP, and TIFF are rejected as unsupported.

Image checks use SkiaSharp 4.153.1. The package `LICENSE.txt` is the MIT license. The package embeds Google's Skia engine, which SkiaSharp documents as the BSD-licensed Skia library. The original uploaded bytes are stored. Decode is only a content check, so PNG and WebP transparency is preserved. An animated WebP is accepted when its first frame decodes; the original bytes are stored.

A caller-supplied name is never used as a filesystem path. The stored name is `{guid}.jpg`, `.png`, or `.webp`. The display name keeps only the last path segment, strips control characters, and replaces `.`, `..`, and an empty name with `image`. API responses do not include the storage name or the directory. There is no static-file middleware.

### Schema

`20261010195239_AddStoredFiles` creates schema `files` and table `files.stored_files` (id, storage_name, display_name, media_type, byte_size, width, height, checksum_sha256, uploaded_by_user_id, uploaded_at, owner_type, owner_id, attached_at). `20261010201948_AddStoredFileLifecycle` adds `lifecycle` and `detached_at`. The lifecycle values are `temporary`, `attached`, `retained`, and `deletion_pending`. Checks keep the byte cap, pixel cap, media types, storage-name pattern, and checksum, and require an attached row to have an owner and an attached time. A retained row has `detached_at` and no owner. There is no order column. Ordering stays with the owning module. Unique index `stored_files_storage_name_uq`, an index on the uploader, and partial indexes for temporary, retained, and deletion-pending rows. Foreign key `stored_files_uploaded_by_user_id_fkey` references `access.users` with `ON DELETE RESTRICT`. The owner is an opaque pair, not a foreign key, and there is no CLR navigation. Access does not call Files.

Both scripts were reviewed before they were applied. The lifecycle script's only data change is setting `lifecycle` from the existing owner columns. Its only `INSERT` is the EF migrations-history row. `database update` applied both migrations to `lithograph_beta_dev` and `lithograph_beta_test`. No `EnsureDeleted` and no startup migration.

### Access

`POST /api/files` requires a signed-in user, permission `files.upload`, and the existing CSRF cookie and `X-CSRF-Token` header. `GET /api/files/{id}` and `GET /api/files/{id}/content` require authentication. Knowing an id is not enough. Content is returned with `Content-Disposition: inline`, `X-Content-Type-Options: nosniff`, and `Cache-Control: private, no-store`.

An unattached file can be read or deleted only by the uploading user, and only while that user still holds `files.upload`. Another signed-in user, including a director who holds every permission, receives 403.

After attachment, read and detach use `IFileOwnerPolicy` for that owner type. The answers are Allow, Deny, and Missing. At the end of F6 no production policy was registered, so `company`, `work`, and any other unregistered type returned 422 `UNSUPPORTED_OWNER`. F7 registers the company policy. `work` stays unregistered. Attach also requires the caller to be the uploader and to hold `files.upload`, and the file must still be temporary. A missing owner is 404. A policy denial is 403. Attaching a file that is already attached is 409 `FILE_REFERENCED`.

Detach requires Allow from the current owner policy. It does not succeed for the uploader merely because that person uploaded the file, and it does not succeed when the owner record is missing. The row becomes `retained`: owner columns are cleared, `detached_at` is set, and the bytes stay. The uploader cannot read, delete, or attach that file again. A retained file is not an active reference. Deleting an attached file is 409 `FILE_REFERENCED` when the caller can see that it is attached, and 403 otherwise. A file that still names an owner is never removed. There is no list-all endpoint. A test-only policy for owner type `test` is registered by the test host and is not part of the API.

### Lifecycle

`temporary` means the file was never attached. The uploading user who still holds `files.upload` can read it, delete it, or attach it. It becomes eligible for removal when `uploaded_at` is at least 24 hours old.

`attached` means an owner policy allowed the uploader to attach it. Read and detach follow that policy. Delete is refused while the owner columns are set.

`retained` means an authorized detach cleared the owner. Retention runs from `detached_at`, not from `uploaded_at`, so a file that was just detached is not purged because the original upload is old. Nobody receives the uploader's temporary access again. The bytes remain until that 24-hour detach retention elapses.

`deletion_pending` means cleanup has claimed the row under the file's advisory lock and rechecked that it was still eligible. Attach and read do not succeed. Bytes are deleted only after a second lock and a second check that the row is still pending and has no owner. The row is removed only after the file is gone or was already gone. If the filesystem delete fails, the row stays pending and a later cleanup tries again. Two cleanups lock the same ids in sorted order, so one removal wins.

Attach and detach change only database columns inside the command transaction. A rollback leaves the bytes where they were. Upload still writes `{guid}.partial`, inspects it, renames it, and inserts the row. If that insert does not commit, that upload deletes its own partial and final files. A crash after the rename and before the insert can leave a file with no row. Cleanup does not scan the directory for those files. It reads at most 100 temporary ids, 100 retained ids, and 100 pending ids, then keeps at most 100 of them. This runs at the start of an upload. It is not a hosted service and not a background job, and it does not run at startup.

### Employees wording

The Employees introduction is now "Manage employees and their optional login accounts." Nothing else on that screen was redesigned.

### F6 checks

The Development API was stopped so the build could replace outputs it had locked, then started again with `dotnet run --project src/Lithograph.Api --launch-profile http` (Development, user-secrets `lithograph-beta-api`). The user's Vite server on port 5173 was left running. There is no upload screen, so this slice was not exercised in the browser, and the development director password was not used.

| Check | Result |
|---|---|
| Migration script `20261010184333_AddEmployees` → `20261010195239_AddStoredFiles` | Reviewed before apply. Creates schema `files` and `files.stored_files`, the checks and indexes above, and the restrict uploader foreign key. The only `INSERT` is the EF migrations-history row |
| `database update` on `lithograph_beta_dev` and `lithograph_beta_test` | Both applied `20261010195239_AddStoredFiles` |
| `dotnet build` of the solution, before the migration | Passed — 0 warnings, 0 errors |
| `dotnet test Lithograph.slnx` | IntegrationTests 55 passed. UnitTests 75 passed and 1 failed: the model test still expected only the employee login foreign key |
| Unit tests after that assertion included the uploader foreign key | Passed — 76, 0 failed, 0 skipped |
| Stored-file integration tests | Passed — 4, inside the 55 above. JPEG, PNG, and WebP uploads; PNG alpha preserved; duplicate records; oversized, corrupt, disguised, and over-dimension images left no file; anonymous download 401; missing CSRF 403; another user cannot read a temporary file; path traversal is not a file id; `company` ownership is 422; attached access follows the test owner policy; referenced delete is 409; detach keeps the bytes; a failed metadata save returns 500 `INTERNAL_ERROR` without the injected exception text and leaves no file; abandoned rows and old unreferenced files are removed; `D:\LithographBetaFiles\dev` was unchanged and the test cleanup refuses to erase it |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 33 tests, 5 files, including the new Employees sentence |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed. `lithograph_beta_test` was returned to setup required and zero users |
| Development director preserved | Passed. Counts at the top of this section. No development file was stored |
| Lifecycle review, 11 October 2026 | `20261010201948_AddStoredFileLifecycle` reviewed and applied to both beta databases. `dotnet test Lithograph.slnx` passed — UnitTests 77, IntegrationTests 62, 0 failed, 0 skipped. The run includes the uploader foreign-key assertion, detach authorization, detach-time retention, attach/detach rollback leaving the bytes in place, a failed byte delete staying pending until the next cleanup, attach winning a lock over cleanup, cleanup claiming an expired file before a concurrent attach, two concurrent cleanups, and a 101-file batch removing at most 100 rows. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` was run again afterward and passed |

## F5 — Employees: complete

Settings has Users & permissions and Employees. An employee can exist without a login, and a login can exist without an employee. This section records F5 as it finished.

The development director account that already existed was kept. After the F5 Development API restart and catalog sync: 1 user (`director`, active), 1 session, 0 employees, 1 system role, 17 permissions, and 2 access-history rows, both `role.catalog_synchronized`. Catalog sync updates permission rows and the Director role's assignments. It does not write `access.users` or `access.sessions`. No employee and no staff account was created. `GET /health/ready` returned 200.

### F5 behavior

- People owns `people.employees`. Fields are full name, initials, a stored avatar-color key, active flag, and an optional user id. There is no photo, position, phone, email, salary, or order assignment. Initials are suggested from the name and can be edited. The eight color keys are orange, violet, teal, pink, blue, red, green, and amber. Avatars are 28 px initials.
- The user link is a unique index `employees_user_id_uq` on `people.employees.user_id`, foreign key `employees_user_id_fkey` to `access.users` with `ON DELETE RESTRICT`. PostgreSQL allows multiple nulls. A second link to the same user is 409 `USER_ALREADY_LINKED` and does not replace the existing link. There is no CLR navigation between the modules. Access does not call People. The signed-in badge is composed in the auth controller.
- Employee active and login active are separate columns. Deactivating one does not change the other. A linked row shows both statuses. Linking grants no permission.
- Enforced permissions: `people.view_employees`, `people.create_employees`, `people.edit_employees`, `people.deactivate_employees`, and `people.link_login`. Create requires create; setting a user on create also requires link. An update requires edit, deactivate, or link only for the field that changed. `GET /api/people/employees/login-accounts` requires link and returns id, username, isActive, and linked. It does not return roles, permissions, or hashes.
- `sales.view_selling_price` is described as awaiting the selling-price screens, and `calculation.use` as awaiting the calculator. Both stay unenforced. No pricing endpoint was added. The director creates the reusable "Order pricing" role in the existing role UI and assigns it. Nothing seeds or assigns that role.
- If the current user is linked to an employee, the shell uses that employee's initials and color. Otherwise it keeps the account-initials fallback. Saving an employee refreshes `GET /api/auth/me` without a new login.
- Access history now includes the current username or role name for the subject. A missing subject stays unnamed. The stored summary is not rewritten. The screen replaces known permission codes with their names.

### Migration

`20261010184333_AddEmployees` creates schema `people` and table `people.employees` (id, full_name 200, initials 2, avatar_color 20, is_active, nullable user_id, created_at, updated_at), primary key, restrict foreign key `employees_user_id_fkey`, and unique index `employees_user_id_uq`. The script has no `INSERT`. It was reviewed before `database update`.

Applied to `lithograph_beta_dev` and `lithograph_beta_test` through `LITHOGRAPH_MIGRATION_TARGET` and the design-time factory. The factory refuses any other target and does not log the connection string. No `EnsureDeleted` or startup migration.

### F5 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://localhost:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. The development database was not reset. After the browser flow, `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` cleared `lithograph_beta_test` back to setup required and zero users.

| Check | Result |
|---|---|
| `dotnet build` as part of `dotnet test Lithograph.slnx` | Passed — 0 warnings, 0 errors |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 70, IntegrationTests 50, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Optional link, duplicate link, independent active flags | Passed. An employee can be saved with no user. A second assignment of the same user is 409 `USER_ALREADY_LINKED` and leaves the first link. Deactivating an employee leaves the login active, and deactivating the login leaves the employee active |
| API permissions | Passed. Anonymous employee list is 401. A viewer cannot create or list login accounts (403). An editor can rename and cannot link. A linker cannot call `/api/access/users`. Login-account JSON is only id, username, isActive, and linked |
| Order pricing role | Passed. The role's effective permissions are exactly `calculation.use` and `sales.view_selling_price`, and those descriptions say they are awaiting their screens |
| Signed-in badge | Passed. Linking the signed-in user updates `GET /api/auth/me` initials and color without a new login |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 33 tests, 5 files |
| `npm.cmd run build` | Passed. The production bundle contains "Employees", "Users & permissions", and "Not built yet". It does not contain "Component gallery" or "Order pricing". The JS chunk is 534.51 kB; that size warning was already present before this slice |
| Browser: four employees, search, filter, edit | Passed on the test database. Aram Khachatryan AK orange, Samvel Martirosyan SM violet, Artyom Tsaturyan AT teal, Suren Gasparyan SG pink. Search `sam` left only Samvel. Inactive with no inactive rows said "No employees match." Cancel left Suren's initials as SG |
| Browser: links, both statuses, protected picker | Passed. Linking director to Aram showed Employee Active and Login Active, and the shell avatar became AK orange without logout. Changing that color to blue updated the shell without logout. Samvel linked to clerk. Turning Samvel inactive left clerk active. Turning clerk inactive left Samvel active and showed Login Inactive. The picker marks director and clerk "already linked" and disables those options |
| Browser: Order pricing and history | Passed. The director created role "Order pricing" with only "Use the calculator" and "View selling prices", both marked awaiting their screens, and assigned it to `clerk`. Effective permissions were those two names. History showed "Role Order pricing" and "User clerk", with readable permission names instead of the stored codes |
| Screenshots | `frontend/evidence/f5/employees-list-1920x1080.png`, `employees-list-1366x768.png`, `employees-edit-1920x1080.png`, and `employees-edit-1366x768.png`. Headless Chrome at those sizes, after a test-database director session. The list shows the four unlinked employees. The edit panel is Aram Khachatryan. At 1366×768, Close, Cancel, and Save employee were inside the viewport |
| Development director preserved | Passed. See the counts at the top of this section. No development employee was created |

## F4 — Users, roles, and permissions: complete

Settings → Users & permissions lists users and reusable roles and edits them in side panels. The backend enforces every administration action. F5 later added the Employees tab, the optional login link, and the history subject name. The F4 notes below describe F4 as it finished.

The development director account that already existed was kept. Its username, active flag, password hash, and existing session were unchanged by F4. Catalog synchronization on the restarted Development API added the F4 permission rows to the Director role and wrote one access-history row. It did not create another user.

### F4 behavior

- Accounts are username and password only (A-ACC-01). There is no email field and no employee link (A-ACC-04 is F5). Roles are reusable permission sets, not job titles (A-ACC-07). The approved screenshot `14-users-permissions` is a visual reference; its role names, employee tab, exceptions, and data-scope control were not implemented.
- User administration (`access.administer_users`): create, edit username, activate or deactivate, assign roles, and reset a password. Responses and history never include a password, hash, or session token. An administrator reset revokes every session for that user. Changing one's own password stays on the account menu and is a different action: it keeps the current session and revokes the others.
- Role administration (`access.administer_roles`): create, edit, and assign action permissions. Effective permissions on a user are read-only. Deleting a role that is still assigned returns 409 `ROLE_IN_USE` and leaves those assignments in place. An unassigned role that is not the system role can be deleted.
- The Director role is a system role. It cannot be renamed, deleted, or lose a catalog permission (409 `ROLE_PROTECTED`). A change that would leave no active user on that role returns 409 `LAST_DIRECTOR`, including when two such requests run together under the Director advisory lock (A-ACC-03).
- A caller may add a role or permission only when they already hold every permission being added. Otherwise the API returns 403 `PRIVILEGE_ESCALATION`. Removing access is allowed except for the last usable Director. Permissions are loaded from the database on the request, so a role change applies to the next request without revoking the session.
- Ten of the twelve catalog codes are not enforced yet. Their description is "Not used by a screen yet." The two enforced codes are `access.administer_users` and `access.administer_roles`. `reports.export` is included and not enforced. No per-user exception and no row scope (Q-30) were added.
- `FieldProjection` omits a value unless the caller holds every sensitivity class it depends on. A derived margin needs both selling price and estimated cost (R-07). `FieldQueryGuard` rejects a filter or sort on a hidden field (R-08). The only HTTP use is the test-only field probe.
- Access history is `access.changes`: actor, time, subject, action, and a summary of usernames, role names, and permission codes. The actor is null for catalog synchronization. P-11 stays a proposal; this is the Access module's own history, not a generic audit log.

### Migration

`20261010174904_AddAccessAdministration` adds `access.permissions.enforced` (boolean, default false) and `access.changes` (actor foreign key restrict, no foreign key on the subject). Indexes are `changes_subject_occurred_idx` and `IX_changes_actor_user_id`. The script inserts no users, passwords, roles, or permissions. It was reviewed before `database update`.

Applied to `lithograph_beta_dev` and `lithograph_beta_test` through `LITHOGRAPH_MIGRATION_TARGET` and the design-time factory. The factory refuses any other target and does not log the connection string. No `EnsureDeleted` or startup migration.

### F4 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://localhost:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. The development database was not reset. After the browser flow, `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` cleared `lithograph_beta_test` back to setup required and zero users.

| Check | Result |
|---|---|
| `dotnet build Lithograph.slnx` | Passed — 0 warnings, 0 errors, after the previous Development API process was stopped so the build could copy its output |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 58, IntegrationTests 45, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Anonymous and unauthorized administration | Passed — anonymous `GET /api/access/users` is 401 `UNAUTHENTICATED`. A signed-in user without administration authority gets 403 `FORBIDDEN` for the user list and for creating a role |
| Username uniqueness, secrets, session revocation | Passed — a second `Clerk` username is 409 `USERNAME_TAKEN`. User and history JSON do not contain the password or `passwordHash`, and the test log does not contain either password. Administrator reset makes the old session 401 `SESSION_REVOKED`. Deactivation does the same. Deleting an assigned role is 409 `ROLE_IN_USE` and the user-role row remains |
| Permission change on the next request | Passed — removing `access.administer_users` from a role makes the existing session 403 on the next user-list request, and `GET /api/auth/me` no longer lists that code |
| Privilege escalation and last Director | Passed — a user who cannot administer roles gets 403 `FORBIDDEN` when editing a role. A role administrator who does not hold selling-price view gets 403 `PRIVILEGE_ESCALATION` when adding it. Assigning the Director role without holding its permissions is the same code. Deactivating the only Director is 409 `LAST_DIRECTOR`. Deleting that role is 409 `ROLE_PROTECTED` |
| Concurrent last-Director protection | Passed — two overlapping deactivations of the two Director users produce one 200 and one 409, and exactly one active Director assignment remains |
| Field projection | Passed — unit tests omit a field and a derived margin when either class is missing, and reject a hidden sort. The test-only probe returns the selling price, omits estimated cost and margin, rejects `sort=estimatedCost` with 403, and returns 401 when anonymous |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 26 tests, 4 files |
| `npm.cmd run build` | Passed. The production bundle contains "Users & permissions", "Administrator password reset", and "Not built yet". It does not contain "Component gallery". The JS chunk is 525.04 kB; that size warning was already present before this slice |
| Browser: role, user, restricted login | Passed on the test database. The director created a Clerk role with only "View selling prices", then user `clerk` with that role. After logout, `/settings` stayed on sign-in. Signed in as `clerk`, Settings showed "You do not have permission to administer users or roles." |
| Browser: reset, Director protection, deactivate | Passed. The user panel shows effective permissions as read-only text and an "Administrator password reset" form whose copy is separate from "Change password". Resetting the clerk password reported that every session was signed out; the previous password then failed and the new one signed in, still without administration. Turning the director inactive was refused as the last usable Director, and that session stayed signed in. Turning the clerk inactive left the row Inactive. The database row was inactive before the test database was cleared. The Clerk role panel says assigned access is not removed automatically and offers no Delete |
| Screenshots | `frontend/evidence/f4/settings-1920x1080.png` and `settings-1366x768.png`. Headless Chrome at those window sizes, after a test-database director session was placed in the cookie jar. The user panel is open and the password fields are empty. The 1366 page scrolls inside the panel |
| Development director preserved | Passed. Before the Development API restart: 1 user (`director`, active), 1 session, 0 access-history rows. After restart and catalog sync: still that one active user and that one session; the password-hash fingerprint and the session-token fingerprint were unchanged; permissions are 12; one history row, action `role.catalog_synchronized`. `GET /health/ready` returned 200. No staff account was created |

## F3 — Authentication and first-run director: complete

F3a is the backend and Access persistence. F3b is first-run setup, login, and the authenticated shell. The notes below describe F3 as it finished. F4 later extended the catalog, added administration, and preserved the development director the user created after F3. At the end of F3 that development account did not exist yet.

F3a adds server-side sessions, first-run director setup, login, logout, the current-user endpoint, password change, CSRF protection, and a bounded login rate limit. Persistence is the `access` schema plus the EF history table `platform.__ef_migrations`. There are no business tables and no seeded credentials.

P-05, P-06, and P-24 through P-26 stay proposals in `docs/spec/03_DECISION_REGISTER.md`. The choices below are the F3 implementation, not approvals of those proposals or of anything else in the register.

### Working choices and limits

- Sessions: 32 cryptographically random bytes, base64url, sent in the HttpOnly cookie `lithograph.session`. Only the SHA-256 hex hash is stored. Absolute lifetime 12 hours and idle lifetime 8 hours (`Authentication` in `appsettings.json`; each must be 1–720 hours). Last activity is written at most every 5 minutes by `SessionActivity.TouchAsync`, an allow-listed `ExecuteUpdate` outside the command runner. That write is a narrow maintenance exception: an authenticated read does not open a runner transaction. The statement sets only `last_activity_at`, and only for a session that is unrevoked, still inside its absolute expiry, and still inside its idle window. It cannot clear `revoked_at`, extend `expires_at`, or change the token hash. Expired and revoked rows are not purged.
- Cookie security: HttpOnly, `SameSite=Lax`, path `/`. Production, and every environment other than Development and Testing, always marks the session cookie Secure, including when the request arrived over HTTP. Development (case-insensitive) and Testing may omit Secure only when that request is not HTTPS. `Request.IsHttps` alone never turns a production cookie insecure. A reverse proxy is not detected, and no forwarded-headers deployment was added. TLS terminated in front of the app must still be HTTPS to the browser, or the browser will not send the cookie.
- CSRF: the ASP.NET Core antiforgery system. The cookie token is data-protected; the request token is validated with `IAntiforgery.ValidateRequestAsync`. A matching arbitrary cookie and header pair is rejected. `IAntiforgeryAdditionalDataProvider` binds the token to the authenticated user id, or to `anonymous` when nobody is signed in, so a token from before login or logout does not survive that identity change. `CsrfMiddleware` validates unsafe `/api` methods first, then on response start calls `GetAndStoreTokens` and returns the request token in `X-CSRF-Token` for the identity at the end of the request. Setup, login, and logout set `HttpContext.User` before that refresh. Cookie `lithograph.csrf` is HttpOnly, `SameSite=Lax`, and its Secure policy is Always outside Development and Testing, `SameAsRequest` inside them. Failure is 403 `CSRF_VALIDATION_FAILED`. `GET /api/auth/csrf` is the anonymous bootstrap. Health endpoints are outside `/api`. There is no CORS policy. The browser keeps the request token in memory only.
- Passwords: ASP.NET Core Identity PBKDF2 hasher. Length 8–200, not trimmed or case-folded. Setup and password change reject anything else with 400. Login of an over-long password does not hash that string. Unknown user, inactive user, and wrong password share the 401 `INVALID_CREDENTIALS` body. A dummy hash exists only in memory.
- Usernames: stored first-run value is `director`. Lookup uses trim plus invariant upper case.
- Password change: requires the current password. A wrong current password changes nothing. Success stores a new hash and revokes every other active session; the session that submitted the change stays valid. A hasher result of `SuccessRehashNeeded` is treated as success and does not rewrite the hash.
- Login rate limit: fixed window, 10 permits per 60 seconds per remote IP, queue length 0, only `POST /api/auth/login`. It runs after CSRF validation. 429 `LOGIN_RATE_LIMITED`.
- Setup: an advisory lock (`pg_advisory_xact_lock`) is taken inside the command before the director row is inserted. Setup stays closed once `access.installation_state.initialized_at` is set, even if the user row is later removed. Setup does not create a session. A unique violation becomes 409 `SETUP_ALREADY_COMPLETED`.
- Transactions: only `CommandRunner` begins or commits. Module operations flush inside that transaction. Nested commands are rejected. Deadlock (`40P01`) and lock timeout (`55P03`) become 409 `CONFLICT_RETRY`. Lock timeout defaults to 5 seconds.
- Write boundary: a `SaveChanges` interceptor requires a runner transaction and an active module scope, and rejects a tracked entity whose namespace module differs. Allow-listed bulk SQL bypasses that check. The source scan failed when `BeginTransaction` was added outside an allow-listed method, and passed again after that method was removed. Out-of-order locks throw in Development and Testing; other environments log the violation and still acquire the lock. No row locks and no idempotency store.
- Catalog at the end of F3: the nine permission codes named in architecture §10.1, plus the system Director role, which receives all of them. Synchronization does not delete retired codes. It runs on API startup when `Access:SynchronizeOnStartup` is true, and does not create a user. F4 later added administration permissions, `reports.export`, and the last-director rule.
- Authorization: the fallback policy requires an authenticated user. Anonymous access is explicit on setup status, first-run setup, login, logout, `GET /api/auth/csrf`, both health checks, and the test-only error probes. Unmatched routes use an anonymous fallback that returns 404 so the standard error page still writes `NOT_FOUND`. A test-only endpoint with no auth attribute returns 401 until a session exists.
- Logging uses message templates. Passwords, raw session tokens, and connection strings are not logged. EF sensitive logging is off.

### Migration

`20261010163522_AddAccessAuthentication` creates `access.users`, `access.sessions`, `access.roles`, `access.permissions`, `access.user_roles`, `access.role_permissions`, and `access.installation_state` (check `id = 1`). History is `platform.__ef_migrations`. The script has no `INSERT` of users, roles, or passwords. It was reviewed before `database update`.

Applied to `lithograph_beta_dev` and `lithograph_beta_test` through `LITHOGRAPH_MIGRATION_TARGET` and the design-time factory. The factory refuses any other target and does not log the connection string. No `EnsureDeleted` or startup migration. After the tests, leftover rows in the test database were deleted; both databases then had the tables and history row, and zero users, roles, permissions, sessions, and installation-state rows. The development director was not created.

### F3a checks

| Check | Result |
|---|---|
| `dotnet test Lithograph.slnx` | Passed — UnitTests 40, IntegrationTests 36, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Focused Access and source-scan unit tests | Passed — 15, then the full unit project 40 |
| Source-scan demonstration | Failed while `CommandRunner.ForbiddenWriteDemonstration` called `BeginTransaction` (`Assert.Empty` was not empty). The method was removed. The same test then passed (1 passed) |
| Concurrent setup, setup permanence, login, anonymous rejection, logout, expiry, inactive user, password change, CSRF, setup rollback, catalog restore, activity touch, rate limit, module-write and transaction guards | Included in the 36 integration tests, all passed |
| Development director | Not created. `access.users` count on `lithograph_beta_dev` was 0 |
| Frontend | No frontend files changed in F3a. Frontend checks were not repeated for F3a |

The local `dotnet ef` command shim was not available after `dotnet tool restore`; the restored `dotnet-ef` 10.0.12 assembly was executed directly. `database update` first failed to read `platform.__ef_migrations` because that table did not exist yet, then created it and applied the migration. Both databases finished with migration `20261010163522_AddAccessAuthentication`.

### F3b checks

The browser flow used a Testing API on `http://127.0.0.1:5181` and Vite on `http://localhost:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. The development API on port 5180 was not started. After the flow, and again after the backend suite, leftover rows in `lithograph_beta_test` were deleted. `lithograph_beta_dev` still had 0 users immediately before the final backend run. The final run is guarded to `lithograph_beta_test`.

| Check | Result |
|---|---|
| `dotnet test Lithograph.slnx` | Passed — UnitTests 49, IntegrationTests 39, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Default authentication | Passed — anonymous `GET /test-only/auth/open` is 401 `UNAUTHENTICATED`; the same call is 204 after login. Health, setup status, and CSRF bootstrap stay anonymous. Repeated setup stays 409 |
| Production cookie policy | Passed in unit tests — Production and Staging are Secure even on HTTP; Development and Testing follow the request. The Testing HTTP host's `Set-Cookie` was HttpOnly and not Secure |
| CSRF browser sequence | Passed in the integration test and again from the browser: bootstrap, setup, and login succeed with the anonymous token; the login response issues a different token; the old token is 403 on password change; logout issues another token; the pre-logout token cannot log in; a copied cookie/header pair is 403. A second setup with a valid token is 409 `SETUP_ALREADY_COMPLETED` |
| Session touch | Passed — a real touch leaves `revoked_at`, `expires_at`, and the token hash unchanged. A revoked session and an absolutely expired session are not updated |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 20 tests, 3 files |
| `npm.cmd run build` | Passed. Production bundle contains "Not built yet" and does not contain "Component gallery" |
| Browser: setup | Passed on the test database. Username `director` is shown. A short password shows "Password must be at least 8 characters." A mismatch shows "Enter the same password again." Show/Hide works. One submit creates the account and opens sign-in with "The director account is ready. Sign in to continue." |
| Browser: login and shell | Passed. Wrong password shows "Invalid username or password." Success opens Orders, still "Not built yet." Refresh restores the session. The avatar text is `DI` and the button name is "Signed in as director." Wrong current password stays signed in. Password change shows "Password changed." The old password then fails and the new one opens Orders. Logout returns to sign-in. `/settings` while signed out stays on sign-in. `localStorage` and `sessionStorage` stayed empty; `document.cookie` was empty |
| Browser: rate limit and CSRF | Passed. After the permit window filled, the form showed "Please wait before trying again. Too many sign-in attempts." A browser `fetch` without the token, and one with a forged pair, both returned 403 `CSRF_VALIDATION_FAILED` |
| Browser: API unavailable | Passed. With the test API stopped, reload showed "Cannot reach the server" and Retry, not the setup form. A proxy 502 is treated as that connection error. After the test API started again, Retry returned to sign-in |
| Screenshots | `frontend/evidence/f3/setup-1920x1080.png`, `setup-1366x768.png`, `login-1920x1080.png`, `login-1366x768.png`. Headless Chrome captured these empty forms. The interactive checks ran in the Cursor browser against the same Vite server |

Not exercised in the browser: a 403 for insufficient permission, because no business endpoint returns one yet. The component test keeps a signed-in user on 403 and returns to sign-in on 401 `SESSION_EXPIRED`. Distinct expired and revoked 401 codes remain covered by the integration tests.

## F2 — Shared UI foundation: complete

Theme, top navigation, shared components, and a development-only component gallery are in place. Orders and the other primary sections are placeholders. Orders, New order, and Order details were not implemented. F2 itself did not change backend, database, or authentication code. Backend tests were not repeated for F2.

The sizes used are the adjustable defaults supplied for this slice (avatar 28 px, controls 36 px, body text 14 px; viewports 1920×1080 and 1366×768). They are not recorded here as permanent business rules.

### F2 checks

| Check | Result |
|---|---|
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 12 tests, 2 files |
| `npm.cmd run build` | Passed. Production bundle contains "Not built yet" and does not contain "Component gallery" |
| Buttons use brand primary | Passed — live Check button computed background `rgb(0, 0, 50)`; `--variant-containedBg` is `#000032` |
| Avatars one size | Passed — live avatar 28×28 px; component test checks both examples |
| Status colors independent of brand | Passed — both "In production" chips computed `rgb(204, 251, 241)`, which is not `#000032` or `#FF3700` |
| Keyboard focus | Passed in component tests (tab reaches Skip to content, then Lithograph, then Orders). Headless Chrome Tab at 1366×768 moved focus through those same links and then Projects. Each focused link computed `outline: 2px solid rgb(0, 0, 50)` with offset 2 px. Screenshot: `frontend/evidence/f2/focus-1366x768.png` |
| Both viewports | Passed. At 1366×768 the header client width was 1366 and did not scroll; the last link ended at 964 px. Body text computed 14 px and nav links 36 px tall. Screenshots below |
| Gallery interactions | Passed in the browser: empty Check shows "Enter a name."; a filled Check shows "Example accepted."; the flame becomes pressed; Reload shows "Reload requested. Not built yet." Projects shows "Not built yet." |
| Shell and gallery screenshots | `frontend/evidence/f2/shell-1920x1080.png`, `shell-1366x768.png`, `gallery-1920x1080.png`, `gallery-1366x768.png`. Full gallery, including loading, empty, error, and conflict: `gallery-1920-full.png`, `gallery-1366-full.png` |
| On hold chip and flame | On hold uses neutral gray `#E5E7EB` with `#374151` text, distinct from the page surface. The flame stays in the 36 px control, gray when off and `#C2410C` when on, with the accessible name "Urgent" and `aria-pressed`. |

The blueprint PNGs are in `docs/beta-blueprint/references/`. The shell was compared with the approved later screens (`05`, `06`, `08`, `13`, `14`, `15`). Navigation follows that written top-nav list, with a 36 px control height. The wordmark is text because no original logo file is in the workspace (Q-31); the generated mark in those images is not a source asset.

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
| **Readiness healthy against the beta database** | **Passed.** Earlier on 10 October 2026, `dotnet test Lithograph.slnx` passed with the test-target guard enabled: UnitTests 25, IntegrationTests 24, 0 skipped. Named rerun of `TestDatabaseGuardTests` and `DatabaseReadinessTests`: 17 passed, 0 skipped. Tests were not repeated after that. Live API (`dotnet run --launch-profile http`, Development, user-secrets `lithograph-beta-api`, no `ConnectionStrings__Lithograph` override): `/health/live` 200 `{"status":"Healthy","checks":[]}`; `/health/ready` 200 `{"status":"Healthy","checks":[{"name":"database","status":"Healthy","description":"Database reachable."}]}`. |
| Fresh clone builds | Passed — clone of commit `9deb80d` into a temporary folder: locked restore, build (0 warnings), tests (25 / 23 + 1 skipped), `npm ci`, type-check, lint, build |

F1 totals on 10 October 2026, before F3a: UnitTests 25 passed, 0 skipped; IntegrationTests 24 passed, 0 skipped. Named guard and readiness rerun: 17 passed, 0 skipped. The latest backend run is the W2 table above.

## What exists

This inventory is the 11 October 2026 record. Current status is the top of this file.

| Item | State |
|---|---|
| Git repository on `main` | Initialized in F1; no remote |
| `backend/` | Solution with Api, Application, Domain, Infrastructure, UnitTests, IntegrationTests. F1 health and error handling remain. F3a adds the command runner, tracked-write validation, advisory-lock helper, Access authentication API, and EF Core persistence. F4 adds user and role administration, permission policies, field projection, and access-change history. F5 adds `people.employees` and the employee API. F6 adds `files.stored_files`, image validation, and the authorized file API. F7 adds `company.profile`, the company settings API, and the company file-owner policy. P1 adds `partners.companies`, `partners.contacts`, the partner API, and `platform.idempotency_records`. P2 adds quick client creation on those tables. W1 adds the `work` schema and the order, project, order-type, team, activity, and reference-number API. Partner and work creation share the seven-day idempotency lifetime |
| `frontend/` | Vite + React + TypeScript + MUI. Theme, top navigation, shared components, development-only component gallery, Vitest component tests. F3b adds setup, login, password change, logout, and session restore. F4 replaces the Settings placeholder with Users & permissions. F5 adds the Employees tab and uses a linked employee's initials in the shell. F6 changes the Employees introduction sentence only. F7 adds Settings → Company and applies the saved colors and logo in the signed-in shell. P1 replaces the Business partners placeholder with Companies and Contacts. P2 adds the development-only New client dialog on the component gallery. W2 replaces the Orders placeholder with the gallery and list dashboard. W9 replaces the Projects placeholder with the list, creation workspace, and project details |
| Lockfiles | `backend/**/packages.lock.json`, `frontend/package-lock.json` |
| `docs/spec/` | The decision register is revision 2.5 (11 October 2026). It records A-PRJ-05 and A-PRJ-06 and marks Q-03 resolved. Q-10 and Q-11 stay open. `02` records that F3a implemented the runner, validation, lock helper, and Access tables; the proposal is not otherwise approved. F6 records A-FIL-01…05 and leaves attachment order with the owning module. The register also records A-GEN-13, A-CMP-07, A-PRJ-04, and A-NUM-01…02. P1 stores no partner display number. P-27 stays a proposal |
| Beta databases | `lithograph_beta_dev` and `lithograph_beta_test` exist. Connection strings are in user secrets, not in the repository. The development recount on 11 October 2026 lists 12 applied migrations, latest `20261011172655_AddProjectFolderLinks`. That database still has the existing director, one session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 work rows, 31 permissions, the system Director role with those 31 assignments, six catalog-sync history rows, and one company profile at the defaults with no logo. `lithograph_beta_test` was cleared back to setup required and zero users by `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` after the W9 work tests |
| Image files | Development directory `D:\LithographBetaFiles\dev`, outside the repository and the web root. It is empty. Test uploads use a separate temporary directory |

Pinned versions: .NET SDK 10.0.401; EF Core 10.0.12 (`Microsoft.EntityFrameworkCore`, Abstractions, Relational, Design); Npgsql 10.0.3; Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3; SkiaSharp 4.153.1 (MIT; the embedded Skia engine is BSD); local tool `dotnet-ef` 10.0.12; Microsoft.AspNetCore.Mvc.Testing 10.0.12; Microsoft.NET.Test.Sdk 18.10.1; xunit.v3 3.2.2; xunit.runner.visualstudio 3.1.5; react / react-dom 19.3.0; react-router 8.4.0; @mui/material 9.5.0; @emotion/react 11.14.0; @emotion/styled 11.14.1; vite 8.3.4; @vitejs/plugin-react 6.1.2; typescript 6.0.3; eslint 10.12.0; @eslint/js 10.0.1; typescript-eslint 8.71.1; eslint-plugin-react-hooks 7.1.1; eslint-plugin-react-refresh 0.5.7; globals 17.13.0; @types/react / @types/react-dom 19.3.0; @types/node 24.19.1; vitest 5.0.3; jsdom 30.1.2; @testing-library/react 16.3.3; @testing-library/jest-dom 7.0.1; @testing-library/user-event 14.6.7.

## What does not exist

- Salary, advances, payroll, and order assignments. Employee photos were not started. W5 adds ordered image attachments for orders and projects.
- Cloud storage, deduplication, image editing, and arbitrary documents. There is no permanent upload screen. The company logo uses the existing file API.
- Business tables beyond `people.employees`, `files.stored_files`, `company.profile`, `partners.companies`, `partners.contacts`, and the `work` tables (`order_types`, `projects`, `orders`, `team_assignments`, `activity`, `reference_counters`, `folder_links`, `image_attachments`, `checklist_items`, `checklist_assignments`). `platform.idempotency_records` is used by partner creation and by order and project creation. No partner, order, or project rows are seeded. There is no financial posting key, no row lock, and no per-module database role. The coordination workflows are the company-settings save, the order details save, and project creation. From W5 the order save commits image order with file lifecycle changes. From W6 the same order save also replaces the checklist tree. From W9, `CreateProjectWorkflow` commits the project, team, folder references, and image attachments together. A project folder link uses nullable `project_id` with exactly one owner.
- W9 adds the projects list, creation workspace, and full project details. Pricing, payments, calculators, reports, Explorer integration, and partner history were not added. Later screens were not simplified into stand-ins. W8's normal-mouse drag check is still pending.
- Playwright. Component tests use Vitest and Testing Library.

## Prerelease

`D:\Lithograph ERP` was only read (package versions, and the prerelease session patterns reused by F3a). Nothing was built, run, migrated, or modified there.

## Blocking items

- **PR-01** is done. F1, F2, F3, F4, F5, F6, F7, P1, P2, W1, and W2 have no remaining acceptance blocker from this slice.
- W9 and P3 are done. **S1 — Manual agreed order price and receivable foundation** is the next slice and was not started. It waits on the AMD part of Q-32, Q-36, and Q-37, and on confirmation of P-35 and P-36; Q-04, the customer part of Q-05, and Q-34 are resolved (A-PRC-07…14). W10 still waits on Q-23. Q-03 is resolved (A-PRJ-05, A-PRJ-06). Q-08 drag targets are resolved (A-ORD-20, A-ORD-21). Q-35 is resolved. Q-09, Q-13, Q-27, and Q-28 are resolved (A-CMP-07, A-PRJ-04, A-GEN-13, A-NUM-01…02). No partner display number is stored. P-27 stays a proposal; the seven-day expiry covers partner creation and work creation, and it is not a default for financial postings. Q-22 is resolved (A-FIL-01…05). P-07 stays a proposal: employee rows are not inserted by migrations. Q-10 stays open: a cancelled child blocks project finish, and cancelling a child of a finished project is rejected. Q-11 stays open: orders are not reassigned between projects.
- P-05, P-06, and P-24…P-26 remain proposals. F3a documented its working choices above and did not mark them approved. P-11 remains a proposal; F4 records Access changes only. P-14 is still a proposal. W1 rejects every client and standalone/project change rather than only those with financial history.
- Open business questions are listed in `docs/spec/03_DECISION_REGISTER.md` §C. Q-22, Q-09, Q-13, Q-27, Q-28, Q-02, Q-03, Q-08, Q-35, Q-04, the customer part of Q-05, and Q-34 are resolved. Q-10 and Q-11 stay open.

## Known limitations

- Allow-listed bulk writes, including the session activity update, bypass tracked-write validation. The session touch stays outside the command runner. Its SQL predicate cannot revive a revoked or expired session or overwrite other session fields.
- The permission catalog is the nine §10.1 view and action codes, `reports.export`, the two Access administration codes, the five People employee codes, `files.upload`, `company.view_settings`, `company.edit_settings`, the four Partners codes, and the seven Work codes `work.view_work`, `work.create_work`, `work.edit_work`, `work.finish_work`, `work.reopen_work`, `work.cancel_work`, and `work.manage_order_types`. The five People codes, the two administration codes, `files.upload`, the two company settings codes, the four partner codes, and the seven work codes are enforced. `sales.view_selling_price` and `calculation.use` stay unenforced and say they are awaiting their screens. The other unenforced codes still say "Not used by a screen yet." Synchronization does not remove retired codes. When it newly links permissions to the Director role, it appends one history row and does not change users or sessions.
- Lock ordering is enforced by throwing only in Development and Testing. There are no row locks. Deadlocks can still happen; those requests get `CONFLICT_RETRY`. A lock timeout while an idempotency claim waits is `IDEMPOTENCY_IN_PROGRESS`.
- New API endpoints are authenticated unless they opt out. Health, setup, login, logout, and CSRF bootstrap are the anonymous exceptions. Administration endpoints also require `access.administer_users`, `access.administer_roles`, or either of those for the shared lists. The shell distinguishes 403 from session loss. The field-projection helper is not yet used by a business screen.
- Local Development and Testing may use HTTP cookies. Production cookies are always Secure. Nothing here detects a reverse proxy.
- The signed-in avatar uses the linked employee's initials and color when that link exists, and the username initials otherwise. There is no photo upload. Employee name, initials, and the login link do not grant permissions. There is no per-user permission exception and no row scope (Q-30).
- Login limiting is per remote address, not per username. Session rows are kept after expiry. Successful password rehash does not rewrite the stored hash.
- Starting the API with `Access:SynchronizeOnStartup` true writes the Director role and permission catalog into that database. It still does not create the director user. On a database that already has that user, startup does not change the password hash or session token hashes.
- Screenshot references were reviewed visually. The 21 PNGs are in `docs/beta-blueprint/references/`. The final full Orders dashboard and New order layouts are not among them (Q-02).
- Hiding a money amount in the shared display is not authorization. The backend must omit values the caller cannot see.
- File bytes and `files.stored_files` are not one transaction. Database-tracked deletion is retryable: a filesystem delete that fails leaves the row `deletion_pending`, and a later cleanup tries again. A crash after the file is renamed and before the row is inserted leaves a file with no metadata. Pending-row cleanup does not find those files. They need an explicit reconciliation procedure, and that procedure was not added in P1. Expired temporary rows, retained rows, and deletion-pending rows are removed only when an upload starts, at most 100 per call, not on a schedule. The company owner policy is registered. Work is not, so that owner type is rejected. Detach keeps the bytes as `retained` and does not restore uploader access. No restore of the database and `D:\LithographBetaFiles\dev` has been drilled.
- Idempotent commands are partner creation, quick client creation, and order and project creation. Those records use the seven-day `other` expiry. That lifetime is not a default for financial postings, whose duplicate protection must remain durable. Financial idempotency was not built. There is no background expiry. A retried work key can allocate a new reference number after seven days; a committed number is never reused. Nothing here is production-ready.

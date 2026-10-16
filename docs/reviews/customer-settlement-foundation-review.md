# Review — customer receipts, allocations, and settlement

Dispositions of the findings below are in `docs/reviews/customer-settlement-foundation.md` §15 and `docs/spec/modules/finance.md` §17. This report is otherwise unchanged.

Reviewed: `docs/reviews/customer-settlement-foundation.md` at commit `e9bf934`, with `docs/spec/modules/finance.md` §17, P-31 and P-59…P-65 in `03_DECISION_REGISTER.md`, `02` §8.4 and §9, and the M4a–M4d entries in `04_IMPLEMENTATION_PLAN.md`.

Method: source and design review only. No tests, migrations, or database commands were run for this review. "Confirmed" means the cited source lines were read. "Design" marks a gap that depends on how M4 is built.

Nothing here approves Q-33, Q-10, P-31, or P-59…P-65. Business choices are listed separately in §4 and are not answered.

## 1. Verdict

**Not ready for M4a implementation yet.** The direction holds: one receipt is one incoming movement, allocation moves no money, settlement is derived, and transfer authority is separate. The existing locks, runner, and idempotency can carry it. But four engineering gaps would produce wrong balances or wrong settlement if implemented as written, and the packet contains one arithmetic error.

Blockers before the named checkpoint:

| # | Blocker | Before |
|---|---|---|
| H1 | Effective history silently ignores any movement that is not a transfer or transfer correction | M4a |
| H2 | No code rejects a price reduction below allocated receipts. The packet speaks of that rule as if it were in force | M4b |
| H3 | The settlement reader cannot answer per record, and list filters assume one global value | M4c |
| H4 | The proposed refund-due treatment can leave the same 20,000 available twice, and it cannot close before M6 | M4d |
| H5 | Cross-row caps under Read Committed need row-locking triggers, not only deferred sums | M4b |

## 2. What holds (confirmed)

| Claim | Evidence | Result |
|---|---|---|
| Work locks precede Finance locks | `ModuleRank.Work = 7`, `Finance = 10`; `FinanceEntityOrder.Account = 1`, `Obligation = 2` (`CommandContracts.cs` 71–82, 195–200) | Holds |
| Price change locks work, then the receivable | `WorkAgreedPrice.cs` 49 and 294–304 lock the order (and project for a child); `FinanceAdministration.cs` 22 then locks `Receivable(ownerId)`; `OrderPriceWorkflow.cs` 63–72, `ProjectPriceWorkflow.cs` 42–44 | Holds. An allocation that locks account then obligation, and takes no Work lock, cannot form a cycle with it |
| Cancellation reaches Finance under the obligation lock | `OrderPriceWorkflow.cs` 179–185 and `ProjectPriceWorkflow.cs` 87–91 call `MarkCancellationPendingAsync`, which locks `Receivable` (`FinanceAdministration.cs` 66–79) | Holds. An allocation that re-reads `CancellationTreatment` under that lock sees a committed cancel |
| Customer cannot change after creation | `RejectRelationshipEdit` (`WorkAdministration.cs` 1402–1420) on project and order edit (195–199, 508–525) | Holds in application code. There is no database guard |
| Customer is company XOR contact; a child stores neither | `work_orders_shape_ck`, `work_projects_customer_ck` (`20261011070357_AddWorkCore.cs` 64, 150) | Holds |
| A representative is not a customer | `RequireRepresentativeAsync` (`WorkAdministration.cs` 778–815) | Holds |
| Project children have no price and no receivable | `WorkAgreedPrice.cs` 44–47; cancel of a child writes no Finance row (`OrderPriceWorkflow.cs` 182–185) | Holds |
| Claim before command, permanent financial key, 422 on changed payload, actor-scoped recovery | `CommandRunner.cs` 150–166, 234–259 | Holds |
| Recovery checks the resource type | `OrderPriceWorkflow.ResolveAsync` 157–161 | Holds. Receipt recovery must copy it |
| Completed is derived, not stored | `DerivedWorkStatus.For` (`WorkRules.cs` 75–93); no `CompletedAt` or `IsPaid` anywhere in `backend/src` | Holds. A receipt correction can move Completed back to Awaiting payment without a write to Work |
| `unavailable` never completes work | `WorkRules.cs` 91–92 | Holds |

## 3. Findings, by severity

### H1 — A receipt movement would be silently invisible to every balance (confirmed)

**Where:** `EffectiveHistory.ForAccount` adds a movement to `roots` only when `RootTransferId` resolves (`EffectiveHistory.cs` 70–82). `RootTransferId` returns `null` for a movement with no transfer id and no correction id (242–251). `EconomicEntry` requires a non-null `RootTransferId` and `CounterpartyAccountId` (30–39). `FinanceLedger.LoadAsync` loads transfers and transfer corrections only (`FinanceLedger.cs` 24–39). Four callers use that walk: account list and details (`AccountAdministration.cs` 185–187), transfer validation (`TransferAdministration.cs` 188–189), correction validation (`CorrectionAdministration.cs` 299–300), and `FinanceLedger.Signed`.

**Failure:** M4a adds a 50,000 receipt to bank account B with opening 0. If the walk is not widened, B still shows 0, the AMD total ignores the receipt, and a 50,000 transfer out of B is rejected as negative. Worse, a later receipt correction that removes that incoming is validated against a history that never contained it, so a transfer that relied on the receipt is not protected.

**Smallest fix:** in M4a, make the walk fail closed. An unknown purpose throws instead of being dropped. Generalize `EconomicEntry` to a source kind (transfer, transfer replacement, receipt, receipt replacement) with a nullable counterparty account and a nullable customer. Load receipts and receipt corrections in `FinanceLedger`. Every one of the four callers then sees receipts. Add a unit test that a movement with an unrecognized purpose throws.

### H2 — The holding rule for a reduction below allocations does not exist in code (confirmed)

**Where:** `EstablishOrAdjustReceivableAsync` adds `new amount − previous amount` as an adjustment with no comparison to anything (`FinanceAdministration.cs` 45–61). `02` §8.4 step 4 and finance.md §17 checkpoint 4 say the reduction "stays rejected". Nothing rejects it today, because allocations do not exist yet.

**Failure:** M4b ships allocations. Agreed 150,000, allocated 120,000. The Director changes the price to 100,000. The adjustment −50,000 commits. The remaining receivable is −20,000. Settlement (once M4c exists) reads a negative remainder, and 20,000 of receipts is neither credit nor refund due.

**Smallest fix:** the same M4b commit that creates allocation tables must, under the receivable lock, reject a new total below the allocated sum, for both order and project price workflows, and add a deferred row-locking trigger on `obligation_adjustments` that enforces `Σ adjustments ≥ Σ allocations` for a `customer_receivable`. M4b is not shippable without it.

### H3 — The settlement reader cannot be switched as described (confirmed)

**Where:** `ISettlementStateReader` has parameterless `ForStandaloneOrder()`, `ForProject()`, and `ForProjectChild()` (`SettlementReader.cs` 9–25). `WorkOrderList` reads one value per query (80–82, 135–136) and filters In progress with one global boolean (270–276). Project inclusion in Awaiting payment is one decision for all projects (`WorkOrderList.cs` 91). Hard-coded `Unavailable` also appears in `WorkProjectList.cs` 52–53, `WorkPartnerHistory.cs` 302, and `DashboardMove.cs` 290. Detail reads call the reader at `WorkAdministration.cs` 950 and 999.

**Failure:** replacing the registered class leaves every order with the same state. One settled order would make all finished standalone orders leave In progress (line 272), or none would.

**Smallest fix:** M4c needs a per-owner settlement source that composes into SQL: a Finance-provided `IQueryable` of `(owner id, state)` built from obligations, adjustments, and allocations, joined in the Work list queries, plus a per-id method for detail reads. Every hard-coded site above is replaced or justified. `DashboardMove` moves only unfinished orders, so its constant can stay if a test proves it never decides a finished order's column. The packet's "replace `unavailable`" undersells this; M4c is a query change across Work, not one class.

### H4 — The refund-due branch can double the excess and cannot close in M4 (design)

**Where:** P-64 and packet §10: "release 20,000 from the receivable; open one refund-due obligation of 20,000."

**Failure:** if "release" returns 20,000 to the contributing receipts' unapplied amount and a refund-due obligation is also opened, the 20,000 can be allocated to another order and still be refunded in M6. Separately, `02` §9.1 makes a record `outstanding` while a refund-due is open. There is no outgoing refund before M6, so a finished order with a refund-due stays in Awaiting payment indefinitely.

**Smallest fix:** the excess lives on the receipts in both branches. Customer credit releases allocation rows, so the receipts' unapplied amount rises by 20,000. Refund due moves those 20,000 of allocation from the receivable to the refund-due obligation (an allocation release plus an allocation to the new obligation, linked to the price version), so unapplied does not rise. The invariant is per receipt: allocations to receivables plus allocations to refund-due never exceed the receipt. Then either offer only customer credit in M4d, or accept that refund due keeps the record outstanding until M6. That second choice is a business decision (§4, B1).

### H5 — Deferred sums alone allow write skew (design)

**Where:** packet §6 says a deferred constraint trigger enforces the caps. The runner uses Read Committed (`CommandRunner.cs` 146).

**Failure:** two transactions each allocate the last 30,000 of one obligation from two different receipts. If an application bug skips the obligation lock, each deferred trigger sees only its own insert plus committed rows. Both pass. The obligation is over-allocated by 30,000.

**Smallest fix:** keep the advisory locks as the real serialization. Make each deferred trigger take `SELECT … FOR UPDATE` on the parent receipt row and the parent obligation row before summing. A row lock is not an update, so the receipt seal does not fire. Then the database check is sound even if a command forgets a lock. Test it with two raw connections inside the test guard.

### M1 — Customer match has no Finance-side key (confirmed)

**Where:** `Obligation` stores `Kind`, `OwnerId`, `Currency`, and cancellation fields only (`Obligation.cs` 21–36). The customer lives on Work rows.

**Failure:** an allocation command that trusts a client-supplied customer, or that compares against a representative, allocates company money to a person's order. A trigger in `finance` cannot check the match without joining `work`.

**Smallest fix:** add immutable `customer_company_id` / `customer_contact_id` to `customer_receivable` obligations (XOR check, Restrict foreign keys to `partners`), written by the price workflow from the locked Work row and backfilled once in the M4b migration. Receipts carry the same pair. The allocation trigger compares the pairs inside Finance. The representative is never read. A contact who moves companies (`PartnerAdministration.cs` 224) keeps personal obligations personal, and old company obligations stay with the company.

### M2 — The receipt correction model is underspecified for allocations (design)

**Where:** P-62 and packet §7. M3a stores replacement facts on the correction (`LedgerCorrection` 20–28).

**Failure:** if allocations reference the original receipt and the replacement facts live on a correction row, every cap must resolve the correction chain in SQL to find the current amount. A missed case leaves allocations on a voided receipt counted in settlement.

**Smallest fix:** a receipt replacement writes a new receipt row and links it with a correction row; the original stays sealed. Allocations always reference one receipt row. Invariant: a superseded or voided receipt has zero net allocation at commit. Settlement can then sum allocations without walking chains. Which facts may change:

| Change | Allocations |
|---|---|
| Account or business date only | Carried to the replacement row in the same command (release on old, allocate on new). Account history validated for both accounts |
| Amount up, or down but not below the allocated total | Carried forward unchanged |
| Amount down below the allocated total | Rejected unless the command states the reduced allocation set |
| Customer | Not a replacement. Void, which releases every allocation, then record a new receipt |
| Void | Every allocation released in the same command; the released amount does not become credit, because the receipt no longer exists |

A void or replacement that would make a later effective balance negative is rejected, as P-55 does for transfers. A correction is a recording fix; money actually returned is an M6 outgoing.

### M3 — The order-screen entry needs one command (design)

**Where:** packet §4 lists record, allocate, and correct as three commands. A-FIN-02 requires the order or project screen and Transactions to create the same records.

**Failure:** from an order, the user records 70,000 and the response is lost before the allocation call. The receipt exists unallocated. The user, seeing "Payment outstanding", records again from Transactions. Two receipts for one payment.

**Smallest fix:** `finance.record_customer_receipt` accepts an optional initial allocation set in the same transaction and fingerprint. Both screens use that one command type. Separate allocation stays for later application. Recovery of the receipt key returns the receipt and its allocations, so the client sees that it was already applied.

### M4 — Permission rules contradict each other and leak through account history (confirmed in the proposals)

**Where:** P-60 lets record use `finance.record_customer_receipts` plus `finance.view_accounts` only. P-61 makes receipt amounts and identifiers require `finance.view_customer_money`. `ViewCustomerMoney` is not enforced (`PermissionCatalog.cs` 77–83). An account history line shows amount and, today, a counterparty account.

**Failure:** a recorder without customer-money view cannot read the receipt they created, so replay and recovery have nothing allowed to return. In the other direction, an account viewer reading history would see "Receipt from ACME, order 2026-014" unless the line is projected.

**Smallest fix:** record requires record authority, account view, and customer-money view. Allocate requires allocate authority, customer-money view, and `work.view_work` (targets are orders and projects). Account history shows a receipt line as "Customer receipt" with amount and balance to account viewers; customer, order, and allocation fields require customer-money view. Whether account viewers may see the customer's name at all is a business decision (B4). Transfer authority grants none of this.

### M5 — M4d needs receipt locks before the obligation lock (design)

**Where:** `EstablishOrAdjustReceivableAsync` takes the receivable lock first (`FinanceAdministration.cs` 22). Releasing allocations changes receipts' unapplied amounts, which allocations and corrections serialize on account (or receipt) locks taken before obligations.

**Failure:** taking an account lock after the receivable lock violates `LockPlan` and is rejected. Not taking it lets a concurrent receipt correction void a receipt whose allocation the price change is releasing.

**Smallest fix:** add `FinanceEntityOrder.Receipt` between Account and Obligation (renumber Obligation). Allocation locks receipt then obligations, and does not need the account lock because it moves no money. Receipt correction locks accounts, receipt, then obligations. M4d reads the allocation set unlocked, locks those receipts, then the receivable, re-reads, and returns 409 `CONFLICT_RETRY` if the set changed. M4b's holding check needs only the receivable lock.

### M6 — Allocation to a cancellation-pending obligation is undefined (design)

**Where:** A-PRC-14 keeps the receivable and marks treatment pending. Q-10 decides the receivable. Nothing in P-59…P-63 says whether new allocation to it is allowed.

**Failure:** money is applied to a cancelled order whose receivable M6 may write down to zero. The write-down then meets H2's guard and fails, or forces an unplanned credit.

**Smallest fix:** M4b rejects new allocation to a `pending` obligation and keeps existing allocations. Whether that is the right business rule is B6.

### M7 — A settled project with a cancelled child falls out of every view (confirmed)

**Where:** `FinishProjectAsync` rejects any cancelled child (`WorkAdministration.cs` 280–292). A-ORD-16 removes a settled project from Awaiting payment. `DerivedWorkStatus.For` needs finished work for Completed.

**Failure:** after M4c, a project with one cancelled child is fully paid. It leaves Awaiting payment, it can never be finished, and it never shows Completed.

**Smallest fix:** M4c either waits for the P-65 part of Q-10, or ships with an explicit "Settled · work cannot be finished (cancelled child)" status in the all-orders view. Do not change `FinishProjectAsync` in M4 without that decision. Cancellation does not erase the receivable; settlement still counts it.

### L1 — The near-ceiling arithmetic in the packet is wrong (confirmed)

**Where:** packet §1, `IMPLEMENTATION_STATUS.md` line 31, and the M4 Evidence line of `04_IMPLEMENTATION_PLAN.md`.

10 × 999,999,999,999 = 9,999,999,999,990. 10,000 × 999,999,999,999 = 9,999,999,999,990,000, which is 9,999 below 9,999,999,999,999,999. "A few maximum movements" cannot reach the ceiling.

**Recommended test strategy:**

1. Keep the domain walks in `EffectiveHistoryTests` (`NearTheCeiling_…`, `UpperBound_…`). They prove the rule.
2. One opt-in integration test, behind the existing test-database guard, seeds a valid ledger set-based in SQL: 10,000 source accounts each opening 999,999,999,999, one target account opening 0, and 10,000 well-formed transfer pairs that move each source's full balance to the target. Every shape trigger stays active; sources end at 0. The target is then 9,999 below the ceiling.
3. Through the real HTTP command: a receipt of 10,000 to the target is rejected and writes nothing; a receipt of 9,999 succeeds and the balance equals the ceiling exactly; a correction that would add 1 is rejected.
4. Reset only `lithograph_beta_test` afterward.

Do not lower the production ceiling, add a test-only cap, or disable a trigger. Do not use the browser.

### L2 — Correcting a receipt can un-complete work silently (confirmed derived behavior)

Because Completed is derived, voiding the receipt that settled a finished order returns it to Awaiting payment on the next read. That is correct accounting. Whether the user must confirm it, and whether Work should log it, is B8. Logging into Work needs a coordination workflow; Finance must not write `work`.

### Follow-up defect — opening another transaction discards a dirty draft (confirmed, UI only)

**Where:** `CashBankTransfers.tsx` 148 (row Open: `setRecording(false); setSelected(transfer);`) and 126 (Record transfer: `setSelected(null); setRecording(true);`). The `key={selected.id}` remount (168–169) prevents a leak, which the component test confirmed, but the user loses a typed correction draft with no Stay or Leave. Line 148 also drops a dirty new-transfer draft.

**Fix:** route both selection changes through the same pending-dialog as Close: if the open panel is dirty, store the intended selection, ask Stay or Leave, and change selection only on Leave. Add a component test that Open on another row while dirty shows the dialog and Stay keeps the draft. This is separate from M4 and does not block the financial design.

## 4. Business decisions (not answered here)

| ID | Decision | Recommendation for the user to consider | Blocks |
|---|---|---|---|
| B1 | Q-33 treatments | Director chooses in the price command. Customer credit is safe in M4d. Refund due keeps the record outstanding until M6 pays it; either accept that or defer refund due to M6 | M4d |
| B2 | Which allocations release when several receipts contributed (30,000 cash + 90,000 bank, release 20,000) | Latest allocation first by default, shown before confirmation, with the Director able to choose. It matters for M6 refund limits (A-FIN-11) | M4d |
| B3 | Q-10 finish rule (P-65) | A cancelled child stops blocking finish when every other child is finished. Charges and write-downs stay M6 | M4c or an explicit interim status (M7) |
| B4 | P-31 and account-history identity | Confirm P-31 as written. Decide whether account viewers see the paying customer's name or only "Customer receipt" | M4a (history), M4c (label) |
| B5 | Authority (P-60) | Separate record and allocate codes, granted to the Director role only; record also needs customer-money view. Receipt correction Director-only | M4a |
| B6 | Eligible parties and obligations | Allow receipts only from a party that is a client at recording; keep history for inactive parties; reject new allocation to `pending` cancellation obligations | M4a, M4b |
| B7 | Customer change in a correction | Void plus new receipt, never a replacement | M4a |
| B8 | Correction that un-completes work | Show a warning naming the affected work; no extra approval | M4b |

## 5. Engineering corrections required in the packet before M4a

1. Widen and fail-close the effective-history walk (H1).
2. Receipt replacement as a new receipt row; superseded receipts carry zero net allocation (M2).
3. Record command with optional initial allocations used from every screen (M3).
4. Permission matrix made consistent; history projection for account viewers (M4).
5. `FinanceEntityOrder.Receipt` and the M4d pre-read lock pattern (M5).
6. Correct the ceiling arithmetic and adopt the seeded-ledger test (L1).
7. Move the price-reduction guard and adjustment trigger into M4b explicitly (H2).
8. Rewrite M4c as a per-owner query change with the listed call sites (H3).
9. Define the refund-due branch as an allocation move, not a release (H4).

## 6. Database integrity and direct tests

Required in the migrations that introduce each table:

- `customer_receipts`: customer XOR pair with Restrict foreign keys; currency `AMD`; whole amount 1–999,999,999,999; unique (actor, key); before-update-or-delete seal; deferred trigger requiring exactly one incoming `customer_receipt` movement with the same account, amount, and date.
- `finance_movements_parent_ck`: exactly one parent (transfer, transfer correction, receipt, or receipt correction), with purpose and leg role matching that parent.
- Receipt corrections: target XOR, unique filtered indexes for one correction per target, deferrable self-link, as M3a.
- Allocations: append-only rows with non-zero delta and a cause (allocate, release, correction, price change); seal; deferred row-locking trigger enforcing per (receipt, obligation) net ≥ 0, per receipt net ≤ amount (0 when superseded), per obligation net ≤ Σ adjustments, obligation kind customer receivable or refund due, customer pair equal.
- Obligation customer pair: immutable once set; backfilled for existing receivables.
- `obligation_adjustments` trigger: Σ adjustments ≥ Σ allocations for customer receivables.

Direct tests inside the test guard: each trigger rejects one hand-written bad insert at commit; update and delete of a receipt, movement, or allocation are rejected; two raw connections cannot jointly over-allocate; a cross-customer allocation is rejected; a supplier-payable target is rejected.

Coherent reads: receipt amount, allocated, unapplied, receivable remaining, and account balance come from one `ReadSnapshotAsync` (Repeatable Read). List settlement uses the same allocation sum in SQL.

## 7. Acceptance matrix

| # | Scenario | Expected | Checkpoint |
|---|---|---|---|
| 1 | Receipt of 50,000 to bank | One movement; balance +50,000; total +50,000; fully unapplied | M4a |
| 2 | Same key and payload twice / changed payload | One receipt / 422 | M4a |
| 3 | Void an unallocated receipt after a later transfer spent it | Rejected; nothing written | M4a |
| 4 | Unknown movement purpose in the ledger | Walk throws | M4a |
| 5 | Agreed 150,000; 30,000 cash and 50,000 bank allocated | Remaining 70,000; settlement still unavailable | M4b |
| 6 | One 80,000 receipt split 50,000 / 30,000 across two orders of one customer | One movement, two allocations | M4b |
| 7 | Allocate a company receipt to the representative's personal order | Rejected | M4b |
| 8 | Two concurrent allocations of the last 30,000 | One commits; one 409 or rejected | M4b |
| 9 | Allocate during a concurrent price reduction | Serialized on the receivable lock; never negative remaining | M4b |
| 10 | Reduce 150,000 to 100,000 with 120,000 allocated | Rejected with a clear message | M4b |
| 11 | Correct an allocated receipt's account | Allocations carried in the same command; both accounts validated | M4b |
| 12 | Void an allocated receipt | Allocations released together; no credit left | M4b |
| 13 | Record from the order screen with a lost response | Recovery returns the receipt and allocation; no second receipt | M4b |
| 14 | Project receipt | Allocated to the project obligation only; child orders have no payment route and stay `not_applicable` | M4b, M4c |
| 15 | Receipt before any price | Unapplied; order `not_priced` | M4c |
| 16 | Finish with 70,000 remaining, then receive 70,000 | Awaiting payment, then Completed; neighbors unaffected in the same list | M4c |
| 17 | Void the receipt that completed an order | Returns to Awaiting payment | M4c |
| 18 | Lose customer-money view, account view, or Director membership before replay or recovery | 403; no amounts; another actor's key 404 | M4a–M4c |
| 19 | Account viewer reads history with a receipt | Amount and balance only, per B4 | M4a |
| 20 | Near ceiling seeded ledger | 10,000 rejected, 9,999 accepted, ceiling exact | M4a or M4b |
| 21 | Price below allocations with the approved Q-33 treatment | Price, adjustment, and treatment atomic; excess counted once | M4d |

## 8. Recommended checkpoint boundaries

- **M4a — receipts and their unallocated correction.** Generalized walk, receipt tables, receipt correction (void, replacement row, customer change by void). Entry from Cash & Bank only. Settlement unchanged. Stops cleanly: receipts carry their customer pair, so M4b can allocate them.
- **M4b — allocations.** Obligation customer pair and backfill, allocation rows and triggers, the price-reduction guard and adjustment trigger in the same migration, allocated-receipt correction, record-with-allocation from order and project screens. Settlement stays `unavailable`; the payments card may show amounts to customer-money viewers. Stops cleanly: no route can reduce a price below allocations.
- **M4c — settlement.** After P-31 and either B3 or the interim status in M7. Per-owner query source and every listed call site.
- **M4d — price below allocations.** After Q-33 and B2. Customer credit first; refund due only per B1.

No interim route bypasses a later checkpoint: there is no order-screen receipt before M4b, no settlement before M4c, and no reduction below allocations before M4d.

## 9. Stopping point

This review does not implement payments. Supplier payments, refunds, fees, in-transit transfers, salaries, employee settlements, and reconciliation stay out. The next step is the user's decisions in §4 and a packet revision for §5, then M4a.

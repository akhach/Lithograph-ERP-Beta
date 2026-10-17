# Customer-settlement implementation review (M4a–M4c)

Date: 17 October 2026. Scope: the implemented customer-settlement chain through commit `13c5624`. Reviewer: Opus audit. Not production-ready.

Inputs: `m4c-settlement-review-handoff.md`, `customer-settlement-foundation-review.md` (kept unchanged; its findings H1–H5, M1–M7, L1–L2 and B1–B8 remain the design-review record), `03_DECISION_REGISTER.md` revision 3.27, `modules/finance.md` §17, migrations `20261016195214_AddUnallocatedCustomerReceipts` and `20261016205818_AddCustomerReceiptAllocations`, and the receipt, allocation, price, settlement, Work and UI code they name. Calculator internals and the rest of the repository were not reviewed. No screenshots were regenerated.

## Disposition — 17 October 2026

The findings below are the review record and stay unchanged. This disposition records the correction. None of G1–G4 is approved.

| Finding | Result |
|---|---|
| M1 | Fixed. Both allocation of an existing receipt and receipt creation with an initial allocation reload the obligation after the receivable lock and return 400 with the pending-allocation message. Nothing is committed. |
| M2 | Blocked by G2. The command still does not commit. The retained test proves neither a preserved allocation nor a released one was written. It does not treat HTTP 500 as the contract. |
| M3, L2, L3 | Fixed. `finance.allocation_serial` and `finance.obligations.allocation_epoch` serialize the caps. A non-key update takes `FOR NO KEY UPDATE`, which does not deadlock with the insert's foreign-key `FOR KEY SHARE`. Read Committed sees the committed sum after the wait. Repeatable Read aborts with `40001` if the epoch changed after the snapshot. A negative receipt-and-obligation pair is rejected. |
| M4 | Fixed. An account-only reader gets the effect `Customer receipt` and no unapplied amount, on the list, the details, and the account history. Recovery of a receipt requires recording permission, so that reader receives 403 and no receipt facts. |
| L1 | Fixed. A correction cannot commit while the target's allocation net is not zero. A release in the same transaction can. The correction command remains the writer of that release. |
| L4 | Not changed. A trigger `P0001` is still a database rejection. Mapping every `P0001` would hide the blocked G2 case. `40001` is a retryable 409. |
| L5 | Fixed for the receipt correction only. Work locks are taken before finance locks, in project-then-order order, and the finished mark is read again after those locks. |
| L6 checkbox | Fixed. Changing the correction reason, account, customer, amount, date, or note clears the outstanding confirmation. A response that no longer asks for it clears it too. Checking the box does not clear it. |
| L6 other notes | Not changed. The unbounded correction load and the client-role check stay as reviewed. G4 is not decided. |
| L7 | Fixed. A recorded purchase still creates its payable and adjustment, and the account-movement count does not change. |
| G1–G4 | Open. See the decision table below. |

### Decision table

These questions are copied from the review. They are not approved.

| Question | Existing rule | Ambiguity | Options and example | Recommendation | Operation that stays blocked |
|---|---|---|---|---|---|
| G1. Cancellation pending with remaining zero. Returning `unavailable` is an implementation choice recorded in revision 3.27, not an approved rule. The rest of Q-10 is open. Its visible effect is small: Cancelled derived status still wins, and Customer payments shows the reserved sentence. It is coherent as a fallback. It is not approved here. | Q-10 is open. Revision 3.27 records `unavailable` for this case and does not approve it. | A cancelled order priced at 10,000, allocated 10,000, then cancelled, has remaining zero and cancellation pending. Calling that settled would say the cancellation was financially closed. | Keep `unavailable`, or define it as settled once the remainder is zero. Example: the 10,000 allocation stays and the order is Cancelled. Settled would add a second label the rule does not give. | Keep `unavailable` until Q-10 is answered. Do not call the work settled and do not zero the receivable. | No new operation. The settlement label for this case stays the recorded fallback. |
| G2. Carried-forward allocations on a pending receivable. A-FIN-22 forbids new allocations to a pending receivable. Whether a same-customer correction's kept allocation is "new" decides the fix for M2. | A-FIN-22 rejects a new allocation to a cancellation-pending receivable. A release of an existing allocation is still allowed. | Receipt of 10,000 allocated to an order, then the order is cancelled, then the receipt is replaced onto another account for the same customer and the same 10,000. The replacement would insert a positive allocation on the pending receivable. | Treat that positive delta as a new allocation and reject it, or treat the matched correction as the same allocation and let it move. The first leaves the 10,000 on the original receipt. The second puts it on the replacement. | Treat the positive delta as a new allocation and reject it with the existing pending message. Do not release it automatically. | Same-customer replacement of a receipt that still has an allocation on cancellation-pending work. |
| G3. A project whose children are all cancelled. Under A-CMP-08, every non-cancelled child is finished, so `FinishProjectAsync` allows finish when there are none. Confirm that this is intended. | A-CMP-08 lets a project finish when every non-cancelled child is finished. A cancelled child does not change the project price. | A project whose only child was cancelled has no non-cancelled child left. The current command allows finish. | Allow that finish, or require at least one finished child. Example: one child, cancelled, project price unchanged. Finish records the project finished. | Confirm the current reading of A-CMP-08. Do not add a new block without that confirmation. | None. The command already follows the written rule. The confirmation itself is open. |
| G4. A customer who lost the client role. A-FIN-22 covers inactive customers. It does not say whether a payer who is no longer a client may have a same-customer receipt corrected (L6). | A-FIN-22 lets an inactive customer pay. It does not mention loss of the client role. | A company pays, then the client role is removed. A same-customer correction of the account or the date calls `RequireCustomerAsync` and rejects the company. | Keep that rejection, or allow the correction because the receipt already names that payer. Example: 500 AMD cash, client role removed, replace onto the bank for the same company. | Allow the same-customer account, date, or amount correction. Do not treat it as a new customer. | Same-customer receipt correction after the payer loses the client role. The current rejection stays until this is decided. |

## Disposition — G1–G4 approved, 17 October 2026

This disposition supersedes the G1–G4, M2, L4, and L6 rows in the disposition above. The findings in the sections below stay the review record. This is not a production-ready claim. Charges, receivable write-down, and refund authorization stay open in Q-10. M4d has not started.

| Finding | Result |
|---|---|
| M1 | Fixed in `adc6a9f`. |
| M2 | Fixed. A-FIN-24 rejects the positive carry in `RestateAllocationsAsync` after the locks and the fresh read. The command returns 400 `keptAllocations` and writes nothing. An explicit allocation release can precede an otherwise valid correction. |
| M3, L2, L3 | Fixed in `adc6a9f`. |
| M4 | Fixed in `adc6a9f`. |
| L1 | Fixed in `adc6a9f`. |
| L4 | Recognized finance trigger messages now map to the matching business validation. An unrecognized `P0001`, including “An allocation has no obligation.”, stays unmapped. `40001` stays the retryable 409 with rollback. The response does not include SQL or the driver text. |
| L5 | Fixed in `adc6a9f`. |
| L6 checkbox | Fixed in `adc6a9f`. |
| L6 correction load | Fixed. One receipt or transfer read walks that chain through the existing target and replacement indexes. The ledger seeds from the requested account’s movements. There is no new index and no migration. |
| L6 client role | Fixed. A-FIN-25 allows the same stored customer after the Client role ends. A different customer still uses the current eligibility check. A new receipt for an ineligible customer stays rejected. |
| L6 finish read | Deferred. `FinishProjectAsync` still returns `ReadProjectAsync` outside `ReadCoherently`. The detail page reloads. This pass does not change that read. |
| L6 unused settlement constant | Deferred. `DashboardMove` still receives the unused `unavailable` constant and does not use it to hide cards. |
| L7 | Fixed in `adc6a9f`. |
| G1 | Fixed. A-SET-02 approves `unavailable` while cancellation treatment is pending and remaining is zero. The price, receivable, and allocations stay. Cancelled derived status keeps its precedence. |
| G2 | Fixed by the M2 row. A-FIN-24. |
| G3 | Fixed. A-CMP-08 confirms that every cancelled child allows an explicit finish by the existing finish authority. There is no automatic finish and no Director-only permission. Price, debt, allocations, and settlement stay unchanged. An unfinished non-cancelled child still blocks finish. |
| G4 | Fixed by the L6 client-role row. A-FIN-25. Historical eligibility does not bypass A-FIN-24. |

## Verdict

**Acceptable after corrections.** The money model holds. A receipt raises one account once, allocation and release move no money, every price path is guarded with full rollback, settlement is classified in SQL before pagination, and the permission split matches A-FIN-20 and A-FIN-21 in every route checked except one receipt projection.

Four medium defects need fixing before M4d builds price-reduction releases on the same locks and triggers:

- two application paths return a generic 500 for a rejection the database already made (M1, M2);
- the database cap relies on Read Committed, which the trigger does not enforce (M3);
- the account-only receipt projection reports an unapplied amount that is not true (M4).

None of them lets money be over-allocated through the application. Three were reproduced in this audit.

## Findings

Severity is about consequence through the shipped application. "Reproduced" means a test written for this audit ran and showed the behavior. "Inspected" means the conclusion comes from reading the code.

### M1. An allocation queued behind a cancellation returns 500 instead of a definite rejection — reproduced

`ReceiptAdministration.Allocations.cs`, `PostAllocationAsync` (lines 80–93) and `PrepareInitialTargetsAsync` (lines 148–154), both through `LoadObligationsAsync` (lines 409–419).

The command loads the obligations as tracked entities, waits on the receivable advisory locks, then loads them again. EF Core identity resolution returns the already-tracked instances without refreshing them, so a cancellation that committed during the wait is invisible. `RejectAllocationTarget` and the pending check at line 171 see `CancellationTreatment = none` and accept the line. At commit, `finance.reject_allocation_overflow()` rejects the positive delta on the pending receivable with P0001. `CommandRunner.MapConflict` maps only 40P01 and 55P03, so `ErrorHandling` returns 500 `INTERNAL_ERROR`. `receiptRecovery.classifyReceiptFailure` treats 500 as uncertain, and the UI says the receipt may still be saving.

Integrity holds: nothing commits and the idempotency claim rolls back. The defect is that A-FIN-22's rejection reaches the user as an uncertain failure. Totals and nets are fresh queries, so only the tracked cancellation state is stale. On the order and project screens (receipt with first allocations), the recovery check then finds no receipt, because nothing committed.

Scenario: a receipt is unapplied. A Director cancels the order while another user allocates that receipt to it. The cancel holds the receivable lock, the allocation waits, the cancel commits, and the allocation fails with 500.

Smallest correction: load obligations with `AsNoTracking()` in `LoadObligationsAsync`, or call `ChangeTracker.Clear()` / `Entry(...).ReloadAsync()` after the receivable locks. Add the reproducer as a regression that expects 400 with `AllocationRules.PendingMessage`.

### M2. Replacing a receipt allocated to an order cancelled later returns 500 — reproduced

`ReceiptAdministration.Allocations.cs`, `RestateAllocationsAsync` (lines 186–241); `ReceiptAdministration.cs`, `PostCorrectionAsync` (from line 234).

A same-customer replacement (wrong account, amount or date) carries the existing allocations forward. The target's rows are released, and the replacement gets positive `correction` rows. `RestateAllocationsAsync` does not check the obligation's cancellation treatment. The trigger rejects every positive delta on a pending receivable regardless of kind, so the correction fails at commit with 500. Nothing commits.

The only path that works is to release the allocation first and then correct. That loses the allocation, and the screen gives no hint that this is needed.

Smallest correction: decide whether a carried-forward allocation is a new allocation under A-FIN-22 (business gap G2), then make the application and the trigger agree.

- If it is new, reject in `RestateAllocationsAsync` with a field error naming the obligation. Recommend `keptAllocations` with zero for that obligation.
- If it is not new, exempt `kind = 'correction'` deltas from the pending check in the trigger, but only when they are matched by an equal release on the superseded receipt in the same transaction.

Either way, the 500 must become a 400.

### M3. The database allocation cap is not safe outside Read Committed — reproduced

Migration `20261016205818_AddCustomerReceiptAllocations`, `finance.reject_allocation_overflow()` (lines 286–350) and `finance.reject_receivable_below_allocations()` (lines 365–387).

The triggers lock the receipt and obligation rows with `FOR UPDATE`, then sum. That is correct only when each statement takes a fresh snapshot, which is Read Committed. Under Repeatable Read or Serializable, the sum uses the transaction snapshot. A competing allocation that committed after that snapshot is not counted. The row lock does not raise a serialization failure, because the competitor only locked the row and did not update it.

The reproducer took a Repeatable Read snapshot, committed a 100 allocation from a second Read Committed connection, then inserted a second 100 allocation in the first transaction and committed. The obligation, with a total of 100, ended with net 200. Both commits succeeded.

The application is not affected today: allocation commands run in Read Committed behind advisory locks, and `ReadSnapshotAsync` never writes. But `finance.md` §17.4 presents the triggers as the backstop for writes that skip the advisory locks, and this is the case where they do not hold. M4d's price-reduction release adds another writer to the same tables.

Smallest correction: in both trigger functions, `RAISE` unless `current_setting('transaction_isolation') = 'read committed'`. That needs a new migration in an authorized slice. Alternatively, document the backstop as Read Committed only and add a regression. The check is the smaller and safer change.

### M4. Account-only receipt readers see "Unapplied" and the full amount as unapplied — inspected

`ReceiptAdministration.cs`, `Project()` (lines 733–752); `CashBankReceipts.tsx` line 477.

For a caller without `finance.view_customer_money`, `allocated` is forced to zero. So `effect` is `Unapplied`, and `UnappliedAmount` is the full amount (line 752: `customer ? … : current ? amount : "0"`). The Cash & Bank list prints "Unapplied 10,000 AMD" for a receipt that is fully allocated.

This is false. It also contradicts A-FIN-20, which limits an account viewer to the amount, the date and the generic label, and keeps allocation state behind customer-money visibility. Nothing true leaks, because the value is constant, but the screen states something about allocation that the caller may not see. The handoff and `IMPLEMENTATION_STATUS.md` list this as unchanged from M4b. It is a defect, not a limitation.

Smallest correction: for `!customer`, return `UnappliedAmount = null` and an effect of "Customer receipt" for current receipts. Keep Voided and Superseded, because they are account-history facts. Line 477 already falls back to `effect` when the amount is null. Extend the permission-omission test to assert both fields.

### L1. Nothing in the database stops a receipt correction from voiding an allocated receipt — inspected

Migration `20261016195214_AddUnallocatedCustomerReceipts`, `finance.reject_incomplete_receipt_correction()` (constraint trigger at line 512).

The correction shape trigger checks the offset, the replacement match and cycles, but not allocations. The allocation trigger requires net zero on a superseded receipt only when an allocation row is inserted. A direct `receipt_corrections` insert with its offset movement and no release rows therefore commits, and leaves allocations on a voided receipt. Settlement keeps counting them.

The application is serialized: corrections and allocations both take the receipt advisory lock, and `RestateAllocationsAsync` re-reads the nets after the receivable locks. So this is only a backstop gap.

Correction: add a deferred constraint trigger on `receipt_corrections` that requires the target's allocation net to be zero at commit, under the same isolation check as M3.

### L2. The trigger does not enforce net ≥ 0 per receipt and obligation pair — inspected

`finance.reject_allocation_overflow()`. The foundation review (§6) asked for a per-pair floor. The trigger checks the receipt total and the obligation total, but not the pair. A direct release from receipt A against obligation X, offset by an allocation from A to Y, can leave A→X negative while both totals stay in range. The application checks the pair (`PostAllocationAsync` lines 122–128, `RestateAllocationsAsync`).

Correction: add the pair sum to the same trigger. It is the same locks and one more aggregate.

### L3. The trigger's row lock mode causes the deadlock instead of a serialized rejection — inspected

`finance.reject_allocation_overflow()` (lines 286, 295); `finance.reject_receivable_below_allocations()` (line 365).

The insert's foreign-key checks take `FOR KEY SHARE` on the receipt and obligation rows immediately. The deferred trigger then asks for `FOR UPDATE`, which conflicts with another transaction's `KEY SHARE`. Two unlocked inserts each hold `KEY SHARE` and wait for the other's `FOR UPDATE`, which deadlocks.

`FOR NO KEY UPDATE` does not conflict with `KEY SHARE`, and still serializes the two triggers against each other. The second would then see the first commit and raise the cap message, which is what the `lockFirst` case of `AllocationOverflow_RejectsCompetingDatabaseTransactions` shows today. The adjustment trigger also takes the obligation row lock before it checks `kind`, so supplier-payable adjustments take a lock they do not need.

The deadlock is safe: one transaction aborts, both rows do not commit, and through the application it maps to 409 `CONFLICT_RETRY`. A retry with a new key is correct, because nothing was claimed. Correction: `FOR NO KEY UPDATE`, and check `kind` before locking. Then tighten the unlocked test to expect the cap message only.

### L4. Commit-time trigger rejections reach the user as "may still be saving" — inspected

`CommandRunner.MapConflict` (line 273); `ErrorHandling.cs` (lines 38–42); `receiptRecovery.ts` (line 35).

Every P0001 raised by the finance triggers at commit becomes 500. After M1 and M2 are fixed, the application should not reach these, but any future gap will look uncertain rather than rejected. Correction, optional: map P0001 from the known finance trigger functions to a definite 409 or 400 with a generic message, and keep the rollback.

### L5. The finished-work warning is checked without the Work lock — inspected

`WouldLeaveFinishedOutstandingAsync` (lines 376–407) reads `IFinishedWorkLookup` while holding finance locks only. A finish that commits between that read and the correction commit is not warned about. The money effect is still correct. The miss is a confirmation that A-FIN-23 requires. It is a narrow window, so either accept and document it, or take the Work owner lock in rank order before the finance locks.

### L6. Smaller observations — inspected

- `ReceiptAdministration.ReadOneAsync` (line 526) and `FinanceLedger` (lines 26, 38) load every receipt correction and transfer correction for one read. That is fine at beta volume, but it grows without bound. Filter to the chain or account.
- `WorkAdministration.FinishProjectAsync` returns `ReadProjectAsync` (line 294) outside `ReadCoherently`. The result can pair a price and a settlement from different moments. The detail page reloads afterward.
- `PostCorrectionAsync` line 301 re-runs `RequireCustomerAsync` for a same-customer replacement. If the customer lost the client role after paying, a same-customer account or date fix is rejected. See G4.
- `CashBankReceipts.tsx` (lines 672, 840–841) shows the outstanding confirmation only while that field error is present, but keeps `outstandingConfirmed` in state. After a different validation error, the box is hidden and still checked, and the next submit carries the confirmation. Reset it when the field error disappears.
- `SettlementReader.cs` (`UnavailableSettlementReader`) and `DashboardMove` still carry `unavailable`. `DashboardMove` rejects finished and cancelled work before using it, so the value decides nothing. This is unused surface, not a defect.

### L7. The full integration suite is not green — run

`dotnet test Lithograph.slnx -c Debug` failed 2 of 232 integration tests:

- `PurchaseRecordingTests.Recording_PreservesAmounts_RestrictsConfirmation_AndCreatesOnePayable`, line 140;
- `PurchaseRecordingTests.Recording_RollsBack_Replays_AndRecoversTheSamePurchase`, line 278.

Both fail because `QueryMissingAsync` (lines 412–428) still asserts that `finance.movements` does not exist. The table has existed since `20261016140655_AddImmediateAccountTransfers`. M4b fixed the same assertion in `PurchaseAllocationTests`.

This is outside the settlement chain and is a stale test, not a product defect. M4c reported a filtered run of 79 integration tests, not the whole suite, so this was not visible. Correction: drop the `finance.movements` clause, as M4b did.

## Checked without a defect

- **Price-reduction guard.**
  - The manual (`OrderPriceWorkflow`), calculation-acceptance and project (`ProjectPriceWorkflow`) paths all reach `FinanceAdministration.EstablishOrAdjustReceivableAsync`. It takes the receivable lock and rejects `nextTotal < 0 || nextTotal < allocated` inside the runner, so the price version, the adjustment and the idempotency claim roll back together.
  - `finance.reject_receivable_below_allocations()` is the database backstop, subject to M3.
  - Pricing cancelled work is rejected in `WorkAgreedPrice`.
- **Receipts and effective history.**
  - One receipt writes one incoming movement, and allocation rows never write movements.
  - Corrections post one offset and one replacement movement, and the shape triggers match them.
  - A wrong-customer replacement releases everything and copies nothing (A-FIN-23).
  - Every `ForAccount` caller (transfer, transfer correction, account, receipt, `FinanceLedger.Signed`) passes receipts.
  - A receipt movement without its record, or an unknown purpose, throws. Nothing disappears silently.
- **Allocation input.**
  - `NormalizeLines` rejects duplicate obligations.
  - Fingerprints cover the lines and `outstandingConfirmed`, so a changed payload under the same key is rejected.
  - A 409 `CONFLICT_RETRY` rotates the key and keeps the fields. That is safe, because the claim rolled back.
- **Settlement semantics.**
  - `CustomerSettlement.ForReceivables` and `ForOwnerAsync` follow `finance.md` §17.7 for `not_priced`, `outstanding`, `settled` and `not_applicable`.
  - Cancellation does not change the receivable (A-PRC-14, A-PRC-19).
  - The finished mark survives releases and corrections.
  - Completed stays derived.
  - The cancellation-pending-at-zero case is discussed in G1.
- **Query consumers.**
  - Order and project details read in one Repeatable Read snapshot.
  - `WorkOrderList.ClassifyOrders` and `ClassifyProjects`, `WorkProjectList` and `WorkPartnerHistory` classify in SQL with correlated subqueries, then count and page. There is no N+1 and no global constant.
  - A settled but unfinished project stays on the project list and is not counted as Awaiting payment.
  - The later-page classification test covers mixed states past page 1.
- **Authorization.**
  - `CanRecord`, `CanAllocate` and `RequireCorrectAsync` match A-FIN-21.
  - `ReadRecordedAsync` also requires allocate when the original key carried allocations.
  - Work-only callers get the label and no amount.
  - Customer-money-only callers get no account name or balance.
  - Transfer authority grants neither receipt permission.
  - Project children have no receivable and no receipt route (A-CMP-02).
  - Company-linked personal clients are eligible, and representatives are not customers (P-63).
  - Inactive customers can pay (A-FIN-22).
- **UI reloads.**
  - `OrderDetailsPage` reloads through `applyAcceptedOrder`. A receipt does not change the order version, so a dirty draft (fields, checklist, images, team) is kept.
  - `ProjectDetailsPage` sets only the project.
  - The calculator session and Cash & Bank drafts are separate state and are not touched.
  - Both pages include receipt activity in the leave guard and in `blocked`.
  - Recovery uses the original key.
- **Test history.** The M4b and M4c assertion changes were checked against the commits.
  - `Unavailable` became `Outstanding` or `NotPriced`.
  - The cancelled-child finish expectation changed (A-CMP-08).
  - `DoesNotContain("price")` was narrowed to specific field exclusions plus `not_priced`.
  - The `finance.movements IS NULL` assertion was dropped in `PurchaseAllocationTests`.
  - The receipt-customer filter was widened to P-63.
  
  Each change follows an approved rule. None weakens a protection without a reason. The competing-transaction test's unlocked case accepts a deadlock, which is honest about L3 rather than hiding it.

## Business-rule gaps (not coding defects)

These need a user decision. This review does not answer them.

- **G1. Cancellation pending with remaining zero.** Returning `unavailable` is an implementation choice recorded in revision 3.27, not an approved rule. The rest of Q-10 is open. Its visible effect is small: Cancelled derived status still wins, and Customer payments shows the reserved sentence. It is coherent as a fallback. It is not approved here.
- **G2. Carried-forward allocations on a pending receivable.** A-FIN-22 forbids new allocations to a pending receivable. Whether a same-customer correction's kept allocation is "new" decides the fix for M2.
- **G3. A project whose children are all cancelled.** Under A-CMP-08, every non-cancelled child is finished, so `FinishProjectAsync` allows finish when there are none. Confirm that this is intended.
- **G4. A customer who lost the client role.** A-FIN-22 covers inactive customers. It does not say whether a payer who is no longer a client may have a same-customer receipt corrected (L6).

## Smallest corrections, in order

1. M1: untracked or reloaded obligations after the receivable locks, plus a regression test expecting 400.
2. M2: after G2 is answered, reject in the application or exempt matched correction rows in the trigger. No 500 either way.
3. M4: account-only projection with no unapplied amount and the generic effect label, plus a test assertion.
4. M3, L1, L2, L3 in one migration in an authorized slice: an isolation check, a correction net-zero trigger, a per-pair floor, `FOR NO KEY UPDATE`, and the kind check before the lock. Update `finance.md` §17.4 to match.
5. L7: remove the stale `finance.movements` clause so the full suite can be the evidence.
6. Optional: L4 (map trigger P0001), L5 (Work lock or documented window), L6 items.

## Evidence

### Run in this audit

All database tests ran through `TestDatabaseGuard` against `lithograph_beta_test` only. The development database, the running Release API, the development frontend and `D:\Lithograph ERP` were not touched. No migration was added or run beyond the test fixture's existing guarded `MigrateAsync`.

- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Debug --filter "FullyQualifiedName~AuditReproducer"` from `backend`: exit 0, 3 passed, 0 skipped. Each test asserts the behavior observed at `13c5624`.
  - `AuditReproducer_ReplacingAReceiptAllocatedToACancelledOrder_FailsAtCommit` (M2): the correction returned 500 `INTERNAL_ERROR`. No correction row was written. The obligation net stayed 10,000. The account balances were unchanged.
  - `AuditReproducer_AllocationQueuedBehindACancellation_FailsAtCommit` (M1): a raw transaction held the receivable advisory lock. The cancel and the allocation both queued behind it, in that order, and the lock was released. The cancel returned 200. The allocation returned 500 `INTERNAL_ERROR`. The obligation net stayed 0.
  - `AuditReproducer_RepeatableReadWriterOverAllocatesPastTheTrigger` (M3): both raw inserts committed. The obligation net was 200 against a total of 100.
- `dotnet test Lithograph.slnx -c Debug` from `backend`: exit 1.
  - UnitTests: 319 passed.
  - IntegrationTests: 230 passed, 2 failed (L7), 0 skipped, 2 minutes 14 seconds. This run includes the three reproducers.
- `dotnet test tests/Lithograph.IntegrationTests/Lithograph.IntegrationTests.csproj -c Debug --no-build --filter "FullyQualifiedName~FreshDatabase_ReportsSetupRequired_AndHasNoUsers"`: 1 passed. It leaves the test database setup-required with no users, as M4c left it.

The reproducers are in `backend/tests/Lithograph.IntegrationTests/CustomerSettlementAuditReproducers.cs`, tagged `Category=AuditReproducer`. They pin defective behavior on purpose. A fix for M1, M2 or M3 should replace the matching test with a regression that asserts the corrected result.

### Inspected, not run

- M4, L1–L6 and the "checked without a defect" items.
- The deadlock mechanism in L3: the existing competing-transaction test does show a deadlock. The `FOR NO KEY UPDATE` remedy was not tried.
- The frontend behavior: `receiptRecovery.ts`, `WorkReceiptPanel.tsx`, `OrderDetailsPage.tsx`, `ProjectDetailsPage.tsx` and `CashBankReceipts.tsx` were read, and no frontend tests or browser were run.

### Reported by M4c, not repeated

- The browser session and screenshots in `frontend/evidence/m4c/`.
- The frontend lint, typecheck, Vitest and build results.

### Not covered by anyone

- The correction warning when completed work would become outstanding, in the browser.
- Dirty navigation during an uncertain receipt.
- Permission loss between submit and recovery, in the browser.
- The dashboard and partner history in the browser.
- The §17.8 near-ceiling fixture.

Missing browser coverage is a limitation here, not a finding.

## Can M4d proceed?

**Not yet.** M4d adds a Director-confirmed price reduction that releases allocations (A-PRC-20, A-FIN-19). It writes allocation rows inside the price command, under the receivable lock, and it relies on the same triggers.

- Fix M1 first. The same tracked-entity pattern would let the reduction act on a cancellation state read before its lock wait.
- Fix M3 and L3 first, so the database backstop and the deadlock behavior are settled before a new writer is added.
- Fix M4 at the same time, because M4d adds customer credit, which makes "unapplied" a visible balance.
- M2 needs G2 answered, but it does not block M4d's design.
- L7 should be fixed so M4d can report a full-suite result.

After those corrections and their regressions, M4d can start. M4d was not started in this audit.

# Customer receipts, allocations, and settlement

Status: **design revised after review `9357e2d`**. The approved behavior is `modules/finance.md` §17. M4a, M4b, and M4c are implemented. Customer credit is not. The M4c handoff is `m4c-settlement-review-handoff.md`. Sections 3–9 and 12–13 below are the proposal that was reviewed. Where they conflict with §17, §17 wins. Dispositions are §15.

Review history: this packet was written at `e9bf934` and reviewed at `9357e2d`. Q-33, the finish part of Q-10, and P-31 are now decided. The rest of Q-10 stays open.

## 1. Implemented baseline

M4a was the current finance slice when this packet was revised. M4b is now implemented. M3a corrects one recorded immediate transfer and does not complete M3. The table below is the baseline the review inspected, not the M4b result.

| Fact | Path |
|---|---|
| Opening plus effective movements; floor 0; ceiling 9,999,999,999,999,999 | `backend/src/Lithograph.Domain/Modules/Finance/EffectiveHistory.cs`; P-44 |
| Near-ceiling and upper-bound walks | `backend/tests/Lithograph.UnitTests/Finance/EffectiveHistoryTests.cs` (`NearTheCeiling_AnOffsetIncoming_DoesNotRejectAValidReplacement`, `UpperBound_IsCheckedAtTheIntermediateEffectivePoint`) |
| Only movement constructor | `backend/src/Lithograph.Infrastructure/Modules/Finance/AccountMovementWriter.cs` |
| Transfer purpose `internal_transfer` | `backend/src/Lithograph.Domain/Modules/Finance/AccountTransfer.cs` |
| Correction purpose `transfer_correction` | `backend/src/Lithograph.Domain/Modules/Finance/TransferCorrection.cs` |
| Movement parent check | `finance_movements_parent_ck` in `20261016173921_AddImmediateTransferCorrections` |
| Account then obligation locks | `FinanceAdvisoryLocks` and `FinanceEntityOrder` in `backend/src/Lithograph.Application/Platform/CommandContracts.cs` |
| One customer receivable per standalone order or project | `backend/src/Lithograph.Domain/Modules/Finance/Obligation.cs`; `FinanceAdministration.cs` |
| Settlement reader still unavailable | `backend/src/Lithograph.Application/Modules/Work/SettlementReader.cs`; registered in `backend/src/Lithograph.Infrastructure/DependencyInjection.cs` |
| Completion requires settled, and unavailable never completes | `DerivedWorkStatus.For` in `backend/src/Lithograph.Domain/Modules/Work/WorkRules.cs` |
| Project finish rejects any cancelled child | `FinishProjectAsync` in `backend/src/Lithograph.Infrastructure/Modules/Work/WorkAdministration.cs` |
| Customer is company XOR personal contact | `work_orders_shape_ck` and `work_projects_customer_ck` in `20261011070357_AddWorkCore` |
| Representative is not a customer | `RequireRepresentativeAsync` in `WorkAdministration.cs` |
| Permanent financial idempotency | `RequestFingerprint.Of` in `backend/src/Lithograph.Application/Platform/RequestFingerprint.cs`; `CommandRunner.ReadCommittedResourceAsync` |
| Transfer details remount | `key={selected.id}` on `TransferDetails` in `frontend/src/app/finance/CashBankTransfers.tsx` |

`EffectiveHistory.ForAccount` keeps a movement only when `RootTransferId` resolves. A receipt with no transfer id would not change the cash balance. `EconomicEntry` also requires `RootTransferId` and a counterparty account id. A receipt has no counterparty account. M4a has to extend that walk. It must not invent a fake destination account and must not store the receipt as `internal_transfer`.

Repeated incoming movements can pass the per-movement cap of 999,999,999,999. 10,000 × 999,999,999,999 = 9,999,999,999,990,000, which is 9,999 below 9,999,999,999,999,999. Ten maximum movements do not approach the ceiling. The domain walks stay. The later opt-in fixture is `modules/finance.md` §17.8. This preparation does not run it and does not use the browser.

The remount was first checked with a component test that proved fields do not leak. That test also showed that clicking another row's Open discarded a dirty draft without asking. That defect is fixed: Open, Record transfer, and the same Stay/Leave dialog now run before the selection changes. A clean draft does not ask. An unresolved save disables those transitions so the original key stays mounted.

## 2. Approved rules and open decisions

| Topic | Status |
|---|---|
| Receipts do not change costs; movements, obligations, allocations, and corrections are distinct | Approved (A-FIN-03) |
| Partial receipts; one receipt may cover several obligations of the same customer; no over-allocation; unapplied amount stays explicit | Approved (A-FIN-09) |
| The same receipt from Transactions or from the order or project | Approved (A-FIN-02) |
| Project children have no customer payment | Approved (A-CMP-02, A-PRC-19) |
| A correction does not itself refund money | Approved (A-FIN-08) |
| Settlement is derived. Unavailable is never settled. Only settled plus finished work is Completed | Approved (A-SET-01, A-CMP-01, A-ORD-17, P-12, P-30) |
| AMD whole drams; no conversion | Approved (P-44, A-PRC-15, A-FIN-06). Q-06 stays out of this path |
| Price below amounts already allocated | Approved (A-PRC-20, A-FIN-19). Customer credit only. Rejected until M4d. The current adjustment code does not yet reject it |
| Cancelling a priced order keeps the receivable and marks treatment pending | Approved (A-PRC-14). New allocation to that receivable is rejected (A-FIN-22). The rest of Q-10 stays open |
| Settlement label versus amounts, and account-view privacy | Approved (P-31, A-FIN-20) |
| Receipt authority, one command, inactive customers, wrong-customer correction, completion warning, cancelled-child finish | Approved (A-FIN-21…A-FIN-23, A-CMP-08). Not implemented |

## 3. What moves money

Recording a receipt adds one economic incoming. The whole amount starts unapplied.

Allocating, releasing, or splitting that receipt across obligations changes only the application. The account balance does not change. A fee-free transfer leaves the AMD total unchanged. A receipt increases it. Do not reuse the transfer aggregate assertion.

Correcting a receipt removes or replaces that economic incoming and, when allocations exist, reverses or restates them in the same command. That is a recording correction. Money actually handed back is an outgoing movement in M6.

## 4. Proposed records and commands

Reuse `Obligation` of kind `customer_receivable`. Do not add a second receivable. The amount remains the sum of `ObligationAdjustment` rows.

Add a receipt parent, one incoming movement with purpose `customer_receipt`, and allocation rows. A receipt correction is a different parent from `TransferCorrection`. The movement check must accept the new purpose without accepting a transfer id and a receipt id on the same row.

| Command | Writes | Does not write |
|---|---|---|
| `finance.record_customer_receipt` | Receipt, one incoming movement | Allocation, price, cost, work status |
| `finance.allocate_customer_receipt` | Allocation or release rows | Movement |
| `finance.correct_customer_receipt` | Correction, offset, optional replacement movement, allocation reversals | A refund movement |

Each command has its own financial idempotency type, a SHA-256 fingerprint, and a permanent key. The same key and payload replay. A different payload returns 422 `IDEMPOTENCY_KEY_REUSED`. Overlap returns 409 `IDEMPOTENCY_IN_PROGRESS`. Replay and recovery recheck authority and rebuild the response. They do not return a stored body. Another actor's key is 404 and does not name the receipt.

Fingerprint for a receipt: account, canonical amount, business date, customer kind, customer id, note, and declaration. For an allocation: receipt id and the obligation/amount pairs in a stable order. For a correction: target, mode, replacement facts, reason, declaration, and the resulting allocation set when the receipt is allocated.

## 5. Customer and eligibility

A standalone order or a project has exactly one customer, stored as `CustomerCompanyId` or `CustomerContactId`, never both. A project child stores neither. Its customer is the project's. `RepresentativeContactId` is optional, must be an active contact of that company, and is not a customer. An individual client cannot have one.

Eligible obligations are `customer_receivable` rows whose owner is a standalone order or a project with that same party. A company's work is not netted with a person's own work, even when that person is the company's representative. A project child has no payment route.

## 6. Locks, concurrency, and rollback

Work rank is 7 and Finance rank is 10. Inside Finance, an account lock precedes an obligation lock. `FinanceAdvisoryLocks.Accounts` orders by advisory key, not by the raw Guid.

A receipt or allocation that does not change work locks the receipt account, then each affected obligation, then re-reads the unapplied remainder and each obligation remainder. A price change already locks the order or project and then the obligation. A price change holds the work lock and then waits for the obligation. An allocation holds the account lock and then waits for the obligation. They do not take each other's first lock, so those two commands do not deadlock. Two allocations that share obligations take those obligation locks in the same advisory-key order.

After the locks, reject a result that would allocate more than the receipt or more than the obligation. The sums are cross-row, so a deferred constraint trigger has to enforce them. An ordinary CHECK cannot. The same command rolls back the movement and the allocations together. The runner owns the transaction.

A consistent read of receipt amount, allocated amount, unapplied amount, and remaining debt uses one repeatable-read snapshot. There is no stored balance to drift.

## 7. Correction and effective history

M3a voids or replaces a transfer. It does not know about allocations. Using it on a receipt would either fail the parent check or remove the incoming while leaving the allocations.

Minimum before M4 is accepted:

- M4a can void or replace a receipt that has no allocation. The original stays. A void contributes nothing to effective history. A same-account, same-date replacement keeps the substituted economic sequence. A different account or date uses its own posting sequence, as M3a already does for transfers.
- M4b can correct a receipt that has allocations only by restating those allocations in the same command. A replacement smaller than the allocated total is rejected unless the command includes the reduced allocation set. Nothing is dropped silently.
- The P-57 sentence is the declaration: the correction does not mean the money moved again.

A receipt is an economic incoming. Its offset is not. Superseded receipt legs are not. The account history shows the current economic receipt, not a transfer to a fictional counterparty.

## 8. Settlement

`UnavailableSettlementReader` returns `unavailable` for standalone orders and projects and `not_applicable` for project children. M4a and M4b leave that in place, so stored money cannot mark work Completed early.

M4c, after P-31 is confirmed, replaces the normal answer:

| State | When |
|---|---|
| `not_priced` | No agreed price, even if an unapplied advance exists |
| `outstanding` | Receivable remaining above zero, or an open refund-due |
| `settled` | Receivable remaining is zero and no refund-due is open |
| `not_applicable` | Project child |
| `unavailable` | The reader cannot answer. Never treated as settled |

Finished work plus `outstanding` stays Awaiting payment. Finished work plus `settled` is Completed. Unfinished work plus `settled` stays in its work state. There is no Paid checkbox.

P-31 is the remaining visibility decision. The recommendation is to confirm it as written: the state value is visible with `work.view_work` and carries no amount. Amounts and receipt identifiers need `finance.view_customer_money`. Account names and balances need `finance.view_accounts`.

## 9. Authority

Do not inherit `finance.transfer_between_accounts`.

| Need | Permission |
|---|---|
| See account name and balance | `finance.view_accounts` |
| See receipt amounts, allocations, advances, and remaining debt | `finance.view_customer_money` |
| See the order and the settlement label | `work.view_work` |
| Post a receipt | `finance.record_customer_receipts` plus account view |
| Allocate | `finance.allocate_customer_receipts` plus customer-money view |
| Correct a receipt | Active Director, plus both view permissions, rechecked on replay and recovery |
| Change an agreed price, including any excess choice | Active Director (`sales.agree_price`, P-35) |

The two new codes would be delegable. Catalog sync would grant them to the Director role only. No other employee receives them. Correction stays a protected Director action, as M3a did, with no new delegable correction code.

## 10. Q-33 — superseded

A-PRC-20 and A-FIN-19 replace this section. The excess is customer credit for the same customer. Refund due is not created. The 20,000 example is in `modules/finance.md` §17.6.

## 11. Q-10 finish — superseded

A-CMP-08 replaces this section. Explicit finish is allowed when every non-cancelled child is finished. `FinishProjectAsync` changes in M4c. Charges and refunds stay open.

## 12. Acceptance scenarios

1. Agreed 150,000. Receive 30,000 cash and 50,000 bank. Remaining 70,000. Finishing work leaves Awaiting payment. The last 70,000 makes the finished standalone order Completed. Two incomings, three allocations, one obligation.
2. Receipt before an agreed price: one incoming, fully unapplied. After M4c the order shows `not_priced`.
3. One 80,000 receipt split 50,000 and 30,000 across two obligations of the same customer. One movement.
4. Allocate 50,000 of an 80,000 receipt. The 30,000 remainder stays an explicit advance.
5. A project receipt is allocated to the project obligation only. Child orders have no payment endpoint and stay `not_applicable`.
6. Agreed 150,000, allocated 120,000, reduce to 100,000: rejected until M4d. M4d releases 20,000 as customer credit and does not create refund due.
7. The same receipt key and payload create one incoming. A changed payload returns 422.
8. Two concurrent allocations of the last remainder: one commits; the other is rejected. Neither receipt nor obligation is over-allocated.
9. Correcting an allocated receipt is `finance.correct_customer_receipt`, not an M3a transfer void. The incoming and the allocations roll back together.
10. Losing `finance.view_customer_money`, `finance.view_accounts`, or Director membership before replay or recovery returns 403 and no amounts. Another actor's key returns 404.

## 13. Questions for the Opus reviewer

1. Is extending `EconomicEntry` with a nullable counterparty, instead of a second balance walk, the smaller safe change?
2. Is the account-then-obligation lock plan enough when a price change holds the work lock and an allocation holds the account lock?
3. Should a deferred trigger join `work` to prove the customer match, or is the locked command check enough?
4. Is M4a allowed to store receipts while the settlement reader still says payment tracking is unavailable?
5. Is Director-only receipt correction, with no new delegable code, consistent with M3a?
6. Does P-64 leave customer credit and refund due distinguishable in the ledger without an outgoing movement?
7. Is leaving `FinishProjectAsync` unchanged until P-65 is approved the right boundary for Q-10?
8. Does any proposed response still return an amount or an account identifier to a caller who lacks that permission?

## 14. Stopping point

Do not implement payments from this packet. The next implementation checkpoint is M4a, after this revision. No second Opus review was requested.

## 15. Disposition of the Opus findings

The review at `9357e2d` is unchanged. These dispositions point at the revised design.

| Finding | Disposition |
|---|---|
| H1 Effective history ignores non-transfer movements | Addressed in design. M4a widens every balance consumer and throws on an unknown purpose (§17.2). |
| H2 No code rejects a price below allocations | Implemented in M4b. Manual order approval, calculation-sourced approval, project approval, and the adjustment trigger reject a total below the allocated sum. Customer credit is not implemented (§17.6). |
| H3 Parameterless settlement reader | Implemented in M4c. The listed Work queries join a per-owner SQL expression. The parameterless reader remains the cannot-answer constant (§17.7). |
| H4 Refund due can double the excess | Addressed by decision. M4 creates customer credit only. Refund due is M6 and is not written here (A-PRC-20). |
| H5 Deferred sums allow write skew | Implemented in M4b. The deferred allocation trigger locks the receipt row and the obligation row before summing (§17.4). |
| M1 Customer not stored on the obligation | Implemented in M4b. The obligation stores the company or personal-contact pair. Migration `20261016205818_AddCustomerReceiptAllocations` backfills it and fails on inconsistent rows (§17.3). |
| M2 Replacement facts only on the correction | Implemented in M4b. A replacement is a new receipt row. A voided or superseded receipt has zero net allocation at commit (§17.3). |
| M3 Two calls from the order screen | Implemented in M4b. `POST /api/finance/receipts/with-allocations` records the receipt, the incoming movement, and the first allocations in one command. Cash & Bank, the standalone order screen, and the project screen use it. Recovery returns that one result (A-FIN-22). |
| M4 Permission contradiction and history leak | Addressed in design. Recording needs both views. Account history shows "Customer receipt" only (A-FIN-20, A-FIN-21). |
| M5 Receipt lock after the obligation | Addressed in design. Receipt sits between Account and Obligation. M4d locks receipts before the obligation and retries if the set grew (§17.4). |
| M6 Allocation to a pending cancellation | Implemented in M4b. A new allocation to a cancellation-pending receivable is rejected. The receipt may stay unapplied (A-FIN-22). |
| M7 Settled project with a cancelled child | Implemented in M4c. Explicit finish is allowed when every non-cancelled child is finished (A-CMP-08). A settled unfinished project leaves Awaiting payment under A-ORD-16 and remains on the project list. |
| L1 Ten-movement ceiling arithmetic | Addressed. The gap is 9,999 after 10,000 maximum transfers. The fixture is specified and was not run (§17.8). |
| L2 Correction can un-complete work | Implemented in M4b and visible in M4c. The correction asks for confirmation before finished work would become outstanding. The finished mark stays. Production is not reopened. Derived status becomes Awaiting payment (A-FIN-23). An allocation release does not use that confirmation. |
| Dirty-draft navigation | Fixed in `CashBankTransfers.tsx`. Stay keeps the draft. Leave performs the transition. An unresolved save disables the transition. Separate from the financial design. |

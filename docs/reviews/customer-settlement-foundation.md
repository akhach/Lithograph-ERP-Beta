# Customer receipts, allocations, and settlement

Status: **proposal for review**. Nothing in this packet is implemented, migrated, or approved. P-59…P-65 record the same recommendations and are not confirmed. Q-33, Q-10, and P-31 stay open.

Review this packet before any customer-payment implementation or migration. The reviewer can evaluate it from this file, the cited rules, and the source paths below. Calculator, purchasing, and unrelated screens are not required reading.

## 1. Implemented baseline

M3a is the current finance slice. It corrects one recorded immediate transfer. It does not complete M3 and it does not record a receipt.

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

Repeated incoming movements can pass the per-movement cap of 999,999,999,999 and reach the lifetime ceiling. Ten maximum incoming movements from a zero opening leave 9 AMD of room. An eleventh movement above that room must be rejected. The existing unit walks stay. The payment integration suite should add one guarded host fixture of those few maximum movements. It should not post thousands of browser transactions. That fixture is not part of this preparation.

The remount was checked with `npx vitest run src/app/finance/CashBankPage.test.tsx` (7 passed). The new test opens a replacement draft, uses Stay, then Close and Leave, then opens a second transfer. The second record shows its own note and amount. Reason, replacement accounts, amount, date, confirmation, and the proposed-replacement sentence are empty. Clicking the other row's Open while a reason is typed does not ask Stay or Leave; the remount drops the draft. The M3a browser script was not rerun.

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
| Price below amounts already allocated must be explicit. Until Q-33, reject it | Approved as the holding rule (A-PRC-04, `02` §8.4). The treatment is not chosen |
| Cancelling a priced order keeps the receivable and marks treatment pending | Approved (A-PRC-14). The rest of Q-10 is open |
| Settlement label versus amounts | **P-31, not approved.** It sits in §B. Silence has not confirmed it |
| Receipt shape, authority, correction, customer match, excess treatment, cancelled-child finish | **P-59…P-65, not approved** |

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

## 10. Q-33 recommendation

Example: agreed 150,000, allocated 120,000, new agreed price 100,000. Excess is 20,000.

The Director making the price change chooses one treatment in that command. A clerk cannot.

| Choice | Meaning | Atomic writes | Settlement |
|---|---|---|---|
| Customer credit | The customer still has 20,000 available for later work of the same customer. It is not money to hand back | Price version 100,000; receivable adjustment −50,000; allocation reversal of 20,000 back to that receipt. No movement | The 100,000 can be fully allocated. Settled is possible when work is finished |
| Refund due | 20,000 is owed back and cannot be reused as an advance | Same price version and adjustment; release 20,000 from the receivable; open one refund-due obligation of 20,000. No outgoing movement | Outstanding until the refund-due is closed. Work does not become Completed |

Both treatments are not applied to the same excess. A failure leaves the old price, the old receivable, and the old allocations. Until Q-33 is answered, this command stays rejected. A reduction that remains at or above the allocated amount needs no excess treatment.

## 11. Q-10 minimum

The settlement question is only whether a cancelled child blocks project completion. The recommendation (P-65) is no: the project can be finished when every non-cancelled child is finished. Cancellation charges, write-downs, and refunds stay in M6. `FinishProjectAsync` currently rejects any cancelled child. M4 does not change that method. A settled project with a cancelled child therefore still cannot be marked work-finished until P-65 is approved. Its settlement state can still be shown.

## 12. Acceptance scenarios

1. Agreed 150,000. Receive 30,000 cash and 50,000 bank. Remaining 70,000. Finishing work leaves Awaiting payment. The last 70,000 makes the finished standalone order Completed. Two incomings, three allocations, one obligation.
2. Receipt before an agreed price: one incoming, fully unapplied. After M4c the order shows `not_priced`.
3. One 80,000 receipt split 50,000 and 30,000 across two obligations of the same customer. One movement.
4. Allocate 50,000 of an 80,000 receipt. The 30,000 remainder stays an explicit advance.
5. A project receipt is allocated to the project obligation only. Child orders have no payment endpoint and stay `not_applicable`.
6. Agreed 150,000, allocated 120,000, reduce to 100,000: rejected until Q-33. If P-64 is later approved, the 20,000 is either credit or refund due, and no allocation disappears silently.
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

Do not implement payments from this packet. Do not start supplier payments, refunds, fees, in-transit transfers, salaries, employee settlements, or reconciliation. The next step is the Opus review.

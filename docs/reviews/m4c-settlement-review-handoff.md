# M4c settlement review handoff

Status: **implemented, not production-ready.** Baseline `83b6caa` (M4b). The approved behavior is `modules/finance.md` §17, revision 1.11. This file is the review packet for the implemented customer-settlement chain. M4d was not started.

## What changed

Settlement is derived per owner from that owner's customer receivable and its allocation deltas. There is no stored settlement column and no new migration. `ISettlementStateReader` still returns `unavailable` and is not the list or detail answer. `DashboardMove.Listed` still passes that constant. It does not decide dashboard membership.

| State | When |
|---|---|
| `not_priced` | Standalone order or project with no receivable, including when an unapplied receipt exists |
| `outstanding` | Remaining above zero, including cancellation treatment `pending` |
| `settled` | Remaining zero and cancellation treatment `none` |
| `not_applicable` | Project child. No payment route and no receipt control |
| `unavailable` | The reader cannot answer, and a cancellation-pending receivable whose remaining is zero. That second case is not defined as settled. The receivable is not zeroed |

Completed stays derived. Unfinished work keeps its work state when settled. Finished standalone work that is not settled is Awaiting payment. Finished and settled standalone work is Completed. A settled unfinished project leaves Awaiting payment, stays on the project list and its details, and is not Completed until an explicit finish. The status dashboard has no production column for projects. That is the existing rule.

`FinishProjectAsync` finishes a project when every non-cancelled child is finished. A cancelled child does not change the project agreed price or receivable. An unfinished non-cancelled child still blocks finish. A receipt correction or an allocation release does not clear the finished mark. The outstanding confirmation remains only on the receipt correction that would make finished work outstanding.

## Commands

No new receipt or allocation command. The screens reuse:

- `POST /api/finance/receipts`
- `POST /api/finance/receipts/with-allocations`
- `POST /api/finance/receipt-allocations`
- `POST /api/finance/receipt-corrections` with `outstandingConfirmed` only when that correction requires it

Order and project details reload after a recorded or recovered receipt so the label matches the new snapshot. The receipt form is the M4b form. It is not a second workflow.

## Integrity

No migration. The M4b deferred trigger `finance.reject_allocation_overflow` still locks the receipt row and then the obligation row before summing. Two inserts that commit without that prior lock can deadlock on the foreign-key key share versus the trigger's `FOR UPDATE`. PostgreSQL aborts one, so both rows do not commit. A transaction that locks the receipt and then the obligation before inserting is serialized, and the second commit raises the overflow. Application commands still take their advisory locks first.

Detail and list reads use one repeatable-read snapshot for the price, the receivable, and the settlement state. Group membership is classified in PostgreSQL before the page slice.

## Source paths

- `backend/src/Lithograph.Infrastructure/Modules/Work/CustomerSettlement.cs`
- `backend/src/Lithograph.Infrastructure/Modules/Work/WorkAdministration.cs`
- `backend/src/Lithograph.Infrastructure/Modules/Work/WorkOrderList.cs`
- `backend/src/Lithograph.Infrastructure/Modules/Work/WorkProjectList.cs`
- `backend/src/Lithograph.Infrastructure/Modules/Work/WorkPartnerHistory.cs`
- `backend/src/Lithograph.Application/Coordination/OrderView.cs`
- `backend/src/Lithograph.Application/Coordination/ProjectView.cs`
- `backend/src/Lithograph.Application/Modules/Work/SettlementReader.cs`
- `backend/src/Lithograph.Domain/Modules/Work/DashboardMove.cs` (unchanged; still passes `unavailable`)
- `frontend/src/app/work/OrderDetailsPage.tsx`
- `frontend/src/app/work/ProjectDetailsPage.tsx`
- `frontend/src/app/work/OrderColumns.tsx`
- `frontend/src/app/work/ProjectColumns.tsx`
- `frontend/src/app/work/WorkReceiptPanel.tsx`
- `backend/tests/Lithograph.IntegrationTests/SettlementPresentationTests.cs`

## Tests

`Settlement_CompletesTheHundredFiftyThousandOrderOnlyAfterTheFinalAllocation` covers 150,000 AMD, 30,000 cash, 50,000 bank, finish as Awaiting payment, then 70,000 and Completed.

Also covered: a fully allocated unfinished order; a receipt before pricing; an allocation release that returns finished work to Awaiting payment; the correction warning leaving the finished mark; a project receipt that does not appear on a child; project finish with a cancelled child; an unfinished child that still blocks finish; a pending cancellation that rejects a new allocation; mixed states past the first page; permission omission; and competing allocation transactions.

## Remaining limitations

- M4d is not started. A price below the allocated sum is still rejected. Customer credit, refunds, supplier payments, fees, employee settlements, and currency conversion are not implemented.
- Unapplied credit does not settle an obligation, and receipts are not allocated automatically.
- Cancellation-pending with remaining zero returns `unavailable`. The rest of Q-10 is open.
- `DashboardMove` does not read the per-record settlement. A move validation that needed the real state would still see `unavailable`.
- An account-only receipt reader still sees the account and the amount, with customer fields and the allocated amount omitted, and the effect stays Unapplied.
- The near-ceiling fixture in §17.8 was not run.
- Supplier payments on the order and project screens stay reserved.

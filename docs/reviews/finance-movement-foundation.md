# Finance movement foundation and immediate transfers

Status: **proposal for review**. Nothing in this packet is implemented, migrated, or approved. P-50, P-51, and P-52 in the decision register record the same recommendations and are not confirmed.

Review this packet before any money-movement implementation or migration. The reviewer can evaluate the design from this file, the cited rules, and the source paths at the end. Calculator, purchase, and unrelated screen implementation are not required reading.

## 1. Implemented baseline

HEAD at the time of this packet is `07b6b4b`.

M1a stores cash and bank accounts in `finance.accounts`. Each account has kind `cash` or `bank`, currency `AMD`, one opening amount, and an opening date. The opening amount is the balance at the start of that date. It is not a movement. `AccountBalances.Current` returns that amount once. There is no movement table, no transfer table, and no public movement route.

The account row is sealed by `finance_accounts_seal` / `finance.reject_account_mutation()`, a before-update-or-delete trigger. The tracked-write interceptor rejects a change with "A posted cash or bank account cannot be changed or deleted." The row has no balance column, no posting-sequence column, and no row version.

`finance.view_accounts` and `finance.manage_accounts` are enforced. `finance.post_account_movements` is named in `AccountRules.PostMovementsCode` and is not in the permission catalog. Creation uses command class `financial`, a permanent idempotency row, and `FinanceAdvisoryLocks.Account` before insert.

B1a–B1d and B2 are implemented, including purchase corrections and the estimated-cost designation (A-CAL-24). This checkpoint does not change purchases, allocations, obligations, prices, or work completion.

## 2. Approved rules and proposals

| Topic | Status |
|---|---|
| Whole AMD amounts; opening 0–999,999,999,999; a movement 1–999,999,999,999; running balance 0–9,999,999,999,999,999 | Approved (P-44, `AccountRules`) |
| No negative cash or bank balance | Approved (P-45) |
| Opening counted once, not as a second movement | Approved (P-44, A-FIN-03) |
| Order is business date, then a server-assigned posting sequence. Recorded time is audit only. Every later balance is checked | Approved (P-46, Q-49). The assignment mechanism below is the engineering reading of that rule |
| Permanent financial idempotency | Approved (P-27, A-PRC-12) |
| Finance module writes `finance` only. The command runner begins and commits the transaction | Approved (`02` §4–§5) |
| Lock the accounts involved, in deterministic id order, before any write | Approved for the future movement slice (P-46). M1a locks the one new account |
| No unclassified receipt or payment | Approved (Q-50). P-48 is not approved |
| A transfer's outgoing and incoming legs are one atomic pair. A fee, when one exists, is a separate financial fact. An in-transit amount is explicit and is never an increase of both accounts | Approved shape (A-FIN-05). This checkpoint does not implement fees or in-transit amounts |
| Corrections append and link. They do not edit posted rows | Approved (A-FIN-08). Corrections are not this checkpoint |
| Project selling price is approved on its own. Child calculations do not derive it | Approved (A-PRC-19). Unrelated to this checkpoint |
| Immediate, fee-free transfers only | **Proposal P-50 and P-51. Not approved** |
| Transfer authority uses the documented posting permission | **Proposal P-52. Not approved** |
| In-transit handling and reconciliation | Open (Q-20) |
| Who, besides the Director, may post movements | Open (Q-25) |
| Foreign currency | Open (Q-32, Q-06). Accounts stay AMD |

## 3. Proposed checkpoint

One combined slice, after explicit approval of P-50, P-51, and P-52 and after this review:

- Internal Finance operations that write one account movement under that account's lock.
- One named workflow: an immediate transfer between two distinct existing AMD accounts.
- The two legs commit together or not at all.
- A transaction history and an account-local history.
- No public generic incoming or outgoing endpoint.

The same internal post operation is what a later customer receipt, supplier payment, employee settlement, or correction calls. Those commands add their own purpose and, when required, their own allocation or link. They do not update a posted movement or a sealed account.

Out of this checkpoint until a later approved scope: in-transit transfers, fees, corrections, customer receipts, supplier payments, employee settlements, reconciliation, foreign currencies, and generic movement posting.

### Practical limit of the fee recommendation

Only a transfer that is already complete and has no fee can be recorded. The command does not store a fee of zero and does not invent a fee row. If the transfer had a bank fee, the user cannot enter it here. Leaving the fee out would make the two account balances wrong, so the action is refused. A fee-bearing transfer waits for a later slice that can record the fee as its own movement (A-FIN-05).

### Later callers, without rewriting posted rows

| Later workflow | What it adds | What it does not do |
|---|---|---|
| Customer receipt (M4) | One incoming movement with purpose `customer_receipt`, then an allocation to the receivable in the same transaction | It does not edit the movement or reduce recorded cost |
| Supplier payment (M5) | One outgoing movement with purpose `supplier_payment`, then an allocation to the payable | It does not add purchase cost |
| Employee settlement (M7, M8) | The movement for money actually paid or returned, plus the settlement's own allocation | It does not post salary expense again |
| Correction (M3) | A new reversing or replacement movement linked to the original, with a reason | It does not update or delete the original |

A correction that reverses an incoming leg runs the destination account's historical walk. If a later outgoing movement already spent that money, a later balance would fall below zero and the correction is rejected. The original transfer stays as posted.

## 4. Proposed entities and commands

Schema `finance`. Names below are the proposed physical names.

`finance.transfers`

- `id`
- `source_account_id`, `destination_account_id` (distinct, both existing accounts)
- `amount` `numeric(18,2)`, whole AMD from 1 through 999,999,999,999
- `currency` exactly `AMD`
- `business_on`
- `actor_user_id`, `idempotency_key`, `recorded_at`

No fee column.

`finance.movements`

- `id`
- `account_id`
- `transfer_id` (required for this checkpoint's rows)
- `direction` `out` or `in`
- `purpose` `internal_transfer` for this checkpoint
- `amount`, `currency`, `business_on`
- `posting_sequence` (per account, assigned by the server)
- `actor_user_id`, `recorded_at`

The purpose column is how later workflows share the table. This checkpoint inserts only `internal_transfer`.

Both movement rows and the transfer row are immutable after commit: a before-update-or-delete trigger, same pattern as `finance_accounts_seal`. The account trigger is not changed. No balance or sequence column is added to `finance.accounts`.

Command `finance.transfer_between_accounts`, class `financial`, resource `transfer`.

Routes, only if P-52 is approved:

| Route | Permission |
|---|---|
| `POST /api/finance/transfers` | `finance.view_accounts` and `finance.post_account_movements` |
| `GET /api/finance/transfers` | `finance.view_accounts` |
| `GET /api/finance/accounts/{accountId}/movements` | `finance.view_accounts` |
| `GET /api/finance/transfers/recoveries/{idempotencyKey}` | both posting permissions |

There is no `POST /api/finance/movements`.

The catalog change that adds `finance.post_account_movements` happens only in the implementation slice, after approval. Catalog sync grants it to the Director role only. It is delegable. No other role receives it automatically. Q-25 stays open for any wider grant.

## 5. Posting sequence

P-46 stands: history and the balance walk sort by business date, then posting sequence. Recorded time is not the ordering key. This packet does not change that rule.

Under the account lock, the next posting sequence for that account is one greater than the highest sequence already stored, or 1 when the account has no movements. The client does not send a sequence. The server does not renumber existing rows and does not insert a number between two numbers already stored. The sequence lives on the movement row.

| Situation | What is stored | How it sorts |
|---|---|---|
| Backdating to an earlier business date | The next sequence number, which is higher than every sequence already on that account, together with the earlier business date | Before every movement whose business date is later. The higher sequence does not place it after those later dates |
| Another entry on the same business date | The next sequence number and that same business date | After every movement already stored for that account on that date. The user cannot choose a slot between them |
| Audit | `recorded_at` from the server clock at the command | Not used for the walk or the history order |
| Two accounts | Each account has its own sequence | A transfer's outgoing and incoming legs can have different sequence numbers |

A same-day post therefore always follows posts already on that date. Reordering an existing same-day movement is a correction (M3), not this checkpoint.

### Corrected examples

These replace the gap-insertion example that put sequence 2 between sequences 1 and 3.

Backdated rejection. Opening 10,000 on 1 October. An incoming 50,000 is already stored on 10 October at sequence 1. An outgoing 20,000 dated 2 October is assigned sequence 2. It sorts on 2 October, before the 10 October receipt. The balance on 2 October through 9 October would be −10,000, so the command is rejected and nothing is stored.

Same-day rejection. Opening 10,000. On 5 October the account already has outgoing 8,000 at sequence 1 (balance 2,000) and incoming 5,000 at sequence 2 (balance 7,000). A new outgoing on that date receives sequence 3 and sorts after both. Outgoing 3,000 leaves 4,000 and is accepted. Separately, against the same two stored rows, outgoing 8,000 leaves −1,000 and is rejected. The server cannot place that outgoing between sequence 1 and sequence 2.

Same-day acceptance that still checks later days. Opening 10,000. On 5 October, incoming 1,000 at sequence 1. On 6 October, outgoing 10,500 at sequence 2, leaving 500. A new outgoing 600 dated 5 October receives sequence 3 and sorts after the incoming on 5 October and before 6 October. The 5 October balance would be 10,400 and the 6 October balance would be −100, so the command is rejected.

## 6. Lock and transaction sequence

One `RunIdempotentAsync` call. The runner begins a Read Committed transaction, claims the financial idempotency key, and commits only after the command returns without unsaved changes. An exception rolls the transfer, both legs, and the claim back.

Inside the command, before any balance read or insert:

1. Reject a request that fails the bounds, is not a whole AMD amount, uses the same account twice, or has a business date after today in the company time zone.
2. Sort the two account ids ascending. Acquire `FinanceAdvisoryLocks.Account` for the lower id, then for the higher id. Both locks use module rank Finance and entity order Account (`FinanceEntityOrder.Account` is 1). `LockPlan` allows the same entity order twice. The id sort is what prevents a deadlock when another transfer uses the same pair in the opposite direction. This checkpoint locks no receivable and no payable.
3. Re-read both accounts. Reject a missing account, a non-AMD account, or a business date before either opening date. The opening date itself is allowed: the opening amount is the balance at the start of that date, and the movement applies after it.
4. Under the source lock, assign the source's next sequence and stage the outgoing movement. Walk the source account. Under the destination lock, assign the destination's next sequence and stage the incoming movement. Walk the destination account.
5. Insert the transfer and the two movements. Flush only `finance`. Do not modify either account row.
6. Complete the idempotency row with the transfer id. The runner commits.

Concurrent outgoing transfers that share an account take that account's lock in the same id order, so the second waits and then walks balances that include the first transfer if the first committed. Opposite-direction transfers on the same pair take the locks in the same order and serialize the same way. A failure after the first leg is staged, including a destination walk that falls below zero or a fault before commit, leaves neither leg and no idempotency row.

## 7. Historical balance algorithm

For one account, after its lock:

```text
balance = opening amount
for each stored movement, plus the staged movement, ordered by (business_on, posting_sequence):
    balance = balance + amount when direction is in
    balance = balance - amount when direction is out
    if this row is the staged movement or sorts after it:
        reject when balance < 0 or balance > 9,999,999,999,999,999
```

The opening amount is applied once, before the loop. Both accounts are walked. The upper bound is checked at every affected point, not only the final balance. Movements that sort strictly before the staged row are applied so the starting point is right, and their historical balances are not re-rejected by this command; those rows were accepted when they were posted.

A transfer does not change the company-wide AMD total except by the two legs, which sum to zero. There is no fee in this checkpoint to explain a difference.

## 8. Database protection

Proposed constraints, to be generated only in the implementation slice:

- `source_account_id <> destination_account_id`
- amount and currency checks matching `AccountRules`
- business date on both movement rows equal to the transfer date
- movement amount equal to the transfer amount
- unique `(account_id, posting_sequence)`
- unique `(transfer_id, direction)`
- unique `(actor_user_id, idempotency_key)` on the transfer
- foreign keys to `finance.accounts` and `access.users` with `ON DELETE RESTRICT`
- a deferred constraint trigger so a committed transfer has exactly one `out` movement on the source account and exactly one `in` movement on the destination account

The deferred trigger is the committed-row protection. The transaction is what removes a partial pair when the command fails. The unique actor-and-key index is the durable duplicate protection, matching accounts. The idempotency table remains the claim and replay record. Financial rows keep `expires_at` null.

No migration is generated or applied by this packet.

## 9. History, totals, and recovery

Reads use `ReadSnapshotAsync` (Repeatable Read). A transfer committed after the snapshot starts is absent from both histories.

Transaction history lists transfers, newest business date first and then higher posting sequence on the source account. Page size defaults to 50, the same default as the account list. The response total is the snapshot count of transfers, not the count of the page.

Account history lists the opening fact first. That fact is not a movement and not a payment. Movements follow in `(business_on, posting_sequence)` order. The reported balance is the opening amount plus every movement in the snapshot. It is not the sum of the current page.

Lost response: the client keeps the original idempotency key. Recovery and same-key replay rebuild the transfer from the committed rows. They recheck `finance.view_accounts` and `finance.post_account_movements`. A stored response body is not returned. The same key with a different fingerprint returns 422 `IDEMPOTENCY_KEY_REUSED`. An overlapping request returns 409 `IDEMPOTENCY_IN_PROGRESS`. Another actor's key returns 404 and does not contain the account names. A caller who loses the posting permission receives 403 on replay and recovery.

## 10. Migration outline

Do not generate this migration until the checkpoint is approved and the review accepts the design.

One migration, applied only through the existing beta migration path:

- create `finance.transfers` and `finance.movements`
- checks, unique indexes, and Restrict foreign keys listed above
- immutability triggers on both new tables
- deferred trigger for one outgoing leg and one incoming leg
- no change to `finance.accounts`, its seal, obligations, purchases, or work tables
- no seed and no permission grant inside the migration

The permission catalog change is application code in that same implementation slice, not a seeded password or a grant to staff.

## 11. Acceptance scenarios

1. Transfer 1,000 AMD from cash account A (opening 5,000) to bank account B (opening 0) on a date on or after both opening dates and on or before today. Both balances become 4,000 and 1,000. One transfer and two movements exist. Neither account row changed.
2. The same key and payload returns the same transfer and does not insert a second pair.
3. The same key with a different amount returns 422 and leaves the first transfer in place.
4. A fault after the outgoing leg is staged leaves zero transfers and zero movements.
5. Two concurrent transfers out of the same account, each of which would fit alone and which together would go negative, result in one committed transfer and one rejection.
6. Two opposite-direction transfers on the same pair both commit when each resulting walk stays inside the bounds, with no deadlock.
7. The backdated and same-day examples in section 5 reject and insert nothing.
8. A business date before either opening date is rejected.
9. Amount 0, a fraction, a 13-digit amount, a non-AMD currency, and the same account on both sides are rejected.
10. A caller without `finance.post_account_movements` receives 403. A viewer can read both histories and cannot post.
11. Account history shows the opening once, then the legs in business-date and sequence order. The balance includes movements on other pages.
12. Obligation, purchase, allocation, price, and work-completion counts are unchanged.
13. A direct update or delete of a movement or a transfer is rejected. A direct update of the account is still rejected by the existing seal.

## 12. Source paths

- `docs/spec/modules/finance.md` — M1a mechanism and the corrected sequence reading
- `docs/spec/03_DECISION_REGISTER.md` — P-44…P-49, P-50…P-52, A-FIN-05, A-FIN-08, Q-20, Q-25, Q-49, Q-50
- `docs/spec/04_IMPLEMENTATION_PLAN.md` — M1a versus the unsatisfied movement prerequisite
- `docs/beta-blueprint/03_FINANCIAL_RULES.md` — transfer shape (linked legs, separate fee, explicit transit)
- `backend/src/Lithograph.Domain/Modules/Finance/MoneyAccount.cs` — bounds, seal marker, documented posting code
- `backend/src/Lithograph.Application/Platform/CommandContracts.cs` — `FinanceEntityOrder`, `FinanceAdvisoryLocks`, `LockPlan`
- `backend/src/Lithograph.Infrastructure/Platform/CommandRunner.cs` — `RunIdempotentAsync`, `ReadSnapshotAsync`
- `backend/src/Lithograph.Infrastructure/Platform/LockHelper.cs` — transaction-scoped advisory lock
- `backend/src/Lithograph.Domain/Modules/Platform/IdempotencyRecord.cs` — financial class
- `backend/src/Lithograph.Infrastructure/Persistence/Migrations/20261016101543_AddCashAndBankAccounts.cs` — sealed account table
- `backend/src/Lithograph.Infrastructure/Persistence/Configurations/FinanceEntityConfiguration.cs` — account checks and trigger
- `backend/src/Lithograph.Infrastructure/Platform/TrackedWriteInterceptor.cs` — sealed-account message
- `backend/src/Lithograph.Infrastructure/Modules/Finance/AccountAdministration.cs` — current financial command pattern

## 13. Questions for the reviewer

1. Does append-only assignment under the account lock implement P-46, given that a new same-day movement always sorts after movements already stored on that date?
2. Is the deferred one-out-and-one-in trigger needed in addition to the single runner transaction, or is the transaction enough?
3. Is locking only the two accounts, with no obligation lock, the right lock set for a transfer that does not touch a receivable or a payable?
4. Is omitting a fee column acceptable for a checkpoint that refuses fee-bearing transfers, rather than reserving an unused fee amount?
5. Does recovery that rechecks both permissions and rebuilds from committed rows match the account-creation pattern closely enough?
6. Are the acceptance scenarios sufficient to authorize implementation after P-50, P-51, and P-52 are explicitly approved?

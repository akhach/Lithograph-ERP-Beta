# Cash & Bank — accounts and opening amounts (M1a)

**Z1 integration:** A-DEP-75…77 govern the protected `LocalOperation` and isolated `Testing` boundaries for §§27–30, including employee balances and independent settlements. Earlier checkpoint limitations below are historical. See [local provisioning](../../reviews/local-operation.md#local-finance-binding).

**M8 salary API:** see [§27](#27-manual-salary-draft-and-approval). Earlier checkpoint notes follow.

**Current revision 1.28 — 29 November 2026.** The M7 reimbursement payout backend/API (§25) follows confirmation (§24). Synthetic only. Earlier revision notes follow.

Status: **M1a, immediate transfers, M3a transfer-record correction, M4a unallocated customer receipts, M4b receipt allocations, M4c per-record settlement, M4d customer credit, M5a one supplier payment, Paid now, supplier-payment correction, M5d supplier advances, M5e supplier refunds, the M6 customer-refund payout, the M6 customer-refund payout correction, the first M7 expense-advance checkpoint, and example 2 through confirmation implemented for test data**, revision 1.27 — 28 November 2026. The purchase details screen confirms one personal payment with the existing command. Revision 1.26 — 28 November 2026 follows. Example 2 through confirmation is A-FIN-63 through A-FIN-65. Confirmation and reimbursement approval are one act. Paying the reimbursement is not implemented. Revision 1.25 — 28 November 2026 follows. Example 1 is A-FIN-58 through A-FIN-62. The staff screens for issuing an advance, applying it to a purchase, and recording unused cash returned are implemented for synthetic testing. There is no correction. Salary and employee-held client cash are not implemented. Revision 1.24 — 28 November 2026 follows. Revision 1.23 — 28 November 2026 follows. Recording an authorized customer-refund payout is A-FIN-53. Correcting that payout is A-FIN-54 through A-FIN-57. The Director correction screen is implemented for synthetic testing and does not restate those rules. Money the customer sends back later is not implemented. Revision 1.22 — 28 November 2026 follows. Revision 1.21 — 28 November 2026 follows. P-44, P-45, P-46, and the view and management parts of P-47 are confirmed. P-50, P-51, P-52, P-53, and P-54 are confirmed. P-55, P-56, P-57, and P-58 are approved for immediate-transfer corrections only. Q-49 and Q-50 are resolved. P-48 is not approved. `finance.post_account_movements` is not in the catalog. `finance.record_customer_receipts` and `finance.allocate_customer_receipts` are in the catalog. Catalog sync grants each to Director only, and both stay delegable. Fees, in-transit transfers, expense-advance corrections, paying a reimbursement, salary, opening corrections, and reconciliation are not implemented. The customer-refund payout is A-FIN-53. M5a (§18) records one already-made supplier payment and does not itself correct it (A-FIN-28). Paid now (§19) is the optional last step of recording a purchase and does not itself correct a payment. A mistaken payment is corrected by §20 (A-FIN-30 through A-FIN-35). A supplier advance is §21 (A-FIN-36 through A-FIN-39). A supplier refund of an existing advance is §22 (A-FIN-40 through A-FIN-43). None of these checkpoints makes the ERP ready for operational use. M3a does not complete M3. M4a, M4b, M4c, and M4d (§17) record a customer receipt, allocate it, correct an allocated receipt, derive per-record settlement, and, when a Director confirms it, release the excess as unapplied credit for the same customer. M4d adds no migration. A-PRC-20, A-FIN-19…A-FIN-25, A-SET-02, A-CMP-08, and P-31 are approved for the scopes named there. A-SET-02, A-FIN-24, and A-FIN-25 record the settlement-audit decisions. Q-20, Q-25, and Q-32 stay open except for the portions named in the approvals. A payout correction is A-FIN-54 through A-FIN-57. Money the customer sends back later stays open in Q-10. B2, including A-CAL-24, is unchanged.

Approved rules cited here keep their homes in the register: A-GEN-07, A-FIN-01…08, A-FIN-26…43, A-FIN-58…65, A-ACC-08, A-ACC-09, A-PRC-07, A-PRC-12, P-44, P-45, P-46, and P-47. This file is the mechanism. The first expense-advance checkpoint is §23. Example 2 through confirmation is §24.

## 1. Boundary

M1 extends the operational sub-ledger already used for obligations (A-PRC-07). It does not add a second money framework, a general ledger, or a stored balance that could disagree with the posted rows.

An opening amount is a fact on the account. It is not a movement and it is not revenue (A-FIN-03). It is not a customer receipt and it is not a supplier payment. M1a stores it once. It does not also insert an opening movement.

An immediate transfer records money that has already moved. It does not start a bank transfer (A-GEN-07). It does not allocate to a receivable or a payable, and it does not change an agreed price, a purchase, an allocation, or order completion.

The immediate-transfer checkpoint is implemented (§15). It is the movement foundation plus one fee-free transfer that leaves and arrives on the same business date. It is not all of M2: fees and in-transit handling stay deferred. M1a by itself did not satisfy that foundation. M3a (§16) corrects an already recorded immediate transfer. It does not complete M3. M4a (§17) records an unallocated customer receipt and corrects that receipt. M4b allocates that receipt. M4c derives per-record settlement. M4d releases excess allocations as unapplied credit for the same customer. Supplier payments and Paid now stay M5. The first expense-advance checkpoint is §23. Example 2 through confirmation is §24. Paying a reimbursement and salary stay later M7 and M8. Counted balances stay M9. Named funding, loan, and equipment purposes stay M10.

## 2. Sequence

| Checkpoint | What it does | Still closed |
|---|---|---|
| **M1a** | Implemented. Creates a cash or bank account and stores one opening amount and opening date. | Settlements, opening corrections, retirement. |
| **Immediate transfers** | Implemented. One internal writer, one immediate fee-free transfer, transaction history, and account history (§15). | Fees, in-transit transfers, and a public generic incoming or outgoing endpoint. |
| **M3a** | Implemented in §16. Void or replace one already recorded immediate fee-free AMD transfer. This is not all of M3. | Opening corrections, fees, in-transit transfers, payments, employee settlements, reconciliation, and corrections of other movement kinds. |
| **M4a** | Implemented in §17. Receipt-aware balances and history, one unallocated customer receipt, and correction of that receipt from Cash & Bank. | Allocations, order-payment controls, settlement activation, supplier payments, refunds, fees, and employee settlements were later checkpoints. M4b and M4c are now implemented. |
| **M1b** | A public single-movement post. | Not authorized. P-48 is not approved. M1a does not implement it. |

## 3. Amounts and currency

P-44 is confirmed for accounts. It does not resolve display rounding for other currencies (Q-32).

- The account stores `AMD`. M1a accepts no other currency.
- Request and response amounts are canonical decimal strings. Parsing uses the exact decimal text. A fraction, an exponent, a grouping separator, or a value that does not round-trip is rejected. Nothing is rounded and nothing is converted (A-FIN-06, Q-06).
- Storage is `numeric(18,2)`. The opening amount is a whole dram from 0 through 999,999,999,999. A future movement would be a whole dram from 1 through 999,999,999,999. The accumulated balance may exceed the opening maximum and must stay a whole dram from 0 through 9,999,999,999,999,999. The agreed-price maximum (A-PRC-15) and the purchase-total maximum (A-PUR-29) do not cap that lifetime balance.
- A supplier quotation may still be USD, EUR, RUB, GBP, or CNY (A-PUR-16). A designated estimate still returns its stored unit, including a non-AMD unit (A-CAL-24).

## 4. Accounts

One account is a cash box or a bank account (A-FIN-04). The kind is `cash` or `bank`.

Fields: name, kind, currency, opening amount, opening business date, optional responsible employee, acting user, idempotency key, and recorded time. The responsible employee is a reference to an employee. It grants no permission (A-ACC-09). Naming one requires `people.view_employees`. Without that permission the request is rejected before the employee is looked up, and a response omits the employee identity.

The opening amount is the balance at the start of the opening business date, before any movement on that date (P-46). The opening date is on or before today in the company time zone. When no company profile exists, that zone is Asia/Yerevan (P-08). A future date is rejected.

In M1a the balance is the opening amount, counted once (`AccountBalances.Current`). A later slice can add signed movements after that amount without storing a second balance column.

Creating an account is one financial command, `finance.create_account`, in the existing runner (P-27, A-PRC-12). The account row stores the actor and the idempotency key, unique together. The account and its opening fact commit together or not at all.

M1a does not expose a change to the name, kind, currency, opening amount, opening date, or responsible employee. It does not expose deletion, balance adjustment, or retirement. A mistaken opening is not overwritten. Those corrections, and any retirement rule, are not approved. The account row is sealed against update and delete so an unapproved change cannot bypass the command.

## 5. Movements

Movement posting is outside M1a. Q-50 is resolved: M1a records accounts and opening amounts only. P-48 is not approved. There is no unclassified receipt, unclassified payment, or Record payment action.

The rules below are recorded for the later posting slice. They are not an API in M1a.

A movement would be an immutable posted row: account, direction `in` or `out`, purpose, positive amount, currency copied from the account, business date, note, actor, recorded time, posting sequence, and idempotency key. There is no update and no delete. A correction, when M3 exists, appends another movement and a link (A-FIN-08).

The business date is on or after the opening date and on or before today in the company time zone (P-46). A future date is rejected because the record describes money that has already moved (A-GEN-07). M1 has no closed period. A later reconciliation cutoff (M9, the remaining part of Q-20) can refuse dates on or before that cutoff without rewriting these rows.

Order is the business date, then a server-assigned posting sequence for that account (Q-49). The recorded timestamp is audit information. It is not the ordering key.

Under the account lock, the next sequence is one greater than the highest sequence already stored for that account, or 1 when the account has no movements. The number is stored on the movement. Existing rows are not renumbered, and a new number is not placed between numbers already stored. A backdated movement can have a higher sequence than a movement on a later date and still sort first, because the business date is the first key. Another movement on a date that already has movements sorts after those existing rows. This is how P-46 is applied. It does not change the approved order.

## 6. Balance check

The balance is the opening amount plus incoming movements minus outgoing movements. The opening amount is counted once and is not a movement. Account list, account details, the AMD total, and account history all use that balance inside one repeatable-read snapshot. The AMD total is the sum of those balances for the full matching set, not the sum of one page.

A transfer command takes both account locks in §8 before it reads balances or writes, then reads the opening amount and the effective movements again. Because the new sequence is one greater than every sequence already stored, the new leg sorts after every effective movement on its business date and before every movement on a later date. The walk adds the effective movements on or before that date, adds the new leg, and then checks every later effective movement. A point below 0 or above 9,999,999,999,999,999 is rejected and the command rolls back (P-44, P-45). There is no overdraft allowance. With no corrections, every posted leg is effective. After a correction, only the effective entries in §16 are walked. Offset rows and superseded rows are not.

Example, for that later slice. Opening 10,000 on 1 October. Incoming 50,000 is stored on 10 October at sequence 1. The balance on 16 October is 60,000. An outgoing 20,000 dated 2 October is assigned sequence 2 and sorts on 2 October, before the receipt. From 2 October through 9 October the balance would be −10,000, so the command is rejected. Today's remaining 40,000 does not make that posting valid.

Same-day example. Opening 10,000. On 5 October the account already has outgoing 8,000 at sequence 1 (balance 2,000) and incoming 5,000 at sequence 2 (balance 7,000). Each new outgoing below is a separate attempt against those two stored rows. It is assigned sequence 3 and sorts after both. Outgoing 3,000 leaves 4,000 and is accepted. Outgoing 8,000 leaves −1,000 and is rejected. The server does not insert a sequence between 1 and 2.

## 7. Reads, retry, and recovery

A list of accounts, one account, account history, and a transfer list or transfer are each read in one `ReadSnapshotAsync` snapshot (`IsolationLevel.RepeatableRead`). The AMD total is the sum of the opening amounts plus posted movements for the full matching set, not the sum of one page. A movement committed by another session after the snapshot starts is absent from that response. A later page request is a new snapshot, so an offset page can shift when a transfer commits between requests.

Create uses the existing financial idempotency path. The record does not expire (A-PRC-12). The same actor, command, key, and payload returns the one account and the one opening fact. A different payload returns 422 `IDEMPOTENCY_KEY_REUSED` and writes nothing. An overlap returns 409 `IDEMPOTENCY_IN_PROGRESS`. Validation failures roll back, leave no idempotency record, and a retry validates again.

A lost response keeps the original request and the original key. The client does not mint a replacement key while the outcome is unknown. Recovery repeats the authorization check, then loads the committed row and rebuilds the response. It does not return a stored response body and it does not reveal another actor's result. A failed lookup leaves the key in place.

## 8. Locks

The lock helper and the existing order apply (`02` §5.4). Finance entity order is accounts, then obligations. An account lock uses module rank Finance, entity order Account, namespace `2_000_001`, and a hash of the account id. That namespace is distinct from the obligation namespace `2_000_002`.

M1a locks the new account and no obligation. A transfer locks both accounts through `FinanceAdvisoryLocks.Accounts` before any balance read or write, ordered by advisory key and then account id (§15). It does not add a balance or sequence column to the sealed account and it does not weaken `finance_accounts_seal`. A supplier payment locks the account and then `FinanceAdvisoryLocks.Payable(purchaseId)` (§18, A-FIN-26).

## 9. Permissions

P-47 is confirmed for view and management. Q-25 stays open for every other finance, purchasing, salary, and administration grant.

- `finance.view_accounts` is enforced. It permits account balances and history. Its sensitivity is `account_money`.
- `finance.manage_accounts` is enforced. Creating an account requires this code and `finance.view_accounts`, on the command, on replay, and on recovery. Holding only one of them returns 403 and no amounts.
- `finance.transfer_between_accounts` is enforced with `finance.view_accounts` for recording a transfer, including replay and recovery (P-52). It does not grant account management, a customer payment, a supplier payment, or a correction.
- `finance.post_account_movements` stays documented and is not in the catalog. This checkpoint does not grant it.

`finance.view_customer_money`, `finance.view_employee_money`, `purchasing.record_purchases`, `costs.view_actual`, and `sales.agree_price` do not grant account access. The responsible employee receives 403 when that person has neither account permission.

View, management, and transfer are ordinary catalog permissions. They are not Director-only (P-35). Catalog synchronization grants them to the Director role. It does not grant them to any other role. A later explicit grant is how anyone else receives them (A-ACC-07). The transfer code can be granted without making it Director-only.

M3a correction authority is active Director membership plus `finance.view_accounts` (P-56). It is not a new delegable code. Transfer authority does not include correction. Management does not include correction (A-ACC-08). The command, replay, and recovery recheck both.

## 10. Later slices on this foundation

- The immediate-transfer checkpoint uses the internal post in §5 and §6. It is implemented. A public generic incoming or outgoing endpoint stays unauthorized. The movement purpose check accepts only `internal_transfer`. A later workflow widens that check in its own migration and still creates the movement through `AccountMovementWriter`.
- **M2** remains the later scope for a fee movement and explicit in-transit handling (A-FIN-05, Q-20). This checkpoint does not implement that scope. A completed fee-free pair does not increase both balances and does not change the AMD total.
- **M3a** is the correction of one already recorded immediate transfer (§16). It is implemented for that record only. It appends a linked correction and does not edit the original (A-FIN-08). It does not by itself create a customer refund. A mistaken opening is corrected in a separately authorized slice, not by editing the account. Fees and in-transit transfers are not part of M3a. The rest of M3 is not implemented.
- **M4a, M4b, M4c, and M4d** are implemented in §17. A receipt is one incoming movement. Allocation is a different record and moves no account money (A-FIN-03, A-FIN-09). A price below the allocated sum requires the confirmed release in §17.6 (A-PRC-20). Settlement is derived per record.
- **M5a** is implemented in §18 (A-FIN-26…A-FIN-29). **Paid now** is implemented in §19 (A-PUR-07). A failure of that command leaves neither the purchase nor the movement. M5a does not implement Paid now. Supplier-payment correction (§20), supplier advances (§21), refunds against supplier advances (§22), and the read-only supplier-settlement card are implemented for synthetic testing.

The rest of M3 and M5 are not started. M4c and M4d are implemented.

## 11. UI

The approved structure stays (A-FIN-01): Transactions, Accounts, and Employees. References `05-transactions` and `06-accounts` supply the structure. Their rows are examples. Client payments, supplier payments, advances, salary, and the amounts in those images are not records from this checkpoint.

Accounts and Transactions are usable. Transactions lists immediate transfers and can record one when the caller has transfer authority. Employees stays unavailable. Check balance stays unavailable (M9). There is no Record payment action and no fee. An active Director who can view accounts can void or replace a current transfer record from its details (§16). A viewer without transfer authority can read transfers and account history and cannot record a transfer. Transfer authority without Director membership cannot correct a record.

Accounts shows the name, the cash or bank kind, a cash icon for cash, the AMD balance, the opening date, and the opening amount. The responsible employee is shown when the caller has `people.view_employees`. A viewer can open details and cannot create an account. Create and details use the shared panel, with inline validation, an outlined Cancel, Close, dirty-draft protection, and loading, error, and empty states. An uncertain save keeps the original key.

The opening amount is described as the balance at the start of its date. It is not shown as a payment.

A standalone order or a project with a receivable can record one receipt and its first allocation in the same command. That control does not say Paid or Completed. Cost cards do not gain a payment control.

## 12. M1a acceptance

1. **Authorization.** A caller without `finance.view_accounts` receives 403 and no account balance. View without management cannot create. Management without view cannot create or recover. `purchasing.record_purchases`, `finance.view_customer_money`, and `costs.view_actual` do not grant access. A responsible employee with no account permission receives 403. Replay and recovery repeat the checks and do not reveal another actor's account.
2. **Opening fact.** Zero and 999,999,999,999 are accepted. Fractions, negatives, and larger openings are rejected and are not rounded. Cash and bank accounts both store AMD. The balance equals the opening amount. One account produces one opening fact and no movement.
3. **Dates.** A future opening date in the company time zone is rejected. The date uses that zone and the application clock.
4. **Rollback and retry.** A fault after the account insert and before commit leaves no account and no idempotency row. The same key and payload returns the one account. A changed payload returns 422. An overlap returns 409. The financial idempotency row has no expiry. Recovery with the original key returns the committed account.
5. **Unchanged obligations.** Creating an account leaves receivables, payables, payments, purchases, allocations, agreed prices, and work completion unchanged.

The movement checks in the earlier proposal — concurrent spending, the 2 October backdated rejection, and the same-day sequence rejection — belong to the posting slice. They are not M1a checks.

## 13. Remaining gap

Name changes, responsible-employee changes, retirement, and correction of a mistaken opening are not approved. M1a does not invent those rules. The sealed account row is how an unapproved edit is refused until a later slice defines the correction.

## 14. Unchanged

Customer receivables, supplier payables, agreed prices, purchases, allocations, quotations, internal rates, saved calculations, and estimated-cost designations stay as they are. Order completion still requires settlement that this checkpoint does not record (P-12). Display rounding for currencies other than AMD stays Q-32. Currency conversion stays Q-06.

## 15. Immediate transfers

P-50, P-51, P-52, P-53, and P-54 are confirmed. P-55 is not. The review corrections in `docs/reviews/finance-movement-foundation-review.md` are part of this mechanism.

One public command, `finance.transfer_between_accounts`, class `financial`, resource `transfer`. There is no public generic incoming or outgoing route. The command writes one immutable transfer and two immutable movements. `AccountMovementWriter` is the only code that constructs a movement. A future receipt, payment, settlement, or correction has to call that path. This checkpoint does not add those commands.

The request carries the source account, the destination account, the amount, the currency `AMD`, the business date, an optional note, and `completionDeclared`. The date is required. The server does not fill it in. The currency must be `AMD`. The amount is a whole dram from 1 through 999,999,999,999. The note, when present, is 1 to 500 characters after trimming. A blank note is stored as no note. `completionDeclared` must be true. The stored declaration is the sentence in P-53, together with the actor and `recorded_at`. That sentence is the user's declaration, not a check with a bank. A fee is not stored and is not subtracted (P-51).

The fingerprint is the source id, the destination id, the canonical amount, `AMD`, the business date, the note, and the confirmation, in the order sent. Source then destination is not the same transfer as the opposite direction.

Inside the runner, after the idempotency claim, the command checks the transfer permission again. It locks both accounts through `FinanceAdvisoryLocks.Accounts`, which drops duplicate ids and orders the locks by advisory key and then by account id. PostgreSQL waits on that key. Ordering by the account id alone can invert the wait when two hashes collide, so this order is intentional and is limited to these account locks. `LockPlan` is unchanged. The command then re-reads both accounts and rechecks the business date with `context.UtcNow` and the company time zone. The date must be on or after both opening dates and on or before today. Each leg receives `max(posting_sequence) + 1` for its account. The balance walk in §6 runs for both accounts before the commit.

The transfer row and the outgoing movement flush first. The incoming movement flushes second. A fault after the first flush rolls the transfer, the outgoing leg, and the idempotency claim back. At commit, deferred constraint trigger `finance_transfers_pair_ck` requires exactly two movements for that transfer: one `out` on the source and one `in` on the destination, with the transfer's amount, `AMD` currency, business date, and purpose `internal_transfer`. Row checks and `UNIQUE (transfer_id, direction)` reject a third leg. `UNIQUE (account_id, posting_sequence)` rejects a duplicate sequence. `UNIQUE (actor_user_id, idempotency_key)` rejects a duplicate effect of the same key. Both new tables reject update and delete. `finance.accounts` and `finance_accounts_seal` are unchanged. The account row gains no balance column and no sequence column.

Index `finance_movements_account_date_seq_idx` is `(account_id, business_on, posting_sequence)`. The unique sequence index does not replace it.

The transfer response contains the transfer id, both account ids, names, and kinds, the amount, the currency, the business date, the note, the stored declaration, both posting sequences, and the recorded time. It contains no balance and no responsible employee. Account balances are read from the account routes.

Transaction history is ordered by business date descending, then transfer id descending. That order is for display. It is a total order. Each response is one repeatable-read snapshot, so the count and the page agree. A transfer committed between two page requests can still shift offset pages. Account history is ordered by business date, then posting sequence. The opening fact is shown once and is not a movement. A leg is labeled as a transfer in or out. It is not income and it is not an expense.

Replay and recovery recheck both permissions and rebuild the transfer from the committed rows. Another actor's key returns 404 and does not include the account names. Losing the transfer permission makes replay and recovery return 403.

Correction of a recorded transfer is §16. The ordinary transfer command still adds one new leg. It walks the effective history, which is every posted leg when nothing has been corrected.

## 16. M3a — correct one immediate transfer record

P-55, P-56, P-57, and P-58 are approved for this section. M3a corrects a recorded immediate, fee-free AMD transfer (§15). It does not complete M3. Opening-balance corrections, account name or employee changes, fees, in-transit transfers, customer and supplier payments, refunds, employee settlements, and reconciliation stay outside it. Q-20, Q-25, Q-32, and Q-33 stay open.

### Two different actions

A recording mistake and a later real movement are not the same event (P-56).

- **Correct the record.** The entered transfer was duplicated, the amount, account, or business date was wrong, or no transfer happened. The original row, its actor, its recorded time, and its declaration stay. A new correction record links to that target and says why. Its legs remove or replace the recorded effect. They are not a declaration that money moved again.
- **Record a return.** The original transfer happened. Money later moved back. Use the existing Record transfer workflow, with the accounts reversed and the date the money actually returned. That command does not void or replace the original.

### Approved choices

| Choice | Rule | Home |
|---|---|---|
| Void or replace | Void when the record should not exist. Replace when the amount, account, or date was wrong. Each is one atomic command. The original row stays. | P-56 |
| Dates | Offset legs use the target's business date. A replacement date is explicit and is not defaulted. It must meet both replacement accounts' opening dates and today in the company time zone. | P-55 |
| Authority | An active Director, using the existing Director-membership check, plus `finance.view_accounts`. Transfer authority does not correct. Recheck on execution, replay, and recovery. | P-56 |
| Reason and confirmation | A reason of 1 to 500 characters is required. The confirmation starts unchecked: "This corrects a recording mistake. It does not mean the money moved again." Store that sentence with the actor and the recorded time. A missing or false confirmation is rejected. | P-57 |
| Effective history | Validate the complete resulting effective history. Do not count a superseded record together with its offsets. Do not treat a temporary reversal as its own economic event. An offset cannot hide an invalid balance elsewhere in that history. | P-55, P-58 |
| A corrected history would break | Reject the whole command and keep the original effective record. Write nothing. Do not invent a movement for money that did not move. | P-55 |
| One current record | Only the current effective transfer or replacement can be corrected, once. Another key cannot correct that target again. A void ends the chain and does not revive an ancestor. | P-58 |

### What one command writes

One financial command, `finance.correct_immediate_transfer`, class `financial`, resource `transfer-correction`. It is not `finance.transfer_between_accounts` and it is not a public generic movement route.

The original transfer and its two movements stay sealed. The command inserts one immutable correction and its new movements. A void inserts two offset legs: incoming on the original source and outgoing on the original destination, for the original amount and currency, on the offset date. A replacement inserts those two legs and two more: outgoing on the corrected source and incoming on the corrected destination, for the corrected amount, on the replacement date. The AMD total of all accounts does not change, because every leg still has an opposite leg of the same amount.

The correction stores the target, the action, the reason, the confirmation sentence, the actor, the recorded time, and the idempotency key. A replacement also stores the corrected accounts, amount, and business date. Exactly one target is set: the original transfer, or the latest correction when that correction is itself the effective record. A unique target index prevents a second correction of the same target under another key. The command checks that under the account locks and the index is the backstop.

The fingerprint is the target, the action, the replacement accounts, amount, and business date, the reason, and the declaration. The same actor, command, key, and payload return the one correction. A changed payload returns 422 `IDEMPOTENCY_KEY_REUSED`. An overlap returns 409. Recovery is actor- and command-scoped, rebuilds the correction from the committed rows, and does not return a stored response body. Another actor's key returns 404 and does not include the account names. Losing Director membership or account visibility returns 403 on replay and recovery. The client keeps the original key while the outcome is unknown.

### Records

- **Original.** The immutable transfer and its two `internal_transfer` movements. They stay sealed.
- **Superseded.** An original, or a replacement, that a later correction targets. It stays readable. It is not an economic entry.
- **Replacement.** A `replace` correction. While it is the tip of the chain, its two replacement legs are the economic record of that chain.
- **Voided.** A chain whose tip is a `void` correction. That chain has no economic entry. Ancestors do not become effective again.

### Audit entries and economic entries

Offset legs are audit bookkeeping. A void stores two: incoming on the target's source account and outgoing on the target's destination, for the target's amount and currency, on the target's business date. A replacement stores those two and a corrected pair: outgoing on the corrected source and incoming on the corrected destination, for the corrected amount, on the replacement date. Their purpose is `transfer_correction`. They are not an `internal_transfer` and they do not use the P-53 sentence.

Economic entries are the only rows that affect a balance:

- the two legs of a transfer that no correction targets;
- the two replacement legs of the tip, when the tip is a replacement.

Offset legs, superseded transfer legs, and superseded replacement legs are not economic entries. A void therefore removes the target's economic effect. A replacement substitutes the corrected facts for the target. The walk does not count the superseded facts and the offsets as well, and it does not treat the offset-then-replacement steps as balances that happened.

### Effective order

The only order is the business date, then the economic sequence (P-46). The recorded time is audit information. There is no third key.

Every stored movement still receives an append-only `posting_sequence`, one higher than the highest sequence already stored for that account. That sequence keeps the unique audit index. It is not always the economic sequence.

- An ordinary effective leg uses its `posting_sequence`.
- A replacement leg on the **same account and the same business date** as the leg it substitutes uses that leg's economic sequence. It occupies the same slot. A later same-day movement keeps its place after that slot.
- A replacement leg on a **different account or a different business date** has no slot to occupy. Its economic sequence is its own new `posting_sequence`. It follows every posting already stored on that account. On the replacement date it follows postings already on that date, because those have lower sequences, and it precedes later dates because the date is the first key. The command does not insert it between existing postings on that date.

Same-date amount change. B opens at 0. On 2 October sequence 1, B receives 5,000. On 2 October sequence 2, B sends 4,000. Replacing the receipt with 4,000 on the same date and account puts the corrected 4,000 in sequence 1. The economic order stays receipt, then the real 4,000 outgoing. Balances are 4,000 then 0.

Same-date amount change with a later date. B opens at 0. On 2 October sequence 1, B receives 5,000, and that should have been 4,000. On 10 October sequence 2, B sends 4,000. The corrected receipt occupies sequence 1 on 2 October. The 10 October outgoing stays sequence 2. Balances are 4,000 then 0. The offset outgoing of 5,000 is not an economic entry, so the walk does not stop at 0 on 2 October and then reject the later outgoing.

Changed date. The replacement leaves the old date. On the new date its economic sequence is the new append-only sequence, so it sorts after economic entries already on that date. If that order would put a balance outside the floor or the ceiling, the correction is rejected. It is not moved ahead of those entries.

Changed account. The old account loses the economic entry. The new account has no prior slot, so the new leg uses the next `posting_sequence` on that account and sorts by the replacement date and that sequence. A replacement that changes the source, the destination, or both locks every account that loses an entry and every account that gains one.

### Balances

The current balance is the opening amount plus the signed economic entries. The balance after each economic entry, in the order above, is the historical balance. Account list, account details, the AMD total, account history, correction validation, and the ordinary transfer walk all use this set. There is no stored balance column.

Account history lists economic entries only, ordered by business date and economic sequence, with the balance after each entry taken from the full walk. A superseded fact and an offset are not history lines, so an offset is not shown as a movement that drives the running balance below zero. They remain on the transfer's correction chain. History is server-paged. Each request is one repeatable-read snapshot, so the count and the page agree. A transfer or correction committed between two page requests can still shift offset pages. The balance after an entry is the balance in the full effective history, not a balance restarted at the page.

A well-formed correction keeps the sum of all stored signed movements equal to the economic sum, because each offset cancels the facts it supersedes and each replacement pair has equal opposite legs. Reads still use the economic set, so the displayed balance does not depend on that cancellation being re-derived by the caller. A fee-free void or replacement does not change the AMD total across accounts.

### Locks and rejection

The command reads the immutable target only to learn which accounts to lock, including any replacement account in the request. It then locks those accounts through `FinanceAdvisoryLocks.Accounts` before the financial re-read and before any write. After the locks it re-reads the target, the chain, and the accounts, rechecks Director membership and account visibility, and rechecks the replacement date with `context.UtcNow`. A target that is no longer the tip is rejected. A voided target is rejected. Sequences are assigned only then. Offset legs are assigned before replacement legs. Stored rows are not renumbered. `LockPlan` stays unchanged.

The walk then covers the complete resulting effective history of every affected account, from the opening amount through the last economic entry. The floor and ceiling stay 0 and 9,999,999,999,999,999. One failure rejects the whole command. No correction and no leg is stored. The previous effective record stays.

Near the ceiling, an offset that would temporarily return a large outgoing amount is not an economic incoming. A replacement whose economic history stays inside the ceiling is not rejected because that offset exists.

An earlier invalid point is not hidden. Opening 0. On 2 October B receives 5,000. On 3 October B sends 4,000. On 10 October B receives 10,000. Replacing the 2 October receipt with 1,000 leaves 3 October at −3,000 even though the final balance would be positive. The command is rejected.

A void that cannot pass the walk is rejected the same way. A opens at 10,000 and B at 0 on 1 October. On 2 October an erroneous transfer moves 9,000 from A to B. On 3 October a real transfer moves 9,000 from B back to A. Voiding the 2 October record removes B's incoming. B's 3 October outgoing is then −9,000. The command stops and the 2 October transfer stays. The user is not told to record an incoming amount that did not arrive. If the 3 October transfer is itself an erroneous immediate transfer, that later record is the one to correct first. If it was real, this void is not a factual correction, and a disagreement with a counted balance waits for M9.

An opening-date failure is separate. A replacement dated before either corrected account opened is rejected. The offset date is the target's date, which already satisfied the target's accounts.

The ordinary transfer command does not call this correction walk one leg at a time. It adds its one new leg to the same effective history and walks that history (§6). It does not treat offsets as economic entries.

### Posted pair and correction shape

Ordinary transfer integrity stays. `finance_transfers_pair_ck` still requires exactly two `internal_transfer` legs when a transfer commits. `UNIQUE (transfer_id, direction)` still rejects another in or out on that transfer. The transfer declaration check still allows only the P-53 sentence. A correction is not stored as another transfer, and its legs are not added to the original transfer.

A movement has either a transfer id or a correction id, not both. `internal_transfer` belongs to a transfer and has no leg role. `transfer_correction` belongs to a correction and uses one of `offset_source`, `offset_destination`, `replacement_source`, or `replacement_destination`. `AccountMovementWriter` is still the only movement constructor.

`finance.transfer_corrections` is sealed. Exactly one target is set: a transfer, or a correction. A unique index on each target column prevents a second correction of the same target. A void stores no replacement facts. A replacement stores the corrected accounts, amount, and business date. The reason, the P-57 sentence, the actor, and the recorded time are required. Update and delete of a committed correction or movement are rejected.

Deferred constraint triggers check the correction shape at commit, and again if a later movement names that correction. A void has the two matching offset legs and nothing else. A replacement has those legs plus the corrected pair. A correction of a void, a cycle, a wrong account, amount, currency, direction, or date, and a late extra leg are rejected by the database. Ordinary `CHECK` constraints do not see another row, so the cross-row shape is a deferred constraint trigger. The correction-to-correction foreign key is deferred to commit so both rows of a cycle are visible to that trigger; a committed cycle is rejected. Seals and Restrict foreign keys stay. The account seal and the account's opening facts stay. The account gains no balance column and no sequence column.

A fault after the offset flush and before the replacement flush rolls the correction, the legs, and the idempotency claim back.

### Reads and the screen

Transfer details keep the original facts and the chain: each correction's action, reason, declaration, recorded time, and, for a replacement, the corrected facts. The chain says which record is current. A correction is not a second row in the transaction list. The list stays ordered by business date descending, then transfer id descending, one snapshot per request.

The controls sit in the existing transfer details panel. Only an active Director who can view accounts sees them. The two actions are separate: void this incorrect record, and replace with corrected facts. Neither is offered for a superseded or voided target. A replacement can be corrected while it is the current record. The panel shows the original facts, the proposed replacement when there is one, the effective business date, the affected accounts, the reason, and the unchecked declaration. It says that this does not move money again and that a real return uses Record transfer. Cancel is outlined. Close is outlined. A dirty draft asks before leaving. The panel scrolls inside the workspace. While the command is in progress, the original key is kept and the fields and the submit control stay disabled. A lost response uses that key. `IDEMPOTENCY_KEY_REUSED` resolves the original key and does not post a new correction.

There is no refund, fee, in-transit, opening-correction, or reconciliation control.

### Acceptance

1. Void one duplicate erroneous transfer. A second key targeting it is rejected. The original stays readable.
2. Replace a wrong amount. The current balances match the corrected amount, and the original amount remains visible in the chain.
3. Replace a wrong destination. The original destination loses the effect and the corrected destination gains it. All three accounts are locked.
4. Correct a business date. The offset stays on the original date and the replacement uses the entered date.
5. Correct a record after later movements. The combined walk accepts it when every later balance stays inside the floor and ceiling.
6. Reject a corrected history that would go below zero or above the ceiling. No new rows are stored.
7. Two keys cannot correct the same target. The same key and payload return one correction. A changed payload returns 422.
8. A fault between the offset and the replacement leaves neither. A committed correction with a lost response is recovered with the original key.
9. Losing Director membership or account visibility blocks replay and recovery and discloses no other actor's correction.
10. A fee-free void or replacement leaves the sum of AMD balances unchanged.
11. Obligations, purchases, allocations, agreed prices, costs, and work completion stay unchanged.

## 17. Customer receipts — M4a through M4d implemented

M4a implements receipt-aware effective history and an unallocated customer receipt. Migration `20261016195214_AddUnallocatedCustomerReceipts`. M4b adds the obligation customer, allocation history, and the allocation triggers. Migration `20261016205818_AddCustomerReceiptAllocations`. M4c derives settlement per owner. M4d confirms a price reduction below those allocations and releases the excess as unapplied credit for the same customer. M4d adds no migration. A receipt can stay unapplied or be allocated to the same customer's obligations. Allocation and release move no account money. `finance.record_customer_receipts` and `finance.allocate_customer_receipts` are enforced. Catalog sync grants each to Director only. The cancellation decision is A-FIN-48 through A-FIN-52. Recording an authorized payout is A-FIN-53. Correcting that payout is A-FIN-54 through A-FIN-57. This section does not restate those rules. Money the customer sends back later, fees, in-transit transfers, salaries, employee settlements, and foreign currency stay out.

A receipt records money already received. It is one incoming movement on one existing AMD cash or bank account, through a new `AccountMovementWriter` method and purpose `customer_receipt`. It is not an internal transfer. Allocation writes no movement. One receipt is one row from Cash & Bank or from the order or project (A-FIN-02). A receipt does not change an agreed price or a cost (A-FIN-03).

### 17.1 Decisions

| Rule | What was approved |
|---|---|
| A-PRC-20 | A Director may confirm a price below the allocated receipts. The excess becomes unapplied credit for the same customer. The price version, receivable adjustment, and allocation releases commit together. No movement. Refund due waits for M6. Without that confirmation, the reduction is rejected. Remaining debt cannot go negative. |
| A-FIN-19 | Releases undo the newest effective allocation first, by server posting order, not by the receipt's business date. The last allocation needed may be partial. The proposed releases are shown before confirmation. Allocation rows are never deleted. |
| A-CMP-08 | An explicit project finish is allowed when every non-cancelled child is finished. A cancelled child does not block it and does not change the project price or receivable. Charges and refunds stay outside this rule. |
| A-FIN-20 | Confirms P-31. Work viewers see the payment label and no amount. Customer amounts, payer identity, notes, work links, and allocations need `finance.view_customer_money`. Account viewers see the amount, the date, and the label "Customer receipt" only. Customer-money visibility does not reveal account names or balances. |
| A-FIN-21 | `finance.record_customer_receipts` and `finance.allocate_customer_receipts` are separate delegable codes. Catalog sync grants them to the Director role only, when the checkpoint that uses each code is implemented. Transfer permission grants neither. Recording also needs account view and customer-money view. Allocation needs customer-money view and does not grant account view. A receipt posted with its first allocations needs both action permissions. Correction is an active Director with both view permissions, rechecked on the command, replay, and recovery. |
| A-FIN-22 | The order or project screen posts the receipt and its first allocations in one command. The same key recovers both. An inactive customer may still pay and may still be allocated. A receivable marked cancellation pending accepts no new allocation; the receipt can stay unapplied. |
| A-FIN-23 | A wrong customer is corrected by one void-and-replace. Old allocations are released. The replacement receipt is unallocated. The command rejects if the unwind is unsafe. It does not post a refund or a second real receipt. If the correction would make finished work outstanding, the user must confirm. The finished mark stays. The derived status becomes Awaiting payment. Production is not reopened. |

`finance.record_customer_receipts` and `finance.allocate_customer_receipts` are in `PermissionCatalog`. Allocation does not grant account visibility.

### 17.2 Effective history

`EffectiveHistory.ForAccount` includes effective receipts and receipt corrections (`EffectiveHistory.cs`). A receipt increases the account balance once. An unknown movement purpose throws.

- A `customer_receipt` movement is an economic incoming. It has no counterparty account. The history line does not invent one.
- A receipt-correction offset is not economic. A superseded receipt movement is not economic.
- A replacement on the same account and the same business date keeps the substituted economic sequence. A different account or date uses its own posting sequence, as M3a does for transfers.
- Any other purpose throws. It is not dropped.
- `FinanceLedger.LoadAsync` loads receipts and receipt corrections with transfers. Account list, account history, ordinary transfer validation, and transfer-correction validation all use that walk (`AccountAdministration.cs`, `TransferAdministration.cs`, `CorrectionAdministration.cs`, `FinanceLedger.Signed`).

A receipt increases the AMD total. A fee-free transfer does not. Do not reuse the transfer aggregate assertion for a receipt.

### 17.3 Records

Reuse the existing `customer_receivable` obligation. Do not add a second receivable. A project child has none and has no payment route (A-CMP-02).

M4b adds the customer to the obligation: `customer_company_id` or `customer_contact_id`, never both, immutable, with Restrict foreign keys to partners. The price workflow copies the pair from the work row it has already locked, once, when the receivable is created. Later allocation compares the receipt's pair with the obligation's pair inside Finance and does not read Work. The M4b migration backfills existing receivables from `work.orders` and `work.projects` by owner id in the same reviewed migration as the allocation tables. A representative who is not also a client is not a personal customer. A company-linked contact who holds the Client role can be the customer of a personal receipt. A company receipt does not pay that contact's personal obligation. The stored pair is compared, not the contact's company link.

A replacement is a new receipt row. The correction row links the old receipt to that replacement. The original stays sealed. Current capacity is the replacement's amount minus net allocations on that row. A voided or superseded receipt has zero net allocation at commit. Account history shows the current economic incoming. The chain still shows the earlier receipt.

Allocation rows are append-only: allocate, release, correction, or price-change release. They are never deleted. Net allocation is the sum of the deltas.

### 17.4 Capacity and locks

Two caps, both re-read after the application locks and both enforced by a deferred trigger:

- Net allocations on a current receipt are at least zero and at most that receipt's amount.
- Net allocations on an obligation are at least zero and at most the sum of its adjustments.
- The net on one receipt and one obligation is at least zero. A release cannot hide an excess by driving that pair below zero.
- A receipt correction leaves a zero allocation net on the corrected receipt. A release in the same transaction is visible to that check. The correction command is what writes the release. The trigger does not delete allocations by itself.

A superseded receipt's net is zero. A cross-customer pair is rejected. A supplier payable is not a target, and the trigger reads the kind before it takes a lock. An ordinary CHECK cannot express these sums.

Receipts are sealed, so the receipt cap cannot bump a column on `finance.receipts`. `finance.allocation_serial` holds one epoch row per receipt. The allocation trigger and the correction trigger update that epoch. Obligations can be updated, so `finance.obligations.allocation_epoch` is the receivable token. The adjustment trigger updates it after the kind check. The application does not read or write these epochs.

The update changes a non-key column, so PostgreSQL takes `FOR NO KEY UPDATE`. That mode does not conflict with the foreign-key `FOR KEY SHARE` taken by the allocation insert, so two inserts no longer deadlock on the receipt or the obligation. The two epoch updates do conflict with each other. One waits until the other commits, then its sum runs.

Under Read Committed the waiting statement takes a new snapshot, so the sum includes the allocation or the cancellation that committed while it waited. Under Repeatable Read or Serializable, an update of a row that changed after the transaction's snapshot raises `40001` and aborts. The invalid sum does not commit. `40001` is the same retryable conflict as a deadlock. A trigger `P0001` stays a database rejection and is not turned into a successful command.

`FinanceEntityOrder` gains Receipt between Account and Obligation. Obligation moves from 2 to 3 in that same change. Advisory keys stay ordered by `FinanceAdvisoryLocks`, not by the raw Guid. Work rank 7 stays before Finance rank 10.

| Command | Lock plan, then re-read |
|---|---|
| Record a receipt with no allocation | The account. |
| Record a receipt with its first allocations | The account, then the new receipt, then each obligation in advisory-key order. Reload the obligation after that lock. |
| Allocate or release only | The receipt, then the obligations. No account lock, because no movement. Reload the obligation after that lock. |
| Correct amount, account, or date | The work owners of the current allocations, projects before orders, then every affected account, then the receipt, then each obligation that still has a net allocation. Re-read the finished mark after the work locks. If an allocation owner appears that was not locked, return 409 `CONFLICT_RETRY` and write nothing. |
| Wrong customer | The same plan. Release every allocation, void the old receipt, insert an unallocated replacement for the correct customer. |
| Price change that stays at or above allocations | The existing work lock, then the obligation. Compare the allocated sum under that lock. |
| Price below allocations, once M4d exists | The work lock, then the receipts named by the current allocations, then the obligation. If the receipt set grew, return 409 `CONFLICT_RETRY` and write nothing. |
| Cancel | The existing work lock, then the obligation. It does not release allocations. |

A command does not lock an account or a receipt after an obligation. After the locks it re-reads the obligation, the unapplied remainder, the obligation remainder, and the finished mark when the completion warning applies. A cancellation that committed during the lock wait is the cancellation the allocation sees.

The application commands still take their advisory locks before inserting. The epoch update is the backstop for a writer that does not. M4d follows the price-below-allocations row in the table above. The release rows are written before the receivable adjustment, so the immediate allocation check still sees the previous obligation total. The deferred floor trigger checks both at commit. Those triggers were not changed. After those locks and a fresh read, a replacement that would keep a positive allocation on cancellation-pending work is rejected (A-FIN-24). The trigger remains the backstop.

### 17.5 Commands and recovery

`finance.record_customer_receipt` may include the first allocations. The fingerprint covers the account, the canonical amount, the business date, the customer pair, the note, the declaration, and the allocation pairs in a stable order. One lost response recovers that receipt and those allocations. It does not post a second receipt.

`finance.allocate_customer_receipt` is the later application. Its fingerprint is the receipt and the allocation pairs.

`finance.correct_customer_receipt` voids or replaces. A customer change is only the void-and-replace in A-FIN-23. Amount, account, and date may change on a replacement; allocations move with it only when the customer is unchanged, the new amount still covers them, and the receivable is not waiting for cancellation treatment (A-FIN-24). A smaller amount must name the reduced allocation set. The completion confirmation is part of the fingerprint when it is required. A correction may name the customer already stored on the receipt after that customer loses the Client role (A-FIN-25). Naming a different customer uses the current eligibility check.

Each command is its own financial idempotency type. The same payload replays. A changed payload returns 422. Overlap returns 409. Replay and recovery rebuild the response and recheck authority. Another actor's key is 404 and does not name the receipt, the customer, or an account. A response omits every field the caller cannot see, including search, filters, validation errors, and recovery.

Inactive customers are not rejected. A cancellation-pending receivable rejects a new allocation and still allows the receipt to remain unapplied.

### 17.6 Price reduction

A tax-only change adds a price version and no monetary adjustment (A-PRC-18). A monetary reduction that stays at or above the allocated sum adds the adjustment and releases nothing. A reduction below the allocated sum is A-PRC-20. The manual order command, the calculation-sourced order command, and the project command all use that one path. There is no second price command.

The server computes the release plan. The client does not supply the amounts, the order, the customer, or the totals. The preview is read-only. Confirmation is an opaque token for that plan and the proposed price request. A missing token is rejected. A token that does not match the plan read after the locks is rejected, and a different plan is not applied. A rejected command leaves the price version, the receivable, the allocations, and the idempotency row unchanged.

The release order is A-FIN-19. Example: agreed 150,000, allocated 120,000 as 30,000 cash posted first and 90,000 bank posted later, new price 100,000. The excess is 20,000. The server proposes releasing 20,000 of the bank allocation, the newest posting, and shows that proposal. On confirmation it writes the 100,000 price version, a −50,000 adjustment, and a 20,000 release on the bank receipt. The cash allocation stays. The 20,000 is unapplied credit on the bank receipt for the same customer. It is not a refund-due obligation and not a movement. The same 20,000 cannot be both credit and refund due, because M4 does not create refund due.

Releases are appended `price_change` rows with a negative delta. Original allocation rows stay. The rows are flushed before the adjustment. If the set of receipts with a positive net grows while the locks are taken, the command returns 409 and writes nothing. The existing agreed-price and calculation-acceptance forms show the proposal. They do not add a finance screen. The shown sentences are “The excess will remain as unapplied credit for this customer. No refund will be recorded.” and “No money moves.”

### 17.7 Settlement

M4c derives settlement per owner in PostgreSQL. `CustomerSettlement.ForReceivables` sums that owner's receivable adjustments and allocation deltas. There is no new migration. The expression is used, joined by owner id, in:

- `WorkOrderList` grouped page, flat page, In progress filter, and the payment-pending flag inside `ClassifyOrders`
- order and project details in `WorkAdministration`
- `WorkProjectList` for the project row; a child stays `not_applicable`
- `WorkPartnerHistory` for each standalone order and project

Classification runs on the authorized filtered set before the page slice, so counts and pages follow A-ORD-19. The page is not loaded and then classified in memory. One global settlement value is not used.

No receivable is `not_priced`, including when an unapplied receipt exists. Remaining above zero is `outstanding`, including when cancellation treatment is pending. Remaining zero with cancellation treatment `none` is `settled`. A project child is `not_applicable` and has no payment route. `ISettlementStateReader` remains the cannot-answer constant `unavailable`. It is not the list or detail answer, and it is never treated as settled. `DashboardMove` still passes that constant. It does not decide dashboard membership and does not hide cards by settlement.

A cancellation-pending receivable whose remaining is zero stays `unavailable` (A-SET-02). The price, the receivable, and the allocations stay as they are. Zero remaining does not close the cancellation. A resolved cancellation stays unavailable while an authorized refund remains unpaid, and can become settled once that amount has been paid and nothing remains (A-FIN-50, A-FIN-53). A new allocation is still rejected while treatment is pending (A-FIN-24). A cancelled record's derived status stays Cancelled. A payout correction is A-FIN-54 through A-FIN-57. Money the customer sends back later stays open in Q-10.

Finished work and settlement stay separate facts (A-CMP-01, A-CMP-07). Unfinished work keeps its work state when the receivable is settled. Finished standalone work that is not settled is Awaiting payment. Finished and settled standalone work is Completed. A settled project leaves Awaiting payment even when a child is unfinished (A-ORD-16). It stays on the project list and on its details with its work state. It is not Completed until an explicit finish. The status dashboard has no production column for projects. That is the existing rule, not a new disappearance.

`FinishProjectAsync` follows A-CMP-08. Every non-cancelled child must be finished. When every child is cancelled, a caller with the existing finish authority may finish the project explicitly. The project is not finished automatically, and that finish does not change the project price, debt, allocations, or settlement. An unfinished non-cancelled child still blocks it.

A receipt correction that would make finished work outstanding still requires the M4b confirmation. The finished mark stays, and the derived status becomes Awaiting payment. An allocation release does not use that confirmation. It also leaves the finished mark. When a remainder remains, finished work returns to Awaiting payment.

An order or project detail read uses one repeatable-read snapshot for the work row, the agreed price, the receivable, and the settlement state. A list read uses one snapshot for the classified page.

The order and project Customer payments section shows that settlement label and no amount. `unavailable` keeps the reserved sentence: “Financial information not available yet” on a standalone order and “Shared customer payments not available yet” on a project. A project child keeps “Payments are managed on the project.” and has no receipt control. Supplier payments stay reserved. The receipt form already added in M4b is the only receipt workflow on those screens.

### 17.8 Ceiling fixture

10,000 × 999,999,999,999 = 9,999,999,999,990,000. The gap to 9,999,999,999,999,999 is 9,999. Ten maximum movements do not approach the ceiling.

The domain walks in `EffectiveHistoryTests` stay. One later opt-in integration test, only on `lithograph_beta_test`, may seed 10,000 valid transfer pairs in SQL: 10,000 source accounts each opening 999,999,999,999 and one target opening 0. The shape triggers stay active. The target is then 9,999 below the ceiling. The real receipt command must reject 10,000 and accept 9,999, and the balance must equal the ceiling. This preparation does not run that fixture. The browser does not post it.

### 17.9 Checkpoints

Each checkpoint can stop. No route appears before the invariants it depends on.

1. **M4a.** Implemented. Receipt-aware history, including the fail-closed unknown purpose, and unallocated receipt recording and correction from Cash & Bank. A customer correction with nothing allocated is the void-and-replace. Settlement stays `unavailable`. There is no allocation and no order-payment route.
2. **M4b.** Implemented. Allocation tables, the obligation customer backfill, the row-locking triggers, and the price-reduction rejection, in migration `20261016205818_AddCustomerReceiptAllocations`. The receipt-plus-first-allocation command is used from Cash & Bank and from the standalone order and project screens. Correction of an allocated receipt requires confirmation when finished work would stay outstanding. The finished mark stays. New allocations to a cancellation-pending receivable are rejected. At the end of M4b the parameterless reader still returned `unavailable`, so derived status did not become Awaiting payment or Completed from a payment. M4c changes that derivation.
3. **M4c.** Implemented. Per-record settlement at every site in §17.7, and the cancelled-child finish rule. Not a swap of the parameterless reader. No migration was added.
4. **M4d.** Implemented. A confirmed price reduction below effective allocations releases the newest posted allocations, in part on the last one, and leaves that money unapplied for the same customer (A-PRC-20, A-FIN-19). The price version, the adjustment, and the releases commit together. No migration was added: `price_change` and the allocation floor already existed. Refund due is not part of it.

Supplier refunds of a direct payment, money the customer sends back later, fees, in-transit transfers, salaries, employee settlements, and foreign currency stay deferred. The authorized customer-refund payout is A-FIN-53. Its correction is A-FIN-54 through A-FIN-57. M5a is §18. Supplier-payment correction is §20. Supplier advances are §21.

## 18. One supplier payment — M5a

M5a records money already paid from one existing AMD cash or bank account against one existing purchase payable (A-FIN-26, A-FIN-13, A-FIN-28). The command is `finance.record_supplier_payment`, class `financial`. It writes one immutable payment, one application to that payable, and one outgoing movement through `AccountMovementWriter`. The purchase total, the payable face amount, the actual cost, and the cost allocations stay unchanged. The movement purpose is `supplier_payment`. Effective history includes it in balances, history, and later balance checks (P-44, P-45, P-46).

The payment locks the account, then `FinanceAdvisoryLocks.Payable(purchaseId)`, and rereads the account and the payable. The same payable lock is the one purchase corrections already use. An immediate database trigger serializes payment applications and supplier-total adjustments on that obligation. A deferred constraint requires the payment, the application, and the movement to agree. The rules are A-FIN-26, A-FIN-27, and A-FIN-29. This section does not restate them.

`finance.record_supplier_payments` is the delegable action permission. Catalog synchronization grants it to the Director role only. An account history row for this purpose shows the amount, the date, and "Supplier payment" (A-FIN-29). The purchase screen shows the applied and remaining amounts to a purchase reader and the funding account only to an account viewer.

M5a does not itself correct a payment (A-FIN-28). The correction command is §20 (A-FIN-30 through A-FIN-35). Supplier advances are §21. Supplier refunds and the order or project supplier-settlement card are not part of M5a. Paid now is §19.

## 19. Paid now

Paid now is the optional last step of `purchasing.record_purchase` (A-PUR-07, A-FIN-26). The purchase command stays one financial claim and one commit. It does not call `finance.record_supplier_payment`. The shared writer is the same one §18 uses after that command has locked the account and the payable.

No payment fields records the purchase and the payable exactly as before, and the stored fingerprint does not gain payment fields. A request that includes a payment also requires purchase-recording authority and the three M5a gates, on the first call, on replay, and on recovery. Confirmed recoverable tax still requires the Director role. The payment amount is applied to the supplier payable, not to actual cost. The original command's resource type says whether that command included a payment. A later payment from §18 does not change it.

The locks for a paid purchase are the new purchase, then the funding account, then the payable, before the purchase, payable, and payment writes. A fault after any of those writes leaves no purchase, payable, payment, application, movement, or completed claim. Paid now does not itself correct a payment (A-FIN-28). The correction command is §20.

## 20. Supplier-payment correction

The command is `finance.correct_supplier_payment`. It corrects the current tip of one supplier payment, whether that payment was recorded by §18 or by Paid now. The rules are A-FIN-30 through A-FIN-35. This section does not restate them.

The original purchase, its cost, the sealed payment, and the completed purchase or payment command stay. Replaying the original Paid now request after a void returns that purchase and does not recreate the payment. Changing the target purchase or supplier is rejected. Supplier advances are §21. Supplier refunds and the order or project settlement card are not this command. The correction does not make the ERP ready for operational use (A-FIN-28).

Migration `20261119025509_AddSupplierPaymentCorrections` adds the correction row and replaces the payable capacity check so a voided or superseded application does not count. `20261118192152_AddSupplierPayments` was not edited.

## 21. Supplier advances — M5d

M5d records a deposit before a purchase exists and applies that deposit later (A-FIN-13, A-FIN-36 through A-FIN-39). This section does not restate those rules. The synthetic-testing staff interface records a deposit in Cash & Bank and applies or releases it from purchase details. The reads added for that interface are `GET /api/finance/supplier-advances/suppliers`, `GET /api/finance/supplier-advances`, and `GET /api/finance/supplier-advances/{id}`. Purchase details include the advance applications in the same snapshot as the applied amount, the remainder, and the actual cost. An application-only response omits the funding account. Supplier refunds are §22. The order or project supplier-settlement card is not these commands. The checkpoint does not make the ERP ready for operational use (A-FIN-28).

The commands are financial claims. `finance.record_supplier_advance` writes one sealed advance and one outgoing movement, purpose `supplier_advance`, through `AccountMovementWriter`. `finance.apply_supplier_advance` writes one sealed application and no movement. `finance.release_supplier_advance_application` writes one sealed release of a positive whole AMD amount from that application and no movement (A-FIN-37). `finance.correct_supplier_advance` voids or replaces the current tip. Its offset leg is not an economic entry. The correction purpose is `supplier_advance_correction`. One command does not release an application and correct the deposit together.

A deposit locks the funding account. An application and a release lock the advance, then the payable, and do not lock an account. A correction locks the accounts, then the advance. A direct payment still locks the account, then the payable. The payment and the application meet on the payable. An unreleased application counts in `SupplierPayableBalance.AppliedAsync` and in `finance.effective_supplier_applied`. A released application does not. Account history labels the deposit “Supplier advance” and does not show the supplier. The purchase settlement read adds the unreleased applications to the applied amount. Customer settlement is unchanged.

Catalog synchronization grants `finance.record_supplier_advances` and `finance.apply_supplier_advances` to the Director role only. Neither code grants the other. `finance.record_supplier_payments` is neither code.

Migration `20261119203859_AddSupplierAdvances` adds the advance, the epoch, the application, the release, and the correction, and replaces the payable capacity function so an unreleased application counts. `20261118192152_AddSupplierPayments` and `20261119025509_AddSupplierPaymentCorrections` were not edited. The test host applies the migration to `lithograph_beta_test` only.

## 22. Supplier refunds — M5e

M5e records money a supplier has already returned against one existing advance (A-FIN-13, A-FIN-40 through A-FIN-43). This section does not restate those rules. The staff action is on the existing advance detail. It posts one incoming movement to one existing AMD cash or bank account. That account may differ from the funding account. The purchase applied amount, the payable remainder, and the actual cost stay. A refund of a direct supplier payment, the order or project supplier-settlement card, and M6 customer refunds are not this command. The checkpoint does not make the ERP ready for operational use (A-FIN-28).

The commands are financial claims. `finance.record_supplier_refund` writes one sealed refund and one incoming movement, purpose `supplier_refund`, through `AccountMovementWriter`. `finance.correct_supplier_refund` voids or replaces the current refund. Its offset leg is not an economic entry. The correction purpose is `supplier_refund_correction`. The advance still available is the effective deposit minus the unreleased applications minus the refunds still in effect. A refund locks the receiving account, then the advance, and rereads that amount. It does not lock the payable. A deposit correction that meets a refund locks the accounts, then the advance. Where no refund is in effect, the deposit floor remains A-FIN-38.

Catalog synchronization grants `finance.record_supplier_refunds` to the Director role only. The record permission does not authorize the correction. Account history labels the movement “Supplier refund” and does not name the supplier. An application-only read omits the funding account and the receiving account. The balance stays off those reads.

Migration `20261120101405_AddSupplierRefunds` adds the refund, the correction, and the capacity checks that include refunds still in effect. The earlier finance migrations were not edited. The test host applies the migration to `lithograph_beta_test` only.

## 23. Expense advances — first M7 checkpoint

Example 1 is A-FIN-58 through A-FIN-62. This section does not restate those rules. The commands are financial claims. `finance.record_expense_advance` writes one sealed advance and one outgoing movement, purpose `expense_advance`, through `AccountMovementWriter`. `finance.apply_expense_advance` writes one sealed application and no movement. `finance.return_expense_advance` writes one sealed return and one incoming movement, purpose `expense_advance_return`. The purchase is the existing purchase command with Paid now off. There is no correction command.

An issue locks the funding account. An application locks the advance, then the payable, and does not lock an account. A return locks the receiving account, then the advance. A direct payment still locks the account, then the payable. The payment and the application meet on the payable. The return and the application meet on the advance epoch. An employee application counts in `SupplierPayableBalance.AppliedAsync` and in `finance.effective_supplier_applied`. The purchase settlement read includes it in the applied amount and does not add an employee-application list. The supplier-settlement card includes it in the remainder and keeps direct payments and supplier-advance applications as their own figures.

Account history labels the issue “Expense advance”. For a return, history uses the same “Incoming payment” row as a loan receipt (§29), with no transfer, counterparty or purpose reference. Naming the return alone would identify the loan by elimination. Only a viewer with both employee-money and loan-detail visibility in addition to account access sees “Expense advance return” here. This projection neither names the employee nor returns the advance ID. The employee-money reads below are unchanged.

`POST /api/finance/expense-advances` and `GET /api/finance/expense-advances/recoveries/{idempotencyKey}` require `finance.record_expense_advances`, `finance.view_accounts`, and `finance.view_employee_money`. `POST /api/finance/expense-advances/returns` and `GET /api/finance/expense-advances/returns/recoveries/{idempotencyKey}` use the same three permissions. `POST /api/finance/expense-advances/applications` and `GET /api/finance/expense-advances/applications/recoveries/{idempotencyKey}` require `finance.apply_expense_advances`, `finance.view_employee_money`, and existing purchase-read eligibility. `GET /api/finance/expense-advances/{advanceId}` requires `finance.view_employee_money` and returns issued, applied, returned, and held. It does not return the account. `GET /api/finance/expense-advances` uses that same permission and returns a page of advances with the employee name, the business date, and those four amounts. It does not return the account or an account balance. `outstandingOnly` keeps advances that still hold cash. `GET /api/finance/expense-advances/employees` uses the same three permissions as the issue command and returns active employees by name. It does not open the general employee directory and it does not add a permission to the issue or return command. Catalog synchronization grants both action permissions to the Director role only. `finance.view_employee_money` is enforced. Cash & Bank shows the employee, issued, applied, returned, and still-held amounts to that reader, and the issue and return actions to someone who can record them. The purchase details panel lets someone who can apply the advance and read the purchase choose an outstanding advance. The two figures are labeled “Held by employee” and “Remaining on purchase.” That action does not show a funding account. A mistaken entry cannot yet be corrected.

Migration `20261128032423_AddExpenseAdvances` adds the advance, the epoch, the application, the return, the movement parents, and the capacity checks, and replaces `finance.effective_supplier_applied` so an employee application counts. Applied migrations were not edited. The test host applies the migration to `lithograph_beta_test` only. The checkpoint does not make the ERP ready for operational use (A-FIN-28).

## 24. Personal contribution — example 2 through confirmation

Example 2 through confirmation is A-FIN-63 through A-FIN-65. This section does not restate those rules. The command is one financial claim. `finance.confirm_personal_contribution` writes one sealed personal contribution and one linked approved reimbursement for the same employee and the same amount. It posts no movement. The purchase is the existing purchase command with Paid now off, and the advance application is the example 1 command. There is no correction command and no payout command.

The contribution locks the payable and does not lock an account. It counts in `SupplierPayableBalance.AppliedAsync` and in `finance.effective_supplier_applied`, with direct payments, unreleased supplier-advance applications, and expense-advance applications. The purchase settlement read includes it in the applied amount and does not add it to the direct-payment list or the supplier-advance list. The supplier-settlement card includes it in the remainder and keeps direct payments and supplier-advance applications as their own figures. A purchase reader without `finance.view_employee_money` does not receive the employee or the reimbursement balance.

`POST /api/finance/personal-contributions` and `GET /api/finance/personal-contributions/recoveries/{idempotencyKey}` require `finance.confirm_personal_contributions`, an active Director, `finance.view_employee_money`, and existing purchase-read eligibility. `GET /api/finance/personal-contributions/employees` uses that same authority and returns a page of active employees by name. It does not return initials, a login link, an account, or the general employee directory. The expense-advance employee list is unchanged and still requires the issue grant and account visibility. `GET /api/finance/personal-contributions/{contributionId}` requires `finance.view_employee_money` and returns the contribution, the linked reimbursement, the payable remainder, and the reimbursement due. It does not return an account or an account balance. Catalog synchronization grants the action permission to the Director role only. The expense-advance permissions do not grant it. It does not grant a payout.

On a posted purchase with a positive remainder, purchase details offer “Confirm employee's personal payment” to an active Director who holds that authority. Account visibility is not required. A non-Director who holds the action grant is not offered it. Staff choose an active employee by name and enter a positive whole AMD amount. The open purchase supplies the purchase. The form shows the supplier remainder and says that the employee already paid the supplier personally, the company will owe the employee that amount, and no company money moves. A mistaken entry cannot yet be corrected. After the command, the screen labels the personal payment, the remaining amount, and the total approved reimbursement due separately. It has no Pay action.

Migration `20261128105710_AddPersonalContributions` adds the contribution and the reimbursement, the agreement check that they commit together, and replaces `finance.effective_supplier_applied` so a personal contribution counts. Applied migrations were not edited. The test host applies the migration to `lithograph_beta_test` only. The checkpoint does not make the ERP ready for operational use (A-FIN-28).

## 25. Record an already-made reimbursement payout — backend/API only

A-FIN-66…69 govern this checkpoint. The receipt is the sealed outgoing movement itself, linked to one existing approval. There is no second settlement row that could disagree with the account posting. The permanent financial claim, movement and entitlement cap check commit together. After the account lock comes the reimbursement lock. PostgreSQL writers on the same approval must also write the same epoch row before checking the sum of posted payouts; different accounts or repeatable-read snapshots cannot bypass the cap. The account's effective dated history, not just today's funds, must support the posting.

**Staff API** (amounts are whole AMD strings):

| Request | Contract |
|---|---|
| `GET /api/finance/reimbursement-payouts/reimbursements` | Requires `finance.view_employee_money`. Search employee names with `search`, optionally filter by `employeeId`, `page` and `pageSize`. Defaults to outstanding; `outstandingOnly=false` includes settled approvals. `items`, `page`, `pageSize`, `total`. Each item has `reimbursementId` (the selection reference), `employeeId`, `employeeName`, `approvedAt`, `approved`, `paid`, `remaining`, `currency`. Show the reference alongside the date and amounts to distinguish even two identical amounts; do not ask staff to type an ID. No purchase or account details. |
| `POST /api/finance/reimbursement-payouts` | Also requires `finance.record_reimbursement_payouts` and `finance.view_accounts`. Select a company account from the existing accounts read. Body: `idempotencyKey`, `reimbursementId`, `accountId`, `amount`, `businessOn` (`yyyy-MM-dd`). No employee, balance or approval input. Returns `payoutId`, `accountId`, `amount`, `businessOn`, and `reimbursement` (the item above with current figures). |
| `GET /api/finance/reimbursement-payouts/recoveries/{key}` | Same active recorder authority; key scoped to the signed-in recorder and this command. Returns the same payout identity and its current reimbursement figures. On a lost response recover or retry the identical request with the original key; never issue a second payment. Changed payload under a committed key is rejected. |

Both the selector and `reimbursementDue` on the existing personal-contribution read use the same per-approval unpaid calculation. The latter is **employee total due**, not the selected remainder or the original approved amount. Account history labels the movement “Outgoing payment” and omits the reimbursement reference.

## 26. Correct an already-made reimbursement payout — backend/API only

A-FIN-70…74 govern this checkpoint. The correction appends an offset and optional replacement; it does not start a real movement of money that has not already happened (A-FIN-08). Real money returned by an employee is not a recording mistake and is deferred. The permanent financial claim, offset, replacement, and entitlement cap commit together. After the account lock comes the reimbursement lock. PostgreSQL serialization on `finance.reimbursement_payout_epochs` ensures competing payouts and corrections cannot exceed the approved amount. The account's effective dated history must support the posting.

**Correction API** (amounts are whole AMD strings):

| Request | Contract |
|---|---|
| `GET /api/finance/reimbursement-payout-corrections/reimbursements/{reimbursementId}` | Requires an active Director, `finance.view_accounts`, and `finance.view_employee_money`. Returns `reimbursementId`, `approvedAmount`, `paidAmount`, `remainingAmount`, `currency`, and `entries` (one per payout: `payoutId`, `targetPayoutId`, `targetCorrectionId`, `voided`, `accountId`, `accountName`, `amount`, `businessOn`). |
| `POST /api/finance/reimbursement-payout-corrections` | Requires an active Director, `finance.view_accounts`, and `finance.view_employee_money`. Body: `idempotencyKey`, exactly one of `targetPayoutId` or `targetCorrectionId`, `action` (`void` or `replace`), for a replacement `accountId`, `amount`, and `businessOn`, plus `reason` (1–500 chars) and `correctionDeclared` (must be true). Returns correction response with current figures. |
| `GET /api/finance/reimbursement-payout-corrections/recoveries/{key}` | Same active Director authority; key scoped to the signed-in caller and this command. Returns the same correction identity and current reimbursement figures. On lost response recover with original key; never issue a second correction. |

## 27. Manual salary draft and approval

Policy: A-FIN-14/16, A-FIN-75, A-FIN-79…83 and A-DEP-75…77. The API does not provision salary access. The three policy codes below are deliberately **not** entries in `PermissionCatalog.All`: setup and catalog synchronization assign that entire set to Director. Only a P-18-guarded test fixture installs the salary permission rows and explicitly grants them to a synthetic role.

All routes start with `/api/finance/salary-periods`. All require `finance.view_salary`; **prepare** and **approve** denote additional `finance.prepare_salary` and `finance.approve_salary` requirements. Use the normal session and CSRF header for writes.

| Method and suffix | Additional authority | Bound input |
|---|---|---|
| `GET /employees` | prepare | Active-employee picker. Optional `search`, `page`, `pageSize`. Items: `employeeId`, `employeeName`. |
| `GET /` | — | Period discovery. Optional `search`, `month` (`YYYY-MM`), `page`, `pageSize`. Items: `id`, `employeeId`, `employeeName`, `month`, `status` (`draft` or `approved`). Open `GET /{id}` for reviewed inputs; no creator key required. |
| `POST /` | prepare | `employeeId`, `month` (`YYYY-MM`), `components`, `idempotencyKey` (UUID) |
| `GET /{id}` | — | Period UUID |
| `PUT /{id}` | prepare | `expectedVersion` (integer), complete replacement `components` |
| `POST /{id}/approval` | approve | `expectedVersion`, `idempotencyKey`; no client-supplied approver or amount |
| `GET /draft-recoveries/{key}` | prepare | Original creator and key |
| `GET /approval-recoveries/{key}` | approve | Original approver and key; current verified non-subject employee link |

**Lookup pages (`200`):** `{ items, page, pageSize, total }`. `total` counts only active employees or their periods matching the supplied filters, before paging. `search` is a trimmed, case-insensitive employee-name substring (maximum 200 characters after trimming; `%`, `_` and `\` are literal). Page numbers start at 1; page size is 50 (default) or 100. Both lists sort by employee name then employee ID; periods within one employee sort newest month first. No matches produce an empty page with total 0; a page beyond the last retains the filtered total.

Both lookups use the same access check as salary detail, checked against current database grants **before** counting or reading rows in the same snapshot. Period discovery needs no preparation, approval, People, M7, account or Director privilege. Neither lookup enumerates inactive employees or their records. Missing authority returns `403` regardless of whether a name/month matches; no items, count or salary facts accompany the error.

**Components:** six required decimal strings: `basePay`, `overtimeHours`, `overtimeRate`, `jobPay` (additive manual amount), `bonus`, `deductions`. For example:

```json
{"basePay":"250000","overtimeHours":"2.5","overtimeRate":"8000","jobPay":"25000","bonus":"10000","deductions":"5000"}
```

The server calculates **300000 AMD** from those inputs. Inputs are nonnegative plain decimals representable exactly by .NET `decimal` (at most 64 characters on the wire). PostgreSQL calculates the exact sum and product before returning a representable positive whole-AMD net. No account-movement ceiling or rounding rule is borrowed for salaries. There is no statutory deduction or replacement-pay inference. Excess precision, unknown input fields and future months (in the company time zone) are rejected.

**Detail, command and recovery success (`200`):** `id`, `employeeId`, `employeeName`, `month`, `version`, `status` (`draft`/`approved`), `components`, `net` (whole-AMD string), `currency` (`AMD`), `approval` (null before approval; otherwise `reviewedVersion`, `amount`, `actorUserId`, `approverEmployeeId`, `approvedAt`). Version starts at 1. Every successful edit and approval advances it, even an edit with unchanged net. Reads are limited to the active population; deactivation does not erase an existing obligation.

**Failure and recovery:** `400` for invalid inputs, `401` for no login, `403` for missing authority (without disclosing record existence), `404` for a missing accessible record or actor-scoped receipt. A duplicate employee-month, stale version or sealed record returns `409`; read again rather than approving different content. After a lost POST response, recover by the original key or repeat the **same payload and key**. Different bound input with the same committed key returns `422`. Recovery rebuilds the current detail, not a cached response body; it cannot re-open a draft. A lost edit response is resolved by reading the period/version.

**Persistence and serialization:** `20261130070717_AddSalaryDraftApproval` adds two Finance tables. `salary_periods` has a unique `(employee_id, month)` and a database check on the exact net. `salary_obligations` uses the period ID as its primary key, and `(actor_user_id, idempotency_key)` as a unique key. Like M7's `approved_reimbursements`, the immutable row itself is the obligation; there is no second posting to a shared balance. Triggers check the obligation against the period, reviewed version, amount and employee link, and seal both the obligation and its approved inputs.

The command runner owns the transaction and financial idempotency claim. Employee-scoped advisory locks serialize edits to the login link or active flag with salary writes. Approval takes the subject and linked employee locks in key order, reloads access and identity, checks the reviewed version, updates the version row, and inserts the obligation. These writes and the claim commit or roll back together. There are no movement, advance, reimbursement or job-allocation writes.

### 27.1 Recording an already-made salary payment

Backend/API, separately authorized after the policy decision in the
[M8 payment packet](../../reviews/m8-salary-payment-decisions.md). Policy: A-FIN-14/16, 79…87.
This is a record of money already paid, not a transfer instruction. No correction endpoint.

| Method and path under `/api/finance/salary-payments` | Required current access | Success (`200`) |
|---|---|---|
| `GET /employees/{employeeId}/settlement` | `finance.view_salary` | `employeeId`, `periods` oldest first. Each approved period has `periodId`, `month`, `approved`, `remaining`, and `payments` (`businessOn`, `paymentAmount`, `allocated`). Includes fully settled periods. No account facts. |
| `POST /` | `finance.record_salary_payment`, `finance.view_salary`, `finance.view_accounts`; linked, active non-subject recorder | Receipt: `paymentId`, `employeeId`, `accountId`, `amount`, `businessOn`, `allocations` (`periodId`, `amount`, current `remaining`). |
| `GET /recoveries/{key}` | Same as POST; original signed-in actor and key | Rebuilds the receipt, including the original split and the **current** remaining amounts. Never posts money. |

Use §27's period lookup for employee discovery, then select from approved periods with positive `remaining` in the settlement read. Select the account through the existing permission-checked accounts API. Account history returns the same **Outgoing payment** label as a reimbursement, never the salary purpose, employee, periods or split.

Example POST body (all identifiers illustrative):

```json
{
  "employeeId": "00000000-0000-4000-8000-000000000001",
  "accountId": "00000000-0000-4000-8000-000000000002",
  "amount": "150000",
  "businessOn": "2026-11-28",
  "idempotencyKey": "00000000-0000-4000-8000-000000000003",
  "allocations": [
    { "periodId": "00000000-0000-4000-8000-000000000004", "amount": "30000" },
    { "periodId": "00000000-0000-4000-8000-000000000005", "amount": "120000" }
  ]
}
```

Omit `allocations` (or pass `null`) to request oldest-first allocation against **current** due at recording time. An array is an explicit split, not a preference. Empty arrays, duplicate periods, invalid amounts, foreign/draft/fully paid periods, over-allocation and mismatched totals fail without a posting. Only active subjects are in scope. Amounts are whole-AMD strings within the existing account movement limits. `businessOn` is required, `YYYY-MM-DD`, not before account opening or after company today. The funding test includes every effective entry from the opening amount onward, not only today's balance. No client-supplied identity, derived fields or unrecognized properties.

As in §27, writes use the session and CSRF header. `400` for invalid input, insufficient eligible due or insufficient dated funds; `401` without login; `403` for missing authority; `404` for a missing actor-scoped recovery; `409` for a transaction conflict (retry the original key); `422` for changed bound input with a committed key. If the POST outcome is unknown, use the original key to recover or repeat the same POST. Never issue a fresh key for an uncertain payment.

**Persistence.** `20261130170510_AddSalaryPayments` adds `salary_payments` (one salary extension keyed by movement ID), `salary_payment_allocations` (one row per movement and approved obligation), and `salary_allocation_epochs` (one serialization row per allocated period). Amount/date/account/actor live on the single outgoing movement. The approved amount stays sealed; due is computed from the obligation less its allocations. The database checks the linked recorder, subject, movement kind, per-period cap and immutable rows; deferred total checks prevent a salary movement without a complete split.

The command runner claims the actor/command/key permanently, takes recorder and subject People locks in key order, then locks the Finance account. After waiting, it rechecks access and the employee link and reads due again. The movement, salary extension, allocations and financial claim commit together. The account history check runs inside that transaction after the flush. Neither catalog synchronization nor this migration installs or grants the recording capability. Only the P-18 fixture installs and assigns it to synthetic test roles.

### 27.2 Recording and applying an already-paid salary advance

Policy: A-FIN-14/16/76, 84…91. All paths below are relative to `/api/finance/salary-advances` and require current `finance.view_salary`. **Record** additionally requires `finance.record_salary_advance` and `finance.view_accounts`; **apply** additionally requires `finance.apply_salary_advance` but no account grant. Neither action code is in `PermissionCatalog.All`. Use the normal authenticated session and CSRF header for POSTs. Neither command initiates a payment.

| Method and path | Additional access | Request → result (`200`) |
|---|---|---|
| `GET /recipients` | record | Optional `search`; active employees except the verified recorder, even without salary periods. Items: `employeeId`, `employeeName`. Select the funding account separately via the accounts API. |
| `GET /` | — | Optional `employeeId`; active subjects' advances, newest business date first, then advance ID. Items: `advanceId`, `employeeId`, `businessOn`, `amount`, `unapplied`. Includes fully applied advances. |
| `GET /employees/{employeeId}/eligible-periods` | — | Approved periods of the active subject with positive unpaid salary, oldest first. Items: `periodId`, `month`, `approved`, `remaining`. For settled periods use §27.1 settlement. |
| `GET /{advanceId}/applications` | — | Applications to that advance in posting order (`appliedAt`, then ID). Items: `applicationId`, `advanceId`, `periodId`, `amount`. |
| `POST /` | record | `{employeeId, accountId, amount, businessOn, idempotencyKey}` → `{advance, accountId, movementId}`. `advance` has the same fields as an advance list item; its ID is **not** the movement ID. No salary period input. |
| `POST /{advanceId}/applications` | apply | `{periodId, amount, expectedUnapplied, expectedRemainingDue, idempotencyKey}` → `{application, unapplied, remainingDue}`. `application` has the same fields as an application list item. No account or movement identifier. |
| `GET /recoveries/{key}` | record | Original actor's recording receipt. |
| `GET /application-recoveries/{key}` | apply | Original actor's application receipt. |

All four discovery reads use §27's `{items,page,pageSize,total}` contract (`page` ≥ 1, `pageSize` 50 or 100, default 50). They check grants before reading rows or counts in the same snapshot. `search` on recipients is a literal, case-insensitive name substring. No People, M7, salary preparation or salary approval grants are required. The salary projections never include funding facts. Account history exposes the movement, not the advance ID, with the same **Outgoing payment** label as §27.1.

**Review before applying.** Send the selected advance's `unapplied` and the selected period's `remaining` **as reviewed**, not the predicted balances after application. Both are required for a new posting, in the lookup's nonnegative whole-AMD string format (e.g. `"100000"` and `"300000"` for an application of `"60000"`). After taking the subject lock and rechecking authority and identity, the server compares both against current balances. A change to either returns `409 CONCURRENCY_CONFLICT`, even if the amount still fits. No application or claim commits. Read both balances again and obtain fresh review before resubmitting. A matching review does not waive the amount caps or period eligibility.

Both reviewed balances are bound to the command key. After a lost response, use GET recovery or resend the **original** request including its original review. A matching committed POST rebuilds the receipt under current authority without repeating the balance comparison. Changing either reviewed value with a committed key returns `422`. A pre-change committed application remains recoverable by its actor and key, and its original field-less request may still replay. Omitting both fields cannot create a new application; omitting one field is invalid.

On the wire, IDs/keys are UUIDs; amounts are positive whole-AMD strings on commands, balances may be zero. Recording uses §27.1's movement limits and date range, and checks the full effective account history. Application has no funding input or business-date input: it uses the server posting time. Missing/invalid inputs, ineligible period or excess against either balance return `400` without posting. Missing login is `401`; missing authority or unverified/self actor is `403`; inaccessible/missing actor-scoped receipt is `404`. A retryable lock conflict is `409`; changed bound input on a committed key is `422`. For an uncertain outcome use the original key for GET recovery or identical POST; receipts rebuild **current** remaining balances, not cached amounts. Replay and recovery check the current grants and active non-subject employee link.

**Migration `20261202134719_AddSalaryAdvances`.** Finance owns two immutable posting tables: `salary_advances` uniquely links the salary recipient and recorder identity to one outgoing movement; `salary_advance_applications` links an advance to an approved obligation and stores amount, actor, verified employee and time. A deferred constraint rejects an advance movement without its extension. `salary_advance_balances` and `salary_dues` compute the two remainders from posted rows. The latter supplies settlement, payment receipts, explicit and oldest-first payment validation, application validation and the database's final period-cap check. No salary approval is updated.

Both commands share the existing People lock order with payments and changes to employee identity. Only recording takes an account lock. Each command rechecks access after waiting; its financial idempotency claim, movement (record only) and Finance rows commit or roll back together. At database level, applications write a `salary_advance_epochs` row and the same `salary_allocation_epochs` row written by payments; even a stale snapshot cannot consume the same balance independently. The migration inserts no permissions, grants or business rows.

<a id="28-m9-check-only-api-testing-only"></a>

## 28. M9 check-only API

Rule home: A-FIN-18, A-FIN-92…95. All routes below are relative to `/api/finance/accounts/{accountId}/balance-checks`.
Every route requires authentication, `finance.view_accounts` and `finance.view_balance_checks`. Save, identical POST replay and GET recovery additionally require `finance.save_balance_checks`. These policies are not synchronized catalog entries (A-DEP-75). Nothing here grants movement, correction or adjustment access.

| Method and suffix | Request | Success (`200`) |
|---|---|---|
| `POST /preview` | `{cutoff, observed}` | `{accountId, cutoff, currency, observed, reviewedLedger, difference, reviewToken}` |
| `POST` | `{cutoff, observed, reviewedLedger, reviewToken, idempotencyKey}` | Original saved observation, including `id`, account, cutoff, currency, three amounts, `actorUserId`, `recordedAt` |
| `GET ?page=1` | One account, 1-based page | Array of original observations, newest recorded first (ID breaks ties), up to 50 per page |
| `GET /{id}` | One saved check on this account | `{original, laterComparison: {ledger, differenceFromOriginalObservation, comparedAt}}` |
| `GET /recoveries/{idempotencyKey}` | Same actor, account and command | Original saved observation only |

Dates use `YYYY-MM-DD`; amounts are canonical whole-AMD **strings**, not JSON floats. The observation is a count for cash, or a comparable statement **balance** for bank. A signed statement figure does not change the ledger's no-overdraft rule. The API must be able to represent the observation and its difference from a ledger figure exactly. Use preview's figures and token unchanged. The token fingerprints the four reviewed values, not a movement revision and not an authorization credential. A `409 CONCURRENCY_CONFLICT` requires a new preview and explicit review, not a blind retry. Invalid inputs or a mismatched review token return `400`. For a lost response, resend the identical bound request/key or use recovery; a different valid review on a committed key is `422`, and a new observation needs a new key. Missing login/grants are `401`/`403`; no matching check/actor-scoped recovery is `404`.

Preview and detail use repeatable-read snapshots. The fresh-save path uses the command runner’s durable claim, the **same account advisory lock as posting**, a fresh database authority query, and `FinanceLedger.Entries` filtered by effective business date. The committed replay path reads the immutable observation under current authority, without executing the fresh-save precondition. Detail recomputes only the ledger side: `comparedAt` is not an observation time. No endpoint returns movement rows.

Migration `20261203171648_AddBalanceChecks` adds only `finance.balance_checks`, its constraints, indexes and update/delete seal. Foreign keys to the account and actor are restrictive; `(actor_user_id, idempotency_key)` is unique. No existing ledger table, role, permission or business row changes.

<a id="29-m10-loan-event-api-testing-only"></a>

## 29. M10 loan event API

Rule home: A-FIN-17, A-FIN-96…99. Aram separately authorized the loan-only backend, its schema changes, and synthetic verification under P-18 on `lithograph_beta_test`. This is a record of cash that **already moved**, not an instruction to a bank.

| Authenticated route | Required current permissions | Success (`200`) |
|---|---|---|
| `POST /api/finance/loan-events` | `finance.view_accounts`, `finance.view_loan_details`, `finance.record_loan_event` | `{id}` — immutable private fact ID, **not** the movement ID |
| `GET /api/finance/loan-events/recoveries/{idempotencyKey}` | Same three, same recorder | Same `{id}`; no write |
| `GET /api/finance/loan-events/{id}` | `finance.view_loan_details` | `{id, kind, lender, businessOn, currency, amount, principalPaid, interestPaid}`; no account or movement identifier |

Use a signed-in session and the standard CSRF header on POST. The two loan capabilities are explicit permissions, not synchronized catalog defaults (A-DEP-75). No Director override.

Example payment body (use actual synthetic fixture UUIDs):

```json
{
  "idempotencyKey": "277d04eb-b65f-4536-9b92-854b342a07a9",
  "accountId": "35f26825-6ac6-48ac-9685-16eaa801ec80",
  "kind": "payment",
  "lender": "Synthetic test lender",
  "businessOn": "2026-11-23",
  "amount": "110000",
  "principalPaid": "100000",
  "interestPaid": "10000",
  "completed": true,
  "recordedElsewhere": false
}
```

For the preceding receipt use a new key, `kind: "receipt"`, `businessOn: "2026-11-22"`, `amount: "1000000"` and no paid portions. Receipt kind identifies the total as principal received. For a payment, send only the documented positive portions; omit or use `null` for an absent portion. Each supplied figure is a whole-AMD string in the movement range (1–999,999,999,999); no rounding, zero placeholders, estimated split or remainder calculation. The date must be within account opening through company today. Lender is a required name (up to 200 characters), not an account reference. No notes, external references, cross-workflow IDs, arbitrary purpose fields or currency conversion are accepted.

**Recorder's overlap check:** establish from the underlying evidence that this event happened, the split is complete, and the cash event has not already been posted (including a supplier payment or Paid now). If that cannot be established, stop. The server requires `completed: true` and an explicit `recordedElsewhere: false`. It rejects a declared overlap, not an equal date and amount. It cannot independently verify the declaration. A durable key protects only one actor's retry of this command; neither the key nor the lender name identifies a bank event across workflows.

The runner claims the key, locks the account, rechecks current authority and validates the complete dated history including the staged movement. Out-of-range history or bad input returns `400`; nothing persists. Identical valid replay returns the original ID; a changed valid payload on that key returns `422 IDEMPOTENCY_KEY_REUSED`. After a lost response, recover by key, or retry the same request and key (also after a retryable lock conflict). No matching committed key for this actor returns `404`. Missing session/authority returns `401`/`403`. A denied recovery is not evidence that the original request failed: do not switch keys or post through another workflow. There is no loan listing, filtering, balance, report or export route.

Migration `20261203224145_AddLoanEvents` adds `finance.loan_events` with a restrictive, unique movement FK. Two nullable numeric columns represent the only supported payment classifications; the originating movement owns the currency, direction, date, total and actor. A guard checks the split against that movement and seals the fact; a deferred trigger also prevents a loan movement committing without its fact. Two existing movement checks admit the new purpose without admitting any other workflow's parent link. No seeds or historical data changes. Account history reads only the cash fact under a generic label; M9 and ordinary posting use the same effective history, never the portion columns.

<a id="30-manual-opening--m1m5-backend-testing-only"></a>

## 30. Manual opening — M1–M5 backend

A-OPEN-01…05, A-FIN-03/07/08/19/20/27, A-PRC-17/19/20, A-PUR-20…29, A-DEP-76. `FinancialOpeningWorkflow` uses a single installation-wide chain. The highest revision is current. Completion changes posting admission, not operational approval. The local package exposes `/settings/business-initialization` through the server's `localFinancialOpening` indication and existing access checks. The same indication enables independent supplier debt discovery and loan selection under their separate permissions. Customer allocations show authorized document references.

`/api/finance/opening` uses `OpeningContracts.cs`. All operations require protected Director membership and the aggregate permissions listed in `FinancialOpeningWorkflow.Required`, including on retry. Work and partner records are prepared first through their normal paths. Each command takes a permanent `idempotencyKey` and `expectedRevision`. Retry the unchanged request and key after a lost response: the response is the **current** review, not a stale snapshot.

For A-DEP-78, local draft responses include `localConfirmationAllowed` for the current caller. Only an explicit `true` exposes the confirmation controls in the local package. This is not a command input. `POST /confirm` verifies the binding before claiming the request, under the Director lock, after locking the employee together with the reviewed subjects, and in the returned or replayed snapshot. An absent binding returns `403`, not a partial confirmation. Existing history, field and non-self checks still apply. Testing omits the indication. The frontend selects notice text from the authenticated profile, not the reporting flag.

1. `POST /draft` saves a replacement draft, initially at revision 0. Supply `startingOn`, `accounts`, `sales`, `purchases`, `balances` (empty arrays where needed). References are unique within the opening, ignoring case and surrounding spaces; qualify ambiguous numbers by party or document series. Historical business dates precede the starting day. M1 account amounts are at the start of that day. New amounts are whole AMD numbers; embedded purchase and allocation inputs keep their existing string formats. Enter one distinct reference per prior payment. Enter overages separately. Purchase-level allocations use the ordinary target types, without existing line or allocation IDs. No Paid now.
2. `GET` returns the draft, starting totals, linked audit snapshots, and after confirmation the current opening positions and document remainders. Check the source evidence for overlaps under different references; the system cannot identify such duplicates by amount. `POST /confirm` requires `confirm: true` and the reviewed revision including `employees` and `loans` below. The runner locks the Director, employees, Work targets, purchases, accounts and obligations. New identities private to this transaction cannot have competing writers. Failure rolls back all module writes. The first draft uses an exclusive admission latch against shared Finance and purchase writes. Under A-DEP-76 no local chain, a draft or an earlier `m1-m5-confirmed` snapshot blocks ordinary posting. Full confirmation and subsequent linked corrections admit it. Testing retains its prior no-chain fixture behavior. No second confirmation or silent promotion of earlier confirmations.
3. Use the existing allocation and payment commands. Customer debt exposes `obligationId`; independent supplier debt exposes `sourceId` as the payable owner in M5's existing `purchaseId` slot, **not** a Purchasing record. Advance `sourceId` identifies the receipt or supplier advance. No independent debt contributes job cost. Historical receipts and advances have no funding account. PostgreSQL requires a matching opening source instead of a movement only for those rows; an ordinary receipt or deposit still needs its matching movement. Historical supplier payments enter effective applied totals, not the outgoing movement list.
4. `POST /corrections` takes `factId` of the current entry, `amount` (replacement, zero to remove the amount), `reason` and `confirm: true`. Originals stay sealed. Effective account, receipt and advance views select the latest linked amount. Debt and allocated receipt corrections append deltas. History, capacity, prior releases, cancellation and finished-work guards may reject a change. Use ordinary Work and Purchasing revisions for price, cost and allocation changes. This section does not retarget confirmed parties, dates or documents, reopen the session, or create a general adjustment facility.

For A-OPEN-03, `finance.opening_payment_remaining` subtracts current historical payment tips per obligation from the first agreed-price version or the original purchase supplier total (not actual cost). Under the existing owner lock `CorrectAsync` checks the proposed delta against this remainder before writing. The database trigger checks the resulting tips after insertion. Review totals continue to show the opening snapshot, not today's document totals. Migration `20261218093635_GuardOpeningPaymentCapacity` stops on inconsistent existing history instead of rewriting it.

### 30.1 M7–M10 in the same confirmation

`employees` and `loans` are arrays (explicit `[]` when empty). Every item has a distinct `reference` and pre-start `businessOn`. Figures are whole AMD. `positions[].sourceId` is the stable target for settlements; `factId` always identifies the current opening amount for corrections.

- Employee items supply `employeeId`, `kind` and `amount`. `expenseAdvance` is the **remaining** company money held, usable in M7 applications and returns. `reimbursement` is an unpaid approval, not a new contribution to a purchase. Use M7 payouts against that approval. Neither creates a purchase, supplier application or movement on confirmation.
- `salaryAdvance` is available for explicit M8 application only. `salaryArrears` additionally takes `month` (`YYYY-MM`), unique per employee, no later than the evidence month. Period detail marks `openingArrears`, omits invented components, shows the effective net and retains the original approval. Existing salary settlement and oldest-first/manual splits use the same period ID. No second salary run for that month.
- Loan items supply `lender` and `principal`. `GET /api/finance/loan-events/loans` returns protected opening loans, references and live principal figures. Send `loanId` and matching lender with an ordinary documented M10 payment. The ID is part of duplicate protection. No receipt can be linked as a payment. An event without an ID retains §29 standalone semantics; matching a name never assigns a payment. Account-only history does not expose the link. M9 still compares accounts only.

**Authorization:** §30's Director check is necessary but not sufficient. Check grants for the proposed and stored sections, including removed drafts returned in history. M7 requires employee-money visibility and the corresponding issue or confirmation capability. M8 requires salary visibility and preparation/approval for arrears or advance-recording authority for advances. Opening salary and reimbursement approvals require a verified, active non-subject employee. The same separation applies to carried reimbursement payouts. M8 payment and application still check their own recorder grants and identity. Loan opening requires loan recording and visibility. No capabilities are provisioned by the migration.

**Persistence:** `20261218170041_OpeningEmployeesLoans` extends sealed opening facts. Deferred guards require the historical source and its native row together, retaining funding and contribution checks for ordinary records. Corrections preserve identity, month, lender and prior facts. Effective M7 and M8 reads and PostgreSQL limits use the same corrected amounts. Opening reductions serialize with settlements via existing employee/advance/reimbursement locks and database epochs. Linked loan payments take account then loan lock; opening corrections share that loan lock and database epoch. Neither path permits principal paid above effective opening principal.

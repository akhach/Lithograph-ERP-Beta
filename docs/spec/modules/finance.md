# Cash & Bank — accounts and opening amounts (M1a)

Status: **M1a and immediate transfers implemented**, revision 1.4 — 16 October 2026. P-44, P-45, P-46, and the view and management parts of P-47 are confirmed. P-50, P-51, P-52, P-53, and P-54 are confirmed. P-55, P-56, P-57, and P-58 are not approved. Q-49 and Q-50 are resolved. P-48 is not approved. `finance.post_account_movements` is not in the catalog. Fees, in-transit transfers, corrections, customer and supplier payments, employee settlements, and reconciliation are not implemented. M3a is proposed in §16 and is not authorized. Q-20, Q-25, and Q-32 stay open except for the portions named in the approvals. B2, including A-CAL-24, is unchanged.

Approved rules cited here keep their homes in the register: A-GEN-07, A-FIN-01…08, A-ACC-08, A-ACC-09, A-PRC-07, A-PRC-12, P-44, P-45, P-46, and P-47. This file is the mechanism.

## 1. Boundary

M1 extends the operational sub-ledger already used for obligations (A-PRC-07). It does not add a second money framework, a general ledger, or a stored balance that could disagree with the posted rows.

An opening amount is a fact on the account. It is not a movement and it is not revenue (A-FIN-03). It is not a customer receipt and it is not a supplier payment. M1a stores it once. It does not also insert an opening movement.

An immediate transfer records money that has already moved. It does not start a bank transfer (A-GEN-07). It does not allocate to a receivable or a payable, and it does not change an agreed price, a purchase, an allocation, or order completion.

The immediate-transfer checkpoint is implemented (§15). It is the movement foundation plus one fee-free transfer that leaves and arrives on the same business date. It is not all of M2: fees and in-transit handling stay deferred. M1a by itself did not satisfy that foundation. M3a (§16) proposes a correction of an already recorded immediate transfer. It is not authorized. Customer payments stay M4. Supplier payments and Paid now stay M5. Employee settlements stay M7 and M8. Counted balances stay M9. Named funding, loan, and equipment purposes stay M10.

## 2. Sequence

| Checkpoint | What it does | Still closed |
|---|---|---|
| **M1a** | Implemented. Creates a cash or bank account and stores one opening amount and opening date. | Settlements, opening corrections, retirement. |
| **Immediate transfers** | Implemented. One internal writer, one immediate fee-free transfer, transaction history, and account history (§15). | Fees, in-transit transfers, and a public generic incoming or outgoing endpoint. |
| **M3a** | Proposed in §16. Not authorized. Void or replace one already recorded immediate fee-free AMD transfer. | Opening corrections, fees, in-transit transfers, payments, employee settlements, and reconciliation. |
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

A transfer command takes both account locks in §8 before it reads balances or writes, then reads the opening amount and the movements again. Because the new sequence is one greater than every sequence already stored, the new leg sorts after every stored movement on its business date and before every movement on a later date. The walk adds the stored movements on or before that date, adds the new leg, and then checks every later movement. A point below 0 or above 9,999,999,999,999,999 is rejected and the command rolls back (P-44, P-45). There is no overdraft allowance.

Example, for that later slice. Opening 10,000 on 1 October. Incoming 50,000 is stored on 10 October at sequence 1. The balance on 16 October is 60,000. An outgoing 20,000 dated 2 October is assigned sequence 2 and sorts on 2 October, before the receipt. From 2 October through 9 October the balance would be −10,000, so the command is rejected. Today's remaining 40,000 does not make that posting valid.

Same-day example. Opening 10,000. On 5 October the account already has outgoing 8,000 at sequence 1 (balance 2,000) and incoming 5,000 at sequence 2 (balance 7,000). Each new outgoing below is a separate attempt against those two stored rows. It is assigned sequence 3 and sorts after both. Outgoing 3,000 leaves 4,000 and is accepted. Outgoing 8,000 leaves −1,000 and is rejected. The server does not insert a sequence between 1 and 2.

## 7. Reads, retry, and recovery

A list of accounts, one account, account history, and a transfer list or transfer are each read in one `ReadSnapshotAsync` snapshot (`IsolationLevel.RepeatableRead`). The AMD total is the sum of the opening amounts plus posted movements for the full matching set, not the sum of one page. A movement committed by another session after the snapshot starts is absent from that response. A later page request is a new snapshot, so an offset page can shift when a transfer commits between requests.

Create uses the existing financial idempotency path. The record does not expire (A-PRC-12). The same actor, command, key, and payload returns the one account and the one opening fact. A different payload returns 422 `IDEMPOTENCY_KEY_REUSED` and writes nothing. An overlap returns 409 `IDEMPOTENCY_IN_PROGRESS`. Validation failures roll back, leave no idempotency record, and a retry validates again.

A lost response keeps the original request and the original key. The client does not mint a replacement key while the outcome is unknown. Recovery repeats the authorization check, then loads the committed row and rebuilds the response. It does not return a stored response body and it does not reveal another actor's result. A failed lookup leaves the key in place.

## 8. Locks

The lock helper and the existing order apply (`02` §5.4). Finance entity order is accounts, then obligations. An account lock uses module rank Finance, entity order Account, namespace `2_000_001`, and a hash of the account id. That namespace is distinct from the obligation namespace `2_000_002`.

M1a locks the new account and no obligation. A transfer locks both accounts through `FinanceAdvisoryLocks.Accounts` before any balance read or write, ordered by advisory key and then account id (§15). It does not add a balance or sequence column to the sealed account and it does not weaken `finance_accounts_seal`. M4 and M5 would lock the account and then the obligation, which already follows the entity order.

## 9. Permissions

P-47 is confirmed for view and management. Q-25 stays open for every other finance, purchasing, salary, and administration grant.

- `finance.view_accounts` is enforced. It permits account balances and history. Its sensitivity is `account_money`.
- `finance.manage_accounts` is enforced. Creating an account requires this code and `finance.view_accounts`, on the command, on replay, and on recovery. Holding only one of them returns 403 and no amounts.
- `finance.transfer_between_accounts` is enforced with `finance.view_accounts` for recording a transfer, including replay and recovery (P-52). It does not grant account management, a customer payment, a supplier payment, or a correction.
- `finance.post_account_movements` stays documented and is not in the catalog. This checkpoint does not grant it.

`finance.view_customer_money`, `finance.view_employee_money`, `purchasing.record_purchases`, `costs.view_actual`, and `sales.agree_price` do not grant account access. The responsible employee receives 403 when that person has neither account permission.

View, management, and transfer are ordinary catalog permissions. They are not Director-only (P-35). Catalog synchronization grants them to the Director role. It does not grant them to any other role. A later explicit grant is how anyone else receives them (A-ACC-07). The transfer code can be granted without making it Director-only.

M3a recommends active Director membership plus `finance.view_accounts` (P-56). Transfer authority does not include correction. That recommendation is not approved. Management does not include correction (A-ACC-08).

## 10. Later slices on this foundation

- The immediate-transfer checkpoint uses the internal post in §5 and §6. It is implemented. A public generic incoming or outgoing endpoint stays unauthorized. The movement purpose check accepts only `internal_transfer`. A later workflow widens that check in its own migration and still creates the movement through `AccountMovementWriter`.
- **M2** remains the later scope for a fee movement and explicit in-transit handling (A-FIN-05, Q-20). This checkpoint does not implement that scope. A completed fee-free pair does not increase both balances and does not change the AMD total.
- **M3a** is the proposed correction of one already recorded immediate transfer (§16). It is not authorized. It appends a linked correction and does not edit the original (A-FIN-08). It does not by itself create a customer refund. A mistaken opening is corrected in a separately authorized slice, not by editing the account. Fees and in-transit transfers are not part of M3a.
- **M4** allocates an incoming movement to existing receivables of the same client. The movement remains the money record. The allocation is a different record (A-FIN-03, A-FIN-09). Unapplied amounts stay explicit. Q-33 stays open.
- **M5** uses the same movement plus an allocation to the supplier payable created in B1. Paid now joins the purchase command. A failure leaves neither the purchase nor the movement (A-PUR-07).

M3, M4, and M5 are not started.

## 11. UI

The approved structure stays (A-FIN-01): Transactions, Accounts, and Employees. References `05-transactions` and `06-accounts` supply the structure. Their rows are examples. Client payments, supplier payments, advances, salary, and the amounts in those images are not records from this checkpoint.

Accounts and Transactions are usable. Transactions lists immediate transfers and can record one when the caller has transfer authority. Employees stays unavailable. Check balance stays unavailable (M9). There is no Record payment action, no fee, and no correction. M3a proposes a correction control on the transfer details (§16). It is not available. A viewer without transfer authority can read transfers and account history and cannot record a transfer.

Accounts shows the name, the cash or bank kind, a cash icon for cash, the AMD balance, the opening date, and the opening amount. The responsible employee is shown when the caller has `people.view_employees`. A viewer can open details and cannot create an account. Create and details use the shared panel, with inline validation, an outlined Cancel, Close, dirty-draft protection, and loading, error, and empty states. An uncertain save keeps the original key.

The opening amount is described as the balance at the start of its date. It is not shown as a payment.

The order and project workspaces are unchanged. Their cost cards do not gain a payment control.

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

A reversal's business date, and what happens after a reversal is rejected, stay open (P-55). This checkpoint has no correction action. The single-leg walk above rejects a reversal dated on the original business date when a later balance would fall below zero or rise above the ceiling. That consequence is not an approval of M3. M3a (§16) recommends how a whole void or replacement is validated together. That recommendation is not approved.

## 16. M3a — correct one immediate transfer (proposed, not authorized)

This section proposes the smallest correction needed before customer and supplier payments. It does not authorize implementation, a migration, or a permission change. P-55, P-56, P-57, and P-58 are not approved. The Opus review's reversal-date finding stays the open rule; this section does not repeat the rest of that review.

M3a applies only to an already recorded immediate, fee-free AMD transfer (§15). Opening-balance corrections, account name or employee changes, fees, in-transit transfers, customer and supplier payments, refunds, and employee settlements stay outside it.

### Two different actions

A recording mistake and a later real movement are not the same event (P-56).

- **Correct the record.** The entered transfer was duplicated, the amount, account, or business date was wrong, or no transfer happened. The original row, its actor, its recorded time, and its declaration stay. A new correction record links to that target and says why. Its legs remove or replace the recorded effect. They are not a declaration that money moved again.
- **Record a return.** The original transfer happened. Money later moved back. Use the existing Record transfer workflow, with the accounts reversed and the date the money actually returned. That command does not void or replace the original.

### Recommended choices, still unapproved

| Choice | Recommendation | Home |
|---|---|---|
| Void or replace | Void when the record should not exist. Replace when the amount, account, or date was wrong. Both are one command. A void has no replacement legs. | P-56 |
| Dates | Offset legs use the original transfer's business date. A replacement date is explicit and is not defaulted. It must satisfy both accounts' opening dates and today. | P-55 |
| Authority | An active Director, using the existing Director-membership check, plus `finance.view_accounts`. Transfer authority does not correct. Recheck on execution, replay, and recovery. | P-56 |
| Reason and confirmation | A reason of 1 to 500 characters is required. The confirmation starts unchecked: "This corrects a recording mistake. It does not mean the money moved again." Store that sentence with the actor and the recorded time. | P-57 |
| A later balance would break | Reject the whole command and keep the original. Do not add a transfer that did not happen. | P-55 |
| A correction of a correction | Only the current effective record can be corrected, once. A later void does not revive the original. Restoring the old facts is a new explicit replacement. | P-58 |

### What one command writes

One financial command, `finance.correct_immediate_transfer`, class `financial`, resource `transfer-correction`. It is not `finance.transfer_between_accounts` and it is not a public generic movement route.

The original transfer and its two movements stay sealed. The command inserts one immutable correction and its new movements. A void inserts two offset legs: incoming on the original source and outgoing on the original destination, for the original amount and currency, on the offset date. A replacement inserts those two legs and two more: outgoing on the corrected source and incoming on the corrected destination, for the corrected amount, on the replacement date. The AMD total of all accounts does not change, because every leg still has an opposite leg of the same amount.

The correction stores the target, the action, the reason, the confirmation sentence, the actor, the recorded time, and the idempotency key. A replacement also stores the corrected accounts, amount, and business date. Exactly one target is set: the original transfer, or the latest correction when that correction is itself the effective record. A unique target index prevents a second correction of the same target under another key. The command checks that under the account locks and the index is the backstop.

The same actor, command, key, and payload return the one correction. A changed payload returns 422 `IDEMPOTENCY_KEY_REUSED`. An overlap returns 409. Recovery is actor- and command-scoped, rebuilds the correction from the committed rows, and does not return a stored response body. Another actor's key returns 404 and does not include the account names. Losing Director membership or account visibility returns 403 on replay and recovery. The client keeps the original key while the outcome is unknown.

### Locks, order, and the balance walk

Lock every distinct affected account through `FinanceAdvisoryLocks.Accounts` before reading balances or writing rows. A void locks the original source and destination. A replacement locks those accounts and any corrected account that differs. The advisory-key order in §15 stays the order. `LockPlan` stays unchanged.

After the locks, re-read the accounts and the target, recheck Director membership and account visibility, and recheck every leg date with `context.UtcNow` and the company time zone. Assign sequences only then, one higher than the highest stored sequence for that account. Within the command, assign the offset legs before the replacement legs. Do not renumber stored rows.

Economic history and mechanical order are different. The business date decides which day a leg affects. The posting sequence only orders legs that share a date, and a new sequence always follows sequences already stored (P-46). A correction dated on the original day therefore sorts after the original and after other rows already stored for that day, and before every later business date, even when a later date has a lower sequence. The recorded time remains audit information.

`RejectBreachAsync` checks one staged leg against movements already stored. Using it for the offset and then again for the replacement can reject a correction whose combined result is inside the floor and ceiling. Example: opening 0 on account B. On 2 October a transfer in of 5,000 is stored, and it should have been 4,000. On 10 October B sends 4,000 onward. B's current balance is 1,000. An offset alone on 2 October returns B to 0 and the 10 October outgoing would be −4,000, so a reversal-first check fails. The same command with the 4,000 replacement on 2 October leaves 4,000 before 10 October and 0 after it. That complete result is valid. The correction command therefore stages every new leg, orders them by business date and then by the sequences just assigned, and walks each affected account once from the earliest staged date through the latest stored posting. The floor and ceiling stay 0 and 9,999,999,999,999,999. The ordinary transfer command keeps its single-leg walk. This is not a bypass.

The displayed balance is the opening amount plus every incoming movement minus every outgoing movement, including the original, the offset, and any replacement. Because the offset cancels the original amount on the original accounts, the current balance matches the latest effective facts: nothing, after a void, or the replacement, after a replacement. History shows every leg in business-date and sequence order. An offset leg is labeled as removing a record. A replacement leg is labeled as the corrected record. Neither label is revenue, an expense, or a statement that money moved again.

A void that cannot pass the walk is rejected with no new rows. Example: A opens at 10,000 and B at 0 on 1 October. On 2 October an erroneous transfer moves 9,000 from A to B. On 3 October a real transfer moves 9,000 from B back to A. Voiding the 2 October record with an offset on 2 October leaves B at 0 on 2 October and then −9,000 on 3 October. The command stops. The 2 October transfer stays. The user is not told to record an incoming amount that did not arrive. If the 3 October transfer is itself an erroneous immediate transfer, that later record is the one to correct first. If it is a real movement, this void is not a factual correction, and a disagreement with a counted balance waits for M9.

An opening-date failure is separate. A replacement dated before either corrected account opened is rejected. The offset date is the original date, which already satisfied the original accounts.

### Smallest change to the posted pair

Reviewed at `dae98c4`. Ordinary transfer integrity stays.

- `finance_transfers_pair_ck` runs when a transfer commits and requires exactly two `internal_transfer` legs, one out on the source and one in on the destination, with that transfer's amount, currency, and date. It does not run again for a later insert. `UNIQUE (transfer_id, direction)` then rejects another in or out on that transfer. Corrective legs cannot be added to the original transfer.
- `transfer_id` is required, and `finance_movements_purpose_ck` allows only `internal_transfer`. The transfer declaration check allows only the P-53 sentence. A correction stored as another transfer would have to claim that the money moved.
- The movement writer constructs only an `internal_transfer` leg for a transfer id. `RejectBreachAsync` cannot see a sibling leg staged in the same command.

The proposed migration, when a later task authorizes it, adds a sealed `finance.transfer_corrections` table and lets a movement have either a transfer id or a correction id, not both. It widens the purpose check with `transfer_correction` and leaves the pair trigger requiring `internal_transfer`. A new deferred constraint trigger on the correction checks the void pair, or the void pair plus the replacement pair, at commit. Seals and Restrict foreign keys stay. The account seal, the balance columns, and the ordinary transfer unique pair stay as they are. `AccountMovementWriter` gains the correction construction in the same file. The architecture test continues to allow `new AccountMovement` only there. No event framework and no second movement writer.

A fault after the offset flush and before the replacement flush rolls the correction, the legs, and the idempotency claim back. The deferred trigger is the commit-time backstop, as it is for an ordinary transfer.

### Reads and the screen

Transfer details keep the original facts and add the chain: each correction's action, reason, actor, recorded time, declaration, and, for a replacement, the corrected facts. The effective result is the latest correction, or the original when nothing has corrected it. A void's effective result is that the record has no money effect. The original does not become effective again when a later correction is voided.

Transactions stay ordered by business date descending, then id descending. That remains one snapshot per request. A correction is recognizable as a correction of a record, not as a second transfer. Account history uses business date and posting sequence, with the labels above.

The control sits in the existing transfer details panel, inside the viewport-constrained workspace. It is available only to an active Director who can view accounts. The panel says that correcting a record is not recording a return, and it points a real return at Record transfer. Before confirmation it shows the original facts, the proposed action, the affected accounts, and the reason. The confirmation starts unchecked. Cancel is outlined. A dirty draft asks before leaving. Fields that do not fit scroll inside the panel. While the command is in progress, the key is kept and the fields and the submit control stay disabled.

### Acceptance, once authorized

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

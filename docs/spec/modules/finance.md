# Cash & Bank — accounts and manual movements (M1)

Status: **Proposed**, revision 1.0 — 16 October 2026. Not approved and not implemented. No migration, no permission-catalog change, and no business-data change. The recommendations are P-44…P-49 in `03_DECISION_REGISTER.md`. Q-49 and Q-50 are open. Q-20, Q-25, and Q-32 stay open. B2, including A-CAL-24, is unchanged.

Approved rules cited here keep their homes in the register: A-GEN-07, A-FIN-01…08, A-ACC-08, A-ACC-09, A-PRC-07, and A-PRC-12. This file is the proposed mechanism. It does not approve a business choice.

## 1. Boundary

M1 extends the operational sub-ledger already used for obligations (A-PRC-07). It does not add a second money framework, a general ledger, or a stored balance that could disagree with the posted rows.

An opening amount is a fact on the account. It is not a movement and it is not revenue (A-FIN-03). A movement records money that has already moved. It does not start a bank transfer (A-GEN-07). It does not allocate to a receivable or a payable, and it does not change an agreed price, a purchase, an allocation, or order completion.

Transfers stay M2. Corrections stay M3. Customer payments stay M4. Supplier payments and Paid now stay M5. Employee settlements stay M7 and M8. Counted balances stay M9. Named funding, loan, and equipment purposes stay M10.

## 2. Sequence after approval

Implementation waits until P-44, P-45, P-46, P-47, and P-48 are confirmed or replaced, and until Q-49 and Q-50 are answered. The preparation itself authorizes nothing.

| Checkpoint | Posts | Still closed |
|---|---|---|
| **M1a** | An account, its currency, its opening amount and date, and its informational responsible employee. | Movements, transfers, settlements. |
| **M1b** | One immutable incoming or outgoing movement, with the balance check in §6. | Every purpose Q-50 does not allow. |
| **M1c** | The Transactions and Accounts tabs in §11. | The Employees tab, Check balance, and transfer entry. |

## 3. Amounts and currency

P-44 is the recommendation and is not approved. The mechanism, once that recommendation is confirmed, is:

- The account stores its currency. Each movement copies that same currency. M1 accepts `AMD` only.
- Request and response amounts are canonical decimal strings. Parsing uses the exact decimal text. A fraction, an exponent, a grouping separator, or a value that does not round-trip is rejected. Nothing is rounded and nothing is converted (A-FIN-06, Q-06).
- Storage is `numeric(18,2)`. The three limits in P-44 are separate: one movement, the opening amount, and the derived accumulated balance. The agreed-price maximum (A-PRC-15) and the purchase-total maximum (A-PUR-29) are per-document limits. They do not cap the lifetime balance.
- A supplier quotation may still be USD, EUR, RUB, GBP, or CNY (A-PUR-16). A designated estimate still returns its stored unit, including a non-AMD unit (A-CAL-24).

## 4. Accounts

One account is a cash box or a bank account (A-FIN-04). The kind is `cash` or `bank`. The method follows the kind. There is no separate editable method.

Fields: name, kind, currency, opening amount, opening business date, optional responsible employee, acting user, recorded time, and row version. The responsible employee is a reference to an employee. It grants no permission (A-ACC-09).

The opening amount is the balance at the start of the opening business date, before any movement on that date. The opening date is a business date in Asia/Yerevan, on or before today (P-08, P-46). The movement list does not show the opening amount as an incoming transaction.

Before the first movement, account management may replace the name, kind, currency, opening amount, opening date, and responsible employee. The replacement carries the expected row version. A stale version returns 409 and writes nothing.

After the first movement, kind, currency, opening amount, and opening date stay as posted. Name, responsible employee, and retirement may still change, again with the expected version. A database trigger rejects a change to the protected columns while a movement exists, so an update cannot bypass the command.

Retirement sets the retirement time. A retired account accepts no new movement. Its opening facts, movements, and derived balance stay readable. Retirement does not zero the balance and does not delete history. M1 has no unretire action.

Creating an account is one financial command, `finance.create_account`, in the existing runner (P-27, A-PRC-12). The account row stores the actor and the idempotency key, unique together.

## 5. Movements

A movement is an immutable posted row: account, direction `in` or `out`, purpose, positive amount, currency copied from the account, business date, note, actor, recorded time, and idempotency key. There is no update and no delete. A correction, when M3 exists, appends another movement and a link (A-FIN-08). M1 does not post that correction.

The business date is on or after the opening date and on or before today in Asia/Yerevan (P-46). A future date is rejected because the record describes money that has already moved (A-GEN-07). M1 has no closed period. A later reconciliation cutoff (M9, the remaining part of Q-20) can refuse dates on or before that cutoff without rewriting these rows.

P-48 recommends two purposes, and Q-50 is the decision:

- `unclassified_receipt` with direction `in`.
- `unclassified_payment` with direction `out`.

The note is required. The movement has no customer, supplier, employee, order, project, purchase, obligation, or second account. A purpose or a reference that would mean a customer settlement, a supplier payment, salary, an employee advance, a transfer, funding, a loan, or an equipment purchase is rejected and writes nothing.

Posting is one financial command, `finance.post_account_movement`. The movement row stores the actor and the key, unique together.

## 6. Balance check

The balance is derived: opening amount, plus every incoming movement, minus every outgoing movement. It is not a second stored total.

The command takes the account advisory lock in §8 before it writes, then reads the opening facts and the movements again. Two outgoing movements cannot both spend the same dram. The second waits, re-reads, and is rejected when the remaining balance is too small. The rejection rolls back. No movement row remains.

The walk uses business date as the primary order. Q-49 is the unresolved choice for movements that share a business date:

- Option A, recommended by P-46 and not approved: on one business date, order by recorded time and then by movement id. Check the balance after every movement.
- Option B: check only the balance at the end of that business date.

Either option checks every business date from the affected date through the latest movement. Checking the balance on the recording day alone is not the rule. A backdated outgoing that would make an earlier date negative is rejected even when today's balance would stay positive. The same walk rejects a point above the accumulated ceiling in P-44.

Example, once a non-negative rule is confirmed. Opening 10,000 on 1 October. Incoming 50,000 on 10 October. The balance on 16 October is 60,000. An outgoing 20,000 dated 2 October is rejected: from 2 October through 9 October the balance would be −10,000. Today's remaining 40,000 does not make that posting valid.

Same-day example, which Q-49 must decide. Opening 10,000. On 5 October an outgoing 8,000 is recorded at 09:00 and an incoming 5,000 at 15:00. A further outgoing 3,000 recorded at 10:00 leaves the end of the day non-negative, and it makes the 10:00 point −1,000. Option A rejects it. Option B accepts it. M1b does not choose between them.

A later approved overdraft (P-45) can add one whole-AMD limit on the account. The floor becomes the negative of that limit. Existing movements stay as posted. M1 stores no such limit, so the proposed floor is 0 for both cash and bank.

## 7. Reads, retry, and recovery

A list of accounts, one account's history, and a same-currency total are read in one `ReadSnapshotAsync` snapshot (`IsolationLevel.RepeatableRead`). The account, its movements, and the total come from that snapshot. A movement committed by another session after the snapshot starts is absent from the whole response, not mixed into one of its parts.

The total adds accounts of one currency. M1 has only AMD, so there is one total. A later foreign-currency account is not added into it (A-FIN-06, Q-06).

Create and post use the existing financial idempotency path. The record does not expire (A-PRC-12). The same actor, command type, key, and payload returns the stored account or movement. A different payload returns 422 `IDEMPOTENCY_KEY_REUSED` and writes nothing. An overlap returns 409 `IDEMPOTENCY_IN_PROGRESS`. Validation and balance failures roll back, leave no idempotency record, and a retry validates again.

A lost response keeps the original request and the original key. The recovery read repeats the authorization check, then loads the committed row and rebuilds the response. It does not return a stored response body and it does not post a second row. A failed lookup leaves the key in place.

Deadlock and lock timeout roll back and return a retryable 409. The client retries the same key (A-FIN-07).

## 8. Locks

The lock helper and the existing order apply (`02` §5.4). Finance entity order is already accounts, then obligations. An account lock uses module rank Finance, entity order Account, namespace `2_000_001`, and a hash of the account id. That namespace is distinct from the obligation namespace `2_000_002`.

M1 locks the one account and no obligation. M2 locks both accounts in id order, then writes both legs. M4 and M5 lock the account and then the obligation, which already follows the entity order. A purchase workflow that later includes Paid now still locks its Purchasing rows before these Finance locks.

## 9. Permissions

P-47 is the recommendation and is not approved. Q-25 stays open for every other finance, purchasing, salary, and administration grant.

`finance.view_accounts` already exists, with sensitivity `account_money`, and no endpoint enforces it yet. M1 reuses it for account and movement reads. Balances, amounts, notes, and account identifiers are omitted without it.

Two codes would be added only when M1 is authorized:

- `finance.manage_accounts` — create an account, edit the fields §4 allows, and retire it.
- `finance.post_account_movements` — post one manual movement.

The action also requires `finance.view_accounts`, on the command, on replay, and on recovery. Holding only the action returns 403 and no amounts. `finance.view_customer_money`, `finance.view_employee_money`, `purchasing.record_purchases`, `costs.view_actual`, and `sales.agree_price` do not grant either action or the view.

The codes are ordinary catalog permissions. They are not Director-only in the way `sales.agree_price` is (P-35). When they are added, catalog synchronization grants them to the Director role because that role already receives every catalog permission. This preparation does not add them and does not grant them to any employee. A later explicit grant is how anyone else receives them (A-ACC-07).

M3 correction needs its own later permission. Posting does not include it (A-ACC-08).

## 10. Later slices on this foundation

- **M2** adds a transfer as two linked movements and a separate fee movement, committed together. In-transit representation stays the open part of Q-20. The pair does not increase both balances.
- **M3** appends a reversal or replacement movement with a reason and a link to the original. It does not edit the original and it does not by itself create a customer refund (A-FIN-08).
- **M4** allocates an incoming movement to existing receivables of the same client. The movement remains the money record. The allocation is a different record (A-FIN-03, A-FIN-09). Unapplied amounts stay explicit. Q-33 stays open.
- **M5** uses the same movement plus an allocation to the supplier payable created in B1. Paid now joins the purchase command. A failure leaves neither the purchase nor the movement (A-PUR-07).

None of those slices is started here.

## 11. UI

The approved structure stays (A-FIN-01): Transactions, Accounts, and Employees, one transaction panel, and one details panel. References `05-transactions` and `06-accounts` supply the structure. Their rows are examples. Client payments, supplier payments, advances, salary, transfers, and the amounts in those images are not M1 data.

M1c fills Transactions and Accounts. Employees remains unavailable. Check balance remains unavailable (M9). The transfer action and the Transfers filter do not post or list a transfer (M2).

Transactions lists posted movements: business date, purpose and note, account, direction, and the exact amount with its currency. The panel's basic fields are purpose, account, amount, currency, and business date. More options holds the required note and nothing else. There is no client, order, allocation, fee, or remaining-balance editor. The submit label says that the record describes money already moved.

Accounts lists name, kind, and exact balance. A cash account uses a cash icon (reference `05`). Selecting an account shows its opening amount and date, then its movements, in place. Add account and Edit use the details panel. Edit cannot change currency or opening facts after a movement exists. The same-currency total is the AMD total of the accounts in the snapshot.

The order and project workspaces are unchanged. Their cost cards do not gain a payment control.

## 12. Acceptance checks

These are the checks for the implementation slice. They are not evidence that it has been built.

1. **Authorization.** A caller without `finance.view_accounts` receives 403 and no account identifier, balance, movement amount, or note. View without post cannot post. Post without view cannot post. `purchasing.record_purchases`, `finance.view_customer_money`, and `costs.view_actual` do not grant access. The responsible employee receives 403 when that person has none of the account permissions. Replay and recovery repeat the checks.
2. **Concurrent spending.** Balance 100. Two outgoing movements of 80. One commits. The other rolls back. The balance is 20 and there is one movement.
3. **Backdating.** The 2 October example in §6 is rejected. An outgoing movement that keeps every checked point inside the confirmed floor and ceiling commits. A test that inspects only today's balance does not satisfy this check. The same-day case follows the answer to Q-49.
4. **Rollback.** A fault after the movement insert and before commit leaves no movement, no changed opening fact, and no new obligation or adjustment.
5. **Permanent retry.** The same key and payload returns the one movement. A changed payload returns 422. An overlap returns 409. The financial idempotency row has no expiry. Recovery with the original key returns the committed movement and does not post another.
6. **Unchanged obligations.** A created account and a posted movement leave `finance.obligations`, `finance.obligation_adjustments`, agreed prices, purchases, and allocations unchanged. No order or project becomes Completed or Paid.

## 13. Unchanged

Customer receivables, supplier payables, agreed prices, purchases, allocations, quotations, internal rates, saved calculations, and estimated-cost designations stay as they are. Order completion still requires settlement that M1 does not record (P-12). Display rounding for currencies other than AMD stays Q-32. Currency conversion stays Q-06.

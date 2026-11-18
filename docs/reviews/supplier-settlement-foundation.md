# Supplier settlements and Paid now

Status: **proposal, now decided**. The owner approved the four recommendations on 18 November 2026 as A-FIN-26, A-FIN-27, A-FIN-28, and A-FIN-29. Where this packet conflicts with those rules, the rules win. The text below is the proposal that was reviewed at `5652072`.

The plan requires Q-18 before M5 (`04` M5). The smallest checkpoint below is one payment from one AMD account against a payable that B1 already created. Paid now, supplier advances, supplier refunds, and the order or project supplier-settlement card stay later M5 work.

## 1. What the code does today

Recording a purchase writes the purchase and exactly one supplier payable. `RecordPurchaseWorkflow` calls `EstablishSupplierPayableAsync` and does not call a payment operation (A-PUR-09, A-PUR-24). The payable amount is the sum of its adjustments. The opening adjustment equals the supplier total. A correction appends history and, only when the supplier total changes, one linked adjustment (A-PUR-25, A-PUR-29). A tax-only correction writes no payable adjustment (A-PUR-26).

`PurchaseCorrectionAdministration` rejects a correction whose actual cost would fall below the existing cost allocations (A-PUR-27). `AdjustSupplierPayableAsync` then checks only that the next payable is a whole AMD amount from 1 through 999,999,999,999. It does not read a payment. No supplier-payment table exists.

`AccountMovementWriter` is the only movement constructor. A movement purpose is `internal_transfer`, `transfer_correction`, `customer_receipt`, or `receipt_correction`. `finance_movements_parent_ck` ties each purpose to its parent. A supplier payable cannot receive a customer receipt allocation. The customer floor trigger `finance.reject_receivable_below_allocations` compares a receivable with `finance.receipt_allocations`. It does not know about supplier payments.

The balance is the opening amount plus effective incoming movements minus effective outgoing movements. `AccountBalances.FirstAffectedBreach` and `EffectiveHistory.FirstBreach` reject a point below 0 or above 9,999,999,999,999,999 (P-44, P-45). A backdated posting has to leave every later balance inside that range (P-46). `EffectiveHistory.ForAccount` understands transfers and customer receipts. A new purpose does not change a balance until that walk includes it.

Financial idempotency does not expire (A-PRC-12). The same actor, command, key, and fingerprint replays the stored resource. A different payload returns 422 `IDEMPOTENCY_KEY_REUSED` and writes nothing. An overlap returns 409 `IDEMPOTENCY_IN_PROGRESS`. The command runner is the only code that commits. A fault before commit rolls the claim back with the business writes.

`purchasing.record_purchases` and `purchasing.allocate_purchase_costs` say they do not record a payment. `finance.transfer_between_accounts` does not grant a supplier payment. `finance.post_account_movements` is not in the catalog.

## 2. Q-18, as a choice — NOT APPROVED

Q-18 asks whether one operation may settle part of a purchase from more than one funding source.

**Recommendation, NOT APPROVED.** One supplier payment names one AMD account. Several payments may be recorded against the same payable, each in its own command, until the applied sum reaches the payable. One command does not split its amount across accounts.

The other candidate is one atomic payment split. That command would post every named account together. A failure of any leg would roll back every leg.

Take a purchase whose supplier total and actual cost are both 100,000 AMD, with nothing yet applied. The example pays 30,000 AMD from cash and 30,000 AMD from bank.

| | One account per payment (recommended, not approved) | One atomic split |
|---|---|---|
| After the cash leg has committed and the bank leg has not | 70,000 AMD remains owed. Cash has one outgoing movement of 30,000 AMD. Bank has no supplier-payment movement. Actual cost stays 100,000 AMD. | This state does not occur. The cash leg is not committed on its own. |
| After both legs have committed | 40,000 AMD remains owed. Cash has its 30,000 AMD outgoing movement. Bank has one outgoing movement of 30,000 AMD. Actual cost stays 100,000 AMD. | Same remaining payable, the same two outgoing movements, and the same cost. The difference is that both movements commit in one command. |
| The bank leg fails before its command commits | The cash payment stays. 70,000 AMD remains owed. Bank is unchanged. The failed command leaves no bank payment and no bank movement. | The whole command rolls back. Nothing is owed below 100,000 AMD. Neither account has a supplier-payment movement. Actual cost stays 100,000 AMD. |

A-FIN-13 already says payments settle the payable and never create cost again, and that an application cannot exceed the remaining eligible amount. A-FIN-09 gives the customer the same over-time shape. A-FIN-09 does not answer Q-18. Scenario C in the M5 plan is the 100,000 AMD purchase with 60,000 AMD paid and 40,000 AMD still owed. This example is that 60,000 AMD split by account.

A lost response is not a failed bank leg. When the bank command has committed and the browser loses the response, the original key returns that one bank payment and its one outgoing movement. It does not post a second bank movement and it does not reverse the cash payment.

## 3. Checkpoint order inside M5

### First checkpoint

Pay an existing supplier payable from one AMD account.

The command writes one payment, one application to that payable, and one outgoing movement on the named account. The purchase, its actual cost, its cost allocations, and the payable total stay unchanged (A-FIN-03, A-FIN-13, A-PUR-08). The amount is a positive whole AMD amount no greater than the amount still owed. The business date follows P-46. The movement is created only through `AccountMovementWriter`, with a new purpose. It is not stored as a transfer or a customer receipt.

The command uses the existing financial idempotency path. Replay and recovery recheck the payment authority and return the committed payment. They do not execute the posting again.

### Paid now, after that checkpoint

A-PUR-07 is already approved and is not part of the first checkpoint. Paid now is the optional last step of recording a purchase: one account and one amount, and a partial amount is allowed. The purchase, the payable, and that optional payment commit in the purchase command or the command rolls all of them back (A-PUR-07, A-PUR-09). A fault after the purchase insert leaves no purchase, no payable, and no payment. Leaving the payment out records the purchase and the payable exactly as B1 does today (A-PUR-24).

### Later M5, not in either checkpoint above

- Supplier advances, and applying an advance. A deposit before a purchase is an advance (A-FIN-13). Applying an advance settles the payable and creates no account movement (A-PUR-08).
- Supplier refunds. A supplier refund is an incoming movement linked to the supplier credit or advance it returns (A-FIN-13).
- The supplier-settlement card on an order or a project (A-DET-09, M5 scope). A-FIN-20 decides who sees customer money. It does not decide who sees a supplier settlement.

Employee expense advances and reimbursements stay M7 (A-PUR-08, A-FIN-15). They are not later M5 work.

A supplier refund is money coming back from the supplier. A customer refund is M6: an outgoing movement limited by A-FIN-11, after Q-10 is answered. Cancelling work does not record that outgoing movement (M6 acceptance). A correction of a mistaken record does not itself start either refund (A-FIN-08).

## 4. Decisions required before the first checkpoint

These four choices are open. Each recommendation is **NOT APPROVED**. Until the owner accepts one, the named operation stays blocked. The first checkpoint does not start while Q-18 is open.

### Q-18

Section 2 is the choice. Accepting the recommendation answers Q-18 by keeping each payment on one account. Accepting the atomic split answers it the other way. Either answer is still an owner decision.

### A purchase correction below money already applied

A-PUR-27 answers a different comparison. A correction that would take actual cost below the cost allocations is rejected, and those allocations have to be reduced explicitly. A-PUR-26 keeps a tax-only correction from changing the payable. Neither rule reads money paid to the supplier.

`02` §4.4 leaves the remaining case open: a settled amount above the payable is an explicit supplier-credit choice for M5. A-PRC-20 and A-FIN-19 release customer receipt allocations as unapplied customer credit. They do not apply to a supplier payable, and this packet does not copy them.

**Recommendation, NOT APPROVED.** The correction is rejected when the new supplier total is below the effective payments applied to that payable. The command writes no correction, no payable adjustment, and no movement. It does not create a supplier advance and it does not reduce or delete a payment. The blocked operation is that correction. Reducing the payments first is also blocked until the payment-correction choice below is approved. A tax-only correction stays allowed, because the payable does not change (A-PUR-26).

### A mistaken supplier payment

A-FIN-08 keeps the original posting and links a reversal or replacement to it. The correction does not itself hand money back. M3a implements that shape for an immediate transfer only. There is no supplier-payment correction. A supplier refund (A-FIN-13) is a later incoming movement for money the supplier returned. It is the wrong record for a payment that was entered against the wrong payable or the wrong account.

**Recommendation, NOT APPROVED.** The first checkpoint has no payment-correction command. A mistaken payment stays posted, with its outgoing movement and its application. The blocked operation is voiding or replacing that payment. The later candidate, if the owner wants one, is an append-only void or replacement on the A-FIN-08 pattern. That later command is not a supplier refund and not a customer refund.

### Who may pay

No current permission records a supplier payment. Viewing a purchase, recording a purchase, allocating cost, viewing an account, and transferring money do not grant one.

**Recommendation, NOT APPROVED.** Add one delegable payment permission. Catalog synchronization grants it to the Director role only and does not grant it to any other employee. Q-25 stays open for every other grant. The command, the replay, and the recovery each require that permission together with `finance.view_accounts`. `finance.post_account_movements` stays out of the catalog. The blocked operation, until this permission exists, is every supplier payment.

These are already decided and are not asked again: one payable per purchase (A-PUR-09); cost is unchanged by payment (A-FIN-13); no application above the remaining payable (A-FIN-13, A-FIN-07); AMD only, with no conversion (P-44, A-PUR-29, Q-06 stays out); no overdraft setting (P-45); later balances are checked (P-46); permanent financial idempotency (A-PRC-12); Paid now rolls back as a whole (A-PUR-07); an unpaid supplier does not block production completion (A-FIN-13).

## 5. Acceptance matrix

The matrix is the bar for a later implementation. It is not a test run.

| Case | Required result |
|---|---|
| A partial payment against a 100,000 AMD purchase | Actual cost stays 100,000 AMD. The payable total stays 100,000 AMD. The applied amount rises by the payment, and the remainder stays owed. |
| Two payments, 30,000 AMD cash and 30,000 AMD bank, under the recommended Q-18 answer | 40,000 AMD remains owed. Cash has one outgoing 30,000 AMD movement. Bank has one outgoing 30,000 AMD movement. Cost stays 100,000 AMD. |
| Two concurrent payments that together exceed the remainder | The applied sum never exceeds the payable. The losing command writes no payment and no movement. |
| The account would go below 0, or any later balance would leave 0 through 9,999,999,999,999,999 | The command writes nothing (P-45, P-46). |
| The response is lost after the payment has committed | The original key returns that one payment and its one outgoing movement. A second payment is not created. A different payload returns 422 and writes nothing. |
| The caller can view the purchase, or can transfer money, and does not have the payment permission | 403. No payment and no movement. Replay and recovery enforce the same check. |
| Paid now fails after the purchase insert | No purchase, no payable, no payment, and no movement remain (A-PUR-07). |

### Lock order

The helper takes the whole plan before the first write, by module rank, then entity order, then id (`02` §5.4). Purchasing is rank 9. Finance is rank 10. Finance entity order is account 1, then obligation 3. Account locks use `FinanceAdvisoryLocks.Accounts`, ordered by advisory key and then account id. The payable lock is `FinanceAdvisoryLocks.Payable`.

A payment of an existing payable locks that one account, then the supplier obligation, before it reads the balance or the remainder. It then re-reads the account, takes the next posting sequence, and walks every later effective balance.

Today the purchase command locks the new purchase, flushes it, and only then locks the payable. Paid now has to take the whole plan before that flush: the purchase lock, then the funding account, then the supplier obligation. The writes stay purchase, payable, payment. The runner commits once.

Today a correction locks the purchase and its cost allocations, reads those allocations, and locks the payable only when the supplier total changes. A correction that compares the new supplier total with payments already applied has to hold that payable lock before the read. It does not lock an account unless a later, approved correction also moves money. Payment and correction then meet on the obligation lock. Deadlock and lock timeout stay a retryable 409, with the same key.

### Database protection the implementation would add

The current checks are not enough. A new migration would widen `finance_movements_purpose_ck` and `finance_movements_parent_ck` for one outgoing movement owned by one payment. The payment row would store the actor and the idempotency key, unique together. Exactly one movement would belong to that payment. The existing unique account sequence and the movement seal stay. The account seal stays.

A deferred constraint would reject an effective application sum above the payable and a negative application sum. `finance.reject_receivable_below_allocations` and the customer allocation trigger do not provide that check. The customer trigger must continue to reject a customer allocation on a supplier payable.

`EffectiveHistory` would count the new outgoing purpose. Leaving the purpose out of the walk would let the payment miss the floor and the ceiling.

## 6. Scope for one pre-implementation review

Review this packet at the commit that adds it. Do not implement M5 and do not treat a recommendation as approved.

Decide whether the packet is right about:

- the Q-18 comparison, including the 100,000 AMD purchase, the separate 30,000 AMD cash and 30,000 AMD bank payments, the 40,000 AMD remainder, and a bank failure that leaves the cash payment in place;
- the first checkpoint being one payment from one account, with Paid now kept as the later atomic purchase command already required by A-PUR-07;
- the correction below money already applied staying blocked, without using A-PRC-20;
- a mistaken payment staying posted in the first checkpoint, with a supplier refund kept out of that correction;
- the acceptance matrix, the lock order, and the database checks that do not exist yet.

The review does not cover supplier advances, supplier refunds, the settlement card, customer refunds in M6, or employee expense advances in M7.

# Correcting a recorded supplier payment

Status: **approved** 19 November 2026 from baseline `c3a94dd`. C2 through C6 are approved as written below. C1 is approved only with the amendment in A-FIN-30: posting, replay, and recovery require an active Director, `finance.view_accounts`, and existing purchase-read eligibility. `finance.record_supplier_payments` is neither sufficient nor required. The rule home is A-FIN-30 through A-FIN-35. This packet does not restate those rules. The correction does not make the ERP ready for operational use.

This packet is the append-only correction A-FIN-28 requires before operational use. It does not design supplier advances, supplier refunds, settlement cards, or other screens.

## Approved rules this packet does not reopen

- A posted correction keeps the original and links a reversal or replacement, with a reason. The correction does not start a real refund (A-FIN-08).
- One supplier payment names one existing AMD cash or bank account. Several payments may settle one payable. One command does not split across accounts (A-FIN-26).
- A purchase correction that would take the supplier total below the amount already applied is rejected and writes nothing. Equality is allowed when A-PUR-27 also passes. That rejection creates no supplier credit (A-FIN-27).
- M5a and Paid now record a payment already made. Until a correction exists, a mistaken payment stays posted. A supplier refund is incoming money linked to a credit or advance (A-FIN-13). It is not this correction (A-FIN-28).
- `finance.record_supplier_payments` records a payment. It does not grant `finance.view_accounts` or purchase-read (A-FIN-29). Recording authority is not correction authority.
- A payment does not change actual cost (A-FIN-13). Paid now commits the purchase, the payable, and the optional payment together, or it keeps none of them (A-PUR-07). The unpaid purchase fingerprint and the `purchase` / `purchase-with-payment` resource type stay as they are.

M3a (`finance.md` §16) is the pattern for a recording mistake: the original stays sealed, offset legs are audit only, and the economic history uses the current record once. Receipt correction uses the same split and a separate Director check (A-FIN-21). Those sections do not already authorize a supplier-payment correction.

## 1. No money left

A 100,000 AMD purchase was recorded with 60,000 AMD Paid now. The cash account had opened at 100,000 AMD. No recoverable tax was confirmed. The 60,000 AMD was a recording mistake: the cash did not leave.

| | Before a void | After the proposed void |
|---|---:|---:|
| Purchase | present | present, same purchase |
| Actual cost | 100,000 | 100,000 |
| Payable total | 100,000 | 100,000 |
| Applied | 60,000 | 0 |
| Remainder | 40,000 | 100,000 |
| Cash balance | 40,000 | 100,000 |

The original payment row, its application, and its outgoing movement stay readable and stop affecting the balance and the remainder. Replaying the original Paid now key returns that same purchase. The completed `purchase-with-payment` claim is not opened again, and the voided payment is not inserted a second time. A later `finance.record_supplier_payment` is a different command and a different key.

## 2. The entry says cash; the money left the bank

The same 100,000 AMD purchase and 60,000 AMD payment. Cash and bank each opened at 100,000 AMD. The payment was entered on cash. The money left the bank. The amount owed does not change.

| | Before replacement | After replacement |
|---|---:|---:|
| Payable total | 100,000 | 100,000 |
| Applied | 60,000 | 60,000 |
| Remainder | 40,000 | 40,000 |
| Actual cost | 100,000 | 100,000 |
| Cash balance | 40,000 | 100,000 |
| Bank balance | 100,000 | 40,000 |

Cash history loses that economic supplier payment. Bank history gains one outgoing supplier payment of 60,000 AMD. The chain still shows that the original entry named cash.

Backdated rejection. Bank opened at 80,000 AMD on 2026-10-01. The mistaken cash payment is dated 2026-10-15. On 2026-11-01 the bank already has a real outgoing of 50,000 AMD, so its balance is 30,000 AMD. Replacing the 60,000 AMD onto the bank on 2026-10-15 would leave the bank at 20,000 AMD that day and at −30,000 AMD after the 2026-11-01 outgoing. The command is rejected. The cash payment stays fully effective: applied 60,000 AMD, remainder 40,000 AMD, cash 40,000 AMD, bank 30,000 AMD. No correction row is stored.

## 3. The wrong purchase was selected

Two purchases from the same supplier, each with a 100,000 AMD payable. A 60,000 AMD payment was applied to purchase A. Purchase A then shows 40,000 AMD remaining. Purchase B shows 100,000 AMD remaining. The cash balance is 60,000 AMD lower.

That is a bookkeeping error when the money was sent to that supplier and only the payable was wrong. It is a different event when the money was sent to another supplier. The account did lose the money. Voiding the payment would show the cash as returned. A supplier refund, if the other supplier later sends money back, is an incoming movement (A-FIN-13), not this command (A-FIN-08, A-FIN-28).

**Recommendation.** The first correction checkpoint does not change the target payable. A same-supplier move from purchase A to purchase B stays blocked, and a different-supplier target stays blocked. The blocked operation is the correction. The payment, the application, the outgoing movement, both remainders, and the cash balance stay as they are. Putting both cases in one command would let a real payment to the wrong supplier be rewritten as a bookkeeping move.

## Recommendations for the open choices

Each line is one recommendation. None is approved by this file.

| ID | Choice | Recommendation |
|---|---|---|
| C1 | Who may correct | An active Director, plus `finance.view_accounts`, rechecked on the command, on replay, and on recovery. `finance.record_supplier_payments` does not correct. Purchase-recording authority does not correct. |
| C2 | Which facts may change | Void the current payment, or replace its account, amount, and business date. The purchase, the supplier, the payable, the currency, and the actual cost stay. The replacement is one existing AMD account and a positive whole AMD amount. After the current effect is removed, that amount cannot exceed the payable. |
| C3 | Dates and posting order | The offset uses the target payment's business date and is not an economic entry. The replacement date is entered, is not defaulted, is not after company today, and is not before the replacement account opened. Economic order is business date, then economic sequence. The same account and the same date keep the original movement's economic sequence. A different account or date takes a new sequence and sorts after postings already on that date. The offset is stored before the replacement leg. The walk reads the resulting effective history once. |
| C4 | Reason and confirmation | A reason of 1 to 500 characters is required. The confirmation starts unchecked: "This corrects a recording mistake. It does not mean the money moved again." The sentence, the actor, and the time are stored. A missing or false confirmation is rejected. |
| C5 | An already corrected payment | Only the current tip can be corrected, and only once. A void ends the chain. A replacement can be corrected while it is the tip. A second key for the same tip writes nothing. The original payment does not become effective again. |

C2 is also the answer to example 3: changing the payable is not in this checkpoint.

## What an implementation has to preserve

M5a stores one payment, one application, and one outgoing `supplier_payment` movement. Unique indexes enforce one application and one movement per payment. A deferred check requires those three rows to agree on parent, payable, amount, currency, account, business date, and outgoing direction. `EffectiveHistory` treats that single outgoing movement as the economic entry and rejects a mismatch. Paid now and a later payment both use that writer. Paid now does not get a second payment shape. The purchase command's completed claim stays `purchase` or `purchase-with-payment`.

A correction appends a new sealed record. It does not update or delete the payment, the application, or the original movement, and it does not add a second `supplier_payment` child. The offset and any replacement leg use a correction parent. Balances and the payable remainder read the effective set once:

- no correction: the original outgoing movement and its application;
- a current replacement: the replacement outgoing movement and the replacement amount, on the same payable;
- a void: neither.

The original outgoing movement and the offset are not both added. A void is not shown as money coming back. The database sum of applications has to use that same effective set. Otherwise a voided application would still fill the payable and block a later real payment, or a purchase-total reduction would see money that the balance no longer counts.

Lock order stays module rank, then entity order, then id. Finance is rank 10. Account is entity 1. The supplier obligation is entity 3. The command locks every account that loses an economic entry and every account that gains one, through `FinanceAdvisoryLocks.Accounts`, and then `FinanceAdvisoryLocks.Payable` for that purchase. It does not lock the purchase, and it does not lock a second payable. A purchase-total correction locks the purchase first and the same payable later, without an account lock. The two commands meet on the payable. After the locks, the command rereads the tip, the chain, the accounts, and the effective applied amount. A target that is no longer the tip is rejected.

The existing obligation trigger serializes a new application and a supplier-total adjustment. A correction bumps that same `payment_epoch` under the payable lock. A replacement amount above the payable, once this payment's current effect is excluded, is rejected. A purchase correction below the resulting effective applied amount is still rejected by A-FIN-27 and writes nothing. Either race leaves the loser's command with no correction, no leg, and no completed claim. A rejected backdated replacement leaves the original payment fully effective.

The correction is its own financial command and its own idempotency key. The fingerprint includes the target, the action, the replacement account, amount, and date, the reason, and the confirmation. The same actor, command, key, and payload return that one correction. A changed payload returns 422 and writes nothing. Recovery rechecks C1 and rebuilds the correction from the committed rows. Two keys aimed at the same tip cannot both commit: the command checks under the locks, and one unique target index is the backstop. The loser writes nothing.

A fault before commit leaves no correction and no completed claim. The original Paid now or M5a claim is a different key and stays completed.

## Acceptance matrix

| Case | Result |
|---|---|
| Void the mistaken 60,000 AMD Paid now payment | Purchase remains. Cost 100,000. Payable 100,000. Applied 0. Remainder 100,000. Cash returns to its opening 100,000. |
| Replay the original Paid now key | The same purchase. No second payment. |
| Replace cash with bank for 60,000 AMD when the bank can bear it | Owed amount unchanged. Cash loses the economic entry. Bank gains one outgoing entry. |
| Backdated bank replacement that makes a later bank balance negative | Rejected. Original cash payment stays fully effective. |
| Change the payable, same supplier or another supplier | Rejected. Both purchases and the cash balance stay unchanged. |
| Replacement above the payable, or a supplier total below the effective applied amount | Rejected. No correction row. |
| Same correction key and payload; a changed payload; two keys for one tip | One correction; 422 and no write; the loser writes nothing. |
| Caller holds only `finance.record_supplier_payments` | 403 on the command, on replay, and on recovery. |
| Lost correction response | The original key recovers one correction. A supplier refund is not created. |

## Decision table

Reply with the decision ids to approve, or with the id and the change. Unmarked rows stay proposals. Approving a row does not implement it.

| ID | Decision to approve |
|---|---|
| C1 | Approved only as amended by A-FIN-30. An active Director, `finance.view_accounts`, and purchase-read eligibility. The payment grant is neither sufficient nor required. |
| C2 | Void, or replace account, amount, and date on the same payable. |
| C3 | Offset on the original date, not as an economic entry. Replacement date is explicit. Same economic slot only when the account and the date are unchanged. |
| C4 | Reason of 1 to 500 characters and the unchecked recording-mistake sentence. |
| C5 | Correct only the current tip, once. A void ends the chain. |
| C6 | Do not change the target payable in this checkpoint. A wrong supplier is not voided or moved. A same-supplier mis-application is not moved either. |

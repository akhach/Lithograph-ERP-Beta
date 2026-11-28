# Correcting a recorded customer-refund payout

Status: **proposed, NOT APPROVED** — 28 November 2026, from baseline `9df5852`. This packet does not implement a correction, does not assign a rule id, and does not reopen the payout form. A-FIN-53 remains the rule for recording an authorized payout. A payout correction and money the customer sends back later stay open in Q-10. This packet does not make the ERP ready for operational use (A-FIN-28). M7 is not in scope.

## Approved rules this packet uses

These rules already apply. This packet does not restate them as new rules and does not change them.

- A posted correction keeps the original and links a reversal or replacement, with a reason. The correction does not start a real movement of money that has not already happened. Drafts do not affect posted balances (A-FIN-08).
- A refund cannot exceed the eligible approved amount. A partial refund is allowed (A-FIN-11).
- Cancel work is unchanged. One explicit Director decision seals the retained charge and any refund due. The work stays Cancelled. Committed receipt money stays committed to that refund and cannot be reused or moved to another customer. A child is not an owner (A-FIN-48 through A-FIN-52).
- `finance.record_customer_refunds` records money already paid back against one sealed decision. It does not authorize the refund, change the amount due, rewrite the decision, release the receipt commitment, create customer credit, or reopen the work. The amount cannot exceed the remaining authorization backed by the committed receipts. PostgreSQL enforces that limit as well as the command. The payout, its outgoing movement, and the permanent idempotency result commit together. While an authorized amount remains unpaid, the cancellation is not financially closed. Account history shows the date, the outgoing amount, and “Customer refund”, and does not name the customer or the work. A payout correction is not A-FIN-53 (A-FIN-53, A-FIN-50).
- Retry protection and the remaining-amount check are server-side (A-FIN-07).
- Customer amounts require `finance.view_customer_money`. An account viewer may see a movement amount, its date, and a generic label. Account visibility does not reveal customer financial detail, and customer-money visibility does not reveal account names or balances (A-FIN-20).
- The supplier-payment correction is the existing workflow for a recording mistake: an active Director plus the visibility the command needs; void or replace the current tip’s account, amount, and date; the offset is not an economic entry; a reason and an unchecked confirmation are stored; the target stays; replaying the original payment key does not recreate a voided payment (A-FIN-30 through A-FIN-35). The supplier-refund correction uses that same shape on the current refund and is not a new incoming refund (A-FIN-43). Those rules govern supplier payments and supplier refunds. They do not already authorize a customer-refund payout correction. Where this packet recommends the same shape, the recommendation is **NOT APPROVED**.

## One baseline

150,000 AMD was received and remains the receipt. The Director retained 50,000 AMD. The sealed decision authorizes 100,000 AMD and commits that 100,000 AMD on the receipt. One payout of 50,000 AMD has been recorded from Desk cash on 2026-10-16. Desk cash is 30,000 AMD. City bank is 150,000 AMD. Paid is 50,000 AMD. Still to refund is 50,000 AMD. The work is Cancelled. Settlement is `unavailable`. The unpaid sentence is absent.

Every correction case below starts from that baseline unless the case says the second 50,000 AMD has also been recorded. In every correction case the original payout row stays, the sealed decision stays, the 100,000 AMD receipt commitment stays, the retained charge stays 50,000 AMD, and the work stays Cancelled.

## The recorded payout never happened

The 50,000 AMD cash payout was a recording mistake. No money left Desk cash.

| | Before the proposed void | After the proposed void |
|---|---:|---:|
| Authorized | 100,000 | 100,000 |
| Paid | 50,000 | 0 |
| Still to refund | 50,000 | 100,000 |
| Desk cash | 30,000 | 80,000 |
| City bank | 150,000 | 150,000 |
| Receipt commitment | 100,000 | 100,000 |
| Retained charge | 50,000 | 50,000 |
| Work | Cancelled | Cancelled |

The original payout and its outgoing movement stay readable and stop affecting the balance and the amount paid. Cash history no longer counts that 50,000 AMD as an economic customer refund. The void is not shown as money coming back in. Settlement stays `unavailable` because the authorization is unpaid (A-FIN-50). With no payout left in effect, the existing unpaid sentence applies again: it is shown when nothing has been paid.

## Only 40,000 AMD left cash

The payout was recorded as 50,000 AMD. Only 40,000 AMD left Desk cash.

| | Before the proposed replacement | After the proposed replacement |
|---|---:|---:|
| Authorized | 100,000 | 100,000 |
| Paid | 50,000 | 40,000 |
| Still to refund | 50,000 | 60,000 |
| Desk cash | 30,000 | 40,000 |
| City bank | 150,000 | 150,000 |
| Receipt commitment | 100,000 | 100,000 |
| Work | Cancelled | Cancelled |

The original 50,000 AMD payout stays stored. The effective payout is 40,000 AMD on Desk cash. The unpaid sentence stays absent because a payout remains in effect (A-FIN-53).

## The bank paid the 50,000 AMD

The amount was right. The account was wrong. City bank paid the 50,000 AMD. Desk cash did not.

| | Before the proposed replacement | After the proposed replacement |
|---|---:|---:|
| Paid | 50,000 | 50,000 |
| Still to refund | 50,000 | 50,000 |
| Desk cash | 30,000 | 80,000 |
| City bank | 150,000 | 100,000 |
| Receipt commitment | 100,000 | 100,000 |
| Work | Cancelled | Cancelled |

Cash history loses that economic customer refund. Bank history gains one outgoing “Customer refund” of 50,000 AMD and still does not name the customer or the work (A-FIN-53). The stored chain still shows that the original entry named Desk cash. Paid and still to refund do not change, because the effective amount is still 50,000 AMD.

A replacement that would put an account below zero on the replacement date, or on a later posting, is rejected by the historical-balance rule A-FIN-53 already applies to a payout. The rejection writes nothing. The original cash payout stays fully effective: paid 50,000 AMD, still to refund 50,000 AMD, Desk cash 30,000 AMD, City bank 150,000 AMD.

## The customer later returned 10,000 AMD

The customer did receive 50,000 AMD. Later, the customer returned 10,000 AMD. That is a new receipt of money. It is not a void of the payout, and it is not a replacement of 50,000 AMD with 40,000 AMD.

A void would say the 50,000 AMD never left. A replacement of 40,000 AMD would say only 40,000 AMD was paid back. Either result would erase a payment that happened. A-FIN-08 keeps that original and says a correction does not start a real movement of money. The same boundary is already drawn for a supplier: money later sent back is an incoming movement, and the payment correction does not do that work (A-FIN-13, A-FIN-28, A-FIN-35, A-FIN-43).

Treatment of this new customer receipt stays open in Q-10. This packet does not choose an account, a date, an allocation, or a link to the payout.

## A full payout, then a correction, leaves the work Cancelled

Continue the baseline by recording the other 50,000 AMD from City bank, which A-FIN-53 already allows. Paid becomes 100,000 AMD. Still to refund becomes 0 AMD. Desk cash stays 30,000 AMD. City bank becomes 100,000 AMD. The receipt commitment stays 100,000 AMD. Settlement becomes `settled`. The work stays Cancelled.

Void the bank payout, the payout that completed the authorization. The cash payout stays in effect.

| | After both payouts | After the proposed void of the bank payout |
|---|---:|---:|
| Paid | 100,000 | 50,000 |
| Still to refund | 0 | 50,000 |
| Desk cash | 30,000 | 30,000 |
| City bank | 100,000 | 150,000 |
| Settlement | settled | unavailable |
| Work | Cancelled | Cancelled |

The unpaid remainder is open again because an authorized amount is unpaid (A-FIN-50, A-FIN-53). The work is not reopened (A-FIN-48, A-FIN-53). The sealed decision, the retained charge, and the receipt commitment stay. The same reopening of the unpaid remainder follows a replacement that lowers an effective payout after the authorization had been fully paid. The work still stays Cancelled.

## Why the original payout key must not recreate a voided payment

The original payout, its outgoing movement, and its idempotency result committed together (A-FIN-53). The payout row is sealed: it is not updated or deleted. A void appends a correction. It does not remove that completed result (A-FIN-08).

Replaying the original key is the retry of that completed command (A-FIN-07). The retry returns the original payout. It does not insert another payout row. A second insert would make the voided payment effective again and would spend the authorization a second time. The supplier-payment correction already draws this line: replaying the original payment key returns the original record and does not recreate the voided payment (A-FIN-35).

A later genuine payout, after the void has restored the amount still to refund, is a different command and a different key. It is limited by the authorization that remains (A-FIN-11, A-FIN-53).

## Where paid is the sum of original payout rows

These reads add every `customer_refunds.amount` for the decision. A voided or replaced row still counts. Once a correction exists, each of them has to count the effective payout once. Counting the original row as well as its replacement would exceed the authorization or leave a voided payout blocking the remainder. Omitting the effective amount would show money that the account history no longer holds.

| Where | What it adds today |
|---|---|
| `finance.reject_customer_refund_capacity` | `SUM(amount)` of `finance.customer_refunds` for the decision, after the authorization epoch is incremented. This is the database cap. |
| Recorder figures | `CustomerRefundAdministration.FiguresAsync` sums the same rows. The order and project recorder reads, and the payout response, use that paid amount and the remaining amount. |
| Director decision read | `CancellationDecisionAdministration.ReadOwnerAsync` sums the same rows for the amount paid back, the amount still to refund, and whether the unpaid sentence is shown. |
| Settlement | `CustomerSettlement.ForReceivables` sums the same rows. `refund due − paid > 0` keeps settlement `unavailable`. |
| Account history | `FinanceLedger.CustomerRefundsAsync` loads each customer-refund row that owns a movement and the balance walk treats that row as one economic outgoing. The same snapshot is used by the other account commands when they check historical balance. |

Effective paid, once a correction exists:

- no correction: the original outgoing amount;
- a current replacement: the replacement amount, on the replacement account and date;
- a void: nothing.

The original outgoing movement and its offset are not both economic entries. A void is not an incoming receipt. The database cap has to use this same effective total. Otherwise a voided payout still fills the authorization, and a later real payout is rejected, or a replacement is added on top of the original and the cap no longer matches A-FIN-11.

The receipt-commitment sum is a different sum. It adds the refund-commitment allocations for the decision’s obligation, actor, and idempotency key. A payout correction does not change that sum (A-FIN-51, A-FIN-53).

## Acceptance that follows from the rules already approved

These cases do not add a business rule. They say what A-FIN-07, A-FIN-08, A-FIN-11, and A-FIN-53 require when a correction is possible.

| Case | Result |
|---|---|
| A correction and a new payout from another account overlap on one authorization | The effective paid amount cannot exceed the committed authorization. At most one command that would pass that limit commits. The loser writes nothing. The sealed decision and the receipt commitment stay. |
| The correction response is lost | The original correction key recovers that one correction. It does not insert a second correction, and it does not record money the customer sends back later. |
| The correction is rejected | The ledger is unchanged. The original payout stays fully effective. No correction row, no offset, and no replacement movement are stored. |
| Replay the original payout key after a void | The original payout is returned. A second payout is not inserted. |
| The caller cannot view the account, the customer money, or the work | The denial discloses no amounts, no customer, and no account (A-FIN-20, A-FIN-53). |

A rejected historical balance and a rejected amount above the authorization are the same kind of rejection: nothing is written, and the original payout stays the economic entry.

## Owner decisions — NOT APPROVED

Each recommendation follows the supplier-payment correction where that shape fits a customer payout. Approving a row is a later decision. This file does not approve it. No rule id is assigned.

| Choice | Recommendation | Status |
|---|---|---|
| Who may correct, and which visibility is required | An active Director, plus `finance.view_accounts`, `finance.view_customer_money`, and `work.view_work`, rechecked on the command, on replay, and on recovery. `finance.record_customer_refunds` is neither sufficient nor required. No new permission is added. The record permission does not become correction authority, matching A-FIN-30 and A-FIN-43. Both view permissions are required because the correction changes an account history and the customer’s paid and remaining figures, which A-FIN-20 keeps separate. | **NOT APPROVED** |
| Whether only the current effective payout may be voided or replaced | Only the current tip of that payout, and only once. A void ends that chain and does not revive the original payout. A replacement can be corrected while it is the tip. A second key for the same tip writes nothing. Another payout against the same decision is its own chain. Correcting the bank payout does not void the cash payout. | **NOT APPROVED** |
| Which fields may change | Void the current payout, or replace its account, its amount, and its business date. The replacement is one existing AMD cash or bank account and one positive whole AMD amount. The customer and the decision stay. The currency stays AMD. The command does not retarget the payout to other work, including other work of the same customer. A silent retarget would move money the receipt commitment holds for this decision (A-FIN-51, A-FIN-52). | **NOT APPROVED** |
| Reason and confirmation | The reason is 1 to 500 characters. Confirmation starts unchecked. The stored sentence is “This corrects a recording mistake. It does not mean the money moved again.” The command stores that sentence, the actor, and the time. A missing or false confirmation is rejected. This is the A-FIN-33 sentence. A-FIN-08 already requires a reason; the length and the sentence are not yet approved for this command. | **NOT APPROVED** |
| A corrected history or the authorization cap would be breached | The command is rejected and writes nothing. The original payout stays fully effective. The historical-balance rule is the rule A-FIN-53 already applies to a payout. The cap is A-FIN-11 and A-FIN-53, applied to effective payouts after the current effect is removed. A partial replacement that still fits is allowed because a partial refund is already allowed. | Already required |

Money the customer sends back later is not a row in this table. Its treatment stays open.

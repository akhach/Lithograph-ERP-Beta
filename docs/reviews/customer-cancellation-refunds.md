# Customer cancellation and refunds

Status: **decision checkpoint approved**. Baseline `e1fccaf`. Choices 1 through 5 are approved for that checkpoint only, as A-FIN-48 through A-FIN-52. The register is the home of those rules. Recording an authorized payout is A-FIN-53. A payout correction, money the customer sends back later, and the payout-entry form are not this packet. This packet adds no permission. The later payout checkpoint adds `finance.record_customer_refunds`. It does not start M7 and does not authorize operational use (A-FIN-28). Where this packet conflicts with an approved rule, the rule wins. The finish part of Q-10 stays A-CMP-08 and is not reopened.

Q-10 still asks what charge is kept when work is cancelled, what happens to the receivable, and who authorizes a refund. Until that is answered, A-PRC-14 applies. Scenario F in `docs/beta-blueprint/05_IMPLEMENTATION_AND_ACCEPTANCE.md` is the acceptance picture already named by the plan: cancel a paid order, authorize a 100,000 AMD refund, record a 50,000 AMD refund, and leave 50,000 AMD still to refund while the order stays cancelled. A-FIN-11 already says a refund cannot exceed the eligible approved amount or the remaining refundable receipts, and that a partial refund is allowed. This packet uses one larger case so the retained charge is visible as well.

## What happens today

Cancelling work and deciding the money are separate. The decision checkpoint is A-FIN-48 through A-FIN-52. Paying the refund does not exist yet.

`work.cancel_work` is delegable. Catalog synchronization does not reserve it for the Director. The permission text says the action cancels a project or an order, keeps the reason, and does not record a refund. The command stores the cancellation time and the reason and removes the work from active production. Derived status becomes Cancelled, and that result wins over settlement (`WorkRules.For`). A cancelled order cannot be dragged on the dashboard (A-ORD-21).

If the cancelled record is a standalone order or a project and it already has a customer receivable, the same command marks cancellation treatment `pending` and stores the time (A-PRC-14). The agreed price, the receivable adjustments, and the receipt allocations stay as they are. Nothing is written down. No refund is authorized. No account movement is posted. If there is no receivable, the finance step does nothing. If treatment is already pending, it stays pending.

A project child has no agreed customer price and no customer receivable (A-PRC-19). Cancelling that child does not mark a receivable pending and does not change the project price or the project receivable. A-CMP-08 still decides when the project may be finished. This packet does not change that finish rule.

While treatment is pending, a new receipt allocation to that receivable is rejected. The receipt may remain unapplied for that customer (A-FIN-22). A receipt replacement that would place a positive allocation on that receivable is rejected (A-FIN-24). An agreed-price command on a cancelled order or a cancelled project is rejected: a cancelled order cannot be priced, and a cancelled project cannot be priced. The M4d price reduction, which turns an excess into unapplied credit, therefore cannot run after cancellation.

Settlement is derived from that receivable. Remaining above zero is `outstanding`, including while treatment is pending. Remaining zero with treatment `none` is `settled`. Remaining zero while treatment is pending stays `unavailable` (A-SET-02). Zero remaining does not mean the cancellation is financially closed. Refund due is not implemented. A project child stays `not_applicable`.

A customer receipt is an incoming movement. Allocating it, or releasing an allocation, does not move account money. Money released by a confirmed price reduction is unapplied credit for the same customer (A-PRC-20, A-FIN-19). The price form says that excess remains unapplied credit and that no refund is recorded. That credit can later be allocated to another eligible receivable of the same customer. It is not a refund obligation. M4 does not create both.

`finance.record_customer_receipts` and `finance.allocate_customer_receipts` are delegable. Catalog synchronization grants each to the Director role only. Neither permission authorizes a refund or a write-down. `sales.agree_price` is not delegable: only the Director role can hold it, and an active Director is required to agree a price. `finance.record_supplier_refunds` records money a supplier returned against a supplier advance. Its permission text says it does not refund a customer. `finance.view_customer_money` shows who paid and that a receipt is unapplied. `finance.view_accounts` shows account names and balances. Neither records a payout.

## Three events

These are different acts. Doing one does not do the next.

1. **Cancelling the work.** Production leaves the active list. The reason is kept. The order or project stays Cancelled. Customer money does not move, and a refund is not authorized.
2. **Deciding the financial treatment.** Someone chooses the amount the company keeps and, when the customer has paid more than that amount, the refund that is authorized. This decision writes no account movement. It does not mean the money has been paid back.
3. **Recording a refund that was actually paid.** Someone records an outgoing movement for money that has already left an account. The movement cannot exceed the authorization still unpaid. A lost response must not post that movement twice.

Cancellation and refund authorization do not themselves move account money.

## One worked case

The decision rows below are the approved example for A-FIN-50. The payout row is not approved and is not implemented.

A standalone order is priced at 150,000 AMD. One or more receipts allocated to that order total 150,000 AMD. Production has started. The order is then cancelled. As an example only, the Director keeps a 50,000 AMD cancellation charge and authorizes a 100,000 AMD refund. Later, 50,000 AMD of that refund is actually paid from an account. The order remains Cancelled, and 50,000 AMD is still to refund.

| Step | Customer receivable | Receipt money committed to the refund | Refund still owed | Account movement | Work status |
|---|---:|---:|---:|---|---|
| Priced and paid, production started | 150,000 AMD | 0 AMD | 0 AMD | The receipt or receipts are already incoming. No refund movement. | The stored production state. Derived status is not Cancelled. Settlement is `settled`. |
| Work is cancelled | 150,000 AMD | 0 AMD | 0 AMD | No new movement. | Cancelled. Treatment is pending. Settlement is `unavailable` because nothing remains on the receivable and the treatment is not decided (A-SET-02). |
| Director decides: keep 50,000 AMD, authorize 100,000 AMD | 50,000 AMD, covered by 50,000 AMD that stays allocated to this order | 100,000 AMD | 100,000 AMD | No new movement. | Cancelled. |
| 50,000 AMD is actually refunded | 50,000 AMD, still covered | 100,000 AMD stays committed. 50,000 AMD of it has been paid out. | 50,000 AMD | One outgoing movement of 50,000 AMD. | Cancelled. |

The final row is the state scenario F asks to be able to show: 50,000 AMD still to refund, and the order still Cancelled. The 50,000 AMD retained charge is not money the customer is owed. The 50,000 AMD still to refund is not a new customer debt and not money the customer may reuse on other work.

The same 100,000 AMD is kept out of reusable customer credit by the decision itself. The release that commits those receipts to the refund does not increase the receipt’s unapplied remainder. Unapplied credit is what A-PRC-20 creates, and that credit can be allocated to other work. A refund commitment cannot. After the decision, those 100,000 AMD are not allocated to the retained charge, not unapplied, and not available to another order or project. Paying 50,000 AMD out records the movement against that commitment. It does not return the unpaid 50,000 AMD to unapplied credit. The 50,000 AMD that remains allocated to the cancellation charge is not part of the refund.

The decision checkpoint covers the third row. The payout row is not implemented. The 100,000 AMD commitment is not unapplied credit.

## Decisions

Choices 1 through 3, and the decision half of choices 4 and 5, are approved as A-FIN-48 through A-FIN-52. Recording a payout, correcting a payout, and money the customer sends back later are not approved.

| Choice | Recommendation | Practical consequence |
|---|---|---|
| Can cancellation leave the financial treatment pending? How are records that are already pending resolved? | **Approved (A-FIN-48).** Yes. Cancelling still only marks treatment pending (A-PRC-14). A later explicit decision resolves one receivable. Records that are already pending stay pending until that decision is recorded for that order or project. No migration, startup job, or read changes them. | Staff can cancel during production without inventing a charge. An old pending cancellation does not silently become a write-down, a credit, or a refund. Settlement stays `unavailable` when nothing remains and the treatment is still pending (A-SET-02). |
| Who decides the retained charge or the write-down? What if the customer has paid less than that charge, exactly that charge, or more? | **Approved (A-FIN-49, A-FIN-50).** An active Director decides, in one command, the amount the company keeps. That amount is a whole AMD amount from 0 through the current receivable. It is not chosen by the person who cancelled the work. Paid less than the charge: the receivable becomes the charge, the unpaid difference stays ordinary customer debt, and the refund authorization is zero. Paid exactly the charge: the receivable is covered, the refund authorization is zero, and nothing is released. Paid more than the charge: the receivable becomes the charge, the excess still allocated to this receivable is committed to a refund, and that excess is the authorization. A charge of zero is the full write-down. The command rejects an authorization that is not exactly the excess, including an authorization when nothing was overpaid. | The 150,000 AMD example keeps 50,000 AMD and authorizes 100,000 AMD. A customer who had paid only 30,000 AMD against a 50,000 AMD charge would still owe 20,000 AMD and would not be authorized a refund. A customer who had paid 50,000 AMD against a 50,000 AMD charge would owe nothing and would not be authorized a refund. The price-reduction form stays closed on cancelled work, so this decision is not A-PRC-20 and does not create unapplied credit. |
| Which receipt amounts are eligible when several receipts paid one order or project? How is that different from other money of the same customer? | **Approved (A-FIN-50, A-FIN-51).** Only the net amount still allocated to this receivable is eligible. When several receipts make up that net, the commitment uses the newest posted allocation first and may take part of the last one (A-FIN-19). The plan is shown before the Director confirms. Unapplied money of the same customer is not eligible. An allocation to a different order or project is not eligible. A receipt is not eligible merely because the customer matches. | Two receipts that together allocated 150,000 AMD to this order can fund the 100,000 AMD commitment. A separate unapplied 100,000 AMD belonging to the same customer stays unapplied and cannot be refunded through this decision. The committed 100,000 AMD cannot also be allocated to other work. |
| Who may authorize a refund, and who may record the actual payout? | **Decision half approved (A-FIN-49, A-FIN-51).** Authorization is the Director decision above. Recording the payout is not approved. `work.cancel_work` does not authorize it. `sales.agree_price` does not authorize it and cannot be used after cancellation. `finance.record_customer_receipts` and `finance.allocate_customer_receipts` do not authorize it and do not record the payout. `finance.view_customer_money` and `finance.view_accounts` do not either. `finance.record_supplier_refunds` does not refund a customer. Recording the payout is a separate later action. No existing permission grants it. This packet adds none. | The person who cancelled the work, the person who records receipts, and the person who allocates receipts cannot create the 100,000 AMD authorization unless that person is also an active Director using the decision command. Recording the later 50,000 AMD payout needs its own permission, decided before that checkpoint and not granted now. |
| How should a standalone order, a project, and a project child differ? What is a payout recorded incorrectly, and what is money the customer sends back later? | **Owner half approved (A-FIN-52).** A standalone order and a project each decide their own receivable. A payout correction and later customer money are not approved. A project child has no customer receivable. Cancelling a child does not authorize a refund and does not change the project price, the project receivable, or A-CMP-08. A payout recorded incorrectly is a correction of that payout: the original stays sealed, the outgoing effect is removed or replaced, and the refund still owed returns to the amount the authorization supports. The work stays Cancelled. Money the customer sends back later is a new incoming receipt. It is not a void of the payout and it does not, by itself, reduce the refund still owed or become unapplied credit that can be used while the refund is also still owed. | The worked case is a standalone order. The same numbers on a cancelled project use the project receivable and the receipts allocated to that project, once. Cancelling one child of a live project changes no customer figure. A mistaken 50,000 AMD payout can be voided without pretending the customer paid 50,000 AMD in. A later 50,000 AMD payment from the customer is a new receipt and needs its own explicit treatment. |

## Checkpoints

These are the smallest steps that can be tested on their own. The decision checkpoint is implemented for synthetic testing. The payout checkpoint is not assigned.

1. **Decision only.** Implemented for synthetic testing (A-FIN-48 through A-FIN-52). One command resolves one pending receivable. It sets the retained charge and, only for the excess still allocated to that receivable, the refund authorization. It writes no account movement. It does not change derived status away from Cancelled. Existing pending rows are unchanged until the command is used on them. This checkpoint can be accepted without a payout screen.
2. **One actual payout.** One outgoing movement against one existing authorization, for a whole AMD amount that does not exceed the refund still owed. Partial payouts are allowed (A-FIN-11). The receipt commitment does not become unapplied credit. This checkpoint can be accepted without a correction command and without a way to apply a later customer payment to the refund.

A correction of a mistaken payout, and any explicit treatment of money the customer sends back later, are later checkpoints. They are not required to prove the first payout.

Proofs for those two checkpoints:

- Two partial payouts cannot exceed one authorization. After 50,000 AMD of a 100,000 AMD authorization has been paid, another 50,000 AMD can be paid and leaves nothing still owed. Another 50,001 AMD, or a single 100,001 AMD payout, writes nothing and leaves the refund still owed unchanged.
- A receipt cannot be reused and refunded. The 100,000 AMD committed in the example cannot be allocated to other work and cannot be released as A-PRC-20 credit. The 50,000 AMD left on the cancellation charge cannot be refunded as well.
- A lost response cannot pay twice. The same payout request and the same idempotency key recover the one movement. A second POST does not create a second outgoing movement or reduce the refund still owed twice.
- Insufficient account funds leave the refund due unchanged. If the account cannot cover the outgoing amount, the command writes nothing. The authorization, the receipt commitment, and the refund still owed stay as they were. This does not decide the open overdraft question. It refuses the payout.

## What has to be settled before any money is written

The payout checkpoint cannot be built until these choices are accepted, because the movement needs an authorization and a source of funds that are already defined:

- Cancellation may leave treatment pending, and rows that are already pending are not rewritten in the background.
- The retained charge, the three payment comparisons, and the rule that the authorization is only the excess still allocated to this receivable.
- Which receipt amounts are eligible, including the exclusion of unrelated unapplied money.
- That the committed amount is not unapplied credit.
- That a standalone order and a project are the only customer owners, and a child is not.
- That an active Director makes the decision, and that no current permission records the payout.

Who holds the future payout permission has to be chosen before that checkpoint is implemented. It does not have to be granted in this packet. Whether a mistaken payout is corrected, and how money the customer returns later is applied, can wait until after the first payout checkpoint.

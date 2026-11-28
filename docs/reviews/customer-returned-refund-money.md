# Money a customer sends back after a refund

Status: **beta scope recorded** — 28 November 2026. The dedicated linked-return workflow is deferred. The original payout stays. During that deferral the return is not classified as reusable credit and the refund due is not increased. A payment explicitly made toward a different job remains an ordinary receipt for that job, and customer identity alone does not link it to a refund. The later choice between credit and additional refund due, partial versus full payout treatment, and who may classify or record a linked return stay **NOT APPROVED**. No rule id is assigned. Q-10 is not fully resolved. This packet does not reopen the payout correction in `docs/reviews/customer-refund-payout-corrections.md`. It does not make the ERP ready for operational use (A-FIN-28). M7 is not started.

## Approved rules this packet uses

These rules already apply. This packet does not restate them and does not change them.

- A posted correction keeps the original. A correction does not start a real movement of money that has not already happened (A-FIN-08).
- Unassigned client money stays explicitly unapplied. A payment may be allocated only to obligations of the same client (A-FIN-09).
- A refund cannot exceed the approved amount. A partial refund is allowed (A-FIN-11).
- Supplier money later sent back is an incoming movement linked to that supplier credit. That rule does not decide a customer (A-FIN-13).
- A confirmed price reduction can leave unapplied credit for the same customer. That credit is not a refund due, and it writes no movement (A-PRC-20, A-FIN-19).
- A new receipt can stay unapplied. A cancellation-pending receivable accepts no new allocation (A-FIN-22). Recording a receipt and allocating one are separate permissions (A-FIN-21).
- Cancel work is unchanged. One Director decision seals the retained charge and any refund due. Committed receipt money stays committed and is not reusable credit. The work stays Cancelled. A child is not an owner (A-FIN-48 through A-FIN-52).
- An authorized payout records money already paid back. It posts one outgoing movement, does not create customer credit, and does not reopen the work. While an authorized amount remains unpaid, the cancellation is not financially closed (A-FIN-53, A-FIN-50).
- A payout correction voids or replaces a recording mistake. It is not money the customer later sends back (A-FIN-54 through A-FIN-57).

## One example

100,000 AMD is authorized. 50,000 AMD was actually paid from Desk cash. On a later date, 10,000 AMD is actually received into City bank.

The starting accounts follow the approved partial payout: Desk cash was opened at 80,000 AMD, so the 50,000 AMD outgoing leaves Desk cash at 30,000 AMD. City bank still holds the original 150,000 AMD receipt. The sealed decision, the 100,000 AMD receipt commitment, and the Cancelled work stay. The original 50,000 AMD outgoing stays in every option below. A void or a replacement that would show only 40,000 AMD paid is the completed correction workflow, and it would deny a payment that happened.

Two facts can look the same in the bank:

- The customer explicitly returns 10,000 AMD of that refund.
- The same customer pays 10,000 AMD toward a different job.

The customer’s identity does not choose between them. A receipt for that customer is not a link to the payout.

## What staff can and cannot do today

The existing receipt screen can record 10,000 AMD into City bank for that customer. The incoming movement raises City bank by 10,000 AMD. Desk cash stays 30,000 AMD. The 50,000 AMD outgoing stays. The amount paid back stays 50,000 AMD, and the amount still to refund stays 50,000 AMD, because a receipt is not a payout and is not a payout correction.

If that receipt is allocated to the other job, it pays that job. It is not a return of the refund, and it is not unapplied credit once allocated.

If the receipt is left unapplied, existing receipt rules treat it as ordinary unapplied customer money. It can later be allocated to work for that customer. The refund figures do not change. The screen does not ask whether the money returns a refund, and it does not store a link to the payout.

Staff cannot safely use that unapplied receipt to mean “10,000 AMD of the refund came back.” The books would then show 10,000 AMD as reusable credit and would still show 50,000 AMD still to refund. That counts the same 10,000 AMD twice if the return was also meant to be owed again.

Staff cannot safely void or replace the 50,000 AMD payout to represent the return. That command says the original outgoing was a recording mistake.

There is no supported way, today, to record an explicit return of refund money without either leaving it as ordinary unapplied money or rewriting the payout.

## Two options

Both options keep the original 50,000 AMD outgoing. Desk cash stays 30,000 AMD in both. City bank becomes 160,000 AMD only when the 10,000 AMD is recorded. If a figure depends on why the money arrived, the cell says so.

### Defer a linked-return workflow

No new command. The 10,000 AMD is either not entered, or it is an ordinary receipt.

| | Explicit return of 10,000 AMD | 10,000 AMD for a different job |
|---|---|---|
| Desk cash | 30,000. The outgoing stays. | 30,000. The outgoing stays. |
| City bank | 150,000 if the return is not entered. 160,000 if it is entered as an ordinary receipt. | 160,000 once the receipt is recorded. |
| Gross payout | 50,000 | 50,000 |
| Returned amount | No supported figure. An ordinary receipt does not set one. | 0. This is not a return. |
| Still owed to the customer | 50,000 still to refund. A receipt does not change it. Whether the economic debt should change is not decided. | 50,000 still to refund. The other job is a separate obligation. |
| Ordinary customer credit | If the receipt is left unapplied, yes: 10,000 is reusable unapplied money, while 50,000 remains still to refund. That is the double count for an explicit return. If it is not entered, no. | Only until it is allocated to the other job. After that allocation, none of the 10,000 is refund credit. |

### One incoming movement linked to the prior payout

The 10,000 AMD is recorded only when staff explicitly name the prior payout. The different job does not use this command. It stays an ordinary receipt allocated to that job.

| | Explicit return, linked to the 50,000 AMD payout | 10,000 AMD for a different job |
|---|---|---|
| Desk cash | 30,000. The outgoing stays. | 30,000. The outgoing stays. This option is not used. |
| City bank | 160,000. One new incoming movement. | 160,000 from the ordinary receipt, not from this link. |
| Gross payout | 50,000 | 50,000 |
| Returned amount | 10,000, because the incoming names that payout. | 0. Customer identity does not create the link. |
| Still owed to the customer | Not decided. It depends on the treatment below. | 50,000 still to refund. |
| Ordinary customer credit | Not decided. It must not be credit if the same 10,000 is also additional refund due. | None of this 10,000, once allocated to the other job. |

Two treatments of the linked 10,000 AMD are possible. This packet does not choose one.

- Owed again: gross payout stays 50,000, returned amount is 10,000, and still owed becomes 60,000 (the 50,000 never paid, plus the 10,000 that came back). None of the 10,000 is ordinary credit.
- Held as credit: still owed stays 50,000, and the 10,000 is ordinary unapplied credit. It is not also additional refund due.

Choosing both would count the 10,000 AMD twice. Choosing neither leaves the linked incoming with no effect on either figure, which does not record what the customer did.

## Partial payout and full payout

This example is a partial payout: 50,000 AMD paid, 50,000 AMD still to refund. The 10,000 AMD comes back from the amount already paid. It is not a payment of the unpaid 50,000 AMD.

If the authorization had been fully paid, paid would be 100,000 AMD, still to refund would be 0 AMD, and settlement would be settled. A later 10,000 AMD into City bank raises the same undecided question: whether still to refund reopens by 10,000 AMD, or the 10,000 AMD is credit and the refund stays fully paid. The current payout rules do not answer that. A full payout does not make the return a correction of the outgoing.

## Decisions that would make one treatment unambiguous

These are the smallest choices. None is approved.

1. Defer the linked return, or record one incoming movement that staff explicitly link to one prior payout.
2. For an explicit return, pick one effect only: the 10,000 AMD is owed again, or it is ordinary credit. It is not both.
3. A payment toward a different job stays an ordinary receipt allocated to that job, even when the customer is the same.
4. The same rule applies to a partial payout and to a fully paid refund, or the full-payout case is a separate choice. This packet does not invent a difference.
5. Who may record the link, and who may say the money is a return rather than a payment for other work. The receipt permission, the payout permission, and the payout-correction authority are different today. None of them is defined as this classification. The correction authority must not be reused for a real return.

## What deferral leaves unsupported, and M7

Deferral leaves this unsupported: an explicit return of money the customer already received as a refund; a returned amount on the payout; a link from an incoming movement to that payout; and any change to the amount still to refund, or to settlement, because that money came back. Staff can still record and allocate an ordinary receipt for other work. They cannot record the explicit return without the double count or a payout correction.

M7 can proceed under the current plan. Its written prerequisites are M5 and F5, and Q-17 only if employee-held client cash is included. This open remainder is not one of those prerequisites. The plan lists M7 after M6 and keeps M7 out of the M6 slice. Deferral does not add a block, and this packet does not start M7.

## Recorded beta scope

The dedicated linked-return workflow is deferred. The original 50,000 AMD outgoing stays. An explicit return is not entered as unapplied credit, and it does not increase the amount still to refund. A payment explicitly made toward a different job remains an ordinary receipt allocated to that job. Customer identity alone does not link it to the refund. This is a beta scope decision. It does not choose the later treatment, and it does not resolve Q-10.

## Decision table

| # | Choice | Status |
|---|---|---|
| 1 | Defer a dedicated workflow for money the customer explicitly returns from a genuine refund. Preserve the original payout. Do not classify that return as reusable credit or increase the refund due. | **Recorded beta scope.** Q-10 stays open. |
| 2 | One incoming movement explicitly linked to one prior payout. | **NOT APPROVED.** Not in this beta. |
| 3 | An explicit return later changes either the amount still owed or ordinary customer credit, and never both. Which one is not chosen. | **NOT APPROVED** |
| 4 | A payment explicitly made toward a different job remains an ordinary receipt for that job. Customer identity alone does not link it to the refund. | **Recorded beta scope.** |
| 5 | A partial payout and a fully paid refund need the same later effect, or the full-payout case must be decided separately. | **NOT APPROVED** |
| 6 | Who may classify or record a linked return. | **NOT APPROVED** |

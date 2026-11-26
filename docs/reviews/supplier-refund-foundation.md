# Supplier refunds

Status: **approved and implemented for synthetic testing**. Checkpoint **M5e — supplier refunds**. The user's instruction on 27 November 2026 approved E1 through E4 as A-FIN-40 through A-FIN-43, using this packet at `6d11457`. The register is the rule home. Baseline of the proposal was `80a6139`. Catalog synchronization grants `finance.record_supplier_refunds` to the Director role only. This checkpoint does not authorize operational use (A-FIN-28). The order or project supplier-settlement card, a refund of a direct supplier payment, and M6 stay outside it. Verification is in `IMPLEMENTATION_STATUS.md`.

## Settled, and not reopened

- A purchase establishes actual cost and a supplier payable. Payments and advance applications settle that payable and do not create cost again. Deposits before a purchase are supplier advances. An application cannot exceed the advance still available, the payable remainder, or cross to another supplier (A-FIN-13, A-PUR-20, A-PUR-22).
- A supplier refund is an incoming movement linked to its credit or advance (A-FIN-13). A posted correction keeps the original and does not start a real refund (A-FIN-08). A supplier refund is neither a payment correction nor a deposit correction (A-FIN-28, A-FIN-35, A-FIN-38).
- Recording a deposit and applying it are different permissions. Applying posts no movement and does not require account visibility. A release returns part of one application to the advance and posts no movement. A deposit correction below the amount still applied writes nothing and creates no supplier credit (A-FIN-36, A-FIN-37, A-FIN-38).
- A new deposit and a new application name one active supplier company. A contact is not eligible. Becoming inactive, or losing the Supplier role, leaves the recorded deposit readable and does not block an authorized release or correction of that deposit (A-FIN-39, A-PTN-01, A-PTN-03). A-FIN-22 and A-FIN-25 do not decide a supplier.
- One supplier payment names one existing AMD account (A-FIN-26). Customer credit is unapplied receipt money for that customer (A-PRC-20). A price reduction does not create a supplier credit (A-FIN-27).
- An account balance is the opening amount plus incoming movements minus outgoing movements. Every balance from the new leg through the latest posting stays inside 0 and 9,999,999,999,999,999 AMD. A backdated posting is included in that walk. Order is the business date, then the posting sequence (P-44, P-46).
- M6 is cancellation of an order or project. Q-10 is still open. Its refund is an outgoing movement to a customer, limited by the eligible approved amount and the remaining refundable receipts, and cancellation itself records no refund movement (A-FIN-11). That is a different refund from this packet.

## No separate supplier-credit record

The implemented obligation kinds are `customer_receivable` and `supplier_payable`. There is no supplier-credit table, no supplier-credit obligation, and no refund-due row. A-FIN-27 and A-FIN-38 use “supplier credit” for a balance that those rejected commands must not create. Customer credit remains the unapplied remainder of a customer receipt.

The record a refund can link to today is the supplier advance. This proposal does not add a second credit record, and it does not extend the refund to a direct supplier payment. Money still applied to a purchase stays applied until an A-FIN-37 release. The refund command does not release it.

## The example

The M5d figures are the starting point. The deposit is 50,000 AMD. 30,000 AMD was applied to a 100,000 AMD purchase, and 10,000 AMD of that application was released. Recoverable tax is unconfirmed, so the supplier total and the actual cost match. Paid now is off.

| | Before the refund |
|---|---:|
| Advance available | 30,000 |
| Still applied | 20,000 |
| Payable remaining | 80,000 |
| Actual cost | 100,000 |
| Outgoing movements | one, the original 50,000 deposit |
| Incoming refund movements | none |

The supplier sends back 15,000 AMD of the money still available.

| | After recording the 15,000 refund |
|---|---:|
| Advance available | 15,000 |
| Still applied | 20,000 |
| Payable remaining | 80,000 |
| Actual cost | 100,000 |
| Outgoing movements | the same one deposit of 50,000 |
| Incoming refund movements | one, of 15,000 |

The recommended available amount is the effective deposit, minus the unreleased applications, minus the refunds still in effect. Here that is 50,000 − 20,000 − 15,000 = 15,000. The purchase cost, the payable remainder, and the original outgoing movement stay. A request above the available amount, including a request for 30,001 AMD from this 30,000 AMD balance, writes nothing and leaves the before-refund row unchanged.

## A later deposit correction counts both claims

A-FIN-38 currently rejects a deposit correction that would leave the effective advance below the amount still applied. No refund row exists, so that floor is the whole of the current rule.

Once a refund is in effect, the deposit has two claims: money still applied, and money already refunded. In the example those claims are 20,000 AMD and 15,000 AMD. A replacement must leave the effective deposit at least 35,000 AMD. A replacement of 35,000 AMD leaves the advance available at 0 and keeps both the application and the refund. A replacement of 34,999 AMD writes nothing. A void writes nothing while either claim remains. Releasing more of the application lowers only the applied claim. Correcting the refund lowers only the refund claim. One command does not release an application, refund the advance, and correct the deposit together.

This floor is E4, recorded as A-FIN-43. A-FIN-38 remains the floor when no refund is in effect.

## Recommendations

E1 through E4 below were approved as written at `6d11457`. The register rows are the rule home.

**E1. Recording and correcting are different authorities.** Recording posts one incoming movement, so the recommendation is a new delegable permission, `finance.record_supplier_refunds`. Catalog synchronization would grant it to the Director role only. Posting, replay, and recovery would require that permission, `finance.view_accounts`, and purchase-read eligibility. The permission would not grant recording a deposit, applying an advance, recording a supplier payment, or releasing an application. Those existing permissions would not record a refund. Correcting a mistaken refund would follow the deposit-correction shape: an active Director, `finance.view_accounts`, and purchase-read eligibility. The new record permission would be neither sufficient nor required for the correction. Neither action would be a new use of A-FIN-30 or A-FIN-36.

**E2. The receiving account is one existing AMD cash or bank account, and it may differ from the account that funded the deposit.** The supplier can return the money to a different cash box or bank account. One command would name one account and would not split the amount. The business date would be entered, would not be filled in, would not be after company today, and would not be before that receiving account opened. The amount would be a whole AMD amount from 1 through 999,999,999,999 (P-44, P-46).

**E3. A former or inactive supplier can return the advance already recorded for that company.** The refund would name the supplier stored on that advance. It would not name a contact. It would not be a new deposit or a new application, so A-FIN-39 would still block a new deposit or application for a company that is inactive or has lost the Supplier role. The recorded advance would stay readable. A-FIN-22 and A-FIN-25 would continue not to decide this.

**E4. A mistaken refund entry is a void or a replacement of that refund.** The original refund would stay sealed (A-FIN-08). The correction would void it, or replace its receiving account, amount, and business date. The offset would not be an economic entry. The supplier, the applications, the payable, and the actual cost would stay. The command would not send a payment and would not release an application. The reason would be 1–500 characters. Confirmation would start unchecked and would store the A-FIN-33 sentence. After the current refund’s effect is removed, the replacement would still have to fit the advance then available, and the deposit-correction floor above would count every refund still in effect. A request that fails either limit would write nothing.

## Acceptance matrix

The starting row of each case is the before-refund example unless the case says otherwise. The ceiling row names an opening above the legal opening maximum of 999,999,999,999 AMD. That opening was not created. The same arithmetic is the balance-walk unit fixture, and a void that would make later history negative is proved on a legal account.

| Case | What commits | What writes nothing |
|---|---|---|
| A refund races an application against the same advance. One command applies 30,000 AMD. The other refunds 15,000 AMD. | If the application commits: available 0, applied 50,000, remaining 50,000, cost 100,000, and the only movement is the original outgoing 50,000. If the refund commits: available 15,000, applied 20,000, remaining 80,000, cost 100,000, the original outgoing movement, and one incoming movement of 15,000. | The command that loses the race. A later retry of the same excess amount also writes nothing. |
| Two refunds exceed the available balance. Each command refunds 20,000 AMD. | One refund. Available 10,000, applied 20,000, remaining 80,000, cost 100,000, the original outgoing movement, and one incoming movement of 20,000. | The other refund. There is no second incoming movement. |
| A backdated refund breaches the account ceiling. The receiving account opened on 2026-11-01 at 9,999,999,999,959,999 AMD. An incoming movement of 30,000 AMD on 2026-11-19 leaves 9,999,999,999,989,999 AMD. The refund is 15,000 AMD dated 2026-11-18. | Nothing. The balance on 2026-11-18 would stay under the ceiling, and the balance on 2026-11-19 would become 10,000,000,000,004,999 AMD. | The refund and its movement. The advance stays at 30,000 available, 20,000 applied, 80,000 remaining, and cost 100,000. |
| A committed refund response is lost. | The original actor, command, key, and payload recover the one incoming movement of 15,000 AMD. Available 15,000, applied 20,000, remaining 80,000, cost 100,000. | A second POST. A changed amount on that key returns 422 and writes nothing. A fault before commit leaves the advance at 30,000 available and posts no incoming movement. |

## Locks, database limits, and filtered reads

A refund would lock the receiving account, then the advance. Account is entity order 1 and the advance is entity order 2, the same position as a receipt. It would not lock the payable, because the payable does not change. An application locks the advance, then the payable. The race meets on the advance. Two refunds use the account-lock order already used for several accounts, then the same advance. A deposit correction locks its accounts, then the advance, so it meets a refund on the shared account and on the advance. A direct payment still locks its account, then the payable. The refund command would not call the payment, application, or release command.

The command would reread the effective deposit, the unreleased applications, and the refunds still in effect under those locks. The database backstop is the existing advance epoch and the capacity triggers. `finance.reject_supplier_advance_overapplication` today rejects unreleased applications above the effective deposit. An implementation would have to make that same rejection include refunds, on both an application insert and a refund insert. `finance.reject_supplier_advance_correction_capacity` today rejects a deposit correction below the unreleased applications. An implementation would have to include refunds still in effect in that comparison. The comparison belongs in a new migration. The committed advance migrations stay as they are.

The refund row and its one incoming movement would have to agree on amount, currency, account, direction, and business date, by the same shape as `finance.reject_supplier_advance_mismatch`. The movement purpose would be distinct from `supplier_advance`, `supplier_advance_correction`, and `supplier_payment`. The row would be sealed. A whole-AMD check and an AMD currency check would match the advance. The account walk would use `AccountBalances.FirstAffectedBreach`, so a backdated incoming leg that pushes any later balance over 9,999,999,999,999,999 AMD writes nothing (P-44, P-46).

Reads that show the available amount, the applied amount, the payable remainder, and the actual cost together would come from one snapshot, and that available amount would already subtract the refunds. Search, supplier, advance, and pages would be applied on the server. `accountId` and `accountName` for the funding account and the receiving account would be present only when the caller has `finance.view_accounts`. The balance would stay absent for every caller, as it is on the advance reads. An application-only response would continue to omit the funding account id, name, and balance, and would also omit the receiving account id, name, and balance. The refund would not grant partner-directory access or account access to make a picker work. A recorder who already has `finance.view_accounts` can use the existing account list. The supplier is the company stored on the advance.

Recovery would stay in the financial idempotency class. The same actor, command, key, and fingerprint would return the one refund. A changed payload would return 422 and write nothing. The recovery response would follow the same account omission as the read.

## Decision table

E1 through E4 are approved as A-FIN-40 through A-FIN-43. The settlement card and M6 stay outside this packet.

| ID | Decision to approve |
|---|---|
| E1 | A new delegable permission records the refund and requires `finance.view_accounts` and purchase-read eligibility on the command, the replay, and the recovery. Correcting a refund requires an active Director, `finance.view_accounts`, and purchase-read eligibility. The record permission is neither sufficient nor required for the correction. Deposit, application, payment, and release permissions do not record or correct the refund. |
| E2 | The receiving account is one existing AMD cash or bank account. It may differ from the account that funded the deposit. One command does not split the amount. The business date is explicit and must be a legal movement date for that account. |
| E3 | The refund names the supplier company stored on the existing advance. An inactive company, or a company that has lost the Supplier role, can return that recorded advance. It still cannot receive a new deposit or a new application. A contact cannot be named. |
| E4 | A mistaken refund is voided or replaced in place. The original stays sealed. The offset is not an economic entry. The replacement must fit the advance still available, and a later deposit correction must stay at or above the money still applied plus the money already refunded. A void of the deposit waits until both of those claims are zero. A failed command writes nothing. |

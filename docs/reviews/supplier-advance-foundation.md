# Supplier advances

Status: **approved and implemented for synthetic testing**. Checkpoint **M5d — supplier advances**. The user's instruction on 20 November 2026 approved D1 through D4 as A-FIN-36 through A-FIN-39. The register is the rule home. Baseline of the proposal was `63530d4`. Catalog synchronization grants `finance.record_supplier_advances` and `finance.apply_supplier_advances` to the Director role only. This checkpoint does not authorize operational use (A-FIN-28). Supplier refunds and the order or project settlement card stay outside it. Verification is in `IMPLEMENTATION_STATUS.md`.

## Settled, and not reopened

- A deposit paid before a purchase exists is a supplier advance (A-FIN-13).
- Applying that advance creates no second account movement and no second cost (A-PUR-08, A-FIN-13). Actual cost stays the purchase figure (A-PUR-20, A-PUR-22).
- An application cannot exceed the advance still available, cannot exceed the payable remainder, and cannot cross unrelated suppliers (A-FIN-13).
- A purchase correction that would take the supplier total below the amount already applied is rejected, writes nothing, and creates no supplier credit. Equality is allowed when A-PUR-27 also passes. The amount already applied is the effective amount. A voided or superseded application does not count (A-FIN-27, A-FIN-31, A-FIN-34). Payments and advance applications both settle the payable (A-FIN-13), so both belong in that effective amount.
- A posted correction keeps the original and links a reversal or replacement. It does not start a real refund (A-FIN-08). A supplier refund is an incoming movement linked to the credit or advance (A-FIN-13). It is not a payment correction (A-FIN-28, A-FIN-35) and it is not this checkpoint.
- One direct supplier payment names one existing AMD account (A-FIN-26). Recording it uses `finance.record_supplier_payments`, `finance.view_accounts`, and purchase-read eligibility (A-FIN-29). Correcting that payment is a separate Director action (A-FIN-30 through A-FIN-35).
- Unpaid suppliers do not block production completion (A-FIN-13). Customer settlement is not this packet.

`finance.record_supplier_payment` writes one payment, one application, and one outgoing movement together. `finance.reject_supplier_payment_mismatch` requires those three rows to agree. That row cannot be the deposit: the deposit has no payable yet.

## The example

Lithograph pays a printer 50,000 AMD before an invoice exists. The account movement is the whole of the cash leaving. No purchase, payable, or cost exists yet.

| | After the deposit |
|---|---:|
| Advance available | 50,000 |
| Payable | none |
| Actual cost | none |
| Outgoing movements | one, of 50,000 |

The purchase is recorded later. Its supplier total and actual cost are both 100,000 AMD. Recoverable tax is not confirmed, so those two figures match (A-PUR-22). Nothing is applied. Paid now is off.

| | After the purchase |
|---|---:|
| Advance available | 50,000 |
| Supplier total | 100,000 |
| Payable | 100,000 |
| Applied | 0 |
| Remaining | 100,000 |
| Actual cost | 100,000 |
| Outgoing movements | still one, of 50,000 |

Then 30,000 AMD of the advance is applied to that purchase.

| | After the application |
|---|---:|
| Advance available | 20,000 |
| Supplier total | 100,000 |
| Payable | 100,000 |
| Applied | 30,000 |
| Remaining | 70,000 |
| Actual cost | 100,000 |
| Outgoing movements | still one, of 50,000 |

The application does not post a movement and does not change the cost.

### The purchase already has 60,000 AMD paid

This is a separate case, not the next step of the table above. The 50,000 AMD deposit is still entirely available. A direct payment of 60,000 AMD has already been applied to the 100,000 AMD purchase. That payment is its own outgoing movement (A-FIN-26). Someone then tries to apply 50,000 AMD of the advance.

The attempt is rejected (A-FIN-13). The payable remainder is 40,000 AMD, and 50,000 AMD is more than 40,000 AMD. The command writes nothing.

| | Unchanged after the rejection |
|---|---:|
| Advance available | 50,000 |
| Applied by the direct payment | 60,000 |
| Remaining | 40,000 |
| Actual cost | 100,000 |
| Outgoing movements | the 50,000 deposit and the 60,000 payment |

The same rule rejects the other way around. After the main example has applied 30,000 AMD, only 20,000 AMD of the advance remains. A further application of 50,000 AMD is rejected even though 70,000 AMD of the payable remains.

## Recommendations

Approved on 20 November 2026 as A-FIN-36 through A-FIN-39. The wording below is the wording that was approved. The register is the rule home.

**Recording the deposit and applying it are different authorities.** The deposit is the one outgoing movement. Applying it names a purchase and moves no money. `finance.record_supplier_payments` records a payment against a payable and is not sufficient for either action (A-FIN-26, A-FIN-29). A-FIN-30 does not cover either action. The recommendation is two new delegable permissions. Recording the deposit also requires `finance.view_accounts` and purchase-read eligibility, on the command, on replay, and on recovery, as A-FIN-29 requires for a payment. Applying an existing advance requires purchase-read eligibility and does not require or grant `finance.view_accounts`. Neither permission grants the other. Catalog synchronization grants both codes to the Director role only.

**A mistaken application is undone without moving money.** The original application stays sealed and a linked release reverses its effect (A-FIN-08). The advance available and the payable remainder both increase by the released amount. Actual cost and the 50,000 AMD movement stay. The confirmation starts unchecked and stores the A-FIN-33 sentence: “This corrects a recording mistake. It does not mean the money moved again.” The recommended authority is an active Director plus purchase-read eligibility. It does not include `finance.view_accounts`, because no account history changes. That is deliberately narrower than A-FIN-30.

**A wrong deposit that is already partly applied is not voided in place.** In the main example, 30,000 AMD is applied and 20,000 AMD remains available. A void, or a replacement below 30,000 AMD, is rejected and writes nothing. It does not create a supplier credit. The applications are released first, by the application undo above. Only then may the deposit be voided or its account, amount, and date replaced, under the shape of A-FIN-30 through A-FIN-35. That second command is the one that changes account history. This checkpoint does not put the release and the deposit correction in one command. Money the printer actually sends back is a supplier refund, an incoming movement (A-FIN-13), and is not either command (A-FIN-08, A-FIN-28).

**The eligible supplier is the company the purchase already stores.** A purchase names one partner company (`Purchase.SupplierId`). The deposit names one active supplier company, the same party the purchase list already offers. An application may name only a purchase stored for that company. Another company is an unrelated supplier (A-FIN-13). A contact, including a representative of that company, is a different party (A-PTN-01, A-PTN-03) and is not eligible here. A company that is inactive, or that no longer has the Supplier role, is not eligible for a new deposit or a new application in this checkpoint. A-FIN-22 and A-FIN-25 are customer rules and do not decide this.

## Paths that must count both

Before M5d the effective applied amount was direct payments only. M5d counts an unreleased supplier-advance application with those payments. A released application does not count, and a voided or superseded payment application still does not count (A-FIN-27, A-FIN-34, A-FIN-36).

| Path | What it decided before M5d | What both kinds change |
|---|---|---|
| Payable capacity | `SupplierPaymentAdministration` rereads `AppliedAsync` under `FinanceAdvisoryLocks.Payable`. The trigger rejects an applied sum above the payable. | A direct payment and an advance application both consume the remainder. The application also consumes the advance. The trigger has to see both. |
| Purchase correction | `PurchaseCorrectionAdministration` rejects a supplier total below `AppliedAsync`, then `AdjustSupplierPayableAsync` rejects the same comparison. A-PUR-27 still rejects a cost below allocations. A tax-only correction adds no payable adjustment (A-PUR-29). | An advance application counts as applied. A reduction below the combined effective amount writes nothing and creates no credit (A-FIN-27). Cost allocations are unchanged by the application. |
| Settlement read | `ReadSettlementAsync` builds `SupplierSettlementRead` from `SupplierPaymentEffect.Applied`. Purchase details show that applied amount and the remainder. | Those figures include effective advance applications. Actual cost stays the purchase cost. `CustomerSettlement` and the order or project settlement label stay customer reads. This checkpoint does not add the supplier settlement card. |
| Recovery | `ResolveAsync` on `finance.record_supplier_payment` returns resource `supplier-payment`. `RecordPurchaseWorkflow.ResolveAsync` returns `purchase` or `purchase-with-payment` and does not infer a later payment from the payable balance. `finance.correct_supplier_payment` returns `supplier-payment-correction`. | Each of those stays its own resource. A deposit recovery returns the one 50,000 AMD movement and does not apply it. An application recovery returns the one application and does not post a movement. A payment recovery does not treat an advance application as a `supplier-payment`. |

An application locks the advance, then the payable, and rereads both remainders. It does not lock an account. A direct payment still locks the account, then the payable. The two commands meet on the payable. The capacity trigger is the backstop.

## Acceptance cases

These checks are `SupplierAdvanceTests`. The results are in `IMPLEMENTATION_STATUS.md`.

**Two purchases, one advance.** The advance has 50,000 AMD available. Two purchases from that same company each have a 100,000 AMD payable, nothing applied, and actual cost 100,000 AMD. Two commands each apply 30,000 AMD. One commits: that purchase shows 70,000 AMD remaining, the advance shows 20,000 AMD available, both costs stay 100,000 AMD, and the only outgoing movement is still the 50,000 AMD deposit. The other command writes nothing. Retrying it for 30,000 AMD is rejected because 20,000 AMD remains available.

**A direct payment races an application.** The payable is 100,000 AMD with nothing applied. The advance has 50,000 AMD available. One command pays 60,000 AMD. The other applies 50,000 AMD. One commits and the other writes nothing. If the payment commits first, 40,000 AMD remains, the advance is still 50,000 AMD available, and the movements are the 50,000 AMD deposit plus the 60,000 AMD payment. If the application commits first, 50,000 AMD remains, the advance available is 0, the cost is 100,000 AMD, and the only outgoing movement is the 50,000 AMD deposit. The 60,000 AMD payment is then rejected.

**A committed response is lost.** The 30,000 AMD application has committed and the response never arrives. The original actor, command, key, and payload return that one application: advance available 20,000 AMD, payable remaining 70,000 AMD, actual cost 100,000 AMD, and one outgoing movement of 50,000 AMD. A changed amount on that key returns 422 and writes nothing. A fault before commit leaves the advance at 50,000 AMD available and the payable at 100,000 AMD remaining. The same rule applies to the deposit: a lost response returns the one 50,000 AMD movement and does not post a second one.

## Decision table

D1 through D4 were approved on 20 November 2026 and recorded as A-FIN-36 through A-FIN-39. M5d implements them for synthetic testing. That approval does not include supplier refunds or the settlement card.

| ID | Decision to approve |
|---|---|
| D1 | Separate authorities. A new delegable permission records the deposit and requires `finance.view_accounts` and purchase-read eligibility. A different new delegable permission applies an existing advance, requires purchase-read eligibility, and does not require account visibility. `finance.record_supplier_payments` is neither permission. |
| D2 | Undo a mistaken application by a linked release. No movement. The advance and the payable remainder both increase. Cost stays. Director plus purchase-read eligibility. The A-FIN-33 sentence is stored. Account visibility is not required. |
| D3 | A deposit correction below the amount still applied is rejected and writes nothing. Release the applications first. Only then void or replace the deposit under A-FIN-30 through A-FIN-35. One command does not do both. A refund from the supplier is not this correction. |
| D4 | The deposit and the application name one active supplier company, the company stored on that purchase. A contact is not eligible. An inactive company, or a company that has lost the Supplier role, is not eligible for a new deposit or a new application. |

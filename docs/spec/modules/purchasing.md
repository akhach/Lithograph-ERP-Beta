# Purchasing — purchases and actual cost (B1)

Status: Revision 1.0 — 15 October 2026. This is a design for B1. It is not implemented. Business rules are A-PUR-20…25 in `03_DECISION_REGISTER.md`. Quotation rules A-PUR-10…19 and calculation rules A-CAL-04 and A-CAL-23 stay as they are. Customer agreed prices stay A-PRC-08 and A-PRC-15…19.

B1a and every later checkpoint are blocked by Q-47 and Q-48. B1c is also blocked by Q-45 and Q-46. The recommendations in §10 are not approved. Proportional redistribution, currency conversion, tax-eligibility calculation, and purchase rounding are not approved.

## 1. Checkpoints

The atomic purchase and supplier-payable posting is one checkpoint. It is not split across requests.

| Checkpoint | Posts | Waits for |
|---|---|---|
| **B1a** | One purchase, its lines, its tax-confirmation state, its actual cost, and exactly one supplier payable, in one financial command. Compact Purchases list and the shared create/details panel. No payment and no warehouse movement. | Q-47, Q-48 |
| **B1b** | Cost allocations against that purchase's actual cost, including an unallocated remainder. | B1a |
| **B1c** | An immutable purchase correction and the linked payable adjustment. A later recoverable-tax confirmation uses this same history. | B1a, Q-45, Q-46, Q-47 |
| **B1d** | An optional supplier-price version sourced from the purchase, with its amount and price basis stored explicitly. | B1a, Q-48 |

B2 waits for B1b. M5 adds Paid now (A-PUR-07). B1 does not.

## 2. Records

Purchasing owns the purchase. Finance owns the supplier payable. A coordination workflow is the only writer that touches both (A-PUR-09, `02` §4).

**Purchase.** Supplier, purchase date, currency, supplier total, recoverable-tax state, confirmed recoverable amount when the state is confirmed, actual cost, and an immutable original. The original is never overwritten (A-PUR-25).

**Purchase line.** Quantity, unit price, specifications, and line total. The supplier total is the amount owed for the whole purchase (A-PUR-05, A-PUR-20). How those numbers are scaled is Q-48.

**Tax-confirmation state.** `unconfirmed` or `confirmed`.

- `unconfirmed` stores no recoverable amount. Actual cost equals the supplier total. The interface says the recoverable amount is not confirmed. It does not show zero tax (A-PUR-21, A-PUR-22).
- `confirmed` stores the amount a person entered, including a confirmed zero. Actual cost equals the supplier total minus that amount (A-PUR-22). The ERP does not decide eligibility and does not calculate the amount (A-PUR-21).

**Correction.** A new row: the resulting supplier total, tax state, recoverable amount, actual cost, reason, actor, time, and idempotency key. The current figures are the latest correction, or the original when there is no correction. The original row remains readable.

**Supplier payable.** One obligation for the purchase. Its amount is the supplier total, as the sum of its adjustments (A-PUR-20, A-PUR-23). The opening adjustment equals the original supplier total. A correction adds the change in supplier total. A change that affects only recoverable tax adds no payable adjustment, because the amount owed does not change. Actual cost is not the payable.

**Cost allocation.** One target, which is an order, a project, or company overhead (A-PUR-06). Its amount counts against the purchase's actual cost. The unallocated remainder is actual cost minus the allocated total. It is the absence of further rows, not an allocation to a job. A later job does not consume it automatically (A-PUR-06).

A line identifier may be stored on an allocation so the user can see which line the cost came from. It is not a second monetary cap. The only cap is the purchase actual cost (A-PUR-23). This replaces the earlier sketch that capped a split at a gross line total (`02` §8.7).

## 3. Record purchase (B1a)

`RecordPurchaseWorkflow` calls `Purchasing.CreatePurchase`, then `Finance.EstablishSupplierPayable`. It does not call a payment, advance, or expense-advance operation (A-PUR-24). Those operations remain available to M5 (A-PUR-07, A-PUR-08).

One `RunIdempotentAsync` call, command class `financial`, command type `purchasing.record_purchase`:

1. Authorize under Q-47. The same check runs again before a replay.
2. Validate the currency, scale, and recoverable amount under Q-48. Nothing is rounded and nothing is converted (Q-06, A-FIN-06).
3. Claim the idempotency key inside the transaction (P-27, A-PRC-12).
4. Acquire the lock plan in §7, then write.
5. Purchasing inserts the purchase and its lines, sets the tax state from the request, and stores actual cost by A-PUR-22.
6. Finance inserts one supplier obligation and one opening adjustment equal to the supplier total.
7. Commit, or roll back both writes. A fault after the purchase insert leaves neither purchase nor payable.

The request carries no account and no payment amount. The panel has no Paid now control. Reference `08-purchases` shows that control; B1 does not implement it.

## 4. Allocations (B1b)

Allocations are a separate financial command, `purchasing.allocate_purchase_cost`, after the purchase exists. They do not create a second payable and they do not change the supplier total.

The server rejects a set whose amounts sum to more than the current actual cost, including two concurrent requests. Each row has one target. A project total reads project-target rows plus order-target rows whose order belongs to that project, once each (`02` §8.7, A-RPT-05). The acceptance figure 240,000 on child orders plus 20,000 on the project is 260,000 counted once. Those figures are allocation amounts. They are not a tax calculation.

An allocation cannot name both a project and one of its child orders as the meaning of one row. Splitting a purchase is two rows whose amounts are separate parts of the actual cost.

Cancelled and finished work can receive an allocation. The allocation does not change the agreed customer price, the customer receivable, or the work state.

## 5. Corrections (B1c)

`CorrectPurchaseWorkflow` calls `Purchasing.CorrectPurchase`, then `Finance.AdjustSupplierPayable` when the supplier total changes. Command type `purchasing.correct_purchase`, class `financial`.

The correction row is appended. The original purchase and its original lines stay. The payable adjustment equals the new supplier total minus the previous supplier total and links to the correction. A tax-only correction has a zero payable delta and still writes the purchase-history row, so the confirmed amount is not an invisible edit.

Q-45 and Q-46 are open. Until they are answered, B1c is not implemented. In particular, the design must not scale allocations, delete them, or reduce them because a confirmation or a correction changed actual cost.

A later confirmation is the same correction history with an unchanged supplier total. It is not a second kind of editable field on the original row.

## 6. Purchase-sourced supplier price (B1d)

The user may ask, as an optional part of recording or as a later explicit action, to save a supplier price from a purchase line (A-PUR-02).

The stored version has source `purchase`, the purchase id, the line id, the amount the user submits, and the price basis the user submits. Both the amount and the basis are visible. A batch amount is not stored as a unit rate (A-PUR-14, A-PUR-19). The currency is the purchase currency. The scale is Q-48, not the quotation scale in A-PUR-15, unless Q-48 says they are the same.

The version does not change the purchase, the payable, or the actual cost. It does not revise a `quotation` version and does not change that version's tax label. If this version itself stores Included, Excluded, or Unknown, the user sets that label. Recoverable tax does not fill it (A-PUR-10, A-PUR-21).

Saved calculation snapshots keep the rate version they already selected (A-CAL-04, A-PUR-13). This action does not rewrite them and does not select itself into an existing calculation.

## 7. Duplicates, recovery, permissions, and locks

Financial idempotency does not expire (A-PRC-12, P-27). The same actor, command type, and key, with the same canonical payload, returns the stored result and does not post again. The same key with a different payload returns 422 `IDEMPOTENCY_KEY_REUSED` and writes nothing. An overlapping request returns 409 `IDEMPOTENCY_IN_PROGRESS`. A committed replay does not create a second purchase or a second payable.

The purchase row and the payable's opening adjustment each store the actor and the key, with a unique index on that pair. A lost response keeps the original key. A read by that key, authorized again under Q-47, returns the committed purchase when the payable belongs to it. A failed lookup leaves the key in place for another read. It does not mint a new key and it does not post another purchase.

`costs.view_actual` is required to see supplier totals, recoverable amounts, actual cost, and allocations. Hiding the panel is not the enforcement. `purchasing.view_supplier_prices` covers the optional price in B1d. Neither code, nor `purchasing.manage_supplier_prices`, authorizes B1a–B1c. Who may post those commands is Q-47.

Lock acquisition stays one helper, before the first write, in module rank, then entity order, then id (`02` §5.4). Purchasing entity order for these commands is supplier-price version, then purchase, then purchase line, then cost allocation. Finance then locks the supplier obligation. An allocation to an order or a project also locks that Work project, when the order has one, and that Work order, before the Purchasing locks. Business write order stays Purchasing, then Finance. Create-if-absent races use the existing advisory key for the idempotency record. Deadlock and lock timeout roll back and return a retryable 409.

## 8. Purchases list and panel

Purchasing has the Purchases tab (A-PUR-01). The list is compact: supplier, date, supplier total, actual cost, tax state, and unallocated remainder. The same panel creates a purchase and opens an existing one. Create shows the lines, the tax state, and the recoverable amount only when the user confirms one. Details shows the original, each correction, the payable amount, and the allocations. Neither view shows an account, a payment amount, or Paid now.

The tax state uses two labels: "Recoverable tax not confirmed" and "Recoverable tax confirmed", with the confirmed amount on the second. The first label is not "0 tax".

## 9. Unchanged

- A supplier quotation still stores Included, Excluded, or Unknown, creates no actual cost and no payable, and is not reduced by recoverable tax (A-PUR-10, A-PUR-11).
- A calculation still uses the quoted amount and its tax label, and still does not add or subtract tax (A-CAL-23).
- An agreed customer price, its tax treatment, and its receivable are not inputs to a purchase and are not changed by one (A-PRC-08, A-PRC-11, A-PRC-19).
- No warehouse quantity is created or consumed (A-GEN-05, A-PUR-24).

## 10. Recommendations — not approved

These are the simplest workable options. They are not decisions. An implementer does not apply them until the user approves the corresponding question.

**Q-45.** Leave existing allocation amounts unchanged. The unallocated remainder is the new actual cost minus those amounts. If the remainder would be negative, do not confirm; that case is Q-46. Example: supplier total 120,000, unconfirmed, actual cost 120,000, of which 60,000 is allocated to an order. Confirming 20,000 recoverable leaves the allocation at 60,000 and the remainder at 40,000. The payable stays 120,000.

**Q-46.** Reject the correction. Do not scale, reduce, or delete allocations. Example: supplier total 120,000, confirmed recoverable amount 0, actual cost 120,000, allocations 100,000. A correction to recoverable amount 30,000 would make actual cost 90,000. The correction is rejected. The allocation stays 100,000 and the payable stays 120,000.

**Q-47.** Only an active holder of the protected Director role may record a purchase, allocate its cost, confirm recoverable tax, and post a correction. Example: a user with `costs.view_actual` can see actual cost 120,000 and cannot record or change the purchase.

**Q-48.** AMD only. Quantity, unit price, line total, supplier total, recoverable amount, actual cost, and each allocation are whole AMD amounts. The line total equals quantity times unit price exactly. The supplier total equals the sum of the line totals exactly. A confirmed recoverable amount is from 0 through the supplier total. Any other currency, fraction, or extra decimal place is rejected and is not rounded. Nothing is converted. Example: quantity 2 and unit price 60,000 give line total 120,000. Quantity 2.5, unit price 10.5, and recoverable amount 20,000.4 are rejected.

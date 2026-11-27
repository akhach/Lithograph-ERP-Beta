# Purchasing — purchases and actual cost (B1)

Status: Revision 1.11 — 19 November 2026. Business rules are A-PUR-20…30 in `03_DECISION_REGISTER.md`. B1a, B1b, B1c, B1d, and the B2 actual-cost read are implemented. Paid now is the optional last step of recording a purchase (A-PUR-07). A purchase-sourced price read returns the original purchase facts only to a caller who may also read the purchase. A calculator may select that price manually (A-PUR-30). Purchase details can post a supplier-payment correction when A-FIN-30 allows it. Advances and refunds are not this slice. Quotation rules A-PUR-10…19 and calculation rules A-CAL-04 and A-CAL-23 stay as they are. Customer agreed prices stay A-PRC-08 and A-PRC-15…19.

Q-45 and Q-46 are A-PUR-26 and A-PUR-27. B1c implements them. Proportional redistribution, currency conversion, tax-eligibility calculation, and silent rounding are not approved.

## 1. Checkpoints

The atomic purchase and supplier-payable posting is one checkpoint. It is not split across requests.

| Checkpoint | Posts | Waits for |
|---|---|---|
| **B1a** | One purchase, its lines, its tax-confirmation state, its actual cost, and exactly one supplier payable, in one financial command. Compact Purchases list and the shared create/details panel. No payment and no warehouse movement. | A-PUR-28, A-PUR-29. This slice. |
| **B1b** | Cost allocations against that purchase's actual cost, including an unallocated remainder. | B1a. Implemented. |
| **B1c** | An immutable purchase correction and the linked payable adjustment. A later recoverable-tax confirmation uses this same history (A-PUR-26, A-PUR-27). | B1a. Implemented. |
| **B1d** | An optional supplier-price version sourced from the purchase, with its amount and price basis stored explicitly. | B1a, A-PUR-29. Implemented. |

B2 reads the effective allocations described in §4. It posts nothing and does not read a payable or a payment. M5 adds Paid now (A-PUR-07). B1 does not.

## 2. Records

Purchasing owns the purchase. Finance owns the supplier payable. A coordination workflow is the only writer that touches both (A-PUR-09, `02` §4).

**Purchase.** Supplier, purchase date, currency, supplier total, recoverable-tax state, confirmed recoverable amount when the state is confirmed, actual cost, and an immutable original. The original is never overwritten (A-PUR-25).

**Purchase line.** Quantity, the quantity unit, unit price, the price basis, specifications, the reference amount, the supplier line total, and the discrepancy reason when those amounts differ (A-PUR-14, A-PUR-29). The quantity unit says what the quantity measures. The price basis says what quantity one unit price applies to. Both are text the user enters. Nothing converts one into the other. A line stored before those texts existed keeps them empty, and the panel says they were not recorded. The reference amount is the exact product of quantity and unit price. The supplier total is the amount owed for the whole purchase (A-PUR-05, A-PUR-20).

**Tax-confirmation state.** `unconfirmed` or `confirmed`.

- `unconfirmed` stores no recoverable amount. Actual cost equals the supplier total. The interface says the recoverable amount is not confirmed. It does not show zero tax (A-PUR-21, A-PUR-22).
- `confirmed` stores the amount a person entered, including a confirmed zero. Actual cost equals the supplier total minus that amount (A-PUR-22). The ERP does not decide eligibility and does not calculate the amount (A-PUR-21).

**Correction.** A new row: the resulting supplier total, tax state, recoverable amount, actual cost, reason, actor, time, and idempotency key. The current figures are the latest correction, or the original when there is no correction. The original row remains readable.

**Supplier payable.** One obligation for the purchase. Its amount is the supplier total, as the sum of its adjustments (A-PUR-20, A-PUR-23). The opening adjustment equals the original supplier total. A correction adds the change in supplier total. A change that affects only recoverable tax adds no payable adjustment, because the amount owed does not change. Actual cost is not the payable.

**Cost allocation.** One target, which is an order, a project, or company overhead (A-PUR-06). Its amount counts against the purchase's actual cost. The unallocated remainder is actual cost minus the allocated total. It is the absence of further rows, not an allocation to a job. A later job does not consume it automatically (A-PUR-06).

A line identifier may be stored on an allocation so the user can see which line the cost came from. It is not a second monetary cap. The only cap is the purchase actual cost (A-PUR-23). This replaces the earlier sketch that capped a split at a gross line total (`02` §8.7).

## 3. Record purchase (B1a)

`RecordPurchaseWorkflow` calls `Purchasing.CreatePurchase`, then `Finance.EstablishSupplierPayable`. When the request includes a payment, it writes that payment in the same command through the shared supplier-payment writer (A-PUR-07). It does not call the public supplier-payment command. It does not record an advance or an expense advance (A-PUR-08). Leaving the payment out records no payment (A-PUR-24).

One `RunIdempotentAsync` call, command class `financial`, command type `purchasing.record_purchase`:

1. Authorize under A-PUR-28. Recording is rechecked on the command, on replay, and on recovery. Confirming recoverable tax also requires active Director membership at each of those points.
2. Validate the amounts under A-PUR-29. The server computes the reference amount, the supplier total, the actual cost, and the payable. Nothing is rounded and nothing is converted (Q-06, A-FIN-06).
3. Claim the idempotency key inside the transaction (P-27, A-PRC-12).
4. Acquire the lock plan in §7, then write.
5. Purchasing inserts the purchase and its lines, sets the tax state from the request, and stores actual cost by A-PUR-22.
6. Finance inserts one supplier obligation and one opening adjustment equal to the supplier total.
7. Commit, or roll back every write. A fault after the purchase insert leaves neither purchase, payable, nor payment.

A request with no payment fields records the purchase and the payable only (A-PUR-24). Its fingerprint stays the historical unpaid fingerprint. Paid now adds the account, amount, currency, and payment date to the fingerprint of that same purchase command (A-PUR-07). The paid command locks the new purchase, then the funding account, then the payable, before those writes. Recovery reads whether the original command included a payment. It does not infer that from a payment recorded later.

## 4. Allocations (B1b)

Allocations are a separate financial command, `purchasing.allocate_purchase_cost`, after the purchase exists. B1b implements it. They do not create a second payable and they do not change the supplier total. A save sends the desired active set and the sequence the caller read. A stale sequence returns 409 and writes nothing. Reducing an amount or omitting a row appends a version; the earlier amount stays readable. A request accepts at most 50 rows. That cap is technical and is not a business rule.

The server rejects a set whose amounts sum to more than the current actual cost, including two concurrent requests. Each row has one target. A project total reads project-target rows plus order-target rows whose order belongs to that project, once each (`02` §8.7, A-RPT-05). The acceptance figure 240,000 on child orders plus 20,000 on the project is 260,000 counted once. Those figures are allocation amounts. They are not a tax calculation.

B2 exposes that total on the order and the project. `GET /api/purchasing/orders/{orderId}/actual-cost` and `GET /api/purchasing/projects/{projectId}/actual-cost` require `work.view_work` and `costs.view_actual`, and the service checks both again. The latest version of each allocation is the highest revision sequence, excluding a removed version, and that choice, the sums, and the page are done in PostgreSQL inside one repeatable-read snapshot. An order total is its order-target rows. A project total is its direct rows plus rows on its current child orders. Overhead and a purchase that has no allocation are excluded. The full purchase total is not copied onto every linked job. A removed or reduced allocation changes the total through its latest version. A tax-only correction can change the purchase actual cost and the payable without changing these totals (A-PUR-26, A-PUR-27, A-FIN-03). An empty set is a real allocated total of 0 AMD. A non-AMD purchase currency refuses the total instead of being added. The purchase table also constrains currency to AMD. The page is 50 or 100 rows. The totals are the full sums, not the page sums. The response includes the purchase id so a caller who may already read purchases can open one. A caller without `costs.view_actual` receives neither the amounts nor those links. Recording a purchase from the order or project still creates no allocation. Allocation stays `purchasing.allocate_purchase_costs`.

An allocation cannot name both a project and one of its child orders as the meaning of one row. Splitting a purchase is two rows whose amounts are separate parts of the actual cost.

The supplier-settlement card is a read on the same order and project, not a new payment. `GET /api/purchasing/orders/{orderId}/supplier-settlement` and `GET /api/purchasing/projects/{projectId}/supplier-settlement` require `work.view_work` and purchase-read eligibility, and the service checks both again (A-FIN-44 through A-FIN-47). One repeatable-read snapshot groups the effective allocations for this work by purchase. The payable, the effective direct payments, and the net advance still applied are the existing purchase calculations. The response does not include the purchase’s full allocation list. The amount allocated to this work is omitted unless the caller has `costs.view_actual`.

Cancelled and finished work can receive an allocation. The allocation does not change the agreed customer price, the customer receivable, or the work state.

## 5. Corrections (B1c)

`CorrectPurchaseWorkflow` calls `Purchasing.CorrectPurchase`, then `Finance.AdjustSupplierPayable` when the supplier total changes. Command type `purchasing.correct_purchase`, class `financial`.

The correction row is appended. The original purchase and its original lines stay. The payable adjustment equals the new supplier total minus the previous supplier total and links to the correction. A tax-only correction writes the purchase-history row and no payable adjustment, so the confirmed amount is not an invisible edit.

A-PUR-26 and A-PUR-27 govern this checkpoint. B1c is implemented. It is not part of B1a. The design must not scale allocations, delete them, or reduce them because a confirmation or a correction changed actual cost. A correction below payments already applied is rejected (A-FIN-27).

A later confirmation is the same correction history with an unchanged supplier total. It is not a second kind of editable field on the original row.

## 6. Purchase-sourced supplier price (B1d)

The user may ask, as an optional part of recording or as a later explicit action, to save a supplier price from a purchase line (A-PUR-02).

The stored version has source `purchase`, the purchase id, the line id, the amount the user submits, and the price basis the user submits. Both the amount and the basis are visible. A batch amount is not stored as a unit rate (A-PUR-14, A-PUR-19). The currency is the purchase currency. The amount follows A-PUR-29. This checkpoint is not part of B1a.

The version does not change the purchase, the payable, or the actual cost. It does not revise a `quotation` version and does not change that version's tax label. If this version itself stores Included, Excluded, or Unknown, the user sets that label. Recoverable tax does not fill it (A-PUR-10, A-PUR-21).

Saved calculation snapshots keep the rate version they already selected (A-CAL-04, A-PUR-13). This action does not rewrite them and does not select itself into an existing calculation.

B1d is implemented. The save is its own financial command and uses the idempotency class in §7. Calculator selection of this price is A-PUR-30. It is a third manual source, separate from a supplier quotation and an internal rate. Nothing ranks or converts it, and selecting it does not change the purchase, the payable, or a saved result. The calculator mechanism is `modules/calculation.md`.

## 7. Duplicates, recovery, permissions, and locks

Financial idempotency does not expire (A-PRC-12, P-27). The same actor, command type, and key, with the same canonical payload, returns the stored result and does not post again. The same key with a different payload returns 422 `IDEMPOTENCY_KEY_REUSED` and writes nothing. An overlapping request returns 409 `IDEMPOTENCY_IN_PROGRESS`. A committed replay does not create a second purchase or a second payable.

The purchase row and the payable's opening adjustment each store the actor and the key, with a unique index on that pair. A lost response keeps the original key. A read by that key, authorized again under A-PUR-28, returns the committed purchase when the payable belongs to it. A failed lookup leaves the key in place for another read. It does not mint a new key and it does not post another purchase.

`costs.view_actual` or `purchasing.record_purchases` may read a purchase. Hiding the panel is not the enforcement. `purchasing.view_supplier_prices` or `purchasing.manage_supplier_prices` may read a purchase-sourced price. That read returns the submitted amount, currency, basis, quantity unit, batch or range, tax label, version, supplier, and source `purchase`. The purchase id, line id, purchase date, original quantity, unit price, line total, specification, and correction flag are included only when the caller may also read the purchase. Search does not match the stored specification unless that caller may read the purchase. The stored row keeps the full source. Neither supplier-price code records a purchase or allocates cost (A-PUR-28). `purchasing.allocate_purchase_costs` is enforced on the allocation command, on replay, and on recovery. View or record permission does not allocate. Target search also requires `work.view_work`.

Lock acquisition stays one helper, before the first write, in module rank, then entity order, then id (`02` §5.4). Purchasing entity order for these commands is supplier-price version, then purchase, then purchase line, then cost allocation. Finance then locks the supplier obligation. An allocation to an order or a project also locks that Work project, when the order has one, and that Work order, before the Purchasing locks. Business write order stays Purchasing, then Finance. Create-if-absent races use the existing advisory key for the idempotency record. Deadlock and lock timeout roll back and return a retryable 409.

## 8. Purchases list and panel

Purchasing has the Purchases tab (A-PUR-01). The list is compact: supplier, date, supplier total, actual cost, tax state, and unallocated remainder. The remainder is actual cost minus the effective allocations. The same panel creates a purchase and opens an existing one. Create shows each line's quantity unit, quantity, price basis, unit price, reference amount, and supplier line total, and asks for confirmation and a reason when those amounts differ (A-PUR-14, A-PUR-29). The recoverable amount is entered only when an active Director confirms one. Details shows the posted purchase, its payable, actual cost, the allocated total, and the unallocated remainder. A caller who may allocate and view work can edit an allocation draft and save it. Posted purchase totals, tax, and the supplier payable are not edited in place. A Director may append a correction. A caller who may manage supplier prices may save a purchase-sourced price from an original line. Create shows Paid now only to a caller who can record a supplier payment, view accounts, and read the purchase. Details shows the payable, the amount already paid, the amount remaining, and each payment, and can post a correction of the current payment when A-FIN-30 allows it. Neither view offers a purchase-to-quotation action. Save, outlined Cancel, and Close follow the other purchasing panels, including the dirty-draft leave guard.

The tax state uses two labels: "Recoverable tax not confirmed" and "Recoverable tax confirmed", with the confirmed amount on the second. The first label is not "0 tax". Confirmed zero is shown as a confirmed amount of 0.

## 9. Unchanged

- A supplier quotation still stores Included, Excluded, or Unknown, creates no actual cost and no payable, and is not reduced by recoverable tax (A-PUR-10, A-PUR-11).
- A calculation still uses the quoted amount and its tax label, and still does not add or subtract tax (A-CAL-23).
- An agreed customer price, its tax treatment, and its receivable are not inputs to a purchase and are not changed by one (A-PRC-08, A-PRC-11, A-PRC-19).
- No warehouse quantity is created or consumed (A-GEN-05, A-PUR-24).

## 10. Approved follow-on rules

A-PUR-26…29 are the decisions. B1a implements recording under A-PUR-28 and A-PUR-29. B1b implements allocations under A-PUR-06, A-PUR-23, A-PUR-28, and A-PUR-29. B1c implements corrections under A-PUR-25, A-PUR-26, A-PUR-27, A-PUR-28, and A-PUR-29. B1d implements the purchase-sourced supplier price under A-PUR-02, A-PUR-10, A-PUR-14, A-PUR-28, and A-PUR-29. B2 reads those allocations for an order and a project. Payments are not implemented.

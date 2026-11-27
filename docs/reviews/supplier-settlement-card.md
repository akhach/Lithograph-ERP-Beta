# Supplier-settlement card

Status: **approved for synthetic testing**. The owner's instruction on 27 November 2026 approved decisions 1 through 4 as A-FIN-44 through A-FIN-47. The register is the rule home. Baseline of the proposal was `ae9c689`. M5e, including its staff screen, stays delivered. This card adds no permission and does not start M6. It does not authorize operational use (A-FIN-28). Where this packet conflicts with an approved rule, the rule wins.

The question is how an order or a project shows a purchase payable when the purchase cost is shared. No approved rule allocates payments, advance applications, or the purchase remainder to orders in proportion to cost. This packet does not invent that rule.

## What the reads already provide

A-DET-09 says the financial column distinguishes selling price, estimated cost, actual cost, customer payments, and supplier settlements, subject to permissions. It does not say that a shared payable is divided among the work that shares the cost.

`GET /api/purchasing/orders/{orderId}/actual-cost` and `GET /api/purchasing/projects/{projectId}/actual-cost` require `work.view_work` and `costs.view_actual`. The service checks both again. An order total is the effective order-target allocations for that order. A project total is the direct project allocations plus the allocations on its current child orders, each counted once (`02` §8.7, A-PRJ-03, A-RPT-05). Overhead and a purchase with no allocation are excluded. The response includes the allocation amount, the purchase id, the supplier name, and the purchase date. A project line also says whether it is direct or a child, and names that child. It does not include the supplier payable, the amount applied, the remainder, another project’s work, or an overhead amount. An empty set is a real allocated total of 0 AMD. A caller without `costs.view_actual` receives neither the amounts nor the purchase links.

Purchase detail requires purchase-read eligibility: `costs.view_actual` or `purchasing.record_purchases` (A-PUR-28). It returns the supplier total, the actual cost, the unallocated remainder, the payable, the applied amount, the remainder, each payment, and each advance application. The applied amount is the effective direct payments plus the unreleased portion of each advance application (A-FIN-27, A-FIN-31, A-FIN-37). The remainder is the payable minus that applied amount. Account ids and names are included only with `finance.view_accounts`. Order and project ids, references, and titles on allocation rows are included only with `work.view_work`. There is no separate supplier-settlement permission. A-FIN-20 decides who sees customer money. It does not decide who sees a supplier settlement.

`costs.view_actual` is already one of the two purchase-read permissions. A caller who can open the actual-cost card can already open the purchase. `purchasing.record_purchases` without `costs.view_actual` can read the purchase and cannot open the order or project actual-cost card. `work.view_work` alone can see the work and neither the actual-cost amounts nor the purchase. `purchasing.view_supplier_prices`, `purchasing.manage_supplier_prices`, `finance.view_customer_money`, and `finance.view_accounts` grant neither purchase read nor the actual-cost card (A-PUR-28, A-FIN-20, P-47).

## The example

One purchase has a supplier total, a supplier payable, and an actual cost of 100,000 AMD. Recoverable tax is unconfirmed, so those three figures match (A-PUR-20, A-PUR-22, A-PUR-23). The cost is allocated 60,000 AMD to order A and 40,000 AMD to order B. Both orders belong to the same project. Nothing is allocated to the project itself, to overhead, or to other work. Effective direct payments are 50,000 AMD. The net advance application is 20,000 AMD. The purchase still owes 30,000 AMD. The 60,000 AMD and 40,000 AMD are cost allocations. They are not payments and they are not debts.

### Order A

- Cost allocated to this order: 60,000 AMD.
- This cost comes from one purchase. That purchase’s supplier payable is 100,000 AMD. Direct payments still in effect are 50,000 AMD. Advance still applied is 20,000 AMD. The purchase still owes 30,000 AMD.
- The 30,000 AMD is the purchase remainder. It is not an amount this order owes. No share of it is calculated for this order.

### Order B

- Cost allocated to this order: 40,000 AMD.
- The same purchase paragraph as order A, including the purchase remainder of 30,000 AMD.
- The 30,000 AMD is the purchase remainder. It is not an amount this order owes.

### Project

- Cost allocated to this project: 100,000 AMD, counted once. 60,000 AMD is on order A. 40,000 AMD is on order B.
- One purchase: supplier payable 100,000 AMD. Direct payments still in effect are 50,000 AMD. Advance still applied is 20,000 AMD. The purchase still owes 30,000 AMD.
- That purchase is listed once. The 30,000 AMD is not added again for order A or for order B.

The 60,000 AMD and 40,000 AMD belong to the work. The payable, the direct payments, the advance still applied, and the 30,000 AMD remainder belong to the whole purchase.

**Approved.** The project lists that purchase once. The child amounts stay in the cost breakdown. They are not a second and third copy of the purchase debt.

## Open decisions

Approved on 27 November 2026 as A-FIN-44 through A-FIN-47. The register is the home of those rules. The recommendations below are the wording that was approved.

### Whether an order may show the whole purchase remainder

The order’s own figure is its allocated cost. The purchase remainder is one figure for the payable.

**Approved.** Show the order’s allocated cost, then the purchase’s payable, effective direct payments, net advance still applied, and remainder, with the sentences in the example. Do not label the order as owing 30,000 AMD. Do not multiply 30,000 AMD by 60 percent or by 40 percent.

### Whether the project lists the purchase once

The project actual-cost read already returns two allocation rows for this purchase. Adding the remainder to each row would show 60,000 AMD of debt.

**Approved.** List the purchase once on the project. Keep the 60,000 AMD and 40,000 AMD as cost lines. Show 30,000 AMD once, as the purchase remainder.

### What this project may show when cost sits outside it

A purchase may also be allocated to another project’s order, or partly to overhead, or partly left unallocated. The project actual-cost read already omits those rows. It does not name them. Purchase detail, when the caller also has `work.view_work`, does name every allocation target. That existing purchase screen is not this card.

Showing the purchase actual cost beside this project’s smaller allocation would let the reader infer an outside amount. The payable can differ from actual cost when recoverable tax is confirmed (A-PUR-22, A-PUR-26), so the payable alone does not reveal that outside amount.

**Approved.** On this project, show only the allocations the project actual-cost read already returns. When the caller may read the purchase, also show that purchase’s payable, effective direct payments, net advance still applied, and remainder, labeled as the whole purchase. Do not name the other work, do not show its amount, and do not add an “allocated elsewhere” line. Do not copy the purchase’s full allocation list onto the card.

### Who may see the settlement figures

There is no approved permission that shows actual cost and hides the purchase. `costs.view_actual` already allows the purchase read.

**Approved.** Add no permission. Show the purchase settlement figures on this card only when the caller may view the work and already has purchase-read eligibility. Omit the card for a caller who can view the work and cannot read a purchase. Do not show 0 AMD in that case. A reader who can see the figures, and this work has no purchase allocation, sees “No purchase is allocated to this work.” That is not a remainder of 0 AMD. A purchase whose applied amount equals its payable shows a genuine remainder of 0 AMD, labeled as the purchase remainder. Do not show account names or balances. The card does not need `finance.view_accounts`.

### What a later money correction changes

These effects are already decided. The card would only display them.

A payment correction changes the effective direct payments and therefore the purchase remainder (A-FIN-31, A-FIN-34). Voiding the 50,000 AMD payment leaves the 20,000 AMD advance applied and a purchase remainder of 80,000 AMD. The 60,000 AMD and 40,000 AMD allocations stay. Actual cost stays (A-FIN-03, A-FIN-13).

Releasing advance still applied increases the purchase remainder by the released amount and increases the advance still available by the same amount (A-FIN-37). Releasing 10,000 AMD of the 20,000 AMD leaves 10,000 AMD still applied and a purchase remainder of 40,000 AMD. The allocations and the actual cost stay. No account movement is written.

A refund of an unused advance reduces the advance still available. It does not change the amount still applied, the purchase remainder, or the actual cost (A-FIN-40, A-FIN-43). The recommended card does not show the unused advance, so that refund changes no figure on the card. Money still applied stays applied until an A-FIN-37 release. A refund of a direct supplier payment is not this card and is not approved here.

None of these records changes the customer receivable, a customer allocation, the settlement state, or work completion (A-FIN-03, A-FIN-13, A-SET-01, A-CMP-01). The card is a read. It does not write any of them.

## Acceptance matrix

The matrix is the bar for a later implementation. It is not a test run, and it is not an authorization to build.

| Case | Required result |
|---|---|
| The example on order A | The order shows 60,000 AMD allocated. The purchase shows payable 100,000 AMD, direct payments 50,000 AMD, advance still applied 20,000 AMD, and remainder 30,000 AMD. The order is not labeled as owing 30,000 AMD. |
| The example on order B | The order shows 40,000 AMD allocated and the same purchase figures once. It is not labeled as owing 30,000 AMD. |
| The example on the project | Cost is 100,000 AMD counted once, with 60,000 AMD on A and 40,000 AMD on B. The purchase and its 30,000 AMD remainder appear once. The remainder is not added a second time. |
| Part of the purchase is outside this project | This project shows its own allocations and, for a purchase reader, the whole purchase’s settlement figures. It does not name or amount the outside work and does not show an “allocated elsewhere” line. |
| The caller can view the work and cannot read a purchase | The settlement figures are absent. The response is not 0 AMD. |
| The caller can read purchases and none is allocated to this work | The card says that no purchase is allocated. It does not say the work owes 0 AMD. |
| The purchase remainder is 0 AMD | The card says the purchase still owes 0 AMD. That zero is the purchase remainder. |
| The 50,000 AMD payment is voided | Direct payments become 0 AMD. The remainder becomes 80,000 AMD. Both allocations and the actual cost stay. Customer settlement and completion stay. |
| 10,000 AMD of the advance application is released | Advance still applied becomes 10,000 AMD. The remainder becomes 40,000 AMD. The allocations stay. No account movement is shown as a new cost. |
| The supplier refunds unused advance | The purchase remainder, the amount still applied, and both allocations stay. |
| A caller who can see customer money and cannot read a purchase | Customer settlement is unchanged. Supplier payable figures stay omitted. |

# Partners, purchasing and designers

## Business partners
Companies and Contacts are separate lists. Contact may link to a company or stand alone.
Client and Supplier are independent roles; either/both. Potential/Established stage is separate from roles and active state.
A company representative is not automatically a personal client.
Company order history and individual personal history must not be mixed. Contact details can filter company history, handled-by-contact history and personal orders.

Client details optimize incoming calls: quickly find previous orders/projects with name, quantity, specifications, unit/total price and status; expand project children.
Quick estimates may reuse previous order structure but use explicitly chosen current prices; historical values remain unchanged. Repeat-order behavior must not copy payment history.
Quick client creation: Company or Individual. Company name is required for company; optional representative is saved as a separate linked contact. Create & select restores the order draft. Duplicate matching should warn, not silently merge distinct businesses. The modal reference alone is valid; its background is rejected.

## Purchasing navigation
Three tabs: Materials & services; Supplier prices; Purchases.
Manual data entry. No warehouse movements in beta.

### Materials and services parameter designer
Users add/remove/rename/reorder parameters by category, for both materials and services.
Types include text, number with unit, choice, dimensions and yes/no. Required/default settings and choice values configurable.
Item record stores values according to its category. The category editor edits field definitions; Edit values edits an item.
Used field removals archive definitions for future use while preserving history. Numeric type/unit changes must not reinterpret historic values.
Fields used by formulas/reports need dependency checks; incompatible changes require a new version or explicit migration.
Paper, printing, binding and signage examples must not become hard-coded universal fields.
Purchase unit/price basis must be explicit, including per-sheet/per-area/per-batch units.

### Supplier prices
Store supplier, item/specifications, source (quotation vs actual purchase), price basis/unit, batch size or quantity range, currency, tax treatment (included/excluded/unknown), date, inclusions/exclusions and notes.
Preserve history rather than overwriting old prices. A purchase-sourced rate links to that purchase.
Compare only meaningful specifications/units/quantities. A batch of 5,000 is not automatically comparable to 10,000.
Use in calculation requires target/order selection and review. Never auto-update old estimates.
Machine/labor internal rates are distinct from supplier quotations.
Price validity and complex quantity-break matching are OPEN.

### Purchases
Supplier/date/currency, one or more items, quantities, unit prices, specifications and total.
Cost assignment to order/project/company overhead or explicitly unallocated; allocations must not exceed allocatable total.
No stock counts or inferred consumption.
New purchase supports Paid now with account and amount, including partial payment. Save purchase+payment atomically; failure must not leave one without the other.
Existing purchase payment settles it without adding a second cost.
Employee-funded purchases may settle an existing expense advance; confirmed personal excess creates a reimbursement obligation.
Existing supplier advances may be applied without a new bank movement.
Shared purchase allocations count once at project rollup. Do not allocate the same amount to both parent project and child order.
Unallocated purchases are not automatically consumed by future jobs.

## Calculator Designer
One order type selects its own calculator template/configuration.
Inputs, reusable material/service fields, formulas and layout are configurable. Proposed designer: components left, form center, selected-field settings right.
Reference example: 200 A5 notebooks, 50 SHEETS per notebook, 80gsm inner paper 1+1 same design, 300gsm front and back covers printed4+4 digitally, wire binding. Inner finished-sheet quantity10,000; cover pieces400 before imposition/waste. These are distinct from press-sheet quantities.
User designs actual pricing; mockup rates are not production assumptions.
Support formula validation, missing-input states, explicit rounding/units, dependency ordering and cycle rejection. Never execute arbitrary user-supplied application code.
Template publication is versioned; orders retain template version and chosen price snapshots. Draft changes cannot rewrite existing orders.
Input/formula function catalog, conditional sections, formula syntax and maximum complexity remain OPEN. Do not promise unrestricted Excel equivalence.
Historical sale-price changes need deliberate action and a history record.

## Reports
Admin creates reusable templates, rather than requiring built-in cost/profit reports.
Sources may include authorized orders/projects/partners/purchases/transactions/employees; expose business relationships, not unrestricted raw SQL.
Designer: choose fields, labels/formats, filters, grouping, sorting, totals, output/layout and template access.
Runner: choose saved template, fill runtime filters, run, inspect, print/export PDF/Excel.
Custom parameters/calculator fields should be selectable where their type/version supports the query.
Enforce data and field permissions on backend execution AND export. Template sharing cannot bypass salary/cost restrictions.
Avoid duplicate sums from one-to-many joins, mixed-currency totals and meaningless aggregate quantities.
Print-layout depth and supported cross-source joins are OPEN; phase delivery explicitly.


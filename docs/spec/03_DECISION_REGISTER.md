# 03 — Decision register

Status: Draft for user review, revision 2.5 — 11 October 2026

This register is the **authoritative home** of every approved beta business rule (§A), every engineering default awaiting confirmation (§B) and every unresolved question (§C). Other documents cite rules by ID.

Source abbreviations:
- **Task** — the user's Task 1 prompt (9 October 2026), rank 1.
- **Task 2** — the user's architecture review (9 October 2026), rank 1. It approved the tenancy decision and required the properties recorded as A-TEC-06…08, A-PRC, A-SET, A-PUR-09 and A-CAL-06. The designs that satisfy them are proposals (P-24…P-34).
- **F1 task** — the user's F1 instruction (9 October 2026), rank 1. It restated the dashboard rule in A-ORD-13 and corrected P-18, P-25…P-27 and P-32. It authorized the F1 scaffold only; it did not approve other proposals.
- **F6 task** — the user's F6 instruction (10 October 2026), rank 1. It resolved Q-22 as A-FIL-01…05. It did not approve other open questions or other proposals.
- **W3 task** — the user's W3 instruction (11 October 2026), rank 1. It resolved the precedence part of Q-08 (A-ORD-14, A-ORD-15) and Q-35 (A-ORD-16), and confirmed P-02 and P-33. Drag-and-drop date targets in Q-08 stay open. It did not approve other open questions or other proposals.
- **W7 task** — the user's W7 instruction (11 October 2026), rank 1. It resolved Q-02 (A-NEW-05). It did not approve other open questions or other proposals.
- **W8 task** — the user's W8 instruction (11 October 2026), rank 1. It resolved the drag-target part of Q-08 (A-ORD-20, A-ORD-21). It did not approve other open questions or other proposals.
- **W9 task** — the user's W9 instruction (11 October 2026), rank 1. It resolved Q-03 (A-PRJ-05, A-PRJ-06). It did not approve other open questions or other proposals. Q-10 and Q-11 stay open.
- **BP00…BP07** — `docs/beta-blueprint/00_…` to `07_…`, rank 2–3. **BP06** is the screenshot register.

Slice IDs (for example `W3`, `M4`) refer to `04_IMPLEMENTATION_PLAN.md`.

When a module specification is written for a slice, the detailed rule moves there and the entry here becomes a pointer.

---

## A. Approved decisions

### A-GEN — Product and scope

| ID | Decision | Source |
|---|---|---|
| A-GEN-01 | Browser-based internal ERP for Lithograph, a printing/design/fabrication business in Armenia. | BP00 |
| A-GEN-02 | **Orders is the main dashboard** (the daily landing screen). | Task, BP00 |
| A-GEN-03 | The beta is a separate workspace and environment. The prerelease repository, databases, backups, environment files and deployment are not modified. A fresh build does not authorize deleting existing data. | Task, BP00 |
| A-GEN-04 | Beta scope includes: orders/projects, partners, users/employees, permissions, gallery previews, checklists, folder links, parameter categories, price history, calculator templates, admin-designed reports, manual purchasing, manual cash/bank and employee settlements. | BP00 |
| A-GEN-05 | **Purchasing is included; warehouse stock movements are deferred** (version 2). Do not infer stock or consumption from purchases. | Task, BP00 |
| A-GEN-06 | No OCR, invoice scanning or import-driven purchasing; data entry is manual. | BP00 |
| A-GEN-07 | **Manual money records do not initiate bank transfers.** No bank integration; "Record payment" records a payment already executed. | Task, BP00, BP03 |
| A-GEN-08 | **No automatic statutory payroll or tax engine.** No automatic Armenian tax rates or filings; accountant-supplied deductions are recorded manually. | Task, BP00, BP03 |
| A-GEN-09 | No dark mode. | BP00 |
| A-GEN-10 | No mandatory built-in cost/profit report templates. | BP00 |
| A-GEN-11 | Loans/funding, salary arrears and refunds must be representable; detailed contractual scheduling is not an approved module. | BP00 |
| A-GEN-12 | No production data migration or deletion without a reviewed plan. | BP04 |
| A-GEN-13 | No automatic import of previous-version business data. Any future import requires its own reviewed plan. Data already entered into the beta is preserved. (Resolves Q-27.) | W1 task |

### A-TEC — Technology and architecture constraints

| ID | Decision | Source |
|---|---|---|
| A-TEC-01 | Modular monolith: C#, ASP.NET Core REST API, EF Core, PostgreSQL, React, TypeScript, Material UI. Exact dependency versions are checked when coding. | Task, BP00 |
| A-TEC-02 | One operational database with explicit module ownership. Cross-module writes may share one database transaction through application services. | Task |
| A-TEC-03 | No microservices, event buses, generic repositories or additional infrastructure without a demonstrated requirement. | Task |
| A-TEC-04 | Do not automatically copy the previous schema; do not automatically discard useful previous code. | Task |
| A-TEC-05 | No prescribed table count. | Task, BP04 |
| A-TEC-06 | Cross-module writes go through a thin coordination layer with explicit placement and dependency direction. It calls module-owned operations in one shared transaction; called operations never commit independently. Ordinary single-module operations stay simple. | Task 2 |
| A-TEC-07 | Module write ownership is enforced beyond constructor-dependency checks; transaction ownership is explicit; row locks follow a deterministic order. | Task 2 |
| A-TEC-08 | Idempotent replay has a defined scope, matches the request payload, is safe under concurrent retries, and re-authorizes the caller before returning a previously recorded result. | Task 2 |

### A-TEN — Deployment and tenancy (resolves Q-01)

| ID | Decision | Source |
|---|---|---|
| A-TEN-01 | One operating company per installation, with its own PostgreSQL database and its own uploaded-file storage. All modules share that database. | Task 2 |
| A-TEN-02 | Company settings represent the single operating company. | Task 2 |
| A-TEN-03 | No shared-database multi-tenancy and no company switching. | Task 2 |
| A-TEN-04 | Companies in Business partners are clients and suppliers, not ERP tenants. | Task 2 |

### A-UI — Shared interface

| ID | Decision | Source |
|---|---|---|
| A-UI-01 | White/light-gray surfaces. Brand primary `#000032` (RGB 0,0,50), accent `#FF3700` (RGB 255,55,0), applied sparingly to primary actions, selection and small accents. Status colors are consistent and independent of brand colors. | BP01 |
| A-UI-02 | The company can upload its logo and choose two RGB brand colors. Use the company's supplied final logo asset; screenshot pixels and generated logos are not a source asset. | BP01, BP06 |
| A-UI-03 | **Company settings has no live preview**: a compact company/branding/defaults form only. | Task, BP00, BP06 |
| A-UI-04 | **Employee avatars use initials and a selectable bright color only**; no photo uploads; uniform small size everywhere. Job positions are not shown on order cards. | Task, BP00, BP01, BP06 |
| A-UI-05 | Technical IDs are secondary and normally hidden in all modules. | BP01 |
| A-UI-06 | Supporting modules use shared tables, forms and panels. The Orders dashboard is not turned into a generic administrative table. | BP01 |
| A-UI-07 | Keyboard focus, labels, validation and readable text are required. | BP01 |
| A-UI-08 | Screenshots are visual references, not complete behavioral specifications. Generated defects (bright-blue buttons, oversized avatars, inconsistent status colors, missing fields) never become requirements. | Task, BP06 |

### A-ORD — Orders dashboard

| ID | Decision | Source |
|---|---|---|
| A-ORD-01 | **The user rejected simplification of Orders and New order.** Full gallery/list behavior, grouping and filters are preserved. | Task, BP01 |
| A-ORD-02 | Gallery is the default view. List view shows more text and no previews. | BP01 |
| A-ORD-03 | Controls: search text; **In progress** toggle (default on); **Assigned to me** toggle (default off) meaning the current user's linked employee is the order's assignee. Grouped project entries use the project assignee (A-ORD-18). | BP01, W3 task |
| A-ORD-04 | Search and filters are preserved when changing view or grouping. Search covers all matching records, not only the loaded page. Page size is 50 or 100. | BP01 |
| A-ORD-05 | In progress OFF: ungrouped gallery/table of all orders, including completed and cancelled; grouping controls hidden; preview and name visibility maximized. | BP01 |
| A-ORD-06 | In progress ON: grouping by **Deadline** or **Status**; list view uses the same groups vertically. | BP01 |
| A-ORD-07 | Each gallery column has its own small scrollbar and the mouse wheel scrolls the hovered column. List view has one main scrollbar. | BP01 |
| A-ORD-08 | Cards show the first image and the assignee avatar. Multiple images appear only in the details carousel. | BP01 |
| A-ORD-09 | Drag-and-drop may change permitted intermediate status/deadline values. It can never mark work finished, paid or fully completed. Project entries in Awaiting payment cannot be dragged. | BP01 |
| A-ORD-10 | Deadline grouping has exactly six groups: **Urgent, Past deadline, Today, Next 7 days, Later, No deadline**. Urgent is a manual flame flag independent of the deadline. Group precedence places each card in exactly one group. There is no Fully completed column in deadline mode. | BP01 |
| A-ORD-11 | Default deadline time is 18:00, Asia/Yerevan. Today is ordered by time. Next 7 days includes tomorrow. | BP01 |
| A-ORD-12 | Finished-but-unpaid work is not presented as production-overdue. | BP01 |
| A-ORD-13 | Status grouping: **Needs clarification, Pricing, In production, On hold, Awaiting payment**. Standalone orders appear in Awaiting payment after their work is finished and while unpaid. **Unpaid projects appear in Awaiting payment regardless of whether their child orders have finished.** Project completion and Awaiting payment eligibility are separate rules. Cancelled records remain outside active production; refund obligations are tracked separately. Completed records appear only in the ungrouped all-orders mode. | BP01, F1 task |
| A-ORD-14 | **Deadline precedence** (resolves the precedence part of Q-08). Urgent wins over overdue. Each order appears in exactly one group. A finished standalone order that is not settled is classified before its urgency and deadline: in Deadline mode it appears only under No deadline, in the subsection "Work finished · Payment pending". Grouping does not rewrite the stored deadline, and that old deadline or urgency does not place the order among active production. A deadline is overdue only when the server clock is later than the deadline instant; at exact equality it has not passed. Buckets use the company time zone. Drag targets are A-ORD-20 and A-ORD-21. | W3 task |
| A-ORD-15 | **Next 7 days** (confirms P-02). Tomorrow through the company-local date seven days ahead, inclusive. Today is ordered by deadline time. The boundaries exercised in tests are local midnight, the following local midnight, local date +7, and local date +8. | W3 task |
| A-ORD-16 | **Awaiting payment projects** (resolves Q-35, option b; confirms P-33). Every non-cancelled project whose settlement is not `settled` appears in Awaiting payment, including `unavailable` and `not_priced`, with the label in A-ORD-17. Whether its child orders are finished does not decide that. A settled project leaves the column even when a child is unfinished. A finished project child leaves In progress and has no payment status of its own. Cancelled orders and projects stay out of the active groups. | W3 task |
| A-ORD-17 | **Dashboard settlement labels.** `unavailable` shows "Payment tracking unavailable". `not_priced` shows "Price not set". `outstanding` shows "Payment outstanding". `settled` shows "Settled". `not_applicable` shows no payment label. The labels are not amounts and do not claim that a payment was recorded. `unavailable` and `not_priced` never show Paid or Completed. Finance is not implemented; the reader still returns `unavailable` for standalone orders and projects. | W3 task |
| A-ORD-18 | **Grouped entries.** Each entry is a record type (`order` or `project`) plus its id. Assigned to me matches the order's assignee for an order entry and the project's assignee for a project entry. Search of a project entry uses that project's title, reference number, and client. In progress off remains the ungrouped list of orders and does not add project entries. | W3 task |
| A-ORD-19 | **Grouped pages.** Authorization, search, and the active filters run before classification and before the page slice. With In progress on, every group is returned, including empty groups. The same page index and page size (50 or 100) slice each group. A group's total is every match in that group; its items are only the current page. The page count follows the largest group total. Deadline columns that have a time sort by that time ascending, then id ascending. Urgent orders with no deadline follow urgent orders that have one. No deadline lists unfinished orders first, newest first, then the payment-pending subsection, newest first. Status groups are newest first. The id is the stable tie-breaker (ascending with an ascending time, descending with newest-first). In progress off ignores grouping and keeps one newest-first page (`created_at` descending, then id descending). Group totals and each group's page are calculated in PostgreSQL; only that page is read into the application. A requested page past the last page is returned as the last page. | W3 task |
| A-ORD-20 | **Deadline drag targets** (resolves the target part of Q-08). A move uses the company time zone and the server clock. Urgent turns urgency on and preserves the deadline. Today sets today's company-local date, preserving the existing time of day, or the company default deadline time when the order has no deadline, and clears urgency. If that time has already passed, the user must choose a remaining time today; cancelling that choice changes nothing. Next 7 days asks for a date from tomorrow through the local date seven days ahead, inclusive, and clears urgency only after that choice is confirmed. Later asks for the local date eight days ahead or later, and clears urgency only after confirmation. No deadline clears both the deadline and urgency. Past deadline asks for a date and time strictly before now, and clears urgency only after confirmation. Equality with now has not passed (A-ORD-14). Cancelling any picker changes nothing. A choice that would no longer land in the chosen group, including after midnight or after the chosen time has passed, is rejected and the order stays where it is. Deadline-mode moves do not change work status. | W8 task |
| A-ORD-21 | **Status drag targets and who may move** (resolves the remaining part of Q-08). Needs clarification, Pricing, In production, and On hold change only the stored work status. Awaiting payment is not a drop target. Status-mode moves do not change the deadline or urgency. Only an authorized editor may move an unfinished, non-cancelled order. Project cards, finished orders, and cancelled orders cannot be moved. The "Work finished · Payment pending" subsection is never a drop target. A dashboard move cannot finish, reopen, cancel, pay, or complete work. A drop into the group that already contains the order changes nothing and does not reorder that group. The same rules apply to a keyboard Move action and to a direct API request. | W8 task |

### A-CMP — Completion, payment state, cancellation

| ID | Decision | Source |
|---|---|---|
| A-CMP-01 | **Standalone orders own customer payments.** A standalone order is complete only when work is finished AND its customer balance is settled. | Task, BP01 |
| A-CMP-02 | **Project orders do not have individual customer payments.** A project order's work can finish without its own payment; customer payments belong exclusively to the project. | Task, BP01, BP03 |
| A-CMP-03 | A project is complete when its work is finished and its customer balance is settled (treatment of cancelled child orders is open: Q-10). | BP01 |
| A-CMP-04 | Only explicit details actions finish work or record payment. Checklist completion never records payment. | BP01 |
| A-CMP-05 | Cancellation removes the order from active production, retains history and the cancellation reason, and may create a separately tracked refund obligation. It never claims a refund was paid. | BP01, BP03 |
| A-CMP-06 | Payment status is derived from valid allocations and adjustments; there is no editable Paid checkbox. | BP01 |
| A-CMP-07 | Work is marked Finished by an explicit action on its details. A standalone order is Completed only when its work is finished and its payment is settled. A project child finishes independently of payment. Authorized reopening requires a reason and preserves payment history. Reopening an order sets its stored work state to In production and records that activity; that target state is the approved choice for Q-09. A project does not store the four production states: reopening it clears the finished timestamp, and the activity records the return to In production. (Resolves Q-09.) | W1 task |

### A-SET — Settlement state

| ID | Decision | Source |
|---|---|---|
| A-SET-01 | Payment status distinguishes at least: **unavailable / not implemented**, **not applicable** (project child orders), **outstanding** and **settled**. Unavailable never implies settled or fully completed. (Value set and derivation: P-30.) | Task 2 |

### A-PRC — Prices and customer obligations

| ID | Decision | Source |
|---|---|---|
| A-PRC-01 | Calculator output, the agreed customer selling price and the customer obligation are separate facts, each with one authoritative owner and explicit transitions. | Task 2 |
| A-PRC-02 | A customer price can be agreed manually without any calculator. | Task 2 |
| A-PRC-03 | Recalculation never silently alters an agreed price or a receivable. | Task 2 |
| A-PRC-04 | Reducing an agreed price below the amount already paid must be supported and handled explicitly (treatment: Q-33). | Task 2 |
| A-PRC-05 | Projects have project-level agreed pricing with a price history. Which figure is authoritative is open (Q-07). | Task 2 |
| A-PRC-06 | The architecture states when a customer receivable is created and records later price changes as linked adjustments, never by overwriting the obligation. (Timing proposal: P-29.) | Task 2 |

### A-DET — Order details

| ID | Decision | Source |
|---|---|---|
| A-DET-01 | The full approved order-details design is preserved (reference `01-order-details-full`, `02-order-financial-integration`). The simplified order details and the smaller three-card financial mockup are not approved replacements. | Task, BP01, BP06 |
| A-DET-02 | Fixed compact header: prominent client, smaller order title, standalone/project relationship, compact type and status, deadline at far right with an adjoining clickable flame (gray off / colored on), Save and the appropriate work-completion action. | BP01 |
| A-DET-03 | **Three columns, each with one independent scrollbar for the entire column**: (1) team, preview, folder links, description; (2) checklist and activity; (3) type-specific calculator and full authorized financial information. | Task, BP01 |
| A-DET-04 | **Per-order team**: 2×2 layout — Owner and Assignee in the first column, Participants and Observers (each may contain several employees) in the second; avatars only; compact editable role assignments. | Task, BP01 |
| A-DET-05 | Preview: upload multiple images, paste a cropped screenshot from the clipboard; first image is used on the gallery card; small preview box with arrows and count; folder links immediately beneath. | Task, BP01 |
| A-DET-06 | Description grows automatically with its text; no manual resize, no internal scrolling. | BP01 |
| A-DET-07 | **Nested checklists**: the checkbox toggles completion; clicking the rest of the row expands details. Items support nested sub-checklists, employee assignments, notes, a folder path and a **separate** filename. Buttons open folders only. Completing a nested item does not expand or mark its parent. | Task, BP01 |
| A-DET-08 | Changing order type changes its calculator template; historical template and price values are retained (exact behavior: Q-12). | BP01 |
| A-DET-09 | Financial column distinguishes selling price, estimated cost, actual cost, customer payments and supplier settlements, subject to permissions. | BP01 |

### A-NEW — New order

| ID | Decision | Source |
|---|---|---|
| A-NEW-01 | **The compact New order drawer is rejected.** The full creation experience is kept. | Task, BP01, BP06 |
| A-NEW-02 | New order supports standalone vs project order, client selection, quick client creation without draft loss, type/calculator, quantity, team, deadline/urgent, description, previews and folders as applicable. | BP01 |
| A-NEW-03 | A project order takes its client from the project. Changing standalone/project membership must not silently move financial history (rules: Q-11). | BP01 |
| A-NEW-04 | The invented background behind the quick-client modal reference is not reused. | BP01, BP06 |
| A-NEW-05 | **New order reuses the full Order details layout** (resolves Q-02). A fixed compact header holds the standalone or project choice, the client or project, the title, the order type, the quantity, the work status, the deadline, and urgency. The left column is the compact team, image upload and paste, folder links, and a growing description. The middle column is an optional manual nested checklist. The right column keeps the calculator space unavailable until its later slice. The actions are Create order and Cancel. After a successful create, the saved order's details open. The compact drawer stays rejected (A-NEW-01). | W7 task |

### A-PRJ — Projects

| ID | Decision | Source |
|---|---|---|
| A-PRJ-01 | Projects collect related orders. Project details use the same three-column family: team/preview/folders/description; center child-order gallery/list with search and New order; right project pricing, shared payments and costs. The layout is A-PRJ-05. | BP01, W9 task |
| A-PRJ-02 | Child-order cards show work state and assignee, not an independent customer payment status. | BP01 |
| A-PRJ-03 | Project actual costs = child-order allocations + direct project allocations, each counted once. | BP01, BP02 |
| A-PRJ-04 | A new project order copies the project's Owner, Assignee, Participants, and Observers as its starting team. An authorized user may then edit that order's team. A later change to the project team does not overwrite existing order teams. (Resolves Q-13.) | W1 task |
| A-PRJ-05 | **Project details keep the full three-column workspace** (resolves Q-03). The header stays fixed. Each column scrolls on its own. The simplified conditional layout is not used. The header shows the client prominently, the title smaller, the reference as secondary text, the deadline and urgency at the right, and Save plus the permitted finish, reopen, and cancel actions. | W9 task |
| A-PRJ-06 | A project shows unfinished, finished, and cancelled child orders as three separate counts. A percentage, when shown, is finished non-cancelled children divided by non-cancelled children (finished plus unfinished). Cancelled children are outside that fraction. That percentage is work progress only. It is not payment and it is not project completion (A-CMP-03). Cancelled-child completion remains Q-10. | W9 task |

### A-NUM — Reference numbers (resolves Q-28)

| ID | Decision | Source |
|---|---|---|
| A-NUM-01 | Order numbers are `ORD-YYYY-NNNNNN` and project numbers are `PRJ-YYYY-NNNNNN`. `YYYY` is the year in the operating company's configured time zone. Order and project sequences are separate, restart at `000001` each year, and never share a counter. A committed number is immutable and unique. Gaps are allowed. A committed number is never reused. | W1 task |
| A-NUM-02 | Identifiers and reference numbers stay secondary in the interface (A-UI-05). No visible partner numbering is required. | W1 task |

### A-FLD — Folder links

| ID | Decision | Source |
|---|---|---|
| A-FLD-01 | Users paste local/network folder paths, with a separate filename field. "Open folder" opens Explorer at the directory only. The system never fakes a successful open, never launches shell text and never exposes unrestricted command execution. | BP01 |

### A-PTN — Business partners

| ID | Decision | Source |
|---|---|---|
| A-PTN-01 | Companies and Contacts are separate lists. A contact may link to a company or stand alone. | BP02 |
| A-PTN-02 | Client and Supplier are independent roles (either or both). Potential/Established stage is separate from roles and from active state. | BP02 |
| A-PTN-03 | A company representative is not automatically a personal client. Company history and personal history are never mixed; contact details can filter company history, handled-by-contact history and personal orders. | BP02 |
| A-PTN-04 | Client details are optimized for incoming calls: find previous orders/projects with name, quantity, specifications, unit/total price and status; expand project children. | BP02 |
| A-PTN-05 | Quick estimates may reuse a previous order's structure but use explicitly chosen current prices; historical values stay unchanged. Repeat orders never copy payment history. | BP02 |
| A-PTN-06 | Quick client creation: Company or Individual. Company name is required for a company; an optional representative is saved as a separate linked contact. "Create & select" restores the order draft. Duplicate matching warns and never silently merges. | BP02 |

### A-CAT — Materials and services catalog

| ID | Decision | Source |
|---|---|---|
| A-CAT-01 | **Materials and services have configurable category parameters**: add, remove, rename, reorder; types text, number with unit, choice, dimensions, yes/no; required/default settings; configurable choice values. | Task, BP02 |
| A-CAT-02 | An item stores values according to its category. The category editor edits field definitions; "Edit values" edits an item. | BP02 |
| A-CAT-03 | Removing a used field archives its definition and preserves history. Numeric type/unit changes never reinterpret historic values. Fields used by formulas or reports need dependency checks; incompatible changes require a new version or an explicit migration. | BP02 |
| A-CAT-04 | Paper, printing, binding and signage examples are not hard-coded universal fields. Purchase unit and price basis (per sheet, per area, per batch…) are explicit. | BP02 |

### A-PUR — Purchasing

| ID | Decision | Source |
|---|---|---|
| A-PUR-01 | Purchasing has three tabs: Materials & services, Supplier prices, Purchases. Manual entry; no warehouse movements. | Task, BP00, BP02 |
| A-PUR-02 | Supplier prices record supplier, item/specifications, source (quotation vs actual purchase), price basis/unit, batch size or quantity range, currency, tax treatment (included/excluded/unknown), date, inclusions/exclusions and notes. History is preserved, never overwritten. A purchase-sourced rate links to its purchase. | BP02 |
| A-PUR-03 | Only meaningfully comparable specifications/units/quantities are compared (5,000 vs 10,000 batch is not automatically comparable). No promise of cheapest-equivalent comparison. | BP02, BP06 |
| A-PUR-04 | Using a price in a calculation requires selecting a target and reviewing it. Old estimates are never auto-updated. Internal machine/labor rates are distinct from supplier quotations. | BP02 |
| A-PUR-05 | A purchase has supplier, date, currency, one or more lines with quantity, unit price, specifications and a total. | BP02 |
| A-PUR-06 | Purchase cost is assigned to an order, a project, company overhead, or explicitly left unallocated. Allocations never exceed the allocatable total. The same amount is never allocated to both a parent project and its child order. Unallocated purchases are not automatically consumed by future jobs. | BP02 |
| A-PUR-07 | New purchase supports **Paid now** (account, amount, partial allowed). Purchase and payment save atomically; a failure leaves neither. | BP02 |
| A-PUR-08 | Paying an existing purchase settles it without adding a second cost. Employee-funded purchases may settle an existing expense advance; confirmed personal excess creates a reimbursement obligation. Existing supplier advances may be applied without a new bank movement. | BP02 |
| A-PUR-09 | Creating a purchase and its supplier payable is atomic, including when no payment is made. | Task 2 |

### A-CAL — Calculator

| ID | Decision | Source |
|---|---|---|
| A-CAL-01 | Each order type selects its own calculator template/configuration. | BP02 |
| A-CAL-02 | Inputs, reusable material/service fields, formulas and layout are configurable by administrators. | BP02 |
| A-CAL-03 | Formula validation, missing-input states, explicit rounding and units, dependency ordering and cycle rejection. Never execute arbitrary user-supplied code. No promise of unrestricted Excel equivalence. | BP02 |
| A-CAL-04 | **Historical calculator versions and selected prices are preserved.** Publication is versioned; each order calculation retains its template version and the chosen price snapshots; draft changes never rewrite existing orders. | Task, BP02 |
| A-CAL-05 | Changing a historical sale price needs a deliberate action and a history record. | BP02 |
| A-CAL-06 | Restricted inputs may be used for server-side evaluation but never leak through DTOs, formulas, validation errors, reports, exports or client-side execution. The approved selling-price calculation remains available to authorized users. (Design: P-32.) | Task 2 |

### A-RPT — Reports

| ID | Decision | Source |
|---|---|---|
| A-RPT-01 | **Reports are admin-designed** reusable templates. | Task, BP02 |
| A-RPT-02 | Sources are authorized business relationships (orders, projects, partners, purchases, transactions, employees); no unrestricted raw SQL. Custom parameters/calculator fields are selectable where type/version supports the query. | BP02 |
| A-RPT-03 | Designer: fields, labels/formats, filters, grouping, sorting, totals, output/layout, template access. Runner: choose template, fill runtime filters, run, inspect, print/export PDF and Excel. | BP02 |
| A-RPT-04 | Data and field permissions are enforced on backend execution **and** export. Template sharing never bypasses salary/cost restrictions. | BP02 |
| A-RPT-05 | No duplicate sums from one-to-many joins, no mixed-currency totals, no meaningless aggregate quantities. | BP02 |

### A-FIN — Cash & Bank and money semantics

| ID | Decision | Source |
|---|---|---|
| A-FIN-01 | **Simplified finance remains approved**: Cash & Bank has three tabs — Transactions, Accounts, Employees — with one adaptive transaction panel and one reusable details/action panel. Salary preparation, advance settlement and balance checking are contextual actions, not top-level pages. Selecting an account or employee reveals local history in place. | Task, BP00, BP03 |
| A-FIN-02 | Contextual actions from orders, projects and purchases create the same transaction records, never copies. | BP03 |
| A-FIN-03 | Estimates, obligations, actual money movements, allocations and corrections are distinct records. Actual cost is not money paid. Customer receipts do not reduce recorded costs. Salary expense is not recreated on each payment. Internal transfers are not income/expense. Opening balance is not revenue. | BP03 |
| A-FIN-04 | Accounts are currency-specific cash boxes or bank accounts with an explicit opening amount and date. Cash/bank method follows the account. | BP03 |
| A-FIN-05 | An internal transfer has linked out/in legs saved atomically; any fee is separate; an in-transit amount is represented explicitly, never as an increase in both accounts. | BP03 |
| A-FIN-06 | Decimal amounts with defined currency precision; no floating point. Currencies are never summed without an explicit conversion basis. | BP03 |
| A-FIN-07 | Double-click/retry protection and concurrent balance/remaining-amount checks are server-side. | BP03 |
| A-FIN-08 | Posted corrections preserve the original and link reversals/replacements with reasons. A correction does not initiate a real refund. Drafts do not affect posted balances. | BP03 |
| A-FIN-09 | Client payments: unlimited partial payments; one obligation can receive cash and bank payments over time; a payment may be allocated across valid obligations of the same client and is never over-allocated; unassigned client advances remain explicitly unapplied. | BP03 |
| A-FIN-10 | Derived customer balance uses valid payments, applied advances, refunds and authorized sale adjustments, not a naive paid ≥ price check. | BP03 |
| A-FIN-11 | Refunds never exceed the eligible approved amount/remaining refundable receipts; partial refunds are supported. | BP03 |
| A-FIN-12 | Cash collected from a client by an employee settles the client once; the later hand-over to the cash box is not another customer receipt (custody details: Q-17). | BP03 |
| A-FIN-13 | A purchase establishes cost and payable. Payments and advance applications settle it and never create cost again. Deposits before purchase are supplier advances. No allocation over the remaining eligible amount or across unrelated suppliers. Supplier refunds are incoming movements linked to their credit/advance. Unpaid suppliers do not block production completion. | BP03 |
| A-FIN-14 | Employee balances are four separate categories, never automatically netted: salary due by period, unapplied salary advances, outstanding expense advances, approved reimbursements due. | BP03 |
| A-FIN-15 | Expense advance: settled against purchases; personal contribution recorded explicitly; returned cash is a new incoming movement; expense approval without cash is not an account transaction; settlement may be partial (50,000 advance, 45,000 purchases ⇒ 5,000 held; returning 5,000 closes it). | BP03 |
| A-FIN-16 | Salary: base + overtime (hours × rate) + job-based pay (additive unless explicitly replacing) + bonuses − manually supplied deductions = net. Approval records the obligation; payment records money. Applied advances reduce remaining salary without moving money again. Arrears stay attached to their periods; default allocation oldest first, editable; excess is never silently a future advance. | BP03 |
| A-FIN-17 | Funding/capital, loans, principal repayment, interest and equipment purchases are distinguishable from sales and ordinary expenses. No general-ledger product is built from this requirement. | BP03 |
| A-FIN-18 | Balance check: record counted cash or statement balance at a cutoff, compare with the recorded balance, save the result. A discrepancy never silently posts an adjustment; adjustments are explicit, authorized and carry a reason. | BP03 |

### A-ACC — Users, employees, permissions

| ID | Decision | Source |
|---|---|---|
| A-ACC-01 | Username/password login; no email requirement. | BP04 |
| A-ACC-02 | First-run director setup creates a protected full-access role holder. No hard-coded, shared or default password. Credentials from the design conversation are never placed in seeds, examples or documents. | BP04 |
| A-ACC-03 | The director creates users, assigns permissions and resets credentials. The last usable full-access account cannot be removed or deactivated. | BP04 |
| A-ACC-04 | Employees and login accounts are independent, optionally linked records. Employee active status and login active status are separate. | BP00, BP04 |
| A-ACC-05 | Current employees: Aram Khachatryan (CEO, AK, orange), Samvel Martirosyan (CTO, SM, violet), Artyom Tsaturyan (CDO, AT, teal), Suren Gasparyan (Project manager, SG, pink). | BP00 |
| A-ACC-06 | **All four current employees can view selling prices and calculate** incoming orders. | Task, BP00 |
| A-ACC-07 | **Other permissions are not invented from job titles**; they require explicit assignment. Roles are reusable permission sets, not employment titles. Screenshot role mappings are illustrative. | Task, BP00, BP04 |
| A-ACC-08 | Authorization is backend-enforced for actions, rows and fields, and covers API responses, reports and exports. Hiding a component is not authorization. Actions such as post, correct, export and design may need distinct permissions. | BP02, BP04 |
| A-ACC-09 | Order team membership does not grant finance access. Being an account's responsible person does not grant account permissions. | BP04 |

### A-FIL — Image files (resolves Q-22)

| ID | Decision | Source |
|---|---|---|
| A-FIL-01 | Image files are stored in a dedicated directory configured for that installation. The directory is outside the public web root and outside Git. | F6 task |
| A-FIL-02 | The only accepted image formats are JPEG, PNG and WebP. The format is the file content, not its name or the type the browser sends. | F6 task |
| A-FIL-03 | One image is at most 10,485,760 bytes (10 × 1024 × 1024). | F6 task |
| A-FIL-04 | The same image may be uploaded again. Each upload is its own file record. | F6 task |
| A-FIL-05 | A backup of an installation includes the database and the image directory from the same moment. Restoring only one of them is not a consistent restore. | F6 task |

---

## B. Proposed defaults (engineering proposals awaiting confirmation)

Each default is reversible unless stated. "Confirm by" is the slice before which the user should confirm or override it. **Silence never approves a proposal that embodies a business choice** (for example P-12, P-29, P-31, P-33, P-34); such a proposal must be confirmed explicitly before its slice. Routine engineering choices inside a slice the user has authorized may proceed and are reported in the slice report.

| ID | Proposal | Confirm by |
|---|---|---|
| P-01 | UI tokens: avatar 28 px, standard controls 36 px, body text 14 px (blueprint-proposed, adjustable). | F2 |
| P-02 | "Next 7 days" = tomorrow through local date + 7 inclusive, in the company time zone; fixed in tests with a controlled clock. Confirmed by the W3 task (A-ORD-15). | W3 |
| P-03 | In progress OFF ordering: newest first. | W2 |
| P-04 | Architecture as in `02_ARCHITECTURE_PROPOSAL.md` (revision 2): four backend projects with module folders, one EF Core `DbContext`, one PostgreSQL schema per module plus `platform`, module ranks defining dependency direction. | F1 |
| P-05 | Reuse the prerelease session model (random token in an HttpOnly cookie, only a hash stored server-side) and add an explicit CSRF defense review. | F3 |
| P-06 | First-run setup creates username `director` (changeable later), as in the prerelease. | F3 |
| P-07 | No business data in migrations. The director enters the four employees and their users through the UI. One reusable role (working name "Order pricing") containing exactly "view selling prices" and "use calculator" is created and assigned explicitly to all four users; nothing else is granted by default. | F5 |
| P-08 | Store instants as UTC `timestamptz`. Deadlines are instants shown and grouped in Asia/Yerevan. Financial transaction date (local business date) is separate from the recording timestamp. | W1 |
| P-09 | Optimistic concurrency token on every editable aggregate (order, project, template draft, report template, agreed price); stale writes return 409 with a stable error code. Balance-sensitive checks additionally take row locks in the P-26 order. | W1 |
| P-10 | *Superseded by P-27* (idempotency design). | — |
| P-11 | History is kept in module-owned records (order/project activity entries, financial reversal links, template version history, role/permission change entries). No generic event store or audit-log framework. | W4 |
| P-12 | Until payment recording exists (before M4), the settlement state of every standalone order and project is `unavailable`. A finished standalone order is placed in Awaiting payment and never becomes Completed or shows Paid. Confirmed for that behavior by the W3 task. The visible label is A-ORD-17. | W1 |
| P-13 | Stored order lifecycle = work state (Needs clarification, Pricing, In production, On hold), `work_finished_at`, cancellation. "Awaiting payment" and "Completed" are **derived** from work finished + settlement state (P-30). Reopening is A-CMP-07: an order returns to In production. | W1 |
| P-14 | Until Q-11 is answered, moving an order between standalone and project is rejected when the order has any agreed price, customer payment, cost allocation or calculation result. | W1 |
| P-15 | Project totals (costs, payments, progress) are derived by query; no stored rollup columns. | W9 |
| P-16 | Report runner: forbidden fields are removed from results and exports with a visible notice; filters, sorts and groupings on forbidden fields are rejected (prevents inference). | R1 |
| P-17 | Browser verification viewports 1920×1080 and 1366×768 until breakpoints are decided (Q-24). | F2 |
| P-18 | Separate beta databases `lithograph_beta_dev` and `lithograph_beta_test` on the local PostgreSQL server, created by the user; connection strings only in user secrets or environment variables, never in tracked files. Any destructive test reset requires all of: explicit `Testing` host environment; a separately configured test connection setting (not the application's development setting); database name exactly `lithograph_beta_test`; target different from the development database. A name suffix alone is insufficient. | F1 |
| P-19 | Initialize a Git repository in the beta workspace at F1; no remote until the user chooses one. | F1 |
| P-20 | Test stack: xUnit with real-PostgreSQL integration tests and a controllable clock (prerelease pattern); Vitest + React Testing Library for components; Playwright for browser evidence. Adding each package needs the dependency approval in PR-02. | F1 |
| P-21 | *Superseded by A-FIL-01…05.* | — |
| P-22 | Money columns `numeric(18,2)` with a per-currency precision table; display rounding per currency. Subject to Q-32. | M1 |
| P-23 | Cash accounts cannot go negative (blueprint-proposed). Bank overdraft remains Q-20. | M1 |
| P-24 | **Coordination layer and command runner** (`02` §4, §5.1): workflows in `Application/Coordination` call module operation interfaces in ascending module rank; modules never call workflows; the command runner is the only code that begins or commits a transaction; module operations receive a `CommandContext`, flush within it, and never commit. Coordinated commands: record purchase, correct purchase amount, agree/accept/change order price, agree project price, cancel order or project. | F3 |
| P-25 | **Write-boundary enforcement** (`02` §5.3), introduced with the first writes (F3): module-owned operations; no cross-module navigation properties; tracked-write validation in a `SaveChangesInterceptor` (active module scope, runner-owned transaction); bulk writes and raw DML only in allow-listed, reviewed module-owned methods, guarded by a source-scan test — these bypass tracked-write validation, a stated limitation; architecture and integration tests. No SQL-text parsing. Cross-schema foreign keys are kept in either rank direction and configured centrally without navigations; opaque references only with a recorded justification (`02` §3.2). Per-module database roles deferred as optional hardening. | F3 |
| P-26 | **Deterministic lock acquisition** (`02` §5.4): a command acquires its whole lock plan before its first write, in the order module rank → documented entity order → ID ascending, through one helper that asserts the order; business write order is separate. Deadlocks are reduced, not eliminated; deadlock and lock timeout return a retryable 409. | F3 |
| P-27 | **Idempotency** (`02` §6): client UUID per user intent; scope (actor, command type, key); SHA-256 fingerprint of the canonical bound command preserving string content exactly; mismatched payload → 422; claim with `INSERT … ON CONFLICT DO NOTHING RETURNING` inside the command's transaction, and when another request owns the committed key, roll back and look it up separately; only committed successes replay; replay re-runs endpoint authorization and rebuilds the response with current field permissions; non-financial records expire after 7 days, financial records never expire; financial posting rows also carry the key under a unique index in the owning module. | P1 |
| P-28 | **Price ownership** (`02` §8.1–8.2): calculation results owned by Calculation and immutable; agreed customer prices owned by Work as versioned records (source manual or calculation result id, reason required after the first); receivables owned by Finance as obligations whose amount is the sum of linked adjustments. Saving a calculation never writes the agreed price; changing order type leaves earlier results as history. | S1 |
| P-29 | **Receivable timing**: a customer receivable is created when the first agreed price is recorded for a standalone order or project; each later agreed-price change adds an adjustment equal to the delta, in the same transaction, linked to the price version. Alternative for the user: create it when work is finished. | S1 |
| P-30 | **Settlement state values**: `unavailable`, `not_applicable`, `not_priced`, `outstanding`, `settled`, derived as in `02` §9.1. Only `settled` (with work finished) yields Completed. | W1 |
| P-31 | The settlement state value (not amounts) is visible to anyone who may view the order, because dashboard grouping depends on it; amounts and payment history require `customer_money`. | M4 |
| P-32 | **Calculator security** (`02` §10.3): server-only evaluation including live feedback; sensitivity classes are independent permissions; a derived field requires the union of its dependencies' classes, except explicitly authorized released outputs (such as the proposed selling price), validated at publish; design permission alone never exposes restricted rate values or stored defaults; runtime DTOs, errors, reports and logs never carry restricted elements. Details in C5. | C5 |
| P-33 | A finished project child order leaves In progress immediately (its settlement state is `not_applicable`); the project carries Awaiting payment. Confirmed by the W3 task (A-ORD-16). | W3 |
| P-34 | Users without supplier-price access can calculate when the template binds default rate sources; otherwise the result is "awaiting price selection" by an authorized user, without revealing the missing price. Subject to Q-26. | C7 |

---

## C. Unresolved questions

Questions are not reasons to stop unrelated work. Each must be answered before its schema or irreversible behavior is implemented. Options are listed for information; **no option is pre-selected** where the user reserved the choice.

### C0. Resolved

| ID | Question | Resolution |
|---|---|---|
| Q-01 | Tenancy: one company per deployment or several sharing one deployment? | **Resolved by Task 2**: one company per installation with its own database and file storage (A-TEN-01…04). |
| Q-09 | Status vs production completion: automatic full-completion trigger after settlement; reopening a finished or completed order. | **Resolved by the W1 task** (A-CMP-07): Finished is an explicit action. Standalone Completed requires finished work and settled payment. Project children finish independently of payment. Reopening requires a reason, preserves payment history, returns an order to In production, and records activity. There is no editable Paid checkbox. |
| Q-13 | Owner/assignee inheritance from project to child orders, and who may override. | **Resolved by the W1 task** (A-PRJ-04): a new project order copies Owner, Assignee, Participants, and Observers. The order team can then be edited. Later project-team changes do not overwrite it. |
| Q-22 | Attachment storage location, size/type limits, duplicate handling, backup coverage of files. | **Resolved by the F6 task**: dedicated configurable directory outside the web root and Git; JPEG, PNG and WebP only; maximum 10,485,760 bytes; duplicate uploads kept as separate records; backups include the database and the stored files (A-FIL-01…05). |
| Q-27 | Will any prerelease data ever be imported into the beta? | **Resolved by the W1 task** (A-GEN-13): no automatic import. A future import needs its own reviewed plan. Data already entered into the beta stays. |
| Q-28 | Human-facing number formats for orders, projects and partners. | **Resolved by the W1 task** (A-NUM-01…02): `ORD-YYYY-NNNNNN` and `PRJ-YYYY-NNNNNN`, year from the company time zone, separate yearly sequences from `000001`, immutable, gaps allowed, committed numbers never reused. Identifiers stay secondary. No visible partner numbering. |
| Q-08 precedence | Where do urgent, overdue, and finished-unpaid orders sit when more than one deadline group could apply? | **Resolved by the W3 task** (A-ORD-14, A-ORD-15): urgent wins over overdue; each order is in one group; a finished unsettled standalone order sits under No deadline in "Work finished · Payment pending" and keeps its stored deadline. Drag targets were later resolved by the W8 task (A-ORD-20, A-ORD-21). |
| Q-08 | Deadline drag targets for broad buckets, and removing urgency by drag. | **Resolved by the W8 task** (A-ORD-20, A-ORD-21). |
| Q-03 | Does the Orders rollback also apply to Project details? Full layout (`03-project-full`) vs simplified conditional (`04-project-simplified-conditional`). | **Resolved by the W9 task** (A-PRJ-05, A-PRJ-06): keep the full three-column workspace, a fixed header, and an independent scrollbar in each column. The simplified layout is not used. |
| Q-35 | Does a project whose settlement state is `unavailable` or `not_priced` count as unpaid for Awaiting payment? | **Resolved by the W3 task** (A-ORD-16, option b): every non-settled, non-cancelled project appears, with the label in A-ORD-17. A settled project leaves that column even if a child order is unfinished. |

### C1. Blocking the first implementation stage (Stage F)

Only F1 has no unresolved business question. Q-22 is resolved (A-FIL-01…05). Other Stage F slices need the proposals listed in their prerequisites. Prerequisites (actions, not business decisions):

| ID | Prerequisite | Needed by |
|---|---|---|
| PR-01 | User creates the beta PostgreSQL databases (dev and test) and stores connection strings in user secrets (P-18). The agent must not handle or print credentials. | F1 (health check), F3 |
| PR-02 | User approves installing the baseline packages: .NET SDK templates, EF Core + Npgsql provider, ASP.NET Core test host, xUnit; React, React DOM, React Router, Material UI + Emotion, Vite, TypeScript, a linter/formatter; Vitest/Testing Library; Playwright. Versions are checked at install time. | F1 |

Stage F also needs P-04 and P-18…P-20 (F1) and P-24…P-26 (F3) accepted or amended.

### C2. Can wait — required before a specific later slice

| ID | Question | Required before |
|---|---|---|
| Q-02 | Final full New order layout. The compact drawer is rejected and the quick-client background is invalid; no reliable final screenshot exists. Written behavior (A-NEW-02) stands; the layout needs confirmation. | **Resolved by the W7 task** (A-NEW-05): New order reuses the full Order details layout. The header holds standalone or project choice, client or project, title, type, quantity, status, deadline, and urgency. The columns are team, images, folders, and description; an optional nested checklist; and the calculator space, which stays unavailable until its later slice. Create order and Cancel are the actions. Success opens the saved order. |
| Q-03 | Does the Orders rollback also apply to Project details? Full layout (`03-project-full`) vs simplified conditional (`04-project-simplified-conditional`). | **Resolved by the W9 task** (A-PRJ-05, A-PRJ-06). |
| Q-04 | Money record model: operational sub-ledger (typed movements, obligations and allocations) vs a double-entry foundation. Determines how obligations, adjustments, allocations and reversals are represented. Now needed earlier because the receivable (S1) and supplier payable (B1) are created before payment recording. | S1 |
| Q-05 | **Tax treatment**: behavior of included/excluded/unknown tax on supplier prices and purchases, whether recoverable tax is part of cost, and whether agreed customer prices and receivables are stated with or without tax. Do not infer Armenian statutory rules from mockup amounts. | C3 (field semantics), S1 (customer price), B1 (cost and payable amounts) |
| Q-06 | **Currency conversion**: reporting currency, conversion source and effective date, FX differences, rounding. Until answered, every total stays per currency and cross-currency allocation is rejected. | First feature that needs a cross-currency total or allocation (M4, R1) |
| Q-07 | **Project-price authority** (A-PRC-05). Options, none chosen (detail and consequences in `02` §8.5): **A** child-price sum — each child has an agreed price, the project price is their total; **B** separately agreed project total — children have no customer price; **C1** child-price sum plus project-level adjustment lines with reasons; **C2** agreed project total with informational child shares that must sum to it. Also decide how cancelling a child changes the project price. | S2 (and the W9 pricing card) |
| Q-08 | Deadline drag targets for broad buckets (what date/time a drop into "Next 7 days" or "Later" sets) and removing urgency by drag. Precedence is resolved (A-ORD-14). | **Resolved by the W8 task** (A-ORD-20, A-ORD-21). |
| Q-10 | Cancelled child orders and project completion; cancellation charges; what happens to the receivable on cancellation (written down to zero, kept at a cancellation charge, or left for manual decision); who authorizes refunds. | M6, project completion in M4 |
| Q-11 | Standalone/project reassignment when agreed prices, payments, costs or calculations exist. (P-14 rejects it meanwhile. W1 does not implement a move.) | Lifting P-14 |
| Q-12 | Changing order type on an order with saved calculation results: earlier results stay as history (P-28); remaining question is how the old calculation is presented and whether the agreed price prompts review. | C7 |
| Q-14 | Supplier quotation validity, quantity-break matching and price-basis conversions. | C3 (validity fields), C7 (price selection) |
| Q-15 | Beta formula function catalog, safe expression syntax, tables/conditionals, maximum complexity, behavior when a referenced parameter changes. | C4 |
| Q-16 | Report print-layout depth, supported cross-source relationships, aggregation rules. | R1 |
| Q-17 | Client cash held by an employee: custody accounts and hand-over representation. | M7 (or M4 if needed earlier) |
| Q-18 | Partial purchase settlement from multiple funding sources in one operation. | M5 |
| Q-19 | Salary cost allocation to jobs (without duplicating estimates or expenses), advance timing, closed periods, retroactive corrections. | M8 |
| Q-20 | Bank overdraft policy, in-transit transfers, reconciliation granularity. | M1, M2, M9 |
| Q-21 | Funding/loan/lease principal and interest recording vs schedules. | M10 |
| Q-23 | Windows Explorer integration: an explicitly installed protocol handler/helper, or path-copy only. | W10 |
| Q-24 | Backup/deployment ownership, supported browsers and window sizes, performance targets. | Z1 (browsers/sizes: F2 uses P-17 meanwhile) |
| Q-25 | Exact finance, purchasing, salary and administration permissions for each current employee (default: unassigned). | M1 and later |
| Q-26 | Does "calculate" (A-ACC-06) include seeing estimated-cost fields inside the calculator, or only inputs and the selling price? May users without supplier-price access rely on template default rate sources, or must an authorized user select prices (P-34)? | C7 |
| Q-32 | Currency display/rounding precision for AMD and any other currencies in use. | M1 |
| Q-33 | **Price reduced below the amount already paid** (A-PRC-04): which treatments are allowed for the excess — client credit (unapplied advance), refund due, or both with a choice at the time — and who decides. Until answered, such reductions are rejected with a clear message (`02` §8.4). | M4 |
| Q-34 | Who may agree and change customer prices (`sales.agree_price`)? Viewing prices and calculating (A-ACC-06) do not imply it. Default: unassigned, granted explicitly by the director. | S1 |

### C3. Can wait — not tied to an early slice

| ID | Question | Notes |
|---|---|---|
| Q-29 | Which events appear in order/project activity (reference shows checklist updates, file added, status changed). W4 starts with status, deadline, urgency, team, checklist completion and attachments. | Extendable without migration risk |
| Q-30 | Is row-level data scope needed (the permissions reference shows "Data scope: All orders and projects")? Until answered, all access is all-rows within granted permissions. | Additive later |
| Q-31 | Original Lithograph logo file. Until supplied, the shell shows a text wordmark. | F7 uses the uploaded file |

# 03 — Decision register

Status: Draft for user review, revision 3.19 — 16 October 2026

Revision 3.19: the movement-foundation preparation recorded P-50, P-51, and P-52. It did not approve them. Q-20, Q-25, and Q-32 stay open except for the portions already approved. Movement posting is not implemented. A project estimated-cost card staying not derived is separate from A-PRC-19: the project selling price is the Director-approved total and is not derived from child calculations. B1c implements purchase corrections, including A-PUR-26 and A-PUR-27. B2, including A-CAL-24, is implemented.

Revision 3.18: the M1a task confirmed P-44, P-45, P-46, and the view and management parts of P-47. It resolved Q-49 and Q-50. P-48 is not approved. `finance.post_account_movements` is documented and is not in the catalog. Q-20, Q-25, and Q-32 stay open except for the portions named in those approvals. M1a records accounts and opening amounts. It does not post movements, transfers, corrections, payments, employee settlements, or reconciliation.

Revision 3.17: the M1 preparation task recorded recommendations P-44…P-49 in `modules/finance.md`. It did not approve them. Q-20, Q-25, Q-32, Q-49, and Q-50 stayed open at that revision. No accounts or movements were implemented. B2 and A-CAL-24 are unchanged.

Revision 3.16: the estimated-cost designation task approved A-CAL-24. A template version may name at most one calculated number as its total estimated cost. That designation is separate from the `estimated_cost` visibility class and from `ForCustomerPrice`. The order card reads the saved designated output and does not calculate it again. A project estimated-cost card stays not derived. The project selling price remains the separately approved total (A-PRC-19). Payments are not implemented. Quantity-break matching, basis conversion, and Q-06 stay open.

Revision 3.15: B2 shows job cost from existing allocation records. It adds no business rule. No saved calculator output is designated as an estimated-cost total, so B2 does not invent one. `ForCustomerPrice` remains the selling-price designation (A-CAL-15). `estimated_cost` remains a visibility class (A-CAL-20). A project selling price is still not derived from child estimates (A-PRC-19). Payments are not implemented. Quantity-break matching, basis conversion, and Q-06 stay open.

Revision 3.14: the purchase-price calculator task approved A-PUR-30. A purchase-sourced supplier price may be selected manually as a third calculator source. It is not ranked against a quotation or an internal rate. Quantity-break matching, basis conversion, and Q-06 stay open. Purchase totals, allocations, payables, customer agreed prices, receivables, and payments are unchanged.

Revision 3.13: the B1d task recorded an explicit purchase-sourced supplier price under the approved rules. It adds no business rule. B2 and payments were not implemented at that revision. Quotation semantics, saved calculation snapshots, customer agreed prices, and calculator rate selection are unchanged. Quantity-break matching, basis conversion, and Q-06 stay open.

Revision 3.12: the B1c task implemented immutable purchase corrections under the approved rules. It adds no business rule. B1d, B2, and payments were not implemented at that revision. Quotation semantics, saved calculation snapshots, and customer agreed prices are unchanged. Quantity-break matching, basis conversion, and Q-06 stay open.

Revision 3.11: the B1b task implemented cost allocations under the approved rules. It adds no business rule. B1c, B1d, B2, and payments were not implemented at that revision. Quotation semantics, saved calculation snapshots, and customer agreed prices are unchanged. Quantity-break matching, basis conversion, and Q-06 stay open.

Revision 3.10: the B1a task resolved Q-45, Q-46, Q-47, and Q-48 (A-PUR-26…29). B1a records a purchase and one supplier payable. B1b, B1c, B1d, and payments were not implemented at that revision. Quotation semantics, saved calculation snapshots, and customer agreed prices are unchanged. Quantity-break matching, basis conversion, and Q-06 stay open.

Revision 3.9: the B1 preparation task resolved the purchase part of Q-05 (A-PUR-20…25). Quotation semantics, saved calculation snapshots, and customer agreed prices are unchanged. Later confirmation against existing allocations (Q-45), a correction below existing allocations (Q-46), who may confirm recoverable tax and post corrections (Q-47), and purchase currency, scale, and rounding (Q-48) stay open. Quantity-break matching, basis conversion, and Q-06 stay open. No implementation and no migration.

Revision 3.8: the C7c acceptance-recovery correction adds no business rule. Whether an earlier calculation or a calculation for a previous order type may be accepted remains unresolved. Those requests stay temporarily rejected. Quantity-break matching, basis conversion, recoverable-tax treatment, and Q-06 stay open.

Revision 3.7: C7c is implemented. It adds no business rule. Whether an earlier calculation or a calculation for a previous order type may be accepted is not decided. Quantity-break matching, basis conversion, recoverable-tax treatment, and Q-06 stay open.

Revision 3.6: the C7b integrity correction adds no business rule. C7c was not implemented at that revision. Quantity-break matching, basis conversion, recoverable-tax treatment, and Q-06 stay open.

Revision 3.5: C7b is implemented. It adds no business rule. C7c is not implemented. Quantity-break matching, basis conversion, recoverable-tax treatment, and Q-06 stay open.

Revision 3.4: the C7a task resolved Q-12, Q-26, Q-42(b), and Q-44 (A-CAL-20…23), confirmed P-34, and recorded the C7 portion of Q-14 (A-PUR-19). Quantity-break matching, basis conversion, recoverable-tax treatment, and Q-06 stay open. C7 is split into C7a, C7b, and C7c. C7b and C7c were not implemented at that revision.

Revision 3.3: Q-42(a) is resolved (A-CAL-19). Q-42(b) was open at that revision. C6 was not implemented.

Revision 3.2: the C5 task confirmed P-32 and resolved Q-39, Q-40, Q-41, and Q-43 (A-CAL-15…18). Template versions are implemented. Q-44 stays open. C6 and C7 are not implemented.

Revision 3.1: the C4 task resolved Q-38 and confirmed P-39…P-43 with the amendments on those rows. A-CAL-07 now names 17 functions. The formula engine is implemented.

Revision 3.0: the calculator review task approved fractional supplier quantities (A-PUR-18) and resolved Q-15 (A-CAL-07…14). Exact engine mechanisms were then proposals P-39…P-43, with detail in `modules/calculation.md`. The C4 task later confirmed those proposals as amended. Q-39…Q-44 stay open.

Revision 2.9: the C3 task resolved the C3 portions of Q-05, Q-14, and Q-32 (A-PUR-10…17). Recoverable-tax cost treatment stays open for B1. Quantity-break matching and price-basis conversion stay open for C7. Display rounding for currencies other than AMD stays open. Customer agreed prices stay AMD-only (A-PRC-15).

Revision 2.8: the S2 task resolved Q-07 as option B (A-PRC-19) and confirmed P-38. A-PRC-05 and A-PRC-14 cite that decision. Q-10, Q-11, Q-33, the supplier part of Q-05, and currencies other than AMD stay open.

Revision 2.7: the S1 task resolved the AMD part of Q-32, Q-36, and Q-37, and confirmed P-35 and P-36 (A-PRC-15…18). P-37 records the S1 concurrency and lock rule. It does not change A-PRC-07…14.

Revision 2.6: the finance review task resolved Q-04, the customer part of Q-05, and Q-34, and confirmed P-28, P-29, and the financial part of P-27 (A-PRC-07…14). Q-32 now has an AMD part required before S1. Q-36 and Q-37 were added. P-35 and P-36 were proposed.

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
- **Finance review task** — the user's financial foundation review (12 October 2026), rank 1. It resolved Q-04, the customer part of Q-05, and Q-34, and confirmed P-28, P-29, and the financial part of P-27 (A-PRC-07…14). It did not approve other open questions or other proposals. Q-07, Q-10, Q-11, Q-32, Q-33, and the supplier part of Q-05 stay open.
- **S1 task** — the user's S1 instruction (12 October 2026), rank 1. It resolved the AMD part of Q-32, Q-36, and Q-37, and confirmed P-35 and P-36 (A-PRC-15…18). It confirmed the engineering rule P-37. It did not approve other open questions or other proposals. Q-07, Q-10, Q-11, Q-33, the supplier part of Q-05, and currencies other than AMD stay open.
- **S2 task** — the user's S2 instruction (12 October 2026), rank 1. It resolved Q-07 as option B (A-PRC-19) and confirmed P-38. It did not approve other open questions or other proposals. Q-10, Q-11, Q-33, the supplier part of Q-05, and currencies other than AMD stay open.
- **C3 task** — the user's C3 instruction (12 October 2026), rank 1. It resolved the C3 portions of Q-05, Q-14, and Q-32 (A-PUR-10…17). It did not resolve recoverable-tax cost treatment, quantity-break matching, price-basis conversion, or display rounding for currencies other than AMD.
- **Calculator review task** — the user's calculator foundation review (12 October 2026), rank 1. It approved fractional supplier quantities (A-PUR-18) and the calculator rules A-CAL-07…14, which resolve Q-15. It did not approve P-39…P-43 or answer Q-05, Q-06, Q-12, Q-14, Q-26, or Q-38…Q-44. The C4 task later resolved Q-38 and confirmed P-39…P-43 as amended. The C5 task later confirmed P-32 and resolved Q-39, Q-40, Q-41, and Q-43. The C5 correction later resolved Q-42(a) (A-CAL-19). The C7a task later resolved Q-12, Q-26, Q-42(b), and Q-44, confirmed P-34, and recorded A-PUR-19.
- **C7a task** — the user's C7a instruction (15 October 2026), rank 1. It resolved Q-12, Q-26, Q-42(b), and Q-44 (A-CAL-20…23), confirmed P-34, and recorded the C7 portion of Q-14 (A-PUR-19). It did not resolve recoverable-tax treatment, quantity-break matching, basis conversion, or Q-06. C7b and C7c were not authorized.
- **B1 preparation task** — the user's B1 preparation instruction (15 October 2026), rank 1. It resolved the purchase part of Q-05 (A-PUR-20…25). It did not approve Q-45, Q-46, Q-47, or Q-48, and it did not change quotation semantics, saved calculation snapshots, or customer agreed prices. It did not authorize implementation.
- **B1a task** — the user's B1a instruction (15 October 2026), rank 1. It resolved Q-45, Q-46, Q-47, and Q-48 (A-PUR-26…29) and authorized B1a only. It did not authorize B1b, B1c, B1d, or payments. It did not change quotation semantics, saved calculation snapshots, or customer agreed prices.
- **B1b task** — the user's B1b instruction (15 October 2026), rank 1. It implemented cost allocations under the approved rules. It did not authorize B1c, B1d, B2, or payments. It did not change quotation semantics, saved calculation snapshots, or customer agreed prices. It did not resolve quantity-break matching, basis conversion, or Q-06.
- **B1c task** — the user's B1c instruction (15 October 2026), rank 1. It implemented immutable purchase corrections and later recoverable-tax confirmation under the approved rules. It did not authorize B1d, B2, or payments. It did not change quotation semantics, saved calculation snapshots, or customer agreed prices. It did not resolve quantity-break matching, basis conversion, or Q-06.
- **B1d task** — the user's B1d instruction (15 October 2026), rank 1. It recorded an explicit purchase-sourced supplier price under the approved rules. It did not authorize B2, payments, or warehouse functionality. It did not change quotation semantics, saved calculation snapshots, customer agreed prices, or calculator rate selection. It did not resolve quantity-break matching, basis conversion, or Q-06.
- **Purchase-price calculator task** — the user's instruction (16 October 2026), rank 1. It approved A-PUR-30: a purchase-sourced supplier price may be selected manually as a third calculator source. It did not authorize B2, payments, or warehouse functionality. It did not change purchase totals, allocations, payables, customer agreed prices, receivables, or payments. It did not resolve quantity-break matching, basis conversion, or Q-06. It did not change the calculator engine version.
- **Estimated-cost designation task** — the user's instruction (16 October 2026), rank 1. It approved A-CAL-24. It did not authorize Cash & Bank or payments. It did not change agreed prices, receivables, purchases, allocations, or project totals. It did not resolve quantity-break matching, basis conversion, Q-06, or project-price authority beyond A-PRC-19. It did not change the calculator engine version.
- **M1a task** — the user's instruction (16 October 2026), rank 1. It approved P-44, P-45, and P-46, including business-date order followed by a server-assigned posting sequence. It approved `finance.view_accounts` and `finance.manage_accounts` from P-47 and left `finance.post_account_movements` unimplemented. It answered Q-50 as accounts and opening amounts only and did not approve P-48. It did not resolve the rest of Q-20, Q-25, or Q-32. It did not authorize movements, transfers, corrections, payments, employee settlements, or reconciliation. It did not change B2 or A-CAL-24.
- **M1 preparation task** — the user's instruction (16 October 2026), rank 1 at that time. It asked for a document review and recommendations for Cash & Bank M1. It did not approve P-44…P-49. It did not resolve Q-20, Q-25, Q-32, Q-49, or Q-50. It did not authorize implementation, a migration, or a permission change. It did not change B2 or A-CAL-24.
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
| A-ORD-17 | **Dashboard settlement labels.** `unavailable` shows "Payment tracking unavailable". `not_priced` shows "Price not set". `outstanding` shows "Payment outstanding". `settled` shows "Settled". `not_applicable` shows no payment label. The labels are not amounts and do not claim that a payment was recorded. `unavailable` and `not_priced` never show Paid or Completed. Payment recording is not implemented; the reader returns `unavailable` for standalone orders and projects, including after S1 creates receivables (P-12). | W3 task |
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
| A-PRC-05 | Projects have project-level agreed pricing with a price history. The authoritative figure is A-PRC-19. | Task 2, S2 task |
| A-PRC-06 | The architecture states when a customer receivable is created and records later price changes as linked adjustments, never by overwriting the obligation. (Timing: A-PRC-10.) | Task 2 |
| A-PRC-07 | **Money record model** (resolves Q-04). Finance is an operational sub-ledger. Obligations, obligation adjustments, payments, and allocations are separate typed records. Financial history is preserved through corrective entries; a recorded financial entry is never overwritten or deleted. No full general-ledger product is built (A-FIN-17). | Finance review task |
| A-PRC-08 | **Customer price and tax** (resolves the customer part of Q-05). The agreed customer price is the final total payable by the customer. Each agreed-price version stores an explicit tax treatment. The system does not calculate tax. An unknown tax treatment does not mean zero tax. When a quotation was stated before tax, its final payable total must be established before the price is approved. (Values: A-PRC-16.) | Finance review task |
| A-PRC-09 | **Who approves prices** (resolves Q-34). Only the Director may approve or change an agreed customer price. Employees granted the relevant permissions may calculate and view selling prices (A-ACC-06). Calculation and viewing permissions never confer approval authority. Approval is not granted to staff based on job title (A-ACC-07). (Enforcement: A-PRC-17, P-35.) | Finance review task |
| A-PRC-10 | **Receivable timing** (confirms P-29). The first approved price of a standalone order or a project creates its customer receivable immediately, in the same transaction. A receivable is neither cash received nor accounting revenue recognition. Each later price change adds a linked adjustment equal to the change. | Finance review task |
| A-PRC-11 | **Price ownership** (confirms P-28). Work owns immutable agreed-price versions. Finance owns the receivable and its adjustments. Calculator changes never silently change an approved price. S1 records manual-source prices only. | Finance review task |
| A-PRC-12 | **Permanent duplicate protection** (confirms the financial part of P-27). Price approvals and price changes are protected against duplicates permanently. The seven-day expiry used for ordinary creates does not apply to them. | Finance review task |
| A-PRC-13 | **Currency in S1.** S1 agreed prices and receivables are in AMD only. The currency is stored explicitly on each record. Other currencies are outside S1. (AMD amounts: A-PRC-15. Other currencies: Q-32.) | Finance review task |
| A-PRC-14 | **Cancellation until Q-10.** Cancelling an order or a project that has a receivable keeps the receivable amount unchanged and visibly marks its cancellation treatment as pending. Nothing is written down or refunded automatically. | Finance review task, S2 task |
| A-PRC-15 | **AMD amounts for an agreed price** (resolves the AMD part of Q-32). Store `numeric(18,2)`. Accept whole AMD amounts from 1 through 999,999,999,999 inclusive. Reject fractions, zero, negatives, and any other currency. Do not round invalid input. A reduction to a smaller allowed amount is a normal price change. | S1 task |
| A-PRC-16 | **Tax treatment values** (resolves Q-36). A price version must record one of: Includes tax, No tax charged, Tax status not recorded. Nothing is preselected. No tax amount is stored or calculated. The agreed amount remains the final customer-payable total (A-PRC-08). | S1 task |
| A-PRC-17 | **Where approval is allowed** (resolves Q-37). Reject price approval on a cancelled order. Allow it on unfinished or finished work. Only an active holder of the protected Director role may approve. P-35 is the enforcement: check that membership on approval and on replay; role administration rejects adding `sales.agree_price` to any other role; a grant on another role confers nothing. | S1 task |
| A-PRC-18 | **Tax-only correction.** Changing only the tax treatment requires a reason and creates a new agreed-price version. It does not add a monetary adjustment, and the receivable amount stays the same. | S1 task |
| A-PRC-19 | **Separately agreed project total** (resolves Q-07, option B). The Director approves the final project total. Child orders have no agreed customer selling price and no customer receivable. Calculator estimates remain separate from approved prices. Adding, editing, finishing, or cancelling a child does not change the agreed project total or its receivable. A revised total requires another explicit Director approval. There is no child revenue allocation and no inferred unit price. Amounts, tax treatment, approval authority, and the single project receivable follow A-PRC-10 and A-PRC-15…18. Cancelling a priced project uses A-PRC-14. Child cancellation and project-finish eligibility stay as they are. Q-10 stays open. | S2 task |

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
| A-DET-08 | Changing order type changes its calculator template; historical template and price values are retained (presentation: A-CAL-22). | BP01 |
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
| A-PUR-06 | Purchase cost is assigned to an order, a project, company overhead, or explicitly left unallocated. Allocations never exceed the allocatable total. That total is actual cost (A-PUR-23). The same amount is never allocated to both a parent project and its child order. Unallocated purchases are not automatically consumed by future jobs. | BP02, B1 preparation task |
| A-PUR-07 | New purchase supports **Paid now** (account, amount, partial allowed). Purchase and payment save atomically; a failure leaves neither. B1 does not record that payment (A-PUR-24). Paid now remains M5. | BP02, B1 preparation task |
| A-PUR-08 | Paying an existing purchase settles it without adding a second cost. Employee-funded purchases may settle an existing expense advance; confirmed personal excess creates a reimbursement obligation. Existing supplier advances may be applied without a new bank movement. | BP02 |
| A-PUR-09 | Creating a purchase and its supplier payable is atomic, including when no payment is made. | Task 2 |
| A-PUR-10 | **Supplier quotation tax** (C3 portion of Q-05). A quotation records Included, Excluded, or Unknown. The choice is required and nothing is preselected. Unknown is not zero tax. No rate is inferred and no tax is calculated. | C3 task |
| A-PUR-11 | **A quotation is not a cost or a payable** (C3 portion of Q-05). The stored amount and price basis are the supplier's quotation. Recording it creates no actual cost and no supplier payable. C3 does not add or subtract tax. Before a future calculation uses a quotation, the user confirms the calculation-cost basis whenever that basis is unclear, whichever tax label the quotation has. C3 does not implement that confirmation. Recoverable tax on a purchase is A-PUR-20…23. This quotation rule is unchanged. | C3 task, B1 preparation task |
| A-PUR-12 | **Quotation validity** (C3 portion of Q-14). Valid-from and valid-to are optional calendar dates and are inclusive. Valid-to before valid-from is rejected. A missing date means the validity information is incomplete. It does not mean the quotation is valid for every date. | C3 task |
| A-PUR-13 | **Overlapping quotations and history** (C3 portion of Q-14). Overlapping quotations are allowed and stay visible. Nothing selects, ranks, or replaces one with another. Revising a quotation adds a version of that same quotation. Adding a quotation creates a different quotation. An earlier version stays stored and is not presented as the current version. C3 does not rewrite a future calculation snapshot. | C3 task |
| A-PUR-14 | **Basis, batch, and range** (C3 portion of Q-14). Price basis, quoted batch quantity, and applicable quantity range are separate facts. Nothing converts one basis into another. A batch amount is not presented as a unit rate. C7 manual selection is A-PUR-19. Quantity-break matching and basis conversion stay deferred. | C3 task |
| A-PUR-15 | **Rate amounts** (C3 portion of Q-32). A supplier quotation amount and an internal rate amount are positive decimals with at most six decimal places. Storage is decimal. More than six decimal places is rejected and is not rounded. The technical upper bound is 999,999,999,999.999999. This is not the whole-AMD customer-total rule (A-PRC-15). | C3 task |
| A-PUR-16 | **Quotation currency** (C3 portion of Q-32). Every supplier quotation and internal rate stores one currency from AMD, USD, EUR, RUB, GBP, and CNY. The currency is required. Nothing is converted, and amounts in different currencies are not totaled together. A foreign-currency quotation is not an AMD calculation cost. Display rounding for currencies other than AMD stays open. Customer agreed prices remain AMD only (A-PRC-13, A-PRC-15). | C3 task |
| A-PUR-17 | **Internal rates** (C3 portion of A-PUR-04). A machine or labor rate is not a supplier quotation. It has a currency and a price basis. It has no supplier and no supplier tax treatment. Editing it adds a history version and keeps the earlier version. | C3 task |
| A-PUR-18 | **Fractional supplier quantities.** A quoted batch quantity and each quantity-range bound, when present, is a decimal from 0.000001 through 999,999,999,999 with at most six decimal places. More decimal places are rejected, never truncated or rounded. Existing whole quantities stay as stored. A range end below its start is still rejected. Work-order quantities do not change. Implementation: slice C3a. | Calculator review task |
| A-PUR-19 | **Manual rate selection** (C7 portion of Q-14). C7 uses manual selection only. Permitted users see the quotation's currency, basis, batch quantity, quantity range, tax label, and recorded validity dates. There is no automatic cheapest or latest selection, no quantity-break matching, and no implicit batch-to-unit conversion. Automatic matching and general conversion rules remain deferred. Incomplete validity information is not guaranteed validity. Supplier quotations and internal rates stay distinct and are not ranked against each other. A purchase-sourced supplier price is a separate manual source (A-PUR-30) and is not ranked against either. | C7a task, purchase-price calculator task |
| A-PUR-20 | **Supplier total** (purchase part of Q-05). The supplier total is the full amount owed to the supplier. The supplier payable uses that total. A quotation amount is not a supplier total (A-PUR-11). A customer agreed price is not a supplier total (A-PRC-08). | B1 preparation task |
| A-PUR-21 | **Recoverable tax** (purchase part of Q-05). Recoverable tax is a manually confirmed amount. The ERP does not decide whether tax is recoverable and does not calculate tax. A confirmed zero is an explicit confirmation. It is a different state from an unconfirmed treatment. | B1 preparation task |
| A-PUR-22 | **Actual cost** (purchase part of Q-05). Actual cost equals the supplier total minus the confirmed recoverable amount. With no confirmed recoverable amount, actual cost is the full supplier total. The unconfirmed state stays explicitly identified. It is not stored or shown as confirmed zero tax. | B1 preparation task |
| A-PUR-23 | **Allocations and the payable** (purchase part of Q-05). Cost allocations use actual cost. The supplier payable uses the supplier total. The allocatable total in A-PUR-06 is this actual cost. | B1 preparation task |
| A-PUR-24 | **Recording a purchase** (purchase part of Q-05). Recording a purchase records no payment and no warehouse movement (A-GEN-05, A-PUR-01). The purchase and its supplier payable are still created together (A-PUR-09). Paid now remains A-PUR-07 and is not part of B1. | B1 preparation task |
| A-PUR-25 | **Purchase corrections** (purchase part of Q-05). A correction adds an immutable history record and a linked supplier-payable adjustment. It does not overwrite or delete the original purchase (A-PRC-07, A-FIN-08). Existing allocations follow A-PUR-26 and A-PUR-27. A payable adjustment is recorded only when the supplier total changes (A-PUR-29). | B1 preparation task |
| A-PUR-26 | **Later recoverable-tax confirmation** (Q-45). Confirming recoverable tax after allocations exist leaves every existing allocation amount unchanged and adjusts only the unallocated remainder. A tax-only correction does not change the supplier payable. Allocations are not redistributed. | B1a task |
| A-PUR-27 | **Correction below existing allocations** (Q-46). A correction that would reduce actual cost below the sum of existing allocations is rejected. Those allocations must first be explicitly reduced. They are never redistributed, reduced, or deleted silently. Q-33 does not answer this. | B1a task |
| A-PUR-28 | **Purchase actions** (Q-47). Recording a purchase and allocating its cost are separate permissions, `purchasing.record_purchases` and `purchasing.allocate_purchase_costs`. Both are granted to the Director role at first and may be granted to other roles through role administration. `costs.view_actual`, `purchasing.view_supplier_prices`, and `purchasing.manage_supplier_prices` grant neither action. Confirming recoverable tax and correcting a purchase require active Director membership. A person who may record a purchase, and is not an active Director, may record it only with recoverable tax unconfirmed. | B1a task |
| A-PUR-29 | **Purchase amounts** (Q-48). Purchases in this beta slice are AMD only. Quantity and unit price are positive and use the approved supplier-quantity and rate bounds (A-PUR-18, A-PUR-15), including at most six decimal places. Supplier line totals, recoverable-tax amounts, and allocations are whole AMD, from the existing AMD bound through 999,999,999,999. A line total is at least 1. A confirmed recoverable amount may be 0 and cannot exceed the supplier total. Arithmetic is exact. API amounts are decimal strings. The reference amount is quantity times unit price. The user enters the supplier's whole-AMD line total. A difference requires explicit confirmation and a reason and is not rounded. The supplier total is the sum of the supplier line totals. Unknown recoverable tax stays distinct from confirmed zero. A correction creates a payable adjustment only when the supplier total changes. Nothing is converted (Q-06, A-FIN-06). | B1a task |
| A-PUR-30 | **Purchase price in a calculator.** A purchase-sourced supplier price may be selected manually as a third source, distinct from a supplier quotation and an internal rate. Selection requires `calculation.use` and supplier-price visibility. There is no automatic ranking, selection, conversion, or replacement of an existing result. A recorded purchase date is not a validity period. The server resolves the stored immutable version. A client-supplied amount or authorization is not used. A batch total stays a batch total. Quantity-unit confirmation and unclear-cost-basis confirmation stay separate. Tax is not calculated, and units and currencies are not converted. A saved result snapshots that version and the calculation facts already stored for a selected rate. A later purchase correction or price revision does not change a saved result. A caller who cannot view supplier prices may calculate with a valid server-owned previous selection on the same order and the same order type (P-34). That caller cannot select an arbitrary hidden version or reuse another order's authorization, and the response omits the restricted value, identifiers, and source details. A purchase-price slot requires `supplier_price` sensitivity, including through dependencies and both conditional branches. A relevant source change invalidates release authorization. A published template stays immutable; a change goes through a draft revision and publication. This does not change purchase totals, allocations, payables, customer agreed prices, receivables, or payments. Quantity-break matching, basis conversion, and Q-06 stay open. | Purchase-price calculator task |

### A-CAL — Calculator

| ID | Decision | Source |
|---|---|---|
| A-CAL-01 | Each order type selects its own calculator template/configuration. | BP02 |
| A-CAL-02 | Inputs, reusable material/service fields, formulas and layout are configurable by administrators. | BP02 |
| A-CAL-03 | Formula validation, missing-input states, explicit rounding and units, dependency ordering and cycle rejection. Never execute arbitrary user-supplied code. No promise of unrestricted Excel equivalence. | BP02 |
| A-CAL-04 | **Historical calculator versions and selected prices are preserved.** Publication is versioned; each order calculation retains its template version and the chosen price snapshots; draft changes never rewrite existing orders. | Task, BP02 |
| A-CAL-05 | Changing a historical sale price needs a deliberate action and a history record. | BP02 |
| A-CAL-06 | Restricted inputs may be used for server-side evaluation but never leak through DTOs, formulas, validation errors, reports, exports or client-side execution. The approved selling-price calculation remains available to authorized users. (P-32, confirmed by the C5 task.) | Task 2; C5 task |
| A-CAL-07 | **Initial function set** (resolves the catalog part of Q-15): SUM, AVERAGE, MIN, MAX, ROUND, ROUNDUP, ROUNDDOWN, POWER, MOD, CEILING, FLOOR, ABS, SQRT, IF, AND, OR, NOT. These 17 names are the beta catalog. The prerelease source catalog also has COUNT; Q-38 omitted it. Exact semantics: P-43, confirmed by the C4 task. | Calculator review task; C4 task |
| A-CAL-08 | **Formula syntax** (Q-15). Numbers, booleans, stable field references, comparisons, arithmetic, parentheses, and the approved functions. No executable scripts, unrestricted Excel compatibility, text operations, lookups, or spreadsheet-style table-cell references. Tables remain layout elements. | Calculator review task |
| A-CAL-09 | **Conditional evaluation** (Q-15). IF evaluates only the selected branch. AND and OR short-circuit. Missing inputs and invalid operations are explicit typed states or errors, never zero. Runtime branch evaluation is separate from static dependency and permission analysis, which cover every branch. | Calculator review task |
| A-CAL-10 | **Decimal and rounding.** Decimal arithmetic keeps the available precision between operations, with no implicit business rounding at each step. Rounding happens only through explicit functions or an explicitly defined final-output rule. ROUND rounds a midpoint away from zero, ROUNDUP rounds away from zero, and ROUNDDOWN rounds toward zero. Calculator input precision never overrides A-PUR-15 or A-PRC-15. | Calculator review task |
| A-CAL-11 | **Units.** Inputs and outputs carry explicit units where applicable. Conversions are explicit. Incompatible dimensions, batch and unit bases, and currencies are never combined silently. A universal scientific units framework is not required. (Design: P-40.) | Calculator review task |
| A-CAL-12 | **Parameter evolution** (Q-15). References use stable field identities and compatible versions. Renaming or reordering does not break a reference. A type or unit change requires explicit review, never reinterpretation. Historical definitions, inputs, selected rates, and saved results stay reproducible. (Catalog side: A-CAT-03.) | Calculator review task |
| A-CAL-13 | **Complexity** (Q-15). At most 4,000 characters per formula and 200 template elements. Nesting, arguments, dependency depth, and total work have finite limits. No unbounded recursion or argument counts. (Values: P-39.) | Calculator review task |
| A-CAL-14 | **No live-preview designer.** The calculator designer has no live preview. The Preview button and the example-values panel in reference `11-calculator-designer` are not implemented. An explicit test action is A-CAL-19, not a live preview. | Calculator review task |
| A-CAL-15 | **Customer-price rounding** (resolves Q-39). A selling-price output intended for customer-price approval must declare final rounding to whole AMD. The designer explicitly selects nearest (midpoint away from zero), away from zero, or toward zero. There is no default rounding mode and no additional rounding during approval. C5 enforces the declaration at publication. Accepting the result remains C7 (A-PRC-15). | C5 task |
| A-CAL-16 | **Unit vocabulary** (resolves Q-40). The Director maintains unit codes. Codes are stable; labels may change. Used codes are retired rather than deleted. Catalog units are mapped explicitly. There is no automatic interpretation and there are no conversion factors. Currency codes stay A-PUR-16. | C5 task |
| A-CAL-17 | **Release authority** (resolves Q-41). Only an active holder of the protected Director role may authorize a released selling-price output. Release grants visibility, not customer-price approval (A-PRC-09, P-35). A changed formula, dependency, or engine major must not silently retain release authorization. Relevant changes require renewed Director authorization before publication. | C5 task |
| A-CAL-18 | **No implicit currency conversion** (resolves Q-43). Exchange-rate fields remain blocked while Q-06 is open. A foreign-currency calculation may stay in its own currency. Nothing is converted to AMD implicitly. | C5 task |
| A-CAL-19 | **Designer test action** (resolves Q-42(a)). The designer may offer an explicit Test calculation button. It evaluates on the server when the designer asks, writes nothing, and uses the same restricted-value projection. It is not a live preview (A-CAL-14), a saved order calculation, or customer-price approval. Order-calculator feedback is A-CAL-21. | C5 correction |
| A-CAL-20 | **Calculator permissions stay independent** (resolves Q-26). Use calculator, View selling prices, View estimated costs, and View supplier prices are independent permissions. Use calculator alone grants no estimated-cost or supplier-price visibility. Additional permissions are not granted to employees automatically. | C7a task |
| A-CAL-21 | **Order-calculator draft feedback** (resolves Q-42(b)). The order calculator may evaluate on the server after a short typing pause. That evaluation is temporary draft feedback and writes nothing. Saving a calculation remains explicit. The designer has no live preview (A-CAL-14). | C7a task |
| A-CAL-22 | **Order-type change** (resolves the remaining presentation in Q-12; A-DET-08). Earlier calculations stay as history and are clearly marked as belonging to the previous type. The new type opens its calculator without silently transferring incompatible inputs. The agreed price remains unchanged. When a review applies, the notice is “Order type changed—review agreed price.” | C7a task |
| A-CAL-23 | **Quoted amount and tax label** (resolves Q-44; A-PUR-11). The calculation uses the quoted amount exactly and preserves its tax label. Explicit confirmation is required whenever the calculation-cost basis is unclear, regardless of the tax label. The calculation does not add or subtract tax. Quantity-unit confirmation and tax/cost-basis confirmation are distinct. Purchase recoverable tax is A-PUR-20…23 and does not change a saved calculation. | C7a task, B1 preparation task |
| A-CAL-24 | **Total estimated cost.** A template version may designate at most one calculated numeric field as its total estimated cost. The designation is optional. It is not the `estimated_cost` visibility class (A-CAL-20) and it is not the customer-price output (A-CAL-15). The total is not inferred from a name, chosen as the first cost field, or produced by adding intermediate results. An input, a non-numeric field, or a second designated field is rejected. A published version, a retired version, and a saved result are not modified; a change goes through the existing draft and publication process. Existing templates start without a designation. A rename keeps the stable field id (A-CAL-12). Designating a field inside a released output's dependency closure, including that output, changes the release fingerprint and needs a new Director authorization (A-CAL-17). Designating a field outside that closure does not, and leaving the designation unset leaves an existing fingerprint unchanged. The numerical engine stays 3.0. The order card reads the designated output from the latest saved calculation and the template version pinned by that calculation. It does not evaluate again. It returns the exact saved value and that field's stored unit. It does not round, convert, assume AMD, or compare a foreign-currency estimate with AMD actual cost. No saved calculation, a latest calculation for a previous order type, no designation, and a missing or failed designated output stay distinct from each other and from a saved zero. Those reads use one snapshot. A project estimate is not derived and child estimates are not added together (A-PRC-19). `costs.view_estimated` is required on its own. Calculator use, selling-price visibility, supplier-price visibility, and actual-cost visibility do not grant it. The response does not include restricted field identifiers, other field values, formulas, error details, or the supplier rates behind a permitted total. | Estimated-cost designation task |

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
| A-FIN-13 | A purchase establishes actual cost and a supplier payable (A-PUR-20, A-PUR-22). Payments and advance applications settle the payable and never create cost again. Deposits before purchase are supplier advances. No allocation over the remaining eligible amount or across unrelated suppliers. Supplier refunds are incoming movements linked to their credit/advance. Unpaid suppliers do not block production completion. | BP03, B1 preparation task |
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

Each default is reversible unless stated. "Confirm by" is the slice before which the user should confirm or override it. **Silence never approves a proposal that embodies a business choice** (for example P-12, P-29, P-31, P-33, P-34, P-48, P-50, P-51, and P-52); such a proposal must be confirmed explicitly before its slice. Routine engineering choices inside a slice the user has authorized may proceed and are reported in the slice report.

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
| P-12 | Until payment recording exists (before M4), the settlement state of every standalone order and project is `unavailable`. A finished standalone order is placed in Awaiting payment and never becomes Completed or shows Paid. Confirmed for that behavior by the W3 task. The visible label is A-ORD-17. This still applies after S1 creates receivables: `not_priced`, `outstanding`, and `settled` are not returned before M4. | W1 |
| P-13 | Stored order lifecycle = work state (Needs clarification, Pricing, In production, On hold), `work_finished_at`, cancellation. "Awaiting payment" and "Completed" are **derived** from work finished + settlement state (P-30). Reopening is A-CMP-07: an order returns to In production. | W1 |
| P-14 | Until Q-11 is answered, moving an order between standalone and project is rejected when the order has any agreed price, customer payment, cost allocation or calculation result. | W1 |
| P-15 | Project totals (costs, payments, progress) are derived by query; no stored rollup columns. | W9 |
| P-16 | Report runner: forbidden fields are removed from results and exports with a visible notice; filters, sorts and groupings on forbidden fields are rejected (prevents inference). | R1 |
| P-17 | Browser verification viewports 1920×1080 and 1366×768 until breakpoints are decided (Q-24). | F2 |
| P-18 | Separate beta databases `lithograph_beta_dev` and `lithograph_beta_test` on the local PostgreSQL server, created by the user; connection strings only in user secrets or environment variables, never in tracked files. Any destructive test reset requires all of: explicit `Testing` host environment; a separately configured test connection setting (not the application's development setting); database name exactly `lithograph_beta_test`; target different from the development database. A name suffix alone is insufficient. | F1 |
| P-19 | Initialize a Git repository in the beta workspace at F1; no remote until the user chooses one. | F1 |
| P-20 | Test stack: xUnit with real-PostgreSQL integration tests and a controllable clock (prerelease pattern); Vitest + React Testing Library for components; Playwright for browser evidence. Adding each package needs the dependency approval in PR-02. | F1 |
| P-21 | *Superseded by A-FIL-01…05.* | — |
| P-22 | Money columns `numeric(18,2)` with a per-currency precision table; display rounding per currency. The AMD agreed-price part is decided (A-PRC-15). The M1 account part is confirmed (P-44). Other currencies, and display rounding for them, remain Q-32. | M1 |
| P-23 | Cash accounts cannot go negative (blueprint-proposed). The M1 rule for both cash and bank is confirmed (P-45). Bank overdraft remains unapproved. In-transit transfers and reconciliation remain Q-20. | M1 |
| P-24 | **Coordination layer and command runner** (`02` §4, §5.1): workflows in `Application/Coordination` call module operation interfaces in ascending module rank; modules never call workflows; the command runner is the only code that begins or commits a transaction; module operations receive a `CommandContext`, flush within it, and never commit. Coordinated commands: record purchase, correct purchase amount, agree/accept/change order price, agree project price, cancel order or project. | F3 |
| P-25 | **Write-boundary enforcement** (`02` §5.3), introduced with the first writes (F3): module-owned operations; no cross-module navigation properties; tracked-write validation in a `SaveChangesInterceptor` (active module scope, runner-owned transaction); bulk writes and raw DML only in allow-listed, reviewed module-owned methods, guarded by a source-scan test — these bypass tracked-write validation, a stated limitation; architecture and integration tests. No SQL-text parsing. Cross-schema foreign keys are kept in either rank direction and configured centrally without navigations; opaque references only with a recorded justification (`02` §3.2). Per-module database roles deferred as optional hardening. | F3 |
| P-26 | **Deterministic lock acquisition** (`02` §5.4): a command acquires its whole lock plan before its first write, in the order module rank → documented entity order → ID ascending, through one helper that asserts the order; business write order is separate. Deadlocks are reduced, not eliminated; deadlock and lock timeout return a retryable 409. | F3 |
| P-27 | **Idempotency** (`02` §6): client UUID per user intent; scope (actor, command type, key); SHA-256 fingerprint of the canonical bound command preserving string content exactly; mismatched payload → 422; claim with `INSERT … ON CONFLICT DO NOTHING RETURNING` inside the command's transaction, and when another request owns the committed key, roll back and look it up separately; only committed successes replay; replay re-runs endpoint authorization and rebuilds the response with current field permissions; non-financial records expire after 7 days, financial records never expire; financial posting rows also carry the key under a unique index in the owning module. The financial part (permanent records and durable uniqueness for price approvals and changes) is confirmed by the finance review task (A-PRC-12); the rest remains a proposal. | P1 |
| P-28 | **Price ownership** (`02` §8.1–8.2): calculation results owned by Calculation and immutable; agreed customer prices owned by Work as versioned records (source manual or calculation result id, reason required after the first); receivables owned by Finance as obligations whose amount is the sum of linked adjustments. Saving a calculation never writes the agreed price; changing order type leaves earlier results as history. **Confirmed by the finance review task (A-PRC-11).** | S1 |
| P-29 | **Receivable timing**: a customer receivable is created when the first agreed price is recorded for a standalone order or project; each later agreed-price change adds an adjustment equal to the delta, in the same transaction, linked to the price version. **Confirmed by the finance review task (A-PRC-10).** The alternative (create it when work is finished) was not chosen. | S1 |
| P-30 | **Settlement state values**: `unavailable`, `not_applicable`, `not_priced`, `outstanding`, `settled`, derived as in `02` §9.1. Only `settled` (with work finished) yields Completed. | W1 |
| P-31 | The settlement state value (not amounts) is visible to anyone who may view the order, because dashboard grouping depends on it; amounts and payment history require `customer_money`. | M4 |
| P-32 | **Calculator security** (`02` §10.3). **Confirmed by the C5 task.** Evaluation is server-side. A derived field inherits the union of visibility requirements across all dependencies and branches. Design permission alone grants no access to restricted values or defaults. Explicit released outputs are the only exception (A-CAL-17). The designer has no live preview (A-CAL-14). Order-calculator feedback is A-CAL-21. | C5 |
| P-33 | A finished project child order leaves In progress immediately (its settlement state is `not_applicable`); the project carries Awaiting payment. Confirmed by the W3 task (A-ORD-16). | W3 |
| P-34 | **Hidden rate use.** **Confirmed by the C7a task.** Users may calculate using an authorized default or previously selected rate without seeing that rate. If a required rate has not been selected, an authorized user must select it before a complete result is available. The safe missing-state projection continues to apply (P-42). Permission independence is A-CAL-20. | C7a |
| P-35 | **Enforcing A-PRC-09.** Approving or changing a price requires the caller to be an active user assigned the protected Director system role. The backend checks this on every request, including idempotent replays. Holding a permission code is not enough. `sales.agree_price` stays in the catalog as a Director-only code: catalog synchronization keeps it on the Director role, and role administration rejects adding it to any non-system role. An existing assignment on a non-system role confers nothing. Assigning the Director role remains the only way to give someone approval authority (A-PRC-17). **Confirmed by the S1 task.** | S1 |
| P-36 | **Price and receivable visibility.** Agreed-price amounts, versions, reasons, and tax treatment require `selling_price`. Receivable amounts and adjustments require `customer_money`. Never derive one of these from the other. The "cancellation treatment pending" marker carries no amount and is shown with the agreed price. Dashboard cards and partner history show only the current agreed total, to `selling_price` holders. A unit price is never derived from the total. No screen shows Paid, a payment amount, or a receivable balance before M4. **Confirmed by the S1 task.** | S1 |
| P-37 | **S1 concurrency and locks** (`02` §5.4, §8.8). An approval carries the expected price sequence and the expected order version the Director reviewed. Both are checked in that approval's transaction, and a mismatch returns 409. Approval does not increment the order version. Every command that increments the order version takes the same Work order advisory lock before it writes, so an edit cannot commit between the check and the write. Lock acquisition order is module rank, then entity order (Work reference, Work project, Work order, Finance obligation), and is separate from the business write order. Keys for these entities use an entity namespace and a hash of the full id. **Confirmed by the S1 task as an engineering rule.** It does not change A-PRC-07…18. | S1 |
| P-38 | **S2 project concurrency and locks** (A-PRC-19). A project-price approval carries the expected price sequence and the expected project version. Both are checked after the Work project advisory lock and before the Finance receivable lock. A mismatch returns 409. Approval does not increment the project version. Project save, finish, reopen, and cancel take that same project lock before they change the project. **Confirmed by the S2 task as an engineering rule.** | S2 |
| P-39 | **Calculator limits** (A-CAL-13; `modules/calculation.md` §8). **Confirmed by the C4 task**, with these amendments: calculator input decimal places are 0–8, and other modules keep their own limits; structural limits are checked before evaluation; value-dependent limits (exponent, convergence, supplied scale, overflow, underflow, division by zero, and a rounding-digit value) are checked during evaluation. There are no timeouts. | C4 |
| P-40 | **Unit tags** (A-CAL-11; §7): a number's unit is a set of unit codes with whole exponents. `+`, `-`, comparisons, and the aggregate functions require identical units; `*` and `/` combine them; `SQRT` and `POWER` take dimensionless values; there are no conversion factors. Batch totals and unit rates enter a formula as different units. The vocabulary is A-CAL-16. **Confirmed by the C4 task** for the engine. Two-currency tags are rejected at publication (A-CAL-18). | C4; C5 |
| P-41 | **Stable references and engine versions** (A-CAL-12; §4, §9): server-assigned immutable template field ids, formulas stored with `{fieldId}` references and edited by key, catalog bindings pinned to field-definition versions with explicit review on type or unit changes, and an engine `major.minor` version recorded on published versions and results. **Confirmed by the C4 task** for the engine. The C4 correction is version 2.0 (`modules/calculation.md` §4). The current engine is 3.0 under that same rule. Storage remains C5. | C4 (engine), C5 (storage) |
| P-42 | **Typed states and error contract** (A-CAL-09, A-CAL-06; §4, §11): every calculated field is `Value`, `Missing`, or `Error`; upstream failures carry the origin field id; messages never contain keys, labels, values, or formula text. A missing or upstream state that mentions a field the caller cannot see becomes `CALCULATION_UNAVAILABLE`. "Awaiting price selection" is used only when every hidden missing id is a rate input the caller may know about. **Confirmed by the C4 task** for the pure projection. C5–C7 apply it to responses. | C4 (engine), C5–C7 (response projection) |
| P-43 | **Function and operator semantics** (A-CAL-07, A-CAL-10; §5–§6). **Confirmed by the C4 task.** The catalog is the 17 names in A-CAL-07. `POWER` accepts whole exponents only, within ±1,000. `MOD` follows the divisor's sign, and the `%` operator is not in the grammar. Exact `CEILING`/`FLOOR`, no 12-decimal snapping, typed underflow, and exact decimal equality are in `modules/calculation.md` §5–§6. `SQRT` returns `NUMERIC_CONVERGENCE` when the iteration limit is reached. | C4 |
| P-44 | **M1 account amounts** (confirmed by the M1a task; does not resolve Q-32). Cash and bank accounts and their future movements store `AMD` explicitly. A future movement is a whole dram from 1 through 999,999,999,999. An opening amount is a whole dram from 0 through 999,999,999,999. Zero is a real opening balance. Fractions are rejected and are not rounded. The accumulated balance is the opening amount plus later movements and may exceed 999,999,999,999. It must stay a whole dram from 0 through 9,999,999,999,999,999, the largest whole number `numeric(18,2)` can store. That ceiling is not the agreed-price maximum (A-PRC-15) and not a purchase total (A-PUR-29). Foreign-currency quotations (A-PUR-16) and estimated-cost units (A-CAL-24) stay as they are. Display rounding for other currencies stays open. The mechanism is `modules/finance.md`. **Confirmed by the M1a task.** | M1a |
| P-45 | **No negative cash or bank balance** (confirmed for M1a; does not resolve Q-20). A posting that would take a cash or bank balance below 0 is rejected. M1 stores no overdraft allowance and does not add a future overdraft setting. The floor is 0 for both cash and bank. In-transit transfers stay M2. Reconciliation stays M9. **Confirmed by the M1a task.** | M1a |
| P-46 | **M1 dates** (confirmed by the M1a task; resolves Q-49). The opening amount is the balance at the start of the opening business date, before movements on that date, and it is not a movement (A-FIN-03). The opening date is on or before today in the company time zone, which defaults to Asia/Yerevan (P-08). A future movement date is on or after that opening date and on or before today. A future date is rejected (A-GEN-07). Movement order is the business date, then a server-assigned posting sequence for that account. The recorded timestamp is audit information and is not the ordering key. A backdated posting must leave every later balance inside the floor and ceiling, not only the balance on the recording day. M1 has no closed period. M1a records the opening fact and does not post movements. **Confirmed by the M1a task.** | M1a |
| P-47 | **M1 authority** (the account part is confirmed; this does not resolve Q-25). `finance.view_accounts` permits balances and history. Account management requires `finance.manage_accounts` and `finance.view_accounts`. A future movement posting requires `finance.post_account_movements` and `finance.view_accounts`. M1a adds and enforces only the view and management codes. The posting code stays documented and is not in the catalog. The action also requires the view, on the command, on replay, and on recovery. `finance.view_customer_money`, `finance.view_employee_money`, `purchasing.record_purchases`, `costs.view_actual`, and `sales.agree_price` do not grant them. The new codes are grantable; they are not Director-only (P-35). Catalog synchronization adds the enforced codes to the Director role. No other employee is granted them by this decision. The responsible employee grants nothing (A-ACC-09). Correction authority is a separate M3 permission. **View and management confirmed by the M1a task. Posting is not implemented.** | M1a |
| P-48 | **M1 purposes** (not approved; Q-50 is resolved the other way). The preparation recommended `unclassified_receipt` and `unclassified_payment`. The M1a task did not approve them. M1a records no movement and no purpose. | M1 |
| P-49 | **M1 posting mechanism** (`modules/finance.md`). Account creation is one financial command in the existing runner. The opening amount stays on the account and is not a second movement. The M1a balance is that opening amount. Reads use one repeatable-read snapshot. A lost response retries the original key. Movement posting uses the same mechanism later and is not implemented. | M1a |
| P-50 | **Immediate transfers** (not approved). The preparation recommends that the first movement checkpoint record only a completed transfer between two distinct AMD accounts, with both legs in one transaction. In-transit handling stays Q-20. This recommendation does not approve a transfer. | Proposed checkpoint |
| P-51 | **Fee-free first transfers** (not approved). A fee, when one exists, is a separate financial fact (A-FIN-05). This checkpoint would not record a fee and would not store a zero fee. A transfer that has a fee cannot be entered. This recommendation does not approve a transfer. | Proposed checkpoint |
| P-52 | **Transfer authority** (not approved). The recommendation is to enforce the documented `finance.post_account_movements` together with `finance.view_accounts`, add that code to the catalog only when the checkpoint is approved, and grant it to the Director role through catalog sync. It is delegable and is not Director-only. No other role receives it automatically. Q-25 stays open. This recommendation does not approve a transfer or add the code. | Proposed checkpoint |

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
| Q-04 | Money record model: operational sub-ledger vs a double-entry foundation. | **Resolved by the finance review task** (A-PRC-07): operational sub-ledger with obligations, adjustments, payments, and allocations; history preserved through corrective entries; no full general-ledger product. |
| Q-05 (customer part) | Are agreed customer prices and receivables stated with or without tax? | **Resolved by the finance review task** (A-PRC-08): the agreed price is the final total payable; tax treatment is stored explicitly, never calculated; unknown is not zero. The value set is Q-36. The purchase part is A-PUR-20…25. |
| Q-34 | Who may agree and change customer prices (`sales.agree_price`)? | **Resolved by the finance review task** (A-PRC-09): only the Director. Calculating and viewing never confer approval. Enforcement: P-35, confirmed by the S1 task (A-PRC-17). |
| Q-32 (AMD part) | AMD storage scale, accepted input, rounding, and zero or negative agreed prices. | **Resolved by the S1 task** (A-PRC-15): `numeric(18,2)`; whole AMD from 1 through 999,999,999,999; reject fractions, zero, negatives, and other currencies; do not round. Other currencies stay open. |
| Q-36 | Tax treatment values for an agreed price. | **Resolved by the S1 task** (A-PRC-16): Includes tax, No tax charged, or Tax status not recorded. Nothing is preselected. No tax amount is calculated. |
| Q-37 | Price approval on cancelled or finished work, and which Directors may approve. | **Resolved by the S1 task** (A-PRC-17): reject cancelled orders; allow unfinished or finished work; every active holder of the protected Director role. |
| Q-15 | Beta formula function catalog, safe expression syntax, tables/conditionals, maximum complexity, behavior when a referenced parameter changes. | **Resolved by the calculator review task** (A-CAL-07…14). Function details were Q-38, resolved by the C4 task. Limits and mechanisms are P-39…P-43, confirmed by the C4 task. |
| Q-38 | C4 function details: COUNT, non-whole POWER exponents, MOD sign, and the `%` operator. | **Resolved by the C4 task** (A-CAL-07, P-43): COUNT is omitted; POWER accepts whole exponents only, within ±1,000; MOD follows the divisor's sign; `%` is not in the grammar. |
| Q-39 | Final rounding of a selling-price output intended for customer-price approval. | **Resolved by the C5 task** (A-CAL-15): declare final rounding to whole AMD; the designer selects nearest, away from zero, or toward zero; no default mode and no extra rounding at approval. |
| Q-40 | Unit vocabulary and catalog-unit mapping. | **Resolved by the C5 task** (A-CAL-16): the Director maintains stable codes; used codes are retired; catalog units are mapped explicitly; no conversion factors. |
| Q-41 | Who may authorize a released selling-price output. | **Resolved by the C5 task** (A-CAL-17): an active holder of the protected Director role. Release is visibility, not price approval. Relevant changes, including an engine-major change, need a new authorization. |
| Q-42(a) | May the designer offer a Test calculation action? | **Resolved by the C5 correction** (A-CAL-19): an explicit button, evaluated on the server when asked, nothing written, and the same restricted-value projection. It is not a live preview, a saved order calculation, or customer-price approval. Order-calculator feedback is A-CAL-21. |
| Q-43 | Exchange-rate values inside calculations. | **Resolved by the C5 task** (A-CAL-18): blocked while Q-06 is open. A foreign-currency calculation may stay in its own currency. No implicit conversion to AMD. |
| Q-12 | How is an earlier calculation presented after an order-type change, and does the agreed price prompt review? | **Resolved by the C7a task** (A-CAL-22, A-DET-08). |
| Q-14 (C7 portion) | Does C7 match quotations automatically or convert a batch total to a unit rate? | **Resolved by the C7a task** (A-PUR-19): manual selection only. Quantity-break matching and basis conversion stay deferred. |
| Q-26 | Are calculator, selling-price, estimated-cost, and supplier-price permissions independent, and may a hidden authorized rate be used? | **Resolved by the C7a task** (A-CAL-20). Hidden authorized rates are P-34, confirmed by the same task. |
| Q-42(b) | May the order calculator evaluate on the server for draft feedback? | **Resolved by the C7a task** (A-CAL-21). |
| Q-44 | How does a quotation's tax label enter a calculation? | **Resolved by the C7a task** (A-CAL-23). Purchase recoverable tax is A-PUR-20…23. Q-45…Q-48 are resolved (A-PUR-26…29). |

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
| Q-04 | Money record model. | **Resolved by the finance review task** (A-PRC-07). See C0. |
| Q-05 | **Tax treatment on the supplier side**: behavior of included/excluded/unknown tax on supplier prices and purchases, and whether recoverable tax is part of cost. Do not infer Armenian statutory rules from mockup amounts. (The customer part is resolved: A-PRC-08.) | **C3 portion resolved by the C3 task** (A-PUR-10, A-PUR-11). The calculation part is A-CAL-23. **Purchase portion resolved by the B1 preparation task** (A-PUR-20…25). Q-45…Q-48 are resolved by the B1a task (A-PUR-26…29). |
| Q-06 | **Currency conversion**: reporting currency, conversion source and effective date, FX differences, rounding. Until answered, every total stays per currency and cross-currency allocation is rejected. Calculator exchange-rate fields stay blocked (A-CAL-18). | First feature that needs a cross-currency total or allocation (M4, R1) |
| Q-07 | **Project-price authority** (A-PRC-05). Options were A child-price sum, B separately agreed project total, C1 child-price sum plus project adjustments, and C2 agreed total with informational child shares (`02` §8.5). | **Resolved by the S2 task** (A-PRC-19): option B. Children have no agreed customer price or receivable. Child changes do not move the project total. Q-10 stays open. |
| Q-08 | Deadline drag targets for broad buckets (what date/time a drop into "Next 7 days" or "Later" sets) and removing urgency by drag. Precedence is resolved (A-ORD-14). | **Resolved by the W8 task** (A-ORD-20, A-ORD-21). |
| Q-10 | Cancelled child orders and project completion; cancellation charges; what happens to the receivable on cancellation (written down to zero, kept at a cancellation charge, or left for manual decision); who authorizes refunds. Until answered, A-PRC-14 applies. | M6, project completion in M4 |
| Q-11 | Standalone/project reassignment when agreed prices, payments, costs or calculations exist. (P-14 rejects it meanwhile. W1 does not implement a move.) | Lifting P-14 |
| Q-12 | Changing order type on an order with saved calculation results. | **Resolved by the C7a task** (A-CAL-22). See C0. |
| Q-14 | Supplier quotation validity, quantity-break matching and price-basis conversions. | **C3 portion resolved by the C3 task** (A-PUR-12, A-PUR-13, A-PUR-14). **C7 portion resolved by the C7a task** (A-PUR-19): manual selection only. Quantity-break matching and basis conversion stay deferred. |
| Q-15 | Beta formula function catalog, safe expression syntax, tables/conditionals, maximum complexity, behavior when a referenced parameter changes. | **Resolved by the calculator review task** (A-CAL-07…14). See C0. |
| Q-16 | Report print-layout depth, supported cross-source relationships, aggregation rules. | R1 |
| Q-17 | Client cash held by an employee: custody accounts and hand-over representation. | M7 (or M4 if needed earlier) |
| Q-18 | Partial purchase settlement from multiple funding sources in one operation. | M5 |
| Q-19 | Salary cost allocation to jobs (without duplicating estimates or expenses), advance timing, closed periods, retroactive corrections. | M8 |
| Q-20 | Bank overdraft policy, in-transit transfers, reconciliation granularity. P-45 confirms that M1 has no overdraft and stores no overdraft setting. That does not resolve in-transit transfers or reconciliation. In-transit transfers remain M2. Reconciliation granularity remains M9. | M2, M9 |
| Q-21 | Funding/loan/lease principal and interest recording vs schedules. | M10 |
| Q-23 | Windows Explorer integration: an explicitly installed protocol handler/helper, or path-copy only. | W10 |
| Q-24 | Backup/deployment ownership, supported browsers and window sizes, performance targets. | Z1 (browsers/sizes: F2 uses P-17 meanwhile) |
| Q-25 | Exact finance, purchasing, salary and administration permissions for each current employee (default: unassigned). P-47 gives the Director role `finance.view_accounts` and `finance.manage_accounts` through catalog synchronization and does not assign those codes to any other employee. The posting code is not in the catalog. This question is not resolved for the remaining grants. | M1 and later |
| Q-26 | Calculator permission independence and hidden rate use. | **Resolved by the C7a task** (A-CAL-20, P-34). See C0. |
| Q-32 | Currency display and rounding for currencies other than AMD. The AMD agreed-price part is resolved (A-PRC-15). | **C3 portion resolved by the C3 task** (A-PUR-15, A-PUR-16): supplier and internal rate amounts use up to six decimal places, and the currency is one of AMD, USD, EUR, RUB, GBP, and CNY, with no conversion. Display rounding for currencies other than AMD stays open. P-44 confirms AMD-only M1 accounts and does not resolve the rest of this question. |
| Q-33 | **Price reduced below the amount already paid** (A-PRC-04): which treatments are allowed for the excess — client credit (unapplied advance), refund due, or both with a choice at the time — and who decides. Until answered, such reductions are rejected with a clear message (`02` §8.4). | M4 |
| Q-34 | Who may agree and change customer prices. | **Resolved by the finance review task** (A-PRC-09). See C0. |
| Q-36 | Tax treatment values for an agreed price. | **Resolved by the S1 task** (A-PRC-16). See C0. |
| Q-37 | Price approval on cancelled or finished work, and which Directors may approve. | **Resolved by the S1 task** (A-PRC-17). See C0. |
| Q-38 | C4 function details: COUNT, non-whole POWER exponents, MOD sign, and the `%` operator. | **Resolved by the C4 task** (A-CAL-07, P-43). See C0. |
| Q-39 | Final rounding of a selling-price output intended for customer-price approval. | **Resolved by the C5 task** (A-CAL-15). See C0. |
| Q-40 | Unit vocabulary and catalog-unit mapping. | **Resolved by the C5 task** (A-CAL-16). See C0. |
| Q-41 | Who may authorize a released selling-price output. | **Resolved by the C5 task** (A-CAL-17). See C0. |
| Q-42 | **Manual testing.** (a) **Resolved** (A-CAL-19). (b) **Resolved** (A-CAL-21). See C0. | C6 for (a); C7a for (b) |
| Q-43 | Exchange-rate values inside calculations. | **Resolved by the C5 task** (A-CAL-18). See C0. Q-06 stays open. |
| Q-44 | Tax label in a calculation (calculation part of Q-05). | **Resolved by the C7a task** (A-CAL-23). See C0. Purchase recoverable tax is A-PUR-20…23. |
| Q-45 | When recoverable tax is confirmed after cost has been allocated, do the existing allocation amounts stay, change, or get refused? | **Resolved by the B1a task** (A-PUR-26). Governs B1c. B1a does not allocate or correct. |
| Q-46 | When a correction would make actual cost smaller than the sum of existing allocations, what happens to those allocations? | **Resolved by the B1a task** (A-PUR-27). Governs B1c. B1a does not correct a purchase. |
| Q-47 | Which users may record a purchase, allocate its cost, confirm recoverable tax, and post a purchase correction? | **Resolved by the B1a task** (A-PUR-28). B1a enforces recording and recoverable-tax confirmation. B1b implements allocation. B1c implements purchase corrections. |
| Q-48 | Which currencies, decimal scales, and rounding rules apply to purchase quantities, line amounts, the supplier total, the recoverable amount, actual cost, and allocations? | **Resolved by the B1a task** (A-PUR-29). Currency conversion stays unapproved (Q-06, A-FIN-06). |
| Q-49 | When several account movements share a business date, which balances must stay inside the floor and ceiling? | **Resolved by the M1a task** (P-46). Order is the business date, then a server-assigned posting sequence for that account. The recorded timestamp is audit information. Every later balance is checked. Movement posting is not implemented. |
| Q-50 | May M1 record an unclassified receipt or payment before a named money workflow exists? | **Resolved by the M1a task.** M1a records accounts and opening amounts only. P-48 is not approved. No unclassified movement is recorded. |
| Q-49 | When several account movements share a business date, which balances must stay inside the floor and ceiling? | **Resolved by the M1a task** (P-46). See C0. |
| Q-50 | May M1 record an unclassified receipt or payment before a named money workflow exists? | **Resolved by the M1a task.** See C0. P-48 is not approved. |

### C3. Can wait — not tied to an early slice

| ID | Question | Notes |
|---|---|---|
| Q-29 | Which events appear in order/project activity (reference shows checklist updates, file added, status changed). W4 starts with status, deadline, urgency, team, checklist completion and attachments. | Extendable without migration risk |
| Q-30 | Is row-level data scope needed (the permissions reference shows "Data scope: All orders and projects")? Until answered, all access is all-rows within granted permissions. | Additive later |
| Q-31 | Original Lithograph logo file. Until supplied, the shell shows a text wordmark. | F7 uses the uploaded file |

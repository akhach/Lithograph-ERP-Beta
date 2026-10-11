# 04 — Implementation plan

Status: **Proposed**, revision 2.1 — 9 October 2026. F1 authorized; no other slice has started.

Revision 2.1: F1 prerequisites and acceptance aligned with the F1 task; F3 enforcement simplified (no SQL parsing); F5 tests permission assignment only; C5 uses permission sets; W3 needs Q-35.

Revision 2: Q-01 resolved (A-TEN); command runner, write-scope enforcement and lock helper moved into F3; idempotency infrastructure into P1; new Stage S (agreed prices and receivables) before calculator acceptance and purchasing; supplier payable created in B1; M4–M6 adjusted.

Each slice is a bounded vertical piece: persistence, authorization, API, UI and tests together, small enough for one reviewed task. A slice starts only when its prerequisites are met and its blocking questions (`03_DECISION_REGISTER.md` §C) are answered. The user may reorder slices whose prerequisites allow it.

## Rules for every slice

- Read `AGENTS.md`, `00_DOCUMENT_INDEX.md`, `IMPLEMENTATION_STATUS.md`, the cited decisions and references.
- Design the slice's tables in the slice; review the migration before applying it; apply only to the beta dev/test databases.
- Every protected endpoint gets direct API tests for 401, 403 and field omission.
- UI evidence is real browser screenshots at the P-17 viewports. Mockups are never evidence.
- **Evidence common to all slices:** exact build/lint/test commands and their output summary; list of files and migrations; known failures and limitations; `IMPLEMENTATION_STATUS.md` updated. "Evidence" below lists only slice-specific items.
- A slice is complete only when its acceptance scenarios pass as executed tests or recorded browser checks. A written plan does not complete anything.
- No unanswered business choice becomes approved through silence. A slice whose prerequisites include a business-choice proposal or question waits for an explicit answer. Routine engineering choices inside an authorized slice may proceed and are reported.

## Overview and dependency order

```text
F0 ─ F1 ─ F2 ─ F3 ─ F4 ─ F5 ─┬─ P1 ─ P2 ─┐
                  └─ F6 ─ F7  │           │
                              └───────────┴─ W1 ─ W2 ─ W3 ─ W4 ─ W5 ─ W6 ─ W7 ─ W8
                                                                    └─ W9 ─ P3     └─ W10 (optional)
W4 ─ S1 ─ S2 (needs W9)
W1 ─ C1 ─ C2 ─ C3 ─ C4 ─ C5 ─ C6 ─ C7 (needs S1)
S1, C3 ─ B1 ─ B2
B1 ─ M1 ─ M2 ─ M3 ─ M4 ─ M5 ─ M6 ─ M7 ─ M8 ─ M9 ─ M10
M4, C7, B1 ─ R1 ─ R2 ─ R3
all ─ Z1
```

Cross-module infrastructure is introduced once, where it is first needed: command runner, tracked-write validation and lock helper in F3 (first transactional writes); idempotency store in P1 (first create command that can be retried); first coordination workflow in S1.

Shared UI foundations (F2) and the full Orders experience (W1–W9) come immediately after the minimum identity, people and partner slices they depend on. Calculator and finance slices later fill Order-details column 3, which until then shows explicit "not available yet" states — never fake values.

---

## Stage F — Foundation

### F0 — Specification baseline *(this task)*
- **Prerequisites:** none.
- **Scope:** documents in `docs/spec/`, `README.md`, `AGENTS.md`, `IMPLEMENTATION_STATUS.md`.
- **Exclusions:** code, packages, migrations, databases.
- **Acceptance:** user reviews and approves or amends the decision register, architecture proposal and this plan.
- **Evidence:** user approval recorded in `03_DECISION_REGISTER.md` and `IMPLEMENTATION_STATUS.md`.

### F1 — Repository scaffold
- **Prerequisites:** authorized by the F1 task, which also approved the dependencies F1 needs (PR-02 for F1 only), the four-project layout, Git initialization and the beta database names. PR-01 (beta databases and credentials exist) is needed only for the database readiness checks. Other proposals are not approved by F1.
- **Scope:** Git init if absent (no remote); backend solution with Api/Application/Domain/Infrastructure and two test projects; liveness endpoint (no database) and readiness endpoint (database check); connection configuration validated at startup without echoing credentials; global error handling with the standard error shape; project-reference architecture tests; frontend Vite + React + TS + MUI placeholder with lint, type-check and build scripts; integration-test factory with the test-database safety guard (P-18); `.gitignore` excluding secrets and build outputs; dependency lockfiles committed.
- **Exclusions:** business tables, migrations, authentication, command runner, write-boundary enforcement (F3), module services, theme and navigation (F2), browser/component-test packages, any prerelease code beyond the harness pattern (R-12), automatic migration or database reset on startup.
- **Acceptance:** fresh clone builds; liveness returns healthy without a database; readiness returns healthy with the beta dev/test database and unhealthy (without leaking connection details) when the database is unreachable; startup refuses a missing or invalid connection setting without printing it; the test guard refuses a non-`Testing` environment, a missing separate test setting, any database other than exactly `lithograph_beta_test`, and the development database; architecture test fails when a forbidden reference is added (demonstrated once, then reverted).
- **Evidence:** command transcript summary; test names and results; explicit statement of any database check that could not run.

### F2 — Shared UI foundation
- **Prerequisites:** F1; P-01, P-17.
- **Scope:** theme tokens (brand `#000032`/`#FF3700`, neutrals, fixed status color map, sizes); app shell with top navigation (Orders default, Projects, Business partners, Purchasing, Cash & Bank, Reports, Settings) using placeholder pages that say "not built yet"; primitives: Avatar (initials + color, one size), StatusChip, UrgentFlame, DeadlineDisplay (Asia/Yerevan), Money display, DataTable, form fields with inline validation, DetailsActionPanel shell, Empty/Error/Loading states, ConflictBanner; keyboard focus styles; text wordmark until the logo exists (Q-31).
- **Exclusions:** login, real data, company color override (F7), AdaptiveTransactionPanel content (M1).
- **Acceptance:** all buttons use the primary token (no default MUI blue); avatars render identically sized everywhere; status colors are identical across chips regardless of brand color; every interactive primitive is reachable and visibly focused by keyboard.
- **Evidence:** component tests; screenshots of a primitives gallery page at both viewports.

### F3 — Authentication and first-run director
- **Prerequisites:** F2; P-05, P-06; P-24, P-25, P-26 (tenancy is settled by A-TEN-01…04: installation-wide tables, no tenant key).
- **Scope:** Platform infrastructure before the first business write: command runner as sole transaction owner, `CommandContext`, tracked-write validation in a `SaveChangesInterceptor`, reviewed-bulk-write allow-list and its source-scan test, central cross-module foreign-key configuration, lock helper with lock-plan order assertion, 409 mapping for deadlock/lock timeout (`02` §5). Then the Access schema (users, sessions, roles, permissions, links); setup status; first-run director setup; login/logout; session validation and expiry; change password; protected director role; permission catalog synchronization through the runner; CSRF defense decision implemented; login and setup screens. Reuse R-05, R-06, R-13.
- **Exclusions:** user/role administration UI (F4), employees (F5), any seeded user or password, idempotency store (P1), coordination workflows (S1).
- **Acceptance:** fresh database reports setup required; two concurrent setup requests create exactly one director; wrong password and unknown user give the same response; expired and revoked sessions return 401 with distinct codes; no password, hash or raw token appears in any response or log line. Boundary tests: a test-only operation making a tracked write outside its module scope is rejected and the command rolls back; `SaveChanges` without a runner transaction is rejected; an out-of-order lock request throws in the Testing environment; the source-scan test fails when `ExecuteUpdate` or `BeginTransaction` is added outside an allow-listed location (demonstrated once, then reverted). The limitation that allow-listed bulk writes bypass tracked-write validation is restated in the slice report.
- **Evidence:** integration tests including the concurrency and boundary tests; log sample review.

### F4 — Permission catalog, roles and users administration
- **Prerequisites:** F3.
- **Scope:** beta permission catalog (action permissions + sensitivity classes, `02` §10); per-request permission cache; role CRUD; assign permissions to roles; user CRUD, activate/deactivate, reset password, assign roles; last-director protection; reusable field-projection helper and filter/sort guard (R-07, R-08); access-change history entries; Users & permissions UI (list + side panel; effective inherited permissions read-only, reference `14-users-permissions`).
- **Exclusions:** row-level data scope (Q-30); per-user exceptions beyond roles unless the user asks; employees.
- **Acceptance:** final director cannot be deactivated or lose the director role, including under concurrent requests; a user without a permission gets 403 from the API even when calling directly; removing a role permission takes effect on the next request; the projection helper omits a field for a user lacking its class (unit + API test).
- **Evidence:** API permission test matrix for every endpoint; screenshots.

### F5 — Employees
- **Prerequisites:** F4; P-07.
- **Scope:** People schema; employee CRUD with initials and selectable bright color; active status independent of login; optional link to one user; Employees settings tab (reference `15-employees`, corrected: primary-color buttons, small avatars, no photos); creation of the "Order pricing" role and its assignment by the director through the UI (no seed).
- **Exclusions:** salary data (M8), job titles granting anything.
- **Acceptance:** an employee may exist without a user and vice versa; one user links to at most one employee; deactivating an employee does not deactivate the login and vice versa (both effects shown clearly); the four current employees can be entered with their initials/colors; the "Order pricing" role contains exactly the selling-price view and calculator-use permissions, can be assigned to the four users, and grants no other permission (verified through effective permissions). Access to real selling-price and calculator endpoints is tested in the slices that create them (W2, S1, C7).
- **Evidence:** integration tests; screenshot of the directory with four employees.

### F6 — File storage foundation
- **Prerequisites:** F4; **Q-22 answered** (A-FIL-01…05).
- **Scope:** Files schema; upload endpoint with size/type limits and content sniffing; authorized download; attachment order stays with the owning module; storage directory configuration; backup note for files.
- **Exclusions:** image UI (W5), logo UI (F7).
- **Acceptance:** disallowed type or oversize is rejected; an unauthenticated download returns 401; a file cannot be fetched through a path-traversal name; deleting an owner reference does not orphan silently (defined behavior tested). Detach requires the current owner's authorization, keeps the bytes, and does not restore uploader access. A never-attached file expires from its upload time; a detached file expires from its detach time. An attached file is not deleted by cleanup.
- **Evidence:** integration tests.

### F7 — Company settings
- **Prerequisites:** F6; A-TEN-02.
- **Scope:** single-row profile of the operating company (no company switching, A-TEN-03), logo upload, two RGB brand colors applied to theme tokens, operational defaults (time zone Asia/Yerevan, default deadline time 18:00); compact form **without live preview** (A-UI-03).
- **Exclusions:** live preview; per-user themes; dark mode.
- **Acceptance:** saving colors changes primary actions/selection only, not status colors; invalid color input is rejected; logo appears in the shell after save; no preview pane exists; a second company profile cannot be created.
- **Evidence:** tests; screenshots before/after a color change.

---

## Stage P — Business partners (minimum needed by Orders)

### P1 — Companies and contacts core
- **Prerequisites:** F5; P-27. Q-28 stays open. P1 stores no partner display number and does not choose a format. Order and project numbering still wait for Q-28.
- **Scope:** idempotency store in the `platform` schema and its runner integration (`02` §6), first used by partner creation; Partners schema; companies and contacts as separate lists; contact optionally linked to a company with a representative flag; client/supplier roles; Potential/Established stage; active state; search; list and details panels using shared tables (references `19`, `20`, current rules override older labels).
- **Exclusions:** order history views (P3); merge tooling. The seven-day idempotency expiry implemented for partner creation is not a default for financial postings. Those postings are not in this slice; their duplicate protection must stay durable and must not reuse that expiry.
- **Acceptance:** a representative is not a personal client unless explicitly given the client role; roles, stage and active state change independently; supplier-only partners do not appear in client pickers. Idempotency: a retry with the same key and body returns the same company without a duplicate; the same key with a different body returns 422; two concurrent requests with one key create one company and both receive it; another user's key is not visible; a replay after the caller lost the permission returns 403.
- **Evidence:** tests; screenshots.

### P2 — Quick client creation
- **Prerequisites:** P1.
- **Scope:** quick-create API (Company or Individual; company requires a name; optional representative saved as a linked contact) with duplicate-match warning; reusable dialog component (central dialog only, reference `17`) that returns the created party to its caller.
- **Exclusions:** the invented background editor; silent merging.
- **Acceptance:** creating a company with a representative yields one company + one linked contact without client role on the contact; a near-duplicate name returns a warning and creation proceeds only on explicit confirmation; the caller's form state is intact after "Create & select" (component test with a dummy caller).
- **Evidence:** tests; screenshot of the dialog.

---

## Stage W — Work: the full Orders experience

### W1 — Work core model
- **Prerequisites:** P1, F5; **Q-09, Q-13, Q-27, Q-28 answered**; P-08, P-09, P-12, P-13, P-14, P-30 confirmed.
- **Scope:** Work schema: order types (configurable, active, template reference placeholder), projects (customer party, team, deadline, urgent), orders (standalone/project child, client derivation for children, work state, finished-at, cancellation fields, deadline instant with 18:00 default, urgent flag, quantity, concurrency token), per-order and per-project team assignments with role cardinality, number generation in Asia/Yerevan year (R-09 fixed), `ISettlementStateReader` with a Platform default returning `unavailable` for standalone orders and projects and `not_applicable` for project children, activity entries for core changes; create/read/update/finish-work/cancel APIs (cancel is single-module until S1 adds the workflow).
- **Exclusions:** dashboard UI, agreed prices (S1), payments, calculations, images, checklist.
- **Acceptance:** a project child cannot carry its own customer party; a standalone order requires one; at most one owner and one assignee per order; finishing work never changes settlement state; a finished standalone order derives Awaiting payment with state `unavailable` and never Completed; cancellation keeps history and reason; stale update returns 409 and does not overwrite; number year follows Asia/Yerevan (test at 31 Dec 21:00 UTC); P-14 rejection is enforced.
- **Evidence:** integration tests; migration review notes.

### W2 — Orders dashboard: gallery, list, search, filters
- **Prerequisites:** W1, F2; P-03.
- **Scope:** Orders as landing page; gallery (default) and list views; search across all matching records server-side; In progress (default on) and Assigned to me (default off; current user's linked employee is assignee); page size 50/100; ungrouped mode when In progress is off (all orders incl. completed/cancelled; grouping controls hidden); state of search/filters preserved across view switches; cards with first image slot (placeholder until W5) and assignee avatar; selling price only for permitted users.
- **Exclusions:** grouping (W3), drag-and-drop (W8).
- **Acceptance:** with 120 matching orders, page size 50 shows page 1 of 3 and search finds an order that is on page 3; Assigned to me with no linked employee shows an explanatory empty state, not all orders; switching gallery↔list keeps search text and toggles; a user without selling-price permission gets no price fields in the API response.
- **Evidence:** API + component tests; screenshots of gallery and list.

### W3 — Dashboard grouping and column scrolling
- **Prerequisites:** W2; **Q-08 (precedence part), Q-35 answered**; P-02, P-33 confirmed.
- **Scope:** Deadline grouping with exactly six groups and server-side bucketing from the controlled clock; Status grouping with five groups and derived Awaiting payment; SettlementBadge rendering each settlement state distinctly ("Payment tracking not available yet", "No agreed price", outstanding, settled; nothing on project children); list view uses the same groups vertically; each gallery column scrolls independently and wheel scrolls the hovered column; list has one main scrollbar.
- **Exclusions:** drag-and-drop.
- **Acceptance:** table-driven test placing orders in exactly one group across boundary instants (today 17:59/18:00, tomorrow, +7 days, +8 days, past, none, urgent with each deadline); finished-unpaid standalone order never in Past deadline; no Fully completed column; an order with state `unavailable` never shows Paid or Completed; an unpaid project appears in Awaiting payment while some of its child orders are still in production (per Q-35 for `unavailable`/`not_priced`); a finished project child leaves In progress; a cancelled order or project appears in no active group even with an open refund obligation; wheel over column 2 scrolls only column 2 (browser check).
- **Evidence:** bucketing unit tests; browser recording or screenshots of independent scrolling.

### W4 — Order details workspace
- **Prerequisites:** W1, F2; P-11.
- **Scope:** fixed compact header (client prominent, title smaller, standalone/project relationship, type, status, deadline with clickable flame, Save, work-completion action); three columns each with one independent full-column scrollbar; column 1 team grid 2×2 with compact role editing, folder links (path + separate filename), auto-growing description; column 2 activity feed (checklist slot until W6); column 3 explicit "Calculator not yet available" and "Financial information not yet available" states; concurrency conflict banner.
- **Exclusions:** images (W5), checklist (W6), calculator (C7), finance (M4+).
- **Acceptance:** each column scrolls independently while the header stays fixed; description grows with text and never shows an inner scrollbar; toggling the flame changes urgency and logs activity; two concurrent edits produce a conflict message and no lost update; "Open folder" behaves per A-FLD-01 (copies path and says so until W10).
- **Evidence:** tests; screenshots compared structurally with reference `01-order-details-full`.

### W5 — Order and project images
- **Prerequisites:** W4, F6.
- **Scope:** upload multiple images; paste a cropped screenshot from the clipboard; reorder; small preview carousel with arrows and count; first image becomes the gallery card image.
- **Exclusions:** image editing; non-image attachments.
- **Acceptance:** pasting an image adds it; reordering changes the card image; card never shows more than one image; unauthorized user cannot fetch an image URL.
- **Evidence:** tests; browser check of paste.

### W6 — Nested checklist
- **Prerequisites:** W4.
- **Scope:** checklist tree with add/edit/reorder/delete; checkbox toggles completion; clicking the row body expands details (notes, employee assignments, folder path, separate filename, sub-checklist); progress display; activity entries.
- **Exclusions:** checklist templates; automatic generation; payment side effects.
- **Acceptance:** completing a nested item does not expand or complete its parent; completing all items does not finish work or record payment (A-CMP-04); moving an item cannot create a cycle; folder button opens folder only.
- **Evidence:** API + component tests; screenshot of an expanded nested item.

### W7 — New order (full creation experience)
- **Prerequisites:** W4, W5, W6, P2; **Q-02 answered**.
- **Scope:** full New order screen per confirmed layout: standalone vs project choice, client selection (project supplies client), quick client creation with draft preservation, order type, quantity, team, deadline/urgent, description, images, folders; calculator area shows the "not yet available" state until C7.
- **Exclusions:** the compact drawer (A-NEW-01).
- **Acceptance:** creating a quick client mid-draft returns to the identical draft with the new client selected; choosing a project locks the client to the project's; the order appears in the right dashboard group immediately.
- **Evidence:** browser walkthrough screenshots; tests.

### W8 — Drag-and-drop on the dashboard
- **Prerequisites:** W3; **Q-08 (drag targets) answered** (A-ORD-20, A-ORD-21).
- **Scope:** drag between status groups and deadline groups for permitted intermediate values only, through the same API as details edits.
- **Exclusions:** dropping into finished/paid/completed states; dragging project entries in Awaiting payment.
- **Acceptance:** each forbidden drop is rejected by the API as well as the UI; a permitted drop sets the value defined by Q-08 and logs activity; keyboard alternative exists.
- **Evidence:** API tests for forbidden transitions; browser check.

### W9 — Projects workspace
- **Prerequisites:** W4–W6; **Q-03 answered** (A-PRJ-05, A-PRJ-06); P-15.
- **Scope:** project list; project details in the three-column family: team/images/folders/description; center child-order gallery/list with search and New order; right column with an explicit "Project pricing not available yet" state until S2, progress, costs and payments placeholders until B2/M4; child cards show work state and assignee only.
- **Exclusions:** project customer payments (M4).
- **Acceptance:** child cards never show their own payment status; new order from a project inherits the client; project work progress counts children correctly (cancelled-child treatment per Q-10 or shown as undecided).
- **Evidence:** tests; screenshots.

### W10 — Folder-open helper *(optional)*
- **Prerequisites:** W4; **Q-23 answered** with a helper approach.
- **Scope:** allow-listed protocol/helper that opens a directory only; installation instructions; detection of helper absence.
- **Exclusions:** opening files, executing commands, arbitrary paths outside configured roots.
- **Acceptance:** a path containing command syntax is refused; absence of the helper is reported, never shown as success.
- **Evidence:** security review notes; manual test record on Windows.

### P3 — Partner details and history
- **Prerequisites:** W1, W9.
- **Scope:** company details with company order/project history; contact details with filters for company history, handled-by-contact history and personal orders; phone-call view (name, quantity, specifications, unit/total price for permitted users, status; expandable project children).
- **Exclusions:** repeat-order with prices (needs C7).
- **Acceptance:** an order for a company handled by a contact never appears as that contact's personal order; prices hidden without permission at API level.
- **Evidence:** tests; screenshots.

---

## Stage S — Agreed prices and customer receivables

### S1 — Manual agreed order price and receivable foundation
- **Prerequisites:** W4, P1; **Q-04, Q-05 (customer price tax basis), Q-34 answered**; P-28, P-29 confirmed.
- **Scope:** Work `AgreedPriceVersion` for standalone orders (manual source only); Finance schema foundation with customer receivable obligations and linked adjustments (representation per Q-04); first coordination workflows: *Agree order price* and *Cancel order* (`02` §4.4); `sales.agree_price` permission; AgreedPriceCard in Order details column 3 (current price, version history with reasons) and agreed price on dashboard cards for `selling_price` viewers. Settlement state stays `unavailable` (P-12) — receivables exist but payments are not recordable yet.
- **Cancellation until Q-10:** the workflow leaves the receivable amount unchanged and records it as "cancellation treatment pending", visible later in M4/M6; nothing is written down automatically.
- **Exclusions:** calculation-sourced prices (C7), project prices (S2), payments (M4), reductions below paid (M4), receivable UI in Cash & Bank.
- **Acceptance:** an order can be priced with no calculator template; the first price creates exactly one receivable equal to it; a change requires a reason and adds one adjustment equal to the delta in the same transaction; a project child order cannot receive a price under S1; a fault injected after the Work write leaves neither version nor adjustment; retried agree with the same key creates one version; stale version returns 409; a user without `sales.agree_price` gets 403; settlement state remains `unavailable` and the order never shows Completed.
- **Evidence:** integration tests incl. fault injection and idempotency; screenshots of the price card.

### S2 — Project agreed pricing
- **Prerequisites:** S1, W9; **Q-07 answered**.
- **Scope:** the chosen project pricing option from `02` §8.5 (A, B, C1 or C2): project-level price history, the project receivable with linked adjustments, *Agree project price* workflow, project pricing card in W9's right column; child-order prices only if the option uses them.
- **Exclusions:** project payments (M4).
- **Acceptance:** scenario B pricing part per the chosen option; project child orders never get a receivable; each change to the authoritative project price adds exactly one linked adjustment; the option's child-cancellation rule is tested.
- **Evidence:** integration tests; screenshot of the project pricing card.

---

## Stage C — Catalog and calculation

### C1 — Parameter categories and field definitions
- **Prerequisites:** F4.
- **Scope:** categories for materials and services; field definitions (text, number with unit, choice, dimensions, yes/no; required/default; choices; order); rename/reorder; archive on removal when used; versioning rules for type/unit changes.
- **Exclusions:** item values UI (C2); formula dependency checks (C5 adds them).
- **Acceptance:** removing a used field archives it and old values remain readable (scenario I); changing a used number field's unit is rejected unless a new version is created; reordering does not change stored values.
- **Evidence:** tests.

### C2 — Materials and services items; parameter designer UI
- **Prerequisites:** C1.
- **Scope:** items with category-specific values; "Edit values" vs category editor; Materials & services tab with category filter and **Add parameter** control (reference `09`, corrected).
- **Exclusions:** prices.
- **Acceptance:** filtering by a paper category shows no service rows; required fields enforced server-side; values of archived fields display read-only.
- **Evidence:** tests; screenshot.

### C3 — Supplier prices and internal rates
- **Prerequisites:** C2, P1; **Q-05 (field semantics) answered**; Q-14 (validity fields).
- **Scope:** manual supplier price records with all A-PUR-02 attributes; history list per item/supplier; internal machine/labor rates; Supplier prices tab (reference `10`).
- **Exclusions:** automatic best-price comparison; purchase-sourced prices (B1 adds the link).
- **Acceptance:** editing a price creates a new history entry and keeps the old one; 5,000 and 10,000 batch prices are shown as different bases, not ranked as equivalent; currency is shown on every amount.
- **Evidence:** tests; screenshot.

### C4 — Formula engine for the beta
- **Prerequisites:** **Q-15 answered**.
- **Scope:** port R-01 into the Application layer with the approved function catalog, explicit rounding, units policy, missing-input states, cycle detection, complexity limits.
- **Exclusions:** UI; persistence.
- **Acceptance:** cycle rejected with the cycle path; division by zero and missing input produce typed errors, not zero; ported tests plus new tests for each catalog function and rounding mode pass.
- **Evidence:** unit test results.

### C5 — Calculator templates and versions
- **Prerequisites:** C4, C1, W1; P-32.
- **Scope:** templates, versions (Draft/Published/Retired), immutability trigger, one draft per template, publish validation including catalog field-version references and archived-field checks; field sensitivity classes as independent permissions, required-permission sets propagated as the union of dependencies, explicitly authorized releases validated at publish, designer DTOs that withhold restricted rate values and stored defaults from designers lacking those classes; order type ↔ template link (R-02, R-03).
- **Exclusions:** designer UI (C6); order calculations (C7).
- **Acceptance:** published version cannot be updated or deleted even by direct SQL (trigger); publishing a template that references an archived incompatible field fails with a clear error; previous published version becomes Retired; a field computed from a supplier rate and an estimated cost requires both `supplier_price` and `estimated_cost`; publishing fails when such a field is shown to `selling_price` users without an authorized release; a designer without `supplier_price` sees the rate source but not its value or stored default.
- **Evidence:** tests.

### C6 — Calculator designer UI
- **Prerequisites:** C5, C3.
- **Scope:** three-pane designer (components left, form center, selected-field settings right) with per-column scrolling; formula editor with field insertion and validation feedback; rate source configuration (supplier price / internal rate, match specifications, quantity basis, manual price selection); preview with example values; publish (reference `11`, corrected logo/scrolling).
- **Exclusions:** unrestricted Excel features.
- **Acceptance:** invalid formula is shown inline and blocks publish; preview never writes to orders; draft edits do not affect any order.
- **Evidence:** component tests; screenshots.

### C7 — Order calculation in Order details
- **Prerequisites:** C5, C6, W4, S1; **Q-12, Q-26 answered**; Q-14 for price matching; P-32, P-34.
- **Scope:** column 3 calculator for the order's type; server-side evaluate endpoint for live feedback (writes nothing); inputs; explicit price selection with review; immutable calculation results (version, inputs, outputs, selected-price snapshots); *Accept calculation as agreed price* workflow reusing S1's price and receivable path; "calculation differs from agreed price" indicator; estimated cost per Q-26; order-type change keeps earlier results as history (Q-12 for presentation); New order calculator area enabled.
- **Exclusions:** automatic recalculation on template or price change; any write to the agreed price from saving a calculation.
- **Acceptance:** scenario G (template and price changes leave prior results unchanged until explicit reviewed recalculation); saving a new calculation leaves the agreed price and receivable unchanged; accepting a result creates a price version with source = that result and one receivable adjustment; user with "Order pricing" role can calculate and sees the released selling price; leakage tests for a user without cost/supplier classes: runtime DTO, validation errors, evaluate responses and template endpoints contain no restricted field key, label, value or formula; submitting a restricted input key is rejected; cost fields follow Q-26 at API level.
- **Evidence:** integration and leakage tests; screenshot vs reference `01` column 3.

---

## Stage B — Purchasing and actual costs

### B1 — Purchases and cost allocations
- **Prerequisites:** C2, C3, W1, P1, S1 (Finance obligation foundation); **Q-04, Q-05 (cost and payable basis) answered**.
- **Scope:** purchases with lines, supplier, date, currency, explicit unit/price basis; *Record purchase* workflow creating the purchase and its supplier payable atomically (A-PUR-09); *Correct purchase amount* workflow with a linked payable adjustment; allocations to order, project or overhead, remainder unallocated; optional "save as supplier price from purchase"; Purchases tab and purchase panel **without** Paid now (reference `08`).
- **Exclusions:** payments and Paid now (M5); stock; OCR/import.
- **Acceptance:** every saved purchase has exactly one payable equal to its total, including with no payment; a fault injected after the purchase insert leaves neither purchase nor payable; Σ allocations > line total is rejected under concurrent requests; allocating the same amount to a project and its child is impossible by construction; scenario B cost part (240,000 + 20,000 = 260,000); retried save with the same idempotency key creates one purchase and one payable.
- **Evidence:** integration tests.

### B2 — Cost information in order and project details
- **Prerequisites:** B1, C7, W9.
- **Scope:** column 3 cards for estimated cost (from the calculation result) and actual cost (from allocations) with "counted once" project breakdown; Add purchase contextual action opening the shared purchase panel.
- **Exclusions:** supplier settlement figures (M5).
- **Acceptance:** actual cost does not change when a purchase is paid (verified again in M5); users without the cost class see neither number in API nor UI.
- **Evidence:** tests; screenshots vs reference `02`.

---

## Stage M — Cash & Bank (split deliberately; no single "build finance" task)

### M1 — Money model, accounts and manual movements
- **Prerequisites:** B1, F4; **Q-20 (overdraft), Q-25, Q-32 answered** (Q-04 already answered for S1); P-22, P-23, P-27.
- **Scope:** accounts (cash/bank, currency, opening amount and date, responsible employee informational); manual incoming/outgoing movements with purpose, party, business date, recorded-at/by; Transactions and Accounts tabs; adaptive transaction panel (basic fields, "More options"); account local history; same-currency totals only.
- **Exclusions:** transfers, allocations, corrections.
- **Acceptance:** double-submit with one idempotency key yields one movement; cash account cannot go negative (P-23 confirmed or replaced); totals never mix currencies; cash account shows a cash icon.
- **Evidence:** tests; screenshots vs references `05`, `06`.

### M2 — Internal transfers
- **Prerequisites:** M1.
- **Scope:** linked out/in legs, separate fee, explicit in-transit per Q-20; transfer preview.
- **Acceptance:** scenario "transfer leaves same-currency aggregate unchanged excluding fees"; failure of either leg leaves neither.
- **Evidence:** tests.

### M3 — Corrections and reversals
- **Prerequisites:** M1.
- **Scope:** reverse/replace posted movements with reason; links visible in history; permission distinct from posting.
- **Acceptance:** original remains readable and linked; balance reflects reversal; correction never creates an outgoing refund movement by itself.
- **Evidence:** tests.

### M4 — Customer obligations and payments
- **Prerequisites:** M1, M3, S1, S2; **Q-33 answered**; Q-06 if more than one currency is used for customer payments; Q-10 (project completion with cancelled children); P-31.
- **Scope:** Record payment against the existing receivables of standalone orders and projects, from order/project details and from Transactions (same records); allocation across same-client obligations; unapplied client advances; Finance implementation of `ISettlementStateReader` (`not_priced`, `outstanding`, `settled`) replacing the `unavailable` default (P-12); price reduction below the allocated amount with the treatment chosen in Q-33, recorded in the same transaction as the price change (`02` §8.4); customer payments card in column 3; receivables view in Cash & Bank including "cancellation treatment pending" items.
- **Exclusions:** refunds as money movements (M6); custody (Q-17).
- **Acceptance:** scenario A (agreed 150,000; 30,000 cash + 50,000 bank ⇒ 70,000 due; finish ⇒ Awaiting payment; 70,000 ⇒ Completed); scenario B payment part (project receipt never shown on child orders); agreed 150,000, paid 120,000, reduced to 100,000 ⇒ receivable 100,000 and an explicit 20,000 treatment per Q-33, no allocation silently deleted; a payment before any agreed price becomes an unapplied advance and the order shows `not_priced`; repeated Save creates one payment; concurrent payments cannot over-allocate; project child order exposes no payment endpoint.
- **Evidence:** integration tests incl. concurrency; screenshots.

### M5 — Supplier settlements and Paid now
- **Prerequisites:** M4, B1; **Q-18 answered**.
- **Scope:** pay existing supplier payables (created in B1); supplier advances and their application; supplier refunds; Paid now added as the optional last step of the *Record purchase* workflow; supplier settlement card in order/project details.
- **Acceptance:** scenario C (100,000 paid 60,000 ⇒ 40,000 unpaid and 100,000 cost); paying twice cannot over-allocate; applying an advance creates no movement; injected failure at the payment step leaves neither purchase, payable nor payment.
- **Evidence:** tests including fault injection.

### M6 — Cancellation and refunds
- **Prerequisites:** M4; **Q-10 answered**.
- **Scope:** receivable treatment on cancellation per Q-10 inside the *Cancel order or project* workflow, including resolving items left "cancellation treatment pending" by S1; refund-due obligation; partial refunds as outgoing movements; limits per A-FIN-11.
- **Acceptance:** scenario F (cancel paid order, authorize 100,000, refund 50,000 ⇒ 50,000 remaining while order stays cancelled); refund above eligible amount rejected; cancelling never records a refund movement by itself.
- **Evidence:** tests.

### M7 — Employee expense advances and reimbursements
- **Prerequisites:** M5, F5; Q-17 if employee-held client cash is included.
- **Scope:** Employees tab with four separate balances; expense advance issue, settlement against purchases, personal contribution, cash return, reimbursement obligation and payment, in the shared details/action panel (reference `07`).
- **Acceptance:** scenario D (50,000 advance, 45,000 purchases ⇒ 5,000 held; return 5,000 ⇒ 0 held and cash +5,000); categories never netted.
- **Evidence:** tests; screenshot with uniform avatars.

### M8 — Manual salary periods
- **Prerequisites:** M7; **Q-19 answered**.
- **Scope:** salary preparation panel (base, overtime, job-based pay, bonuses, manual deductions), approval as obligation, payments with oldest-first editable allocation, salary advances and their application, arrears per period.
- **Exclusions:** statutory calculations (A-GEN-08).
- **Acceptance:** scenario E (net 300,000 − advance 100,000 = 200,000; + arrears 50,000 = 250,000; pay 150,000 ⇒ 50,000 old + 100,000 current, 100,000 remains); excess payment requires explicit purpose.
- **Evidence:** tests.

### M9 — Balance checks
- **Prerequisites:** M1–M3; Q-20 (reconciliation granularity).
- **Scope:** record counted/statement balance at a cutoff, compare, save; explicit authorized adjustment with reason as a separate action.
- **Acceptance:** saving a discrepancy posts nothing; adjustment requires its own permission and reason.
- **Evidence:** tests.

### M10 — Other money purposes
- **Prerequisites:** M1; **Q-21 answered**.
- **Scope:** funding/capital, loan principal in/out, interest, equipment purchases as distinguishable purposes.
- **Exclusions:** loan schedules, general ledger.
- **Acceptance:** these movements are excluded from sales and ordinary-expense totals.
- **Evidence:** tests.

---

## Stage R — Reports (split; no single "build designer" task)

### R1 — Report sources, field catalog and runner API
- **Prerequisites:** M4, B1, C7; **Q-16 answered**; Q-06 for any cross-currency total; P-16.
- **Scope:** declared sources with grain and safe relationships; field catalog with sensitivity classes, types, aggregatability and currency; runner API (filters, grouping, sorting, totals, pagination) enforcing permissions at execution.
- **Exclusions:** designer UI, exports.
- **Acceptance:** scenario H at API level; one-to-many join test proves no duplicated sums; mixed-currency total refused or split per currency; quantities of different units are not summed.
- **Evidence:** integration tests.

### R2 — Report designer
- **Prerequisites:** R1.
- **Scope:** template CRUD; field selection with labels/formats; filters and runtime filters; grouping, sorting, totals; reorder/remove controls (reference `12`, corrected); template access; versioning of templates.
- **Acceptance:** a template shared with a restricted user runs without forbidden fields for that user; designer cannot select fields the designer cannot see.
- **Evidence:** tests; screenshots.

### R3 — Runner UI, print and export
- **Prerequisites:** R2; package approval for PDF/Excel generation.
- **Scope:** saved-template list, runtime filters, run, inspect, print, export PDF/Excel from the executed result (reference `13`, status colors from global tokens).
- **Acceptance:** export contents equal on-screen results for the same run; restricted user's export lacks forbidden fields (scenario H via export); export requires `reports.export`.
- **Evidence:** tests comparing export with result; sample exported files inspected.

---

## Stage Z — Integrated beta readiness

### Z1 — Beta readiness review
- **Prerequisites:** all slices the user selects for the pilot; **Q-24 answered**.
- **Scope:** migrations on a clean and on a populated beta database; backup and restore exercise including files; full scenario pack A–J executed end to end in a browser; scenario J (concurrent edit) included; pilot with real users; written known limitations.
- **Exclusions:** warehouse, statutory payroll (A-GEN-05, A-GEN-08).
- **Acceptance:** each scenario A–J has a recorded pass with steps; restore reproduces data and files.
- **Evidence:** readiness report. Passing builds and tests alone never mean production-ready.

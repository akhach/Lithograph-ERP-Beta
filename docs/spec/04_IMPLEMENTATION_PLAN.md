# 04 — Implementation plan

**Revision 2.65.** Aram approved the salary-payment policies A-FIN-84…87 for synthetic testing only. Q-25 remains open for individual assignments and remaining grants. Salary payment implementation requires separate authorization; no UI, permission grants, migrations, database work or operational use is authorized.

**Revision 2.64.** Aram approved the bounded salary draft and approval policies (A-FIN-79…83), with the own-salary and unverifiable-identity restriction. Q-25 remains open for individual assignments and other grants. This is documentation only, not implementation authorization. Earlier revision notes follow.

**Revision 2.63.** Aram chose M8 proposal option 1(a) and approved decisions 2–4 (A-FIN-75…78). Job allocation is deferred and Q-19 remains open for its future basis and policy. This is documentation only, not implementation authorization. Earlier revision notes follow.

**Revision 2.62 — 30 November 2026.** The M7 reimbursement payout correction backend/API is implemented for synthetic testing (A-FIN-70…74); see [finance §26](modules/finance.md#26-correct-an-already-made-reimbursement-payout--backendapi-only). Earlier revision notes follow.

**Revision 2.61 — 29 November 2026.** The M7 reimbursement payout backend/API is implemented for synthetic testing (A-FIN-66…69); see [finance §25](modules/finance.md#25-record-an-already-made-reimbursement-payout--backendapi-only). Earlier revision notes follow.

Status: **Proposed**, revision 2.60 — 28 November 2026. Slices F1–F7, P1, P2, W1–W9, P3, S1, S2, C1, C2, C3, C3a, C4, and C5 are complete. C6 is implemented and corrected. C7a, C7b, and C7c are implemented. B1a, B1b, B1c, and B1d are implemented. A purchase price is a third manual calculator source (A-PUR-30). B2 is implemented, including the optional estimated-cost designation (A-CAL-24). M1a accounts and opening amounts are implemented. The immediate-transfer checkpoint is implemented: one internal movement writer and fee-free same-day transfers. M3a corrects a recorded immediate transfer and does not complete M3. Fees, in-transit transfers, and generic movement posting are not implemented. M4a, M4b, M4c, and M4d are implemented. A receipt can be allocated. Allocation does not move account money. Settlement is derived per record. A confirmed price reduction below allocations releases that excess as unapplied credit for the same customer. The M6 decision checkpoint can commit an excess to refund due (A-FIN-48 through A-FIN-52). The Director decision screen is implemented for synthetic testing. Recording an authorized payout is A-FIN-53. The payout cap serializes on one authorization epoch. The payout-entry form is implemented for synthetic testing. The payout correction is A-FIN-54 through A-FIN-57, for synthetic testing. The Director correction screen is implemented for synthetic testing. A dedicated workflow for money a customer explicitly returns from a genuine refund is deferred for the beta. Q-10 is not fully resolved. Example 1 (A-FIN-58 through A-FIN-62) and example 2 through confirmation (A-FIN-63 through A-FIN-65) of `docs/reviews/employee-expense-foundation.md` are approved for synthetic testing. Paying a reimbursement and the rest of that packet are not approved. The M4 design is `modules/finance.md` §17. Layout was checked against measured 1366×768 and 1920×1080 screenshots (`IMPLEMENTATION_STATUS.md`). It is not production-ready. W8's normal-mouse drag check is still pending; W10 waits on Q-23. Q-07 is resolved (A-PRC-19). Q-05 is resolved (A-PRC-08, A-PUR-10, A-PUR-11, A-CAL-23, A-PUR-20…25). Q-45…Q-48 are resolved (A-PUR-26…29). Q-49 and Q-50 are resolved. Q-33 is resolved as customer credit (A-PRC-20). The finish part of Q-10 is resolved (A-CMP-08). Quantity-break matching, basis conversion, and Q-06 stay open (current state: `IMPLEMENTATION_STATUS.md`).

Revision 2.60: the Example 2 confirmation screen is on purchase details for synthetic testing. It uses the existing personal-contribution command. Staff choose an active employee by name. A mistaken entry still cannot be corrected. Paying the reimbursement stays out. Q-17 stays open. Q-10 is not resolved. Operational use is not declared (A-FIN-28).

Revision 2.59: example 2 through confirmation is implemented for synthetic testing. One command records a personal contribution against the supplier remainder and creates the linked approved reimbursement due. Company cash does not move. Paying that reimbursement stays out. Q-17 stays open. Q-10 is not resolved. Operational use is not declared (A-FIN-28).

Revision 2.58: the Example 1 staff screens are implemented for synthetic testing. Cash & Bank → Employees issues an advance and records unused cash returned. The purchase details panel applies an outstanding advance. Staff choose an employee or an advance; they do not type an identifier. A mistaken entry still cannot be corrected. Personal contributions, reimbursement approval and payment, salary, M8, and employee-held client cash stay out. Q-17 stays open. Q-10 is not resolved. Operational use is not declared (A-FIN-28).

Revision 2.57: example 1 of the employee-expense packet is approved for synthetic testing as A-FIN-58 through A-FIN-62. The first M7 checkpoint records one expense advance, applies it to one purchase with Paid now off, and records unused cash returned. There is no staff screen and no correction. Personal contributions, reimbursement approval and payment, salary, M8, and employee-held client cash stay out. Q-17 stays open. Q-10 is not resolved. Operational use is not declared (A-FIN-28).

Revision 2.56: the beta defers a dedicated workflow for money a customer explicitly returns from a genuine refund. The original payout stays. That return is not reusable credit and does not increase the refund due. The later classification, partial versus full treatment, and who may record a linked return stay open. Q-10 is not fully resolved. The employee-expense packet is `docs/reviews/employee-expense-foundation.md`. Its recommendations are not approved. No rule id is assigned. Q-17 stays open. M7 and M8 are not started. Operational use is not declared (A-FIN-28).

Revision 2.55: money a customer sends back after a refund is proposed in `docs/reviews/customer-returned-refund-money.md`. Its recommendations are not approved. No rule id is assigned. The completed payout correction is unchanged. M7 is not started.

Revision 2.54: the Director payout-correction screen is implemented for synthetic testing. It uses A-FIN-54 through A-FIN-57 and the existing correction command. No permission, schema, or backend change was added. Money the customer sends back later stays open. M7 is not started.

Revision 2.53: the four owner recommendations in `docs/reviews/customer-refund-payout-corrections.md` are approved for synthetic testing as A-FIN-54 through A-FIN-57. The backend correction is implemented. The correction screen is not. Money the customer sends back later stays open. M7 is not started.

Revision 2.52: the customer-refund payout-correction packet is proposed in `docs/reviews/customer-refund-payout-corrections.md`. Its choices were not approved at that revision. No rule id was assigned. The correction was not implemented. Money the customer sends back later stays open. M7 is not started.

Revision 2.51: a forbidden payout POST stays recoverable, and a cancellation decision confirmed or recovered on the same order or project page reveals the empty payout form (A-FIN-53). No payout is sent automatically. A payout correction and money the customer sends back later are not started. M7 is not started.

Revision 2.50: the customer-refund payout form is implemented for synthetic testing (A-FIN-53). It uses the existing recorder read and the existing payout command. A payout correction and money the customer sends back later are not started. M7 is not started.

Revision 2.49: the PostgreSQL payout cap serializes on one authorization epoch, so two independent transactions cannot both pass it (A-FIN-53). The sealed decision and its receipt commitment stay unchanged. When the Director decision is recorded and the current payout figures cannot be reread, the panel keeps the known authorization and does not invent paid or remaining amounts. The payout-entry form, a payout correction, and money the customer sends back later are not started. M7 is not started.

Revision 2.48: recording an authorized customer-refund payout is implemented for synthetic testing (A-FIN-53). `finance.record_customer_refunds` is delegable and catalog synchronization grants it to the Director role only. The existing read-only decision shows the amount authorized, the amount paid back, and the amount still to refund. The payout-entry form, a payout correction, and money the customer sends back later are not started. M7 is not started.

Revision 2.47: the Director cancellation-decision screen is implemented for synthetic testing. It uses the existing preview, confirm, and recovery commands, and a narrow read of the saved decision by order or project. A work-only response does not contain the refund figures. Paying the refund is not started. No permission was added. M7 is not started.

Revision 2.46: the stored cancellation decision is sealed. At commit its refund due equals its commitment lines, a committed row cannot change, and an inconsistent commitment rolls back. A customer-money receipt read shows allocated, committed, and unapplied amounts separately. Paying the refund is not started. No permission was added. M7 is not started.

Revision 2.45: the M6 decision checkpoint is implemented for synthetic testing. Choices 1 through 5 at `b8b684e` are A-FIN-48 through A-FIN-52 for that checkpoint only. Paying the refund is not started. No permission was added. M7 is not started.

Revision 2.44: M6 cancellation and customer refunds are proposed in `docs/reviews/customer-cancellation-refunds.md`. The recommendations were not approved at that revision.

Revision 2.43: the supplier-settlement card is implemented for synthetic testing. Decisions 1 through 4 are A-FIN-44 through A-FIN-47. The read does not assign a purchase remainder to an order or a project. No permission was added. M6 is not started.

Revision 2.42: the supplier-settlement card is proposed in `docs/reviews/supplier-settlement-card.md`. The proposal is not approved. No rule and no slice code are assigned. The card is not started. M6 is not started.

Revision 2.41: M4d is implemented. A confirmed reduction below effective allocations releases the newest posted allocations and leaves that money unapplied for the same customer. No migration was added. Refund due stays in M6. The parameterless reader remains the cannot-answer constant.

Revision 2.40: M4c is implemented. Settlement is derived per owner from the receivable and its allocations. M4d was not started at that revision. The parameterless reader remains the cannot-answer constant.

Revision 2.39: M4b is implemented. M4c and M4d were not started at that revision. The parameterless settlement reader still returned unavailable.

Revision 2.38: M4a is implemented. M4b, M4c, and M4d were not started at that revision.

Revision 2.37: M4a–M4d were specified and not started. The allocation schema and the price-reduction rejection land together in M4b. Customer credit is M4d. Per-record settlement is M4c. P-31 and P-59…P-65 are confirmed for those scopes.

Revision 2.36: M4 is proposed as four checkpoints in `modules/finance.md` §17. P-59…P-65 are not approved. Q-33, Q-10, and P-31 stay open. No payment is implemented.

Revision 2.35: M3a is implemented for recorded immediate transfers. P-55…P-58 are approved for that scope, including effective history. Fees, in-transit transfers, payments, opening corrections, and the rest of M3 stay deferred.

Revision 2.33: immediate fee-free transfers are implemented. P-50…P-54 are confirmed. P-55 is not approved. Fees, in-transit transfers, generic posting, and M3 stay deferred.

Revision 2.32: present-tense status for B1c, B2, and M1a matches what is implemented. M1a does not satisfy the movement prerequisite of later finance slices. P-50, P-51, and P-52 are unapproved recommendations. No movement migration is authorized.

Revision 2.31: M1a is implemented. P-44, P-45, P-46, and the view and management parts of P-47 are confirmed. Q-49 and Q-50 are resolved. P-48 is not approved. Movements and payments were not started at that revision.

Revision 2.30: M1 was specified as a proposal in `modules/finance.md`. P-44…P-49 and Q-49…Q-50 were not approved at that revision. Payments were not started.

Revision 2.29: B2 may designate one calculated number as the total estimated cost (A-CAL-24). The order card reads that saved output. Payments are not started.

Revision 2.28: B2 shows actual cost from effective allocations and reports that no saved output is designated as an estimated-cost total. Payments are not started.

Revision 2.27: A-PUR-30 is implemented. A calculator can select a purchase-price version manually. B2 and payments were not started at that revision.

Revision 2.26: B1d is implemented. B2 and payments were not started at that revision. Calculator rate selection is unchanged.

Revision 2.25: B1c is implemented. B1d, B2, and payments were not started at that revision.

Revision 2.24: B1b is implemented. B1c, B1d, B2, and payments were not started at that revision.

Revision 2.23: B1a is implemented. B1b, B1c, B1d, and payments were not started at that revision.

Revision 2.22: the B1a task records A-PUR-26…29 and authorizes B1a only. B1b, B1c, B1d, and payments stay out of this slice.

Revision 2.21: B1 preparation records A-PUR-20…25 and splits B1 into B1a–B1d. The design is `modules/purchasing.md`. No implementation and no migration. Q-47 and Q-48 block B1a. Q-45 and Q-46 also block B1c. The recommendations in that module spec are not approved.

Revision 2.20: C7c acceptance recovery keeps the original financial request while it is unresolved. An earlier calculation or a calculation for a previous order type remains an unresolved policy and stays temporarily rejected. That rejection is not an approved business rule. No migration.

Revision 2.19: C7c accepts a saved calculation as the agreed price of a standalone order through the existing S1 workflow. It adds no business rule. Whether an earlier calculation or a calculation for a previous order type may be accepted is not decided; C7c temporarily rejects both. Migration `20261015061030_AddCalculationPriceSource`.

Revision 2.18: C7b correction. A calculation save takes the Work order advisory lock, and the project lock first when the order is a project child, then re-reads the order. Stored decimal outputs round-trip at full `decimal` precision. A committed result rejects a later child insert. No new business rule. C7c is not started. Migration `20261015052247_SealCalculationResultChildren`.

Revision 2.17: C7b stores immutable calculation results and adds the order and New order calculator. It adds no business rule. C7c is not started. Migration `20261014223550_AddCalculationResults`.

Revision 2.16: C7 is split. C7a is server-side evaluation, permission checks, and manual rate selection. C7b is immutable saved results and the order and New order calculator UI, including the order-type-change presentation (A-CAL-22). C7c is Director acceptance through the agreed-price workflow. C7a does not store a calculation result. No migration.

Revision 2.15: C6 correction and usability pass. Draft controls stay disabled while a save, publish, release, revision, or version load is in progress. Validation messages sit beside the related control. A sample edit clears the previous test result. Unit dialog errors stay inside the dialog. A new table and its new columns save together through a request-local parent id. The current engine is 3.0 because recording input states changes the state set (`modules/calculation.md` §4). Published and retired versions keep the major they were published with. Measured screenshots are 1366×768 and 1920×1080. C7 was not started at this revision. Q-42(b) and Q-44 were open.

Revision 2.14: C6 test results include a visible input. An input-only draft no longer returns an empty field list, and `width * 2` returns 200 mm. Full-resolution screenshots were not captured. C7 is not started. Q-42(b) and Q-44 stay open.

Revision 2.13: C6 correction. Formula references follow field identity, a dirty version switch asks Stay / Leave, and release authorization waits for a saved token. Full-resolution screenshots were not captured. C7 is not started. Q-42(b) and Q-44 stay open.

Revision 2.12: C6 implements the calculator designer and the explicit test action (A-CAL-19). Full-resolution screenshots were not captured. C7 is not started. Q-42(b) and Q-44 stay open.

Revision 2.11: Q-42(a) is resolved (A-CAL-19). Q-42(b) and Q-44 stay open.

Revision 2.10: C5 is complete. Calculator templates follow `modules/calculation.md` §9, §10, and §13. Q-44 stays open.

Revision 2.9: C4 is complete. The formula engine follows `modules/calculation.md` §3–§8. Calculator input decimal places are 0–8.

Revision 2.8: C3a is complete. Supplier quotation quantities follow A-PUR-18.

Revision 2.7 (calculator review): C3a added for fractional supplier quantities (A-PUR-18). C4–C7 rewritten against A-CAL-07…14 and `modules/calculation.md`. C6 no longer has a preview (A-CAL-14) or specification matching (Q-14). C7 accepts a calculation as an agreed price only for standalone orders (A-PRC-19).

Revision 2.6: C3 is complete. Supplier quotations and internal rates follow A-PUR-10…17. Recoverable-tax cost treatment stays open for B1. Quantity-break matching and price-basis conversion stay open for C7. Display rounding for currencies other than AMD stays open.

Revision 2.5: C2 is complete. Items store category-specific values (A-CAT-02, A-CAT-03). The Materials & services tab filters by category and links Add parameter to Settings → Parameters. Supplier prices remain C3.

Revision 2.4: C1 is complete. Categories and field definitions follow A-CAT-01 and A-CAT-03. Item values and the Materials & services tab remain C2. Formula dependency checks remain C5.

Revision 2.3: S2 is complete. Its acceptance follows A-PRC-10 and A-PRC-19: an amount change adds one linked adjustment, and a tax-only change adds none.

Revision 2.2 (finance review): S1 prerequisites, scope and acceptance aligned with A-PRC-07…14; S1 now waits only on the AMD part of Q-32, Q-36, Q-37 and confirmation of P-35 and P-36. B1 and M1 prerequisites updated. "First coordination workflow in S1" corrected: earlier slices already use coordination workflows; S1 adds the first Work-to-Finance one.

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
W1 ─ C1 ─ C2 ─ C3 ─ C4 ─ C5 ─ C6 ─ C7a ─ C7b ─ C7c (needs S1)
S1, C3 ─ B1 ─ B2
B1 ─ M1a (accounts only) ─ immediate transfers ─ M3a (immediate-transfer record correction only)
M1a alone does not authorize M2. Immediate transfers add the movement foundation and fee-free same-day transfers. Fees and in-transit handling remain deferred, so M2 is not complete. Those remaining M2 items are not a prerequisite for M3a.
M3a does not authorize M4. M4a, M4b, M4c, and M4d are implemented. M5a, one already-made supplier payment from one AMD account, M5b Paid now, M5c supplier-payment correction, M5d supplier advances, and M5e supplier refunds are implemented for synthetic testing. The read-only supplier-settlement card is implemented for synthetic testing. After an accepted M4, and not before: M5 ─ M6 ─ M7 ─ M8 ─ M9 ─ M10
M4, C7, B1 ─ R1 ─ R2 ─ R3
all ─ Z1
```

Cross-module infrastructure is introduced once, where it is first needed: command runner, tracked-write validation and lock helper in F3 (first transactional writes); idempotency store in P1 (first create command that can be retried); first Work-to-Finance coordination workflow and the financial idempotency class in S1.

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
- **Scope:** company details with company order/project history; contact details with filters for company history, handled-by-contact history and personal orders; phone-call view (name, quantity, specifications, unit/total price for permitted users, status; expandable project children). Prices became available in S1 as the agreed total only; a unit price is never derived from it (P-36).
- **Exclusions:** repeat-order with prices (needs C7).
- **Acceptance:** an order for a company handled by a contact never appears as that contact's personal order; prices hidden without permission at API level.
- **Evidence:** tests; screenshots.

---

## Stage S — Agreed prices and customer receivables

### S1 — Manual agreed order price and receivable foundation
- **Prerequisites:** W4, P1, P3. Approved: A-PRC-07…18 (Q-04, the customer part of Q-05, Q-34, the AMD part of Q-32, Q-36, and Q-37). P-28, P-29, the financial part of P-27, P-35, and P-36 are confirmed. P-37 is the concurrency and lock rule. Design: `02` §8.8.
- **Scope:**
  - Work: immutable `AgreedPriceVersion` for standalone orders, manual source only (A-PRC-11), AMD only (A-PRC-13), explicit tax treatment (A-PRC-08, Q-36).
  - Finance: schema foundation with customer receivable obligations and immutable linked adjustments (A-PRC-07, A-PRC-10), and the cancellation-pending marker (A-PRC-14).
  - Coordination: *Agree order price* and *Cancel order* (`02` §4.4, §8.8). Cancel replaces the current Work-only cancel for every order.
  - Platform: the `financial` idempotency class with no expiry (A-PRC-12, `02` §6) and a read-only lookup of a committed approval by key.
  - Access: Director-only approval (A-PRC-09, P-35), including the role-administration rejection. No permission is granted to staff.
  - UI: AgreedPriceCard in Order details column 3 (current price, tax treatment, version history with reasons, cancellation-pending marker); the approval form only for Director-role holders; the agreed total on dashboard cards and in partner history for `selling_price` holders (P-36). Projects and project children keep their current "pricing not available" states.
  - Settlement stays `unavailable` (P-12): receivables exist, but no payment can be recorded and nothing shows Paid or Completed because of a price.
- **Exclusions:** calculation-sourced prices (C7); project prices (S2); payments and allocations (M4); reductions below paid (M4, Q-33); receivable write-down or refund-due on cancellation (M6, Q-10); receivable screens in Cash & Bank; currencies other than AMD; tax calculation; unit-price derivation; any change to development business data or seeded prices.
- **Acceptance (executed tests; real PostgreSQL test database through the P-18 guard):**
  1. A Director prices an order whose type has no calculator template. Exactly one version (sequence 1) and one receivable exist; the receivable has one adjustment equal to the amount, linked to the version; both store `AMD`.
  2. A change with a reason creates sequence 2 and exactly one adjustment equal to new − old, in the same transaction; the receivable equals the latest price. A change without a reason is rejected and writes nothing. A reduction to a smaller allowed amount works. Changing only the tax treatment creates a version and no adjustment. Resubmitting the current amount and treatment is rejected as no change.
  3. Amount, currency and tax validation follow the answers to Q-32 and Q-36: a non-AMD currency, a missing tax treatment, and each amount the answers exclude are rejected with 400 and write nothing.
  4. A project child order cannot be priced; nothing is written.
  5. A fault injected after the Work write, and one after the Finance write, each leave no version, receivable, adjustment, activity entry or idempotency record.
  6. The same key and payload sent twice, and concurrently, create one version and one adjustment; the second response replays the same version id. The same key with a different amount returns 422 `IDEMPOTENCY_KEY_REUSED` and writes nothing. A financial idempotency record has class `financial` and no expiry; with the clock advanced past eight days, the same key still replays and never runs again. The unique (actor, key) indexes on versions and adjustments reject a direct duplicate insert.
  7. An uncertain response is recoverable: the lookup by key returns the committed version for the same actor, 404 for another actor, and 403 when the caller is no longer a Director.
  8. Two approvals sent concurrently with the same expected sequence: one succeeds and the other returns 409 `CONCURRENCY_CONFLICT`; one version and one adjustment exist. A stale expected sequence returns 409.
  9. Approve and cancel sent concurrently on the same priced or unpriced order: the end state is one of the two serial outcomes only; never a receivable on a cancelled order without the pending marker, and never a version created after the cancel committed (subject to Q-37).
  10. Cancelling a priced order keeps the receivable amount and adjustments unchanged and marks cancellation treatment pending; cancelling an unpriced order writes nothing in Finance; a cancelled child order never touches Finance.
  11. Authorization: 401 unauthenticated. 403 for a user holding every catalog permission except the Director role, including a reusable role that already holds `sales.agree_price`. Adding `sales.agree_price` to a non-system role through role administration is rejected. A replay by a user who has since lost the Director role returns 403. The Director role keeps `sales.agree_price` after catalog synchronization.
  12. Field projection: without `selling_price`, order details, dashboard cards and partner history omit the agreed price, versions, reasons and tax treatment; without `customer_money`, no receivable amount or adjustment is returned; the pending marker has no amount. Sorting or filtering by price is not offered and is rejected if requested.
  13. Settlement: standalone orders and projects still report `unavailable` after pricing; a priced, finished standalone order is Awaiting payment and never Completed or Paid; dashboard grouping is unchanged by pricing.
  14. Existing Work, Partner history, Access and idempotency tests still pass; frontend typecheck, lint, tests and build pass.
- **Evidence:** the tests above; the migration reviewed before it is applied to the beta test and development databases; screenshots at the P-17 viewports of the price card for a Director, for a `selling_price` holder without approval, and for a user without `selling_price`, plus a cancelled priced order showing the pending marker.

### S2 — Project agreed pricing
- **Prerequisites:** S1, W9; **Q-07 answered** (A-PRC-19, option B).
- **Scope:** option B from `02` §8.5: project-level price history, the project receivable with linked adjustments, *Agree project price* workflow, project pricing card in W9's right column. Child orders have no agreed customer price.
- **Exclusions:** project payments (M4).
- **Acceptance:** scenario B pricing part per A-PRC-19; project child orders never get a receivable; an amount change adds one linked adjustment and a tax-only change adds none (A-PRC-10); child changes do not move the project total or receivable.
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
- **Status:** complete. The C3 portions of Q-05, Q-14, and Q-32 are A-PUR-10…17. Reading supplier prices and recording them are separate permissions. Recoverable-tax treatment, quantity-break matching, basis conversion, and non-AMD display rounding stay open. Fractional supplier quantities were approved later (A-PUR-18) and are slice C3a.
- **Prerequisites:** C2, P1; **Q-05 (field semantics) answered**; Q-14 (validity fields).
- **Scope:** manual supplier price records with all A-PUR-02 attributes; history list per item/supplier; internal machine/labor rates; Supplier prices tab (reference `10`).
- **Exclusions:** automatic best-price comparison; purchase-sourced prices (B1 adds the link).
- **Acceptance:** editing a price creates a new history entry and keeps the old one; 5,000 and 10,000 batch prices are shown as different bases, not ranked as equivalent; currency is shown on every amount.
- **Evidence:** tests; screenshot.

### C3a — Fractional supplier quantities
- **Status:** complete (A-PUR-18).
- **Prerequisites:** C3; A-PUR-18 (approved).
- **Scope:** accept quoted batch quantity and range bounds per A-PUR-18 in the domain rule, request parsing, response formatting, and three database check constraints (new migration; the applied C3 migration is not edited); keep the range-order check; update the supplier-price tests and display tests.
- **Exclusions:** work-order quantities; quantity-break matching and basis conversion (Q-14); calculator use.
- **Acceptance:** `2.5`, `0.000001`, `999999999999`, and `0.5` are stored and returned without change; `0.0000001`, `2.5000000`, `0`, `-1`, `1e3`, `1,000`, and `999999999999.000001` are rejected with the field error and nothing is stored; existing whole quantities read back unchanged; a range end below a fractional start is rejected; a direct SQL insert with seven decimal places is rejected by the check; `2.5` per sheet displays as `2.5 sheets`; work-order quantity validation is unchanged.
- **Evidence:** tests; migration file.

### C4 — Formula engine for the beta
- **Status:** complete. Not production-ready. No persistence, API, permissions, or UI.
- **Prerequisites:** A-CAL-07…14 (approved); Q-38 answered; P-39…P-43 confirmed with the C4 amendments.
- **Scope:** a pure engine in `Lithograph.Application/Modules/Calculation/Engine` per `modules/calculation.md` §2–§8: ASCII tokenizer, depth-limited parser, key and `{fieldId}` binding, kind and unit checks, deterministic dependency analysis with cycle paths, compiled programs, typed field states, fixed-message errors, the 17-name catalog, the P-39 limits, memoized evaluation, and engine version 2.0. Port R-01 with the changes listed in §2.
- **Exclusions:** persistence; migrations; endpoints; UI; permissions and sensitivity classes; catalog, purchasing, or work reads; template element types beyond input and calculated fields.
- **Acceptance:** the 16 checks in `modules/calculation.md` §14 pass as unit tests.
- **Evidence:** calculation unit tests (39 passed) and architecture unit tests (11 passed); semantic changes from R-01 are listed in `IMPLEMENTATION_STATUS.md`.

### C5 — Calculator templates and versions
- **Status:** complete. Evidence is in `IMPLEMENTATION_STATUS.md`.
- **Prerequisites:** C4, C1, W1; P-32 confirmed; Q-39, Q-40, Q-41, and Q-43 answered (A-CAL-15…18).
- **Scope:** per `modules/calculation.md` §9, §10, §13: templates and versions (Draft/Published/Retired), immutability trigger, one draft per template, draft version token, publish under the template lock; server-assigned field ids and `{fieldId}` storage; element roles (input, constant, calculated, catalog value, rate slot); catalog bindings pinned to field-definition versions with review on type or unit changes; unit vocabulary (A-CAL-16); input decimal places 0–8; sensitivity requirement sets over every branch; releases (A-CAL-17); publish validation under the current engine major (`modules/calculation.md` §4), including currency-graph checks (A-CAL-18) and customer-price rounding (A-CAL-15); designer DTOs that withhold restricted constants, defaults, and pinned values; template permissions `calculation.design_templates` and `calculation.publish_templates`, synced to the Director role only; order type ↔ template link.
- **Exclusions:** designer UI (C6); order calculations (C7); unit conversion factors; live preview (A-CAL-14).
- **Acceptance:** published and retired versions cannot be updated or deleted even by direct SQL, except the published-to-retired transition; a stale draft save returns 409; renaming a key leaves stored formulas unchanged; a catalog field whose unit changed blocks publication until it is rebound; an archived field cannot be newly bound; publishing retires the previous version; a field computed from a supplier rate and an estimated cost requires both `supplier_price` and `estimated_cost`, including when the rate is read only in one IF branch; publishing fails when such a field is shown to `selling_price` holders without a release; a designer without `supplier_price` sees the rate slot but not its value or default; compile errors returned to such a designer contain no restricted key or label.

### C6 — Calculator designer UI
- **Status:** implemented and corrected. Not production-ready. Layout checked at 1366×768 and 1920×1080; the PNG headers match those sizes (`IMPLEMENTATION_STATUS.md`). The template-name label check is recorded there. C7a is a separate slice.
- **Prerequisites:** C5, C3. Q-42(a) is answered (A-CAL-19).
- **Scope:** three-pane designer (components left, form center, selected-field settings right) with per-column scrolling; formula editor showing keys, with field insertion and server validation on save or on an explicit check; rate-slot configuration (supplier quotation, purchase price, or internal rate, unit rate or batch, units); publish (reference `11`, corrected logo and scrolling). An explicit Test calculation button (A-CAL-19): one server evaluation on request, nothing written, the same restricted-value projection, and no customer-price approval. A published template stays immutable. A source change is a draft revision, and a relevant change needs a new release (A-PUR-30).
- **Exclusions:** live preview and example-values panel (A-CAL-14); automatic specification or quantity matching (Q-14); unrestricted Excel features.
- **Acceptance:** an invalid formula is shown inline and blocks publish; the designer has no live preview; draft edits do not affect any order; renaming a key updates the displayed formulas; a designer without `supplier_price` sees no rate values; no designer action writes an order or a calculation result.
- **Evidence:** component tests, including identity-safe rename, dirty version switch, release authorization, pending-edit lock, field validation, stale test results, unit-dialog recovery, and request-local table parents. Measured screenshots: `IMPLEMENTATION_STATUS.md`.

### C7a — Order-calculator evaluation
- **Status:** implemented. Not production-ready. C7b and C7c are implemented.
- **Prerequisites:** C5, C6, W4, S1. Q-12, Q-26, Q-42(b), and Q-44 are answered (A-CAL-20…23). P-34 is confirmed. The C7 portion of Q-14 is A-PUR-19. A purchase price is a third manual source (A-PUR-30).
- **Scope:** server-side load and draft evaluation for an existing order and for an unsaved order type; manual browsing and selection of supplier-quotation versions, purchase-price versions, and internal-rate versions; permission checks on every request (A-CAL-20, P-32, P-34, A-PUR-30). Evaluation writes nothing (A-CAL-21). Mechanisms: `modules/calculation.md` §11–§13.
- **Exclusions:** saved calculation results and history (C7b); order and New order calculator UI, including the order-type-change notice (C7b, A-CAL-22); Director acceptance as an agreed price (C7c); customer-price approval and receivable changes; payments, purchase accounting, project-total calculation, and currency conversion (Q-06, A-CAL-18); tax arithmetic (A-CAL-23); automatic matching and basis conversion (A-PUR-19); a second calculation engine.
- **Acceptance:** anonymous and unauthorized callers are rejected; calculator permission is separate from each financial visibility class; runtime responses omit restricted formulas, values, keys, and labels; a released selling-price output uses the safe missing state when no authorized rate is available; forged selections and restricted input overrides are rejected; a manual selection keeps the chosen version and price basis; a batch total is not converted to a unit rate; currency and basis mismatches are rejected; an unclear cost basis requires confirmation; missing input, division by zero, and exact decimal results behave as the engine defines; evaluation does not change the order, the agreed price, the receivable, or calculation history.
- **Evidence:** `IMPLEMENTATION_STATUS.md`.

### C7b — Saved calculations and order UI
- **Status:** implemented. Not production-ready. C7c is implemented.
- **Prerequisites:** C7a. A-CAL-22 for the order-type-change presentation.
- **Scope:** immutable saved results and history (`modules/calculation.md` §12); the order and New order calculator UI; the order-type-change history mark and the notice “Order type changed—review agreed price.” The new type does not silently receive incompatible inputs. The agreed price stays unchanged.
- **Exclusions:** Director acceptance (C7c); automatic matching and basis conversion (A-PUR-19); currency conversion (Q-06); tax arithmetic (A-CAL-23).
- **Acceptance:** a saved result re-evaluates to the same outputs under the same engine major; a later quotation revision does not replace the selected version; saving leaves the agreed price and receivable unchanged; a stale save returns 409; an order-type change keeps the earlier result marked as the previous type.

### C7c — Accept a calculation as the agreed price
- **Status:** implemented. Not production-ready. Whether an earlier calculation or a calculation for a previous order type may be accepted is unresolved. C7c temporarily rejects both. That rejection is not an approved business rule.
- **Prerequisites:** C7b, S1.
- **Scope:** Director acceptance of a standalone order's released whole-AMD selling-price output through the existing agreed-price workflow (A-PRC-15, A-PRC-19, P-35).
- **Exclusions:** project-child and project-total acceptance (A-PRC-19); rounding at acceptance (A-CAL-15); tax arithmetic (A-CAL-23); a decision about an earlier or previous-type result.
- **Acceptance:** accepting a whole-AMD result creates one price version sourced from that result and one receivable adjustment; a non-whole or non-AMD result is rejected without rounding; accepting on a project child is rejected.

---

## Stage B — Purchasing and actual costs

### B1 — Purchases and cost allocations
- **Status:** B1a, B1b, B1c, and B1d are implemented. B2 is implemented. Payments are not started.
- **Prerequisites:** C2, C3, W1, P1, S1. Q-05 is answered (A-PUR-20…25). Q-04 is resolved (A-PRC-07). Q-45…Q-48 are answered (A-PUR-26…29).
- **Design:** `modules/purchasing.md`. Quotation semantics, saved calculation snapshots, and customer agreed prices stay unchanged.
- **Exclusions:** payments and Paid now (M5, A-PUR-07); stock (A-PUR-24); OCR/import; proportional redistribution (A-PUR-26, A-PUR-27); currency conversion (Q-06); tax-eligibility calculation (A-PUR-21); silent purchase rounding (A-PUR-29); order and project cost cards (B2).

#### B1a — Atomic purchase and supplier payable
- **Status:** implemented. Not production-ready. A-PUR-26 and A-PUR-27 are implemented by B1c. B1a does not allocate or correct.
- **Scope:** one financial command creates the purchase, its lines, the tax-confirmation state, the actual cost, and exactly one supplier payable (A-PUR-09, A-PUR-20…24, A-PUR-28, A-PUR-29). Each new line stores the entered quantity unit and price basis, and the exact reference product (A-PUR-14, A-PUR-29). Compact Purchases list and the shared create/details panel. No Paid now control. Reference `08` is the visual reference; its Paid now control is not built.
- **Acceptance:** every saved purchase has exactly one payable equal to its supplier total, with no payment; a fault after the purchase insert leaves neither purchase nor payable; the same idempotency key creates one purchase and one payable; a different payload for that key writes nothing; an unconfirmed recoverable amount is not stored or shown as zero tax; a confirmed zero stays distinct from unconfirmed.

#### B1b — Cost allocations
- **Status:** implemented. Not production-ready. B2 later added the order and project cost cards.
- **Prerequisites:** B1a. The actor is A-PUR-28.
- **Scope:** allocations to an order, a project, or overhead, with the remainder unallocated (A-PUR-06, A-PUR-23).
- **Acceptance:** concurrent requests cannot allocate more than the actual cost; one row cannot target both a project and its child; scenario B counts 240,000 on child orders plus 20,000 on the project as 260,000 once. Those figures are allocation amounts, not a tax calculation.

#### B1c — Correction history
- **Status:** implemented. Not production-ready. A-PUR-26 and A-PUR-27 govern it. B1a does not implement it.
- **Scope:** immutable correction history and the linked payable adjustment (A-PUR-25). A later recoverable-tax confirmation uses that history.
- **Acceptance:** the original purchase remains readable; the payable changes only by the supplier-total delta; a tax-only correction does not change the payable amount. No acceptance criterion may depend on redistribution, silent deletion, or silent reduction of allocations.

#### B1d — Purchase-sourced supplier price
- **Status:** implemented. Not production-ready. It adds no business rule. Manual calculator selection of the recorded price is A-PUR-30.
- **Prerequisites:** B1a. The amount and basis use A-PUR-29.
- **Scope:** an optional explicit supplier-price version linked to the purchase line (A-PUR-02). It does not revise a quotation or a saved calculation.
- **Acceptance:** the stored amount and price basis are the values submitted; a saved calculation snapshot is unchanged; the purchase and the payable are unchanged.

### B2 — Cost information in order and project details
- **Status:** implemented. Not production-ready. One migration adds the optional estimated-cost designation (A-CAL-24). Actual cost is unchanged.
- **Prerequisites:** B1b, C7, W9.
- **Scope:** column 3 cards for estimated cost and actual cost. Actual cost is the effective allocation total, with the counted-once project breakdown in `02` §8.7. Estimated cost reads the designated saved output in `modules/calculation.md` §12. Add purchase opens the shared purchase panel and does not allocate.
- **Estimated cost (A-CAL-24):** at most one calculated number per template version. The order card returns the exact saved value and its stored unit, or a distinct status when there is no calculation, the latest calculation belongs to a previous order type, the pinned version has no designation, or the designated output is missing or in error. Zero stays a saved value. A project estimated-cost card stays `not_derived`. That card is separate from the project selling price, which a Director approves independently (A-PRC-19). Child calculations do not derive the project selling price.
- **Exclusions:** supplier settlement figures, Paid now, payments, and warehouse controls (M5). Profit and margin are not calculated. M1a accounts exist. Movement posting is not started.
- **Acceptance:** actual cost follows the latest allocation revision and does not change because a purchase is paid or because a tax-only correction changes the purchase actual cost (verified again for payment in M5). Overhead and an unallocated purchase amount are excluded. Users without the cost class see neither the actual amounts nor an estimated amount in the API or the UI. `calculation.use`, `sales.view_selling_price`, `purchasing.view_supplier_prices`, and `costs.view_actual` do not grant estimated-cost visibility. Designation does not change agreed prices, receivables, purchases, allocations, or project totals.
- **Evidence:** tests; DOM measurements of both workspaces (`IMPLEMENTATION_STATUS.md`).

---

## Stage M — Cash & Bank (split deliberately; no single "build finance" task)

### M1 — Money model, accounts and manual movements
- **Status:** M1a is implemented. The immediate-transfer checkpoint is implemented. Generic movement posting is not authorized.
- **Prerequisites:** B1 and F4 are done. P-44, P-45, P-46, and the view and management parts of P-47 are confirmed. Q-49 and Q-50 are resolved. P-48 is not approved. Q-20's overdraft part is closed for M1 by P-45. Its transfer and reconciliation parts stay with M2 and M9. Q-25 and Q-32 are not answered beyond the approved portions. Q-04 is resolved (A-PRC-07). The AMD agreed-price part of Q-32 is A-PRC-15 and does not set an account's lifetime balance. P-27's financial idempotency path already exists.
- **M1a scope:** `modules/finance.md`. A cash or bank account with an explicit AMD currency, opening date, and opening amount. Accounts is usable.
- **Immediate-transfer scope:** the same module. One transfer and two legs, historical balance checks, transaction history, and account history. Transactions is usable for that workflow. Employees stays unavailable.
- **Still closed:** generic movement posting, fees and in-transit transfers, corrections of movements other than an immediate transfer, customer and supplier settlement (M4, M5), employee money (M7, M8), balance checks (M9), and named funding, loan, and equipment purposes (M10). M1a alone does not satisfy M2, and the immediate-transfer checkpoint does not finish M2. M3a does not finish M3. No change to obligations, agreed prices, purchases, allocations, or order completion. Name changes, responsible-employee changes, retirement, and opening corrections are not approved.
- **Acceptance:** the M1a checks in `modules/finance.md` §12. A repeated key yields one account and one opening fact. The AMD total does not mix currencies. A cash account shows a cash icon.
- **Evidence:** tests; screenshots against references `05` and `06`, ignoring illustrative payments, transfers, and example amounts.

### M2 — Internal transfers
- **Prerequisites:** a movement foundation. M1a does not satisfy this by itself. The immediate-transfer checkpoint supplies that foundation for fee-free same-day transfers (P-50, P-51, P-52). Fees and in-transit handling stay outside it, so this slice is not complete.
- **Scope:** linked out/in legs are implemented for an immediate fee-free transfer. A separate fee and explicit in-transit handling per Q-20 remain deferred.
- **Acceptance:** scenario "transfer leaves same-currency aggregate unchanged excluding fees"; failure of either leg leaves neither.
- **Evidence:** tests.

### M3 — Corrections and reversals
- **Prerequisites:** the movement foundation. M1a does not satisfy it by itself. The immediate-transfer checkpoint does. P-55…P-58 are approved for M3a only. The rest of M3 is not authorized.
- **M3a scope:** implemented in `modules/finance.md` §16. Void or replace one already recorded immediate fee-free AMD transfer. The original stays. Effective history substitutes the corrected facts and does not count offsets as economic events. A real return stays on Record transfer.
- **M3a exclusions:** opening-balance corrections, account metadata, fees, in-transit transfers, customer and supplier payments, refunds, employee settlements, and reconciliation.
- **M3a acceptance:** the checks in §16. A second key does not correct the same target. A fault between the offset and the replacement leaves neither. A valid replacement is not rejected by the mechanical offset. An invalid effective history rejects the whole command.
- **Later M3:** corrections of other posted movements, once those movements exist. Not part of M3a.
- **Evidence:** finance tests and the M3a browser pass. Not production-ready.

### M4 — Customer receipts, allocations, and settlement
Approved design in `modules/finance.md` §17. M4a, M4b, M4c, and M4d are implemented. Q-06 is not a prerequisite. The rest of Q-10 is not a prerequisite.

- **M4a — receipt-aware history and unallocated receipts.** Implemented. Prerequisites: M3a and S1/S2, which already exist. Scope: fail-closed effective history, one incoming receipt from Cash & Bank, and correction of a receipt that has no allocation, including a wrong-customer void-and-replace. Stop: no allocation table, no order-payment route, settlement still `unavailable`.
- **M4b — allocations and the price-reduction rejection, together.** Implemented. Prerequisites: M4a. Scope: obligation customer identity and backfill, allocation rows, row-locking triggers, rejection of a price below the allocated sum, the one-command receipt plus first allocations, and correction of an allocated receipt including the completion confirmation. Stop: the parameterless reader still returns `unavailable`. M4c was not started.
- **M4c — per-record settlement and cancelled-child finish.** Implemented. Prerequisites: M4b. P-31 is already confirmed. Scope: the SQL settlement expression at every consumer in §17.7, and A-CMP-08. This is not a class-only swap of `ISettlementStateReader`. No migration was added. M4d was not started.
- **M4d — customer credit.** Implemented. Prerequisites: M4b. A-PRC-20 is already approved. Scope: the atomic credit command on the existing price paths. A missing or stale confirmation writes nothing. Refund due stays in M6. No migration was added.
- **Exclusions:** supplier payments (M5); refunds as outgoing movements and refund due (M6); fees; in-transit transfers; salaries; employee settlements; reconciliation; custody (Q-17); foreign currency (Q-06).
- **Acceptance:** scenario A belongs to M4c. A receipt before a price stays `not_priced`. One receipt can split across the same customer's obligations. A project receipt is not copied onto children. Agreed 150,000, allocated 120,000, reduced to 100,000 with confirmation releases 20,000 of the newest allocation and leaves the account balance unchanged. The same reduction without confirmation writes nothing. Repeated save creates one receipt. Concurrent allocations cannot over-allocate. A wrong-customer correction does not copy allocations.
- **Evidence:** integration tests. The near-ceiling case is the opt-in fixture in §17.8: 10,000 maximum transfers leave a gap of 9,999, not a browser loop. Screenshots belong to the checkpoint that adds UI.

### M5a — One payment against an existing payable
- **Prerequisites:** M4d, B1, and A-FIN-26…A-FIN-29. Q-18 is answered.
- **Scope:** record one already-made AMD payment from one existing cash or bank account against one existing purchase payable. The command writes the payment, one application, and one outgoing movement. Purchase cost and the payable face amount stay unchanged.
- **Stop:** Paid now, payment correction, supplier advances, supplier refunds, and the order or project settlement card. Operational use waits for an append-only payment correction (A-FIN-28).
- **Acceptance:** 100,000 with actual cost 100,000, pay 30,000, 70,000 remains; an unfunded second 30,000 is rejected; a funded second 30,000 leaves 40,000 and the cost stays 100,000. Two payments cannot exceed the payable. A supplier-total reduction below the applied amount writes nothing.
- **Evidence:** integration tests, including both commit orders, the database backstop, fault injection, and recovery. Browser check of the partial payment, the lost response, and the account-only history.

### M5b — Paid now on Record purchase
Implemented. Prerequisites: M5a. A-PUR-07 and A-FIN-26…A-FIN-29. The rest of this section is the checkpoint that was built. Payment correction is M5c. Supplier advances are M5d. Refunds and the settlement card stay after that.
- **Scope:** Paid now is the optional last step of *Record purchase*. It starts off. Off records the purchase and the payable and no payment. On names one existing AMD account, a positive whole AMD amount no greater than the supplier payable, and an explicit payment date. Partial and full amounts are allowed. The purchase, the payable, and that payment commit in the purchase command or the command rolls all of them back. The public supplier-payment command is not called.
- **Stop:** payment correction, supplier advances, supplier refunds, and the order or project settlement card. Operational use still waits for an append-only payment correction (A-FIN-28).
- **Acceptance:** 100,000 with no confirmed recoverable tax, paid 60,000, leaves payable 100,000, paid 60,000, remaining 40,000, and actual cost 100,000. Confirmed recoverable tax can make actual cost differ from the payable. A failed payment does not leave an unpaid purchase. A lost response recovers one purchase and one payment.

### M5c — Supplier-payment correction
Implemented. Prerequisites: M5a and M5b. A-FIN-30 through A-FIN-35. C2 through C6 are the packet at `c3a94dd`. C1 is the amendment on A-FIN-30. The command corrects the current tip of a standalone payment or a Paid now payment. The original purchase, its cost, the sealed payment, and the completed command stay. Replaying the original Paid now request after a void does not recreate the payment. Changing the purchase or the supplier is rejected. Operational use is not declared (A-FIN-28).
- **Stop:** supplier refunds and the order or project settlement card. Supplier advances are M5d.
- **Acceptance:** void a 60,000 Paid now payment on a 100,000 payable and the purchase, cost, and payable stay, the applied amount becomes 0, and the funding account returns to its opening balance. Replay of that Paid now key does not create a second payment. Replacing cash with bank for 60,000 leaves the payable unchanged. A backdated replacement that would drive the account below zero is rejected and writes nothing. On a 100,000 payable with 60,000 and 30,000 applied, replacing the 60,000 with 70,000 is allowed when the account history permits it, and 80,000 is rejected with nothing written. A lost response recovers one correction. A voided replacement does not revive its predecessor.
- **Evidence:** integration tests, and one external Chrome void plus one cash-to-bank replacement on `lithograph_beta_test`.

### M5d — Supplier advances
Implemented for synthetic testing. Prerequisites: M5c. A-FIN-13 and A-FIN-36 through A-FIN-39. The packet is `docs/reviews/supplier-advance-foundation.md`. D1 through D4 were approved on 20 November 2026. A deposit is one outgoing movement. Applying it posts none. A mistaken application is released without a movement. A deposit correction below the amount still applied is rejected until those applications are released. Operational use is not declared (A-FIN-28). The staff interface is in Cash & Bank and on purchase details. The selection, detail, and active-supplier reads filter and page on the server.
- **Stop:** supplier refunds and the order or project supplier-settlement card.
- **Acceptance:** after a 50,000 AMD deposit and before a purchase, the advance available is 50,000 AMD and the only outgoing movement is that 50,000 AMD. After a 100,000 AMD purchase with Paid now off, the advance stays 50,000 AMD, the payable and the actual cost are 100,000 AMD, and the movement is still the one deposit. Applying 30,000 AMD leaves 20,000 AMD available, 30,000 AMD applied, 70,000 AMD remaining, cost 100,000 AMD, and still one outgoing movement of 50,000 AMD. Releasing 10,000 AMD of that application leaves 20,000 AMD applied, 30,000 AMD available, 80,000 AMD remaining, and the same movement. A further release cannot exceed the remainder of that application. Applying 50,000 AMD when a direct payment of 60,000 AMD is already applied is rejected and writes nothing. Scenario C remains (100,000 paid 60,000 ⇒ 40,000 unpaid and 100,000 cost).
- **Evidence:** `SupplierAdvanceTests` on `lithograph_beta_test`, including the paged read that hides the funding account from an application-only caller. The staff-interface browser walkthrough is in `IMPLEMENTATION_STATUS.md`.

### M5e — Supplier refunds
Implemented for synthetic testing. Prerequisites: M5d. A-FIN-13 and A-FIN-40 through A-FIN-43. The packet is `docs/reviews/supplier-refund-foundation.md` at `6d11457`. E1 through E4 were approved on 27 November 2026. A refund records money already returned against one existing advance. It posts one incoming movement. The advance still available is the effective deposit minus the unreleased applications minus the refunds still in effect. A mistaken refund is voided or replaced. The original stays sealed. Operational use is not declared (A-FIN-28). The staff action is on the existing advance detail.
- **Stop:** the order or project supplier-settlement card, refunds of direct supplier payments, and M6 customer refunds.
- **Acceptance:** from a 50,000 AMD deposit with 20,000 AMD still applied to a 100,000 AMD purchase, a 15,000 AMD refund leaves 15,000 AMD available, 20,000 AMD applied, 80,000 AMD owed, and 100,000 AMD actual cost. There is one original outgoing movement and one incoming movement. A new 20,000 AMD refund from that state writes nothing. Replacing the 15,000 AMD refund with 20,000 AMD leaves 10,000 AMD available. Reducing the deposit to 35,000 AMD is valid. 34,999 AMD is rejected. A refund racing an application, two competing refunds, or a refund racing a deposit correction cannot consume the same money twice. Scenario C remains (100,000 paid 60,000 ⇒ 40,000 unpaid and 100,000 cost).
- **Evidence:** `SupplierRefundTests` on `lithograph_beta_test`. The balance walk above the legal opening maximum is the unit fixture in `EffectiveHistoryTests`, not an account opened at that amount. The staff-interface browser walkthrough is in `IMPLEMENTATION_STATUS.md`.

### Supplier-settlement card

Implemented for synthetic testing. Decisions 1 through 4 in `docs/reviews/supplier-settlement-card.md` at `e36a5f5` are A-FIN-44 through A-FIN-47. `GET /api/purchasing/orders/{orderId}/supplier-settlement` and `GET /api/purchasing/projects/{projectId}/supplier-settlement` group effective allocations by purchase and return that purchase’s existing payable, effective direct payments, net advance still applied, and remainder. The cost allocated to this work is included only for `costs.view_actual`. The read adds no permission, writes nothing, and does not change customer settlement or work completion. Operational use is not declared (A-FIN-28).
- **Stop:** refunds of direct supplier payments and M6 customer refunds.
- **Acceptance:** the shared purchase in the packet: payable 100,000 AMD, 60,000 AMD allocated to order A, 40,000 AMD allocated to order B, direct payments 50,000 AMD, advance still applied 20,000 AMD, remainder 30,000 AMD listed once on the project. A direct allocation and a child allocation of the same purchase are one row. An outside allocation is not named or amounted. Confirmed recoverable tax can make actual cost differ from the payable the card shows. Voiding the 50,000 AMD payment leaves a remainder of 80,000 AMD. Releasing 10,000 AMD of the application, in a separate case, leaves a remainder of 40,000 AMD. A refund of unused advance changes no card figure.

### Financial opening — first backend section (M1–M5)

- Prerequisites: Access, Work, S1/S2, B1/B2 and M1–M5. Decisions A-OPEN-01…05. Mechanism: `modules/finance.md` §30.
- Evidence: signed-in `WorkTests.FinancialOpening_*` on the guarded test database. Check draft isolation, competing confirmations, rollback, corrections, credit release and subsequent settlement.
- Stop after backend review. No frontend, remaining sections, operational activation or change to Z1 gates.

### Financial opening — second backend assignment (M7–M10)

- Prerequisites: landed M1–M5 opening including original-document capacity, M7 through M10. A-OPEN-01…05 and `modules/finance.md` §30.
- Extend the same draft, review, confirmation, settlement and correction paths. Verify with `WorkTests.FinancialOpening_EmployeesAndLoans_*`, Part 1 and ordinary financial regressions.
- Stop at synthetic backend review. No frontend, operational data, deployment, grants or waiver of Z1.

### M6 — Cancellation and refunds
The decision checkpoint is implemented for synthetic testing, including the Director screen on the existing financial column (A-FIN-48 through A-FIN-52). Recording an authorized payout is A-FIN-53, including the staff form on that column. Correcting that payout is A-FIN-54 through A-FIN-57. The correction screen is implemented for synthetic testing. Cancel work is unchanged. A dedicated workflow for money a customer explicitly returns from a genuine refund is deferred for the beta (`docs/reviews/customer-returned-refund-money.md`). The later classification stays open. Q-10 is not fully resolved. A-CMP-08 is not reopened. Operational use is not declared (A-FIN-28).
- **Prerequisites:** M4. The decision half of Q-10 is A-FIN-48 through A-FIN-52. The payout is A-FIN-53. The correction is A-FIN-54 through A-FIN-57.
- **Stop:** the later classification of an explicit refund return, and M7. The dedicated return workflow is deferred for the beta. The packet is `docs/reviews/customer-returned-refund-money.md`.
- **Acceptance:** an original 150,000 AMD charge with a Director retaining 50,000 AMD. Allocated 30,000 AMD leaves 20,000 AMD collectible and no refund. Allocated 50,000 AMD leaves neither debt nor refund. Allocated 150,000 AMD leaves 50,000 AMD allocated and commits 100,000 AMD. Scenario F then pays 50,000 AMD and leaves 50,000 AMD still to refund, with the 100,000 AMD commitment unchanged and one outgoing movement. A further 50,000 AMD finishes the authorization. 50,001 AMD is rejected. A stale preview, a competing receipt operation, a rolled-back request recovered with the same key, a second pending cancellation, a project and its child, and a permission denial are covered. Cancelling itself never records a refund movement.
- **Evidence:** `CancellationDecision_` and `CustomerRefund_` tests on `lithograph_beta_test`. The integrity follow-up seals the stored decision and separates the receipt’s allocated, committed, and unapplied amounts. The payout cap serializes on one authorization epoch (A-FIN-53). Two independent transactions overlapping 60,000 AMD and 50,000 AMD leave one payout under Read Committed and under Repeatable Read, and the 100,000 AMD commitment stays. Two 50,000 AMD payouts can complete that authorization. The read-only decision, after a 50,000 AMD payout, shows 100,000 AMD authorized, 50,000 AMD paid back, and 50,000 AMD still to refund. When that current read fails, the panel keeps the known authorization and does not invent the paid or remaining figures. A zero authorization says that no refund was authorized. The staff form on the financial column records one payout and recovers a dropped response without a second POST. Account history labels the outgoing line “Customer refund” and does not name the customer or the work.

### M7 — Employee expense advances and reimbursements
The first checkpoint, including its staff screens, is implemented for synthetic testing. Example 1 in `docs/reviews/employee-expense-foundation.md` is A-FIN-58 through A-FIN-62. One employee, one existing AMD cash account, and one expense advance. The purchase uses the existing command with Paid now off. Applying the advance posts no movement. Returning unused cash is one incoming movement. Cash & Bank → Employees issues the advance and records the return. The purchase details panel applies it. There is no correction, so a mistaken entry cannot be repaired here. Q-17 stays open because employee-held client cash is excluded. M8 is excluded. Operational use is not declared (A-FIN-28).
- **Prerequisites:** M5, F5. Q-17 is not a prerequisite while employee-held client cash stays out.
- **Scope of this checkpoint:** issue, apply to one purchase, record cash actually returned, and the staff screens for those three actions. Personal contribution, reimbursement approval and payment, and salary stay out.
- **Stop:** personal contributions, reimbursement approval or payment, a correction workflow, salary, M8, and employee-held client cash.
- **Acceptance:** from 80,000 AMD cash, issue 50,000 AMD (cash 30,000 AMD), record a 45,000 AMD purchase with Paid now off (cash unchanged, cost 45,000 AMD once), apply 45,000 AMD (employee holds 5,000 AMD, payable remainder 0 AMD), and return 5,000 AMD (cash 35,000 AMD, employee holds 0 AMD). Exactly two account movements. No reimbursement. An already-paid purchase cannot be settled again. A direct payment or a supplier-advance application racing the employee application cannot exceed the payable. A cash return racing an application cannot exceed the advance. The four employee balances are not netted.
- **Evidence:** `ExpenseAdvanceTests` on `lithograph_beta_test`, including the paged lookup. The staff screens are covered by `ExpenseAdvanceStaff` tests and by the Example 1 browser check in `IMPLEMENTATION_STATUS.md`.

The second checkpoint confirms the personal remainder in example 2. It is A-FIN-63 through A-FIN-65. The purchase details screen uses that command. There is no correction and no payout. Paying the reimbursement stays out.

- **Scope of this checkpoint:** one financial command. An active Director with `finance.confirm_personal_contributions`, `finance.view_employee_money`, and existing purchase-read eligibility confirms that a named employee already paid a positive whole AMD amount personally toward one posted purchase. The same command creates one linked approved reimbursement due for that amount. Account visibility is not required. The expense-advance issue and apply grants do not authorize it. No payout authority is granted.
- **Stop:** paying the reimbursement, a correction workflow, salary, M8, and employee-held client cash.
- **Acceptance:** from 80,000 AMD cash, issue 50,000 AMD, record a 60,000 AMD purchase with Paid now off, and apply the 50,000 AMD advance. Before confirmation: cash 30,000 AMD, employee holds 0 AMD, supplier owed 10,000 AMD, cost 60,000 AMD, approved reimbursement due 0 AMD. After confirming the personal 10,000 AMD: cash 30,000 AMD, supplier owed 0 AMD, employee owed 10,000 AMD, cost 60,000 AMD. The original advance issue is the only company account movement. An already-settled purchase rejects the contribution. A competing settlement cannot consume the same remainder. A fault between the contribution and the reimbursement leaves neither. A lost response returns the same pair. A purchase reader without employee-money visibility does not receive the employee or the reimbursement balance.
- **Evidence:** `PersonalContributionTests` on `lithograph_beta_test`, including the employee-name lookup. The confirmation screen is covered by `PersonalContributionForm` tests and by the Example 2 browser check in `IMPLEMENTATION_STATUS.md`.

The third M7 checkpoint records an already-made payout against a selected reimbursement (A-FIN-66…69). Backend/API only. Acceptance: Example 2 full and partial payouts, overpayment and retry; two reimbursements stay distinct; a historical overdraft rolls back; raw account and employee projections stay separate. A PostgreSQL race across funded accounts cannot exceed the entitlement at Read Committed or Repeatable Read. Stop for review: no payout UI, corrections, M8 or client cash.

The fourth M7 checkpoint corrects an already-made reimbursement payout (A-FIN-70…74). Backend/API only. Acceptance: voiding or replacing the current tip of a payout; replacement cannot exceed approved remainder with current tip excluded; historical overdraft rolls back; caller must be an active Director with account and employee-money visibility; reason and unchecked confirmation required; audit offset and replacement legs; replaying original payout key returns original receipt without reviving. Real employee returns stay deferred. Stop for review: no correction UI, M8 or client cash.

### M8 — Manual salary periods
- **Prerequisites:** M7; a separately authorized bounded slice and any remaining implementation details. Q-19 is partially resolved for a first slice without job allocation (A-FIN-75…78); its future allocation basis and policy remain open. Draft and approval policies are A-FIN-79…83; payment policies for synthetic testing are A-FIN-84…87; advance policies for synthetic testing are A-FIN-88…91. Salary payment and salary-advance implementation each require separate authorization; advance corrections and real returns remain deferred, and operational use is not authorized. Q-25 remains open for individual assignments and remaining grants.
- **Scope:** salary preparation panel (base, overtime, job-based pay, bonuses, manual deductions), approval as obligation, payments with oldest-first editable allocation, salary advances and their application, arrears per period.
- **Exclusions:** salary cost allocation to jobs (A-FIN-75); statutory calculations (A-GEN-08).
- **Acceptance:** scenario E (net 300,000 − advance 100,000 = 200,000; + arrears 50,000 = 250,000; pay 150,000 ⇒ 50,000 old + 100,000 current, 100,000 remains); excess payment requires explicit purpose.
- **Evidence:** tests.

### M9 — Balance checks
- **Prerequisites:** the movement foundation through implemented M3a. The immediate-transfer checkpoint supplies the foundation. M3a does not start reconciliation. A-FIN-92 decides balance-comparison granularity for the first checkpoint; the rest of Q-20 remains open. Implementation requires separate authorization.
- **Scope:** first check-only checkpoint under A-FIN-92 through A-FIN-95; A-FIN-18 remains unchanged. Dedicated investigation, check correction/void, adjustments and transaction matching are deferred.
- **Acceptance:** verify A-FIN-92 through A-FIN-95, including the clarified read and save authority and the stale-review boundary.
- **Evidence:** tests.

### M10 — Other money purposes
- **Prerequisites:** the movement foundation. The immediate-transfer checkpoint supplies it. A-FIN-96 through A-FIN-99 decide a loan-only synthetic checkpoint; the separately authorized backend contract is [Finance §29](modules/finance.md#29-m10-loan-event-api-testing-only). Q-21 remains open for deferred subjects.
- **Scope:** the first checkpoint is limited by A-FIN-96 through A-FIN-99. The broader M10 purposes remain subject to their outstanding decisions.
- **Exclusions:** the deferred subjects in Q-21, including schedules and overlap/linking, and a general ledger.
- **Acceptance:** verify A-FIN-96 through A-FIN-99 and A-FIN-17, including the documented split, duplicate-event boundary and access separation.
- **Evidence:** tests.

---

## Stage R — Reports (split; no single "build designer" task)

### R1 — Report sources, field catalog and runner API
- **Prerequisites:** M4, B1, C7; the applicable portion of Q-16 answered; Q-06 for any cross-currency total. P-16 remains a proposal, not an approved rule. The first synthetic pilot's bounded decisions are A-RPT-06…09; broader Q-16 remains open. Implementation requires separate authorization.
- **Scope:** declared sources with grain and safe relationships; field catalog with sensitivity classes, types, aggregatability and currency; runner API (filters, grouping, sorting, totals, pagination) enforcing permissions at execution.
- **Exclusions:** designer UI, exports.
- **Acceptance:** scenario H at API level; one-to-many join test proves no duplicated sums; mixed-currency total refused or split per currency; quantities of different units are not summed.
- **Evidence:** integration tests.
- **First pilot:** “Allocated purchase costs by order/project”; use A-RPT-06…09 as the rule home. The [owner packet](../reviews/r1-pilot-report-decisions.md) records its disposition. This plan does not authorize implementation.

### R2 — Report designer
- **Prerequisites:** R1.
- **Fixed synthetic pilot decisions:** Aram approved [A-RPT-10…13](03_DECISION_REGISTER.md) for “Allocated purchase costs by order/project” only; see the [R2 packet](../reviews/r2-template-decisions.md). Implementation requires separate authorization. Broader Q-16 stays open; P-16 remains proposed.
- **Scope:** template CRUD; field selection with labels/formats; filters and runtime filters; grouping, sorting, totals; reorder/remove controls (reference `12`, corrected); template access; versioning of templates.
- **Acceptance:** for the fixed pilot, apply A-RPT-06…13, including denial rather than a partial run for an ineligible recipient. Broader mixed-permission template behavior remains undecided; the former partial-field acceptance is not approved. Designer cannot select fields the designer cannot see.
- **Evidence:** tests; screenshots.

### R3 — Runner UI, print and export
- **Prerequisites:** R2; package approval for PDF/Excel generation.
- **Scope:** saved-template list, runtime filters, run, inspect, print, export PDF/Excel from the executed result (reference `13`, status colors from global tokens).
- **Acceptance:** export contents equal on-screen results for the same run; restricted user's export lacks forbidden fields (scenario H via export); export requires `reports.export`.
- **Evidence:** tests comparing export with result; sample exported files inspected.

---

## Stage Z — Integrated beta readiness

### Z1 — LocalOperation integration (software slice, not readiness sign-off)

- A-DEP-75…78, [Finance §§27–30](modules/finance.md#27-manual-salary-draft-and-approval) and [private maintenance](../reviews/local-operation.md#local-finance-binding).
- Verify the protected binding and loss of authorization, posting admission, package routes and negative pilot boundaries offline. Connected financial reconciliation requires a fresh exclusive P-18 window. Stop for review.

### Z1 — Beta readiness review
- **Prerequisites:** all slices the user selects for the pilot; **Q-24 answered**.
- **Scope:** migrations on a clean and on a populated beta database; backup and restore exercise including files; full scenario pack A–J executed end to end in a browser; scenario J (concurrent edit) included; pilot with real users; written known limitations.
- **Exclusions:** warehouse, statutory payroll (A-GEN-05, A-GEN-08).
- **Acceptance:** each scenario A–J has a recorded pass with steps; restore reproduces data and files.
- **Evidence:** readiness report. Passing builds and tests alone never mean production-ready.

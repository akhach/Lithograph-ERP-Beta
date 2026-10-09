# Implementation stages and evidence

## Working discipline
One authoritative docs baseline in repository; update decision/status records with each accepted change.
Use Git checkpoints/commits and a separate beta environment. Inspect existing repo before changing it.
No huge prompt to implement the entire ERP. Deliver vertical slices with persistence, authorization, UI and relevant tests.
Model choice is not a correctness guarantee. Opus/Grok/Sonnet may implement/review bounded tasks; independent reviews must inspect actual diff and behavior.
Don't claim tests passed without running them; record exact commands/results and known failures.
Build meaningful tests for invariants and permissions, not tests that merely mirror field definitions.
No mock screenshots as proof of working code.

## Stage 0 — inventory and decisions
Read all docs and reference register. Inventory existing repo/dependencies and reusable code.
Resolve tenant deployment and full Orders/New order baseline. Propose physical schema/module APIs and financial posting design.
Deliver plan, explicit open decisions and migration strategy. No destructive reset.

## Stage 1 — foundation
Application shell, tokens, login/director setup, employees/users, company settings (no live preview), permissions, error handling and audit foundations.
Gate: login/session tests, last-director protection, backend field permissions, consistent small avatars.

## Stage 2 — partners
Company/contact relationships, roles/stages, history views, quick client creation preserving order draft.
Gate: personal vs company history separation, no unintended client role on representative, duplicate warning, authorized price visibility.

## Stage 3 — work management
Full Orders gallery/list, all filters/grouping, project details, complete New order/details, checklist nesting, team roles, deadline/urgent, images and folder links.
Gate: 50/100 pagination and all-results search; six deadline buckets; independent column scrolling; no paid/finished via drag; first-image preview; keyboard/paste; safe folder-open behavior.
Do not reduce this stage to the rejected compact create-order form.

## Stage 4 — catalog and parameter definitions
Dynamic fields/categories/materials/services with dependency-safe versioning.
Gate: add/remove/rename/reorder choices, preservation of used values, invalid type/unit changes rejected or migrated explicitly.

## Stage 5 — prices and calculator
Manual price history, template designer with bounded function set, selected-price snapshots, published versions and order calculations.
Gate: unit/quantity matching, invalid/missing inputs, formula cycles, archived field references, old calculations unchanged after publication.

## Stage 6 — purchasing and costs
Purchase records/lines, allocation and history; no inventory movements.
Gate: cost total preservation and project rollup once. Prepare integration contract for optional Paid now.

## Stage 7 — finance
Shared panel, accounts/movements/transfers, client/supplier obligations and allocations, advances/refunds/corrections; then employee expense settlement and manual payroll.
Gate: all acceptance scenarios in 03_FINANCIAL_RULES.md, rollback on failures, retries/concurrency, account/field authorization and correction history.
Enable purchase Paid now only when atomic integration is verified.

## Stage 8 — reports
Safe sources/fields, templates, runtime filters, grouping/totals, permitted exports, bounded print layout.
Gate: no join duplication, no leaked salaries/costs, currency correctness and result/export consistency.

## Stage 9 — integrated beta readiness
Migrations on clean and populated beta databases; backup/restore exercise; real browser workflows and pilot.
Record exact known limitations. Tests/build alone do not mean production ready.
User can prioritize development order after dependencies are reviewed; do not add warehouse or statutory payroll to finish beta.

## Scenario pack
A. Standalone: selling150,000, receipts30,000cash+50,000bank ->70,000due; finish work ->Awaiting payment; receive70,000 ->Completed.
B. Project: two children finish independently, payment remains at project. Child costs240,000+direct20,000 ->260,000 exactly.
C. Purchase100,000 paid60,000 ->40,000unpaid and100,000cost, not160,000. Retry save must not duplicate.
D. Expenseadvance50,000, purchases45,000 ->5,000held; return5,000 ->0held and cash+5,000.
E. Salary example from financial rules, including old arrears.
F. Cancel paid order and authorize100,000refund; refund50,000 ->50,000remaining refund while order cancelled.
G. Template price changes; prior order results unchanged until explicit reviewed recalculation.
H. Restricted user tries API/export rather than UI; no forbidden financial fields.
I. Category field removed after use; past purchase/formula evidence still readable.
J. Same order edited concurrently; conflict handled without lost updates.

## End-of-stage report
What changed and why; files/migrations; exact tests/run results; browser evidence; unresolved issues; next authorized stage. Keep one implementation status file. Avoid repetitive claims of readiness.


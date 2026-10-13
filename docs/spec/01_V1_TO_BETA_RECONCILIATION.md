# 01 — V1 to beta reconciliation

Status: Draft for user review — 9 October 2026

Purpose: decide, for each relevant prerelease (V1) rule or module, whether the beta **preserves**, **extends**, **replaces** or **retires** it, and identify code/tests worth reusing. Nothing has been copied yet.

Paths are relative to the read-only prerelease root `D:\Lithograph ERP\`. Beta rule IDs refer to `03_DECISION_REGISTER.md`.

---

## 1. Evidence base and its limits

**Inspected (read-only):**
- Governance: `AI_RULES.md`, `AGENTS.md`, `README.md`, `IMPLEMENTATION_STATUS.md`, `docs/41_V1_Final_Documentation_Index.md` (read in full).
- Specification sections: `docs/13_Projects_Module.md`, `14_Orders_Module.md`, `15_Calculator_Module.md` (§50 functions), `16_Reports_Module.md`, `22_Logging_Audit_and_Operational_History.md` (§57), `34_Costs_Implementation_Plan.md`, `36_Dashboard_Implementation_Plan.md` (§17–20), `38_V1_Role_and_Permission_Matrix.md` (section structure), `03_Database_Design.md` (§33 money). Other V1 documents were not read in full; their content is known here only through the index summary in `41`.
- Code: authentication and authorization, Orders service/controller/domain, calculator engine, template versioning, order calculator, cost synchronization, report service/parser, business-ID generator, EF configurations, the immutability-trigger migration, the integration-test factory, test names, frontend structure, API client and theme.
- Git history: 13 commits on `main`, from `docs: add Lithograph ERP V1 specification` to `test: harden V1 integration and release checks`.

**Not done, deliberately:**
- No build and no test run. Building writes `bin/` and `obj/` into the read-only repository, and `tests/LithographERP.IntegrationTests/LithographApiFactory.cs` `ResetAsync` deletes every row in the configured test database. **No prerelease test result is claimed.**
- No database, environment file, user-secret or credential was opened.

**Verified inconsistencies in the prerelease (not beta problems, but reasons not to trust its status files):**
- `IMPLEMENTATION_STATUS.md` says the current branch is `feat/reports` and phase 37 is not started; `main` already contains the phase-37 hardening commit.
- `README.md` says "Design and Documentation Phase" while phases 26–36 are implemented.
- `docs/15_Calculator_Module.md` §50 aims for about 30 functions; the prerelease code implements 18 (`CalculatorFunctions.cs`; corrected by the calculator review task, which counted the source catalog and its test). The beta engine implements the 17 names in A-CAL-07; Q-38 omitted COUNT.

---

## 2. Classification

- **Preserve** — re-adopted as-is for the beta.
- **Extend** — kept, with beta additions.
- **Replace** — the concern remains, the V1 rule/design does not.
- **Retire** — not applicable to the beta.

---

## 3. Rule-by-rule reconciliation

### 3.1 Governance and architecture

| V1 rule | Source | Beta | Reason |
|---|---|---|---|
| Technology lock (C#, ASP.NET Core, EF Core, PostgreSQL, React, TS, MUI, REST) | `AI_RULES.md` §6; `41` §103 | **Preserve** | Same stack required (A-TEC-01) |
| Modular monolith; one DB; schemas per module; one DbContext; no generic repository/MediatR/CQRS/Redis/event bus | `AI_RULES.md` §3, §8–9; `41` §104–109 | **Preserve** | Matches A-TEC-02/03 |
| "Do not add purchasing, accounting, payroll, warehouse…" | `AI_RULES.md` §5; `README.md` §20; `41` §99 | **Replace** | Beta includes purchasing, manual cash/bank, manual salary (A-GEN-04). Warehouse stays out (A-GEN-05); statutory payroll stays out (A-GEN-08) |
| 18-table canonical count | `41` §101–102 | **Retire** | No table count (A-TEC-05) |
| V1 seven-module boundary (Auth, Employees, Clients, Projects, Orders, Calculator, Reports) | `AI_RULES.md` §7 | **Replace** | Beta module set in `02` §2 |
| Precedence "AI_RULES > module spec > code" | `41` §3 | **Replace** | Beta precedence in `00` §1 |
| Phase completion gates; report files/migrations/tests/commands | `AGENTS.md`; `41` §157 | **Preserve** (as beta process) | Re-stated in beta `AGENTS.md` |
| snake_case identifiers, UUID PKs, composite keys for pure junctions | `AI_RULES.md` §10–11 | **Preserve** | Sound conventions; no beta conflict |
| UTC timestamptz internally | `AI_RULES.md` §13 | **Extend** | Deadlines become instants with Asia/Yerevan grouping and 18:00 default (A-ORD-11, P-08) |
| Never rewrite applied migrations | `AI_RULES.md` §14 | **Preserve** | |
| Soft delete only where history matters | `AI_RULES.md` §15 | **Preserve** | Beta "archive instead of destroy" for referenced definitions (A-CAT-03) fits |
| No generic audit log; specific audit fields | `22` §6–8; `41` §145 | **Extend** | Beta needs activity history and correction trails; kept module-owned (P-11), still no generic framework |
| Status/priority/price changes have no history | `22` §43–46; `README.md` §20 | **Replace** | Beta requires activity and selling-price history (A-CAL-05, A-DET-03 activity) |
| API error shape `{code,message,errors}`; stable codes | `41` §136–137 | **Preserve** | |
| Standard pagination | `41` §138 | **Extend** | Orders page size 50/100 and all-results search (A-ORD-04) |
| Excel not a runtime dependency; controlled formula parser, no eval | `AI_RULES.md` §23; `41` §129 | **Preserve** | A-CAL-03 |

### 3.2 Authentication, users, permissions

| V1 rule | Source | Beta | Reason |
|---|---|---|---|
| Local username/password, no email, no registration | `41` §22 | **Preserve** | A-ACC-01 |
| First-run setup creates `director` | `AI_RULES.md` §18 | **Preserve** as proposal P-06 | Blueprint silent on username |
| Last active director cannot be removed (advisory lock) | `AI_RULES.md` §18; `41` §67 | **Preserve** | A-ACC-03 |
| User ≠ Employee; optional 1:1 link; independent activation | `AI_RULES.md` §19; `41` §56 | **Preserve** | A-ACC-04 |
| Configurable roles; director protected system role | `38` §10–12, §77 | **Preserve** | |
| Suggested starter roles (Manager, Operator, Cost User, Designer…) | `38` §76–100 | **Retire** | Beta forbids deriving permissions from titles (A-ACC-07); P-07 creates only the agreed pricing role |
| V1 permission catalog (`users.*`, `orders.view_selling_price`, `orders.view_cost_price`, `calculator.view_costs`, `reports.view`…) | `backend/src/LithographERP.Domain/Modules/Authentication/PermissionCatalog.cs`; `38` | **Replace** | Beta needs action-specific permissions and field sensitivity classes for purchasing, finance, salaries, report design/export (`02` §10) |
| Profit requires both price permissions | `41` §134 | **Extend** | Generalized: derived values require all input classes (`02` §10.2) |
| Backend authorization authoritative; test every endpoint via API | `41` §68, §156 | **Preserve** | A-ACC-08 |
| Project role ≠ access role | `41` §124 | **Preserve** | Team membership grants no finance access (A-ACC-09) |

### 3.3 Employees, clients, partners

| V1 rule | Source | Beta | Reason |
|---|---|---|---|
| Employee record with position; no payroll; no departments | `41` §30 | **Extend** | Adds initials and avatar color (A-UI-04); salary records live in Finance, not on the employee |
| Single `clients.clients` entity with `CL-` IDs | `41` §31–32; `Domain/Modules/Clients/Client.cs` | **Replace** | Partners: companies and contacts, client/supplier roles, stage (A-PTN-01…03) |
| No supplier master; cost supplier is free text | `41` §131 | **Retire** | Supplier is a partner role (A-PTN-02) |

### 3.4 Projects and orders

| V1 rule | Source | Beta | Reason |
|---|---|---|---|
| Client → Project → Order; every order belongs to a project; client derived through project | `AI_RULES.md` §21; `14` §13–15; `41` §57; `Domain/Modules/Orders/Order.cs` (`ProjectId` required) | **Replace** | Standalone orders own their customer and payments; project orders take the client from the project (A-CMP-01/02, A-NEW-03) |
| Project team only; no order team; orders inherit project team | `AI_RULES.md` §20; `13` §53–56; `41` §58 | **Replace** | Per-order team (A-DET-04). Project team kept; inheritance rules Q-13 |
| Roles Owner/Assignee/Participant/Observer; max one owner and one assignee | `13` §39–46; `41` §120–123 | **Preserve** | Same roles in the beta team layout (A-DET-04) |
| Order statuses Draft/Active/On Hold/Completed/Cancelled; free status change | `41` §118; `OrderAdminService.ChangeStatusAsync` | **Replace** | Beta work states + derived Awaiting payment/Completed (A-ORD-13, A-CMP-01, P-13) |
| Priority Low/Normal/High/Urgent | `41` §119; `Domain/Modules/Orders/OrderValues.cs` | **Replace** | Single manual urgent flame (A-ORD-10) |
| Deadline is date-only; no timezone conversion | `14` §56; `36` §20 | **Replace** | Instant with 18:00 default, Asia/Yerevan (A-ORD-11) |
| Separate Dashboard (active/urgent/due-soon/overdue/recent) | `36`; `DashboardService.cs` | **Retire** | Orders is the dashboard (A-GEN-02). The due-soon/overdue concepts reappear as deadline groups (A-ORD-10) |
| 7-day window, server-controlled date | `36` §17, §19 | **Extend** | Becomes "Next 7 days" with boundary P-02; server clock kept |
| Checklist = text/completed/sort order only | `AI_RULES.md` §25; `41` §60; `Domain/Modules/Orders/ChecklistItem.cs` | **Replace** | Nested checklist with assignments, notes, folder path, filename (A-DET-07) |
| Folder link = name/path/sort order; no Explorer | `AI_RULES.md` §26; `41` §61 | **Extend** | Adds separate filename; Explorer helper evaluated (A-FLD-01, Q-23) |
| Single preview image path (text) | `14` §59–61; `Order.PreviewImagePath` | **Replace** | Multiple uploaded images, clipboard paste, carousel (A-DET-05) |
| Order types configurable data, unique names, deactivation keeps history | `14` §20–29; `OrderTypeAdminService.cs` | **Preserve** | A-CAL-01 |
| Project change only while Draft | `OrderAdminService.UpdateAsync` | **Replace** | Membership change rules Q-11; meanwhile P-14 |
| Order-type change requires explicit calculator reset | `OrderCalculatorService.ChangeOrderTypeAsync` | **Extend** | Reset stays explicit; history must be retained (A-DET-08, Q-12) |
| Business IDs backend-generated, immutable, never reused, per-year sequences, gaps OK | `05`; `41` §69–70, §112–116; `Infrastructure/Modules/Numbering/BusinessIdGenerator.cs` | **Preserve** mechanism; format **open** | Formats Q-28; technical IDs hidden (A-UI-05) |

### 3.5 Calculator

| V1 rule | Source | Beta | Reason |
|---|---|---|---|
| Template → versions Draft/Published/Retired; published immutable; one draft at a time; publish retires previous | `15` §17–28; `41` §125–126; `CalculatorTemplateAdminService.PublishAsync`; migration `20260927082107_AddCalculatorTemplates.cs` (trigger `template_versions_immutable`) | **Preserve** | A-CAL-04 |
| Orders bind to an exact version; no silent upgrade | `41` §62; `33` | **Preserve** | A-CAL-04 |
| Element types label/number/text/dropdown/checkbox/calculated/table/section | `41` §127; `CalculatorVocabulary.cs` | **Extend** | Adds catalog material/service fields and rate sources (A-CAL-02, reference `11-calculator-designer`) |
| Function set (18 implemented in the prerelease) | `15` §50; `CalculatorFunctions.cs` | **Change** | The beta catalog is the 17 names in A-CAL-07. Q-38 omitted COUNT |
| Field visibility scopes general/selling/cost | `CalculatorVocabulary.cs` `FieldVisibilityScopes`; `OrderCalculatorEvaluation.cs` | **Extend** | Maps to sensitivity classes (`02` §10.1) |
| Order calculator stores **input values only**; outputs recomputed on every read | `Domain/Modules/Calculator/OrderCalculator.cs`; `OrderCalculatorService.ToRuntimeAsync`; `22` §57 | **Replace** | Beta stores inputs, outputs and selected price snapshots (A-CAL-04) so an engine change can never alter history |
| Prices live inside template constants/dropdown values | `CalculatorTemplateDefinition.cs` | **Replace** | Prices come from supplier prices/internal rates, chosen explicitly and snapshotted (A-PUR-04) |
| `Order.selling_price` = authoritative calculator result | `41` §63; `OrderCalculatorService.SaveAsync` | **Extend** | Snapshot plus deliberate change with history (A-CAL-05) |
| Incomplete save clears selling price to 0 | `OrderCalculatorService.SaveAsync` (`?? 0m`) | **Replace** | A missing-input state is explicit, not a zero price (A-CAL-03) |

### 3.6 Costs

| V1 rule | Source | Beta | Reason |
|---|---|---|---|
| Cost items (category/supplier text, expense date, amount) on an order; `cost_price = SUM(cost_items)` | `34` §5, §19; `41` §64, §130; `OrderCostService.SyncCostPriceAsync` | **Replace** | Actual cost comes from purchase allocations; estimated cost from calculation results (`02` §8.1) |
| Stored `cost_price` column on orders | `Order.CostPrice` | **Retire** | Derived by query; no stored rollup (P-15) |
| Deleting a cost item removes it without history | `README.md` §20; `34` §66 | **Retire** | Corrections must be traceable (A-FIN-08) |
| Profit never stored | `AI_RULES.md` §22; `41` §65 | **Preserve** | Estimated vs actual margin computed (`02` §8.1) |
| One currency (AMD); amounts are operational decimals | `README.md` §20; `03` §33 | **Extend** | Currency-specific accounts, no cross-currency sums without basis (A-FIN-04/06, Q-06) |

### 3.7 Reports

| V1 rule | Source | Beta | Reason |
|---|---|---|---|
| Five fixed reports (orders, projects, clients, order types, costs) | `16` §15–35; `35`; `ReportsController.cs` | **Replace** | Admin-designed templates (A-RPT-01) |
| Reports read-only; own no source data | `41` §66; `16` §3–6 | **Preserve** | Reporting owns only templates (`02` §2) |
| Server-side aggregation over the full filtered set | `16` §64; `ReportService.cs` (grouped queryables, then `ToListAsync`) | **Preserve** | Needed for correct totals with pagination |
| "No generic report designer" | `41` §99 | **Retire** | Beta requires one (A-RPT-01/03) |
| Financial columns redacted by permission; financial sort rejected | `ReportsController.cs`; `ReportService.cs`; `ReportTests.OrdersReport_ProtectsSellingCostAndProfit` | **Extend** | Generalized to field classes, filters, grouping and exports (`02` §10.2) |

### 3.8 Frontend

| V1 element | Source | Beta | Reason |
|---|---|---|---|
| Theme primary `#1f4e79`, Segoe UI, 14 px, small inputs | `frontend/src/theme/theme.ts` | **Replace** | Brand tokens (A-UI-01) |
| Routes `/dashboard`, `/clients`, `/admin/*` | `41` §110; `frontend/src/routes/appRouter.tsx` | **Replace** | Navigation: Orders (default), Projects, Business partners, Purchasing, Cash & Bank, Reports, Settings (references 02, 05, 14) |
| Orders page: list with gallery toggle, no grouping, preview as text path | `frontend/src/modules/orders/OrdersPage.tsx` | **Replace** | A-ORD-01…13 |
| Order detail page: single column of sections | `frontend/src/modules/orders/OrderDetailPage.tsx` | **Replace** | Three independently scrolling columns (A-DET-03) |
| API client (credentials, error parsing, 401 handler); auth provider; permission route | `frontend/src/api/apiClient.ts`; `frontend/src/modules/auth/*` | **Preserve** (pattern) | Small, sound plumbing |

---

## 4. Reuse candidates

"Reuse" means: read the prerelease file, re-create the needed parts in the beta under beta names and module boundaries, and bring its tests along adapted. Nothing is copied before the slice that needs it, and each reuse is reviewed in that slice.

| # | Candidate | Files | Proposed use | Limitations to fix on reuse |
|---|---|---|---|---|
| R-01 | **Formula engine** (tokenizer, parser, type checker, evaluator, decimal math, dependency graph, function catalog) | `backend/src/LithographERP.Application/Modules/Calculator/Formula*.cs`, `CalculatorMath.cs`, `CalculatorFunctions.cs`, `DependencyGraph.cs`, `CalculatorEngine.cs`; tests `backend/tests/LithographERP.UnitTests/FormulaParserTests.cs`, `FormulaEvaluatorTests.cs`, `CalculatorFunctionTests.cs`, `DependencyAndTemplateTests.cs` | C4 reused the compatible behavior. The beta engine is `Lithograph.Application/Modules/Calculation/Engine`. The C4 correction was 2.0; the current engine is 3.0 (`modules/calculation.md` §4) | The prerelease source has 18 functions and no units. The beta catalog has 17 (Q-38 omitted COUNT). Required changes applied in C4 are listed in `modules/calculation.md` §2, including removal of 12-decimal snapping, exact CEILING/FLOOR, messages without keys, and the depth limit. Template validation and `OrderCalculatorEvaluation` were not ported |
| R-02 | **Template definition and validator** | `Domain/Modules/Calculator/CalculatorTemplateDefinition.cs`, `CalculatorVocabulary.cs`, `FieldKeyRules.cs`; `Application/Modules/Calculator/TemplateDefinitionValidator.cs`, `CalculatorDefinitionJson.cs` | C5 starting point | No catalog field references, no rate sources, no layout grouping for the three-pane designer; schema version must be bumped, not mutated |
| R-03 | **Template version lifecycle** | `Infrastructure/Modules/Calculator/CalculatorTemplateAdminService.cs` (create version, update draft, publish with row lock); immutability trigger in `Persistence/Migrations/20260927082107_AddCalculatorTemplates.cs`; partial unique index for drafts in `Persistence/Configurations/CalculatorEntityConfiguration.cs`; tests `IntegrationTests/CalculatorTemplateTests.cs`, `OrderCalculatorTests.HistoricalOrdersStayOnTheirTemplateVersionAfterPublicationAndRetirement` | C5 | Must also pin catalog field-definition versions; publish dependency checks against archived fields (A-CAT-03) are missing |
| R-04 | **Calculator field visibility and input tampering checks** | `Application/Modules/Calculator/OrderCalculatorEvaluation.cs`; tests `OrderCalculatorTests.Save_UsesBackendFormulas_SynchronizesSellingPrice_AndRejectsManipulatedFields`, `PermissionsFilterFinancialFieldsAndRejectAnonymousOrUnauthorizedCalls`, `StaleSaveReturnsConflictAndDoesNotOverwrite` | C7 | Built around input-only storage and recompute-on-read; must change to stored snapshots |
| R-05 | **Session authentication** | `Api/Authentication/SessionAuthenticationHandler.cs`, `SessionCookie.cs`; `Infrastructure/Modules/Authentication/SessionTokens.cs`, `AuthService.cs` (login with dummy-hash timing equalization, logout, validation, change password with session revocation) | F3 | Writes `last_activity_at` on every request; no CSRF token (relies on SameSite configuration) — needs explicit review (P-05); single domain exception type `AuthException` is used by every module and should become a neutral application error type |
| R-06 | **First-run director and last-director protection** | `AuthService.SetupDirectorAsync`, `AuthSupport.LockDirectorAsync` / `CountActiveDirectorsAsync`, `UserAdminService.cs`, `AuthenticationBootstrap.cs`; tests `AuthenticationTests.Setup_ConcurrentRequests_CreateOneDirector`, `FinalDirector_CannotBeRemoved_UntilAnotherDirectorExists`, `FinalDirector_ConcurrentDeactivation_LeavesOneActiveDirector`, `Deactivation_RevokesTheInactiveUsersSession` | F3, F4 | "Last director" scope is installation-wide (A-TEN-01) |
| R-07 | **Permission policies and 401/403 mapping** | `Api/Authentication/PermissionAuthorization.cs`, `Program.cs` policy registration, `Api/Errors/*` | F4 | Loads the user's full permission set from the database for each requirement and again in controllers (`OrdersController.AccessAsync`); cache per request. Catalog contents are replaced (§3.2) |
| R-08 | **Field redaction and sort guard** | `OrderAdminService` (`OrderFinancialAccess`, `ToListItem`, `RequireFinancialSort`); `ReportsController`; tests `OrderTests.Order_ListSupportsSearchFiltersPaginationAndFinancialPermissions`, `ReportTests.OrdersReport_ProtectsSellingCostAndProfit` | F4 helper, then W2, C7, R1 | Two boolean flags only; generalize to sensitivity classes |
| R-09 | **Business ID generation** | `Infrastructure/Modules/Numbering/BusinessIdGenerator.cs` and per-year SQL functions in the Orders/Projects migrations; tests `OrderBusinessIdTests.cs`, `OrderTests.Order_BusinessIdsResetEachYearStayUniqueAndAllowGaps` | W1 | Year taken from UTC clock, not Asia/Yerevan (wrong for orders created 00:00–04:00 local on 1 January); format per Q-28. P1 does not store a partner display number |
| R-10 | **Search and pagination normalization** | `OrderAdminService.Normalize`, `LikePattern`, `Filtered` | W2 | Search covers only business ID/name/project/client; beta search scope to be defined in W2 |
| R-11 | **Locked recalculation pattern** | `OrderCostService.LockOrderAsync` / `SyncCostPriceAsync`; test `CostItemTests.CostItems_PreserveTheTotalUnderConcurrencyAndDatabaseConstraints` | Pattern for M4/M5 allocation checks | The cost-item entity itself is retired |
| R-12 | **Integration-test harness** | `tests/LithographERP.IntegrationTests/LithographApiFactory.cs`, `AdjustableTimeProvider.cs`; `tests/LithographERP.UnitTests/ArchitectureDependencyTests.cs` | F1 | `ResetAsync` deletes all rows in whatever database it is given — add a guard that the database name ends in `_test` (P-18); rewrite the reset list for the beta schema |
| R-13 | **Frontend plumbing** | `frontend/src/api/apiClient.ts`; `frontend/src/modules/auth/AuthProvider.tsx`, `authContext.ts`, `PermissionRoute.tsx`, `LoginPage.tsx`, `SetupPage.tsx` | F2, F3 | Visual design replaced; components rebuilt on beta tokens |

**Not recommended for reuse:** prerelease Orders/Projects/Dashboard/Reports pages, the cost-items feature, the fixed report set, the V1 permission catalog contents, the V1 schema and migrations.

---

## 5. Items the beta must not inherit by accident

- Any rule in `AI_RULES.md` or `41` that conflicts with §A of the decision register (listed in `00` §1.1).
- The V1 `IMPLEMENTATION_STATUS.md` claims — they are stale.
- Default role suggestions from `38`.
- Prerelease connection strings, user secrets, `.env.local`, `node_modules`, `dist`, `bin`, `obj`, `.git` — never copied (Task constraint).

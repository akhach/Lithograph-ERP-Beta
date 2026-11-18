# 02 — Architecture proposal

Status: **Proposed**, revision 2.31 — 17 October 2026. F3a implemented the command runner, tracked-write validation, advisory-lock helper, and Access authentication tables. C5 confirmed P-32. C7a confirmed P-34. That does not approve the rest of this document.

Revision 2.31: M4d implements the confirmed customer-credit release on the existing price commands (A-PRC-20, A-FIN-19). A missing or stale confirmation writes nothing. No account movement and no refund-due obligation are written. The parameterless reader remains the cannot-answer constant.

Revision 2.30: M4c derives settlement per owner from the receivable and its allocations. The parameterless reader remains the cannot-answer constant. A cancellation-pending receivable with a zero remainder is not defined as settled and stays `unavailable`. Customer credit was not implemented at that revision.

Revision 2.29: M4b stores the customer on the receivable, appends allocation history, and rejects a price below the allocated sum. Allocation does not move account money. At that revision the settlement reader still returned unavailable. Customer credit is not implemented.

Revision 2.28: M4a records an unallocated customer receipt and corrects that receipt. The settlement reader still returns unavailable. Allocations and the price-reduction guard were not implemented at that revision.

Revision 2.27: Q-33 is resolved as customer credit (A-PRC-20). The price-reduction guard is not in the current adjustment code. Payments were not implemented at that revision.

Revision 2.26: the M4 preparation records a recommended treatment for a price reduced below allocations (P-64). It does not answer Q-33. Payments are not implemented.

Revision 2.25: M3a is implemented for immediate-transfer record corrections. Account locks for a correction use the same advisory-key order as a transfer. Effective balances ignore offset and superseded rows (`modules/finance.md` §16).

Revision 2.23: B1b, B1c, B1d, and B2 are implemented. A project estimated-cost card stays not derived. The project selling price is the separately approved total (A-PRC-19). Immediate fee-free transfers are implemented. Generic movement posting, fees, and in-transit transfers are not.

Revision 2.21: M1a accounts and opening amounts are implemented (`modules/finance.md`, §8.9). P-44, P-45, P-46, and the view and management parts of P-47 are confirmed. Movement posting is not implemented. P-48 is not approved. Payments are not implemented.

Revision 2.20: M1 accounts and movements were proposed in `modules/finance.md` and §8.9. P-44…P-49 were not approved at that revision. Payments are not implemented.

Revision 2.19: an order estimated-cost card may read one designated saved output (A-CAL-24). It does not evaluate again or convert currency. A project estimate stays not derived. Payments are not implemented.

Revision 2.18: B2 reads the project actual-cost query in §8.7. It does not store a second total, include overhead or an unallocated remainder, or derive an estimated-cost amount. No saved output is designated as that amount. Payments are not implemented.

Revision 2.17: a purchase-sourced supplier price may be selected manually in a calculator (A-PUR-30). The selection does not change the purchase, the payable, a quotation, or a saved result. B2 was not implemented at that revision.

Revision 2.16: B1d records an explicit purchase-sourced supplier price. It does not change the purchase, the payable, a quotation, a saved calculation, or calculator rate selection. B2 was not implemented at that revision.

Revision 2.15: B1c is implemented. It appends an immutable purchase correction and adjusts the existing supplier payable only when the supplier total changes. B1d and B2 were not implemented at that revision.

Revision 2.14: B1b is implemented. It allocates a purchase's actual cost. B1c, B1d, and B2 were not implemented at that revision. A-PUR-26 and A-PUR-27 govern B1c.

Revision 2.13: B1a is implemented. It records a purchase and one supplier payable. B1b, B1c, and B1d were not implemented at that revision. A-PUR-26 and A-PUR-27 still govern B1c.

Revision 2.12: Q-45…Q-48 are resolved (A-PUR-26…29). B1a was the authorized purchase-and-payable slice at that revision. B1b, B1c, and B1d were not implemented. Quotation semantics, saved calculation snapshots, and customer agreed prices are unchanged.

Revision 2.11: B1 was designed in `modules/purchasing.md` and was not implemented at that revision. The purchase part of Q-05 is A-PUR-20…25. B1a was blocked by Q-47 and Q-48 at that revision. B1c was also blocked by Q-45 and Q-46 at that revision. Quotation semantics, saved calculation snapshots, and customer agreed prices are unchanged.

Revision 2.10: C7c recovery keeps one financial idempotency key for an unresolved acceptance. Whether an earlier or previous-type result may be accepted remains unresolved; the temporary rejection is not an approved rule.

Revision 2.9: C7c uses the existing agreed-price workflow. It adds no business rule. Whether an earlier or previous-type result may be accepted is not decided.

Revision 2.8: Q-26, Q-42(b), and Q-44 are resolved (A-CAL-20, A-CAL-21, A-CAL-23). P-34 is confirmed. C7a evaluates without storing a result.

Revision 2.7: Q-42(a) is resolved (A-CAL-19). The designer test action is explicit and writes nothing. Order-calculator feedback was Q-42(b) at this revision.

Revision 2.6: P-32 is confirmed. Evaluation stays on the server. The designer has no live preview (A-CAL-14). Release authority is A-CAL-17.

Revision 2.5 (C4 task): the validation row in §10.3 matches P-42. "Awaiting price selection" is only for a Missing state whose hidden ids are rate inputs the caller may know about. Q-26 stays open.

Revision 2.4 (calculator review): §7 Calculation entities and §10.3 align with A-CAL-07…14 and P-39…P-43. The calculator mechanisms are detailed in `modules/calculation.md`.

Revision 2.3 (S1): §5.4 and §8.8 record P-37. Agreed-price amounts, tax values, and approval limits cite A-PRC-15…18. The business rules A-PRC-07…14 are unchanged.

Revision 2.2 (finance review): §4.4, §5.4, §6, §7, §8, §9, §10 and §11 aligned with A-PRC-07…14. New §8.8 describes the S1 design. Decisions approved there are cited by ID; the mechanisms described here remain proposals.

Binding constraints come from `03_DECISION_REGISTER.md` §A: A-TEC-01…08, A-TEN-01…04, A-PRC-01…06, A-SET-01, A-CAL-06, A-PUR-09. Everything else is an engineering proposal (P-IDs in §B of the register) and may be revised with a recorded reason. Unresolved business choices are shown as options, not decisions.

This is a conceptual architecture. It names modules, ownership, dependencies, transaction rules and conceptual entities. It does **not** define physical tables; each slice designs and reviews its own migration.

Revision 2 changes: coordination layer (§4); write-boundary enforcement, transaction ownership and lock ordering (§5); idempotency (§6); separation of calculation output, agreed price and receivable (§8); project pricing options (§8.5); settlement states (§9); calculator security (§10.3); approved single-company tenancy (§14).

Revision 2.1 (F1 task): enforcement simplified to tracked-write validation plus reviewed bulk writes, no SQL parsing (§5.3); foreign keys allowed in either rank direction (§3.2); lock acquisition separated from operation order (§5.4); idempotency claim via `ON CONFLICT DO NOTHING`, exact string fingerprinting, non-expiring financial keys and durable duplicate protection (§6); Awaiting payment eligibility separated from completion (§9.2); calculator permissions as independent sets (§10.3); test database safety (§15).

---

## 1. Shape of the system

```text
Browser (React + TypeScript + Material UI)
        │  HTTPS, JSON REST, session cookie
        ▼
ASP.NET Core application — one process per installation
  ├─ Api            controllers, auth handlers, error mapping
  ├─ Application    coordination workflows, module operation contracts, pure engines
  ├─ Domain         entities, value types, invariants
  └─ Infrastructure EF Core DbContext, module services, command runner, tracked-write validation, file storage
        │
        ▼
PostgreSQL — one database per installation, one schema per module (+ `platform`)
File storage — one directory per installation
```

### 1.1 Proposed solution layout

```text
backend/
  Lithograph.slnx
  src/
    Lithograph.Api/              Modules/<Module>/…Controller.cs
    Lithograph.Application/
      Modules/<Module>/          operation and query interfaces, DTOs, pure rules
      Coordination/              cross-module workflows (§4)
      Platform/                  ICommandRunner, CommandContext, idempotency contracts
      Engines/                   formula engine, deadline bucketing (no I/O)
    Lithograph.Domain/           Modules/<Module>/… entities and invariants
    Lithograph.Infrastructure/
      Modules/<Module>/          module services, queries, EF configurations
      Persistence/               DbContext, central cross-module foreign-key configuration (§3.2)
      Platform/                  CommandRunner, tracked-write validation, idempotency store
  tests/
    Lithograph.UnitTests/        engines, rules, architecture tests, reviewed-bulk-write allow-list test
    Lithograph.IntegrationTests/ real PostgreSQL test database, controlled clock
frontend/
  src/
    app/  theme/  shared/
    modules/  access, company, employees, partners, work, catalog, calculation,
              purchasing, finance, reporting
```

The layering follows the prerelease (`backend/src/LithographERP.*`, guarded by `tests/LithographERP.UnitTests/ArchitectureDependencyTests.cs`). Application and Domain reference no ASP.NET Core, EF Core or Npgsql assemblies. Module services use EF Core directly; there is no repository or generic unit-of-work layer (A-TEC-03). The command runner (§5.1) is a transaction executor, not a repository abstraction.

### 1.2 Deliberately not proposed

Microservices, per-module databases, message brokers, event buses, outbox, CQRS/MediatR, GraphQL/OData, Redis or other caches, background job servers, generic repositories, a generic audit-log framework, a general-ledger product, a workflow engine, shared-database multi-tenancy, company switching (A-TEN-03).

---

## 2. Modules and ownership

Each module owns its schema and is the only writer of its tables (enforced per §5). Other modules read through query interfaces or no-tracking projections, and change another module's data only through that module's operations.

| Rank | Module | Schema | Owns (conceptual) |
|---|---|---|---|
| 1 | **Access** | `access` | User, Session, Role, Permission, role/permission links, access-change history |
| 2 | **Company** | `company` | The single operating company's profile, branding (logo file reference, two colors), operational defaults — one row (A-TEN-02) |
| 3 | **People** | `people` | Employee (name, initials, avatar color, active, optional UserId) |
| 4 | **Files** | `files` | Stored-file metadata (owner reference, type, size, checksum). Attachment order stays with the owning module (A-FIL; F6 task) |
| 5 | **Partners** | `partners` | Partner companies (clients/suppliers — not tenants, A-TEN-04), contacts, links, roles, stage |
| 6 | **Catalog** | `catalog` | Parameter categories, versioned field definitions, material/service items and values |
| 7 | **Work** | `work` | Order types, projects, orders, teams, checklist tree, folder links, image ordering, activity, deadlines, work state, cancellation, **agreed customer prices and their history** (§8) |
| 8 | **Calculation** | `calc` | Templates, immutable published versions, **calculation results** (inputs, outputs, selected-price snapshots) |
| 9 | **Purchasing** | `purchasing` | Supplier prices (history), internal rates, purchases, lines, cost allocations |
| 10 | **Finance** | `finance` | Accounts, movements, transfers, **obligations** (customer receivables, supplier payables, refunds due, employee categories), obligation adjustments, allocations, advances, corrections, balance checks, salary periods |
| 11 | **Reporting** | `reporting` | Report templates, access lists, saved filter presets |
| — | **Platform** | `platform` | Idempotency records (written only by the command runner) |

Rank defines code dependency direction (§3) and is the first key of the lock-acquisition order (§5.4). It does not restrict database foreign keys (§3.2).

---

## 3. Dependency direction

A module may reference and call only modules of **lower rank**. There are no cycles between modules.

```mermaid
flowchart BT
  Kernel[Shared kernel + Platform]
  Access --> Kernel
  Company --> Access
  People --> Access
  Files --> Access
  Partners --> People
  Catalog --> Access
  Work --> Partners
  Work --> People
  Work --> Files
  Calculation --> Work
  Calculation --> Catalog
  Purchasing --> Catalog
  Purchasing --> Partners
  Purchasing --> Work
  Finance --> Work
  Finance --> Purchasing
  Finance --> Partners
  Finance --> People
  Reporting --> Finance
  Reporting --> Calculation
  Coordination[Coordination workflows] --> Finance
  Coordination --> Calculation
  Coordination --> Purchasing
  Coordination --> Work
```

Above all modules sits the **coordination layer** (§4). It may call any module; no module may call it.

### 3.1 The one inverted read

The Orders dashboard (Work, rank 7) needs settlement state from Finance (rank 10) for Awaiting payment and Completed (A-ORD-13, A-CMP-01). Work declares `ISettlementStateReader`; Finance implements it; before Finance exists, a Platform default returns `unavailable` (§9). This is an in-process read inside the same request. No other inverted dependency is proposed: column 3 of Order details is composed in the frontend from Calculation, Purchasing and Finance endpoints, so Work does not need to read them.

### 3.2 Cross-module database references

Code dependency direction (above) and database integrity are separate concerns.

- A cross-schema **foreign key** is used wherever the referenced row must exist, in either rank direction. Example: `finance` receivable → `work` order; `work` agreed-price version → `calc` calculation result (the key is added by the slice that creates the referenced table).
- Cross-module foreign keys are configured **centrally** in `Infrastructure/Persistence` with `HasOne<T>().WithMany().HasForeignKey(…)` and **no navigation properties**, so no module's entity class refers to another module's entity type. Delete behavior is `Restrict` unless a slice justifies otherwise.
- An **opaque reference** (ID without a foreign key) is used only with a specific justification recorded where the column is defined. Current justified case: polymorphic owner references, where one column can point to rows in several tables (file owner, obligation owner, cost-allocation target). Integrity of such references is validated by the owning operation and covered by tests.
- Foreign keys do not let one module write another's tables; they only make the database reject dangling references. Referential checks take key-share locks on referenced rows, which matters for §5.4.

---

## 4. Coordination layer

### 4.1 Why

Some commands must change several modules atomically, and the natural call direction would point upward:

- Purchase + supplier payable (+ Paid now): Purchasing would call Finance, while Finance already depends on Purchasing.
- Cancel order + refund obligation: Work would call Finance.
- Agree or change a customer price + adjust the receivable: Work would call Finance.

Making the lower module call the higher one creates a cycle. The coordination layer removes it.

### 4.2 Placement and rules

- Location: `Lithograph.Application/Coordination/`, one class per workflow (`RecordPurchaseWorkflow`, `CancelOrderWorkflow`, `AgreeOrderPriceWorkflow`, …).
- Depends on: module **operation interfaces** (`I<Module>Operations`), module query interfaces, and `ICommandRunner`. Nothing else — no `DbContext`, no EF Core.
- Contains only sequencing, mapping of results between operations, and the combined lock plan (§5.4). Every business invariant lives in the module operation that owns the data.
- Workflows never call other workflows. Modules never call workflows.
- Controllers call a workflow only for the commands listed in §4.4. All other commands call one module service directly.

### 4.3 Module operation contract

A module operation used by a workflow:

1. Receives a `CommandContext` (actor, effective permissions, clock, transaction token, write scope). It cannot be called without one; only the command runner creates it.
2. Validates its own rules and permissions for its own data.
3. Declares the row locks it needs (a read-only planning step). The locks are acquired through the lock helper before the command's first write — by the operation itself when it runs alone, or as part of the workflow's combined lock plan (§5.4).
4. Changes only its own module's entities and calls `ctx.FlushAsync()`, which runs `SaveChanges` inside the runner's transaction under the module's write scope (tracked-write validation, §5.3).
5. **Never** begins, commits or rolls back a transaction, never swallows a database exception (a failed statement aborts the PostgreSQL transaction), and leaves no unsaved tracked changes when it returns.
6. Returns a result with identifiers and amounts needed by the next step.

### 4.4 Coordinated commands

The order below is the business write sequence. It usually follows ascending module rank, but call order alone does not prevent deadlocks: each workflow first acquires its combined lock plan in the global order (§5.4), then performs the writes.

| Workflow | Calls in order | Notes |
|---|---|---|
| **Record purchase** | Purchasing.CreatePurchase → Finance.EstablishSupplierPayable, then the shared supplier-payment write when Paid now is included | B1 without a payment creates the purchase and the payable and records no payment (A-PUR-09, A-PUR-24). Paid now is that same command (A-PUR-07). Advances stay later M5. Design: `modules/purchasing.md` |
| **Correct purchase amount** | Purchasing.CorrectPurchase → Finance.AdjustSupplierPayable | The original purchase stays (A-PUR-25). The payable adjustment is the change in supplier total. B1c rejects a correction that would reduce actual cost below existing allocations (A-PUR-27). A supplier total below payments already applied is rejected (A-FIN-27). |
| **Agree order price** (manual) | Work.RecordAgreedPrice → Finance.EstablishOrAdjustReceivable → *(from M4, if reduced below allocated)* Finance excess treatment (§8.4) | Standalone orders only. Director only (A-PRC-09). Lock plan and checks: §8.8 |
| **Accept calculation as agreed price** | Calculation query (read result, no write) → Work.RecordAgreedPrice (source = result id) → Finance.EstablishOrAdjustReceivable | The calculation result is not modified |
| **Agree project price** | Work.RecordProjectAgreedPrice → Finance.EstablishOrAdjustReceivable (project) | The Director approves a separate project total (A-PRC-19). Child calculations do not derive it. Child orders have no agreed customer selling price and no customer receivable. |
| **Cancel order or project** | Work.Cancel → Finance.MarkCancellationPending *(S1)*; from M6 Finance.ApplyCancellationToReceivable → *(optional)* Finance.CreateRefundDue | Until Q-10 is answered the receivable amount is unchanged and only marked pending (A-PRC-14); no adjustment, write-down or refund-due is created. Never records a refund movement (A-CMP-05). An order without a receivable makes no Finance write |

Everything else is a **single-module command** and stays simple: one module service, one `runner.RunAsync` call. Examples: create/edit order, finish work, checklist edits, save a calculation result (Calculation only — it no longer writes the order's price), record customer payment (Finance, reading Work for validation), transfers, corrections, salary steps, balance checks, report template edits.

---

## 5. Transactions and write boundaries

### 5.1 Transaction ownership

The **command runner** (`Infrastructure/Platform/CommandRunner`) is the only code that begins, commits or rolls back a transaction.

```text
RunAsync(command descriptor, delegate):
  1  begin transaction (READ COMMITTED), SET LOCAL lock_timeout
  2  if idempotency key: claim (§6); if another request owns the key, roll back and replay
  3  run delegate with a CommandContext (lock plan first, then writes)
  4  verify no unsaved tracked changes remain
  5  record idempotency result (if any)
  6  commit — or roll back on any exception, then map the error
```

- Default isolation READ COMMITTED; invariants that depend on current values are protected with explicit row locks (§5.4), not with SERIALIZABLE.
- No automatic retry inside the runner. Deadlock (`40P01`) and lock timeout (`55P03`) map to 409 with a retryable error code; the client retries with the same idempotency key.
- Startup tasks (permission catalog sync) also go through the runner.

### 5.2 Limits of a shared DbContext

One request-scoped `DbContext` is what makes a single shared transaction cheap, but it means:

- any code holding the context can query **and** modify any module's `DbSet`;
- `SaveChanges` persists every tracked change, regardless of which module made it;
- navigation properties let code reach and modify another module's entities through an object graph;
- `ExecuteUpdate`, `ExecuteDelete` and raw SQL bypass the change tracker entirely;
- constructor-dependency tests cannot see any of this.

### 5.3 Enforcement (lightweight, no new packages, no SQL parsing)

Introduced with the first real writes (F3), not in the F1 scaffold.

| Mechanism | What it does | Catches |
|---|---|---|
| Module-owned operations | A module's entities are changed only by that module's services and operations; other modules call its operation interfaces | The normal path for every write |
| No cross-module navigation | Entities refer to other modules only by ID properties; cross-module foreign keys are configured centrally without navigations (§3.2) | Writes reached by walking an object graph |
| Tracked-write validation | `ctx.FlushAsync()` sets the active module write scope. A `SaveChangesInterceptor` rejects `SaveChanges` when any Added/Modified/Deleted entry belongs to another module (module derived from the entity's namespace), when no write scope is active, or when no runner-owned transaction is open | Wrong-module tracked writes; accidental auto-commit outside the runner |
| Reviewed bulk writes and raw DML | `ExecuteUpdate`, `ExecuteDelete` and `ExecuteSql*` DML are allowed only inside explicitly reviewed methods in the owning module's Infrastructure folder, listed in an allow-list. A unit test scans the source and fails when one of these calls appears outside an allow-listed method, or when `BeginTransaction`/`Commit` appears outside the command runner | New unreviewed bypasses |
| Architecture tests | Project-reference direction; no entity property typed as another module's entity; module services depend only on own-module types or lower-rank public interfaces; Coordination references no Infrastructure type | Structural drift |
| Integration tests | Per module: a deliberate wrong-module tracked write is rejected and the whole command rolls back; each allow-listed bulk method has its own test proving it touches only its module's tables | Regressions |

**Limitations (stated honestly).**
- Allow-listed bulk writes and raw DML **bypass** tracked-write validation. Their correctness rests on code review and their own integration tests; nothing at run time checks which table they modify.
- Reads through the shared `DbContext` are not restricted; cross-module no-tracking projections (dashboard joins, reports) are intended.
- These checks catch mistakes, not deliberately hostile code; there is no database-level guarantee.
- Not proposed now: per-module PostgreSQL roles with `SET LOCAL ROLE`. It would add database-level enforcement at the cost of role and grant management in every migration; it remains a later hardening option.

### 5.4 Deterministic lock acquisition

Lock-acquisition order is separate from business-operation order (P-37). A command acquires its whole lock plan through the lock helper **before its first write**. It then performs its writes in whatever sequence the business rules need (§4.4). The helper takes a transaction-scoped PostgreSQL advisory lock. It does not lock table rows. Global order:

1. **Module rank ascending** (Access → … → Work → Calculation → Purchasing → Finance).
2. **Within a module**, the documented entity order:
   - Access: director advisory lock (transaction-scoped).
   - Work: reference sequence → project → order.
   - Calculation: template → version (publish only).
   - Purchasing: supplier-price version → purchase → purchase line → cost allocation.
   - Finance: accounts → obligations → advances. M1a locks one new account and no obligation. An immediate transfer locks its accounts (`modules/finance.md` §15). A transfer correction locks every affected account in that same advisory-key order.
3. **Within an entity type**, ID ascending. Finance account locks are the exception: `FinanceAdvisoryLocks.Accounts` orders them by advisory key and then by account id, because the key is a hash and id order can invert the wait (`modules/finance.md` §15).

S1 uses one plan for every workflow that touches an order or its receivable: a child order locks its project and then the order; a standalone order locks the order; an approval or cancellation then locks the Finance receivable. Finish, reopen, move, and save take the Work locks as well, because those commands increment the order version. Taking the order lock only inside approval would not wait for a save that never takes it.

Advisory-lock keys for a project, an order, and a receivable are a fixed entity namespace in the first key and a hash of all 16 bytes of the id in the second. The same id under two namespaces is two locks. A hash collision only makes two different ids wait on each other. The reference-sequence lock and the stored-file lock keep their existing keys. The project lock uses this namespaced hash from S1 onward; advisory keys are not stored.

The runner records the highest (rank, entity order) already locked in the transaction. In Development and Testing it throws if a later request asks for a lock lower in the order; in Production it logs an error. "Create if absent" races use a transaction-scoped advisory lock keyed deterministically from (resource type, natural key).

Deadlocks remain possible even with this order and are handled, not ruled out: foreign-key checks take key-share locks on referenced rows, concurrent inserts wait on unique indexes, and a lock discovered only after a read cannot always be planned. Deadlock (`40P01`) and lock timeout (`55P03`) roll the command back and return a retryable 409; idempotency keys make the client retry safe.

### 5.5 Optimistic concurrency

Editable aggregates (order, project, template draft, report template) carry a row version. A stale write returns 409 `CONCURRENCY_CONFLICT` and changes nothing. An agreed price is a chain of immutable versions: the concurrency check is the expected sequence plus the expected order version (P-37). Approval does not increment the order version. A mismatch returns the same 409 and writes nothing.

---

## 6. Idempotency

Applies to every command that would otherwise create a duplicate: money and purchase postings, obligation and price changes, order/project/partner creation, quick client creation.

| Aspect | Rule |
|---|---|
| Key | Client-generated UUID per user intent (created when the form opens), reused for every retry of that intent; a new intent gets a new key |
| Scope | Unique on (actor user, command type, key). Another user cannot see or replay a record |
| Record | `platform` row: scope columns, request fingerprint, command class (financial / other), result reference (resource type + IDs + response status), created at, expires at (other commands only) |
| Fingerprint | SHA-256 of a canonical serialization of the **bound command model** plus route parameters: property names in stable order, decimals in invariant canonical form, explicit nulls kept. String values are preserved exactly — no trimming, case folding or whitespace collapsing — so "Paid 50 000" and "Paid 50000" are different requests |
| Same key, different fingerprint | 422 `IDEMPOTENCY_KEY_REUSED`; nothing executes |
| Claim | First statement inside the command's own transaction: `INSERT … ON CONFLICT (actor, command type, key) DO NOTHING RETURNING id`. The record commits only if the command commits. No unique-violation exception is caught, so the transaction is never left aborted |
| Row returned | This request owns the key; the command executes |
| No row returned | Another request committed this key (PostgreSQL waits for a concurrent inserter to finish first; if it rolled back, this insert succeeds instead). The runner rolls back its own transaction, then reads the committed record in a **separate** lookup, compares fingerprints and replays |
| Waiting | Bounded by `lock_timeout`; on timeout 409 `IDEMPOTENCY_IN_PROGRESS` (retryable) |
| Failures | Validation and business-rule failures roll back, so no record remains and a retry re-validates. Only committed successes are replayable |
| Replay authorization | The replaying request is authenticated and passes the same endpoint permission check before the lookup. The response is **rebuilt** by re-reading the referenced resources with the caller's **current** field permissions; stored response bodies are never returned. If access was revoked, 403 |
| Expiry — other commands | Records for non-financial creates (partners, orders, projects) expire after a proposed 7 days. Clients never reuse keys across intents, so expiry only bounds storage |
| Expiry — financial commands | Records for money postings, purchases, agreed-price approvals and changes, and obligation adjustments **never expire**, so an old key is never silently executed again (A-PRC-12). They are stored with command class `financial` and no expiry; the existing database check already requires that pairing. As implemented through P3, the runner always records class `other` with a seven-day expiry and deletes an expired record before executing again; S1 must add the financial path before its first financial command, and that path must never delete or re-claim a financial record |
| Durable duplicate protection | Each financial posting row (movement, allocation, purchase, agreed-price version, obligation adjustment) also stores its idempotency key, with a unique index on (actor, key) in the owning module's table. A duplicate posting is rejected by the database even if a `platform` record were missing |
| Uncertain response | When a financial request times out or the connection drops, the client keeps the same key and the same payload and retries; the committed result replays, or the command runs once if nothing committed. A changed payload needs a new key, after the client has re-read the current state. A read-only lookup by key (the W7 order-creation pattern) lets the client find a committed result for that actor, under the same authorization as a replay |

Commands that are naturally idempotent (set flag, replace a value with a version check) do not need keys.

---

## 7. Conceptual entities

Names are conceptual.

**Access** — User, Session (token hash, expiry), Role (system flag), Permission (code, module, sensitivity class), links.

**Company** — CompanyProfile (single row), Branding (logo file id, primary and accent colors), Defaults (time zone Asia/Yerevan, default deadline time 18:00).

**People** — Employee (full name, initials, avatar color, active, optional UserId).

**Partners** — PartnerCompany (name, client/supplier roles, stage, active), Contact (name, phones, roles, stage, active), ContactCompanyLink (representative flag). Orders reference a **customer party** (company or contact) and an optional **handled-by contact**, which keeps company and personal history apart (A-PTN-03).

**Work**
- OrderType (name, active, calculator template reference).
- Project (customer party, title, description, deadline instant, urgent, team, folders, images, activity, row version).
- Order (kind standalone | project child; ProjectId for children; customer party for standalone only; title; description; quantity; type; work state; `work_finished_at`; cancellation reason/at; deadline instant; urgent; row version).
- TeamAssignment, ChecklistItem (tree), FolderLink (path + separate filename), ImageAttachment (order), ActivityEntry.
- **AgreedPriceVersion** — immutable once written (A-PRC-11): owner (standalone order; project from S2); sequence number, unique per owner; amount, the final total payable (A-PRC-08); currency, stored explicitly, AMD only in S1 (A-PRC-13); tax treatment, required, values per Q-36; source kind `manual` (S1) or `calculation` with the result id (from C7, foreign key into `calc`, §3.2); reason — required for every version after the first; approving actor; approved at; idempotency key, unique per actor (§6). The current agreed price is the highest sequence. Project child orders: see §8.5.

**Catalog** — ParameterCategory, FieldDefinition (versioned, archivable), CatalogItem, ItemValue.

**Calculation** — CalculatorTemplate; TemplateVersion (Draft/Published/Retired, immutable once published, stable field ids, formulas stored with `{fieldId}` references, field classes and releases, pinned field-definition versions, the engine major it was validated with); **CalculationResult** (order, sequence, template version, engine version, inputs with provenance, output states, selected quotation-version or internal-rate-version snapshots, calculated at/by — immutable; an order may have many, and the current one is the highest sequence). Details: `modules/calculation.md`.

**Purchasing** — SupplierPrice, InternalRate, Purchase (supplier, date, currency, supplier total, tax-confirmation state, actual cost; the original is immutable), PurchaseLine, PurchaseCorrection, CostAllocation (exactly one target: order | project | overhead). The B1 design is `modules/purchasing.md`. B1a implements Purchase and PurchaseLine. B1b implements CostAllocation. B1c implements PurchaseCorrection. B1d implements the purchase-sourced supplier price.

**Finance** (operational sub-ledger, A-PRC-07) — **Obligation** (kind: customer receivable for a standalone order or a project, supplier payable for a purchase, refund due, salary due, reimbursement due, expense advance outstanding, salary advance unapplied; currency; owner reference, unique per kind and owner; cancellation treatment — `none` or `pending` with the time it was marked (A-PRC-14), resolved from M6 by adjustments); **ObligationAdjustment** (immutable; obligation, signed delta, reason, source reference — e.g. agreed-price version, purchase correction, cancellation — actor, time, idempotency key unique per actor; the obligation amount is the sum of its adjustments, and the first adjustment of a receivable is its opening amount). Customer receivables and supplier payables are implemented. MoneyAccount and its opening amount are implemented for M1a. Movement is documented for a later slice and is not implemented. TransferLink, Allocation, Advance, CorrectionLink, BalanceCheck, and SalaryPeriod remain conceptual. Corrections are new entries, never edits or deletions of posted ones. Supplier payables (B1), refunds due (M6), and employee balances (M7, M8) reuse Obligation and ObligationAdjustment with their own kinds.

**Reporting** — ReportTemplate (source, fields, labels, filters, runtime filters, grouping, sorting, totals, layout, access, version).

**Platform** — IdempotencyRecord.

---

## 8. Calculation output, agreed price and customer obligation

### 8.1 Five distinct facts

| Fact | Owner | Created by | Changed by | Never changed by |
|---|---|---|---|---|
| **Calculation result** (proposed price, estimated cost) | Calculation | Saving a calculation | Nothing — a recalculation creates a new result | Template edits, supplier price edits, agreed-price changes |
| **Agreed customer price** | Work (`AgreedPriceVersion`) | Explicit "agree price" — manual or by accepting a calculation result | A new version with reason | Recalculation, payments, costs (A-PRC-03) |
| **Customer receivable** | Finance (`Obligation` + adjustments) | First agreed price (A-PRC-10) | Adjustment entries linked to their cause | Recalculation; payments (payments are allocations against it) |
| **Actual cost** | Purchasing (allocations) | Recording a purchase | Allocation corrections | Supplier payments (A-FIN-13) |
| **Supplier payable** | Finance | Recording the purchase, same transaction (A-PUR-09) | Purchase corrections (adjustments) | Cost allocation edits |

Profit is never stored. Reports compute estimated margin (agreed price − estimated cost of the result the price came from, or the current result) and actual margin (agreed price − actual cost) only for users who may see both inputs.

### 8.2 Order price transitions (standalone orders)

```mermaid
stateDiagram-v2
  [*] --> NotPriced
  NotPriced --> Agreed: Agree price (manual or accept result)
  Agreed --> Agreed: Change agreed price (new version, reason)
  Agreed --> Cancelled: Cancel order (receivable kept, treatment pending until Q-10)
  NotPriced --> Cancelled: Cancel order
```

Whether a price may be approved on a cancelled or finished order is Q-37.

- **Calculate** → new CalculationResult. If an agreed price exists, the UI shows "calculation differs from agreed price by X" to users who may see both; nothing else changes.
- **Agree price, manual** → workflow *Agree order price*: Work writes `AgreedPriceVersion` (source manual) → Finance establishes the receivable (first version) or adds an adjustment equal to the delta. Works with no calculator at all (A-PRC-02).
- **Accept calculation as agreed price** → the same workflow with source = result id and the selected output field id. The workflow verifies the result belongs to the order and the caller may see its selling-price output. Whether a result that is not the highest sequence, or a result for a previous order type, may be accepted is unresolved. C7c temporarily rejects those requests. That rejection is not an approved business rule.
- **Change agreed price** → new version with mandatory reason (A-CAL-05) + receivable adjustment with the delta, linked to the version, in one transaction.
- Only the Director approves or changes a price (A-PRC-09); viewing and calculating (A-ACC-06) never include it. Enforcement is proposed in P-35.
- Project child orders do not get a receivable (A-CMP-02); whether they get agreed prices depends on Q-07.

### 8.3 When the receivable is created

Approved (A-PRC-10): when the **first agreed price** is recorded for a standalone order or a project, in the same transaction. The receivable is not cash received and not revenue recognition. From M4, before the first price the settlement state is `not_priced` and money received is an unapplied client advance (A-FIN-09); before M4 the state stays `unavailable` (P-12). Awaiting payment still depends on work being finished (A-ORD-13), so creating the receivable early does not put in-production work into the payment column.

### 8.4 Price reductions below amounts already paid

Example: agreed 150,000, received and allocated 120,000, new agreed price 100,000.

1. The new version and a −50,000 receivable adjustment are recorded; the receivable becomes 100,000.
2. Allocations now exceed the receivable by 20,000. The same transaction must record an explicit treatment of the excess — it is never left implicit, and allocations are never silently deleted.
3. Possible treatments were client credit or refund due. **A-PRC-20 resolves this as customer credit only.** Refund due waits for M6 and is not written by the price command. The releases follow A-FIN-19.
4. M4d implements that command on the existing manual, calculation-sourced, and project price paths. A missing or stale confirmation is rejected and writes nothing. A matching confirmation releases the newest posted allocations, in part on the last one, and leaves the money unapplied for the same customer. Reductions that stay at or above the allocated amount write the adjustment and release nothing. The mechanism is `modules/finance.md` §17.
5. The M4 preparation revision approved that treatment. M4d implements it. Refund due remains M6.

### 8.5 Project-level agreed pricing — option B selected (A-PRC-19)

Approved: customer payments and the receivable belong to the project, not its child orders (A-CMP-02); project pricing has a history (A-PRC-05). The S2 task selected option B. The rule is A-PRC-19.

| Option | Authoritative project price | Child orders | Price history | Receivable changes when |
|---|---|---|---|---|
| **A. Child-price sum** | Σ agreed prices of non-cancelled child orders | Each child has its own `AgreedPriceVersion` (no receivable) | Per child; project history is derived from child versions | Any child price changes, a child is added, or a child is cancelled |
| **B. Separately agreed total** | One project `AgreedPriceVersion` | No customer price; calculations remain internal estimates | Project versions only | The project price changes |
| **C1. Sum plus project adjustments** | Σ child agreed prices + project-level adjustment lines (discount/surcharge, each with reason) | Own agreed prices | Child versions + project adjustment history | A child price, child set, or adjustment changes |
| **C2. Agreed total with child shares** | Project `AgreedPriceVersion`; child shares are informational and must sum to the total | Shares for reporting only | Project versions + share revisions | Only the project total changes |

Consequences to weigh: per-order revenue reporting (A, C1, C2 have it; B does not), the effect of cancelling a child (automatic in A and C1; manual in B and C2), and the "calculation differs from agreed price" indicator (per child or per project). In every option the receivable is one project obligation with adjustments linked to their cause, and child cards never show a payment status (A-PRJ-02).

### 8.6 Purchases and supplier payables

Approved rules: A-PUR-20…30. The mechanism is `modules/purchasing.md`. B1a records the purchase and one supplier payable. B1b allocates that purchase's actual cost. B1c appends a correction. B1d records a purchase-sourced supplier price. A calculator may select that price manually (A-PUR-30). The selection does not change the purchase or the payable.

- *Record purchase* creates the purchase and its payable in one transaction (§4.4). If the payable cannot be created, the purchase is not saved (A-PUR-09). Paid now, when included, writes its payment in that same transaction or leaves none of them (A-PUR-07).
- B1 records no payment and no warehouse movement (A-PUR-24). Paid now is M5. When M5 adds it, the movement and its allocation to the payable join that same transaction; a failure leaves nothing (A-PUR-07).
- Later payments, advance applications and expense-advance settlements are allocations to the payable; they never add cost (A-FIN-13).
- A purchase correction appends history and a linked payable adjustment when the supplier total changes (A-PUR-25, A-PUR-26, A-PUR-27, A-PUR-29). It does not overwrite the original. B1c is implemented.

### 8.7 Project cost aggregation without double counting

1. Every cost allocation has exactly one target (order, project, overhead), enforced by a check constraint.
2. `project actual cost = Σ allocations to the project + Σ allocations to orders whose ProjectId = the project`, computed by query (P-15).
3. A purchase split between a child and the project is two allocation rows. Their amounts, plus every other allocation of that purchase, stay at or below the purchase actual cost (A-PUR-23). Each row has one target and is counted once. A line identifier on a row does not add a second cap.
4. "Direct project cost" is only for costs belonging to no single child; rollup is never done by allocating again (A-PUR-06).
5. Reports use the allocation as the fact grain and join outward (allocation → order → project → customer), never project → children + allocations (A-RPT-05).
6. Customer receipts are allocated to the project receivable only (A-PRJ-02).
7. B2 reads this query inside one repeatable-read snapshot. The latest allocation version is chosen in PostgreSQL. Overhead and a purchase with no allocation are not in the total. Paying the purchase is not a cost event (A-FIN-03). The order estimated-cost card reads one designated saved output when the pinned template version names it (A-CAL-24). It does not evaluate again, convert currency, or add fields together. A project estimated-cost card stays not derived. The project selling price is a separate Director-approved total (A-PRC-19) and is not derived from child calculations.

Acceptance scenario B (a project with child orders, used in B1, S2 and M4): 240,000 child allocations + 20,000 direct ⇒ 260,000. "Scenario B" is a test scenario name. It is unrelated to option B of Q-07 and does not choose a project-price authority.

### 8.8 S1 design — manual order price (proposal)

Approved rules: A-PRC-07…18. Enforcement and visibility: P-35, P-36. Concurrency and locks: P-37.

**Operations.** Work: `RecordAgreedPrice` (writes one version and one activity entry) and `Cancel`. Finance: `EstablishOrAdjustReceivable` and `MarkCancellationPending`. Each receives the `CommandContext`, flushes its own module, and never commits (§4.3). Both workflows live in `Application/Coordination`.

**Agree or change a price** — one `RunIdempotentAsync` call with command class `financial` (§6):

1. Before the runner, and again before any replay: the caller is an active Director-role holder (P-35, A-PRC-17), otherwise 403. Request validation runs outside the transaction: amount per A-PRC-15, currency exactly `AMD` (A-PRC-13), tax treatment per A-PRC-16, and a reason when the expected sequence is greater than zero (A-PRC-18).
2. Claim the key. The fingerprint covers the order id, the expected price sequence (0 for the first price), the expected order version, the amount in canonical form, the currency, the tax treatment, and the reason exactly as sent.
3. Read the order. A project child order is rejected (A-CMP-02; project pricing is S2). The order kind and customer cannot change after creation.
4. Lock plan, before any write: the Work order advisory lock, then the Finance receivable lock (§5.4, P-37). Save, finish, reopen, move, and cancel take that same order lock.
5. Under the locks, re-read the order and the current sequence. If the order version or the sequence differs from the values the Director sent, return 409 `CONCURRENCY_CONFLICT`. A cancelled order is rejected (A-PRC-17). Finished work may be priced. The same amount and tax treatment as the current version is rejected as no change.
6. Work inserts the next version and an activity entry that does not contain the amount, and flushes. It does not increment the order's row version, so an open edit of the order's other fields is not made stale (P-37).
7. Finance creates the receivable with an opening adjustment equal to the amount (first version), or adds one adjustment equal to new amount − previous amount when that difference is not zero, linked to the version. A version that only changes the tax treatment adds no adjustment (A-PRC-18). Finance flushes.
8. The outcome resource is the new version id. Replay re-reads that version and the order with the caller's current field permissions.

A failure at any step rolls back the version, the receivable and the adjustment together. Tests prove this with a test-only fault seam after the Work write, following the existing `IStoredFileFault` pattern.

**Cancel an order** becomes a coordinated command. Lock plan: the project lock first for a project child (as today), then the Work order lock, then the Finance receivable lock. Work applies the existing cancellation with its row-version check. When the order has a receivable, Finance marks its cancellation treatment pending (A-PRC-14); the amount and adjustments are unchanged. A project child never has a receivable.

**Races.** Approve, cancel, and an ordinary order edit serialize on the Work order lock (P-37). If cancel commits first, the approval sees a cancelled order (A-PRC-17). If the edit commits first, the approval's expected order version is stale and returns 409. If the approval commits first, the order version is unchanged, so the edit still applies, and a cancel marks the new receivable pending. Two approvals with the same expected sequence: the second returns 409 and creates nothing. The same key retried concurrently waits on the claim and then replays (§6).

**Database guarantees.** Agreed-price versions: unique (order, sequence); unique (approving actor, idempotency key); reason required when sequence > 1; tax treatment and currency limited by check constraints; amount limits per A-PRC-15. Obligations: unique (kind, owner). The owner id is opaque because a later receivable can belong to a project (S2) as well as an order (§3.2). Adjustments: unique (actor, idempotency key); at most one adjustment per agreed-price version; non-zero delta. Versions and adjustments have no update or delete path; tracked-write validation rejects Modified or Deleted entries for those two entity types. The adjustment's price-version id is a cross-schema foreign key from Finance to Work (§3.2).

**S1 boundary.** S1 did not record a payment, a payment allocation, a refund, or a Cash & Bank screen. `ISettlementStateReader` keeps returning `unavailable` (P-12). Nothing reads the receivable to derive a status. B1b later added purchase cost allocations. M1a later added the Accounts view. Payments, payment allocations, and refunds are still not recorded.

**Later slices reuse this.** C7 calls the same workflow with source `calculation`. S2 uses a project owner and the project lock. M4 adds allocations against the same obligation; remaining = Σ adjustments − Σ allocations; a reduction below the allocated amount is rejected until Q-33. B1 creates supplier payables as another obligation kind. M6 resolves pending cancellation treatment with adjustments and refund-due obligations per Q-10. Employee balances (M7, M8) are further obligation kinds and never net against each other (A-FIN-14). Lifting the AMD-only check is a reviewed migration plus Q-06 for any cross-currency total.

### 8.9 M1 accounts and opening amounts

M1a and immediate transfers are `modules/finance.md`. They use the same runner, financial idempotency, and advisory-lock helper. An account opening amount is not an obligation adjustment, not a movement, and not revenue (A-FIN-03). The balance is that opening amount plus effective incoming movements minus effective outgoing movements, read in one repeatable-read snapshot. Offset and superseded rows stay for audit and are not counted again (`modules/finance.md` §16). The amount limits, the non-negative floor, the date order, and the view and management permissions are P-44, P-45, P-46, and P-47. An immediate transfer locks both accounts in advisory-key order, appends one sequence per account, and checks every affected running balance. `AccountMovementWriter` is the only movement constructor. Generic movement posting and P-48 are not implemented. M3a, a correction of one immediate transfer record, is implemented in `modules/finance.md` §16. It does not complete M3. Fees and in-transit transfers stay open with Q-20. Q-25 and Q-32 stay open except for the portions the approvals name.

---

## 9. Settlement state and completion

### 9.1 States returned by `ISettlementStateReader`

| State | Meaning | When |
|---|---|---|
| `unavailable` | Payment tracking is not available | Before payment recording is enabled, or when Finance cannot answer. After M4c the cannot-answer case includes a cancellation-pending receivable whose remaining is zero. **Never treated as settled** (A-SET-01) |
| `not_applicable` | This record has no customer payments by design | Project child orders (A-CMP-02) |
| `not_priced` | No agreed price yet, so no receivable | Standalone order or project before its first agreed price |
| `outstanding` | Receivable remaining > 0, or a refund due / excess treatment is still open | Normal unpaid case |
| `settled` | Receivable established, remaining = 0, no open refund due | Fully paid. An agreed price of zero is rejected (A-PRC-15) |

### 9.2 Awaiting payment eligibility and completion — two separate rules

**Awaiting payment column** (status grouping, A-ORD-13):

| Record | Appears in Awaiting payment when |
|---|---|
| Standalone order | work is finished **and** state ≠ `settled`. The card label is A-ORD-17 |
| Project | A-ORD-16: non-cancelled and not `settled`, including `unavailable` and `not_priced`, regardless of child orders. A settled project leaves the column |
| Project child order | never; its state is always `not_applicable` and the project carries payment (A-ORD-16) |

**Completion** (shown only in the ungrouped all-orders mode, A-ORD-13):

| Record | Completed when |
|---|---|
| Standalone order | work finished **and** state = `settled` (A-CMP-01) |
| Project | explicit finish when every non-cancelled child is finished (A-CMP-08) **and** state = `settled` (A-CMP-03). Charges and refunds stay Q-10 |
| Project child order | work finished |

A-ORD-17: `unavailable`, `not_priced` and `outstanding` never produce Completed and never show Paid.

**Cancelled** orders and projects are outside active production and outside Awaiting payment. Any refund obligation is tracked separately in Finance (A-CMP-05) and does not return the record to the dashboard groups.

### 9.3 Visibility

Proposed (P-31): the state value (not amounts) is visible to anyone who can view the order, because dashboard grouping depends on it (A-ORD-13). Amounts, payment history and balances need the `customer_money` class.

Agreed price versus receivable (P-36): the agreed price is a `selling_price` field and the receivable is a `customer_money` field, even while they are equal in S1. A response never derives one from the other for a caller who lacks its class.

---

## 10. Permissions and calculator security

### 10.1 Model

- Reusable roles; director is a protected system role holding every permission. Roles are not job titles (A-ACC-07).
- Action permissions (view, create, edit, agree price, post, correct, approve, export, design, publish, administer).
- Each data field has a **sensitivity class**; a field is returned only if the caller holds the class's view permission.

| Class | Example fields | View permission (working name) |
|---|---|---|
| `selling_price` | Agreed prices, calculator-released selling price, client price history | `sales.view_selling_price` — all four employees (A-ACC-06) |
| `estimated_cost` | Calculator cost fields and totals | `costs.view_estimated` (A-CAL-20) |
| `actual_cost` | Allocations, actual cost totals, purchase amounts | `costs.view_actual` |
| `supplier_price` | Supplier quotations, purchase prices, internal rates, selected-price snapshots | `purchasing.view_supplier_prices` |
| `customer_money` | Receivables, receipts, balances, refunds | `finance.view_customer_money` |
| `account_money` | Account balances, movements | `finance.view_accounts` |
| `employee_money` | Salaries, advances, reimbursements | `finance.view_employee_money` |

The `estimated_cost` row remains a visibility class (A-CAL-20). A separate template designation names at most one calculated number as the total estimated cost (A-CAL-24). The order card returns that saved value only to `costs.view_estimated`. A project estimated-cost card stays not derived. The project selling price is the separately approved total (A-PRC-19). An order or project `actual_cost` is the allocation total in §8.7, not the purchase total and not the payable. `calculation.use`, `sales.view_selling_price`, `purchasing.view_supplier_prices`, and `costs.view_actual` do not grant estimated-cost visibility.

"Calculate" (A-ACC-06) is the action permission `calculation.use`. Creating or revising a supplier quotation or internal rate is the action permission `purchasing.manage_supplier_prices`. It does not replace the `supplier_price` view class, and catalog synchronization adds it only to the Director role. Approving or changing a price is Director-only (A-PRC-09). It is checked as membership of the protected Director role, not as a reusable-role permission; `sales.agree_price` is a Director-only catalog code that role administration refuses to add to other roles (P-35). M1a enforces `finance.view_accounts` for the `account_money` class and `finance.manage_accounts` for account creation (P-47). `finance.post_account_movements` is documented for a later posting slice and is not in the catalog.

### 10.2 Enforcement points

1. Endpoint policy per action (prerelease `PermissionAuthorization.cs` pattern; 401 vs 403 with the standard error body).
2. Query projection: unpermitted fields are never placed in DTOs (prerelease `OrderFinancialAccess` pattern).
3. Derived values require the union of their inputs' classes (margin needs price and cost).
4. Filtering, sorting or grouping by a field the caller cannot see is rejected with 403 (prerelease `RequireFinancialSort`).
5. Reports evaluate the **runner's** permissions at execution, regardless of who designed or shared the template; forbidden fields are removed with a notice and forbidden filters/sorts/groupings are rejected (P-16).
6. Exports render from the same executed result as the screen; `reports.export` is separate.
7. Row scope: all rows within granted permissions until Q-30. Team membership grants nothing financial (A-ACC-09).
8. Every protected endpoint has direct API tests for 401, 403 and field omission.

### 10.3 Calculator security (A-CAL-06)

Restricted values (supplier prices, internal rates, cost fields) are often needed to compute an approved selling price. They are used on the server and never leave it for users who lack their class.

| Channel | Rule |
|---|---|
| **Evaluation location** | Server only (P-32, confirmed). Design permission exposes formulas and structure, not restricted values or defaults. The designer has no live preview (A-CAL-14). Order-calculator draft feedback is A-CAL-21. C7a evaluates a published version and writes nothing |
| **Required permissions of a field** | Sensitivity classes are **independent** permissions, not an ordered scale (A-CAL-20). A field's requirement is a **set**: the union of its own class and the classes of every field it depends on, transitively, over every IF branch (A-CAL-09). A caller sees the field only when holding every class in the set. A field computed from a supplier rate and an estimated cost requires both `supplier_price` and `estimated_cost`, even if labeled "subtotal" |
| **Released outputs** | The only exception: an explicitly authorized **release** replaces an output's requirement set with `{selling_price}` (for example the proposed selling price). Only an active Director may authorize it, and the authorization matches the exact dependency configuration (A-CAL-17). Publication is rejected when a field shown to `selling_price` users depends on other classes without a current release. Release does not approve a customer price (A-PRC-09) |
| **Runtime DTO** | Contains only fields (definition, label, value) whose requirement set — or release — the caller satisfies. Restricted elements are omitted entirely, including their labels and keys |
| **Template / designer DTO** | Design permission exposes template structure and formulas, but **not** restricted rate values, stored defaults or snapshot values: those are returned only when the designer also holds their classes; otherwise they appear as restricted references without values |
| **Inputs** | The caller may submit values only for input fields it can see and edit; any other key is rejected (prerelease `RejectsManipulatedFields` test). Restricted inputs are filled server-side from the template's configured rate sources or from a price selection made by an authorized user |
| **Price selection** | Choosing a specific supplier price needs `supplier_price` view (A-PUR-19). Users may calculate with an authorized default or previously selected rate without seeing it (P-34, confirmed). Otherwise the result is "awaiting price selection" without revealing which price is missing |
| **Validation and calculation errors** | Engine messages never contain keys, labels, values, or formula text (P-42). A state whose origin or missing inputs include a field the caller cannot see is replaced by a generic unavailable state. "Awaiting price selection" is used only when the state is Missing and every hidden id is a rate input the caller may know about (P-42). A hidden rate the caller may not know about, a mixed hidden dependency, or an error whose origin is hidden does not use that phrase. The prerelease `VisibleErrors` filter is not enough: it checks only the failing field, so a visible field could carry a restricted key in its message. Permission independence is A-CAL-20 |
| **Stored results** | C7b stores full inputs, outputs, and snapshots; every read projects by the caller's classes. C7a does not store a result |
| **Reports and exports** | Calculator fields enter the report field catalog with their requirement set or release; intermediates stay restricted |
| **Logs** | No restricted input, output or snapshot value is logged |

---

## 11. Time, money and identifiers

- Instants in UTC `timestamptz`; deadlines displayed and grouped in Asia/Yerevan with default 18:00 (A-ORD-11, P-08); server-side bucketing from a controllable clock.
- Money as decimal with currency; per-currency precision; no cross-currency arithmetic without a basis (A-FIN-06, Q-06). S1 is AMD only with the currency stored (A-PRC-13); AMD scale, accepted input, rounding and limits are Q-32. Tax is stored as a treatment, never calculated (A-PRC-08).
- UUID keys; human-facing numbers backend-generated, immutable, never reused, gaps allowed, year taken in Asia/Yerevan (format Q-28). Technical IDs hidden in UI (A-UI-05).
- Error shape `{ code, message, errors }` with stable codes.

---

## 12. Files and folder opening

- Images and the logo use the Files module: authorized download, size and type checks, content sniffing. Storage is the installation's own directory (A-TEN-01, A-FIL-01…05). Attachment order stays with the owning module.
- Clipboard paste uploads through the same endpoint.
- Folder paths and filenames are text. "Open folder" requires an explicitly installed, allow-listed helper (Q-23); without it the button copies the path and says so (A-FLD-01).

---

## 13. Frontend architecture

- Preserved without simplification: the full Orders dashboard (A-ORD-01…13), the full New order screen (A-NEW-01/02), the full three-column Order details workspace (A-DET-01…09). Finance keeps its simplified three-tab navigation with shared panels (A-FIN-01).
- One MUI theme from tokens: brand primary/accent (company colors override), neutral surfaces, fixed status colors (A-UI-01), sizes P-01.
- Shared primitives: Avatar, StatusChip, UrgentFlame, DeadlineDisplay, Money (permission- and currency-aware), SettlementBadge (renders all five states of §9.1 distinctly), DataTable, form fields, DetailsActionPanel, AdaptiveTransactionPanel, Empty/Error/Loading, ConfirmDialog, ConflictBanner.
- Orders-specific: GalleryBoard (independent column scroll, hover-wheel targeting), OrderCard, grouped OrderList, ThreeColumnWorkspace, TeamGrid, ImageCarousel with paste/upload, ChecklistTree, AutoGrowDescription, AgreedPriceCard (current price, history, "differs from calculation").
- Typed API client (prerelease `apiClient.ts` pattern) that generates one idempotency key per form intent and reuses it on retry.
- Drafts kept above dialogs so quick client creation restores the New order draft (A-PTN-06).

---

## 14. Deployment and tenancy (approved: A-TEN-01…04)

- One operating company per installation, with its own PostgreSQL database and its own uploaded-file storage. All modules share that database.
- Company settings are a single row describing that company. There is no company key on business tables, no tenant filter, no company switching and no shared-database multi-tenancy.
- Another adopter receives a separate installation (application instance, database, file storage, backups).
- Companies in Business Partners are clients and suppliers of the operating company, never tenants.
- Consequences: unique indexes, number sequences, report sources and file paths are installation-wide; "last director" protection is installation-wide.

---

## 15. Testing strategy (P-20)

- Unit: formula engine, permission-set propagation and release validation, deadline bucketing, settlement-state derivation, allocation arithmetic, request fingerprinting.
- Architecture tests and the reviewed-bulk-write allow-list test (§5.3).
- Integration against the dedicated PostgreSQL test database with a controllable clock: invariants; wrong-module tracked-write rejection; rollback of coordinated workflows on injected failure at each step; concurrency (parallel requests, lock plans, retryable deadlock mapping); idempotent retries including concurrent duplicates, payload mismatch and durable duplicate rejection; API permission tests including calculator and export leakage.
- **Test database safety** (P-18): any destructive reset runs only when all of these hold — the host environment is explicitly `Testing`; the connection comes from a separately configured test setting, never the application's development setting; the database name is exactly the allowed test name; and the target is not the development database. A name suffix alone is not sufficient.
- Component tests for shared primitives and Orders interactions.
- Browser evidence at fixed viewports (P-17) against the referenced screenshots' structure.
- Nothing is reported as passed unless executed.

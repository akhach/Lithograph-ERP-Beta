# 00 — Document index and precedence

Status: Draft for user review — 9 October 2026
Scope: Lithograph ERP **beta** only (workspace `D:\Lithograph ERP Beta`).

This index is the authoritative map of beta documentation. It says which document is the home of which kind of information, and which source wins when sources conflict.

---

## 1. Source precedence

When two sources disagree, the higher one wins. A lower source can only fill gaps that higher sources leave open.

| Rank | Source | Where it is recorded |
|---|---|---|
| 1 | Explicit requirements in the user's latest task prompt | Captured as approved decisions in `03_DECISION_REGISTER.md` (section A, marked "Task prompt") |
| 2 | Latest beta decisions in the supplied blueprint, including the 9 October 2026 Orders/New order rollback | `docs/beta-blueprint/` (reference), indexed in `03_DECISION_REGISTER.md` |
| 3 | Other approved beta business requirements (written blueprint text marked REQUIRED; accepted screenshot structure) | Blueprint + `docs/beta-blueprint/06_DESIGN_REFERENCES.md` |
| 4 | Previous-version (V1 prerelease) documents, **only where compatible** with ranks 1–3 | `D:\Lithograph ERP\docs\` (read-only); compatibility decided in `01_V1_TO_BETA_RECONCILIATION.md` |
| 5 | Existing prerelease implementation | `D:\Lithograph ERP\` (read-only); reuse decided case by case |

Rules attached to the ranking:

- Engineering proposals (`02_ARCHITECTURE_PROPOSAL.md`, `04_IMPLEMENTATION_PLAN.md`, section B of the decision register) are **not** requirements. They are subordinate to ranks 1–3 and may be changed by the implementer with a recorded reason; they become binding only when the user approves them.
- Within the blueprint: written rules > accepted screenshot structure > illustrative screenshot details (text, colors, prices, dates, badges). A screenshot is a visual reference, never a complete behavioral specification.
- Unresolved questions (section C of the decision register) must not be answered by assumption. An implementer who reaches one stops that specific change and asks.

### 1.1 V1 governance does not govern the beta

`D:\Lithograph ERP\AI_RULES.md`, `D:\Lithograph ERP\AGENTS.md` and `D:\Lithograph ERP\docs\41_V1_Final_Documentation_Index.md` govern the **prerelease** application. In the beta they are rank-4 reference material only. In particular these V1 restrictions do **not** apply to the beta unless a beta document re-adopts them:

- "Do not add Purchasing / Accounting / Payroll" (AI_RULES §5, V1 README §20) — beta includes purchasing, manual cash/bank and manual salary records.
- "Project team only; no order team" (AI_RULES §20, index §58) — beta has per-order teams.
- "Every order belongs to a project" (AI_RULES §21, index §57) — beta has standalone orders.
- "Checklist is text/completed/sort order only" (AI_RULES §25, index §60) — beta has nested checklists.
- "18 tables" table-count gate (index §102) — retired; no table count is prescribed.
- "No Explorer integration" (AI_RULES §26) — the beta may evaluate an explicit helper (open decision).

V1 rules that the beta **re-adopts** are listed with reasons in `01_V1_TO_BETA_RECONCILIATION.md`; they are binding only through that document.

---

## 2. Document map

### 2.1 Root

| File | Purpose | Normative? |
|---|---|---|
| `README.md` | Current stage, folder map, next-task instructions | No (orientation) |
| `AGENTS.md` | Operating rules and reading order for coding agents | Yes, for process |
| `IMPLEMENTATION_STATUS.md` | What exists and what does not; the single status file | Yes, for status facts |

### 2.2 Beta specification (`docs/spec/`)

| File | Home of | Normative? |
|---|---|---|
| `00_DOCUMENT_INDEX.md` | Document map, precedence | Yes |
| `01_V1_TO_BETA_RECONCILIATION.md` | Per V1 rule/module: preserve, extend, replace, retire; reuse candidates | Yes, for what V1 material is re-adopted |
| `02_ARCHITECTURE_PROPOSAL.md` | Modules, ownership, dependency direction, transactions, conceptual entities, money semantics, permission enforcement | Proposal (binding once approved) |
| `03_DECISION_REGISTER.md` | Approved decisions (authoritative statement of each approved business rule), proposed defaults, unresolved questions | Yes |
| `04_IMPLEMENTATION_PLAN.md` | Dependency-ordered vertical slices with prerequisites, scope, exclusions, acceptance, evidence | Proposal (binding once approved) |
| `modules/calculation.md` | Calculator engine, template, and order-calculation mechanisms for C4–C7 | C4 engine mechanisms are approved (P-39…P-43). A purchase price is a third manual source (A-PUR-30). The engine stays 3.0. C5–C7 mechanisms stay proposals where they depend on open questions. Business rules stay in `03` |
| `modules/purchasing.md` | B1 purchase, payable, allocation, correction, and purchase-sourced price mechanisms | A-PUR-20…30 are approved. B1a, B1b, B1c, and B1d are implemented. A purchase-sourced price read returns original purchase facts only with purchase access. A calculator may select that price manually. Payments are not implemented |
| `modules/finance.md` | M1a accounts, opening amounts, immediate fee-free transfers, M3a transfer-record correction, and M4a–M4d customer receipts, allocations, per-record settlement, and customer credit in §17 | M1a, immediate transfers, M3a, M4a, M4b, M4c, and M4d are implemented. The settlement-audit corrections are in §17.4, §17.5, and §17.7. Customer credit is §17.6. A-PRC-20, A-FIN-19…A-FIN-25, A-SET-02, A-CMP-08, P-31, and P-59…P-65 are confirmed for the scopes named there. `finance.record_customer_receipts` and `finance.allocate_customer_receipts` are in the catalog. The rest of Q-10 stays open. Q-06 stays open and is not part of M4. Refund due is not implemented |

### 2.3 Blueprint (`docs/beta-blueprint/`) — overview and reference material

The supplied blueprint (v0.1, 9 October 2026) is a **consolidated overview of the design conversation**. It is the evidence and rationale behind the approved decisions, and the reference register for screenshots. It is not a repository audit, not a physical schema, and its staged plan and architecture sections are themselves labeled as proposals.

| File | Use |
|---|---|
| `README.md`, `00_DECISIONS_AND_SCOPE.md` | Product scope, team, approved simplifications, precedence within the blueprint |
| `01_UI_AND_ORDERS.md` | Orders dashboard, order details, New order, projects, folder links |
| `02_PARTNERS_PURCHASING_DESIGNERS.md` | Partners, purchasing, parameter designer, calculator designer, reports |
| `03_FINANCIAL_RULES.md` | Money records, payments, advances, salary, balance checks, acceptance examples |
| `04_ARCHITECTURE_AND_PERMISSIONS.md` | Proposed architecture and permission principles |
| `05_IMPLEMENTATION_AND_ACCEPTANCE.md` | Proposed stages, scenario pack A–J |
| `06_DESIGN_REFERENCES.md` + `references/*.png` | Screenshot register with authority and limitations of each image |
| `07_OPEN_DECISIONS.md` | Open questions (mirrored and classified in `03_DECISION_REGISTER.md` §C) |
| `CURSOR_START_PROMPT.md` | Original first-task prompt (superseded by the user's Task 1 prompt) |

Do not edit the blueprint files. If a blueprint statement needs correction, record the correction in `03_DECISION_REGISTER.md`.

### 2.4 Review packets (`docs/reviews/`)

| File | Use |
|---|---|
| `project-handoff.md` | Completed stages, the next proposed checkpoint, and the reviews still required. Linked from `IMPLEMENTATION_STATUS.md`. |
| `finance-movement-foundation.md` | The review packet for the movement foundation. The approved immediate-transfer behavior now lives in `modules/finance.md` and P-50…P-54. Fees and in-transit transfers remain deferred. |
| `customer-settlement-foundation.md` | The M4 design for customer receipts, allocations, and settlement. The approved behavior is `modules/finance.md` §17. Dispositions of the Opus findings are §15 of this packet. M4a, M4b, and M4c are implemented. Customer credit is not. |
| `m4c-settlement-review-handoff.md` | The implemented M4c settlement chain for the next Opus review. It lists changed paths, commands, constraints, tests, and remaining limitations. |

---

## 3. One authoritative home per rule

- An **approved business rule** is stated once, in `03_DECISION_REGISTER.md` §A, with its source. Other documents cite it by ID (for example `A-ORD-04`) instead of restating it.
- When a bounded slice writes a detailed module specification (planned location `docs/spec/modules/<module>.md`), the detailed rule moves there; the register keeps the ID and a pointer.
- An **engineering mechanism** (transaction boundary, table shape, endpoint pattern) has its home in `02_ARCHITECTURE_PROPOSAL.md` or, later, the module specification.
- **Status facts** (what is built and verified) live only in `IMPLEMENTATION_STATUS.md`.

---

## 4. Status labels

- **Approved** — user decision; implementation may rely on it.
- **Proposed** — engineering default; may be implemented when its slice is authorized, and may be changed with a recorded reason.
- **Open** — unresolved; must not be implemented beyond what is reversible.
- **Superseded** — replaced; points to its replacement.

---

## 5. Reading sets

| Task | Read |
|---|---|
| Any beta task | `AGENTS.md`, this index, `IMPLEMENTATION_STATUS.md`, `03_DECISION_REGISTER.md` |
| Architecture or schema change | + `02_ARCHITECTURE_PROPOSAL.md`, relevant blueprint file |
| Implementing a slice | + the slice in `04_IMPLEMENTATION_PLAN.md`, its referenced blueprint sections and screenshots, relevant reuse entries in `01` |
| Reusing prerelease code | + `01_V1_TO_BETA_RECONCILIATION.md` §4 (read the source in `D:\Lithograph ERP` read-only) |

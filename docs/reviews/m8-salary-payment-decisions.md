# M8 / Q-25 — salary payment: owner decision packet

**Owner decision:** Aram approved choices 1–4 as written at `50ce2b4` for synthetic testing only. The authoritative policies are A-FIN-84 through A-FIN-87 in the [decision register](../spec/03_DECISION_REGISTER.md). The proposal below is retained as the historical decision packet. Salary payment implementation requires separate authorization; this decision does not authorize UI, permissions or grants, migrations, database work, or operational use. Q-25 remains open for individual assignments and remaining grants.

Sources: register A-FIN-03, 07–08, 14, 16, 75–83 and Q-19/Q-25; [Finance §27](../spec/modules/finance.md#27-manual-salary-draft-and-approval); [M8 plan](../spec/04_IMPLEMENTATION_PLAN.md#m8--manual-salary-periods); [blueprint scenario E](../beta-blueprint/05_IMPLEMENTATION_AND_ACCEPTANCE.md#scenario-pack) and [financial rules](../beta-blueprint/03_FINANCIAL_RULES.md).

## Constraints and scope when the packet was prepared

- A-FIN-16 already specifies period-specific arrears and an **editable oldest-first default** for payment allocation. This packet does not ask to change it. Explicit advance application is settled by A-FIN-76, not automatic netting. A-FIN-14 keeps the four employee-money categories separate.
- Approval creates the salary obligation, not a payment; A-FIN-03 distinguishes salary cost from the movement that settles it. A-FIN-75 defers job allocation. A-FIN-79–83 govern draft/approval visibility, authority and identity; in particular self-approval is prohibited. They do not decide payment authority or a payment self-recording rule.
- Finance §27 and the salary draft/approval UI exist for synthetic testing. Salary advance issue/application and salary payment are **not implemented**. The advance in the example is a hypothetical already-applied input, not an available workflow.
- The proposed checkpoint records one already-made positive whole-AMD payment for one employee from one existing AMD account, with a business date, across eligible approved unpaid periods of that employee. It does not send money. The editable allocation must total the payment and cannot exceed each period's eligible remaining due. No bulk payment or other employee balance is included. Existing financial idempotency, concurrency, account-balance and authorization safeguards apply (A-FIN-07, P-45–47); implementation details and tests require a separately authorized slice.

## Scenario E — one hypothetical example

One employee has a 300,000 AMD approved current net salary, a **100,000 AMD salary advance already explicitly applied** to that period, and 50,000 AMD earlier arrears. Assume no other payments or balances. The advance was paid earlier; its application makes no additional movement.

| AMD | Earlier period | Current period | Total |
|---|---:|---:|---:|
| Salary / earlier arrears | 50,000 | 300,000 | 350,000 |
| Advance already applied | 0 | 100,000 | 100,000 |
| Eligible due before payment | 50,000 | 200,000 | 250,000 |
| Actually paid, default oldest-first allocation | 50,000 | 100,000 | 150,000 |
| Still due | **0** | **100,000** | **100,000** |

Recording the new payment would produce **one outgoing account movement of 150,000 AMD**, not one movement per allocation. The 50,000 / 100,000 split is the default and may be edited within the eligible amounts under A-FIN-16. Payment settles the existing salary obligation; it does not create salary cost again (A-FIN-03). This example neither implements advance application nor settles reimbursements or expense advances.

## Choices presented for the first payment-recording slice

Each recommendation is a bounded policy choice, not a grant to an actual person. Approval of these choices would authorize recording the selected policies in the register, **not** implementation or access; implementation needs a separate explicit authorization. Alternatives are offered to make the tradeoffs clear.

### 1. Who may record an already-made payment?

**Options:** (a) an explicitly authorized salary-payment recorder with salary-detail and account visibility; (b) salary approvers automatically; (c) existing M7 payout recorders automatically.

**Recommend (a):** a separate, delegable salary-payment recording capability, together with explicit salary-detail visibility and account visibility. Its scope is all otherwise eligible employees, subject to choice 2; current authority is checked on command, replay and recovery. Recording documents a payment already made; it neither approves salary nor authorizes a bank transfer. No individual or role receives the capability by this proposal; no authority follows from being Director, an approver, an account viewer or an M7 payout recorder.

**Approval would authorize:** this distinct action and required visibility/scope policy for synthetic recording, including current-access checks; not individual assignments, catalog grants, salary approval, correction or real payment initiation.

### 2. May a recorder record their own salary payment?

**Options:** (a) prohibit it and fail closed when the recorder's employee identity cannot be verified; (b) permit it with explicit recording capability; (c) require another person to record every payment regardless of subject.

**Recommend (a):** the recorder must have a verified employee identity different from the paid employee; an unlinked or unverifiable identity cannot record or recover that subject's payment. This is a separate proposed choice, not an inference that A-FIN-81's approval restriction automatically governs recording. It reduces self-recording risk but requires another eligible recorder.

**Approval would authorize:** the non-self and fail-closed identity boundary on recording, replay and recovery; not a rule requiring a different person from the salary approver or payer, nor any individual grant.

### 3. What may each viewer see?

**Options:** (a) separate salary and account projections with a combined view only for someone holding both; (b) reveal payment details to all account viewers; (c) give salary viewers account details. The latter options broaden sensitive access.

**Recommend (a):**

| Access | Proposed visible facts | Not revealed by this access alone |
|---|---|---|
| Recorder with both required views | Employee and approved periods, due and editable allocations, payment amount/date, selected account and the resulting payment receipt and remaining period dues. Existing salary-detail access continues under A-FIN-79. | Other employee-money categories, authority to approve salary or initiate payment. |
| Salary-only viewer | Salary facts allowed by A-FIN-79 plus payment amount/date, allocations and remaining due for visible salary periods. | Account identity, name, balance, or account history. |
| Account-only viewer | Account movement amount, date and a generic outgoing-payment label, with normal account history/balance. | Salary purpose or existence, employee, period, allocation or salary due. |

Enforce the same boundary on raw API fields, discovery, filters, errors, command receipts, replay and recovery, and any reports or exports; no salary existence leak to a user without salary visibility (A-FIN-79, A-ACC-08). A user with both views may see both sets. No new reporting/export feature is implied.

**Approval would authorize:** these payment-specific projections and combined-access boundary, not a new viewer assignment, report, export or disclosure of salary to account-only users.

### 4. What if the actual payment exceeds eligible salary due?

**Options:** (a) reject the entire recording until a separately approved explicit excess-purpose workflow exists; (b) record the eligible portion and silently discard or reclassify the excess; (c) record an unapplied advance automatically. Options (b) and (c) obscure what was actually paid and conflict with the purpose boundary in A-FIN-16.

**Recommend (a):** if the entered actual payment exceeds the eligible due for that employee, reject the entire command without a movement, allocation or partial record. Do not present a smaller amount as the full actual payment. Stop for a separately decided explicit-purpose workflow or other owner-directed handling outside this slice; do not silently turn the excess into an advance. Validate the limit again at commit under concurrency.

**Approval would authorize:** this temporary all-or-nothing stop while excess-purpose handling is unavailable; not a choice of excess purpose, an advance, refund, partial recording of the same payment, or a correction.

## What can wait

- A mistaken recording has no payment correction in this checkpoint. Stop and seek a separately authorized workflow; A-FIN-08 and A-FIN-78 are constraints, not a complete correction design or grant.
- A real return of money by an employee is not a recording correction. Its purpose, authority and movement workflow require a later decision. Salary-advance issue, application and return workflows remain unimplemented and separately scoped despite A-FIN-76.
- Close authority, job-cost allocation and its basis (Q-19), statutory payroll, broader period eligibility, cross-currency treatment, reports/exports, named real-user assignments and operational rollout can wait. Q-25 remains open beyond the selected policies.

After Aram decides these four questions, a separately authorized synthetic implementation must specify and test eligibility, date and balance validation, editable allocation, concurrency, idempotency and restricted reads. The hypothetical advance in scenario E requires a synthetic fixture or a later advance slice; it must not be presented as an implemented advance workflow. No correction or real-return workflow is implied.

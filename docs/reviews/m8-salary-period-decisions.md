# M8 / Q-19 — manual salary periods: owner decision packet

**Decision recorded:** Aram chose option 1(a), deferring salary allocation to jobs, and approved decisions 2–4 as recommended. The authoritative decisions are A-FIN-75 through A-FIN-78 in the [register](../spec/03_DECISION_REGISTER.md). Q-19 remains open for the future job-allocation cost basis and policy. This approval is documentation only; M8 implementation is not authorized. The alternatives and recommendations below are the historical proposal, not an additional rule home.

Sources: [decision register](../spec/03_DECISION_REGISTER.md) §A and Q-19 in §C; [M8 plan](../spec/04_IMPLEMENTATION_PLAN.md#m8--manual-salary-periods); [blueprint scenario E](../beta-blueprint/05_IMPLEMENTATION_AND_ACCEPTANCE.md#scenario-pack) and its [financial example](../beta-blueprint/03_FINANCIAL_RULES.md#employee-balances). The plan is a proposal, not a substitute for owner approval.

## What is already approved

The authoritative wording remains in the register; these references distinguish existing constraints from the choices below:

- A-FIN-03 and A-FIN-08 distinguish cost, obligations, movements, allocations and traceable corrections. Paying salary does not recreate salary expense.
- A-FIN-14 keeps salary due, unapplied salary advances, expense advances and approved reimbursements as four separate balances without automatic netting. A-FIN-16 governs manually prepared salary, approval, advance application, period-specific arrears, editable oldest-first payment allocation and explicit purpose for excess. A-GEN-08 excludes statutory payroll calculations.
- M7 expense advances and their purchase applications are governed by A-FIN-58–62. An employee's personal contribution and approved reimbursement are governed by A-FIN-63–68; payout corrections have their own A-FIN-70–74 scope. None is a salary advance, salary payment or salary correction. No M7 permission or correction policy is automatically a salary permission or policy.
- Q-19 asks about job allocation, advance timing, closed periods and retroactive correction. A-FIN-16 does **not** resolve those details. Q-25 remains open for salary authority.

## Scenario E — one worked example, AMD

Assume one employee, an already approved current-period net salary, a previously issued **salary** advance expressly applied to that current period, and one earlier period with unpaid arrears. No other balances or payments are present. These assumptions illustrate the approved arithmetic, not a decision that advances are applied automatically or that a particular period is closed.

| Item | Earlier period | Current period | Total |
|---|---:|---:|---:|
| Net salary / arrears before advance | 50,000 arrears | 300,000 net | 350,000 |
| Salary advance applied | 0 | 100,000 | 100,000 |
| Due before new payment | 50,000 | 200,000 | 250,000 |
| New 150,000 payment, default oldest first | 50,000 | 100,000 | 150,000 |
| Still due | **0** | **100,000** | **100,000** |

The earlier period is fully paid; the current period still owes 100,000 AMD. The 100,000 advance was an earlier money movement; its application creates no second movement. The new 150,000 is a payment, not 150,000 of additional salary expense. A different explicit allocation is possible under A-FIN-16. Nothing in this example settles an expense advance or reimbursement, or establishes the job-cost basis for the 300,000 net.

## Decisions presented to Aram

Each choice below is independent unless stated otherwise. “Approval would authorize” describes the **policy** that would be recorded, not permission to ship code, grant access, make a migration or use the system operationally.

### 1. What salary cost may be allocated to jobs?

**Alternatives.** (a) No job allocation in the first salary slice; keep salary cost at employee/period level. (b) Manually assign part of a single approved period salary cost to eligible orders or projects, leaving a visible unallocated remainder. (c) Automatically distribute salary by time, job pay or a percentage. Automatic distribution needs a trusted basis and rules for incomplete time and rounding that are not established here.

**Recommendation: (b), subject to an explicit cost-basis choice.** Use the manually approved net salary as the initial bounded salary-cost pool for this manual beta, not a statutory employer-cost calculation. Allocate positive AMD amounts explicitly to eligible work, with the sum no greater than the pool and the remainder left unallocated. Work rollups count direct project and child allocations once, not once per relationship (see A-PRJ-03). Calculator estimates remain estimates; purchase and other expense postings remain separate actual costs. Allocating the pool changes attribution, not the pool total; neither payment nor advance application adds another salary cost. Do not count the same labor as both a salary allocation and a separately posted expense: an ambiguous or overlapping source needs review rather than an automatic offset. If net salary is not the intended cost basis, choose (a) until Aram specifies the source and treatment of deductions.

**Approval would authorize:** documenting net approved salary as this limited allocation pool; manual, capped, partial work attribution and an unallocated remainder; and the stated once-only reporting boundary. It would **not** authorize automatic time allocation, invented gross/employer costs, tax calculations, rewriting calculator estimates or purchase costs, or a detailed implementation. The handling of an allocation after a downward correction is part of decision 4.

### 2. When and to which period does a salary advance apply?

**Alternatives.** (a) Explicitly select an unapplied salary advance and an approved period when applying it; (b) automatically apply available advances to the next approved period; (c) bind the advance to a named future period at issue. Option (b) would need an explicit change to A-FIN-14's no-automatic-netting rule. Option (c) can strand a mistaken or unused earmark and still needs a release policy.

**Recommendation: (a).** Record an advance as unapplied when issued; after salary approval, explicitly apply some or all to a selected eligible period for the same employee, up to both the advance available and that period's unpaid salary. Do not use an advance against another employee, a reimbursement or an expense advance. The application is not another payment. A leftover remains an unapplied salary advance, not automatically applied to another period or returned as cash. If an advance exceeds salary due, keep the excess separate; its real return or other disposition requires a later decision.

**Approval would authorize:** this explicit post-approval, partial application policy, its two caps and its treatment of unused amounts. It would not authorize automatic netting, an actual return workflow or the conversion of an excess salary payment into an advance without the explicit purpose required by A-FIN-16.

### 3. What does closing a salary period mean?

**Alternatives.** (a) No close: approval alone fixes the obligation and later changes use corrections. (b) Administrative close seals the approved salary inputs and allocation baseline, while unpaid salary remains payable and separately identifiable. (c) Financial close only after every period debt is paid; this makes close depend on cash timing and can leave arrears periods open indefinitely.

**Recommendation: (b).** Close is an explicit administrative cut-off, distinct from salary approval and from full payment. It preserves the approved basis and attribution as a historical baseline; it does not erase arrears, assert that cash was paid, or prevent later payments against that period. Under decision 2, a later explicit advance application may also settle unpaid salary without changing the sealed salary basis. Close itself posts no payment. Before approval, salary remains draft; do not infer that close approves it.

**Approval would authorize:** this meaning of close, including continued settlement of unpaid closed-period salary and no implicit payment or approval. It would not settle who may close, require all periods to close on a schedule, or establish a general accounting lock or bank reconciliation policy.

### 4. How is a mistake discovered after close handled?

**Alternatives.** (a) Reopen and edit the original, retaining a full version history; (b) keep the close baseline and use a linked, reasoned correction to the original period; (c) put every difference into the next period. Option (c) can obscure which period earned the salary and improperly move arrears; option (a) needs careful treatment of already-used figures.

**Recommendation: (b), with unsafe cases stopped.** Keep the original approval and close; record a linked correction with reason and actor, showing the original period and the effective change. A salary-basis correction changes the effective obligation and cost once, not money already paid. A mistaken payment or advance application is a different correction to its own record, not a new salary cost or a real cash return. Recalculate the original period's unpaid remainder without moving arrears into another period. If a reduction would make effective salary less than already effective payments plus applied advances, do not silently create a negative due, reclaim money, or reclassify an advance: stop for a separate owner decision. If a reduced salary-cost pool would be below existing job allocations, stop until allocations are explicitly corrected down; never silently redistribute or exceed the corrected pool. Corrections to an allocation must preserve its history and not alter actual cash.

**Approval would authorize:** the above linked-correction policy for the original period, with these stops and history, not an automatic reopen, a current-period adjustment, a real movement, or a complete payment/advance correction workflow. Those workflows and who can perform them require separately scoped approval. Existing A-FIN-08 still governs posted corrections.

## Original proposed sequencing

- **Before M8:** Aram's choices on all four Q-19 areas, including the salary cost basis and whether closed periods can accept advance applications. If he chooses no allocation initially, the eventual allocation policy still needs an answer before that capability; do not present the full Q-19 as resolved by a partial answer. M7 prerequisite and a separately authorized implementation slice also remain necessary.
- **Before a slice that needs them:** Q-25 salary permissions and field visibility, exact correction authority, period eligibility and dates, payment/excess and advance-return workflows, allocation eligibility and rounding, and concurrency/retry acceptance. No permission is proposed or granted here. Q-06 remains open for conversion; do not infer cross-currency treatment.
- **Can wait beyond the first bounded manual slice:** automatic time-based allocation, allocation templates, schedules, statutory payroll, advanced reporting, real return handling and generalized period locks. Deferral does not approve any of them.

The owner chose 1(a), not the recommended 1(b); the net-salary job-cost basis remains undecided. The preceding sequencing is preserved as the original proposal; the decision register and implementation plan describe the current scope.

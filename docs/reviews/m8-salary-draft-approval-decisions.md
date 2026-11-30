# M8 / Q-25 — salary drafts and approval: owner decision packet

**Owner decision:** Aram approved choices 1, 2, 4 and 5 and amended choice 3: an authorized preparer may approve a draft for another employee, never their own salary; approval is blocked when the approver's employee identity cannot be verified. The authoritative policies are A-FIN-79 through A-FIN-83 in the [register](../spec/03_DECISION_REGISTER.md). The proposal below is historical: in particular, its recommendation to permit approval of one's own salary was **not approved**. This is documentation only, not a permission grant or implementation authorization. Q-25 remains open for individual assignments and other grants; Q-19 remains open for future job-allocation policy.

Sources: [decision register](../spec/03_DECISION_REGISTER.md) A-FIN-14, A-FIN-16, A-FIN-75–78, A-ACC-04, A-ACC-07–08 and questions Q-19/Q-25; [M8 plan](../spec/04_IMPLEMENTATION_PLAN.md#m8--manual-salary-periods); and the [earlier owner decision packet](m8-salary-period-decisions.md). The register is the home of approved rules; recommendations below are not new rules.

## Context when the proposal was written

- A-FIN-16 defines manual salary components and approval as an obligation; A-FIN-08 distinguishes drafts from posted balances. A-FIN-14 keeps employee money categories separate. Neither assigns salary viewers, preparers or approvers.
- A-FIN-75 defers allocation of salary cost to jobs. A-FIN-76–78 decide advance application, administrative close and post-close corrections; none authorizes those workflows in this checkpoint.
- A-ACC-04, A-ACC-07 and A-ACC-08 constrain identity and authorization, including backend enforcement. Q-25 does not specify salary grants or which employees may be accessed. The architecture proposal's `finance.view_employee_money` sensitivity does not itself resolve Q-25 or establish that this grant alone authorizes a salary action.

## The proposed smallest checkpoint

For synthetic testing only, propose recording one employee's manual salary draft for one period, editing it while a draft, reading the draft and approved record, and approving the exact draft once as a salary obligation. Approval is not payment and creates no account movement. No bulk operation is proposed. A missed or mistaken approved salary cannot be edited or corrected in this checkpoint: stop and seek a separately authorized correction workflow before relying on it operationally. Record actor and approval time; concurrent edits and retries must not produce duplicate obligations or approve different content from what was reviewed.

**Outside this checkpoint:** salary payment, issuing or applying advances, closing periods, corrections, job-cost allocation, statutory payroll calculation or filings. Job-based pay as a manually supplied salary component under A-FIN-16 is not allocation of salary cost to a job. M7 expense advances and reimbursements remain separate and are not settled or netted here. No operational use is authorized.

## Decisions originally presented to Aram

The proposed capabilities below are conceptual, not permission codes, assignments or named employees. A person may hold more than one capability only if Aram chooses that combination.

### 1. Who can see salary details?

**Alternatives:** (a) only users explicitly authorized for salary details; (b) everyone with existing employee-money visibility; (c) each employee sees their own salary, with wider access for payroll staff. Option (b) may reveal salaries to staff whose existing access serves M7; option (c) needs reliable identity linkage and a self-service policy.

**Recommend (a):** explicit salary-detail visibility, independently controlled from M7 and account visibility. Viewers see the employee, period, status, salary components, manual deductions, net and approval facts for records in their authorized scope, both draft and approved. Without salary-detail access, responses and discovery, including lists, search, errors, replay/recovery, reports and exports, must not disclose salary facts or existence. Account visibility alone does not disclose salary; salary visibility alone does not disclose accounts or other employee-money categories.

**Approval would authorize:** this visibility boundary for the checkpoint and the detailed salary facts above. It would not assign a person, reuse an existing grant by assumption, or authorize exports as a feature.

### 2. Who may prepare and edit a draft?

**Alternatives:** (a) explicitly authorized preparers, separate from approvers; (b) only approvers may prepare; (c) employees prepare their own, then payroll reviews.

**Recommend (a):** explicit preparation authority **plus salary-detail visibility** for the employee in scope. An authorized preparer creates and edits the employee's draft components and reviews the calculated net before approval; they cannot approve merely by preparing. A viewer alone cannot edit. An approved record is no longer a draft and cannot be edited by the preparer in this checkpoint.

**Approval would authorize:** a separate preparation capability and its dependency on salary visibility, not a grant to any user, an employee self-service feature or the ability to change an approved obligation.

### 3. Who may approve, and may a preparer approve their own draft?

**Alternatives:** (a) a distinct explicitly authorized approver may approve even a draft they prepared; (b) require a different person from the preparer; (c) only a specifically defined executive may approve. Option (b) provides separation but requires at least two available authorized people; a job title alone does not settle (c).

**Recommend (a), with an explicit risk choice:** require salary-detail visibility and a separate approval capability, but allow the same authorized person to prepare and approve the same draft. This includes a draft for the approver's own employee record if it is otherwise in scope: no identity-based exception is assumed. This is the smallest workable path for a small team, but lacks independent review and permits self-approval of one's own salary. Aram may instead require a different approver, prohibit approval of one's own salary, or both; either needs an explicit rule for identifying the relevant person and for unlinked user/employee records (A-ACC-04).

**Approval would authorize:** approval of a reviewed draft once, by an explicitly authorized approver with visibility, including the stated same-person cases. It would **not** designate the Director or any existing grant as the approver, authorize payment, or decide who gets the capability. If Aram rejects self-approval, the exact restriction and unlinked-identity fallback must be decided before implementation.

### 4. Does access cover one employee or all employees?

**Alternatives:** (a) installation-wide salary scope for specifically authorized users; (b) per-employee assignments for each capability; (c) self-only plus an all-employee payroll scope. Per-employee access is more restrictive but requires assignment management and careful enforcement across every read and action.

**Recommend (a) for this initial checkpoint:** a person explicitly given a salary capability can use it for **all employees** in the eligible population; the action capabilities still require salary visibility. No per-employee or self-only scope is implied. Merely being an employee, an account holder, a Director or an M7 operator does not constitute this choice or assign it.

**Approval would authorize:** the all-employee scope for the explicitly authorized capability holders and no narrower scope mechanism. It would not grant every user access or decide which people receive access. If Aram needs per-employee access, that scope and its administration must be specified before implementing it.

### 5. Which period and approval workflow are safe enough for the first checkpoint?

**Alternatives:** (a) one employee and one calendar month per draft/obligation; (b) arbitrary start/end dates, including overlapping periods; (c) one company-wide batch period. Arbitrary periods need overlap and boundary rules; a batch needs partial approval and failure semantics.

**Recommend (a), subject to Aram's confirmation:** the preparer selects one active employee and an explicit calendar month; allow past or current months, not future months. One employee-month can have at most one draft or approved salary record; a different employee in the same month is separate. Deleting a draft, future months, inactive employee handling and importing historic obligations need later decisions. Manual AMD components follow A-FIN-16; use positive whole-AMD net amounts for this initial checkpoint, with no automatic statutory deductions. On approval, the approver reviews employee, month, components and net; if the draft changed since review, approval fails without writing and requires a fresh review. Approval creates one obligation for that employee-month, seals the approved inputs and records actor/time. A repeated approval/retry must not create another obligation. An approved record cannot be edited in this slice; a mistake stops for separately authorized correction.

**Approval would authorize:** this calendar-month identity, eligibility, positive-net and approval boundary **as policy for the proposed synthetic checkpoint**. It would not decide future months, zero or negative net, payroll schedules, deletion, multiple salary runs, correction authority, or general close policy. A-FIN-77's later administrative close is separate from this approval.

## Original example under the recommendations

Assume the selected employee is active, the selected month is eligible, and the entered components yield **300,000 AMD net** under A-FIN-16. The people below have the stated capabilities and all-employee scope; none represents an actual grant. The approval rows reflect Aram's amendment, not the rejected self-salary recommendation above.

| Proposed capability | Before approval | After approval |
|---|---|---|
| Salary viewer only | Sees the employee, month, draft components and 300,000 AMD net; cannot edit or approve. | Sees approved components, 300,000 AMD obligation and approval facts; cannot change it. |
| Preparer + viewer, without approval | Creates or edits the draft and sees 300,000 AMD; cannot approve. | Sees the approved record and obligation; cannot edit it. |
| Approver + viewer, without preparation | Sees and reviews the draft and 300,000 AMD; may approve it once only for another employee and only if their own employee identity is verified. Cannot edit without preparation authority. | Sees the approved record; cannot edit or approve a second time. |
| Preparer + approver + viewer | May prepare and approve the same draft for another employee if their own employee identity is verified; cannot approve their own salary. | Sees the approved record; no further edit or second obligation. |
| No salary visibility | No salary details or existence disclosed; cannot prepare or approve. | Same; neither approval nor another finance or employee grant adds visibility. |

Before approval, 300,000 AMD is a draft calculation, not a posted salary obligation. After approval it is a 300,000 AMD obligation for that employee and month; no payment, advance, other employee-money balance or account movement is created by this example. These are not claims about what the existing application currently does.

## Original proposed sequencing

- **Blocking this proposed checkpoint:** Aram's decisions 1–5, especially scope, same-person/self-salary approval, the period identity and eligibility, and how approval freezes an exact draft. An implementation must also have a separately authorized slice and meet the M8 plan's M7 prerequisite; approval of this packet alone is a policy decision, not permission to build.
- **Can wait outside this checkpoint:** named employee assignments, narrower employee scopes if not chosen, future/irregular periods, zero or negative net, multiple runs, draft deletion, corrections, payment, advances, close, job costing, statutory calculations and reports/exports as product features. Named assignments must be decided **before real users receive access**, not inferred from titles. Security on any existing read, report or export still follows A-ACC-08.

The decision has now been recorded with the amendment above. The register and implementation plan govern current scope; a separately authorized implementation must specify how employee identity is verified and fails closed.

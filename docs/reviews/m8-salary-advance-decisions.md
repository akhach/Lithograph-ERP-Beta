# M8 / Q-25 — salary advance: owner decision packet

**Owner decision:** Aram approved choices 1–4 as written at `87b6b08`, for synthetic testing only. The authoritative policies are A-FIN-88 through A-FIN-91 in the [decision register](../spec/03_DECISION_REGISTER.md); A-FIN-76 remains unchanged. The recommendations below are retained as the historical packet. Salary-advance implementation needs separate authorization. Corrections and real returns remain deferred; no UI, permission grants, migrations, database operations or operational use are authorized. Q-25 remains open for individual assignments and remaining grants.

Sources: [decision register](../spec/03_DECISION_REGISTER.md), especially A-FIN-03, 07–08, 14, 16, 75–87 and Q-19/Q-25; [M8 plan](../spec/04_IMPLEMENTATION_PLAN.md#m8--manual-salary-periods); [Finance §§27–27.1](../spec/modules/finance.md#27-manual-salary-draft-and-approval); [blueprint employee balances](../beta-blueprint/03_FINANCIAL_RULES.md#employee-balances) and [scenario E](../beta-blueprint/05_IMPLEMENTATION_AND_ACCEPTANCE.md#scenario-pack). The register is the authoritative home for approved rules.

## Context when the packet was prepared

- A-FIN-14 separates salary due, unapplied salary advances, expense advances and approved reimbursements; they are not automatically netted. A-FIN-76 already decides explicit application to a selected eligible approved period for the same employee, capped by both the advance available and the period's unpaid salary. It allows partial application, with no second payment. It is **not** an open choice here; automatic netting is not proposed.
- A-FIN-16 distinguishes approval, payment and advance application; A-FIN-03 and A-FIN-08 distinguish money, obligations and corrections. A-FIN-77–78 address close and post-close correction principles, not a complete advance workflow or authority. A-FIN-79–87 govern the specified salary draft, approval and payment policies, not advance action grants. M7 expense-advance and reimbursement grants do not confer salary-advance authority.
- Salary draft/approval and salary-payment workflows exist for synthetic testing. **Salary-advance issue, application and return workflows are not implemented.** The example below describes a proposed future recording, not an available feature.
- Q-25 still requires advance-specific authority and visibility choices. Q-19 remains open for future salary job allocation; this packet does not decide it.

## One example: issued money versus application

A company has already handed an employee **100,000 AMD** from its cash account as a salary advance. The company later approves **300,000 AMD** net salary for an eligible period for that same employee. Assume no other salary payments or balances.

| Event | Account movement | Unapplied salary advance | Approved period salary due |
|---|---:|---:|---:|
| Record the already-paid advance | One outgoing 100,000 AMD | 100,000 AMD | No approved salary yet |
| Approve salary | None | 100,000 AMD | 300,000 AMD |
| Authorized person explicitly applies that advance to that period | **None** | **0 AMD** | **200,000 AMD** |

The first event records money already handed over; it does not send money. Approval does not silently apply the advance. The explicit application uses 100,000 AMD, within both available balances, and does not create a second movement or another salary cost. The approved salary basis remains 300,000 AMD. Expense advances and reimbursements are not involved. The example adapts blueprint scenario E without its separate arrears or later salary payment.

## Proposed checkpoint

For synthetic testing only, record one already-made salary advance for one eligible active employee, as one positive whole-AMD outgoing movement from one existing AMD account on an explicit business date. Separately, explicitly apply a positive whole-AMD amount from one recorded advance to one eligible approved period of that employee. Partial application is permitted under A-FIN-76. Neither action initiates money movement outside the system. The same authorized person may perform both actions for another employee if they independently hold both capabilities; no separate approver, payer or recorder is required between those actions.

The implementation, if separately authorized, must enforce the existing financial safeguards, including dated funding checks, atomic recording, current authorization, concurrency and idempotent retry/recovery. At commit, recheck both remaining balances so competing applications or salary payments cannot oversettle. An invalid or over-cap application is rejected in full without an application or movement. Record the actor and time of each action. These are checkpoint boundaries for review, not permission to build.

## Owner choices as presented — approved as written

### 1. Who may record an advance already paid?

**Alternatives:** (a) a separately authorized, delegable advance recorder with salary and account visibility; (b) salary-payment recorders or M7 expense-advance recorders automatically; (c) a Director-only action. Option (b) imports authority for a different purpose; option (c) limits delegation and availability.

**Recommend (a).** Require explicit salary-advance recording authority, salary-detail visibility and account visibility. Scope the capability to all otherwise eligible employees, subject to choice 3. Recording documents a payment already made; it neither approves salary nor initiates a payment. Check current access on the action, replay and recovery. No existing salary-payment, approval, account-view, M7 or Director status alone supplies this authority.

**Approval would authorize:** this distinct delegable policy and its visibility and scope prerequisites for synthetic recording, not assignment to a person or role, actual payment initiation or implementation.

### 2. Who may apply an issued advance?

**Alternatives:** (a) a separately authorized, delegable advance applicator with salary visibility; (b) automatically allow advance recorders or salary approvers; (c) require account visibility as well. Option (b) conflates distinct actions; option (c) exposes account information to an applicator who need not move money.

**Recommend (a).** Require explicit salary-advance application authority and salary-detail visibility, but not account visibility. Scope it to all otherwise eligible employees, subject to choice 3. The applicator may select an issued advance and an eligible approved period for the same employee and review the amounts and remaining balances, but sees no account facts without account visibility. Check current access on action, replay and recovery. Neither recording nor salary payment, salary approval, M7 authority or Director status alone supplies application authority.

**Approval would authorize:** a separate delegable application policy with salary visibility and the stated scope, not a grant, automatic application, an account movement or implementation.

### 3. May someone act on their own advance, and what if identity is unverifiable?

**Alternatives:** (a) prohibit both self-recording and self-application and fail closed for unverifiable identity; (b) allow either with the relevant capability; (c) prohibit self-recording but allow self-application. Option (a) needs another authorized person but prevents a subject from recording or consuming their own advance.

**Recommend (a).** For each action independently, require the acting user to have a verified active employee identity different from the subject employee. An unlinked, inactive or otherwise unverifiable actor cannot perform, replay or recover that action. This is a new proposed boundary, not an inference that the existing salary-payment or approval identity policies automatically govern advances. It does not require the recorder and applicator to be different people.

**Approval would authorize:** the non-self and fail-closed identity policy for both actions and their replay/recovery; not a named-user assignment or a general separation-of-duties policy.

### 4. What can viewers see?

**Alternatives:** (a) separate salary and account projections, combining them only when both views are held; (b) show the advance purpose and employee to every account viewer; (c) show funding account details to every salary viewer. The latter choices widen sensitive access.

**Recommend (a):**

| Access | May see in this checkpoint | Not disclosed by that access alone |
|---|---|---|
| Salary-only viewer | Permitted salary facts; advance amount and date, unapplied balance, explicit application amount and period, and resulting salary due. | Account identity, name, balance or history; authority to record or apply. |
| Account-only viewer | Normal account history and balance, including the outgoing amount and date under a generic **Outgoing payment** label. | Salary-advance purpose or existence, employee, period, application or salary due. |
| Both views | Both sets of facts; an authorized recorder or applicator also sees the relevant action receipt. | Authority to act without the separate capability and identity checks. |

Apply the boundary to raw fields, discovery, filters, errors, receipts, replay, recovery, and any existing reports or exports; without salary visibility do not reveal salary or advance existence. This proposes no new reporting or export feature.

**Approval would authorize:** these advance-specific projections and combined-view boundary, not viewer assignments, a new feature for reports or exports, or additional action authority.

## What can wait

- An unused amount remains unapplied under A-FIN-76. If it exceeds a selected period's due, only an explicitly chosen amount within both caps may be applied; the remainder stays separate. No automatic allocation to another period or conversion to another employee balance. Disposition of the remainder is not decided here.
- A real return of money is distinct from a recording correction. Its purpose, authority, account movement and treatment need a later owner decision; this checkpoint has no return workflow. Do not infer one from the M7 expense-advance example.
- Mistaken issue or application records cannot be corrected in this checkpoint. Stop and seek a separately decided correction workflow; A-FIN-08 and A-FIN-78 constrain it but do not specify the full workflow or who may use it. Do not invent an actual return to correct a record.
- An actual salary payment exceeding eligible salary due remains subject to A-FIN-87; no automatic conversion into an advance is proposed. Purpose and handling of actual excess money, returns and other dispositions remain for later decisions.
- Named user assignments, inactive subjects, non-AMD or fractional amounts, multiple advances/periods in one action, bulk workflows, broader reporting, close authority, job allocation and operational rollout are outside this checkpoint. Any needed implementation details and tests require separate authorization; no subsequent implementation is authorized by this packet.

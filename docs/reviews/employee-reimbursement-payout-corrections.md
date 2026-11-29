# Correcting a recorded employee reimbursement payout

Status: **PROPOSAL — NOT APPROVED**. Prepared for owner review (Aram). Documentation only. No approved rule ID is assigned. No code, migration, new permission, M8 work, or operational-use declaration (A-FIN-28).

## Approved rules this packet builds on

These rules already apply. This packet does not restate them as new rules and does not change them:

- A posted correction keeps the original and links a reversal or replacement, with a reason. The correction does not start a real movement of money that has not already happened. Drafts do not affect posted balances (A-FIN-08).
- Server-side retry protection and idempotent recovery check identical payload and key on command and recovery (A-FIN-07).
- Employee personal contribution confirmation approves one linked reimbursement for that amount. The purchase cost and supplier payable remain settled; no company money moves at confirmation (A-FIN-63 through A-FIN-65).
- `finance.record_reimbursement_payouts` records money already paid back against one approved reimbursement. It is delegable and initially granted to the Director role only. Posting, replay, and recovery require that grant, `finance.view_accounts`, and `finance.view_employee_money`. No Director membership, purchase read, or confirmation authority is required or conferred (A-FIN-66).
- A payout settles one selected approved reimbursement in positive whole AMD from one existing AMD cash or bank account on an explicit business date, up to its current unpaid remainder. Partial payouts are allowed. The approval determines the employee. No aggregate netting, second cost, supplier application, advance, or salary entry (A-FIN-67).
- Separate employee and account visibility: the recorder selects an approved reimbursement without purchase details; employee-money reads show approved, paid, and unpaid figures without account details; account-only history shows a generic outgoing movement (“Outgoing payment”) without employee or reimbursement details (A-FIN-68).
- Synthetic testing only: a mistaken reimbursement payout cannot be edited, voided, reversed, or reassigned without a separate decision; neither salary nor a supplier payment is a workaround (A-FIN-69).
- Existing correction precedents: supplier payment correction (A-FIN-30 through A-FIN-35) and customer refund payout correction (A-FIN-54 through A-FIN-57) establish the append-only void/replacement model, Director authorization, unchecked confirmation sentence, tip chaining, and non-economic offset rules for recording mistakes.

## Distinguishing a recording mistake from real money later returned by an employee

A recording mistake and real money later returned by an employee are fundamentally different events. They must not receive the same treatment:

1. **A recording mistake (bookkeeping error):**
   - The money did not move in the physical world as entered. Staff recorded an outgoing movement that never occurred, recorded an amount different from what was actually handed to or received by the employee, or recorded the payout against the wrong company cash or bank account.
   - For example: staff physically handed 4,000 AMD in cash to the employee, but typed 6,000 AMD into the system. The 2,000 AMD difference never left the company till.
   - No money moves in the real world to fix this. The system simply needs to correct its books so that recorded history reflects physical reality.
   - Under A-FIN-08, a correction appends an offset and replacement; it does not start a real movement of money. A payout correction aligns the ledger with what actually happened at the time of the transaction.

2. **Real money later returned by an employee (economic cash return):**
   - The employee actually received the recorded payout (for example, 6,000 AMD was physically paid out and left Desk cash on day 1).
   - At a later date (for example, day 10), the employee brings back 2,000 AMD in real physical cash to the company (for instance, because an item on the purchase was returned or an overpayment was detected).
   - This is a genuine, new incoming cash movement.
   - Treating real money returned as a payout correction (void or replacement) would be a falsification of history: it would retroactively assert that 6,000 AMD never left the company till and that only 4,000 AMD was paid on day 1, erasing the original valid payout and concealing the subsequent incoming cash.
   - Furthermore, as established for customer refund returns in `docs/reviews/customer-returned-refund-money.md`, an incoming return cannot be assumed to automatically increase the reimbursement due or create reusable employee credit without an explicit owner decision. (In M7 Example 1, cash returned by an employee is an expense-advance return under A-FIN-58..62, but that applies solely to returning unspent company advance cash before a purchase, not to reimbursement payouts).
   - Therefore, real money returned by an employee is not a recording mistake and must never be recorded through a payout correction.

## Concrete example: recording 6,000 AMD when 4,000 AMD was paid

### Baseline scenario

- A purchase of 60,000 AMD was recorded.
- An expense advance of 50,000 AMD had been issued from Desk cash and applied to the purchase.
- The remaining 10,000 AMD was paid personally by employee Nareh Buyer to the supplier.
- An active Director confirmed Nareh's personal payment (Finance §24, A-FIN-63..65), approving one linked reimbursement of 10,000 AMD. Purchase cost is 60,000 AMD; supplier payable remainder is 0 AMD.
- Desk cash holds 30,000 AMD.
- Employee Nareh Buyer is owed 10,000 AMD on the approved reimbursement.

### The event and the recording mistake

- On 2026-11-28, staff physically hand 4,000 AMD in cash to Nareh Buyer.
- When recording the payout via `POST /api/finance/reimbursement-payouts`, staff mistakenly enter an amount of 6,000 AMD from Desk cash.
- The command commits successfully.

### What the account and reimbursement currently say (erroneous system state)

| Dimension | Erroneous system state | Physical / economic reality | Discrepancy |
|---|---:|---:|---:|
| Desk cash balance | 24,000 AMD | 26,000 AMD | Understated by 2,000 AMD |
| Account outgoing movement | 1 movement of 6,000 AMD | 4,000 AMD cash disbursed | Overstated by 2,000 AMD |
| Reimbursement approved | 10,000 AMD | 10,000 AMD | Match |
| Reimbursement paid | 6,000 AMD | 4,000 AMD | Overstated by 2,000 AMD |
| Reimbursement remaining due | 4,000 AMD | 6,000 AMD | Understated by 2,000 AMD |
| Employee total due | 4,000 AMD | 6,000 AMD | Understated by 2,000 AMD |

- The system asserts that Desk cash dropped from 30,000 AMD to 24,000 AMD. In reality, the till has 26,000 AMD.
- The system asserts that the company owes Nareh Buyer only 4,000 AMD. In reality, the company still owes Nareh Buyer 6,000 AMD.
- If staff try to pay the genuine remaining 6,000 AMD later, the server will reject it because the recorded remaining due is only 4,000 AMD (A-FIN-67).

### What they should say after correction

| Dimension | Before correction | After proposed replacement (4,000 AMD) | After proposed void (if 0 AMD left) |
|---|---:|---:|---:|
| Approved amount | 10,000 AMD | 10,000 AMD | 10,000 AMD |
| Effective paid | 6,000 AMD | 4,000 AMD | 0 AMD |
| Effective remaining due | 4,000 AMD | 6,000 AMD | 10,000 AMD |
| Desk cash balance | 24,000 AMD | 26,000 AMD | 30,000 AMD |
| Economic outgoing on cash | 6,000 AMD | 4,000 AMD | 0 AMD |
| Purchase cost | 60,000 AMD | 60,000 AMD | 60,000 AMD |
| Supplier payable | 0 AMD | 0 AMD | 0 AMD |

### What history must remain visible

Under A-FIN-08, A-FIN-30..35, and A-FIN-54..57, history is append-only and fully auditable:

1. **Original payout row and movement remain sealed:**
   - The original 6,000 AMD payout record and its outgoing movement row are never deleted, overwritten, or mutated.
   - Replaying the original payout request key returns the original 6,000 AMD payout receipt and does not recreate a voided/replaced payment.
2. **Offset leg (audit only):**
   - The correction stores an offset leg reversing the original 6,000 AMD outgoing movement on Desk cash with the original business date (2026-11-28).
   - This offset is strictly an audit trail entry; it is not an economic incoming movement and does not appear as a cash receipt or customer deposit.
3. **Replacement leg (economic entry):**
   - A replacement outgoing movement of 4,000 AMD on Desk cash with explicit business date 2026-11-28 is appended.
   - Effective account history reflects one economic outgoing of 4,000 AMD, leaving Desk cash balance at 26,000 AMD.
4. **Correction record and audit metadata:**
   - The correction record stores the link between the original payout and replacement leg, the acting user, the timestamp, a mandatory reason (1–500 characters), and the stored unchecked confirmation: *"This corrects a recording mistake. It does not mean the money moved again."*
5. **Effective reimbursement figures:**
   - Outstanding reimbursement reads, employee total due reads, and payout selection lists compute figures using the effective total: approved 10,000 AMD, effective paid 4,000 AMD, remaining due 6,000 AMD.

## Comparison of approaches

### Approach 1: Defer reimbursement payout corrections (status quo)

Keep A-FIN-69 strictly in place for the beta: mistaken reimbursement payouts cannot be edited, voided, reversed, or reassigned.

- **Pros:**
  - Zero new backend endpoints, zero schema additions, zero test maintenance for corrections during the current phase.
  - Keeps M7 scope strictly limited to payout recording and UI.
- **Cons:**
  - Leaves any human typing mistake permanently unfixable in the system.
  - If staff enter 6,000 AMD instead of 4,000 AMD, the company cannot pay the remaining 2,000 AMD through the system without hacking data.
  - Tempts users toward unauthorized workarounds (e.g. attempting payroll adjustments, fake supplier payments, or manual ledger edits), which A-FIN-69 explicitly prohibits.
  - Prevents declaring operational readiness (A-FIN-28), exactly as occurred in M5a prior to A-FIN-30..35.

### Approach 2: Narrowly scoped correction workflow (recommended proposal)

Introduce an append-only correction workflow modeled directly on the proven M5a supplier payment corrections (A-FIN-30..35) and M6 customer refund payout corrections (A-FIN-54..57).

- **Scope:**
  - Corrects only the current tip of an existing reimbursement payout chain.
  - Actions: **void** (if payout never occurred) or **replace** (replace account, positive whole AMD amount up to remaining entitlement when current tip is removed, and explicit business date).
  - Target stays: cannot retarget to another reimbursement, another employee, or a supplier.
  - Preserves immutable history: original payout row, offset leg, replacement leg, reason, and confirmation.
  - Server-side historical balance validation: replacement cannot drive the account balance below zero on the replacement date or any subsequent posting.
- **Pros:**
  - Provides a safe, auditable, and mathematically coherent mechanism to correct bookkeeping errors without touching physical money.
  - Adheres strictly to A-FIN-08 append-only ledger principles.
  - Establishes consistency across the entire ERP finance module (supplier payments, supplier refunds, customer refunds, and employee reimbursements share identical correction mechanics).
- **Cons:**
  - Requires dedicated backend command, migration for correction entity/legs, validation triggers, and integration tests.

### Recommendation

**Recommend Approach 2 (narrowly scoped correction)** as a proposal for owner review. The correction design should be approved in principle before operational use, maintaining architectural consistency with A-FIN-30..35 and A-FIN-54..57.

## Who could authorize and record a correction

### Comparison with existing permissions

1. **Regular payout recording (A-FIN-66):**
   - Requires `finance.record_reimbursement_payouts`, `finance.view_accounts`, and `finance.view_employee_money`.
   - Delegable; does not require Director role.
   - Holder records routine payouts already made.
2. **Correction authority (Proposed):**
   - Must require an **active Director**, plus `finance.view_accounts` and `finance.view_employee_money`.
   - Rechecked on command execution, idempotency replay, and recovery.
   - The regular recording grant `finance.record_reimbursement_payouts` is **neither sufficient nor required** (mirroring A-FIN-30 for supplier payments and A-FIN-54 for customer refunds).
   - Purchase-read eligibility (`costs.view_actual` or `purchasing.record_purchases`) and confirmation authority (`finance.confirm_personal_contributions`) are **not required**, because a payout correction modifies company cash and reimbursement entitlement, not purchase costs or supplier payables.

### Rationale

A payout correction alters effective company cash balances and reopens or adjusts employee debts. Routine staff who hold delegated payout recording authority must not possess unilateral power to alter or void committed financial disbursements. Requiring an active Director alongside account and employee-money visibility ensures appropriate segregation of duties while maintaining strict audit oversight.

## What owner approval would permit and what it would NOT permit

### What owner approval WOULD permit:

1. **Adopting the proposed correction rules (Proposals P1–P5 below)** for synthetic testing.
2. **Implementing the backend command and schema:**
   - A dedicated endpoint (e.g. `POST /api/finance/reimbursement-payout-corrections` and recovery).
   - Database tables/rows for payout corrections, linking target payout/correction tips, storing offset and replacement legs.
   - Updating effective paid and remaining calculations in `finance.reimbursements` reads, employee total due queries, and payout validation caps.
3. **Enforcing Director-only correction authority** requiring active Director status, `finance.view_accounts`, and `finance.view_employee_money`.
4. **Enforcing strict validation:**
   - Cap check: replacement amount cannot exceed `approved - (effective_paid - current_tip_amount)`.
   - Balance check: replacement cannot breach historical account balance.
   - Mandating 1–500 char reason and unchecked confirmation statement.

### What owner approval would NOT permit:

1. **Does NOT permit treating real money returned by an employee as a payout correction.** Any money physically returned by an employee remains unsupported and cannot be entered via void or replacement.
2. **Does NOT permit retargeting:** cannot change the target reimbursement, employee, purchase, or currency.
3. **Does NOT permit delegated staff or non-Directors to correct payouts.**
4. **Does NOT permit altering the confirmed purchase or personal contribution:** purchase cost, supplier payable, and approved reimbursement amount remain sealed.
5. **Does NOT declare the ERP ready for operational use (A-FIN-28).**
6. **Does NOT authorize M8 (payroll), employee salary, or employee-held client cash (Q-17).**
7. **Does NOT approve UI implementation:** any correction UI would remain a separate future slice.

## Decision table for owner review

These rows are **proposals only**, NOT approved rules. Reply with the proposal IDs to approve, modify, or reject.

| ID | Choice | Proposal | Status |
|---|---|---|---|
| **P1** | **Who may correct** | An active Director, plus `finance.view_accounts` and `finance.view_employee_money`, rechecked on command, replay, and recovery. `finance.record_reimbursement_payouts` is neither sufficient nor required. No new permission is added. | **PROPOSAL — NOT APPROVED** |
| **P2** | **What may change** | Void the current payout tip, or replace its account, amount, and business date on the same approved reimbursement. The employee, reimbursement reference, approved amount, and currency (AMD) stay. The replacement amount is a positive whole AMD amount up to the remaining entitlement with the current tip excluded. | **PROPOSAL — NOT APPROVED** |
| **P3** | **Dates and economic order** | Offset leg uses target payout's business date and is not an economic entry. Replacement date is entered explicitly, not defaulted, not in the future, and not before account opening. Economic order follows business date and sequence. Historical balance checks prevent negative account balances. | **PROPOSAL — NOT APPROVED** |
| **P4** | **Reason and confirmation** | Reason is 1 to 500 characters. Confirmation starts unchecked: *"This corrects a recording mistake. It does not mean the money moved again."* Stored with acting user and timestamp. Missing/false confirmation is rejected. | **PROPOSAL — NOT APPROVED** |
| **P5** | **One tip and chaining** | Only the current tip can be corrected, and only once. A void ends the chain. A replacement can be corrected while it remains the tip. Replaying the original payout request key returns the original payout receipt and does not recreate a voided/replaced payment. | **PROPOSAL — NOT APPROVED** |
| **P6** | **Real money returned by employee** | Real money physically returned by an employee is not a recording mistake and is not handled by this command. Treatment of returned reimbursement money is deferred. | **PROPOSAL — NOT APPROVED** |

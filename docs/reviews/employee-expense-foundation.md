# Employee expense advances and reimbursements

Status: **example 1 and example 2 through confirmation approved for synthetic testing** — 28 November 2026. Example 1 is A-FIN-58 through A-FIN-62. Example 2 through confirmation is A-FIN-63 through A-FIN-65. Confirmation and reimbursement approval are one act. The purchase details screen uses that command. Paying the reimbursement stays **NOT APPROVED**. There is no correction workflow, so both checkpoints are synthetic only. They do not make the ERP ready for operational use (A-FIN-28). Q-17 stays open. M8 is not included. Q-10 is not resolved.

## Approved rules this packet uses

These rules already apply. This packet does not restate them and does not change them.

- An employee can exist without a login, and a login without an employee. Deactivating one does not deactivate the other. Salary data is not part of the employee record (F5).
- A purchase and its supplier payable are recorded together. Paid now is optional and, when used, pays from one company AMD account in that same command. Leaving payment off records no payment. Record purchase does not record an expense advance (A-PUR-07, A-PUR-09, A-PUR-24).
- Paying an existing purchase settles the payable and does not add a second cost. An employee-funded purchase may settle an existing expense advance. A confirmed personal excess creates a reimbursement obligation. A supplier advance is applied with no new bank movement (A-PUR-08, A-FIN-13).
- Cash & Bank keeps Transactions, Accounts, and Employees. Salary preparation, advance settlement, and balance checking are actions in the shared panel, not separate pages (A-FIN-01).
- Actual cost is not money paid. A payment settles a payable and does not create cost again (A-FIN-03, A-FIN-13).
- Employee money is four balances, never netted automatically: salary due by period, unapplied salary advances, outstanding expense advances, and approved reimbursements due (A-FIN-14).
- An expense advance is settled against purchases. A personal contribution is recorded explicitly. Returned cash is a new incoming movement. Approving an expense without cash is not an account transaction. Settlement may be partial: 50,000 AMD advanced and 45,000 AMD of purchases leaves 5,000 AMD held; returning 5,000 AMD closes it (A-FIN-15).
- One supplier payment uses one company AMD account. Paid now, a later direct payment, and an unreleased supplier-advance application all reduce the same payable remainder. An amount above that remainder is rejected (A-FIN-26, A-FIN-27, A-FIN-36, A-FIN-37).
- `finance.view_employee_money` is the visibility class for salaries, advances, and reimbursements. It does not reveal account balances (P-47). Q-25 does not yet assign the M7 action grants.

M5 is implemented for synthetic testing: one direct payment, Paid now, payment correction, a supplier advance and its application, and a supplier refund. None of those commands records money held by an employee.

## Out of this packet

Employee-held client cash stays Q-17. It is not a prerequisite and it does not block this packet. Salary preparation, salary advances, and salary payment stay M8 and wait on Q-19. The two examples keep salary due at 0 AMD and unapplied salary advances at 0 AMD. Nothing subtracts one employee balance from another.

Both examples start from the same labeled opening: the cash box holds 80,000 AMD. That opening is only so the cash column has a number. It is not a rule. No employee account exists in either example.

## Example 1 — company money, then a return of the unused part

The company gives an employee 50,000 AMD. The employee spends 45,000 AMD on one purchase and returns 5,000 AMD to the cash box.

| Step | Company cash | Held by the employee | Supplier payable | Remainder | Purchase cost | Reimbursement owed |
|---|---:|---:|---:|---:|---:|---:|
| Opening | 80,000 | 0 | — | — | — | 0 |
| Give 50,000 AMD | 30,000 | 50,000 | — | — | — | 0 |
| Record the 45,000 AMD purchase, Paid now off | 30,000 | 50,000 | 45,000 | 45,000 | 45,000 | 0 |
| Settle 45,000 AMD from the advance | 30,000 | 5,000 | 45,000 | 0 | 45,000 | 0 |
| Return 5,000 AMD to the cash box | 35,000 | 0 | 45,000 | 0 | 45,000 | 0 |

Company cash moves twice. Giving the advance is one outgoing movement: the 50,000 AMD leaves the cash box and becomes the outstanding expense advance. Returning the unused 5,000 AMD is one new incoming movement. The purchase does not move company cash.

The purchase cost is recorded once, when the purchase and its payable are created. Settling the advance applies 45,000 AMD of money the company already issued. It reduces the payable remainder and the amount still held. It does not post the cost again, and it does not post a second outgoing movement. This is the partial settlement in A-FIN-15: 50,000 AMD advanced, 45,000 AMD of purchases, 5,000 AMD still held until the return.

Salary due and unapplied salary advances stay 0 AMD on every row.

## Example 2 — the employee also pays 10,000 AMD personally

The company gives 50,000 AMD. The employee pays a supplier 60,000 AMD, of which 10,000 AMD is the employee’s own money. The four acts below are separate facts. This packet does not decide that the product must use four commands.

| Step | Company cash | Held by the employee | Supplier payable | Remainder | Purchase cost | Reimbursement owed |
|---|---:|---:|---:|---:|---:|---:|
| Opening | 80,000 | 0 | — | — | — | 0 |
| Give 50,000 AMD | 30,000 | 50,000 | — | — | — | 0 |
| Record the 60,000 AMD purchase, Paid now off | 30,000 | 50,000 | 60,000 | 60,000 | 60,000 | 0 |
| Settle 50,000 AMD from the advance | 30,000 | 0 | 60,000 | 10,000 | 60,000 | 0 |
| Confirm the 10,000 AMD personal contribution | 30,000 | 0 | 60,000 | 0 | 60,000 | See below |
| Approve the reimbursement | 30,000 | 0 | 60,000 | 0 | 60,000 | 10,000 |
| Pay the reimbursement | 20,000 | 0 | 60,000 | 0 | 60,000 | 0 |

Recording the purchase creates the 60,000 AMD cost and the 60,000 AMD payable once. No company cash moves, and the employee still holds 50,000 AMD.

Settling the advance applies the 50,000 AMD already issued. The remainder is 10,000 AMD. Company cash stays 30,000 AMD. There is no second company outgoing and no employee bank account.

Confirming the personal contribution records that the employee paid the supplier the remaining 10,000 AMD. That settles the payable. Company cash still does not move. The supplier is fully paid. A-PUR-08 already says a confirmed personal excess creates a reimbursement obligation, and A-FIN-14 names the balance “approved reimbursements due.” This packet originally left open whether confirmation itself is that approval. The example 2 checkpoint decides they are one act, so the 10,000 AMD is owed at confirmation (A-FIN-63). It is not owed twice, and the act is not an account transaction (A-FIN-15). A-FIN-59’s “no reimbursement” applies to applying an expense advance, not to this command. No approved rule conflicted with the one-act decision.

After approval, and before the reimbursement is paid, the supplier remainder is 0 AMD and the company owes the employee 10,000 AMD. Paying it is the only company cash movement in this example after the original advance: one outgoing of 10,000 AMD. The cost stays 60,000 AMD.

Salary due and unapplied salary advances stay 0 AMD on every row. The 10,000 AMD is not subtracted from salary due.

## The same supplier amount cannot be settled twice

Today the payable remainder is the payable face minus the effective direct applications minus the unreleased supplier-advance applications. Paid now and a later direct payment each write one application and one outgoing movement from a company account. Applying a supplier advance writes an application and no movement. Those writers take the payable lock, and an application above the remainder is rejected.

An employee settlement has to be another application in that same applied total, under that same lock. It is not a new account, and it is not a second company cash movement. The money already left the company when the advance was issued, or it is the employee’s own money when the contribution is personal.

After example 2 has settled 50,000 AMD from the advance, Paid now, a direct payment, or a supplier-advance application can cover at most the remaining 10,000 AMD. After the personal 10,000 AMD is also applied, each of those is rejected. If Paid now has already applied the whole 60,000 AMD, settling that same 60,000 AMD from the employee is rejected and the employee still holds the advance. The personal contribution cannot be recorded against an amount a company payment or a supplier advance has already settled.

What staff can do today is record the purchase with Paid now off, pay later from a company account, or apply a supplier advance. None of those reduces an amount held by an employee, because no expense advance exists. Using Paid now for the 45,000 AMD or the 60,000 AMD would take company cash again. That does not represent money the employee already holds or money the employee paid personally.

## Smallest first checkpoint

The smallest independently testable checkpoint is example 1 only.

One employee and one existing AMD cash account. Issue 50,000 AMD as one outgoing movement. Record one 45,000 AMD purchase with Paid now off, so the cost and the payable are created once. Settle 45,000 AMD from the outstanding advance: the payable remainder becomes 0 AMD, the employee still holds 5,000 AMD, and no account movement is written. Return 5,000 AMD as one incoming movement. The employee then holds 0 AMD. Salary due, unapplied salary advances, and approved reimbursements due stay 0 AMD and are not netted against the advance.

The settlement counts in the existing payable remainder. A competing Paid now, direct payment, or supplier-advance application cannot settle that same 45,000 AMD. Q-17 and M8 stay out.

This recommendation is **approved for synthetic testing** as A-FIN-58 through A-FIN-62. A mistaken entry still has no correction.

## What has to be chosen before that checkpoint

1. The first checkpoint is example 1 only, or example 2 is in the same checkpoint.
2. Employee settlement is an application on the existing payable remainder. It does not create an employee account and it does not post a second company movement.
3. Who may issue the advance, who may settle it against a purchase, and who may record the cash returned.
4. What a caller without `finance.view_employee_money` sees. Purchase cost and the payable already follow their own visibility. The amount held by the employee is employee money.

The personal contribution, and whether confirmation and approval are one act, are decided for example 2 through confirmation (A-FIN-63). These can still wait: paying a reimbursement, a correction of a mistaken advance or contribution, salary, and client cash held by an employee.

## Decision table

| Topic | Recommendation | Can wait | Status |
|---|---|---|---|
| First checkpoint | Example 1 only: issue 50,000 AMD, settle one 45,000 AMD purchase, return 5,000 AMD. | No, before the first implementation | **Approved** for synthetic testing (A-FIN-62). No correction. |
| Issue the advance | `finance.record_expense_advances` is delegable and catalog-synced to the Director role only. Active Director membership is not required for a user who holds the grant. Issue also requires account visibility and employee-money visibility. One outgoing movement. | No, for that checkpoint | **Approved** (A-FIN-58) |
| Settle against a purchase | `finance.apply_expense_advances` is a separate delegable permission, catalog-synced to the Director role only. It requires employee-money visibility and existing purchase-read eligibility. It does not require account visibility and does not grant the record permission. | No, for that checkpoint | **Approved** (A-FIN-59) |
| Receive returned cash | The same permission as issuing. One incoming movement to the named AMD account. | No, for that checkpoint | **Approved** (A-FIN-58) |
| What staff may see | Server responses keep the boundaries. An account-only reader sees the generic movement, amount, and date, without the employee. A purchase reader keeps the existing purchase figures, including the remainder, without the employee balance or the employee application. Employee-money visibility does not reveal account balances. | No, for that checkpoint | **Approved** (A-FIN-60). No staff screen in this checkpoint. |
| Confirm a personal contribution | Records the employee’s own money as an application against the remaining payable. No company cash movement. Confirmation and approval are one act (A-FIN-63). | No, for the example 2 checkpoint | **Approved** for synthetic testing (A-FIN-63). No correction. |
| Approve a reimbursement | The same act as confirmation. The approved reimbursement due is the confirmed amount, once. No account movement. Paying it is not this act. | No, for the example 2 checkpoint | **Approved** as the same act (A-FIN-63). Payment is not approved. |
| Pay a reimbursement | A separate authority from approval. One outgoing movement. The supplier payable does not change. | Yes | **NOT APPROVED** |
| Left open | Q-17 client cash, M8 salary, Q-19, and a correction of a mistaken advance or reimbursement. | Yes | **NOT APPROVED** |

# Financial workflows and consistency

## UI
Cash & Bank = Transactions / Accounts / Employees.
One adaptive transaction panel: action, party/work context, account, amount/date; reveal advanced notes, references, allocations/fees only when applicable.
Second reusable details/action panel for monthly salary, expense settlement, account edit and balance check.
Selecting accounts/employees reveals local history without a separate detail destination.
Contextual actions from orders, projects and purchases create the same transaction records, never copies.

## Distinct records
Maintain estimates, obligations, actual money movements, allocations and corrections separately.
Actual cost is not money paid. Customer receipts do not reduce recorded production costs.
Salary expense is not recreated each time salary is paid.
Internal transfers are not income/expense.
Opening balance is not revenue.

## Accounts and transactions
Currency-specific cash boxes/bank accounts. Explicit opening amount and date.
Cash/bank method follows account; no conflicting editable method.
Manual records describe money actually moved, not bank instructions.
Incoming, outgoing and transfer entries have party/purpose/date/account/amount/audit metadata.
Internal transfer has linked out/in legs saved atomically; fee separate. If transit needed, represent pending receipt explicitly, never falsely increase both accounts.
Use decimal amounts and defined currency precision, not floating-point arithmetic.
Proposed: prevent negative cash; bank overdraft policy OPEN.
Do not sum currencies without explicit conversion basis.
Double-click/retry protection and concurrent balance/remaining-amount checks must operate server-side.
Posted corrections preserve original entries and linked reversals/replacements with reasons. A correction does not initiate a real refund.
Drafts do not affect posted balances.

## Client payments
Unlimited partial payments; one obligation can receive both cash and bank payments over time. Each movement has its own account.
Standalone order owns its customer obligation. Project orders do not; project owns shared customer payments.
Payment may allocate across valid obligations of the same client, never over-allocate its amount.
Client advance not yet assigned to work remains explicitly unapplied.
Derived balance uses valid payments, applied advances, refunds and authorized sale adjustments. Price reductions/refund rules require explicit implementation decision, not a naive paid>=price check for every situation.
Cancellation preserves unpaid refund obligations even though production leaves active work.
Refund amount cannot exceed eligible approved amount/remaining refundable receipts. Partial refunds supported.
Employee collecting client cash settles client once; cash held by employee and later handed to cash box must be represented without another customer receipt. Detailed custody UI/account treatment is OPEN.

## Supplier payments
Purchase establishes cost/payable according to recorded amounts. Payments/advance applications settle purchase balances; never create cost again.
Deposit before purchase: supplier advance, later apply to purchase without another money movement.
No allocation over remaining eligible amount or across unrelated suppliers.
Supplier refunds are incoming actual movements linked to corresponding credit/advance context.
Unpaid suppliers do not block production completion merely because supplier payment is outstanding; customer completion rule is separate.

## Employee balances
Four separate categories:
1. Salary due by period.
2. Unapplied salary advances.
3. Outstanding expense advances.
4. Approved reimbursements due.
Never net these automatically.

Expense advance: company money given to buy materials/services. On purchase, settle against advance; personal contribution explicitly recorded. Unused returned cash is a new actual incoming movement. Expense approval without cash movement is not an account transaction.
Settlement can be partial. Example:50,000 advance,45,000 purchases,0 returned =>5,000 still held. Returning5,000 closes the advance and increases cash box.

Salary preparation: base salary + overtime(hours×rate) + job-based pay + bonuses − manually supplied deductions = net salary. Job pay additive by default; replacement arrangements explicit.
Advances applied reduce salary remaining, without moving money again.
Approve salary records obligation; payment records money.
Arrears remain attached to original periods. Default payment allocation oldest first, editable. Excess is not silently a future advance; explicit purpose/confirmation.
Example: net300,000 less prior salaryadvance100,000 =>200,000 due. Prior arrears50,000 =>total due250,000. New payment150,000 allocates50,000 old +100,000 current =>100,000 remains.
Payroll cost allocation to jobs must not duplicate calculator estimates or expense postings; detailed allocation policy OPEN.
No automatic statutory tax rates, filings or legal payroll promises.

## Other money purposes
Keep funding/capital, loans, principal repayment, interest and equipment purchases distinguishable from sales and ordinary expenses.
Detailed loan/lease schedules and accounting treatment remain OPEN. Avoid inventing a full general ledger product from this requirement.

## Balance checks
Record counted cash or bank statement balance at a cutoff, compare with recorded balance and save result.
Saving discrepancy does not silently post an adjustment. Investigate missing entries/corrections; authorized explicit adjustment with reason only.
Cash counts and bank matching differ: matching balance alone does not verify every statement transaction.
Opening balance/cutoff, reconciled entries, closed-period correction policy and concurrency must be specified.

## Acceptance examples
- Repeated Save creates one payment.
- Failed purchase+Paid now save creates neither partial record.
- Project receipt does not appear as receipt on every child order.
- Paying purchase twice cannot over-allocate.
- Applying an advance produces no additional account movement.
- Salary debt and expense advance coexist without offset.
- Cancellation keeps refund pending until recorded.
- Transfer leaves same-currency aggregate unchanged excluding fees.
- Corrected entries remain traceable.
- Forbidden fields never appear in API/export responses.


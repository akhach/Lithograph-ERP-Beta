# M7 — Recording an employee reimbursement payout

Disposition: **Choices 1–4 accepted for synthetic testing only** after review of `d6fc37f`. See A-FIN-66…69 in the [decision register](../spec/03_DECISION_REGISTER.md). The choices and acceptance examples below retain their pre-decision labels. No UI or correction was authorized.

## Approved starting point

[Finance §24](../spec/modules/finance.md#24-personal-contribution--example-2-through-confirmation) and the [foundation packet, Example 2](employee-expense-foundation.md) cover confirmation (A-FIN-63 through A-FIN-65). The Director confirms that the employee already paid the supplier personally. That act approves one linked reimbursement; it neither pays the employee nor grants payout authority.

At confirmation the supplier is owed **0 AMD**, the employee is owed **10,000 AMD**, company cash is **30,000 AMD**, and purchase cost is **60,000 AMD**. Only the original **50,000 AMD** advance moved company cash.

## Owner decisions

1. **Recorder — NOT APPROVED.** Director-only would keep recording with the approver but require the Director even for routine entry. Recommend a separate delegable payout permission, initially granted only to the Director role. Its holder records money **already paid**; it neither initiates payment nor approves a contribution. Confirmation authority alone cannot record payout. Require employee-money visibility and visibility of the paying AMD account, not purchase-read: the recorder selects an approved reimbursement, not a purchase, and cannot change its cost or supplier payable.
2. **What gets paid — NOT APPROVED.** Recommend selecting one approved reimbursement per payout, allowing a positive whole AMD amount up to its unpaid remainder. Suppose the same employee is owed 7,000 AMD on one purchase and 10,000 AMD on another. Paying 10,000 against the second leaves 7,000 and 0. Paying 10,000 against the aggregate 17,000 leaves the same total but could leave 0 and 7,000 instead; aggregate payment needs a separate allocation decision. Do not allocate silently. Count prior payouts against the selected entitlement even when recorded from another account. Check its current remainder and record the settlement and one account movement together, so competing entries cannot both consume the same remainder.
3. **Visibility — NOT APPROVED.** Recommend enforcing the split on the server, including receipts and recovery. The authorized recorder sees employee name, reimbursement reference, approved/paid/remaining amounts and the eligible paying account, without needing purchase details. An account-only viewer sees a generic outgoing movement, date and amount, not the employee, reimbursement reference or due. An employee-money viewer without account access sees the employee, reimbursement and amounts approved, paid and still due, not the source account, its balance or movement details. Read access alone never authorizes recording.
4. **Mistakes — NOT APPROVED.** Recommend synthetic testing only. A wrong employee, reimbursement, amount or account cannot be edited, voided, reversed or reassigned in this checkpoint. Leave correction unsupported pending a separate decision; neither salary nor a supplier payment is a workaround.

## Acceptance examples — proposed, NOT APPROVED

Each path starts at the approved Example 2 position above. The supplier stays settled and cost stays 60,000 AMD throughout.

| Actual event or attempted entry | Expected result |
|---|---|
| Company pays the employee 10,000 AMD from the same cash account. | Cash 30,000 → 20,000 AMD; employee due 10,000 → 0 AMD. Exactly one new outgoing movement. |
| Company pays only 4,000 AMD instead. | Cash 26,000 AMD; employee still due 6,000 AMD on that reimbursement. One new outgoing movement. |
| After that partial payout, someone tries to record 7,000 AMD. | Reject the entire entry. Cash stays 26,000 AMD; due stays 6,000 AMD; no new movement. |
| The full payout committed but the recorder lost the response. | Recover using the original request key under current recorder authority. Return the same payout receipt; an identical retry cannot post again. Cash stays 20,000 AMD and due stays 0 AMD. |

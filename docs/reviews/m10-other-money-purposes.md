# M10 / Q-21: other money purposes — owner decision packet

**Disposition:** Aram approved choices 1–4 as written in this packet at `556dd25` for the loan-only synthetic checkpoint. [A-FIN-96 through A-FIN-99](../spec/03_DECISION_REGISTER.md) are the authoritative rules; the original recommendations and alternatives below are retained as decision history. [Q-21](../spec/03_DECISION_REGISTER.md) remains open for deferred subjects. This packet assigned no grants. The subsequent separate authorization is limited to the [synthetic backend/API](../spec/modules/finance.md#29-m10-loan-event-api-testing-only), not operational use.

[A-FIN-17](../spec/03_DECISION_REGISTER.md) already requires these purposes to be distinguishable from sales and ordinary expenses; it is not up for reconsideration and does not authorize a general ledger. See also A-FIN-02, A-FIN-03 and A-FIN-13, and the [financial blueprint, Other money purposes](../beta-blueprint/03_FINANCIAL_RULES.md#other-money-purposes). This packet proposes how to start, not statutory accounting, tax treatment, depreciation, lease classification or a repayment schedule.

## What cash did, and what a report could say

These are descriptions of events, not assertions that M10 reporting exists. Amounts reported by purpose must refer to recorded facts, not calculated accounting balances or amounts due.

| Purpose | What happened to company cash | Legitimate operational reporting | Possible overlap |
|---|---|---|---|
| Owner funding / capital | An owner put money into a company account. | A separately identified funding receipt, not a sale; the label alone does not establish its legal or accounting treatment. | If already recorded as another account receipt, identify that event rather than record it again. |
| Loan proceeds | A lender paid money into a company account. | Loan principal received, not sales revenue; receipt alone does not establish a current debt balance or schedule. | An existing account receipt of the same money must not be duplicated. |
| Loan or lease principal paid | Money left an account; supporting evidence identifies a principal portion. | The identified principal portion of an actual payment, not an ordinary expense or an amount calculated from a schedule. Whether a lease has such a portion cannot be presumed. | A supplier payment could already describe the same bank payment. |
| Interest paid | Money left an account; evidence identifies an interest portion. | The identified interest portion paid, separate from principal and ordinary-expense totals under A-FIN-17; no statutory treatment is implied. | A supplier payment could already describe the same bank payment, including a combined payment. |
| Equipment purchase | A purchase may establish purchase facts and a payable without cash moving; cash leaves when actually paid. | An identifiable equipment purchase and, separately, any actual payment; neither implies depreciation or a statutory asset classification. | The existing purchase and its supplier payment or Paid now may already represent the purchase and cash event. An equipment label must not create a second cost or movement. |

An existing purchase is not itself proof of cash paid. An existing supplier payment or Paid now movement can be the same outgoing cash event; a supplier-advance application also does not move cash again. Existing purchase/payment capabilities do not establish that they can classify M10 purposes today. Any overlap needs a supported shared-event/linking design and permissions before it is used; do not enter a second movement as a workaround.

## One worked example

The company receives **1,000,000 AMD** loan principal into its bank account. Later it makes **one 110,000 AMD bank payment**; the supporting document identifies **100,000 AMD principal** and **10,000 AMD interest**. Relative to the starting bank balance, the receipt adds 1,000,000 AMD, the payment subtracts 110,000 AMD, and the net cash change is **+890,000 AMD**. The receipt is borrowed money, not a customer sale. The 900,000 AMD difference between principal received and principal identified as paid is only an arithmetic comparison of these two recorded facts, not a verified outstanding balance or amount due.

Two ways to preserve the purposes:

* **One payment with two purpose portions:** retain one 110,000 AMD outgoing movement and attach 100,000 principal and 10,000 interest as non-cash portions. A purpose report can show those amounts once; an account history shows one payment, not two.
* **Two independent outgoing movements:** 100,000 and 10,000 add up to the cash change, but falsely imply two bank payments and make a pre-existing 110,000 supplier payment especially easy to double count. A note alone on a single movement avoids that false count but cannot reliably total the two purposes.

The recommendation in choice 2 is the first approach, only for documented portions, with portions summing to the one payment. If the document does **not** establish the split, the owner must choose a policy for unknown or later-classified portions; do not invent 100,000 / 10,000, infer a schedule, or silently call all 110,000 principal or interest. Under the recommended first checkpoint, defer recording that unsplit payment through this new workflow until the split is supported and a separately authorized policy exists. Do not duplicate an existing supplier payment while waiting.

## Owner choices

### 1. First synthetic checkpoint and overlap

**Alternatives:** (a) Start with loan principal received and documented loan principal/interest paid, deferring the other purposes and overlaps. (b) Include owner funding, lease payments and equipment purchases now, including their interaction with purchases and supplier payments. (c) Wait for schedules and all classifications before any checkpoint.

**Original recommendation — approved as A-FIN-96:** choose (a), for one AMD account per already-made event, with loan receipts and documented loan-payment portions as in the example. Defer owner funding/capital, lease-specific recording, equipment-purpose classification, mixed supplier-payment/loan-event linking, schedules, corrections and reporting beyond the bounded fact views needed to verify this checkpoint. Do not infer that lease principal is a loan or that every equipment purchase is a supplier payment. If the same cash event already exists in another workflow, stop rather than create another movement; the design for recognizing and linking that existing event remains a later decision. This is intentionally not full M10.

**Approval would authorize:** this planning scope and deferrals for a separately authorized, synthetic-only first checkpoint, not code, a migration, grants, UI, operational use or a general ledger. A later checkpoint must decide the deferred purposes and overlap before recording them.

### 2. One payment, known and unknown split

**Alternatives:** (a) One cash movement with documented principal and interest portions; require a complete split. (b) Record two independent cash movements. (c) Record one payment with an explicitly unknown or partly unknown portion and decide how to classify it later.

**Original recommendation — approved as A-FIN-97:** choose (a): the actual payment is the cash grain, and its positive documented portions sum exactly to the payment. A principal-only or interest-only payment has one portion. The example is one incoming movement and one outgoing movement, not three movements. Reject an incomplete or inconsistent split from this new workflow; do not calculate one. Option (c) may be useful later but needs a decision about who may classify or correct it and how history and reporting change.

**Approval would authorize:** the complete, evidence-based split policy for the bounded synthetic checkpoint and exclusion of incomplete splits from it. It would not authorize reclassification, corrections, schedule calculations or recording a second copy of an existing payment.

### 3. Who may record?

**Alternatives:** (a) Anyone with account access may record. (b) Restrict by job title or reuse existing payment grants. (c) Require explicit, delegable authority for this bounded action, plus the relevant account and purpose-detail visibility.

**Original recommendation — approved as A-FIN-98:** choose (c). An explicitly authorized recorder with account visibility and the separate purpose/counterparty visibility proposed in choice 4 may record an already-made receipt or payment. Recording authority is distinct from viewing and is rechecked on submission, replay and recovery. Neither Director status nor an existing grant alone supplies this authority. No named person, role, permission code or catalog default is selected here.

**Approval would authorize:** that separation and minimum access policy for a future design, not assignment of authority. Recording is not initiating or approving a bank transfer, adjusting a discrepancy, correcting a prior record, or calculating an amount due from a schedule. Each would require its own authorization and design.

### 4. Account-only and purpose/counterparty visibility

**Alternatives:** (a) Account visibility reveals all loan details. (b) Account visibility shows no movement at all. (c) Account-only viewers see the cash fact but a separate explicit authority is needed for purpose and counterparty.

**Original recommendation — approved as A-FIN-99:** choose (c). An account-only viewer may see the account movement's date, direction, currency and total amount, with a generic incoming/outgoing label; in the example, one incoming 1,000,000 and one outgoing 110,000 AMD. They do not see loan purpose, split, lender, identifying references or notes. A separately authorized purpose-detail viewer may see the purpose portions and counterparty; account details still require account visibility. Apply the same boundary to lists, detail, search, filters, totals, exports, errors, replay and recovery, including avoiding inference through purpose-specific labels or aggregates. No access follows merely from Director status or an existing grant.

**Approval would authorize:** this proposed visibility boundary, including separate purpose/counterparty authority, for a future checkpoint design; it assigns no permission or user. It does not change existing workflows' approved visibility rules.

## Next step at the time of the decision

The approval is policy direction only: Q-21 remains open for deferred subjects and implementation requires a separate explicit authorization. Any later implementation should verify the one-payment example, unknown-split rejection, duplicate-event boundary and access separation with synthetic data before review.

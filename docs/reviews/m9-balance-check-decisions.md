# M9 balance-check decisions for Aram

**Disposition:** Aram approved choices 1–4 in this packet at `3ee7034`, with the choice 3 clarification: reading requires account visibility AND check-view; saving requires account visibility AND check-view AND check-save. The authoritative rules are [A-FIN-92 through A-FIN-95](../spec/03_DECISION_REGISTER.md). The text below preserves the original proposal and alternatives, not a second rule home. Implementation requires separate authorization; no codes, roles or grants are assigned.

## What is already decided, and what is not

[A-FIN-18](../spec/03_DECISION_REGISTER.md) governs the balance check and the separate, explicit, authorized adjustment with a reason. Whether saving a discrepancy should automatically adjust the ledger is **not a decision being asked**. For [M9](../spec/04_IMPLEMENTATION_PLAN.md#m9--balance-checks), the balance-comparison portion of [Q-20](../spec/03_DECISION_REGISTER.md) is decided for this checkpoint; other reconciliation questions remain open. The [blueprint](../beta-blueprint/03_FINANCIAL_RULES.md#balance-checks) distinguishes a balance check from transaction matching and calls out cutoff, reconciled entries, closed-period correction and concurrency as needing specification.

[Finance §4–6 and §16](../spec/modules/finance.md) describe the existing opening and effective account history. The opening is at the start of its business date; economic order is business date then economic sequence, not recorded time. Effective replacement facts count in their proper economic position; superseded facts and audit offsets do not count again. The proposals below do not amend those rules or close a period.

## One example throughout

At a selected cutoff for the AMD account **Desk cash**, staff see a recorded ledger balance of **250,000 AMD** and enter a physical count of **247,000 AMD**. Proposed sign convention: **observed minus recorded**, so 247,000 − 250,000 = **−3,000 AMD**: a shortage of 3,000 AMD. A positive difference would be an excess; zero means the two amounts agree, not that transactions were verified.

On the recommended path staff review the account, cutoff, recorded amount, count and signed difference before saving. Saving preserves that observation and comparison, including who saved it and when, rather than changing the account's opening amount or adding a movement. The ledger at that cutoff remains **250,000 AMD** after saving because the count is evidence, not a ledger entry. Investigation or a separately authorized, reasoned adjustment is not implied by the save.

## 1. Cutoff and comparison

**Alternatives.** (a) Select a business date and compare at the end of that date. (b) Select a position within a day in economic order, which is more precise but requires agreeing how to identify a stable position across corrections. (c) Match each bank statement transaction to a ledger movement, which is a different, larger reconciliation workflow.

**Original recommendation — approved as A-FIN-92:** use one account and an explicit, inclusive end-of-business-date cutoff, on or after its opening date and no later than company today. Compare the opening once plus all effective incoming less outgoing movements with business dates through that date, as known at review. Use the same calculation for a physical cash count or a bank statement balance whose as-of date corresponds to that cutoff. Staff must select an appropriate statement date; a statement whose cutoff is not comparable is not evidence of agreement. Do not treat recorded time or the last sequence observed as the cutoff. A same-day posting or correction committed later may change the comparison.

For Desk cash this produces the 250,000 AMD reviewed figure and −3,000 AMD difference. A bank check using this rule compares totals only: even equal totals can conceal missing or offsetting individual transactions. No entries are marked matched or reconciled.

**Approval would authorize:** this bounded cutoff and balance-only comparison policy for a future check-only slice, including cash and comparable bank statements. **Still open:** transaction-level bank matching, reconciled-entry tracking, intraday cutoff, statement timing exceptions and closed-period policy; approval does not authorize implementation.

## 2. Changed history

**Alternatives.** (a) Save the reviewed figures even if the cutoff balance has changed, labeling them historical. (b) Recalculate silently at save. (c) Reject a stale review and require the person to review the new comparison. After save, either freeze history, overwrite the saved comparison, or retain the original and display a separate current comparison.

**Original recommendation — approved as A-FIN-93:** choose (c), with a balance precondition checked atomically with save against the same account and cutoff. If a posting or correction changes the reviewed 250,000 AMD cutoff balance before save, do not save that review; show the newly computed figure and difference and require an explicit fresh review and save. Do not silently substitute a value. This proposal triggers on a changed cutoff **balance**; a history change with the same net cutoff balance does not invalidate a balance-only review and does not certify transaction matching.

After a successful save, keep the original 247,000 / 250,000 / −3,000 AMD observation unchanged. A later backdated posting or correction is not barred by this check. On a later read, compare the saved ledger amount with a newly computed balance for the same cutoff and clearly identify a changed comparison as later, not as what staff originally saw. If they want to attest to the later comparison, require fresh review and a separate check; do not rewrite the original or imply that the old physical count is a new count. The later check must clearly identify the observation and its time rather than presenting an old count as current.

**Approval would authorize:** the stale-save rejection and preserved-original/separate-later-comparison policy, without freezing postings. **Still open:** closed periods, transaction-level history verification, correction or void of an erroneously saved check, and any workflow for acknowledging later changes. A comparison is current only as of the read that computed it.

## 3. Visibility and authority

**Alternatives.** (a) Let everyone with account visibility see and save checks. (b) Restrict checks to a title or a currently granted movement action. (c) Decide check viewing and saving as separate capabilities, both constrained by account visibility.

**Original recommendation — approved with clarification as A-FIN-94:** choose (c). A person explicitly authorized to view checks may see a saved check and discrepancy only for an account they can also view. Saving requires both check-view and check-save authority as well as account visibility; check view and save are distinct from each other and from movement, correction and adjustment authority. Recheck access when a saved result is read or recovered and when saving. Neither a Director title nor any existing grant alone implies check-save or adjustment authority. No role, person, permission code or grant is assigned here.

Desk cash's saved amounts can themselves be sensitive; list, detail, search and export must observe the same account and check restrictions. Access to the balance or discrepancy must not reveal salary identity, purpose, period, allocations, or other protected movement details. An authorized balance-only comparison need not expose individual movements; investigation must use existing separately authorized views, with backend field and export controls (see [A-RPT-04](../spec/03_DECISION_REGISTER.md)).

**Approval would authorize:** the separation and minimum account-visibility policy as a future design constraint, not a grant or a permission catalog change. **Still open:** who receives each capability, exact permission design and delegation, check-only list/export scope, and adjustment authority.

## 4. Adjustment boundary and first checkpoint

**Alternatives.** (a) First deliver observation and comparison only, with investigation and adjustment handled separately. (b) Include an investigation workflow but defer adjustment. (c) Specify the full investigation and adjustment workflow before delivering checks.

**Original recommendation — approved as A-FIN-95:** choose (a). Saving Desk cash's −3,000 AMD difference records what was observed; it neither establishes why the shortage exists nor changes the ledger. Staff may investigate missing or mistaken records through separately authorized existing workflows. If an adjustment is warranted, it is a distinct later action subject to A-FIN-18, not a consequence of saving or investigating. Do not invent a movement merely to make the figures agree.

Defer dedicated investigation tracking, check correction/void, adjustment workflow and posting mechanics, and transaction matching from the first check-only checkpoint. This leaves a saved discrepancy unresolved until an independently authorized process addresses it; it does not assert that the ERP has such an adjustment workflow today.

**Approval would authorize:** that check-only scope and these deferrals as a planning boundary. **Still open:** adjustment permissions, process, posting design, investigation ownership and resolution, and authorization for any implementation or operational use. The rest of Q-20, including in-transit transfers, is outside this packet.

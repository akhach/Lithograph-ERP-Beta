# Open decisions — do not silently invent answers

## Before foundational schema
1. Single company per deployment or multi-company SaaS? Branding per adopter does not answer tenancy.
2. Full New order final layout: compact drawer rejected, modal background generated incorrectly. Preserve full requirements; obtain/confirm authoritative layout.
3. Scope of rollback: Order dashboard/details/New order clearly preserved. Does simplified Project details remain accepted? Until confirmed, keep reference alternatives labeled.
4. Money record model: operational subledger vs double-entry foundation; allocation, adjustment and reversal representation requires architecture review.
5. Tax included/excluded/unknown behavior and recoverable-tax cost basis. Never infer Armenian statutory rules from mockup amounts.
6. Currency conversion, reporting currency, FX differences, rounding, effective dates.
7. Project pricing: sum of child selling prices vs negotiated project total/adjustments; avoid hard-coding one interpretation.

## Before relevant feature
- Deadline drag targets for broad buckets and removing urgency; overdue/finished-unpaid bucket precedence.
- Status vs production completion and automatic full-completion trigger after settlement; reopening behavior.
- Cancelled child orders and project completion; cancellation charges/refund authorization.
- Standalone/project reassignment when existing payments/costs exist.
- Changing order type with saved calculator values/history.
- Ownership/assignee inheritance from project and permissions to override.
- Supplier quotation validity, quantity breaks and price-basis conversions.
- Formula function catalog, safe expression language, tables/conditionals and historical parameter changes.
- Report print-layout depth, cross-source relationships and aggregation.
- Client cash held by employee: custody accounts and handoff representation.
- Partial purchase settlement from multiple funding sources in one operation.
- Salary cost allocation, advance timing, closed periods and retroactive corrections.
- Bank overdraft, in-transit transfers, reconciliation granularity.
- Funding/loan/lease principal-interest recording versus schedules.
- Attachment storage/limits, duplicate handling, Explorer integration.
- Backup/deployment ownership, supported browser/window sizes, performance targets.
- Exact finance permissions for current employees (selling-price access already agreed).

These are not reasons to stop unrelated work. Resolve each before its schema or irreversible behavior is implemented. Keep questions focused; the user prefers progress and minimal interruptions.


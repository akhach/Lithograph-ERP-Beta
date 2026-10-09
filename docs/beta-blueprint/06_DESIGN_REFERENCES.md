# Design reference register

These are curated concept references, not pixel-exact source designs. Their functional limitations are explicit below. Written requirements take precedence. No new screenshots were generated for this package.

## Included references

### 01-order-details-full
[Open image](references/01-order-details-full.png)
Full order structure baseline. Old navigation/client label and visible IDs superseded. Preserve checklist sub-info, full calculator, team and scrolling.

### 02-order-financial-integration
[Open image](references/02-order-financial-integration.png)
Full financial integration reference before simplification. Exact final card arrangement subject to Orders rollback; do not replace with smaller three-card mockup.

### 03-project-full
[Open image](references/03-project-full.png)
Full project integration reference. Project payments shared, costs counted once.

### 04-project-simplified-conditional
[Open image](references/04-project-simplified-conditional.png)
Conditional alternative only: confirm whether Orders rollback also affects this simplified project layout.

### 05-transactions
[Open image](references/05-transactions.png)
Approved simplified Transactions and shared panel. Cash account must use cash icon, not bank icon.

### 06-accounts
[Open image](references/06-accounts.png)
Approved simplified Accounts. Same-currency totals, transfer preview, local history.

### 07-employee-finances
[Open image](references/07-employee-finances.png)
Approved simplified finance Employees. Four separate balances; avatar sizes must be uniform.

### 08-purchases
[Open image](references/08-purchases.png)
Approved purchase panel with optional Paid now. No warehouse. Tax field behavior needs specification.

### 09-parameter-designer
[Open image](references/09-parameter-designer.png)
Category parameter editor. MUST add missing Add parameter control. Paper filter must not display unrelated service rows when actually filtering.

### 10-supplier-prices
[Open image](references/10-supplier-prices.png)
Manual prices/history. Different batch sizes clearly distinguished; do not promise cheapest-equivalent comparison.

### 11-calculator-designer
[Open image](references/11-calculator-designer.png)
Designer concept. Correct per-column scrolling and original logo; formula/rate configuration example only.

### 12-report-designer
[Open image](references/12-report-designer.png)
Admin-designed report template. Add reorder/remove controls where image omitted them.

### 13-report-runner
[Open image](references/13-report-runner.png)
Saved reports and runtime filters. Status colors must match global design; listed reports are examples.

### 14-users-permissions
[Open image](references/14-users-permissions.png)
Role assignments illustrative only. Effective inherited permissions read-only; use backend action-specific permissions.

### 15-employees
[Open image](references/15-employees.png)
Employee directory/profile. Buttons must use chosen primary color, small avatars, no photo uploads.

### 16-order-types
[Open image](references/16-order-types.png)
Type-template link. Active filter must not include inactive draft rows; fix image inconsistency.

### 17-quick-client-dialog-only
[Open image](references/17-quick-client-dialog-only.png)
ONLY central dialog approved as concept. Entire invented background order editor, Send, EUR totals and reference fields must be ignored.

### 18-designers-hub
[Open image](references/18-designers-hub.png)
Navigation to existing tools; not another complex module.

### 19-business-partners-companies
[Open image](references/19-business-partners-companies.png)
Earlier company directory reference; current partner roles and written rules override older labels.

### 20-business-partners-contacts
[Open image](references/20-business-partners-contacts.png)
Earlier contacts reference. Contact/company/personal history distinction governed by spec.

### 21-company-history
[Open image](references/21-company-history.png)
Earlier client history reference optimized for phone calls. All example amounts illustrative.

## Explicitly superseded / excluded

- Compact New order drawer (exec-31df98e2-6839-4619-a35e-a051ad4bad92): rejected by user.
- Simplified Order details (exec-6f6a2f76-bdb8-4b3f-83e0-f22a16e8248c): superseded by rollback; no silent replacement.
- Company live preview (exec-ac589338-7d80-4ee1-9795-3d57f64c3c42): user removed preview. Use compact company/branding/defaults form only.
- Earlier full-page salary/refund/transfer/settlement screens illustrate business rules but are not separate navigation pages. Use shared panels.
- The final full Orders dashboard screenshot and full New order screenshot are not verified in this package. Written behavior is authoritative pending visual confirmation.
- Logos altered by image generation are not final logo assets. Obtain original uploaded logo before UI asset work.

## Global corrections

Generated screenshots contain inconsistent status colors, oversized avatars, missing fields and neon-blue buttons. Centralize design tokens. IDs remain secondary. Screenshots do not define secure permissions, responsive behavior or posting semantics. Exact desktop dimensions require browser comparison against selected baselines.

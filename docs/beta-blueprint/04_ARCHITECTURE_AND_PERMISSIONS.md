# Proposed architecture and permissions
This is an engineering proposal, not a finalized physical schema or repository audit.

## Architecture
A modular monolith: ASP.NET Core API, PostgreSQL operational database, React/TypeScript UI with shared Material UI theme. Logical boundaries for auth, employees, partners, work, catalog, purchasing, finance, calculators, reports and audit.
Do not split databases just to implement reports. Read models/views can expose safe relationships. Evaluate tenant/company isolation before first migration.
Company branding for multiple adopters does not settle whether deployment is one company per installation or shared SaaS; this is a phase-zero blocking decision.
No production data migration or deletion without a reviewed plan.

## Conceptual entities and relationships
- Employee independently linked optionally to User; User receives access roles/permissions.
- Company and Contact with optional contact-company relationship, client/supplier roles and lifecycle stage.
- Project has Orders. Standalone Order references its own client; project child client derives from project.
- Work team roles Owner/Assignee/Participants/Observers; checklist hierarchy and assignments; folder links; ordered image attachments; activity history.
- OrderType selects CalculatorTemplate; published TemplateVersion immutable; Calculation stores inputs, outputs and selected rate snapshots.
- ParameterCategory and versioned FieldDefinition; Material/Service item values; SupplierPrice with source metadata.
- Purchase/PurchaseLine; CostAllocation to eligible work/overhead; PurchaseSettlement via payment/advance application.
- MoneyAccount, Movement, transfer relationship, payment allocation, advance, refund/credit adjustment and reversal links.
- EmployeeSalaryPeriod, earnings/deductions, advance application, salary allocation and expense settlement.
- ReportTemplate and its permitted source relationships/fields.
No exact table count is prescribed. The prerelease's old table-count gate is not a beta requirement.

## Cross-module rules
Preserve original amounts/currencies and explicit conversion details where used.
Use server transactions for linked writes and integrity constraints in addition to UI validation.
Concurrency tokens for editable work/templates and conflict responses rather than silent lost updates.
Audit actor/time/reason for important changes; protect passwords and credentials from logs.
Reference definitions archive instead of destroying history.
Store attachments with authorization, size/type checks and stable references; storage choice OPEN.
Temporal facts: store instants consistently, show Asia/Yerevan deadlines and local date grouping. Financial transaction date and recording timestamp are separate.

## Users
Username/password login; no email requirement.
First-run director setup, protected full-access role; no hardcoded shared/default password.
Director can create users, assign permissions and reset credentials.
Never include old conversation credentials in seed files, examples or documents.
Employee active status and login active status separate; deactivation policy should make both effects clear.
Avatar initials/color not photos.

## Permissions
All four current workers can view selling prices and calculate orders. Other permissions remain unassigned until configured.
Separate scopes for order/project data, client selling prices, calculation use, template design, actual cost visibility, purchasing, money movement, salary, reports/export and access administration.
Use backend field/row/action authorization. Hiding a component is not authorization.
View/Edit grid in screenshot is shorthand; actions such as post/correct/export/design may need distinct permissions.
Reusable roles are not employment titles; current screenshot role mappings are illustrative.
Order membership does not automatically grant finance access. Account responsible person does not automatically grant account permission.
Template viewers cannot access forbidden data through calculations/reports/exports.
Director protection must prevent removal of the last usable full-access account.

## Shared UI foundations
Adaptive financial transaction panel and supporting details/action panel share primitives, not one giant all-purpose field list.
Keep full production screens intact.
Use design tokens/status mappings, consistent keyboard actions and inline validation.
Browser visual comparison must use fixed viewport and actual screenshots; generated images are reference concepts only.


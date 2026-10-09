# First Cursor prompt — architecture review only

You are working on a NEW Lithograph ERP beta. Read every Markdown document in this package, starting with README.md, and inspect the referenced screenshots. Written requirements override generated screenshot defects. Read 07_OPEN_DECISIONS.md before making assumptions.

Important: Orders is the main dashboard. The latest user instruction ROLLS BACK simplification of Orders and New order. Do not implement the compact New order drawer or simplified order financial layout. Financial/supporting modules retain their simplified three-tab/shared-panel design.

For this first task:
1. Inspect the current repository and its local instructions. Report what exists; do not assume old tests or milestones still pass.
2. Identify reusable code without changing the prerelease or its database.
3. Propose a modular-monolith architecture using the documented technology baseline, a conceptual-to-physical data model, financial integrity rules, API boundaries and shared UI components.
4. Identify phase-zero decisions that genuinely block schema design. Separate them from reversible implementation defaults.
5. Propose a short first vertical slice and meaningful acceptance checks.
6. Create or update a reviewed plan/status document in the beta workspace. Do not implement all modules or run destructive migrations.

Restrictions:
- No default shared passwords or copied conversation credentials.
- No automatic statutory payroll/tax rules.
- No warehouse movements.
- No live preview in company settings.
- No changes to historical prices/calculations from editing templates.
- No separate customer payments on project child orders.
- No cost duplication when paying purchases or salaries.
- Backend permissions apply to API fields, reports and exports.
- No claim of release readiness from passing compilation alone.

Return: repository findings, proposed architecture, concrete schema risks/open decisions, first-slice plan, and exact files changed if any. Keep user decisions authoritative and label every new proposal.


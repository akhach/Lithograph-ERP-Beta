# R2 / Q-16 — reusable report template owner decision packet

**Disposition:** Aram approved choices 1–4 as written in this packet at `d15ff0366fa7f59d0e0094e799285d4f468859a2`, for the fixed “Allocated purchase costs by order/project” synthetic pilot only. [A-RPT-10–13](../spec/03_DECISION_REGISTER.md) are the authoritative rule home; A-RPT-01–09 remain unchanged. The proposal below is retained as historical text: its “NOT APPROVED” labels describe its original status, not the disposition of choices 1–4. The proposed first checkpoint is not implementation authorization. Broader Q-16 remains open and P-16 remains a proposal, not permission to strip fields and run. Implementation requires separate authorization. No grants, packages, migrations, database work, exports or operational use are authorized.

The [R1 packet](r1-pilot-report-decisions.md) is historical except for its recorded disposition. The [R2/R3 plan](../spec/04_IMPLEMENTATION_PLAN.md) is a proposal; its broader mixed-permission behavior is not decided for this pilot. [Scenario H](../beta-blueprint/05_IMPLEMENTATION_AND_ACCEPTANCE.md) requires protection against API/export access, not just hidden UI.

## Fixed pilot boundary

The [Testing-only R1 endpoint](../../backend/src/Lithograph.Api/Modules/Purchasing/AllocatedPurchaseCostEndpoint.cs) and its [contract](../../backend/src/Lithograph.Application/Modules/Purchasing/AllocatedPurchaseCostContracts.cs) are fixed, not a reusable-template implementation. Its [reader](../../backend/src/Lithograph.Infrastructure/Modules/Purchasing/AllocatedPurchaseCosts.cs) rechecks access and reads current effective facts in a snapshot. A-RPT-06–09 govern row identity, fields, filters, totals and access. In particular: one current effective nonremoved allocation ID per row, including active, finished and cancelled work; project means direct and current child-order allocations, order means that order; project, order, supplier and inclusive purchase-date filters intersect. Date selects purchases, not historical allocation versions. Totals and counts cover the filtered set before paging; AMD only, unsupported currency rejected. Authorized empty scope is zero allocated purchase cost, not zero business cost.

R1 exposes allocation and purchase IDs, purchase date, supplier ID/name, target kind/reference, child order's project reference, amount and currency. It sorts by purchase date descending then allocation ID ascending; page defaults to 1 and page size to 50, with size 1–100. Each request has its own snapshot; pages do not pin data. Both `work.view_work` and `costs.view_actual` are required on execution; sharing does not grant either. Missing either gives denial, not an empty report: no rows, counts, totals or revealing metadata. No grants are assigned here.

## Four decisions for Aram

### 1. Design and sharing — NOT APPROVED

**Alternatives.** (A) Only an authorized admin designer creates, edits, publishes and shares; recipients can use but not alter the shared definition. (B) An admin creates and publishes, but delegates editing or sharing to recipients. (C) Any recipient can copy and independently publish a changed definition. All remain within A-RPT-01's admin-designed boundary only if the required admin design control is maintained.

**Recommend A — NOT APPROVED.** An authorized admin designer controls creation, edits, publication and recipient selection; a recipient cannot edit, republish, reshare or copy into an independently published template in this checkpoint. Design and sharing authority is separate from permission to inspect actual costs: the designer must have both pilot views to inspect this cost-bearing definition or run it; each recipient must independently have both at access and execution. Sharing never transfers data authority. Do not assign permission codes, roles or people for template administration.

**Approval would authorize:** this limited allocation of template-management authority and separation of data access for the pilot, as a policy decision only. It would not grant anyone access, define a permission model or authorize implementation.

### 2. Saved configuration and runtime values — NOT APPROVED

**Alternatives.** (A) Save fixed filter constraints and permit only intersecting runtime refinements. (B) Save convenience defaults that runners can replace or clear. (C) Lock all values and allow no runtime refinement. A restricts accidental widening while retaining useful choice; B is flexible but cannot enforce a saved scope; C is simpler but less reusable.

**Recommend A with explicitly separate defaults — NOT APPROVED.** Save the pilot source, title, fixed R1 columns/order/total, optional project, order, supplier and inclusive purchase-date constraints, and which of those supported inputs may be supplied at run time. No new field, relationship, grouping, formula or sort is implied. Optionally save a clearly labeled convenience default for an enabled input; the runner may replace or clear that default, but it is never an access restriction. A saved constraint cannot be removed or replaced by a runner. Runtime values intersect constraints and each other; a different value for the same saved project, order or supplier ID is rejected rather than substituted. Date bounds narrow by taking the later lower bound and earlier upper bound; reject an inverted range. An enabled order may narrow a saved project to a current child; nonmatching combinations yield an authorized empty result, not broader scope. Paging is a run-time navigation choice within R1 limits, not a saved data filter.

These constraints are a template behavior, **not** row-level authorization: a recipient who has both views may be able to run R1 directly with other filters. Enforcing a security boundary requires a separate access decision; do not represent a template filter or a default as one.

**Approval would authorize:** the stated saved-vs-runtime semantics for this fixed pilot, including rejection of conflicting same-ID constraints and narrower dates. It would not authorize additional report relationships, security scopes or changes to R1's API.

### 3. Definition versions — NOT APPROVED

**Alternatives.** (A) An opened definition stays pinned for the current interaction; the next open uses the latest published version. (B) Every change immediately replaces even an already opened definition. (C) Each recipient remains pinned indefinitely until explicitly upgraded. B risks running something different from what was reviewed; C adds ongoing version choice.

**Recommend A — NOT APPROVED.** Editing creates a new draft; publishing makes a new immutable definition version. A recipient who already opened the previous published version continues to see and run that exact definition during that open interaction, provided current access still permits it. On the next open the latest published version is loaded; an unpublished draft never changes a recipient's definition. Explicitly identify the version being run. A removed share or lost view permission takes effect before the next access or run, even for an open version; pinning is not a grant.

Definition preservation does **not** freeze result data. Each run uses current effective allocations and current project membership under R1's snapshot behavior; a later run of the same definition may differ. R1 does not preserve historical results or a snapshot across pages.

**Approval would authorize:** this draft/publication and open-interaction version policy for the pilot, not historical result storage, automatic recalculation of prior results, or an implementation.

### 4. Restricted recipients — NOT APPROVED

**Alternatives.** (A) Treat the entire pilot template as sensitive and conceal it from recipients missing either view. (B) Show a generic shared item without title or contents. (C) Show title and filters but deny execution. B and C disclose at least existence and can reveal protected context or invite inference.

**Recommend A — NOT APPROVED.** Sharing with a recipient missing either `work.view_work` or `costs.view_actual` reveals **nothing about this template** through lists, search, detail, version history, notifications, links, errors or execution: not existence, title, filters, supplier or project references. Direct probes receive a uniform non-revealing response indistinguishable from an unavailable template; no echo of supplied identifiers or validation details. Recheck current access at each access and run; do not disclose cached definitions after access loss. This is a proposed template-discovery policy, not a change to R1's generic `403` execution denial. R1 still denies before report data or revealing metadata, and never returns a misleading zero. An independently known reference is not made secret retroactively.

**Approval would authorize:** concealment and uniform unavailable behavior for this single all-sensitive pilot template, alongside the existing execution denial. Broader mixed-permission templates, partial fields, counts and inference protections remain deferred for a separate Aram decision. P-16 is not approved; do not apply its field-removal proposal by assumption. Scenario H's export protection remains relevant if export is separately authorized.

## Worked example — NOT APPROVED template policy

Assume three distinct current allocation IDs: **20,000 AMD** directly to project P, **100,000 AMD** to child order A and **140,000 AMD** to child order B. A published template constrains project to P, enables an optional order input, and has no other constraint. A recipient with both views can run it without an order input: three allocation rows and **260,000 AMD** total before pagination. Supplying A narrows to its one row and **100,000 AMD**; it cannot replace P. The project rollup is the sum of those same rows, **not a fourth allocation**. These are allocated purchase costs only.

A recipient missing either view cannot learn from the proposed template surfaces that this template exists, its title or filters, or any supplier or project reference; R1 execution is denied without rows, count, total or revealing metadata, never a zero. This does not erase independent knowledge.

Suppose the designer edits the saved definition to constrain order A as well and publishes it. Under the recommendation, an authorized recipient who had already opened version 1 may still run that definition during the open interaction; on the next open they get version 2, whose result is **100,000 AMD** for the unchanged facts. A newly supplied conflicting order is rejected, not substituted. The amounts illustrate unchanged current facts, not frozen results: later changes to allocations or membership can change either version's next run. Losing the share or either view blocks further access or execution even while version 1 is open.

## First checkpoint and deferrals — NOT APPROVED

Recommend one bounded first R2 checkpoint: after Aram decides the four policies and separately authorizes implementation, support one admin-designed, published and shared definition of this fixed pilot, its permitted runtime refinements, version behavior and fail-closed access, using synthetic Testing-only validation. Demonstrate the worked example, denied discovery and execution, access loss, edit/publish with an already-open definition, and a subsequent run against changed current facts. Verify the existing R1 contract rather than extending it. This is not approval for operational use.

Wait for separately decided and authorized work: other report sources; broader relationships, arbitrary joins or formulas, custom fields, flexible grouping/sorting and mixed-permission templates; historical results; print-layout depth, print and PDF/Excel exports and any export packages. R3 and Scenario H export validation remain future work. No implementation, grants, packages, migrations, database work, exports or operational use is authorized by this packet. Approval of a recommendation records only the specified policy; implementation and merge require separate authorization.

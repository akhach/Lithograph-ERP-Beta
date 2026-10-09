# Interface and full Orders workflow

## Shared design
White/light-gray surfaces. Brand primary #000032 (RGB 0,0,50); accent #FF3700 (RGB 255,55,0). Company may upload its logo and choose two RGB colors. Apply brand colors sparingly to primary actions, selection and small accents. Keep status colors consistent independently of brand colors.
Generated bright-blue controls and altered logos are not authoritative. Use the company's supplied final logo asset when available; screenshot pixels are not a replacement source asset.
Uniform small initials avatars; positions absent from order cards. Technical IDs are secondary and normally hidden throughout all modules.
Use shared tables, forms and panels for supporting modules. Do not turn the Orders dashboard into a generic administrative table.

PROPOSED initial implementation tokens: avatar 28px, standard controls 36px, body text 14px. These are adjustable engineering defaults, not measured approved dimensions.
Keyboard focus, labels, validation and readable text remain required. Exact responsive breakpoints remain open.

## Orders dashboard
- Gallery default; list switch shows more text and no previews.
- Search text, In progress (default on), Assigned to me (default off).
- Assigned to me refers to current linked employee as assignee.
- Preserve search/filters when changing view/grouping.
- Search operates over all matching records, not only loaded page.
- Page size 50 or 100.
- In progress OFF: ungrouped gallery/table, all orders including completed/cancelled. Maximize preview/name visibility; hide grouping controls. Newest-first is the proposed default.
- In progress ON: Deadline or Status grouping; list uses the same groups vertically.
- Gallery columns each have their own small scrollbar; wheel targets the hovered column. List has one main scrollbar.
- Order cards show first image and assignee avatar. Multiple images appear only in details carousel.
- Drag-and-drop can change permitted intermediate status/deadline values. It cannot mark work finished, paid or fully completed.
- Project entries in Awaiting payment cannot be dragged.

## Deadline groups
Exactly six: Urgent, Past deadline, Today, Next 7 days, Later, No deadline.
Urgent is a manual flame priority, independent of deadline; group precedence keeps one card in one group.
Default deadline time 18:00, Asia/Yerevan. Today ordered by time.
Next 7 days includes tomorrow. Precise calendar boundary must be fixed in tests (proposed: tomorrow through local date +7 inclusive).
Finished-but-unpaid work should not be presented as production overdue.
No Fully completed column in deadline mode.
Dropping into a broad date bucket needs a deterministic date/time rule; this is OPEN. Do not silently pick arbitrary dates.

## Status groups
Needs clarification; Pricing; In production; On hold; Awaiting payment.
Finished unpaid standalone orders appear in Awaiting payment. Unpaid projects may appear there regardless of their child orders' production state.
The earlier Fully completed active column conflicts with In progress filtering; completed records belong in ungrouped all-orders mode.
OPEN: precedence for urgent/overdue finished-unpaid orders in deadline mode and avoiding project-card confusion across filters.

## Completion and cancellation
Standalone order: complete only when work is finished AND customer balance is settled.
Project order: work can finish without its own customer payment; customer payments belong exclusively to the project.
Project: work finished and customer balance settled. Define treatment of cancelled child orders before implementing final project completion.
Only details actions may finish work or record payment. Checklist completion alone must not falsely record payment.
Cancellation removes the order from active production, retains history and cancellation reason, and can create a separately tracked refund obligation. It must not automatically claim a refund was paid.
Payment status is derived from valid allocations and adjustments; not an editable Paid checkbox.

## Order details — preserve full approved design
Fixed compact header:
- Prominent client, smaller order title; standalone/project relationship.
- Compact type and status.
- Deadline far right with adjoining clickable flame, gray off / colored on.
- Save and appropriate work-completion action.

Three columns, one independent scrollbar per entire column:
1. Compact team, preview, folder links, description.
2. Checklist and activity.
3. Type-specific calculator and full authorized financial information.

Team: two columns, two rows. Owner/assignee in first, participants/observers in second. Participants/observers can contain several employees; avatars only. Compact editable role assignments.

Preview: upload multiple images, paste cropped screenshot from clipboard, first image used on gallery. Smaller preview box with arrows/count. Folder links immediately beneath. Description grows automatically with text, not a manually resized or internally scrolling box.

Checklist: checkbox toggles completion; clicking the rest expands details. Nested subchecklists, employee assignments, notes, folder path and a SEPARATE filename. Buttons open folders only. Completing a nested item must not unintentionally expand or mark its parent.

Calculator: changing order type changes its template. Historical template/price values must be retained; changing type on an existing calculated order needs the reset/history behavior in OPEN decisions.

Financial data: distinguish selling price, estimated cost, actual cost, customer payments and supplier settlements. Latest Orders rollback means the smaller three-card mockup is NOT an approved replacement. Full interaction requirements are preserved; see reference register and open layout decision.

## New order
Latest compact side-panel proposal is rejected. Keep the full creation experience.
Must support standalone vs project order, client selection, quick client creation without draft loss, type/calculator, quantity, team, deadline/urgent, description, previews/folders as applicable.
Project supplies its client relationship. Avoid silently moving financial history when changing standalone/project membership.
Final full New order layout must be confirmed because no reliable final screenshot is present in this package.
Do not reuse the invented background behind the quick-client modal.

## Projects
Project details: same three-column family; compact team/preview/folders/description, center child orders gallery/list with search/new order, right project pricing/shared payments/costs.
Child cards show work state and assignee, not independent customer payment status.
Project actual costs = child-order allocations + direct project allocations, counted once.
Full Orders rollback clearly applies to Orders/New order; whether project visual simplification remains accepted is OPEN, do not assume.

## Windows folders
Users paste local/network folder paths, with a separate filename field. Open folder opens Explorer at the directory only.
PROPOSED: evaluate an explicitly installed Windows protocol/helper because a normal web page cannot reliably open arbitrary Explorer paths. Do not fake a successful open, launch shell text, or expose unrestricted command execution.


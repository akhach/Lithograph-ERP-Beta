# Implementation status — Lithograph ERP beta

Last updated: 11 October 2026 (W9).

## Current slice

**W9 — Projects workspace: complete.** The Projects placeholder is a searchable, server-paged list. Authorized users can create a project in the full three-column workspace and open that workspace again for an existing project. Q-03 is resolved by A-PRJ-05 and A-PRJ-06 in decision-register revision 2.5. The simplified project layout stays rejected. Pricing, payments, calculators, reports, Explorer integration, and partner history were not added. No development projects were seeded. This is not production-ready.

Q-10 and Q-11 stay open. A cancelled child still blocks project finish, and the screen explains that block. Child orders are not reassigned between projects. P-27 stays a proposal. P3 is the next plan slice and was not started. W10 still waits on Q-23.

The development director was kept. A recount through the existing development context, while the Development API was already serving `lithograph_beta_dev`, read 1 user (`director`, active, normalized `DIRECTOR`), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 checklist items, 0 checklist assignments, 0 reference counters, 31 permissions, 31 Director role assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. That database has 12 applied migrations. The latest is `20261011172655_AddProjectFolderLinks`. `D:\LithographBetaFiles\dev` has 0 files. `GET /health/live` returned 200 `{"status":"Healthy","checks":[]}`. `GET /health/ready` returned 200 with the database check Healthy. The Development API is `http://localhost:5180`. The user's Vite server on `http://localhost:5173` was left running.

### List and creation

`GET /api/work/projects` requires `work.view_work`. Search matches the title, reference, and client name. Page size is 1–50; the screen asks for 20. Sort is newest first. Each row shows the title, client, the three child counts from A-PRJ-06, the deadline and urgency, and the assignee, including an inactive historical assignee. The reference stays secondary. Settlement stays `Payment tracking unavailable`. A missing view is 403. New project is shown only with `work.create_work`. Titles open `/projects/{id}`. Dashboard project cards in Awaiting payment open the same details route and stay non-draggable.

`POST /api/work/projects` goes through `CreateProjectWorkflow`. The project, active team, folder references, and image attachments commit together. The same idempotency key and payload replays one project. A different payload is `422 IDEMPOTENCY_KEY_REUSED` and does not reveal the reference. `GET /api/work/project-creations/{key}` returns that actor's committed project only when the actor still has `work.view_work`. Images stay temporary until that commit. The company time zone and default deadline time are applied. Quick client creation stays on the draft. Create project and Cancel use the full workspace.

### Details, children, and lifecycle

The header stays fixed (A-PRJ-05): prominent client, smaller title, secondary reference, deadline and flame at the right, Save, and the finish, reopen, and cancel actions the caller is allowed to use. Each column has its own scrollbar. The left column is the compact 2×2 team, the image carousel, folder links, and the growing description. The middle column switches child orders between gallery and list, searches them, and offers New order. Child cards show the first saved preview, work status, and assignee. The list has no images. Child orders have no customer payment status. The right column keeps Project pricing, Customer payments, Actual costs, and Supplier payments, with the messages `Project pricing not available yet`, `Shared customer payments not available yet`, and `Project costs not available yet`.

`GET /api/work/projects/{id}/orders` pages children on the server with the same 1–50 bound. The screen asks for 20. The finished, unfinished, and cancelled counts are for the whole project. A percentage, when the screen shows one, follows A-PRJ-06 and states that denominator. The list shows the three counts and says work progress is not payment or full completion. Opening a child stores the project view, search, and page in `projectReturn`. Coming back restores them. New order opens `/orders/new` with this project selected, the client derived, and the active team copied. An inactive project member is not copied. An existing child team is not overwritten when the project team changes. Unsaved project edits are confirmed before that navigation. Creating the child returns to the project and reloads its children. Reassignment between projects was not added.

Finish, reopen, and cancel reuse the existing work rules. Unfinished children block finish with `Finish the open orders in this project before finishing the project.` Cancelled children block finish with `This project has cancelled orders. Finishing it waits until cancelled-order completion is decided.` The screen also says cancelling the project does not cancel its orders, finishing it does not finish them, and no refund is recorded here. Adding or reopening unfinished work still clears a finished project mark. A stale save is 409. The draft stays, with `Someone else saved this record. Your changes were not applied.` Folder path and filename stay separate. Copy folder path copies the folder path only. Historical inactive team rows stay.

### Migration

`20261011172655_AddProjectFolderLinks` makes `work.folder_links.order_id` nullable, adds nullable `project_id`, index `work_folder_links_project_idx` on `(project_id, sort_order)`, check `work_folder_links_owner_ck` so exactly one of order and project is set, and restrict foreign key `FK_folder_links_projects_project_id`. It seeds nothing. The existing order foreign key stays. `Down` would fill a null order id with an empty Guid and was not run. The SQL was reviewed, then applied to the development database with `LITHOGRAPH_MIGRATION_TARGET=Development`. The recount above shows it as the latest applied migration. Tests apply it to `lithograph_beta_test` through the test fixture.

### W9 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174`, with file storage under the system temporary directory. Those processes were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` was run again after the work tests below and passed (1 test). The session's clients, employee, order type, and projects existed only on `lithograph_beta_test`.

| Check | Result |
|---|---|
| Migration | `20261011172655_AddProjectFolderLinks` is the latest of 12 migrations on `lithograph_beta_dev`. Development work tables stayed empty |
| `dotnet test --filter FullyQualifiedName~WorkTests` | Passed — 36, 0 failed, about 19 s. Includes list authorization and paging, atomic create with replay and rollback, child paging past the first page with an independent copied team, and a stale folder save |
| Frontend | `npm run typecheck` passed. `npm run lint` (`eslint . --max-warnings 0`) passed. `npm test` passed 23 files, 125 tests. `npm run build` (`tsc -b` then Vite) succeeded. The production build reports the existing chunk-size warning. The JS chunk is 791.39 kB, gzip 235.55 kB (`dist/assets/index-j43iu_HJ.js`) |
| Projects list | Search left Lobby refresh. The row showed the client, the three counts, `Payment tracking unavailable`, the deadline, urgency, and assignee BA. The reference stayed secondary |
| Create and preselect | The create workspace used Create project and Cancel. After the StrictMode reload, New order showed `PRJ-2026-000001 Lobby refresh. Client North Press`, Project order pressed, and Edit assignee. The inactive project member was not copied |
| Details | Lobby refresh showed 6 unfinished, 1 finished, and 1 cancelled, and `1 of 7 non-cancelled orders finished (14%). Cancelled orders are not in this percentage.` The right column used the unavailable messages above. Child list search `Cover` left one article and no child preview image |
| Navigation | A dirty title `Lobby signs` asked Stay or Leave. Stay kept it. Discard restored `Lobby refresh`. Cover's return path kept `view=list` and `q=Cover`. Order details used a Project back link to that path. The child order said payments are managed on the project |
| Lifecycle copy | Finish stayed blocked, and the page showed both existing block sentences. Cancel explained that orders are left as they are and that no refund is recorded |
| Scroll | At 1920×1080 the left column content was 935 px in an 825 px scroller. The middle and right columns fitted. At 1366×768 all three columns accepted `scrollTop` (80, 80, 79) while the page `scrollTop` stayed 0 and the header stayed at 52 px. `scrollWidth` matched `clientWidth` at both sizes |
| Development data | The recount above. The test database was returned to setup required |

Screenshots: `frontend/evidence/w9/list-1920.png`, `frontend/evidence/w9/list-1366.png`, `frontend/evidence/w9/create-1920.png`, `frontend/evidence/w9/create-1366.png`, `frontend/evidence/w9/details-1920.png`, and `frontend/evidence/w9/details-1366.png`. The checkpoint replaced the two project-details files. Their PNG headers are 1920×1080 (91,044 bytes) and 1366×768 (85,490 bytes). Headless Chrome captured them at those window sizes with device scale 1, against the isolated test database. Each file contains the header and all three columns. The list and create files from the earlier session remain 534×629.

### Limitations

The right column does not calculate a price, a payment, or a cost. Work progress is not a payment state and is not project completion (A-CMP-03, A-PRJ-06). Q-10 still blocks finish when a child is cancelled, and Q-11 still blocks moving an order between projects. Copy folder path was covered by the folder-link component test; the browser session did not exercise the clipboard. Attaching one file id to a second owner returns an unhandled unique-constraint failure from `work_image_attachments_file_uq`. The screen does not offer that action. A same-file retry is not a supported save. Not production-ready.

W8's normal-mouse drag still has no `drop` event from Chrome's debugging mouse release. That check remains pending. The drag-event drop recorded under W8 does not complete it.

## W8 — Orders dashboard moves: complete

**W8 — Orders dashboard moves: complete.** An authorized user can drag an unfinished, non-cancelled order between eligible gallery columns, or use the same rules from a compact Move action on a gallery card or a list row. The command is `POST /api/work/orders/{id}/move`. It sends the version, the group mode, the target, and a deadline only when the user confirmed one. It does not send images, checklist, team, or description. Deadline moves and status moves do not change each other (A-ORD-20, A-ORD-21). Q-08's drag targets are resolved. No migration was added. No project details, calculator, pricing, or finance was added. No rows were written to the development database. This is not production-ready.

Q-10, Q-11, Q-12, and Q-23 stay open. Q-03 was later resolved (A-PRJ-05, A-PRJ-06). P-27 stays a proposal. W9 later added the projects workspace.

The development director was kept. A recount after the Testing API was stopped, and before the Development API was started again, matched the W7 figures: 1 user (`director`, active, normalized `DIRECTOR`), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 checklist items, 0 checklist assignments, 0 reference counters, 31 permissions, 31 Director role assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. `D:\LithographBetaFiles\dev` is empty. The latest migration is still `20261011130801_AddWorkChecklist`. The Development API was started again with `dotnet run --project src/Lithograph.Api/Lithograph.Api.csproj --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Move rules

Gallery cards for unfinished orders can be dragged. Project cards, finished orders, and cancelled orders cannot. The Move button is on those same unfinished orders in the gallery and in the list, and it is available to the keyboard. In progress off has no move controls. A same-group drop or menu choice changes nothing and does not reorder the column. Cancelling a date picker changes nothing.

Deadline mode can turn urgency on without changing the deadline, set Today from the preserved time or the company default, or clear both deadline and urgency. Today asks for a remaining time when that preserved time has already passed. Next 7 days, Later, and Past deadline open a picker and clear urgency only after confirmation. The server checks the company time zone and its own clock again. A choice that would land in a different group is rejected and the order stays where it was. Status mode can set Needs clarification, Pricing, In production, or On hold, and leaves the deadline and urgency alone. Awaiting payment and Work finished · Payment pending are never drop targets. The dashboard cannot finish, reopen, cancel, pay, or complete work.

`work.edit_work` is required. A reader is 403. An anonymous call is 401. A project id, a finished order, and a cancelled order are rejected. A stale version is 409 and does not overwrite the other edit. A lost response is reconciled with a read before one retry, and it is not reported as saved when the read cannot confirm it. A committed change writes one activity line.

After a successful move the affected list reloads. Search, filters, group mode, and column scroll positions stay. The order takes whatever place the existing sort and page size give it. A refresh that arrives while a drag or a picker is open is held until that interaction finishes.

### W8 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing, setup required before the session) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. Test file storage stayed under the system temporary directory and was removed afterwards. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed before the session and again after the Testing API and port 5174 Vite server were stopped. The session created the director, a view-only user, Brochure, North Press, and the screenshot orders only on `lithograph_beta_test`. Chrome saved the screenshots below. The user's Vite server on port 5173 was left running. The Development API is back on `http://localhost:5180`.

| Check | Result |
|---|---|
| Migration | None. The latest migration remains `20261011130801_AddWorkChecklist` |
| `dotnet test` DashboardMoveTests | Passed — 16, 0 failed |
| `dotnet test` WorkDashboardMove | Passed — 4, 0 failed. Covers deadline targets, a choice that would change group, status-only changes, payment targets, projects, finished and cancelled orders, view-only and create-only callers, anonymous 401, a stale version, and one activity line |
| Frontend after the invalid-drop correction | `npm run lint` (`eslint . --max-warnings 0`) succeeded. `npm test` passed 19 files, 117 tests. `npm run build` (`tsc -b` then Vite) succeeded. The production build reports the existing chunk-size warning. The JS chunk is 761.07 kB, gzip 230.08 kB (`dist/assets/index-BZpASBuC.js`) |
| Direct API | Anonymous move 401 `UNAUTHENTICATED`. View-only move 403 `FORBIDDEN`. A project id is 404. A finished order returns `Finished work cannot be moved from the dashboard.` Awaiting payment and Work finished · Payment pending return their rejection sentences |
| Keyboard Move | Passed. Catalog cover moved to Urgent, stayed on No deadline, and showed the urgent indicator. The address stayed `/` |
| Drag targets | Passed. Valid columns and the payment-pending subsection were marked during the drag. The Later column scrolled from 0 to 216. The Later picker opened at 19 Oct 2026, 18:00. Cancel left the order in No deadline and did not post |
| Today, past, and same group | Passed. 01:00 today showed `Choose a time later today. This deadline would not stay in Today.` and did not post. 22:15 saved while the server clock was `2026-10-11T16:53:56Z` in Asia/Yerevan. Past deadline saved 10 Oct 2026, 12:00 and cleared urgency. Choosing the current group and cancelling Next 7 days did not post |
| Status | Passed. On hold kept 18 Oct 2026, 18:00 and the urgent indicator. Spring catalog sat under Awaiting payment with no Move control. Finished poster and Cancelled insert had no Move control |
| Navigation | Passed. Enter on the Catalog cover title opened `/orders/01a12bcc-01e5-7f02-ba2e-49ceb62ea840`. Back returned to the dashboard. The Move button is the element under the pointer, so the stretched title link does not cover it |
| Viewports | `gallery-1920.png` is 1920×1080. `gallery-1366.png` and `viewer-1366.png` are 1366×768. At 1366 the page `scrollWidth` was 1366 and all six columns were present. A view-only sign-in showed zero Move buttons |
| Development data | The recount above. The test database was returned to setup required |

Screenshots: `frontend/evidence/w8/gallery-1920.png`, `frontend/evidence/w8/moved-urgent-1920.png`, `frontend/evidence/w8/picker-later-1920.png`, `frontend/evidence/w8/list-1920.png`, `frontend/evidence/w8/status-1920.png`, `frontend/evidence/w8/gallery-1366.png`, and `frontend/evidence/w8/viewer-1366.png`.

The pointer drag marked targets and scrolled the destination column. Chrome's debugging mouse release ended that drag without a `drop` event, so the check completed the drop with the browser's drag-event input. Keyboard Move, the picker, and the title used key events. The lost-response and stale-version behavior was covered by the frontend and integration tests, not by dropping a live response in the browser.

### Limitations

The six columns are narrow at 1366×768, and secondary lines wrap inside the cards. The page does not add a horizontal scrollbar. In progress off has no move controls. A same-group drop does not ask to reorder. The dashboard still cannot finish, reopen, cancel, pay, or complete work, and it cannot show a settled payment state until the settlement reader can return one. Not production-ready. W9 later added the projects workspace. The pointer-drag limitation in the W8 checks is unchanged.

## W7 — New order: complete

**W7 — New order: complete.** Authorized users can open a full New order workspace from the Orders toolbar or from `/orders/new`. It reuses the Order details layout (A-NEW-05). The compact drawer stays rejected (A-NEW-01). After a successful create, the saved order's details open. A follow-up adds safe retry recovery and an optional company contact person on New order and Order details. A later close distinguishes an ordinary validation failure from `IDEMPOTENCY_KEY_REUSED`, stops retries after a payload mismatch, and opens the committed order only through an authorized lookup. No dashboard drag-and-drop, project details, project-creation screen, calculator, pricing, or finance was added. No migration was added. No example orders, clients, or order types were written to the development database. This is not production-ready.

Q-02 is resolved by A-NEW-05. Q-10, Q-11, Q-12, and Q-23 stay open. W8 later resolved the drag-target part of Q-08 (A-ORD-20, A-ORD-21). P-27 stays a proposal.

Needs clarification is the implementation default for a new order's work status. Quantity defaults to 1. Those are not decision-register rules. Finished, Completed, and Cancelled are not offered at creation. When a date is chosen, the time starts as the company default deadline. No date means no deadline.

The development director was kept. W7 adds no permissions, so catalog synchronization did not append an access-history row. The retry, contact-person, and reused-key changes also added none. A recount after this close, before the Development API was started again, matched the earlier figures: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 checklist items, 0 checklist assignments, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The development file directory `D:\LithographBetaFiles\dev` is empty. The latest migration is still `20261011130801_AddWorkChecklist`. The Development API was started again with `dotnet run --project src/Lithograph.Api --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Entry

The Orders toolbar shows New order only when the user has `work.create_work`. The route is `/orders/new`, registered before `/orders/:orderId`. Returning to Orders uses the stored dashboard address and does not change its filters. A successful create goes to `/orders/{id}`. The Orders page loads again when it is opened, so the new order appears in whatever group the current filters already show.

### Client, project, and type

Standalone orders use the existing paged client selector and the existing New client dialog. Create & select keeps the rest of the draft. When that command creates a representative, the draft selects that contact as well as the company. A client created that way stays a partner if the order draft is later cancelled.

A project order searches open projects with `GET /api/work/eligible-projects`. Cancelled projects are excluded. A finished project can be chosen, and the page says that creating the order returns it to production. That reopen behavior already existed and was not changed. The search matches the title, reference, or client name, is paged, and uses page size 1–50 (the page uses 20). No match says `No open project matches that search.` The client is shown read-only from the project. The project's active team is copied as the starting team. Inactive people are not copied, and the page says so. An authorized user can then change that order's team.

Switching kind or project still asks before it replaces a chosen client or team. Title, images, checklist, folders, description, deadline, quantity, type, and status stay. A selected contact person also stays. If that person is not linked to the new client, the page says the contact must be cleared or replaced, and create or save stays blocked until it is.

A company customer, including a project order's company, can have an optional contact person. The control is in the header. An individual customer hides it, because that person is already the client. Eligible contacts come from `GET /api/work/company-contacts`, which allows `work.edit_work` or `work.create_work` and refuses a view-only caller. The search is active contacts of that company, paged at 1–50 (the page uses 20), and does not require a personal Client role. The company remains the customer. The representative is stored on the order's existing `RepresentativeContactId` and does not change payments, history, or client identity. A project order uses the project's company only to decide who is eligible. It stores its own representative and does not copy one from the project. A new or changed selection must be an active contact of the current company. A selection already stored stays readable after the contact becomes inactive or moves to another company, and saving the order does not rewrite it. Order details shows the same control. A representative change is included in the order's update activity. Creating an order with one records `Representative set.` on the created line. There is no contact order-history screen.

New orders offer active order types only. If none exist, the page says an order type must be configured and, for a user with `work.manage_order_types`, links to Settings → Order types. That settings page lists, creates, edits, and activates types through the existing API. It does not install types and has no calculator field.

### One create

`CreateOrderWorkflow` saves the order, reference number, team, folders, checklist, image attachment rows, and the optional representative in one transaction. Temporary images are uploaded through Files first. A failure leaves no order and no attachment change, and it does not delete uploaded bytes. The same idempotency key and the same request replay the one order. A different payload with that key returns 422 and does not create another order. Payload matching and authorization are unchanged.

The page keeps one key for the visit and does not mint another after a failure. A definite rejection, including validation and a rolled-back conflict, leaves the key unused. The user can correct the draft and submit it with that same key. A whitespace title on an unused key is `400 VALIDATION_FAILED`. That is not a reused key.

`IDEMPOTENCY_KEY_REUSED` is the 422 for a payload mismatch: the same actor, command `work.create_order`, and key were already committed for a different payload. The create response contains no order id or reference, and nothing new is executed. The page does not POST that body again. It calls `GET /api/work/order-creations/{key}` once. The lookup reads only that actor's committed row for that command and key. It does not compare fingerprints and does not return another user's result. `work.view_work` is checked again before any id is returned. A match returns the id, reference, and version. The page opens that order, keeps later draft edits unsaved, and says which reference was already saved. Another user, including one who can view work, receives 404 `This save could not be matched to an order.` and the message does not contain the reference. The creator, after view is removed, receives 403 and the message does not contain the reference. An anonymous call is 401. A pending or missing row, or an order that can no longer be read, uses the same 404. The page then says `The saved order could not be found. Recovery did not succeed.` and disables Create order. A 403 says the order cannot be opened with current access and also says recovery did not succeed. A lost lookup response says the saved order could not be checked. The button becomes `Check the saved order` and repeats only the GET. Another 422, such as `UNSUPPORTED_OWNER`, stays an ordinary rejection, so a corrected draft can still be sent with the unused key.

A lost response, a timeout, a server error, or `IDEMPOTENCY_IN_PROGRESS` is uncertain. The page keeps the submitted body and asks for `Retry the original save`. That retry sends the original body and key, even if the draft was edited afterwards. If the original committed, the saved order opens. Later edits stay in the order draft and are not saved yet. A later client or project change is called out because the saved order cannot apply it. If that replay itself returns `IDEMPOTENCY_KEY_REUSED`, the page stops posting and uses the lookup above. It does not claim recovery succeeded when the lookup fails, and it does not create a second order. Project children say `Payments are managed on the project.` There are no prices and no payment controls. The calculator space still says it is not available yet.

`GET /api/work/assignment-candidates` now allows `work.edit_work` or `work.create_work` (`work.assign_team`). A view-only user is still refused. Image lifecycle during create allows the same pair of work permissions. The update path still requires `work.edit_work` before it changes images.

### Shared corrections

Checklist and assignment checkboxes use the shared theme primary color. Discard on Order details and Cancel on New order are outlined. The unsaved-changes sentence is shown only while the draft is dirty.

### W7 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. Test file storage stayed under the system temporary directory and was removed afterwards. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed before the follow-up session and again after the Testing API and port 5174 Vite server were stopped. The follow-up created the director, Brochure, North Press, Fresh Press, one employee, one individual, one project, and the company contacts only on `lithograph_beta_test`. Headless Chrome saved the screenshots below at the requested pixel sizes. The user's Vite server on port 5173 was left running. The Development API is back on `http://localhost:5180`.

| Check | Result |
|---|---|
| Migration | None. The latest migration remains `20261011130801_AddWorkChecklist` |
| `dotnet test` UnitTests | Passed — 163, 0 failed, 0 skipped |
| `dotnet test` IntegrationTests | Passed — 108, 0 failed, 0 skipped. Includes `CreateOrder_ReusesTheKeyAfterARejectedCreate`, `Representative_SelectsACompanyContact_AndKeepsAnOldSelection`, and `QuickCreate_AssignsClientAndActive_AndSavesTheRepresentativeAtomically`. The earlier atomic-rollback and concurrent-retry facts passed in the same run |
| Frontend | `npx eslint . --max-warnings 0` and `npm test` (98 passed) succeeded. `npm run build` (`tsc -b` then Vite) succeeded. The production build reports the existing chunk-size warning. The JS chunk is 745.03 kB, gzip 225.48 kB (`dist/assets/index-Cj6DZYRi.js`) |
| Rejected create, then a correction | Passed in the integration test and the New order component test. A blank title is rejected and does not consume the key. The corrected draft creates one order with that same key |
| Lost response | Passed in the New order component test, which mocks a network error. After that mock, editing the title and choosing retry sends the original body twice with the same key, opens that order, and keeps the later title in the unsaved draft. That component test is not the browser drop below |
| Company contact without a Client role | Passed. The integration test selects Nareh Desk, confirms the contact is not a client, and rejects a contact of another company. An inactive contact and a contact later moved to another company stay readable and are not rewritten by an unrelated save |
| Browser: empty order types | Passed. Settings → Order types said no types are installed and `No order types yet.` Creating Brochure made it available on New order |
| Browser: standalone and quick-create | Passed. Choosing an individual hid the contact selector. North Press contact search reached page 2. New client created Fresh Press with representative Ani Rep and left the title, checklist item, deadline, and quantity in place. The screenshot shows Contact person Ani Rep |
| Browser: project order | Passed. `PRJ-2026-000001 Catalog binding` shows client North Press. The previous representative was reported as not linked, then cleared and replaced with Nareh Desk from page 2. Customer payments said `Payments are managed on the project.` |
| Earlier leave guard and dashboard | The earlier W7 browser session passed Cancel, the unsaved-changes prompt, and both created orders on the dashboard. This follow-up did not repeat those two walks |

Screenshots: `frontend/evidence/w7/order-types-empty-1920x1080.png`, `frontend/evidence/w7/new-order-standalone-1920x1080.png`, `frontend/evidence/w7/new-order-standalone-1366x768.png`, `frontend/evidence/w7/new-order-project-1920x1080.png`, and `frontend/evidence/w7/new-order-project-1366x768.png`. Those screenshots are from the contact-person follow-up. They are not the dropped-response check.

The full UnitTests, IntegrationTests, and frontend suites in the table above were run before the reused-key lookup. This close did not rerun them.

### Reused key and a dropped create

`CreateOrder_ResolvesAReusedKeyWithoutRevealingAnotherActorsOrder` passed (1 test). An unused key with a whitespace title returned `400 VALIDATION_FAILED`. The same key then created one order. The same key with a different title returned `422 IDEMPOTENCY_KEY_REUSED`, and that error did not contain the reference. The creating director's lookup returned that order's id, reference, and version. A different user with only `work.view_work` received 404 and no reference. The creator, signed in with only `work.create_work`, received 403 and no reference. The director could not read the other user's key. An anonymous call received 401. The database had two orders only because the second actor used a different key. The mismatched key did not add one.

The frontend classification and New order tests passed: 2 files, 13 tests. `400 VALIDATION_FAILED` and `422 UNSUPPORTED_OWNER` are rejections. `422 IDEMPOTENCY_KEY_REUSED` is the reused-key case. A mocked network loss followed by that 422 calls the lookup once, opens the returned order, and holds the edited title. A lookup 404 shows `The saved order could not be found. Recovery did not succeed.` and disables Create order. These are component tests, not the browser session.

Browser evidence used a Testing API on `http://127.0.0.1:5181`, Vite on `http://127.0.0.1:5174`, and headless Chrome at 1366×768. Chrome paused `POST /api/work/orders` after the response and aborted one `201` with `ConnectionAborted`. The page showed `Retry the original save`. The title was changed to `Reception cover extra`, and that retry opened `/orders/01a12b95-5a97-73a8-80d9-f6e8e660c4dd`. The saved title stayed `Reception cover`. The field showed `Reception cover extra`. The notice said the order was created from the original save and that later edits were not saved yet. The in-progress list total was 1, and its only reference was `ORD-2026-000001`.

After that recovery, the same viewport was measured on a newly filled New order form: North Press, contact Nareh Desk, type Brochure, quantity 4, and deadline 2026-10-20. The header contained 15 controls, including the title, Create order, Cancel, project, contact, type, status, quantity, deadline date, deadline time, and Urgent. No pair overlapped by more than 1 px. None was clipped or outside the viewport. The header ended at 257 px. No header CSS was changed. The Testing API, the port 5174 Vite server, and that Chrome session were then stopped. Test file storage under the system temporary directory was removed. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` passed and left `lithograph_beta_test` setup-required. Port 5173 stayed up.

### Limitations

The calculator space is still unavailable. Project children do not collect payments. W7 did not add a project-creation screen. There is still no contact order-history screen. Needs clarification and quantity 1 are implementation defaults. A finished project can be selected, and creating its child still reopens the project. Inactive project members are not copied. A client or project edit made after an uncertain create, or after a reused key is opened, is explained and is not applied to the saved order. Other later edits stay in the unsaved draft. If the committed order cannot be matched, or view was removed, recovery did not succeed, the draft stays, and Create order stays disabled. A new key is not minted. Not production-ready. W8 later added dashboard moves. W9 later added the projects workspace after Q-03 was resolved (A-PRJ-05, A-PRJ-06).

## W6 — Nested checklist: complete

**W6 — Nested checklist: complete.** An order can store a manual checklist tree in the middle column of Order details, above Activity. Each item has text, a completed flag, an optional parent, a sibling sort order assigned by the server, employee assignments, notes, a folder path, and a separate filename. Completing a row does not complete its parent or its children. Completing every row does not finish the order or record a payment (A-CMP-04). Checklist edits, including the checkbox, stay in the existing order draft until Save and are committed with the other order changes. No checklist templates, automatic tasks, New order screen, project details, calculator, finance, or dashboard drag-and-drop were added. No example orders or employees were written to the development database. This is not production-ready.

Q-10, Q-11, Q-12, and Q-23 stay open. Q-02 was still open at the end of W6. W7 later resolved it (A-NEW-05). P-27 stays a proposal.

The development director was kept. W6 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged except for the new empty checklist tables: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 checklist items, 0 checklist assignments, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The development file directory `D:\LithographBetaFiles\dev` is empty. The latest migration is `20261011130801_AddWorkChecklist`. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Checklist

`work.checklist_items` belongs to one order. `work.checklist_assignments` links an item to an employee and grants no permission. A present `checklist` array on an order save replaces that order's tree. Omitting `checklist` leaves the saved tree in place. An empty array removes every item. At the end of W6, create order ignored a checklist. W7 saves a checklist supplied when the order is created. The server assigns sibling order from each item's position among its siblings and does not trust a client sort value. It rejects an empty id, a duplicate id, an id that belongs to another order, a parent that is not in the submitted set, a self-parent, and a cycle. New assignments must be active employees. An assignment already stored on that same item may remain when the employee is later inactive. A person cannot be assigned to one item twice.

Removing a saved item nulls its parent link, removes its assignments, flushes, and then deletes the item, all inside the order-save command, so the restrict self-reference is not violated. An unchanged tree does not bump the order version and does not write activity. A changed tree writes one activity summary that includes `checklist`. When a previously saved item is absent, that same summary also includes `removed checklist items`. Checkbox edits and other keystrokes are not logged until Save.

### Progress

Progress is `completed of total`. Every checkbox row counts once, including nested rows and rows that are collapsed. The empty state is `No checklist items.` with progress `0 of 0`. The per-group counts in the design reference are not this rule.

### Order details

The middle-column placeholder is the checklist. A collapsed row shows the checkbox, the text, and up to four 18 px assignee initials, then `+N`. The checkbox changes completion only. The row body expands or collapses notes, assignments, folder path, filename, and nested items. Add, add sub-item, edit, move earlier, move later, and remove do not toggle completion or expansion. Nested rows indent 12 px per level. The notes field grows with its text and has no scrollbar. Assignments wrap. The middle column is the only scrollbar. A row that has children asks `Remove this item and every nested item under it from the draft? Nothing is deleted until you save.` Cancel leaves the draft unchanged. A leaf row is removed from the draft without that dialog. Discard restores the saved tree. A stale save keeps the draft and uses the existing conflict banner.

New assignment choices come from `GET /api/work/assignment-candidates`, which at the end of W6 required `work.edit_work` and lists active employees. W7 also allows `work.create_work`. An inactive employee who is already assigned stays visible and is labeled inactive. A reader with `work.view_work` can expand the saved notes, path, filename, and assignee names. The checkbox and the editing controls are unavailable, and that reader cannot call the candidate list. Copy folder path copies the folder path only and says `Folder path copied. Explorer was not opened.` It does not append the filename (A-FLD-01, Q-23).

### Technical limits

These are technical defaults, not decision-register rules. A checklist can have at most 100 items. Nesting can be at most 8 levels, counting the root as level 1. Text is at most 200 characters. Notes are at most 2,000 characters and may contain line breaks; other control characters are rejected. The folder path is at most 500 characters. The filename is at most 200 characters and cannot contain `\` or `/`. An item can have at most 20 assignments. The API returns those limits as checklist validation errors.

`Work:MaxImages` in `appsettings.json` is 20. Startup rejects a value outside 1 to 500. That cap is independent of the 20-folder-link cap. The preview says how many images the current cap allows. The file lifecycle is unchanged.

### Migration

`20261011130801_AddWorkChecklist` creates `work.checklist_items` and `work.checklist_assignments` only. Item columns are id, order id, nullable parent id, sort order, text, completed, notes, folder path, and filename. Assignment columns are id, checklist item id, and employee id. Checks reject a self-parent, a negative sort order, empty or over-long text, notes, paths, and filenames, control characters in text and paths, and `\` or `/` in a filename. Notes may contain newlines. Foreign keys are restrict: items to orders, parent items to items, assignments to items, and assignments to `people.employees` (`checklist_assignments_employee_id_fkey`, with no navigation). Assignments are unique per item and employee. Indexes cover `(order_id, parent_id, sort_order)`, parent id, and employee id. The migration seeds nothing. The SQL was reviewed before it was applied with `LITHOGRAPH_MIGRATION_TARGET=Development`. The command applied only this migration. The test database received it through the integration-test fixture. `Down` drops assignments, then items.

### W6 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory and was removed afterwards. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director, company, three employees, and one standalone order were created only on `lithograph_beta_test`. One employee was then deactivated. Headless Chrome saved the screenshots below at the requested pixel sizes. The Testing API and the port 5174 Vite server were stopped afterwards. The integration suite was rerun, and `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed again and returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | `20261011130801_AddWorkChecklist` applied to the development database only by the migration command. `Up` creates the two checklist tables and nothing else |
| `dotnet test` UnitTests | Passed — 163, 0 failed, 0 skipped. Includes sibling sort with independent completion, rejected self-parents, cycles, missing parents, duplicate people, slashed filenames, depth, and item count, and an image cap of 2 that is independent of the folder-link cap |
| `dotnet test` IntegrationTests | Passed — 101, 0 failed, 0 skipped. Includes `Checklist_SavesNestedRows_WithoutFinishingOrPaying`, `Checklist_RejectsCyclesSelfParentsAndOtherOrders`, `Checklist_RollsBackWithTheOrder_AndKeepsAStaleDraftOnTheServer`, and `Checklist_ShowsPermittedContent_AndRejectsReadersWhoCannotEdit` |
| Frontend | `npm run lint` (`eslint . --max-warnings 0`) and `npm test` (84 passed) succeeded. The first `npm run build` then failed in `Checklist.test.tsx` because a mock call was read as an empty parameter list. That assertion was typed and the checklist tests were rerun (11 passed). `npm run build` (`tsc -b` then Vite) then succeeded. The production build reports the existing chunk-size warning. The JS chunk is 708.02 kB (`dist/assets/index-WRleUFk1.js`) |
| Nested editing | Passed in the browser on the isolated order. The expanded parent showed notes, one active assignee, the folder path, a separate filename, and a nested child with its own avatar. A long sibling wrapped and showed the inactive assignee. Progress read `1 of 11` after the parent checkbox. The child stayed incomplete |
| Checkbox and row | Passed. Clicking the parent checkbox checked it and did not reveal the child. Clicking the row kept the check and expanded the details. Space on a focused later checkbox checked that row and left it collapsed |
| Copy folder path | Passed for the string given to `navigator.clipboard.writeText`: it was the folder path and did not include the filename. The notice was `Folder path copied. Explorer was not opened.` Headless `readText` returned an empty string, so the clipboard contents were not read back |
| Scrolling | Passed at 1366×768. The checklist region reported `overflow-y: visible`. The middle column scrolled. The left column did not. The order header stayed at the top of the content area |

Screenshots: `frontend/evidence/w6/order-details-1920x1080.png` and `frontend/evidence/w6/order-details-1366x768.png`. Both show the nested row, the expanded parent, assignee initials including the inactive employee, and the long wrapping item.

### Limitations

Assignments do not grant permissions. Projects have no checklist. There is no checklist template and no automatic task. The 100-item and 8-level limits are technical. A headless browser did not return the copied folder path from `readText` even though the page recorded the path passed to `writeText`. Not production-ready. W7 later added New order.

## W5 — Order and project images: complete

**W5 — Order and project images: complete.** Orders and projects can store an ordered list of image attachments. Work owns the order of those attachments. Files owns the bytes and the file lifecycle, using the existing JPEG, PNG, and WebP checks and the 10,485,760-byte limit (A-FIL-01…05). Reading an image requires permission to view its owning order or project. Changing the list requires `work.edit_work`. Adding a file also requires `files.upload`, and the file must be that caller's temporary upload. The generic file owner endpoints cannot attach or detach an order or project image. Employee photos and other file formats were not added. No example files or orders were written to the development database. This is not production-ready.

Q-10, Q-11, Q-12, and Q-23 stay open. P-27 stays a proposal. W6 later added nested checklists.

The development director was kept. W5 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged except for the new empty image table: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 image attachments, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The development file directory `D:\LithographBetaFiles\dev` is empty. The latest migration is `20261011115236_AddWorkImageAttachments`. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Attachments

`work.image_attachments` stores one row per image: the file id, exactly one of order id or project id, and a sort order. The file id is unique. Both owner foreign keys and the file foreign key are restrict. A present `images` array on save replaces that ordered set. Omitting `images` leaves the saved set in place. An empty array removes every attachment. The same file cannot be listed twice. Empty ids are rejected. More than the configured image maximum is rejected. The default is 20 (`Work:MaxImages`), a technical limit independent of the 20-folder-link cap. The decision register does not set an image maximum. W6 records that configuration and the limit message. The file lifecycle is unchanged. At the end of W5, create order and create project ignored an image list. W7 saves images supplied when an order is created. Create project still ignores an image list. Reordering files that stay attached updates their sort order in place. Removed files become retained and keep their bytes. Added files move from temporary to attached in the same command, after the work rows are saved. A lifecycle fault rolls the order version and the file changes back together. A referenced file cannot be deleted, and cleanup does not remove it. Another user's temporary file cannot be attached. The public `POST` and `DELETE` `/api/files/{id}/owner` routes deny owner types `order` and `project`.

### Order details preview

The compact W4 workspace is unchanged around the new preview. The preview sits under the team grid and above the folder links. It shows one image at a time, with Previous, Next, a count such as `2 of 3`, and Add, Earlier, Later, and Remove. The stage is 104 px high. The image uses `object-fit: contain` on a checkerboard, so a transparent PNG keeps its shape and its transparent pixels. Add accepts several JPEG, PNG, or WebP files. The controls have accessible names that include the image number. Upload progress reads `Uploading 1 of N…`. A completed upload says `Image added.` or `N images added.` A rejected file or a failed upload shows the validation or upload message, and a local rejection does not call the upload API.

### Clipboard

The paste handler is on the preview only. There is no document-level paste listener. Text pasted into the description stays in the description. The same paste timestamp is claimed once, so one paste event cannot start two uploads. The preview does not call `navigator.clipboard.read()`. If the browser refuses the clipboard, the page does not report that an image was added.

### Draft and save

Uploads are temporary files first. Additions, removals, and order changes stay in the order draft until Save. Discard restores the saved attachments and does not delete the abandoned temporary files; those follow the existing temporary-file cleanup. A 409 or a failed lifecycle write keeps the draft and leaves the saved images and their order in place. An older session draft that has no `images` field keeps the saved images. An explicit empty list is a real removal. Save sends the draft file ids in order and commits them with the other order changes.

### Dashboard

The first saved image is the only image on that order's gallery card. `previewFileId` is selected inside the existing orders query, not by a request per card. Cards load that image with `loading="lazy"` and `object-fit: contain`. A card with no file says `No image yet`. A file that fails to load says `Image unavailable`. Reordering and saving changes which file the card uses. The list has no image column. Project cards do not show an image, including when a project has saved images.

### Projects

Projects use the same attachment table, owner policy, and save workflow. W9 later added the projects list, creation workspace, and project details on that attachment table.

### Migration

`20261011115236_AddWorkImageAttachments` creates `work.image_attachments` only: id, nullable order id, nullable project id, file id, sort order, the one-owner check, the non-negative sort check, restrict foreign keys to `work.orders`, `work.projects`, and `files.stored_files`, a unique index on `file_id`, and non-unique `(order_id, sort_order)` and `(project_id, sort_order)` indexes. It seeds nothing. The SQL was reviewed before it was applied with `LITHOGRAPH_MIGRATION_TARGET=Development`. The command applied only this migration. The test database received it through the integration-test fixture. `Down` drops the table.

### W5 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director, company, project, and order were created only on `lithograph_beta_test`. Headless Chrome saved the screenshots below at the requested pixel sizes. The Testing API and the port 5174 Vite server were stopped afterwards. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed again and returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | `20261011115236_AddWorkImageAttachments` applied to the development database only. `Up` creates `work.image_attachments` and nothing else |
| `dotnet test` UnitTests | Passed — 154, 0 failed, 0 skipped |
| `dotnet test` IntegrationTests | Passed — 97, 0 failed, 0 skipped. Includes `OrderImages_SaveReorderPreviewAndKeepReferencedBytes`: upload, reorder, the gallery preview query, an omitted image list left in place, stale 409, an injected lifecycle failure that rolls back, another user's temporary file rejected, project images stored with a null project-card preview, attached bytes kept through cleanup, and a removed file becoming retained |
| Frontend | `npm run lint` (`eslint . --max-warnings 0`), `npm test` (78 passed), and `npm run build` (`tsc -b` then Vite) succeeded. The production build reports the existing chunk-size warning. The JS chunk is 697.37 kB (`dist/assets/index-Ct21Af-W.js`) |
| Preview placement | Passed. On the isolated order the Owner label, the Images heading, and Folder links measured tops 172, 276, and 445. The preview stage measured 104 px |
| Upload, reorder, save | Passed. Three real PNGs were added through the file control. Save stored them. Moving the first image later and saving made the former second image first. The gallery card changed from 320×80 to 80×240, and the project card stayed image-free |
| List | Passed. After switching to List, the order title remained a link, the project title remained a heading, and no `/api/files/` image was in the page |
| Draft and stale save | Passed. Removing an image before Save left the stored three file ids unchanged, and Discard restored `1 of 3`. A separate title save made the open draft stale. The following image save showed "Someone else saved this record. Your changes were not applied." and left the stored order and file ids in place |
| Keyboard and description paste | Passed. Focusing the preview and pressing ArrowRight moved `1 of 3` to `2 of 3`. ArrowRight in the description left the count there. A real `Ctrl+V` of text, after `navigator.clipboard.writeText` succeeded, inserted the text into the description and did not upload an image. A synthetic image paste event dispatched on the description did not upload. Discard restored the saved description |
| Image clipboard | Passed on a second headless attempt. The first attempt granted clipboard permission and `navigator.clipboard.write` failed with `NotAllowedError` ("Document is not focused."). That attempt did not add an image. With clipboard permission and focus emulation, the write succeeded and `Ctrl+V` on the focused preview added one image: the count became `of 4`, the notice was "Image added.", and there was no alert. That paste was not saved. The Vitest paste tests dispatch synthetic paste events and are not this browser paste |

Screenshots: `frontend/evidence/w5/order-details-1920x1080.png`, `frontend/evidence/w5/order-details-1366x768.png`, `frontend/evidence/w5/gallery-1920x1080.png`, `frontend/evidence/w5/gallery-1366x768.png`, and `frontend/evidence/w5/list-1920x1080.png`.

### Limitations

There is no image editor, no non-image attachment, and no employee photo. Project details, the calculator, payments, and New order were not built in W5. W6 later added the checklist. The 20-image cap is the configurable `Work:MaxImages` technical default, independent of the folder-link cap. A headless browser can block clipboard image writes until the document is focused; the first attempt did. Not production-ready.

## W4 — Order details workspace: complete

**W4 — Order details workspace: complete.** Gallery cards and list titles for orders open the full Order details workspace. Project entries stay on the dashboard and do not open an order route. Project details remain deferred. The workspace uses the approved full layout: a fixed compact header and three independently scrolling columns. A layout correction then made the team and folder links compact and set the header action hierarchy. The calculator and financial information stay reserved with explicit unavailable states. The checklist was reserved in W4; W6 later filled it. The image area was reserved in W4; W5 later filled it. The simplified financial-card layout was not used. No prices, zero balances, or payment controls were added. No example orders or employees were written to the development database. This is not production-ready.

Q-10, Q-11, Q-12, and Q-23 stay open. Q-23 is the Explorer helper; until it exists, folder links offer Copy folder path and say that Explorer was not opened. P-27 stays a proposal. W5 later added order and project images.

The development director was kept. W4 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged except for the new empty folder table: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 folder links, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The latest migration is `20261011102718_AddOrderFolderLinks`. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Workspace

Order titles in the gallery and the list are links to `/orders/{id}`. A direct URL opens the same page, and browser Back returns to Orders. Search, filters, grouping, page, and view live in the Orders URL, so Back restores them. Gallery column scroll is stored for a query when a column actually overflows; the isolated W4 dashboard groups did not overflow, so that restore was not exercised. At the time of W4, project cards and list titles were headings, not links (A-DET-01). W9 later links those dashboard project titles to `/projects/{id}`.

The header stays outside the three column scrollers (`data-scroll="details-column"`). It shows the client, an editable title, the standalone or project relationship as text, the reference, order type, work status, quantity, the deadline, and the urgency flame. The deadline and flame stay together at the far right. Save is the contained primary action and is enabled when the draft is dirty. Finish work and Reopen work are outlined secondary actions. Cancel order is an outlined danger button. Those three stay disabled while the draft is dirty, with the sentence "Save or discard changes before finishing, reopening, or cancelling this order." Finish still sends no reason. Reopen and cancel require a reason. Client, kind, and project relationship cannot be changed here.

The left column keeps the 2×2 arrangement: Owner beside Participants, then Assignee beside Observers. The closed role shows a small label and 28 px avatars. An empty role shows a compact add control. Clicking the role opens a selector: one choice for Owner and Assignee, checkboxes for Participants and Observers. Escape closes that selector and leaves the order draft in place. Names are in the avatar tooltips and in the selector. An inactive employee who is already assigned stays visible and is labeled inactive in the selector. Participants and Observers accept several employees. At the time of W4 the image area said "Images are not available yet." W5 later replaced that reserved area with the image preview. Folder links sit under it, then the description. The description grows with its content, has no resize handle, and does not use its own scrollbar. Line breaks are allowed. Other control characters are still rejected.

Each folder link is one row: label, the folder path (visually shortened when the column is narrow), an optional file name, and Copy. The stored path is unchanged; the row keeps the exact path, and the tooltip exposes it. Edit expands that link so its label, path, and file name can change, and it can move up, down, or be removed. Add opens a short form. Those edits stay in the order draft until Save or Discard. Omitting folders on a later save leaves the stored links. A present array replaces them and shares the order version, so a stale save is 409 and does not apply. Paths are stored text. Copy folder path copies only the folder path. The button does not claim that Explorer opened.

At the time of W4 the middle column showed the activity recorded for implemented changes, then "Checklist is not available yet." W6 later replaced that reserved line with the nested checklist, still above Activity. The right column keeps Calculations, Customer payments, Actual costs, and Supplier payments, with "Calculator not available yet" and "Financial information not available yet." A later correction shows a project-child order the compact note "Payments are managed on the project." in place of the Customer payments placeholder. Standalone orders keep that placeholder. Neither kind shows a child payment control or a balance.

Ordinary edits stay in the draft until Save. Discard restores the saved order. A 409 keeps the draft and offers Discard and reload. The same draft is held in this browser under `order-draft:{id}` so a reload does not drop it. Leaving through a link asks Stay or Leave. The app uses `BrowserRouter`, so this is a click and history guard rather than `useBlocker`. Urgency changes with the flame are saved with the draft; activity is written on Save.

`GET /api/work/orders/{id}` returns folders, team initials and avatar color, activity actor names, and the company time zone and default deadline time. `GET /api/work/assignment-candidates` requires `work.edit_work` and lists active employees. An inactive employee who is already assigned stays on the team and is labeled inactive in the selector. New assignments must be active employees. Displayed deadline fields use the company zone. Choosing a date without a time fills the company default deadline time. Clearing the date clears the time.

### Migration

`20261011102718_AddOrderFolderLinks` creates `work.folder_links` only: label, folder path, optional file name, sort order, checks, a non-unique `(order_id, sort_order)` index, and a restrict foreign key to `work.orders`. It seeds nothing. It was reviewed and applied with `LITHOGRAPH_MIGRATION_TARGET=Development`. The test database received it through the integration-test fixture. `Down` drops the table.

### W4 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director, employees, project, and orders were created only on `lithograph_beta_test`. The first capture used the same viewport sizes. The layout correction below replaced those screenshots. The Testing API and the port 5174 Vite server were stopped after each session. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | `20261011102718_AddOrderFolderLinks` applied to the development database only. `Up` creates `work.folder_links` and nothing else |
| `dotnet test` UnitTests | Passed — 154, 0 failed, 0 skipped |
| `dotnet test` IntegrationTests | Passed — 96, 0 failed, 0 skipped. Includes folder order, a UNC path stored apart from the file name, omitted folders left in place, stale 409, viewer 403 on update and candidates, editor candidates without `people.view_employees`, an inactive assignee kept, company-zone deadline unchanged when the profile clock changes, and finish/reopen/cancel keeping folders |
| Frontend | `npm run lint`, `npm test` (73 passed), and `npm run build` (`tsc -b` then Vite) succeeded again after the layout correction. The production build reports the existing chunk-size warning. The JS chunk is 691.33 kB (`dist/assets/index-mpY0bY--.js`). Backend tests were not repeated |
| Navigation | Passed. A gallery card and a list title opened `/orders/{id}`. The project row was a heading, not a link, in both views. Back restored `/?search=Reception&groupBy=status`, the search field, and Status grouping. List view stayed in the URL as `view=list` |
| Columns | Passed on the long order. At 1366×768 the three columns scrolled to 140, 80, and 40 while the header stayed at top 52 and the page stayed at 0. `scrollWidth` was 1366. At 1920×1080 the team and activity columns scrolled to 140 and 80, the header stayed at 52, and `scrollWidth` was 1920. The reserved financial column fit at that height, so its scroll stayed 0 |
| Deadline | Passed. The stored `2026-10-20T14:00:00Z` instant is 18:00 in Asia/Yerevan. The capture's time control showed 06:00 PM, the same value in the browser's clock format. Clearing the date cleared the time. Choosing a date with no time filled 18:00 |
| Draft and actions | Passed. A title change enabled Save and Discard and disabled Finish work and Cancel order. Escape closed the team selector and the folder editor and left the draft in place. Discard restored the title. A stale save stayed 409, kept the typed title, and offered Discard and reload. The Orders link still opens Stay / Leave |
| Folders | Copy targeted `\\SERVER\Orders\2026-0148\Spring\Artwork` and did not include `reception-cut.cdr`. The browser denied the clipboard, so the notice was "The folder path could not be copied. Explorer was not opened." |
| Development data preserved | Passed. Counts at the top of this section, taken again after the Development API restart. History is still 6 rows. `work.folder_links` is empty. No development order or employee was stored |

The layout correction was checked on a Testing API at `http://127.0.0.1:5181` and Vite at `http://127.0.0.1:5174`. Isolated orders on `lithograph_beta_test` supplied the typical order (four roles, two folder links, and a description) and a separate long order. Headless Chrome saved the four files below at the requested pixel sizes. Avatars measured 28 px. The owner list and the Artwork editor closed on Escape without clearing the unsaved title. Copy showed "The folder path could not be copied. Explorer was not opened." because the browser denied the clipboard; the path it targeted was the folder path, not the file name. The Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then passed and returned `lithograph_beta_test` to setup required and zero users. The Development API on port 5180 and the user's Vite server on port 5173 were left running. No development order or employee was stored.

Screenshots: `frontend/evidence/w4/order-details-1920x1080.png`, `frontend/evidence/w4/order-details-1366x768.png`, `frontend/evidence/w4/order-details-long-1920x1080.png`, and `frontend/evidence/w4/order-details-long-1366x768.png`.

### Limitations

The calculator, money workflows, New order, project details, and drag-and-drop were not built in W4. W5 later added images. W6 later added nested checklists. Q-23 stays open. The flame writes activity on Save, not on the click alone. An extra history entry from the leave guard can remain after Save. The native time field shows the company wall time in the browser's clock format; the field value is 18:00. Not production-ready.

## W3 — Orders grouping and independent column scrolling: complete

**W3 — Orders grouping and independent column scrolling: complete.** With In progress on, the Orders dashboard groups by Deadline or Status. Each gallery column has its own vertical scrollbar, and the mouse wheel scrolls the hovered column. The list stacks the same groups in one scrolling area. In progress off stays the ungrouped W2 gallery and list of orders. There is no drag-and-drop, New order control, price, or invented payment. W4 later links order titles to Order details. No example orders were written to the development database. This is not production-ready.

The precedence part of Q-08 and all of Q-35 are resolved in `docs/spec/03_DECISION_REGISTER.md` as A-ORD-14 through A-ORD-19. Drag-and-drop date targets in Q-08 stay open for W8. Q-10 and Q-11 stay open. P-27 stays a proposal.

`docs/beta-blueprint/06_DESIGN_REFERENCES.md` says the final full Orders dashboard screenshot is not in the verified package. There is no approved Orders dashboard image. The screen follows the written Orders rules. It does not copy another screen. The compact New order drawer and the simplified Order details screen stay rejected and were not built.

The development director was kept. W3 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 order types, 0 projects, 0 orders, 0 team rows, 0 activity rows, 0 reference counters, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The latest migration is still `20261011070357_AddWorkCore`. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http --no-build`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Grouping

- In progress on shows Group by: Deadline (default) or Status. Switching modes keeps the search text, Assigned to me, and the page size, and returns to page 1. In progress off hides Group by. A `groupBy` value sent with In progress off is ignored. With In progress on, a value other than `deadline` or `status` is 400 "Group by must be deadline or status." Omitting `groupBy` while In progress is on means Deadline.
- Deadline columns, in order: Urgent, Past deadline, Today, Next 7 days, Later, No deadline (A-ORD-14, A-ORD-15). A finished standalone order that is not settled is placed first, only under No deadline, in the subsection "Work finished · Payment pending". Its stored deadline and urgency are not rewritten and do not put it in Urgent or Past deadline. An unfinished order goes to Urgent when it is urgent, including when it is also overdue or has no deadline. Otherwise it goes to No deadline, Past deadline (`now` later than the deadline instant; equality has not passed), Today (before the next local midnight), Next 7 days (tomorrow through the company-local date +7 inclusive), or Later.
- Status columns, in order: Needs clarification, Pricing, In production, On hold, Awaiting payment. There is no Fully completed column. Finished unsettled standalone orders are in Awaiting payment. A non-cancelled project whose settlement is not `settled` is a distinct Project card in Awaiting payment, including `unavailable` and `not_priced`, whether or not its child orders are finished (A-ORD-16). A settled project leaves that column even if a child is unfinished. Project children have no payment status. Cancelled orders and projects are absent from every active group.
- Deadline mode lists orders only. Eligible projects appear only in Status mode. Classification uses the company time zone and `TimeProvider`. The list reads `company.profile.time_zone` without taking the profile lock. Today, Past deadline, Next 7 days, and Later sort by deadline time ascending, then id ascending. Urgent orders with a deadline sort the same way, and urgent orders with no deadline follow them. No deadline lists unfinished orders first, newest first, then the payment-pending subsection, newest first. Status groups are newest first.
- Cards and list rows show A-ORD-17 settlement text: "Payment tracking unavailable", "Price not set", "Payment outstanding", "Settled". `not_applicable` shows nothing, which is the project-child case. The payment-pending subsection uses the same text. The API sends the settlement state code and no amount. The product reader still returns `unavailable` for standalone orders and projects and `not_applicable` for project children, so a live row cannot yet be `not_priced`, `outstanding`, or `settled`. Unit tests and the frontend tests cover those labels. `unavailable` and `not_priced` are not Paid and not Completed.
- Gallery headers stay fixed. Each column scrolls on its own. A wheel event over a column scrolls that column only. All six deadline columns stay on screen at 1366×768 and 1920×1080, with no horizontal page scrollbar. Body text stays 14px. Titles, client names, and status labels wrap at word boundaries. Reference numbers stay secondary and hide when a gallery card is narrower than 240px. An unfinished order whose deadline has passed shows the word Overdue with a warning mark, including when Urgent wins the group. Finished work does not. The urgent flame is unchanged. List mode is one table with one header and one vertical scrolling region, `data-scroll="page"`, and no image previews. Cards are articles, not links.

### Grouped pages

Authorization, search, and the active filters run before classification and before the page slice (A-ORD-18, A-ORD-19). PostgreSQL classifies the filtered rows, counts each group, and applies `LIMIT`/`OFFSET` per group. The application reads the aggregate totals and the current page only.

With In progress on, the response `items` list is empty, `groupBy` is set, and `groups` contains every column, including columns whose total is 0. Each group is sliced with the same `page` and `pageSize` (50 or 100). `group.total` is every match in that group. `group.items` is only the current page. The response `total` is the sum of the group totals. The page count follows the largest group total. A requested page past that last page comes back as the last page, and the screen follows it. The size control is labeled Items per group and says that 50 means up to 50 entries in each group. Ungrouped mode keeps the label Page size. A group with total 0 says No matches. A group with matches on another page says No items on this page. A column header says how many of that group's matches are on the page.

With In progress off, the response is the W2 page: `items` filled, `groupBy` null, `groups` null, sorted in SQL by `created_at` descending, then `id` descending. Projects are not added. A page past the end is returned as the last page.

Each entry is `recordType` (`order` or `project`) plus `id`. Assigned to me matches the order assignee for an order and the project assignee for a project. A caller with no linked employee gets empty groups, total 0, and `assignment` `unlinked`. Search of a project entry uses that project's title, reference number, and client name. `%`, `_`, and `\` are escaped. Status mode combines finished standalone orders and eligible projects in Awaiting payment before that group's `LIMIT`/`OFFSET`, so the page is one newest-first slice of both record types.

On a page-2 request for 55 past-deadline orders and 60 orders with no deadline, the captured commands against `work.orders` were one `COUNT(*)` grouped by the deadline `CASE`, plus two item statements with `ORDER BY`, `LIMIT`, and `OFFSET`. The response contained 15 entries. The totals stayed 55 and 60. Empty groups did not add an item query. The count statement still joins the related company, contact, project, and assignee tables, and it returns only the group key and the count.

While In progress is on and the document is visible, the page refetches when the tab regains focus, when visibility changes, and every 60 seconds. That refetch keeps the search, filters, page, and page size. Column scroll positions are kept on that refresh. In progress off does not poll.

### Migration

None.

### W3 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director and the screenshot orders were created only on `lithograph_beta_test`. Headless Chrome saved the six files below. `window-size` alone left the page at 1904×985, so the capture set the viewport to the requested size. The saved PNGs are 1920×1080 and 1366×768, and the pages are not tiled. The same check was repeated after the query and layout correction, with enough isolated orders for Past deadline to show 50 of 55. The wheel check moved Past deadline from scroll 0 to 120 and left Today and the page at 0, at both sizes. Scrolling No deadline reached Work finished · Payment pending. The deadline gallery had six column scrollers and no page scroller. The list had one page scroller, one table, no column scroller, and no images. The status gallery had five columns. The open project appeared in Awaiting payment while an unfinished child remained in production. The finished project child and the cancelled order were absent from both grouped modes. The finished standalone order stayed in "Work finished · Payment pending" with its original deadline and "Payment tracking unavailable", and it was not in Past deadline or Urgent. The Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | None. No `database update` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 149, IntegrationTests 95, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Deadline boundaries | Passed. Urgent plus overdue is only Urgent. Equality with the deadline is not overdue; one second later is Past deadline. Local midnight, the next midnight, local date +7, and local date +8 fall in Today, Next 7 days, or Later as specified. A finished unsettled standalone order stays in No deadline even when it is urgent and overdue |
| Settlement labels | Passed. `unavailable`, `not_priced`, and `outstanding` do not derive Completed. The status list body does not contain paid, completed, or an amount. Frontend tests cover all five A-ORD-17 phrases and no payment line on a project child |
| Projects | Passed. An open project with an unfinished child is in Awaiting payment in Status mode and is absent from Deadline mode. A finished child is absent from the active groups. A cancelled project is absent |
| Search, pages, and assignment | Passed. Classification runs before the slice: one order due today plus 50 newer orders with no deadline reports Today total 1 on page 1, not an empty Today column. A no-deadline group of 120 shows 50, then 50, then 20. A past-deadline group of 55 and a no-deadline group of 60 return 5 and 10 entries on page 2, and page 9 comes back as page 2. Assigned to me returns the order assigned to the caller and, in Status mode, the project assigned to the caller. It does not return an order the caller only owns, a child assigned to someone else, or a cancelled project. Searching the project title returns the project. Searching the shared client returns the project and its child |
| In progress off | Passed. Group by is hidden. `groupBy=deadline` with In progress off stays one ungrouped order page and includes cancelled and finished rows |
| Frontend | `npm run lint`, `npm run typecheck`, `npm test` (62 passed), and `npm run build` succeeded. The production build reports the existing chunk-size warning. The JS chunk is 659.99 kB (`dist/assets/index-CXUzztfP.js`) |
| Browser layout | Passed at 1920×1080 and 1366×768. Six deadline columns and five status columns fit without horizontal page scrolling. Wheel input moved only Past deadline (0 to 120) and left Today and the page at 0. Scrolling the No deadline column reached Work finished · Payment pending. The list has one table, one scrolling area, aligned column edges, and the full word Standalone. Unfinished passed deadlines show Overdue. The finished poster does not |
| Development data preserved | Passed. Counts at the top of this section, taken again after the Development API restart. History is still 6 rows. No development order was stored |

Screenshots: `frontend/evidence/w3/deadline-gallery-1920x1080.png`, `status-gallery-1920x1080.png`, `grouped-list-1920x1080.png`, `deadline-gallery-1366x768.png`, `status-gallery-1366x768.png`, and `grouped-list-1366x768.png`.

### Limitations

Q-10 and Q-11 stay open. Q-08 drag-and-drop date targets stay open and are required before W8. W4 later added Order details. There is no drag-and-drop, New order control, image, checklist, price, or payment in this slice. W3 cards were not links; W4 links order titles. The product settlement reader returns only `unavailable` and `not_applicable`, so a live dashboard cannot yet show "Price not set", "Payment outstanding", or "Settled", and a settled project cannot yet leave Awaiting payment. That constant is folded into the group `CASE`. A later per-record settlement reader has to supply the state in the query. Counting still scans the matching rows in PostgreSQL; it does not send those rows to the application. No timing comparison was measured. Not production-ready.

## W2 — Orders dashboard: complete

**W2 — Orders dashboard: complete.** Orders is the signed-in landing page. It has a compact toolbar, a gallery of order cards, a list, search, In progress and Assigned to me filters, and server-side pages of 50 or 100. W3 later adds grouping. There is no drag-and-drop, price, New order control, or order-details screen. No example orders were written to the development database. This is not production-ready.

`docs/beta-blueprint/06_DESIGN_REFERENCES.md` says the final full Orders dashboard screenshot is not in the verified package. There is no approved Orders dashboard image. The screen follows the written Orders rules. It does not copy another screen. The compact New order drawer and the simplified Order details screen stay rejected and were not built.

The development director was kept. W2 adds no permissions, so catalog synchronization did not append an access-history row. After the Development API restart the counts are unchanged from W1: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 work rows, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. `company.profile` is still Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running.

### Project finish

A project cannot be marked work-finished while it has an unfinished, non-cancelled child. That finish is 400 on `projectId`: "Finish the open orders in this project before finishing the project." A project with no children can be finished. A project whose every non-cancelled child is finished, and which has no cancelled child, can be finished. Finishing the last child does not finish the project by itself.

Q-10 stays open. A project that has any cancelled child cannot be finished. The response is 400 on `projectId`: "This project has cancelled orders. Finishing it waits until cancelled-order completion is decided." Cancelled children are not treated as done, and they are not given a completion rule. Cancelling a child of a finished, non-cancelled project is 400 on `orderId`: "Reopen the project before cancelling an order. Cancelled orders do not yet decide whether a finished project stays finished." Cancelling a child of an open or cancelled project is unchanged. Cancelling a project still does not cascade and does not invent a refund.

Adding an unfinished order to a finished, non-cancelled project is allowed. The command takes the reference lock, then the project lock, reloads the project, clears `work_finished_at`, and records activity `reopened` with "Returned the project to open work because an unfinished order was added." That reopen and the order insert commit together. A cancelled project is still rejected with "Choose an open project." A rolled-back create commits neither the number nor the reopen. Reopening a finished child of a finished project also clears the project finished timestamp and records "Returned the project to open work because an order was reopened."

### Dashboard

- The toolbar is search, In progress (on by default), Assigned to me (off by default), Gallery/List, and page size 50 or 100. Gallery is the default. Switching views keeps the search, both filters, the page, and the page size, and does not send another request. Changing search, either filter, or page size returns to page 1.
- Gallery cards show the title, client, derived status, deadline, an Urgent mark when the order is urgent, the reference number in secondary text, and only the assignee avatar. There is no team list and no job title. The image area says "No image yet". It is not a picture and not a link. Cards do not open order details.
- The list has no images. Columns are title and reference, client, status, deadline, assignee name, and project context. A standalone order says Standalone. A project child shows the project title and project reference.
- There is no New order button. Actions whose screens are not built are absent, not disabled controls that look clickable.
- A caller without `work.view_work` sees "You do not have permission to view orders." Loading, error, and empty states reuse the shared components. Assigned to me with no linked employee keeps the toolbar and says "Assigned to me needs an employee link."

### List API

`GET /api/work/orders` requires `work.view_work`. `GET /api/work/orders/{id}` is unchanged. Anonymous calls are 401. A caller without `work.view_work` is 403.

Query parameters are `search`, `inProgress` (omitted means true), `assignedToMe` (omitted means false), `page` (default 1; less than 1 is 400), and `pageSize` (default 50; only 50 or 100, otherwise 400). Search matches the order title, the reference number, and the client name, including rows beyond the current page. `%`, `_`, and `\` are escaped. The client name of a project child is the project's customer. The response total is the matching count. Sort is `created_at` descending, then `id` descending, for both filter modes until W3 adds grouping.

In progress excludes cancelled orders and fully completed orders. A finished project child leaves the active list regardless of payment. A finished standalone order whose settlement is `unavailable` stays visible as `awaiting_payment` and is not Paid or Completed. The current settlement reader never returns `settled`, so every finished standalone stays in that list. When a later finance reader returns `settled` for standalone orders, this query has to change with it. In progress off returns every order, ungrouped, newest first, including cancelled and finished rows.

Assigned to me matches only the team row whose role is assignee and whose employee is the caller's linked employee. Owner, participant, and observer do not match. When the caller has no `people.employees` row, the response is an empty page, total 0, and `assignment` `unlinked`. It does not return every order.

Each item is `id`, `referenceNumber`, `title`, `clientName`, `derivedStatus`, `deadline`, `isUrgent`, `assignee` (`initials`, `avatarColor`, `fullName`, or null), `projectTitle`, and `projectReferenceNumber`. The list does not send price, cost, payment, settlement, the team, activity, description, quantity, or a cancellation reason. A caller who can see selling prices still receives no price, because pricing is not built.

### Migration

None.

### W2 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` (Hosting environment Testing) and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY=http://127.0.0.1:5181`. Test file storage stayed under the system temporary directory. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` ran before that session. The director and the screenshot orders, including Armenian names and long titles, were created only on `lithograph_beta_test`. Headless Chrome then saved `frontend/evidence/w2/gallery-1920x1080.png`, `list-1920x1080.png`, `gallery-1366x768.png`, and `list-1366x768.png` at those pixel sizes. In the browser, search for Գոհար reduced seven in-progress orders to two and the list kept that search; Assigned to me with no linked employee showed the explanatory empty state; In progress off showed all nine orders, including the cancelled flyer and the finished project child. The Testing API and the port 5174 Vite server were stopped. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then returned `lithograph_beta_test` to setup required and zero users. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | None. No `database update` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 116, IntegrationTests 92, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Project finish and reopen | Passed. An open child blocks project finish. A cancelled child blocks project finish and does not decide the rule. Adding an unfinished child, or reopening a finished child, clears the project finished timestamp and records activity in the same command. Cancelling a child of a finished project is rejected |
| Search beyond the page | Passed. 120 matching orders return three pages at size 50. The last title is on page 3. Searching that title returns total 1. Page size 100 returns 100 of the 120. Sort is stable |
| Active and all filters | Passed. In progress hides a cancelled order and a finished project child, and keeps a finished standalone order as `awaiting_payment`. In progress off includes the cancelled and finished rows, newest first |
| Assigned to me | Passed. The filter matches the assignee only. An owner who is not the assignee is excluded. No linked employee returns total 0 and `assignment` `unlinked` |
| Anonymous and unauthorized | Passed. Anonymous `GET /api/work/orders` is 401. A caller without `work.view_work` is 403. The list body has no price, settlement, team, or activity fields |
| Frontend | `npm run typecheck`, `npm run lint`, `npm test` (57 passed), and `npm run build` succeeded. The production build reports the existing chunk-size warning |
| Development data preserved | Passed. Counts at the top of this section, taken again after the Development API restart. History is still 6 rows. No development order was stored |

### Limitations

At the close of W2, Q-10, Q-11, and Q-35 were open, and W3 was blocked on Q-08 and Q-35. W3 later resolves the precedence part of Q-08 and all of Q-35. There is no drag-and-drop, price, payment, image, checklist, New order screen, or order-details screen in W2. Cards do not navigate. The in-progress query treats every finished standalone order as not settled until the settlement reader can return `settled`. Not production-ready.

## W1 — Work core model and API: complete

**W1 — Work core model and API: complete.** Orders and projects can be created, read, updated, finished, reopened, and cancelled through the API. Reference numbers are `ORD-YYYY-NNNNNN` and `PRJ-YYYY-NNNNNN`. W2 later adds the dashboard. There is still no New order screen, calculator, payment, image, or checklist. No example orders or projects were written to the development database. This is not production-ready.

The development director was kept. Startup catalog sync added the seven work permissions to the Director role and appended one `role.catalog_synchronized` row. After the Development API restart: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 1 system role, 31 permissions, 31 Director assignments, and 6 access-history rows, all `role.catalog_synchronized`. The newest summary lists `work.cancel_work`, `work.create_work`, `work.edit_work`, `work.finish_work`, `work.manage_order_types`, `work.reopen_work`, and `work.view_work`. `work.order_types`, `work.projects`, `work.orders`, `work.team_assignments`, `work.activity`, and `work.reference_counters` are empty. `partners.companies`, `partners.contacts`, and `platform.idempotency_records` are still empty. `company.profile` is still one row: Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. The Development API was started with `dotnet run --project src/Lithograph.Api --launch-profile http`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running. No frontend files changed, so the frontend was not rebuilt.

### Decisions recorded

Q-09, Q-13, Q-27, and Q-28 are resolved in `docs/spec/03_DECISION_REGISTER.md`.

- A-CMP-07 (Q-09). Finished is an explicit action. A standalone order is Completed only when work is finished and payment is settled. A project child finishes independently of payment. Reopening requires a reason and preserves payment history. Reopening an order sets the stored work state to In production. A project does not store the four production states: reopening clears `work_finished_at`, and the activity text records the return to In production. There is no editable Paid checkbox.
- A-PRJ-04 (Q-13). A new project order copies Owner, Assignee, Participants, and Observers when its team is omitted. An authorized user may then edit that order's team. Later project-team edits do not overwrite it.
- A-GEN-13 (Q-27). No automatic import of previous-version business data. A future import needs its own reviewed plan. Data already in the beta stays.
- A-NUM-01 and A-NUM-02 (Q-28). Separate yearly order and project sequences start at `000001`. The year is the operating company's time zone. A committed number is immutable, unique, and never reused. Gaps are allowed. Identifiers stay secondary. No visible partner number is required.

Q-10, Q-11, and Q-35 stay open. P-27 stays a proposal. The seven-day idempotency expiry now also covers work creation. It is still not a default for financial postings.

### Behavior

- Order types have a name (1–80), an active flag, and a concurrency token. `calculator_template_id` is stored only so the column exists, and a check constraint keeps it null. Sending a template id is 400 "Calculator binding is not available yet." Names are not unique. An inactive type cannot be chosen for a new order or switched to. An order may keep a type that later becomes inactive. There is no delete.
- A project stores one customer party (company or contact, exactly one), an optional representative contact, title, description, deadline, urgency, team, finished and cancelled timestamps, a cancellation reason, and a concurrency token. It does not store the four production states. While it is not finished or cancelled, the derived status is `open`.
- An order is standalone or a project child. It stores title, description, quantity (1 through 1,000,000), order type, one work state (`needs_clarification`, `pricing`, `in_production`, `on_hold`), deadline, urgency, finished and cancelled data, and a concurrency token. A standalone order stores exactly one customer party, and that party must be an active client at create. A project child stores no customer columns. `GET` derives the client from the project. A representative is null when the customer is a contact. When the customer is a company, a newly chosen representative must be an active contact of that company and does not need a personal Client role. One already stored may stay after that contact becomes inactive or moves to another company. W7 does not rewrite that stored selection.
- Titles are 1–200 characters. Descriptions are optional, at most 4000. Reasons are 1–500. Control characters are rejected. The API stores the deadline instant it is given. It does not fill in the company 18:00 default; that default belongs to a later screen.
- Finish, reopen, and cancel are separate authorized operations. Finish does not require a reason. It sets `work_finished_at` and leaves the order's last work state in place. Reopen and cancel require a reason. Reopen of an order clears the finished timestamp and sets the work state to `in_production`. Reopen of a project clears the finished timestamp only. Cancel sets `cancelled_at` and the reason. It does not clear a finished timestamp, does not cascade to child orders, and does not invent a refund. Cancelled work cannot be finished or reopened. Updates are rejected while work is finished or cancelled ("Reopen this work before editing it."). Creating an order on a cancelled project is rejected ("Choose an open project."). W2 changes the finished-project case: an unfinished child reopens that project in the same command, and a project cannot be finished while an unfinished or cancelled child remains.
- Settlement is read through `ISettlementStateReader`. The W1 reader returns `unavailable` for standalone orders and projects, and `not_applicable` for project children. Derived status is computed on read. Cancelled wins. A finished child, and any finished work whose settlement is `not_applicable`, is `finished`. Finished work with `unavailable` or `outstanding` is `awaiting_payment`. `completed` requires finished work and `settled`, which this reader never returns. `unavailable` is not paid and is not Completed. Finish does not write settlement.
- A team has at most one Owner and one Assignee. Participants and Observers may list several employees. The same employee cannot be stored twice in one role. The same person may hold two different roles. New assignments must be active employees. An employee who later becomes inactive stays on an existing assignment. A project order whose team is omitted copies the project's current team, skipping employees who are no longer active, in the same transaction as the order. An explicit team, including an empty array, is stored as sent and is not a copy. A standalone order with an omitted team is empty. Replacing a changed team deletes the old rows before inserting the new ones. A later project-team edit does not rewrite child teams.
- Client, standalone/project kind, and project id cannot be changed on update, even when the body repeats the stored values as a change of a different party. The response is 400 "The client and the standalone or project relationship cannot be changed here." Omitting them, or sending the same customer, kind, and project, is allowed. This is stricter than P-14: financial history is not stored yet, and a move would relocate activity. Reassignment waits for Q-11.
- Reference allocation runs inside the command transaction, after an advisory lock for that kind and year. The year comes from `company.profile.time_zone`, read in that transaction and not written. The profile is ensured in its own command before the work command, because that ensure starts its own transaction. The first committed number in a year is `000001`. A rolled-back transaction does not commit the number, so that value can be used by a later successful command. A committed number is never reused. `2026-12-31T19:59:00Z` is still 2026 in Asia/Yerevan. `2026-12-31T20:00:00Z` and `21:00:00Z` are 2027.
- Create requires an `Idempotency-Key` UUID. Commands are `work.create_project` and `work.create_order`, command class `other`, with the same seven-day lifetime as partner creation. The same key and payload replay the one record and do not allocate another committed number. The same key with a different payload is 422 `IDEMPOTENCY_KEY_REUSED`. A missing key is 400. A failed create does not consume the key or a number. After seven days, reusing the key can create another record and a new number. Replay checks the create permission again. A lock timeout during the claim is 409 `IDEMPOTENCY_IN_PROGRESS`.
- Version starts at 1. A stale update is 409 `CONCURRENCY_CONFLICT` and does not overwrite, including when the rest of the body matches. An equal update does not bump the version or write activity. Activity rows record the actor, exactly one of project or order, the time, and an action (`created`, `updated`, `finished`, `reopened`, `cancelled`) with a summary of at most 500 characters.

### API

W1 has no list or search of orders or projects. W2 adds `GET /api/work/orders`. Anonymous calls are 401. A caller without the action permission is 403. State-changing calls use the existing CSRF check.

| Method and path | Permission |
|---|---|
| `GET /api/work/order-types` | `work.view_work` |
| `POST /api/work/order-types` | `work.manage_order_types` |
| `PUT /api/work/order-types/{id}` | `work.manage_order_types` |
| `POST /api/work/projects` | `work.create_work` and `Idempotency-Key` |
| `GET /api/work/projects/{id}` | `work.view_work` |
| `PUT /api/work/projects/{id}` | `work.edit_work` |
| `POST /api/work/projects/{id}/finish` | `work.finish_work` |
| `POST /api/work/projects/{id}/reopen` | `work.reopen_work` |
| `POST /api/work/projects/{id}/cancel` | `work.cancel_work` |
| `POST /api/work/orders` | `work.create_work` and `Idempotency-Key` |
| `GET /api/work/orders/{id}` | `work.view_work` |
| `PUT /api/work/orders/{id}` | `work.edit_work` |
| `POST /api/work/orders/{id}/finish` | `work.finish_work` |
| `POST /api/work/orders/{id}/reopen` | `work.reopen_work` |
| `POST /api/work/orders/{id}/cancel` | `work.cancel_work` |

### Migration

`20261011070357_AddWorkCore` creates schema `work` and the tables `order_types`, `projects`, `orders`, `team_assignments`, `activity`, and `reference_counters`. It adds checks, unique reference numbers, one filtered unique index so a target has at most one owner and one assignee, and unique team membership per role. Cross-module foreign keys use `ON DELETE RESTRICT` and have no navigations. `Down` drops only the work tables. There is no `INSERT` of an order, project, or order type. The script was reviewed before `database update` and applied to `lithograph_beta_dev`. The test database receives it through the test fixture's `MigrateAsync`. No `EnsureDeleted` and no startup migration.

### W1 checks

No frontend files changed. `npm` was not run. Browser checks were not required.

| Check | Result |
|---|---|
| Migration `20261011070357_AddWorkCore` | Reviewed before apply. Creates the six `work` tables, checks, indexes, and restrict foreign keys above. No work seed. Applied to `lithograph_beta_dev`. The development history's latest migration is `20261011070357_AddWorkCore` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 109, IntegrationTests 89, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Project child client and team copy | Passed. The child stores no customer columns and `GET` returns the project's client. An omitted team copies the project team in the same transaction. A later project-team edit leaves the child team unchanged |
| Invalid teams | Passed. A second owner, a duplicate participant, and an inactive employee on a new assignment are rejected |
| Lifecycle and settlement | Passed. Finish, reopen, and cancel keep history. A finished standalone order with `unavailable` settlement is `awaiting_payment`, never `completed`. A finished project child is `finished` |
| Stale updates and relationships | Passed. A stale version is 409 and the stored title is unchanged. Client and standalone/project changes are 400 |
| Concurrent numbers | Passed. Eight parallel creates produce eight distinct `ORD-YYYY-NNNNNN` values and one counter at 8 |
| Year boundary | Passed with a controlled clock. Asia/Yerevan at `2026-12-31T19:00:00Z` is 2026. `2026-12-31T21:00:00Z` is 2027. After the profile time zone is UTC, the same instant is 2026 and the 2026 sequences continue at `000002` |
| Idempotent create | Passed. A failed create consumes neither the key nor a number. The same key and payload return one order and one committed number. A different payload for that key is 422 |
| Anonymous and unauthorized | Passed. Anonymous read is 401 and anonymous create is 401. A view-only caller cannot create or manage order types. Create cannot finish. Edit cannot cancel |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed after the suite. `lithograph_beta_test` was returned to setup required and zero users |
| Development data preserved | Passed. Counts at the top of this section. No development order or project was stored |
| Frontend | Not rebuilt. No frontend file changed |

The shared test host still allows 100 logins per permit window. That window is 1 second on the shared host only, because the suite now logs in more than 100 times inside 60 seconds. The dedicated login-limit test still uses its own host, permit 2, and the 60-second window. The product setting is unchanged.

### Limitations

Q-10, Q-11, and Q-35 stay open. Cancelling a project does not change its children or a receivable. Client and standalone/project relationship edits are rejected entirely in this slice. W1 has no dashboard. W2 adds the order list and the Orders screen, and still has no calculator, price, payment, image, checklist, or folder link. The API does not apply the company 18:00 deadline default. A work idempotency key can create another record after seven days, and that later record gets a new number. The earlier committed number is not reused. Expired rows are not swept. `unavailable` settlement is not payment tracking. The F6 crash case is unchanged: a file left in the store with no metadata row is not found by pending-row cleanup. Not production-ready.

## P2 — Quick client creation: complete

**P2 — Quick client creation: complete.** A reusable New client dialog creates an active Client, either a company or one standalone individual, and returns that customer party to the caller. A company can include one representative, saved in the same transaction and not given a personal Client role. Likely matches are a warning: the user selects an eligible existing client or explicitly confirms a separate record. Nothing is merged, and Client is not added to an existing supplier. No migration was added. Orders, partner history (P3), balances, and finance were not started. This is not production-ready.

The development director was kept. P2 adds no permissions, so catalog synchronization does not write a new access-history row: a row is written only when the Director role gains a permission. Startup still logs "Access catalog synchronized." The Development API was started again with `dotnet run --project src/Lithograph.Api --launch-profile http`, with no connection-string, storage-path, or URL override. The log reports `http://localhost:5180` and Hosting environment Development. `GET /health/live` and `GET /health/ready` returned 200. The user's Vite server on `http://localhost:5173` was left running. `D:\LithographBetaFiles\dev` was not used for the browser checks.

### Behavior

- The dialog is the central modal from reference 17 only (A-NEW-04). The background order editor in that image is not implemented. There is no New order screen and no production navigation item. The caller is a development-only section on the existing component gallery (`/dev/components` when `import.meta.env.DEV`). It holds a draft title and a draft note and says it is not an order screen.
- Company or Individual. A company requires a company name. An individual requires the person's name and creates one client contact with no company. Phone and email are optional and use the P1 email rule: blank stores null, and `desk` is "Enter a valid email address." The new party is Client, not Supplier, and active. There is no documented stage default, so stage starts unselected and must be Potential or Established. The API does not infer Established. The representative, when present, uses that same chosen stage. The representative name is one field (1–200). There is no first/last name, address, tax, notes, or "More details" accordion, and no migration.
- An optional representative is a linked contact on that company, saved in the same command transaction. The representative is not given a personal Client role (A-PTN-03). A representative phone or email without a name is 400 "Enter the representative's name." An individual with a representative name is 400 "An individual is one contact, not a company with a representative."
- `POST /api/partners/quick-clients` requires both `partners.view_partners` and `partners.create_partners`. A view-only or create-only caller is 403, and the body does not include hidden partner names. Anonymous is 401. Success is 201 `{ party: { kind, id, name, isActive } }` with `Location` `/api/partners/companies/{id}` or `/api/partners/contacts/{id}`. The party is the customer: the company, or the individual contact. The representative is not the returned party. W7 later adds `representative` to that result when the same command created one. Replay returns that same contact. A company created without a representative still returns null, including when someone adds a representative later.
- Duplicate search uses the P1 `ILIKE` substring match on the entered name and on any phone or email supplied, including the representative fields, for companies and contacts. `%`, `_`, and `\` are escaped. Armenian text uses that same search. The result is at most 20 matches, ordered by matched name, match kind, and party id; a 21st match sets `truncated`. A longer typed name does not match a shorter stored name unless a phone or email overlaps. Each match says whether it is a company, a representative, an individual, or another linked contact, with role, active state, stage, and contact details. Selectable matches are active clients only. A representative match selects the company when that company is an active client. Inactive clients are shown as "Inactive. This client cannot be selected for new work." A supplier-only match says "No client role. Creating a separate record does not add Client to this partner." Selecting a match does not write and does not add Client. Confirming a separate record creates a new client and leaves the existing row unchanged.
- The warning is 409 `DUPLICATE_CONFIRMATION_REQUIRED` and does not claim the idempotency key. The command is `partners.quick_create_client`, command class `other`, with the same seven-day partner-creation lifetime as P1. P-27 stays a proposal. That expiry is not a default for financial postings. The confirmed create uses the same `Idempotency-Key`. A retry of that same payload replays the customer party. A different confirmed payload for a committed key is 422 `IDEMPOTENCY_KEY_REUSED`; the dialog mints a new key and asks the user to submit again. It does not auto-resubmit. An unconfirmed payload that does not match the committed fingerprint, and that still has matches, returns the warning instead of 422 so the existing client can be selected. A lock timeout during the claim is 409 `IDEMPOTENCY_IN_PROGRESS`. Replay checks both permissions again. An injected failure after the partner flush rolls back the company, the representative, and the idempotency claim.
- `GET /api/partners/client-selection` without `eligible` is unchanged from P1, including inactive clients. `eligible=new` returns active clients only. `eligible=inactive` returns inactive clients only. Any other value is 400. The gallery selector searches `eligible=new`. "Show inactive clients" lists them as text with no select button. The caller ignores a party that is not active. P1 company and contact filters, search, and pagination are unchanged, including the contact company filter that includes inactive companies.
- Cancel, a validation failure, and Create & select leave the caller's draft title and draft note as they were. Each time New client is opened, the dialog mounts with a new idempotency key. Confirming a separate record keeps that key. A second click while a save is in progress does not send a second create.

### Migration

None. The P1 `partners` and `platform` tables are sufficient.

### P2 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. Files for that API stayed under the system temporary directory. The test database was returned to setup required before the browser session, and the director account was created there. The example company Gallery Press and its representative were created through the gallery on that test API, not on the development database. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then returned `lithograph_beta_test` to setup required and zero users. The Testing API and the port 5174 Vite server were stopped. The user's Vite server on port 5173 was left running.

| Check | Result |
|---|---|
| Migration | None. No `database update` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 94, IntegrationTests 81, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Company plus representative | Passed. One active client company and one linked representative contact. The contact is not a client and not a supplier. Both use the chosen stage. An individual is one client contact and no company |
| Injected failure | Passed. The failure after the partner flush rolls back the company, the representative, and the idempotency row. The response is the generic 500 and does not include the injected message |
| Retry and concurrency | Passed. The same key and payload, including a replay after the created row would match itself, returns the one party. Two concurrent requests with one key create one company. A different confirmed payload for that key is 422 `IDEMPOTENCY_KEY_REUSED` |
| Duplicate warning | Passed. A similar name returns 409 `DUPLICATE_CONFIRMATION_REQUIRED` with at most 20 matches and `truncated` when more exist. Selecting an eligible client does not write. Confirming a separate record creates a new client and does not add Client to a supplier-only or inactive match. Armenian text is matched by the same substring search |
| Permissions and existing filters | Passed. Anonymous quick create is 401. View-only and create-only are 403, and the forbidden body does not contain the hidden name. Omitting `eligible` still returns inactive clients. `eligible=new` does not. Company and contact list filters are unchanged |
| Stage is explicit | Passed. A missing stage is rejected. The cleaner does not substitute Established |
| `npm.cmd run lint` | Passed (0 warnings), including after the stage label fix |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0), including after the stage label fix |
| `npm.cmd test` | Passed — 54 tests, 9 files. The gallery caller keeps the draft on Cancel, on validation failure, and on Create & select; the duplicate list distinguishes a representative, an inactive client, and a supplier-only company; an individual rotates the key after `IDEMPOTENCY_KEY_REUSED`; a second click during a save sends one create; inactive clients have no select button |
| `npm.cmd run build` | Passed. The JS chunk is 636.27 kB (`dist/assets/index-DcR-gUyy.js`). The size warning was already present. The production bundle has no Component gallery route |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed after the browser session. `lithograph_beta_test` was returned to setup required and zero users |
| Browser: Cancel and validation | Passed on the test database. Opening New client and cancelling left Draft title "Brochure cover" and Draft note "Keep the Friday deadline", with no client selected. Submitting an empty company showed "Enter the company name." and left those drafts |
| Browser: Create & select | Passed on the test database. Creating Gallery Press with representative Nareh Avagyan and stage Potential closed the dialog, showed "Selected client: Gallery Press (Company)", and left both draft fields. The company is an active client. The representative is linked, active, Potential, and not a client |
| Screenshots | `frontend/evidence/p2/company-1920x1080.png`, `company-1366x768.png`, `individual-1920x1080.png`, and `individual-1366x768.png`. Headless Chrome at those viewports. Company mode shows the optional representative. Individual mode says it creates one client contact. Stage starts at Choose |

### Limitations

At the close of P2, Q-28 was still open. W1 later records order and project numbers in A-NUM-01…02 and still requires no partner display number. There is no order history, balance, or permanent delete in P2. The gallery caller writes a real partner on whichever API it is pointed at; the browser checks used the test database. Duplicate search is a bounded substring match, not a reverse match of a longer typed name against a shorter stored name. Expired idempotency rows are not deleted by the replay check; the runner deletes an expired partner-creation row when that same key is retried. W1 later uses the same seven-day lifetime for work creation. The F6 crash case is unchanged: a file left in the store with no metadata row is not found by pending-row cleanup, and no reconciliation procedure was added. Not production-ready.

## P1 — Business partners core: complete

**P1 — Business partners core: complete.** Business partners has two tabs, Companies and Contacts. Each has search, role, stage, and active-state filters, server-side pages, and a compact create/edit panel. The signed-in shell still uses the saved company branding. No business partners were seeded. Order history (P3), Orders, balances, and finance were not started in P1. Quick client creation is the current slice above.

The development director was kept. After the Development API restart and catalog sync: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 1 system role, 24 permissions, and 5 access-history rows, all `role.catalog_synchronized`. The four new enforced permissions are `partners.view_partners`, `partners.create_partners`, `partners.edit_partners`, and `partners.deactivate_partners`, and the system Director role has them. `partners.companies`, `partners.contacts`, and `platform.idempotency_records` are empty. `company.profile` is still one row: Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. Catalog sync updates permission rows and the Director role's assignments. It does not write `access.users` or `access.sessions`. `GET /health/live` and `GET /health/ready` returned 200. `D:\LithographBetaFiles\dev` exists and is empty.

### Behavior

- Companies and contacts are separate records. A contact can stand alone or link to one company. Marking a representative requires that company, and clearing the company clears the representative flag. A representative is not a personal client unless that contact is also marked Client. Company roles are not copied onto its contacts. Deactivating a company changes only that company's active flag. Linked contacts stay linked and keep their own active flag. There is no permanent delete. Names are not unique.
- Client and Supplier are independent, so a record can have either, both, or neither. Stage is `potential` or `established` and is separate from roles. Active is separate from stage and roles. A supplier-only record is absent from client selection. Client selection includes clients that are also suppliers, and inactive clients, at either stage.
- The stored fields are the name, optional phone, and optional email, plus roles, stage, active, and, for a contact, the company link and representative flag. The name is required, 1–200 characters after trim, and may be Armenian. Control characters are rejected. Phone is at most 80 characters and email at most 200. A blank email is stored as null. A nonempty email must contain one `@` and a domain with a dot; `desk` is rejected with "Enter a valid email address." A rejected save leaves the existing address and the other fields as they were. A blank phone is stored as null. There are no tax, banking, accounting, or notes fields.
- Lists return `{ items, page, pageSize, total }`. Page starts at 1. Page size defaults to 50 and cannot exceed 100. Sort is name, then id. Role is `all`, `client`, or `supplier`; a record with both roles appears in each. Stage is `all`, `potential`, or `established`. Active is `active` (the screen default), `inactive`, or `all`. A contact list can filter by one company or by independent contacts, and sending both is 400. Search matches name, phone, and email. A company search also matches linked contact names, and a contact search also matches the company name. `%`, `_`, and `\` are escaped.
- The company table shows Company, Relationship roles, Stage, Main contact, Phone, and Email. Main contact is the representative with the lowest name, then id. It is display only, and more than one representative is allowed. The contact table shows Contact, Company, Relationship roles, Stage, Phone, and Email. The contact subtitle says the roles describe that contact's own relationship. Ids are not shown in the tables. Sort is Name A–Z only. The contact company filter searches companies on the server, including inactive ones, and loads further pages with Load more. An inactive company is labeled "(inactive)".
- The edit panel has an outlined Cancel beside Save. Cancel closes the panel without saving, and opening the record again shows the stored values. The contact editor searches active companies for a new link, again with Load more. The company already linked to that contact stays in the field even when it is inactive or outside the loaded page, and Save keeps that link. An inactive current company is labeled "(inactive)" and is not offered as one of the active choices. A contact response includes `companyIsActive` for that linked company.
- `GET /api/partners/client-selection` requires `partners.view_partners`. Each item is `kind` (`company` or `contact`), `id`, `name`, and `isActive`. The response is `{ items, page, pageSize, total }`. Page size defaults to 50 and cannot exceed 100. Search matches the name. Eligibility is unchanged: clients only, including client-and-supplier and inactive clients, at either stage. Supplier-only and neither-role records are absent. There is no order picker and no order-history panel.
- Create requires `partners.create_partners` and can set the initial roles and active flag. Changing the name, phone, email, roles, stage, company link, or representative flag requires `partners.edit_partners`. Changing active requires `partners.deactivate_partners`. An unchanged field does not require that permission. Reads require `partners.view_partners`. Anonymous calls are 401. Updates send `version`. A stale version is 409 `CONCURRENCY_CONFLICT` ("This record was changed by someone else. Reload and try again."), including when the rest of the body matches. Version starts at 1.

### Identity

Ids are stable GUIDs and are hidden from the tables. This slice stores no partner display number. Order and project numbering was later decided in W1 (A-NUM-01…02). No visible partner number was required. `CustomerParty` is a value type, `company` or `contact`, so a later order can name the customer separately from a representative contact. No order history, balances, or financial summaries were built.

### Idempotency

P-27 stays a proposal. This slice implements that design for partner creation and does not mark the proposal approved.

`POST /api/partners/companies` and `POST /api/partners/contacts` require an `Idempotency-Key` header that is a UUID. A missing or invalid key is 400. The key is scoped to the signed-in user and the command (`partners.create_company` or `partners.create_contact`). The fingerprint is the SHA-256 hex of the bound command. String content is hashed exactly, including spaces, and the stored name is trimmed only after the claim. The same key and the same payload create one record, and a later call returns that record. The same key with a different payload is 422 `IDEMPOTENCY_KEY_REUSED`. The claim is `INSERT … ON CONFLICT DO NOTHING RETURNING` inside the command transaction. When another request already owns the committed key, this request rolls back and reads the row in a new query. A lock timeout while that claim waits is 409 `IDEMPOTENCY_IN_PROGRESS` ("This request is still being saved. Try again."). Replay checks `partners.create_partners` again and rebuilds the response from the current row. Another user's key is not visible. In this slice the seven-day expiry applies to partner creation. W1 later uses it for work creation as well. A partner-creation key expires after 7 days, and only when that same key is retried: the expired row is deleted in its own transaction, then the key can create another record. There is no sweeper. That expiry is not a default for financial postings. Their duplicate protection has to stay for the life of the posting, and this slice does not build it. Updates use `version` and do not take an idempotency key. The create panel keeps one key for that open panel, including a retry, and a newly opened panel gets a new key.

### Migration

`20261011021034_AddBusinessPartners` creates schemas `partners` and `platform` if needed. `partners.companies` has id, name, phone, email, is_client, is_supplier, stage, is_active, version, created_at, and updated_at. Checks limit the name, phone, and email lengths, require stage `potential` or `established`, and require version above 0. Index `partners_companies_name_id_idx`. There is no unique name. `partners.contacts` has the same communication, role, stage, active, and version columns, plus `company_id` and `is_representative`. A representative must have a company. Foreign key `partners_contacts_company_id_fkey` references `partners.companies` with `ON DELETE RESTRICT`. Indexes `partners_contacts_name_id_idx` and `partners_contacts_company_id_idx`. `platform.idempotency_records` stores the actor, command type, key, 64-character fingerprint, command class, resource type and id, status code, created time, and optional expiry. The actor foreign key `idempotency_records_actor_user_id_fkey` references `access.users` with `ON DELETE RESTRICT`. Unique index `idempotency_records_scope_uq` is (actor, command type, key). A financial row must not expire, and any other row must. There is no partner `INSERT`. The only data `INSERT` is the EF migrations-history row. The script was reviewed before `database update` and applied to `lithograph_beta_dev` and `lithograph_beta_test`. No `EnsureDeleted` and no startup migration.

### P1 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. Files for that API stayed under the system temporary directory. Example companies and contacts were created through that API after the test database had been returned to setup required. They were not written to the development database. The user's Vite server on port 5173 was left running. The Testing API and the port 5174 Vite server were then stopped. `dotnet test Lithograph.slnx` ran after that, and `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` then returned `lithograph_beta_test` to setup required and zero users. The Development API was started again with `dotnet run --project src/Lithograph.Api --launch-profile http`.

| Check | Result |
|---|---|
| Migration `20261011021034_AddBusinessPartners` | Reviewed before apply. Creates `partners.companies`, `partners.contacts`, and `platform.idempotency_records`, with the checks, indexes, and restrict foreign keys above. No partner seed. The only data `INSERT` is the EF migrations-history row |
| `database update` on `lithograph_beta_dev` and `lithograph_beta_test` | Both applied `20261011021034_AddBusinessPartners`. The development history table contains that migration |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 92, IntegrationTests 74, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Independent roles, stage, and active state | Passed. Client, Supplier, both, and neither are stored separately from stage and active. Two companies can share a name |
| Representative and personal client | Passed. A linked representative without the client role is absent from client selection. Deactivating the company leaves the contact linked. An inactive client still appears in client selection. A standalone contact marked Client appears there |
| Client selection and permissions | Passed. Supplier-only records are excluded. Anonymous client selection is 401. A viewer cannot create. Create can set the initial active flag. Edit cannot change active. Deactivate cannot rename |
| Stale updates | Passed. Two updates of the same version produce one success and one 409 `CONCURRENCY_CONFLICT` |
| Search and page 2 | Passed. Page size 2 returns the second name-sorted page. Armenian text is stored and found. Contact-name search finds the company, company-name search finds the contact, and `_` is escaped |
| Idempotent creation | Passed. The same key and payload, including a retried name that still has a trailing space, creates one company and returns it again. The same key with a different payload is 422. Two concurrent requests with one key create one company and both receive it. The same key from another user creates a second company. A replay after create permission is removed is 403. A key held in an open transaction returns 409 `IDEMPOTENCY_IN_PROGRESS` and does not create the company. A retry after the 7-day expiry creates a second company |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 49 tests, 8 files, after the email and Cancel follow-up |
| `npm.cmd run build` | Passed. The JS chunk is 571.64 kB (`dist/assets/index-BjfolpDG.js`). The size warning was already present before this slice |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed after the suite. `lithograph_beta_test` was returned to setup required and zero users |
| Browser: both tabs and an edit panel | Passed on the test database. Companies and Contacts show the example records, role marks, stage, main contact, and "Showing 1–2 of 2". Navigation stays Orders, Projects, Business partners, Purchasing, Cash & Bank, Reports, and Settings. The Vite dev server also shows the existing development-only Component gallery link; the production build does not. An empty company name shows "Enter the name." The panel says company roles are not copied to contacts |
| Screenshots | `frontend/evidence/p1/companies-1920x1080.png`, `companies-1366x768.png`, `contacts-1920x1080.png`, `contacts-1366x768.png`, `company-edit-1920x1080.png`, and `company-edit-1366x768.png`. Headless Chrome at those viewports. The 1366 edit shot is scrolled so Save and the empty-name error are inside the viewport |
| Development director preserved | Passed. Counts at the top of this section. No development partner or file was stored |
| Selection past 100 | Passed. `dotnet test` UnitTests 92 and PartnerTests 8. Company page 2 at page size 100 contains the 101st company. Searching finds it. Client selection page 2 contains that client, a name search finds it, a supplier-only name is absent, and page size 101 is 400. Deactivating that company leaves the contact linked, with `companyIsActive` false, and a later save keeps the link. `npm.cmd run typecheck` and `npm.cmd run lint` passed. The contact screen loads a later company page, searches, and keeps an inactive company that is not in the loaded results |
| Email and Cancel | Passed. UnitTests 93. PartnerTests 9. Saving `desk` is 400 for a company update, a company create, and a contact create. A stored `desk` is returned as stored, and a rejected rename leaves the name, address, and version unchanged. A blank email is stored as null. The form shows "Enter a valid email address." and does not submit. Cancel discards the edited name, and opening the record again shows the stored name and email. `npm.cmd run typecheck` and `npm.cmd run lint` passed |

### Limitations

At the close of P1, Q-28 was still open. W1 later records order and project numbers and still stores no partner display number. There is no order history, balance, or permanent delete in P1. Quick client creation is recorded in the P2 section above. The seven-day idempotency expiry in P1 is the partner-creation lifetime. W1 later uses that same lifetime for work creation. It must not be reused for financial postings; those need durable duplicate protection, which was not built. A retried partner-creation key can create another record after seven days, and other expired partner-creation rows stay until that key is reused. The fingerprint is the bound command, so an omitted optional string matches a JSON null. The API still accepts a link to an inactive company, so an existing link can be saved; the editor's new-link search lists active companies. The F6 crash case is unchanged: a file left in the store with no metadata row is not found by pending-row cleanup, and no reconciliation procedure was added.

## F7 — Company settings and branding: complete

Settings → Company edits the single operating company: name, logo, primary and accent colors, operational time zone, and default deadline time. Branding is applied after Save. Login and setup keep the default text treatment. Orders were not implemented.

The development director was kept. No logo was written into the development image directory. After the Development API restart and catalog sync: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 1 system role, 20 permissions, and 4 access-history rows, all `role.catalog_synchronized`. The two new enforced permissions are `company.view_settings` and `company.edit_settings`, and the system Director role has them. `company.profile` has one row: Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, version 1, no logo. Catalog sync updates permission rows and the Director role's assignments. It does not write `access.users` or `access.sessions`. `GET /health/live` and `GET /health/ready` returned 200. `D:\LithographBetaFiles\dev` exists and is empty.

### Behavior

- One company per installation (A-TEN-01…04). There is no tenant key and no company switcher. `company.profile.singleton` must be true, and unique index `company_profile_singleton_uq` rejects a second row. The migration inserts no company row. Startup, and the first read when startup sync is off, insert the defaults only when the table is empty. An existing row is left as it was.
- The form is the company name (1–200 characters), the logo, primary and accent colors as uppercase `#RRGGBB`, an IANA time zone, and a default deadline time. The starting values are Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, and 18:00. There is no dark mode and no live preview of unsaved colors or of a file that has not been saved. The saved logo is shown. Cancel restores the last saved values and does not upload. The server rejects a short hex color, `rgb()`, an unknown time zone, and `24:00`. Changing the time zone or the deadline does not rewrite timestamps that are already stored. The deadline text says it is a default for future entries. No order screen reads it.
- A signed-in user can `GET /api/company/branding` (name, two colors, and the logo file id) without company administration. `GET /api/company/profile` requires `company.view_settings`. `PUT /api/company/profile` requires `company.edit_settings`. A logo change also requires `files.upload`, and the new file must be temporary and uploaded by that caller. Anonymous branding and file content are 401.
- The company owner policy lets any signed-in user read the file the profile currently points at. Attach and detach for owner type `company` require `company.edit_settings` and the single profile id. A different owner id is 404. Owner type `work` stays unregistered and returns 422 `UNSUPPORTED_OWNER`. Responses do not include a storage path.
- Save takes the company advisory lock, then the file locks, in module-rank order. The profile pointer, the new attachment, and the previous detach commit in one transaction. If that transaction fails, the previous logo stays attached and readable and the new upload stays temporary. Detach does not delete bytes. The previous file becomes `retained` and follows the F6 cleanup. Clearing the logo nulls the pointer and retains the old file. A file chosen and then cancelled is not uploaded. An uploaded file that is never saved stays temporary and expires under the existing 24-hour rule.
- The signed-in shell applies the two saved colors to the existing light theme: button fill, wordmark and heading ink, the active underline, and focus. When a chosen color is too light to read on white, ink, button text, and focus use the existing dark text `#1C1C1C`. Status chips and employee avatar colors stay on their own palettes. The header remains 52 px tall. The logo keeps its aspect ratio and transparency, limited to 36 px high and 180 px wide. With no logo, or when the image fails to load, the header shows the company name and clips a long name with an ellipsis. Login and setup do not request the logo.

### Migration

`20261010210458_AddCompanyProfile` creates schema `company` and table `company.profile` (id, singleton, name, primary_color, accent_color, time_zone, default_deadline, logo_file_id, version, updated_at). Checks require `singleton`, a name of 1–200 characters, uppercase `#RRGGBB` colors, a time zone of 1–64 characters, and a version above 0. Unique index `company_profile_singleton_uq`. Index `company_profile_logo_file_id_idx`. Foreign key `company_profile_logo_file_id_fkey` references `files.stored_files` with `ON DELETE RESTRICT`. There is no company-row `INSERT`. The only `INSERT` is the EF migrations-history row. The script was reviewed before `database update` and applied to `lithograph_beta_dev` and `lithograph_beta_test`. No `EnsureDeleted` and no startup migration.

### F7 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://127.0.0.1:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. That API stored files under the system temporary directory. The development database and `D:\LithographBetaFiles\dev` were not used for the logo. The user's Vite server on port 5173 was left running. After the browser flow, the backend suite ran, and `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` returned `lithograph_beta_test` to setup required and zero users. The Testing API and the port 5174 Vite server were then stopped. The Development API is `http://localhost:5180`.

| Check | Result |
|---|---|
| Migration `20261010210458_AddCompanyProfile` | Reviewed before apply. Creates `company.profile`, the checks and indexes above, and the restrict logo foreign key. No company seed. The only `INSERT` is the EF migrations-history row |
| `database update` on `lithograph_beta_dev` and `lithograph_beta_test` | Both applied `20261010210458_AddCompanyProfile` |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 87, IntegrationTests 67, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Singleton and concurrent edits | Passed. The default row is created once and a second insert is rejected. Two saves of the same version produce one 200 and one 409 `CONCURRENCY_CONFLICT`, and the stored name is one of the two |
| Authorization | Passed. Branding is available to a signed-in user without company administration. Profile read and write follow view and edit. A logo change also requires upload. An editor who did not upload the file cannot attach it. Anonymous branding and content are 401 |
| Logo replacement, removal, and lifecycle | Passed. A fault after both modules flush rolls the profile and the files back, and the previous logo stays readable. The replaced file becomes retained and is removed only after `detached_at` is aged. A cancelled upload stays temporary and is removed by the existing expiry. Removal clears the pointer, keeps the bytes as retained, and neither the reader nor the director can read that file. An untracked file written into the test directory with no row survives cleanup. `D:\LithographBetaFiles\dev` was unchanged |
| Invalid colors, time zone, and deadline | Passed. A bad color, an unknown time zone, and `24:00` are rejected. A save that sets the zone to UTC and the deadline to 09:30 does not change file `uploaded_at`, user `created_at` or `updated_at`, or session `created_at` or `expires_at` |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 39 tests, 7 files |
| `npm.cmd run build` | Passed. The JS chunk is 542.96 kB. The size warning was already present before this slice |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed after the suite. `lithograph_beta_test` was returned to setup required and zero users |
| Browser: defaults, cancel, invalid color | Passed on the test database. The form opened as Lithograph, `#000032`, `#FF3700`, Asia/Yerevan, 18:00, and no logo. The header stayed the text "Lithograph" in `rgb(0, 0, 50)` while the form held an unsaved name and color. Cancel restored the saved values. `#GG0000` was refused with "One or more fields are invalid." and the header stayed Lithograph |
| Browser: save, refresh, contrast, logo | Passed. Saving `#FFFFFF` kept the button fill white and used `rgb(28, 28, 28)` for the button text, the wordmark, and focus. The later save applied the long name, `#003366`, and `#C2410C` only after Save. Refresh kept those values, Asia/Yerevan, and 18:00. A wide transparent PNG displayed at 180×21 inside the 52 px header. Its image alt is empty and the link name is the company name. Sign-in stayed on the default navy heading and showed no logo. The deadline control draws 18:00 in the browser's locale format |
| Screenshots | `frontend/evidence/f7/company-settings-1920x1080.png`, `company-settings-1366x768.png`, `shell-1920x1080.png`, and `shell-1366x768.png`. Headless Chrome at those viewports, after a test-database director session. At 1366×768, Save and Cancel are inside the viewport. The header logo is the wide test image, not a screenshot of the interface |
| Development director preserved | Passed. Counts at the top of this section. No development file was stored |

### Storage limitation carried from F6

Database-tracked deletion is retryable: a row left in `deletion_pending` is tried again by a later cleanup. A crash after a file is renamed into the store and before its metadata row is inserted leaves a file with no row. Pending-row cleanup does not find those files. They need an explicit reconciliation procedure. That procedure was not added in F7.

## F6 — Image storage: complete

JPEG, PNG, and WebP uploads are stored in a dedicated directory and downloaded only through an authorized API. There is no upload screen. The notes below describe F6 as it finished. F7 later added the company owner policy and the company profile.

The development director was kept. After the F6 Development API restart and catalog sync: 1 user (`director`, active), 1 session, 0 employees, 0 stored files, 1 system role, 18 permissions, and 3 access-history rows, all `role.catalog_synchronized`. The added permission is `files.upload`, and the system Director role has it. Catalog sync updates permission rows and the Director role's assignments. It does not write `access.users` or `access.sessions`. `GET /health/live` and `GET /health/ready` returned 200. `D:\LithographBetaFiles\dev` exists and is empty.

### Decisions

Q-22 is resolved as A-FIL-01…05 in `docs/spec/03_DECISION_REGISTER.md`. P-21 is superseded by those decisions. P-07 and the other proposals were not approved.

- A-FIL-01: a dedicated configurable directory outside the public web root and outside Git. Development uses `D:\LithographBetaFiles\dev`.
- A-FIL-02: JPEG, PNG, and WebP only, judged from the file content.
- A-FIL-03: one image is at most 10,485,760 bytes (10 × 1024 × 1024).
- A-FIL-04: uploading the same bytes again creates a separate file record.
- A-FIL-05: a backup is the database and the image directory from the same moment. Restoring only one of them is not consistent.

These are engineering limits, not new decision IDs. A decoded image may be at most 8,192 pixels on an edge and at most 8,388,608 pixels (8 × 1024 × 1024). Header dimensions are checked before a bitmap is allocated. A never-attached file is eligible for removal 24 hours after `uploaded_at`. A file released by its owner is eligible 24 hours after `detached_at`. One cleanup claims at most 100 rows. Cleanup does not scan the storage directory.

### Storage and validation

`Files:StoragePath` is empty in `appsettings.json` and `D:\LithographBetaFiles\dev` in `appsettings.Development.json`. Testing must be an absolute directory under the system temporary path, must not be the development store, and must not sit under a `wwwroot` segment. Startup creates the configured directory, writes and deletes `write-probe`, and fails with "File storage is unavailable or not writable at '{path}'." when that write fails. Any other environment is refused.

The byte limit is enforced while the upload is read. A chunk that would pass 10,485,760 image bytes is not written. The multipart request limit is 10,551,296 bytes so a maximum-size image plus form framing can arrive; the image-byte counter is still 10,485,760. Content is identified from the bytes, not from the extension or the supplied MIME type. Corrupt and unrecognized content is rejected. GIF, BMP, and TIFF are rejected as unsupported.

Image checks use SkiaSharp 4.153.1. The package `LICENSE.txt` is the MIT license. The package embeds Google's Skia engine, which SkiaSharp documents as the BSD-licensed Skia library. The original uploaded bytes are stored. Decode is only a content check, so PNG and WebP transparency is preserved. An animated WebP is accepted when its first frame decodes; the original bytes are stored.

A caller-supplied name is never used as a filesystem path. The stored name is `{guid}.jpg`, `.png`, or `.webp`. The display name keeps only the last path segment, strips control characters, and replaces `.`, `..`, and an empty name with `image`. API responses do not include the storage name or the directory. There is no static-file middleware.

### Schema

`20261010195239_AddStoredFiles` creates schema `files` and table `files.stored_files` (id, storage_name, display_name, media_type, byte_size, width, height, checksum_sha256, uploaded_by_user_id, uploaded_at, owner_type, owner_id, attached_at). `20261010201948_AddStoredFileLifecycle` adds `lifecycle` and `detached_at`. The lifecycle values are `temporary`, `attached`, `retained`, and `deletion_pending`. Checks keep the byte cap, pixel cap, media types, storage-name pattern, and checksum, and require an attached row to have an owner and an attached time. A retained row has `detached_at` and no owner. There is no order column. Ordering stays with the owning module. Unique index `stored_files_storage_name_uq`, an index on the uploader, and partial indexes for temporary, retained, and deletion-pending rows. Foreign key `stored_files_uploaded_by_user_id_fkey` references `access.users` with `ON DELETE RESTRICT`. The owner is an opaque pair, not a foreign key, and there is no CLR navigation. Access does not call Files.

Both scripts were reviewed before they were applied. The lifecycle script's only data change is setting `lifecycle` from the existing owner columns. Its only `INSERT` is the EF migrations-history row. `database update` applied both migrations to `lithograph_beta_dev` and `lithograph_beta_test`. No `EnsureDeleted` and no startup migration.

### Access

`POST /api/files` requires a signed-in user, permission `files.upload`, and the existing CSRF cookie and `X-CSRF-Token` header. `GET /api/files/{id}` and `GET /api/files/{id}/content` require authentication. Knowing an id is not enough. Content is returned with `Content-Disposition: inline`, `X-Content-Type-Options: nosniff`, and `Cache-Control: private, no-store`.

An unattached file can be read or deleted only by the uploading user, and only while that user still holds `files.upload`. Another signed-in user, including a director who holds every permission, receives 403.

After attachment, read and detach use `IFileOwnerPolicy` for that owner type. The answers are Allow, Deny, and Missing. At the end of F6 no production policy was registered, so `company`, `work`, and any other unregistered type returned 422 `UNSUPPORTED_OWNER`. F7 registers the company policy. `work` stays unregistered. Attach also requires the caller to be the uploader and to hold `files.upload`, and the file must still be temporary. A missing owner is 404. A policy denial is 403. Attaching a file that is already attached is 409 `FILE_REFERENCED`.

Detach requires Allow from the current owner policy. It does not succeed for the uploader merely because that person uploaded the file, and it does not succeed when the owner record is missing. The row becomes `retained`: owner columns are cleared, `detached_at` is set, and the bytes stay. The uploader cannot read, delete, or attach that file again. A retained file is not an active reference. Deleting an attached file is 409 `FILE_REFERENCED` when the caller can see that it is attached, and 403 otherwise. A file that still names an owner is never removed. There is no list-all endpoint. A test-only policy for owner type `test` is registered by the test host and is not part of the API.

### Lifecycle

`temporary` means the file was never attached. The uploading user who still holds `files.upload` can read it, delete it, or attach it. It becomes eligible for removal when `uploaded_at` is at least 24 hours old.

`attached` means an owner policy allowed the uploader to attach it. Read and detach follow that policy. Delete is refused while the owner columns are set.

`retained` means an authorized detach cleared the owner. Retention runs from `detached_at`, not from `uploaded_at`, so a file that was just detached is not purged because the original upload is old. Nobody receives the uploader's temporary access again. The bytes remain until that 24-hour detach retention elapses.

`deletion_pending` means cleanup has claimed the row under the file's advisory lock and rechecked that it was still eligible. Attach and read do not succeed. Bytes are deleted only after a second lock and a second check that the row is still pending and has no owner. The row is removed only after the file is gone or was already gone. If the filesystem delete fails, the row stays pending and a later cleanup tries again. Two cleanups lock the same ids in sorted order, so one removal wins.

Attach and detach change only database columns inside the command transaction. A rollback leaves the bytes where they were. Upload still writes `{guid}.partial`, inspects it, renames it, and inserts the row. If that insert does not commit, that upload deletes its own partial and final files. A crash after the rename and before the insert can leave a file with no row. Cleanup does not scan the directory for those files. It reads at most 100 temporary ids, 100 retained ids, and 100 pending ids, then keeps at most 100 of them. This runs at the start of an upload. It is not a hosted service and not a background job, and it does not run at startup.

### Employees wording

The Employees introduction is now "Manage employees and their optional login accounts." Nothing else on that screen was redesigned.

### F6 checks

The Development API was stopped so the build could replace outputs it had locked, then started again with `dotnet run --project src/Lithograph.Api --launch-profile http` (Development, user-secrets `lithograph-beta-api`). The user's Vite server on port 5173 was left running. There is no upload screen, so this slice was not exercised in the browser, and the development director password was not used.

| Check | Result |
|---|---|
| Migration script `20261010184333_AddEmployees` → `20261010195239_AddStoredFiles` | Reviewed before apply. Creates schema `files` and `files.stored_files`, the checks and indexes above, and the restrict uploader foreign key. The only `INSERT` is the EF migrations-history row |
| `database update` on `lithograph_beta_dev` and `lithograph_beta_test` | Both applied `20261010195239_AddStoredFiles` |
| `dotnet build` of the solution, before the migration | Passed — 0 warnings, 0 errors |
| `dotnet test Lithograph.slnx` | IntegrationTests 55 passed. UnitTests 75 passed and 1 failed: the model test still expected only the employee login foreign key |
| Unit tests after that assertion included the uploader foreign key | Passed — 76, 0 failed, 0 skipped |
| Stored-file integration tests | Passed — 4, inside the 55 above. JPEG, PNG, and WebP uploads; PNG alpha preserved; duplicate records; oversized, corrupt, disguised, and over-dimension images left no file; anonymous download 401; missing CSRF 403; another user cannot read a temporary file; path traversal is not a file id; `company` ownership is 422; attached access follows the test owner policy; referenced delete is 409; detach keeps the bytes; a failed metadata save returns 500 `INTERNAL_ERROR` without the injected exception text and leaves no file; abandoned rows and old unreferenced files are removed; `D:\LithographBetaFiles\dev` was unchanged and the test cleanup refuses to erase it |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 33 tests, 5 files, including the new Employees sentence |
| `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` | Passed. `lithograph_beta_test` was returned to setup required and zero users |
| Development director preserved | Passed. Counts at the top of this section. No development file was stored |
| Lifecycle review, 11 October 2026 | `20261010201948_AddStoredFileLifecycle` reviewed and applied to both beta databases. `dotnet test Lithograph.slnx` passed — UnitTests 77, IntegrationTests 62, 0 failed, 0 skipped. The run includes the uploader foreign-key assertion, detach authorization, detach-time retention, attach/detach rollback leaving the bytes in place, a failed byte delete staying pending until the next cleanup, attach winning a lock over cleanup, cleanup claiming an expired file before a concurrent attach, two concurrent cleanups, and a 101-file batch removing at most 100 rows. `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` was run again afterward and passed |

## F5 — Employees: complete

Settings has Users & permissions and Employees. An employee can exist without a login, and a login can exist without an employee. This section records F5 as it finished.

The development director account that already existed was kept. After the F5 Development API restart and catalog sync: 1 user (`director`, active), 1 session, 0 employees, 1 system role, 17 permissions, and 2 access-history rows, both `role.catalog_synchronized`. Catalog sync updates permission rows and the Director role's assignments. It does not write `access.users` or `access.sessions`. No employee and no staff account was created. `GET /health/ready` returned 200.

### F5 behavior

- People owns `people.employees`. Fields are full name, initials, a stored avatar-color key, active flag, and an optional user id. There is no photo, position, phone, email, salary, or order assignment. Initials are suggested from the name and can be edited. The eight color keys are orange, violet, teal, pink, blue, red, green, and amber. Avatars are 28 px initials.
- The user link is a unique index `employees_user_id_uq` on `people.employees.user_id`, foreign key `employees_user_id_fkey` to `access.users` with `ON DELETE RESTRICT`. PostgreSQL allows multiple nulls. A second link to the same user is 409 `USER_ALREADY_LINKED` and does not replace the existing link. There is no CLR navigation between the modules. Access does not call People. The signed-in badge is composed in the auth controller.
- Employee active and login active are separate columns. Deactivating one does not change the other. A linked row shows both statuses. Linking grants no permission.
- Enforced permissions: `people.view_employees`, `people.create_employees`, `people.edit_employees`, `people.deactivate_employees`, and `people.link_login`. Create requires create; setting a user on create also requires link. An update requires edit, deactivate, or link only for the field that changed. `GET /api/people/employees/login-accounts` requires link and returns id, username, isActive, and linked. It does not return roles, permissions, or hashes.
- `sales.view_selling_price` is described as awaiting the selling-price screens, and `calculation.use` as awaiting the calculator. Both stay unenforced. No pricing endpoint was added. The director creates the reusable "Order pricing" role in the existing role UI and assigns it. Nothing seeds or assigns that role.
- If the current user is linked to an employee, the shell uses that employee's initials and color. Otherwise it keeps the account-initials fallback. Saving an employee refreshes `GET /api/auth/me` without a new login.
- Access history now includes the current username or role name for the subject. A missing subject stays unnamed. The stored summary is not rewritten. The screen replaces known permission codes with their names.

### Migration

`20261010184333_AddEmployees` creates schema `people` and table `people.employees` (id, full_name 200, initials 2, avatar_color 20, is_active, nullable user_id, created_at, updated_at), primary key, restrict foreign key `employees_user_id_fkey`, and unique index `employees_user_id_uq`. The script has no `INSERT`. It was reviewed before `database update`.

Applied to `lithograph_beta_dev` and `lithograph_beta_test` through `LITHOGRAPH_MIGRATION_TARGET` and the design-time factory. The factory refuses any other target and does not log the connection string. No `EnsureDeleted` or startup migration.

### F5 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://localhost:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. The development database was not reset. After the browser flow, `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` cleared `lithograph_beta_test` back to setup required and zero users.

| Check | Result |
|---|---|
| `dotnet build` as part of `dotnet test Lithograph.slnx` | Passed — 0 warnings, 0 errors |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 70, IntegrationTests 50, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Optional link, duplicate link, independent active flags | Passed. An employee can be saved with no user. A second assignment of the same user is 409 `USER_ALREADY_LINKED` and leaves the first link. Deactivating an employee leaves the login active, and deactivating the login leaves the employee active |
| API permissions | Passed. Anonymous employee list is 401. A viewer cannot create or list login accounts (403). An editor can rename and cannot link. A linker cannot call `/api/access/users`. Login-account JSON is only id, username, isActive, and linked |
| Order pricing role | Passed. The role's effective permissions are exactly `calculation.use` and `sales.view_selling_price`, and those descriptions say they are awaiting their screens |
| Signed-in badge | Passed. Linking the signed-in user updates `GET /api/auth/me` initials and color without a new login |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 33 tests, 5 files |
| `npm.cmd run build` | Passed. The production bundle contains "Employees", "Users & permissions", and "Not built yet". It does not contain "Component gallery" or "Order pricing". The JS chunk is 534.51 kB; that size warning was already present before this slice |
| Browser: four employees, search, filter, edit | Passed on the test database. Aram Khachatryan AK orange, Samvel Martirosyan SM violet, Artyom Tsaturyan AT teal, Suren Gasparyan SG pink. Search `sam` left only Samvel. Inactive with no inactive rows said "No employees match." Cancel left Suren's initials as SG |
| Browser: links, both statuses, protected picker | Passed. Linking director to Aram showed Employee Active and Login Active, and the shell avatar became AK orange without logout. Changing that color to blue updated the shell without logout. Samvel linked to clerk. Turning Samvel inactive left clerk active. Turning clerk inactive left Samvel active and showed Login Inactive. The picker marks director and clerk "already linked" and disables those options |
| Browser: Order pricing and history | Passed. The director created role "Order pricing" with only "Use the calculator" and "View selling prices", both marked awaiting their screens, and assigned it to `clerk`. Effective permissions were those two names. History showed "Role Order pricing" and "User clerk", with readable permission names instead of the stored codes |
| Screenshots | `frontend/evidence/f5/employees-list-1920x1080.png`, `employees-list-1366x768.png`, `employees-edit-1920x1080.png`, and `employees-edit-1366x768.png`. Headless Chrome at those sizes, after a test-database director session. The list shows the four unlinked employees. The edit panel is Aram Khachatryan. At 1366×768, Close, Cancel, and Save employee were inside the viewport |
| Development director preserved | Passed. See the counts at the top of this section. No development employee was created |

## F4 — Users, roles, and permissions: complete

Settings → Users & permissions lists users and reusable roles and edits them in side panels. The backend enforces every administration action. F5 later added the Employees tab, the optional login link, and the history subject name. The F4 notes below describe F4 as it finished.

The development director account that already existed was kept. Its username, active flag, password hash, and existing session were unchanged by F4. Catalog synchronization on the restarted Development API added the F4 permission rows to the Director role and wrote one access-history row. It did not create another user.

### F4 behavior

- Accounts are username and password only (A-ACC-01). There is no email field and no employee link (A-ACC-04 is F5). Roles are reusable permission sets, not job titles (A-ACC-07). The approved screenshot `14-users-permissions` is a visual reference; its role names, employee tab, exceptions, and data-scope control were not implemented.
- User administration (`access.administer_users`): create, edit username, activate or deactivate, assign roles, and reset a password. Responses and history never include a password, hash, or session token. An administrator reset revokes every session for that user. Changing one's own password stays on the account menu and is a different action: it keeps the current session and revokes the others.
- Role administration (`access.administer_roles`): create, edit, and assign action permissions. Effective permissions on a user are read-only. Deleting a role that is still assigned returns 409 `ROLE_IN_USE` and leaves those assignments in place. An unassigned role that is not the system role can be deleted.
- The Director role is a system role. It cannot be renamed, deleted, or lose a catalog permission (409 `ROLE_PROTECTED`). A change that would leave no active user on that role returns 409 `LAST_DIRECTOR`, including when two such requests run together under the Director advisory lock (A-ACC-03).
- A caller may add a role or permission only when they already hold every permission being added. Otherwise the API returns 403 `PRIVILEGE_ESCALATION`. Removing access is allowed except for the last usable Director. Permissions are loaded from the database on the request, so a role change applies to the next request without revoking the session.
- Ten of the twelve catalog codes are not enforced yet. Their description is "Not used by a screen yet." The two enforced codes are `access.administer_users` and `access.administer_roles`. `reports.export` is included and not enforced. No per-user exception and no row scope (Q-30) were added.
- `FieldProjection` omits a value unless the caller holds every sensitivity class it depends on. A derived margin needs both selling price and estimated cost (R-07). `FieldQueryGuard` rejects a filter or sort on a hidden field (R-08). The only HTTP use is the test-only field probe.
- Access history is `access.changes`: actor, time, subject, action, and a summary of usernames, role names, and permission codes. The actor is null for catalog synchronization. P-11 stays a proposal; this is the Access module's own history, not a generic audit log.

### Migration

`20261010174904_AddAccessAdministration` adds `access.permissions.enforced` (boolean, default false) and `access.changes` (actor foreign key restrict, no foreign key on the subject). Indexes are `changes_subject_occurred_idx` and `IX_changes_actor_user_id`. The script inserts no users, passwords, roles, or permissions. It was reviewed before `database update`.

Applied to `lithograph_beta_dev` and `lithograph_beta_test` through `LITHOGRAPH_MIGRATION_TARGET` and the design-time factory. The factory refuses any other target and does not log the connection string. No `EnsureDeleted` or startup migration.

### F4 checks

Browser checks used a Testing API on `http://127.0.0.1:5181` and Vite on `http://localhost:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. The development database was not reset. After the browser flow, `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` cleared `lithograph_beta_test` back to setup required and zero users.

| Check | Result |
|---|---|
| `dotnet build Lithograph.slnx` | Passed — 0 warnings, 0 errors, after the previous Development API process was stopped so the build could copy its output |
| `dotnet test Lithograph.slnx` | Passed — UnitTests 58, IntegrationTests 45, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Anonymous and unauthorized administration | Passed — anonymous `GET /api/access/users` is 401 `UNAUTHENTICATED`. A signed-in user without administration authority gets 403 `FORBIDDEN` for the user list and for creating a role |
| Username uniqueness, secrets, session revocation | Passed — a second `Clerk` username is 409 `USERNAME_TAKEN`. User and history JSON do not contain the password or `passwordHash`, and the test log does not contain either password. Administrator reset makes the old session 401 `SESSION_REVOKED`. Deactivation does the same. Deleting an assigned role is 409 `ROLE_IN_USE` and the user-role row remains |
| Permission change on the next request | Passed — removing `access.administer_users` from a role makes the existing session 403 on the next user-list request, and `GET /api/auth/me` no longer lists that code |
| Privilege escalation and last Director | Passed — a user who cannot administer roles gets 403 `FORBIDDEN` when editing a role. A role administrator who does not hold selling-price view gets 403 `PRIVILEGE_ESCALATION` when adding it. Assigning the Director role without holding its permissions is the same code. Deactivating the only Director is 409 `LAST_DIRECTOR`. Deleting that role is 409 `ROLE_PROTECTED` |
| Concurrent last-Director protection | Passed — two overlapping deactivations of the two Director users produce one 200 and one 409, and exactly one active Director assignment remains |
| Field projection | Passed — unit tests omit a field and a derived margin when either class is missing, and reject a hidden sort. The test-only probe returns the selling price, omits estimated cost and margin, rejects `sort=estimatedCost` with 403, and returns 401 when anonymous |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 26 tests, 4 files |
| `npm.cmd run build` | Passed. The production bundle contains "Users & permissions", "Administrator password reset", and "Not built yet". It does not contain "Component gallery". The JS chunk is 525.04 kB; that size warning was already present before this slice |
| Browser: role, user, restricted login | Passed on the test database. The director created a Clerk role with only "View selling prices", then user `clerk` with that role. After logout, `/settings` stayed on sign-in. Signed in as `clerk`, Settings showed "You do not have permission to administer users or roles." |
| Browser: reset, Director protection, deactivate | Passed. The user panel shows effective permissions as read-only text and an "Administrator password reset" form whose copy is separate from "Change password". Resetting the clerk password reported that every session was signed out; the previous password then failed and the new one signed in, still without administration. Turning the director inactive was refused as the last usable Director, and that session stayed signed in. Turning the clerk inactive left the row Inactive. The database row was inactive before the test database was cleared. The Clerk role panel says assigned access is not removed automatically and offers no Delete |
| Screenshots | `frontend/evidence/f4/settings-1920x1080.png` and `settings-1366x768.png`. Headless Chrome at those window sizes, after a test-database director session was placed in the cookie jar. The user panel is open and the password fields are empty. The 1366 page scrolls inside the panel |
| Development director preserved | Passed. Before the Development API restart: 1 user (`director`, active), 1 session, 0 access-history rows. After restart and catalog sync: still that one active user and that one session; the password-hash fingerprint and the session-token fingerprint were unchanged; permissions are 12; one history row, action `role.catalog_synchronized`. `GET /health/ready` returned 200. No staff account was created |

## F3 — Authentication and first-run director: complete

F3a is the backend and Access persistence. F3b is first-run setup, login, and the authenticated shell. The notes below describe F3 as it finished. F4 later extended the catalog, added administration, and preserved the development director the user created after F3. At the end of F3 that development account did not exist yet.

F3a adds server-side sessions, first-run director setup, login, logout, the current-user endpoint, password change, CSRF protection, and a bounded login rate limit. Persistence is the `access` schema plus the EF history table `platform.__ef_migrations`. There are no business tables and no seeded credentials.

P-05, P-06, and P-24 through P-26 stay proposals in `docs/spec/03_DECISION_REGISTER.md`. The choices below are the F3 implementation, not approvals of those proposals or of anything else in the register.

### Working choices and limits

- Sessions: 32 cryptographically random bytes, base64url, sent in the HttpOnly cookie `lithograph.session`. Only the SHA-256 hex hash is stored. Absolute lifetime 12 hours and idle lifetime 8 hours (`Authentication` in `appsettings.json`; each must be 1–720 hours). Last activity is written at most every 5 minutes by `SessionActivity.TouchAsync`, an allow-listed `ExecuteUpdate` outside the command runner. That write is a narrow maintenance exception: an authenticated read does not open a runner transaction. The statement sets only `last_activity_at`, and only for a session that is unrevoked, still inside its absolute expiry, and still inside its idle window. It cannot clear `revoked_at`, extend `expires_at`, or change the token hash. Expired and revoked rows are not purged.
- Cookie security: HttpOnly, `SameSite=Lax`, path `/`. Production, and every environment other than Development and Testing, always marks the session cookie Secure, including when the request arrived over HTTP. Development (case-insensitive) and Testing may omit Secure only when that request is not HTTPS. `Request.IsHttps` alone never turns a production cookie insecure. A reverse proxy is not detected, and no forwarded-headers deployment was added. TLS terminated in front of the app must still be HTTPS to the browser, or the browser will not send the cookie.
- CSRF: the ASP.NET Core antiforgery system. The cookie token is data-protected; the request token is validated with `IAntiforgery.ValidateRequestAsync`. A matching arbitrary cookie and header pair is rejected. `IAntiforgeryAdditionalDataProvider` binds the token to the authenticated user id, or to `anonymous` when nobody is signed in, so a token from before login or logout does not survive that identity change. `CsrfMiddleware` validates unsafe `/api` methods first, then on response start calls `GetAndStoreTokens` and returns the request token in `X-CSRF-Token` for the identity at the end of the request. Setup, login, and logout set `HttpContext.User` before that refresh. Cookie `lithograph.csrf` is HttpOnly, `SameSite=Lax`, and its Secure policy is Always outside Development and Testing, `SameAsRequest` inside them. Failure is 403 `CSRF_VALIDATION_FAILED`. `GET /api/auth/csrf` is the anonymous bootstrap. Health endpoints are outside `/api`. There is no CORS policy. The browser keeps the request token in memory only.
- Passwords: ASP.NET Core Identity PBKDF2 hasher. Length 8–200, not trimmed or case-folded. Setup and password change reject anything else with 400. Login of an over-long password does not hash that string. Unknown user, inactive user, and wrong password share the 401 `INVALID_CREDENTIALS` body. A dummy hash exists only in memory.
- Usernames: stored first-run value is `director`. Lookup uses trim plus invariant upper case.
- Password change: requires the current password. A wrong current password changes nothing. Success stores a new hash and revokes every other active session; the session that submitted the change stays valid. A hasher result of `SuccessRehashNeeded` is treated as success and does not rewrite the hash.
- Login rate limit: fixed window, 10 permits per 60 seconds per remote IP, queue length 0, only `POST /api/auth/login`. It runs after CSRF validation. 429 `LOGIN_RATE_LIMITED`.
- Setup: an advisory lock (`pg_advisory_xact_lock`) is taken inside the command before the director row is inserted. Setup stays closed once `access.installation_state.initialized_at` is set, even if the user row is later removed. Setup does not create a session. A unique violation becomes 409 `SETUP_ALREADY_COMPLETED`.
- Transactions: only `CommandRunner` begins or commits. Module operations flush inside that transaction. Nested commands are rejected. Deadlock (`40P01`) and lock timeout (`55P03`) become 409 `CONFLICT_RETRY`. Lock timeout defaults to 5 seconds.
- Write boundary: a `SaveChanges` interceptor requires a runner transaction and an active module scope, and rejects a tracked entity whose namespace module differs. Allow-listed bulk SQL bypasses that check. The source scan failed when `BeginTransaction` was added outside an allow-listed method, and passed again after that method was removed. Out-of-order locks throw in Development and Testing; other environments log the violation and still acquire the lock. No row locks and no idempotency store.
- Catalog at the end of F3: the nine permission codes named in architecture §10.1, plus the system Director role, which receives all of them. Synchronization does not delete retired codes. It runs on API startup when `Access:SynchronizeOnStartup` is true, and does not create a user. F4 later added administration permissions, `reports.export`, and the last-director rule.
- Authorization: the fallback policy requires an authenticated user. Anonymous access is explicit on setup status, first-run setup, login, logout, `GET /api/auth/csrf`, both health checks, and the test-only error probes. Unmatched routes use an anonymous fallback that returns 404 so the standard error page still writes `NOT_FOUND`. A test-only endpoint with no auth attribute returns 401 until a session exists.
- Logging uses message templates. Passwords, raw session tokens, and connection strings are not logged. EF sensitive logging is off.

### Migration

`20261010163522_AddAccessAuthentication` creates `access.users`, `access.sessions`, `access.roles`, `access.permissions`, `access.user_roles`, `access.role_permissions`, and `access.installation_state` (check `id = 1`). History is `platform.__ef_migrations`. The script has no `INSERT` of users, roles, or passwords. It was reviewed before `database update`.

Applied to `lithograph_beta_dev` and `lithograph_beta_test` through `LITHOGRAPH_MIGRATION_TARGET` and the design-time factory. The factory refuses any other target and does not log the connection string. No `EnsureDeleted` or startup migration. After the tests, leftover rows in the test database were deleted; both databases then had the tables and history row, and zero users, roles, permissions, sessions, and installation-state rows. The development director was not created.

### F3a checks

| Check | Result |
|---|---|
| `dotnet test Lithograph.slnx` | Passed — UnitTests 40, IntegrationTests 36, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Focused Access and source-scan unit tests | Passed — 15, then the full unit project 40 |
| Source-scan demonstration | Failed while `CommandRunner.ForbiddenWriteDemonstration` called `BeginTransaction` (`Assert.Empty` was not empty). The method was removed. The same test then passed (1 passed) |
| Concurrent setup, setup permanence, login, anonymous rejection, logout, expiry, inactive user, password change, CSRF, setup rollback, catalog restore, activity touch, rate limit, module-write and transaction guards | Included in the 36 integration tests, all passed |
| Development director | Not created. `access.users` count on `lithograph_beta_dev` was 0 |
| Frontend | No frontend files changed in F3a. Frontend checks were not repeated for F3a |

The local `dotnet ef` command shim was not available after `dotnet tool restore`; the restored `dotnet-ef` 10.0.12 assembly was executed directly. `database update` first failed to read `platform.__ef_migrations` because that table did not exist yet, then created it and applied the migration. Both databases finished with migration `20261010163522_AddAccessAuthentication`.

### F3b checks

The browser flow used a Testing API on `http://127.0.0.1:5181` and Vite on `http://localhost:5174` with `LITHOGRAPH_API_PROXY` pointed at that API. The development API on port 5180 was not started. After the flow, and again after the backend suite, leftover rows in `lithograph_beta_test` were deleted. `lithograph_beta_dev` still had 0 users immediately before the final backend run. The final run is guarded to `lithograph_beta_test`.

| Check | Result |
|---|---|
| `dotnet test Lithograph.slnx` | Passed — UnitTests 49, IntegrationTests 39, 0 failed, 0 skipped. Warnings are errors; this build reported none |
| Default authentication | Passed — anonymous `GET /test-only/auth/open` is 401 `UNAUTHENTICATED`; the same call is 204 after login. Health, setup status, and CSRF bootstrap stay anonymous. Repeated setup stays 409 |
| Production cookie policy | Passed in unit tests — Production and Staging are Secure even on HTTP; Development and Testing follow the request. The Testing HTTP host's `Set-Cookie` was HttpOnly and not Secure |
| CSRF browser sequence | Passed in the integration test and again from the browser: bootstrap, setup, and login succeed with the anonymous token; the login response issues a different token; the old token is 403 on password change; logout issues another token; the pre-logout token cannot log in; a copied cookie/header pair is 403. A second setup with a valid token is 409 `SETUP_ALREADY_COMPLETED` |
| Session touch | Passed — a real touch leaves `revoked_at`, `expires_at`, and the token hash unchanged. A revoked session and an absolutely expired session are not updated |
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 20 tests, 3 files |
| `npm.cmd run build` | Passed. Production bundle contains "Not built yet" and does not contain "Component gallery" |
| Browser: setup | Passed on the test database. Username `director` is shown. A short password shows "Password must be at least 8 characters." A mismatch shows "Enter the same password again." Show/Hide works. One submit creates the account and opens sign-in with "The director account is ready. Sign in to continue." |
| Browser: login and shell | Passed. Wrong password shows "Invalid username or password." Success opens Orders, still "Not built yet." Refresh restores the session. The avatar text is `DI` and the button name is "Signed in as director." Wrong current password stays signed in. Password change shows "Password changed." The old password then fails and the new one opens Orders. Logout returns to sign-in. `/settings` while signed out stays on sign-in. `localStorage` and `sessionStorage` stayed empty; `document.cookie` was empty |
| Browser: rate limit and CSRF | Passed. After the permit window filled, the form showed "Please wait before trying again. Too many sign-in attempts." A browser `fetch` without the token, and one with a forged pair, both returned 403 `CSRF_VALIDATION_FAILED` |
| Browser: API unavailable | Passed. With the test API stopped, reload showed "Cannot reach the server" and Retry, not the setup form. A proxy 502 is treated as that connection error. After the test API started again, Retry returned to sign-in |
| Screenshots | `frontend/evidence/f3/setup-1920x1080.png`, `setup-1366x768.png`, `login-1920x1080.png`, `login-1366x768.png`. Headless Chrome captured these empty forms. The interactive checks ran in the Cursor browser against the same Vite server |

Not exercised in the browser: a 403 for insufficient permission, because no business endpoint returns one yet. The component test keeps a signed-in user on 403 and returns to sign-in on 401 `SESSION_EXPIRED`. Distinct expired and revoked 401 codes remain covered by the integration tests.

## F2 — Shared UI foundation: complete

Theme, top navigation, shared components, and a development-only component gallery are in place. Orders and the other primary sections are placeholders. Orders, New order, and Order details were not implemented. F2 itself did not change backend, database, or authentication code. Backend tests were not repeated for F2.

The sizes used are the adjustable defaults supplied for this slice (avatar 28 px, controls 36 px, body text 14 px; viewports 1920×1080 and 1366×768). They are not recorded here as permanent business rules.

### F2 checks

| Check | Result |
|---|---|
| `npm.cmd run typecheck` | Passed (`tsc -b`, exit 0) |
| `npm.cmd run lint` | Passed (0 warnings) |
| `npm.cmd test` | Passed — 12 tests, 2 files |
| `npm.cmd run build` | Passed. Production bundle contains "Not built yet" and does not contain "Component gallery" |
| Buttons use brand primary | Passed — live Check button computed background `rgb(0, 0, 50)`; `--variant-containedBg` is `#000032` |
| Avatars one size | Passed — live avatar 28×28 px; component test checks both examples |
| Status colors independent of brand | Passed — both "In production" chips computed `rgb(204, 251, 241)`, which is not `#000032` or `#FF3700` |
| Keyboard focus | Passed in component tests (tab reaches Skip to content, then Lithograph, then Orders). Headless Chrome Tab at 1366×768 moved focus through those same links and then Projects. Each focused link computed `outline: 2px solid rgb(0, 0, 50)` with offset 2 px. Screenshot: `frontend/evidence/f2/focus-1366x768.png` |
| Both viewports | Passed. At 1366×768 the header client width was 1366 and did not scroll; the last link ended at 964 px. Body text computed 14 px and nav links 36 px tall. Screenshots below |
| Gallery interactions | Passed in the browser: empty Check shows "Enter a name."; a filled Check shows "Example accepted."; the flame becomes pressed; Reload shows "Reload requested. Not built yet." Projects shows "Not built yet." |
| Shell and gallery screenshots | `frontend/evidence/f2/shell-1920x1080.png`, `shell-1366x768.png`, `gallery-1920x1080.png`, `gallery-1366x768.png`. Full gallery, including loading, empty, error, and conflict: `gallery-1920-full.png`, `gallery-1366-full.png` |
| On hold chip and flame | On hold uses neutral gray `#E5E7EB` with `#374151` text, distinct from the page surface. The flame stays in the 36 px control, gray when off and `#C2410C` when on, with the accessible name "Urgent" and `aria-pressed`. |

The blueprint PNGs are in `docs/beta-blueprint/references/`. The shell was compared with the approved later screens (`05`, `06`, `08`, `13`, `14`, `15`). Navigation follows that written top-nav list, with a 36 px control height. The wordmark is text because no original logo file is in the workspace (Q-31); the generated mark in those images is not a source asset.

F0 (specification baseline) remains a draft under review. The F1 task corrected the documents (revision 2.1) and authorized F1 only; it did not approve the other proposals or answer open questions.

## F1 acceptance checks

| Check | Result |
|---|---|
| Backend builds (warnings as errors) | Passed — 0 warnings, 0 errors (`dotnet build --no-incremental`) |
| Locked-mode NuGet restore | Passed |
| Frontend type-check, lint (0 warnings allowed), production build | Passed |
| Liveness healthy without a database | Passed — integration test and live Kestrel run (`200 {"status":"Healthy"}`) |
| Readiness unhealthy when the database is unreachable, without leaking connection details | Passed — integration test and live run (`503`, fixed message; log contains exception type only) |
| Startup refuses missing or wrong connection setting without echoing it | Passed — unit tests, integration tests, live run in Development without secrets |
| Test-database guard (Testing environment, separate setting, exact name, not the development database) | Passed — 16 guard test cases |
| Architecture dependency rules | Passed — 10 tests; demonstrated failing with a temporary forbidden `Npgsql` reference in Application, then reverted (diff against staged state empty) |
| Standard error shape (404, 500 without exception detail, 400 validation) | Passed — integration tests and live 404 |
| **Readiness healthy against the beta database** | **Passed.** Earlier on 10 October 2026, `dotnet test Lithograph.slnx` passed with the test-target guard enabled: UnitTests 25, IntegrationTests 24, 0 skipped. Named rerun of `TestDatabaseGuardTests` and `DatabaseReadinessTests`: 17 passed, 0 skipped. Tests were not repeated after that. Live API (`dotnet run --launch-profile http`, Development, user-secrets `lithograph-beta-api`, no `ConnectionStrings__Lithograph` override): `/health/live` 200 `{"status":"Healthy","checks":[]}`; `/health/ready` 200 `{"status":"Healthy","checks":[{"name":"database","status":"Healthy","description":"Database reachable."}]}`. |
| Fresh clone builds | Passed — clone of commit `9deb80d` into a temporary folder: locked restore, build (0 warnings), tests (25 / 23 + 1 skipped), `npm ci`, type-check, lint, build |

F1 totals on 10 October 2026, before F3a: UnitTests 25 passed, 0 skipped; IntegrationTests 24 passed, 0 skipped. Named guard and readiness rerun: 17 passed, 0 skipped. The latest backend run is the W2 table above.

## What exists

| Item | State |
|---|---|
| Git repository on `main` | Initialized in F1; no remote |
| `backend/` | Solution with Api, Application, Domain, Infrastructure, UnitTests, IntegrationTests. F1 health and error handling remain. F3a adds the command runner, tracked-write validation, advisory-lock helper, Access authentication API, and EF Core persistence. F4 adds user and role administration, permission policies, field projection, and access-change history. F5 adds `people.employees` and the employee API. F6 adds `files.stored_files`, image validation, and the authorized file API. F7 adds `company.profile`, the company settings API, and the company file-owner policy. P1 adds `partners.companies`, `partners.contacts`, the partner API, and `platform.idempotency_records`. P2 adds quick client creation on those tables. W1 adds the `work` schema and the order, project, order-type, team, activity, and reference-number API. Partner and work creation share the seven-day idempotency lifetime |
| `frontend/` | Vite + React + TypeScript + MUI. Theme, top navigation, shared components, development-only component gallery, Vitest component tests. F3b adds setup, login, password change, logout, and session restore. F4 replaces the Settings placeholder with Users & permissions. F5 adds the Employees tab and uses a linked employee's initials in the shell. F6 changes the Employees introduction sentence only. F7 adds Settings → Company and applies the saved colors and logo in the signed-in shell. P1 replaces the Business partners placeholder with Companies and Contacts. P2 adds the development-only New client dialog on the component gallery. W2 replaces the Orders placeholder with the gallery and list dashboard. W9 replaces the Projects placeholder with the list, creation workspace, and project details |
| Lockfiles | `backend/**/packages.lock.json`, `frontend/package-lock.json` |
| `docs/spec/` | The decision register is revision 2.5 (11 October 2026). It records A-PRJ-05 and A-PRJ-06 and marks Q-03 resolved. Q-10 and Q-11 stay open. `02` records that F3a implemented the runner, validation, lock helper, and Access tables; the proposal is not otherwise approved. F6 records A-FIL-01…05 and leaves attachment order with the owning module. The register also records A-GEN-13, A-CMP-07, A-PRJ-04, and A-NUM-01…02. P1 stores no partner display number. P-27 stays a proposal |
| Beta databases | `lithograph_beta_dev` and `lithograph_beta_test` exist. Connection strings are in user secrets, not in the repository. The development recount on 11 October 2026 lists 12 applied migrations, latest `20261011172655_AddProjectFolderLinks`. That database still has the existing director, one session, 0 employees, 0 stored files, 0 companies, 0 contacts, 0 idempotency records, 0 work rows, 31 permissions, the system Director role with those 31 assignments, six catalog-sync history rows, and one company profile at the defaults with no logo. `lithograph_beta_test` was cleared back to setup required and zero users by `FreshDatabase_ReportsSetupRequired_AndHasNoUsers` after the W9 work tests |
| Image files | Development directory `D:\LithographBetaFiles\dev`, outside the repository and the web root. It is empty. Test uploads use a separate temporary directory |

Pinned versions: .NET SDK 10.0.401; EF Core 10.0.12 (`Microsoft.EntityFrameworkCore`, Abstractions, Relational, Design); Npgsql 10.0.3; Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3; SkiaSharp 4.153.1 (MIT; the embedded Skia engine is BSD); local tool `dotnet-ef` 10.0.12; Microsoft.AspNetCore.Mvc.Testing 10.0.12; Microsoft.NET.Test.Sdk 18.10.1; xunit.v3 3.2.2; xunit.runner.visualstudio 3.1.5; react / react-dom 19.3.0; react-router 8.4.0; @mui/material 9.5.0; @emotion/react 11.14.0; @emotion/styled 11.14.1; vite 8.3.4; @vitejs/plugin-react 6.1.2; typescript 6.0.3; eslint 10.12.0; @eslint/js 10.0.1; typescript-eslint 8.71.1; eslint-plugin-react-hooks 7.1.1; eslint-plugin-react-refresh 0.5.7; globals 17.13.0; @types/react / @types/react-dom 19.3.0; @types/node 24.19.1; vitest 5.0.3; jsdom 30.1.2; @testing-library/react 16.3.3; @testing-library/jest-dom 7.0.1; @testing-library/user-event 14.6.7.

## What does not exist

- Salary, advances, payroll, and order assignments. Employee photos were not started. W5 adds ordered image attachments for orders and projects.
- Cloud storage, deduplication, image editing, and arbitrary documents. There is no permanent upload screen. The company logo uses the existing file API.
- Business tables beyond `people.employees`, `files.stored_files`, `company.profile`, `partners.companies`, `partners.contacts`, and the `work` tables (`order_types`, `projects`, `orders`, `team_assignments`, `activity`, `reference_counters`, `folder_links`, `image_attachments`, `checklist_items`, `checklist_assignments`). `platform.idempotency_records` is used by partner creation and by order and project creation. No partner, order, or project rows are seeded. There is no financial posting key, no row lock, and no per-module database role. The coordination workflows are the company-settings save, the order details save, and project creation. From W5 the order save commits image order with file lifecycle changes. From W6 the same order save also replaces the checklist tree. From W9, `CreateProjectWorkflow` commits the project, team, folder references, and image attachments together. A project folder link uses nullable `project_id` with exactly one owner.
- W9 adds the projects list, creation workspace, and full project details. Pricing, payments, calculators, reports, Explorer integration, and partner history were not added. Later screens were not simplified into stand-ins. W8's normal-mouse drag check is still pending.
- Playwright. Component tests use Vitest and Testing Library.

## Prerelease

`D:\Lithograph ERP` was only read (package versions, and the prerelease session patterns reused by F3a). Nothing was built, run, migrated, or modified there.

## Blocking items

- **PR-01** is done. F1, F2, F3, F4, F5, F6, F7, P1, P2, W1, and W2 have no remaining acceptance blocker from this slice.
- W9 is done. **P3 — Partner details and history** is the next slice and was not started. Its prerequisites are W1 and W9. W10 still waits on Q-23. Q-03 is resolved (A-PRJ-05, A-PRJ-06). Q-08 drag targets are resolved (A-ORD-20, A-ORD-21). Q-35 is resolved. Q-09, Q-13, Q-27, and Q-28 are resolved (A-CMP-07, A-PRJ-04, A-GEN-13, A-NUM-01…02). No partner display number is stored. P-27 stays a proposal; the seven-day expiry covers partner creation and work creation, and it is not a default for financial postings. Q-22 is resolved (A-FIL-01…05). P-07 stays a proposal: employee rows are not inserted by migrations. Q-10 stays open: a cancelled child blocks project finish, and cancelling a child of a finished project is rejected. Q-11 stays open: orders are not reassigned between projects.
- P-05, P-06, and P-24…P-26 remain proposals. F3a documented its working choices above and did not mark them approved. P-11 remains a proposal; F4 records Access changes only. P-14 is still a proposal. W1 rejects every client and standalone/project change rather than only those with financial history.
- Open business questions are listed in `docs/spec/03_DECISION_REGISTER.md` §C. Q-22, Q-09, Q-13, Q-27, Q-28, Q-02, Q-03, Q-08, and Q-35 are resolved. Q-10 and Q-11 stay open.

## Known limitations

- Allow-listed bulk writes, including the session activity update, bypass tracked-write validation. The session touch stays outside the command runner. Its SQL predicate cannot revive a revoked or expired session or overwrite other session fields.
- The permission catalog is the nine §10.1 view and action codes, `reports.export`, the two Access administration codes, the five People employee codes, `files.upload`, `company.view_settings`, `company.edit_settings`, the four Partners codes, and the seven Work codes `work.view_work`, `work.create_work`, `work.edit_work`, `work.finish_work`, `work.reopen_work`, `work.cancel_work`, and `work.manage_order_types`. The five People codes, the two administration codes, `files.upload`, the two company settings codes, the four partner codes, and the seven work codes are enforced. `sales.view_selling_price` and `calculation.use` stay unenforced and say they are awaiting their screens. The other unenforced codes still say "Not used by a screen yet." Synchronization does not remove retired codes. When it newly links permissions to the Director role, it appends one history row and does not change users or sessions.
- Lock ordering is enforced by throwing only in Development and Testing. There are no row locks. Deadlocks can still happen; those requests get `CONFLICT_RETRY`. A lock timeout while an idempotency claim waits is `IDEMPOTENCY_IN_PROGRESS`.
- New API endpoints are authenticated unless they opt out. Health, setup, login, logout, and CSRF bootstrap are the anonymous exceptions. Administration endpoints also require `access.administer_users`, `access.administer_roles`, or either of those for the shared lists. The shell distinguishes 403 from session loss. The field-projection helper is not yet used by a business screen.
- Local Development and Testing may use HTTP cookies. Production cookies are always Secure. Nothing here detects a reverse proxy.
- The signed-in avatar uses the linked employee's initials and color when that link exists, and the username initials otherwise. There is no photo upload. Employee name, initials, and the login link do not grant permissions. There is no per-user permission exception and no row scope (Q-30).
- Login limiting is per remote address, not per username. Session rows are kept after expiry. Successful password rehash does not rewrite the stored hash.
- Starting the API with `Access:SynchronizeOnStartup` true writes the Director role and permission catalog into that database. It still does not create the director user. On a database that already has that user, startup does not change the password hash or session token hashes.
- Screenshot references were reviewed visually. The 21 PNGs are in `docs/beta-blueprint/references/`. The final full Orders dashboard and New order layouts are not among them (Q-02).
- Hiding a money amount in the shared display is not authorization. The backend must omit values the caller cannot see.
- File bytes and `files.stored_files` are not one transaction. Database-tracked deletion is retryable: a filesystem delete that fails leaves the row `deletion_pending`, and a later cleanup tries again. A crash after the file is renamed and before the row is inserted leaves a file with no metadata. Pending-row cleanup does not find those files. They need an explicit reconciliation procedure, and that procedure was not added in P1. Expired temporary rows, retained rows, and deletion-pending rows are removed only when an upload starts, at most 100 per call, not on a schedule. The company owner policy is registered. Work is not, so that owner type is rejected. Detach keeps the bytes as `retained` and does not restore uploader access. No restore of the database and `D:\LithographBetaFiles\dev` has been drilled.
- Idempotent commands are partner creation, quick client creation, and order and project creation. Those records use the seven-day `other` expiry. That lifetime is not a default for financial postings, whose duplicate protection must remain durable. Financial idempotency was not built. There is no background expiry. A retried work key can allocate a new reference number after seven days; a committed number is never reused. Nothing here is production-ready.

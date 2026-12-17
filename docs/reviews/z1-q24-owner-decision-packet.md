# Z1 / Q-24 — owner decision packet

**Subsequent single-PC direction:** [A-DEP-71…74](../spec/03_DECISION_REGISTER.md#a-dep--local-backup-and-recovery) supersede the historical “not yet identified” operator/approver and open policy targets below. See [software and unverified prerequisites](local-recovery.md). Independent verification and absence cover are still missing. The AMD comparison has synthetic software checks, not a physical exercise.

**Planning scope and ownership model selected.** The original packet was based on GitHub `main` at `c25bfbe6d13dc974f59ae0f2d0799bc19b5dc0ff`. [Q-24](../spec/03_DECISION_REGISTER.md) remains open. These selections do not assign people, grant access or authorize execution.

## Evidence boundary

- **Repository fact:** The [office rehearsal](office-rehearsal.md) records an earlier build, not verification of `c25bfbe`. On one Windows host, a synthetic order and PNG were backed up and restored as a database/files pair; the restored order was reopened after a fresh sign-in and the downloaded file's SHA-256 matched the source. That fixture had no saved price or payment. A separate later synthetic order exercised four independent Chrome profiles, a stale edit, purchase, payment, customer receipt and completion on the same host. That second order was not the restored fixture.
- **Not demonstrated:** recovery of financial data with its associated files, or a paired restore on the current build. The record does not establish a recovery time, acceptable data loss, backup schedule, or recovery from loss of the host. Neither four physical workstations nor access from a second PC was tested. The recorded HTTPS listener was loopback-only with a locally trusted `localhost` certificate; office LAN naming, certificate trust and restricted network access remain unconfigured and unverified. No office hardware or browser support matrix has been established.
- **Repository fact:** The [current status](../../IMPLEMENTATION_STATUS.md) records the fixed R2 report as accepted for **synthetic testing only**. Its routes are exact-Testing-only and its UI is build-time opt-in; the default build has a Reports placeholder. It is not an office-ready report merely because the synthetic pilot was accepted. Broader Q-16 remains open and P-16 proposed.
- **Repository fact:** [Z1](../spec/04_IMPLEMENTATION_PLAN.md) requires all owner-selected pilot slices and an answer to Q-24; its scope includes clean and populated beta database migrations, paired database and file recovery, full browser scenarios A–J including concurrent edit J, a real-user pilot, and written limitations. Each scenario requires a recorded pass and restore must reproduce data and files. This packet does not execute or waive any of these.

## 1. Scope disposition — Option A: work tracking only

**Owner selection:** Aram selected Option A, work tracking only, as the first Z1 **planning** scope. The intended staff workflow is to select or create a customer, create a standalone order, attach an artwork image, find the order, update its status, and mark the work finished.

**Owner clarification — order search:** Search should cover the full authorized order history, including active and finished orders, not just the current page or recent orders. The expected order count is **not yet known**. This is a scope expectation, not evidence that the current build was tested against office data; it does not define retention, broaden access, introduce global ERP search or set a benchmark.

| Mapping | Role in this planning scope |
| --- | --- |
| P1, P2 | Customer selection or creation, including quick creation when needed. |
| W1 | Standalone order and work-state foundation, including finish work. |
| W2 | Find the order on the orders dashboard. |
| W4 | Order details, status update and work-completion action. |
| W5 | Attach the artwork image. |
| W7 | Create the standalone order with its selected or newly created customer. |
| W6 | Checklist dependency of W7, not an additional required staff demonstration. |
| F1–F6 | Supporting foundation dependencies, including application, UI, access and file storage; not a requirement for staff to demonstrate every feature in these slices. |

This exercise excludes S1 agreed pricing, M4 receipts and allocations, project pricing, purchasing and reports. **Work finished does not mean customer paid.** The separately proposed synthetic AMD recovery check below is outside this work-tracking exercise and remains unrun; it is not part of the selected scope.

**Boundary:** Implemented or synthetically exercised does not mean approved for office use. This selection does not answer Q-24, waive Z1's full A–J gate, or authorize a rehearsal, real users or operational use. If the selected scope cannot support a required scenario, resolve that conflict explicitly rather than silently omitting it. The [implementation status](../../IMPLEMENTATION_STATUS.md) and [plan](../spec/04_IMPLEMENTATION_PLAN.md) retain the inventory and dependencies.

**Subsequent decision:** For the approved temporary enforcement boundary see [A-DEP-64…66](../spec/03_DECISION_REGISTER.md#a-dep--temporary-option-a-enforcement-z1-d7). This does not authorize operational use.

## 2. Deployment and recovery ownership

**Z1-D0 approved planning direction:** See authoritative [A-DEP-01…04](../spec/03_DECISION_REGISTER.md#a-dep--lithograph-office-deployment-planning-z1-d0). This is an architecture direction, not approval of equipment or evidence of a working office deployment. [A-DEP-05…10](../spec/03_DECISION_REGISTER.md#a-dep--office-isolation-and-pairing-z1-d1) record the subsequent safeguards. D1a has landed and D1b is limited to synthetic pairing and read-only validation. Office startup remains disabled; persistent sources and later work require separate approval.

**Repository fact:** The one-host rehearsal used fixed source/restore pairs and a stopped source for its backup; it is not an office deployment design or an approved backup policy. The architecture describes separate application, database, file storage and backups per installation. The prior record does not establish current-build compatibility, an off-host copy, access from the LAN, or a disaster-recovery commitment.

**Recommendation:** Assign accountable primary and backup coverage by role or named person only when Aram chooses them. Treat the database and files as one recoverable point, protect and retain copies separately from the source host, and restore to an isolated target before verification. Define how writes are quiesced or otherwise made consistent, how failures are reported, and how secrets and access are controlled. Do not expose PostgreSQL to office clients as a shortcut.

**Owner selection for planning only:** A primary operator performs the restore; a separate verifier checks the recovered work. No person or access grant is implied by the role descriptions.

| Role | Responsibility | Person or coverage |
| --- | --- | --- |
| Primary operator | Deploy, monitor paired database and artwork-file backups, and perform an isolated restore only after authorization. | not yet identified |
| Restore approver | Authorize the isolated restore. Operator status alone does not confer approval authority. | not yet identified |
| Independent verifier | Someone other than the person who performed the restore signs in, checks the expected order, customer and work status, and compares the downloaded artwork's hash with the recorded original. | not yet identified |
| Absence cover | Identify qualified coverage for each role without assuming another role inherits its authority. | not yet identified |

**Approved planning prerequisite — not yet met:** Before an Option A recovery rehearsal may be proposed for execution, the plan must identify the operator, restore approver and independent verifier, and document absence cover. The verifier must be different from the person performing the restore. All four staffing entries above remain not yet identified. This approval assigns nobody, grants no access and does not turn the recovery estimates into targets. Meeting the prerequisite would not itself authorize a rehearsal; Q-24 remains open and Z1's wider requirements remain unchanged.

**Still open:** Staffing and the deployment and recovery policy. Specify:

1. Who deploys and maintains the application, host, updates, LAN name, trusted HTTPS certificate and access controls; who can authorize changes and who covers absence.
2. Who creates and monitors paired database/file backups; where protected copies are stored, retention, frequency, consistency method, and the maximum acceptable data loss (RPO).
3. Who fills the restore and verification roles above, where recovery can occur, the maximum acceptable recovery time (RTO), how often a restore is rehearsed, and who receives failures. If independent coverage is unavailable, record the gap rather than treating a self-check as independent verification.

No hardware, personnel, frequency, RPO or RTO is assumed by this packet. The chosen method must be validated against the current build and actual office environment before any operational commitment.

**Owner-reported planning input on lost work:** After a busy-period failure, Aram estimates staff could reasonably re-enter **10–30 minutes** of recent order and artwork changes. This is not a measured result, an approved maximum data-loss target (RPO), a backup interval, or an acceptable downtime or recovery-time target (RTO). Option A remains unchanged and Q-24 open.

**Owner-reported planning input on downtime:** During a busy period, assuming no work is lost, Aram estimates the office could keep working for **about two days** without access to orders or artwork before jobs would have to wait. This is distinct from the 10–30 minutes of work staff could re-enter. Neither estimate is measured restore performance, an approved recovery target or a backup schedule; “about two days” is not specified as business or calendar days.

**Owner-identified backup candidate:** Aram identified a disconnected external SSD as a candidate for storing a paired backup of the order database and artwork files if the ERP computer fails. Separate from the ERP computer does not mean off-site: its location, custodian, encryption and capacity are not established. Whether it already contains a backup or recovery has been verified is unknown. This candidate does not establish a backup schedule, retention policy or recovery target; Option A remains unchanged and Q-24 open.

**Owner-selected recovery planning scenario:** Plan for failure of the ERP computer while the office remains accessible. Recovery when the office itself is inaccessible is outside this planning scope; that risk has not been tested or resolved. This choice neither establishes the SSD's location nor approves or prohibits off-site storage, and does not establish that a usable backup exists.

**Owner-reported replacement host candidate:** Aram says another office PC is available as a candidate replacement host for this scenario. It is distinct from the disconnected external SSD, which is a candidate for storing the paired database and artwork backup. The PC is not described as a dedicated standby; its configuration and compatibility are not established, and recovery has not been tested. This statement does not authorize inspecting the PC, installing software, connecting the SSD, copying data or running a restore. Option A remains unchanged and Q-24 open.

**Minimum Option A business check — selected for planning; not run:** In a future separately authorized recovery rehearsal, someone other than the restore operator uses a fresh signed-in session after restore to find one known standalone order by number and compare its customer and work status with the pre-backup record. The verifier downloads its associated artwork and compares its SHA-256 hash with the original recorded before backup. Both order details and file hash must match; a visible preview alone is insufficient. No person is assigned. The earlier one-host rehearsal did not execute this check on the candidate replacement PC; this selection does not establish a usable backup, waive Z1's wider gates or close Q-24.

### Proposed synthetic AMD recovery check — **not run**

Subject to separate authorization and a safely isolated beta environment, create a synthetic order with a file, a 150,000 AMD customer receipt allocated in full, and a 100,000 AMD purchase allocated to the order with 60,000 AMD paid and 40,000 AMD outstanding. Record the displayed amounts, account movement/balance, order identifier and original file SHA-256 before a consistent paired backup. Restore database and files together to an isolated target; use a fresh authorized session to compare the order, receipt and allocation, purchase payable/payment/remaining and actual cost, account movement/balance, and authenticated file download hash with the recorded source. Confirm source remains unchanged and record discrepancies and elapsed restore/verification time. The check is synthetic, does not establish an RPO/RTO, and **has not been run**. It does not replace Z1's complete recovery exercise.

## 3. Supported office browsers and windows

**Repository fact:** P-17 proposes 1920×1080 and 1366×768 verification viewports until Q-24 is decided; it is not an approved office support matrix. The rehearsal used Chrome profiles on one host, not the office workstation fleet. Viewport dimensions are not necessarily screen resolution.

**Owner-described planning setup:** For Option A, Chrome is expected to be the primary browser. Staff maximize Chrome on 16:9 monitors; on ultrawide monitors they keep its outer window at 16:9 rather than using the full width. Plan one normal working-window condition. Use 1920×1080 as the usual reference, not a guaranteed CSS viewport or a minimum supported resolution. This does not imply Chrome-only support or add a half-screen condition.

**Evidence and decision needed:** This setup is the owner's description, not a tested office configuration. Actual CSS viewport, zoom, display scaling and Chrome version remain to be verified in a separately authorized check; no workstation inspection or browser check is authorized here. Supported browser families, version/update policy and minimum supported viewport or window dimensions remain undecided. P-17's two sizes remain proposed; this planning choice does not approve them or answer Q-24.

## 4. Measurable performance targets

**Repository fact:** The one-host rehearsal shows functional outcomes, not a benchmark or approved latency, throughput or concurrency threshold. The actual office hardware, network and dataset are unknown; the workload estimate below has not been measured.

**Owner-described workload context:** Aram estimates 4–5 concurrent staff in a busy period, superseding the earlier conversational estimate of 3–4. Staff usually work on different orders; same-order collaboration is rare and involves at most two people. For example, one person might enter a new order, another attach artwork, and a third update a different order's status. A fourth might run reports and a fifth might use a price calculator. These are examples, not fixed staffing; reports and the calculator are office workload context outside Option A. No particular report, calculator implementation or application is assumed.

This is an estimate, not measured capacity, a load-test requirement or a response-time target. It does not expand the selected pilot scope or answer Q-24.

**Owner priority:** Aram considers waiting for artwork to attach the most disruptive of the Option A delays discussed during a busy period, and prioritizes it for future measurement. This is not a claim that slowness has been observed.

**Owner-described artwork paths:** Staff either paste a cropped screenshot from the clipboard into the order's artwork preview box, or save the cropped screenshot to a drive and select it for upload into that box. Aram estimates the image is **typically well under 2 MB**; this is not a measured size, upload limit, file-format requirement or benchmark.

**Proposed measurement boundaries:** Start at paste for the clipboard path, or at confirmed file selection for the upload path. For both, stop when the order shows the artwork as successfully attached, not merely when a local preview appears. Exclude time spent cropping or saving the source image. Neither boundary nor any response-time target has been approved or measured; this does not authorize a benchmark or assume network conditions.

**Acceptable wait:** Not yet known for a typical artwork attachment by either clipboard paste or saved-file upload. The priority above does not imply staff have observed a delay; no threshold is set. Option A remains unchanged and Q-24 open.

**Recommendation:** Define targets before measurement for the selected workflows using an agreed representative dataset and office hardware/network. Measure browser-perceived elapsed time from action to usable result, distinguish cold and warm operations, and record sample count, concurrency, percentile and failures. Include at least sign-in, order list/search, opening and saving an order, selected financial commands, file upload/download and any selected report. Measure backup and restore separately from interactive performance; do not confuse their targets with RPO/RTO.

**Decision needed:** For each selected operation, set dataset size and file sizes, simultaneous active users and workload mix, acceptable response-time percentile and limit, error/timeout rate and observation period. Set backup duration and restore/verification time limits alongside the recovery policy above, plus who measures and accepts results. No numeric thresholds or office capacity are approved here.

## Next checkpoint

The ownership model is selected; staffing, absence cover and policy targets remain open. Q-24 answers require approval and authoritative recording. Assess selected prerequisites and request separate authorization for any implementation, current-build validation, configuration, rehearsal or real-user pilot. This packet does not close Q-24 or broader Q-16, approve P-16, start R3, complete Z1 or authorize operational use.

# Z1 / Q-24 — owner decision packet

**For Aram's decision; not an approval or readiness report.** Based on GitHub `main` at `c25bfbe6d13dc974f59ae0f2d0799bc19b5dc0ff`. [Q-24](../spec/03_DECISION_REGISTER.md) remains open. Recommendations below are not rules, assignments, commitments or authorization to execute anything.

## Evidence boundary

- **Repository fact:** The [office rehearsal](office-rehearsal.md) records an earlier build, not verification of `c25bfbe`. On one Windows host, a synthetic order and PNG were backed up and restored as a database/files pair; the restored order was reopened after a fresh sign-in and the downloaded file's SHA-256 matched the source. That fixture had no saved price or payment. A separate later synthetic order exercised four independent Chrome profiles, a stale edit, purchase, payment, customer receipt and completion on the same host. That second order was not the restored fixture.
- **Not demonstrated:** recovery of financial data with its associated files, or a paired restore on the current build. The record does not establish a recovery time, acceptable data loss, backup schedule, or recovery from loss of the host. Neither four physical workstations nor access from a second PC was tested. The recorded HTTPS listener was loopback-only with a locally trusted `localhost` certificate; office LAN naming, certificate trust and restricted network access remain unconfigured and unverified. No office hardware or browser support matrix has been established.
- **Repository fact:** The [current status](../../IMPLEMENTATION_STATUS.md) records the fixed R2 report as accepted for **synthetic testing only**. Its routes are exact-Testing-only and its UI is build-time opt-in; the default build has a Reports placeholder. It is not an office-ready report merely because the synthetic pilot was accepted. Broader Q-16 remains open and P-16 proposed.
- **Repository fact:** [Z1](../spec/04_IMPLEMENTATION_PLAN.md) requires all owner-selected pilot slices and an answer to Q-24; its scope includes clean and populated beta database migrations, paired database and file recovery, full browser scenarios A–J including concurrent edit J, a real-user pilot, and written limitations. Each scenario requires a recorded pass and restore must reproduce data and files. This packet does not execute or waive any of these.

## 1. Select the office pilot scope

**Repository fact:** Implemented or synthetically exercised does not mean selected or approved for office use. The [implementation status](../../IMPLEMENTATION_STATUS.md) is the inventory of current slices and limitations; the [plan](../spec/04_IMPLEMENTATION_PLAN.md) supplies their dependencies and Z1's A–J gate.

**Recommendation:** Select the smallest coherent end-to-end workflow and its dependencies, then explicitly include or exclude the following groups rather than treating every synthetic checkpoint as an office pilot:

| Slice group for Aram to select | Scope question |
| --- | --- |
| Foundation and work: F1–F7, P1–P3, W1–W9; optional W10 | Which setup, partner, order, project, file and checklist workflows are actually needed? Is the optional folder helper excluded? |
| Pricing and calculation: S1–S2, C1–C7 | Manual order and/or project prices? Which calculator capabilities and prerequisites, if any? |
| Purchasing and actual costs: B1–B2 | Purchase entry, allocation and cost visibility needed? |
| Money: M1–M10, including the separately bounded M5–M8 checkpoints | Which account, transfer, receipt, supplier, cancellation/refund, employee expense, salary, balance-check and other-money workflows are needed? Identify exact checkpoints, corrections and known gaps, not just a stage name. |
| Reports: R1–R2 fixed synthetic report; R3 | Exclude the Testing-only fixed report from office use unless a separately authorized path makes it available and validates it. Do not infer general reports, export or R3 from R2 acceptance. |

**Decision needed:** Name the included slice IDs/checkpoints, their necessary dependencies and explicit exclusions; identify any missing workflow or unresolved decision before proposing implementation. Also identify who will supply the pilot's real-user participants later, without assigning anyone here. Selection does not change Z1's full A–J requirement; if the selected scope cannot support a scenario, resolve that conflict explicitly rather than silently omitting it.

## 2. Deployment and recovery ownership

**Repository fact:** The one-host rehearsal used fixed source/restore pairs and a stopped source for its backup; it is not an office deployment design or an approved backup policy. The architecture describes separate application, database, file storage and backups per installation. The prior record does not establish current-build compatibility, an off-host copy, access from the LAN, or a disaster-recovery commitment.

**Recommendation:** Assign accountable primary and backup coverage by role or named person only when Aram chooses them. Treat the database and files as one recoverable point, protect and retain copies separately from the source host, and restore to an isolated target before verification. Define how writes are quiesced or otherwise made consistent, how failures are reported, and how secrets and access are controlled. Do not expose PostgreSQL to office clients as a shortcut.

**Decision needed:** In one ownership and policy choice, specify:

1. Who deploys and maintains the application, host, updates, LAN name, trusted HTTPS certificate and access controls; who can authorize changes and who covers absence.
2. Who creates and monitors paired database/file backups; where protected copies are stored, retention, frequency, consistency method, and the maximum acceptable data loss (RPO).
3. Who can authorize and perform an isolated restore, who independently verifies data and files, where recovery can occur, the maximum acceptable recovery time (RTO), how often a restore is rehearsed, and who receives failures. State whether independent verification is feasible or choose an alternative control.

No hardware, personnel, frequency, RPO or RTO is assumed by this packet. The chosen method must be validated against the current build and actual office environment before any operational commitment.

### Proposed synthetic AMD recovery check — **not run**

Subject to separate authorization and a safely isolated beta environment, create a synthetic order with a file, a 150,000 AMD customer receipt allocated in full, and a 100,000 AMD purchase allocated to the order with 60,000 AMD paid and 40,000 AMD outstanding. Record the displayed amounts, account movement/balance, order identifier and original file SHA-256 before a consistent paired backup. Restore database and files together to an isolated target; use a fresh authorized session to compare the order, receipt and allocation, purchase payable/payment/remaining and actual cost, account movement/balance, and authenticated file download hash with the recorded source. Confirm source remains unchanged and record discrepancies and elapsed restore/verification time. The check is synthetic, does not establish an RPO/RTO, and **has not been run**. It does not replace Z1's complete recovery exercise.

## 3. Supported office browsers and windows

**Repository fact:** P-17 proposes 1920×1080 and 1366×768 verification viewports until Q-24 is decided; it is not an approved office support matrix. The rehearsal used Chrome profiles on one host, not the office workstation fleet. Viewport dimensions are not necessarily screen resolution.

**Recommendation:** Start with a deliberately narrow set of currently supported desktop browser versions and explicitly test the selected workflows at both P-17 viewport sizes, including the smallest usable window and normal display scaling on actual office workstations. Record browser/version, OS, scaling and viewport, not just monitor resolution. Expand only if office needs justify verification.

**Decision needed:** Name supported browser families and version/update policy, minimum supported viewport/window dimensions and scaling expectations, and any larger reference viewport. Identify the actual office workstation configurations to verify and who accepts exceptions. No browser or size is approved by this recommendation.

## 4. Measurable performance targets

**Repository fact:** The one-host rehearsal shows functional outcomes, not a benchmark or approved latency, throughput or concurrency threshold. The actual office hardware, network, dataset and concurrent workload are unknown.

**Recommendation:** Define targets before measurement for the selected workflows using an agreed representative dataset and office hardware/network. Measure browser-perceived elapsed time from action to usable result, distinguish cold and warm operations, and record sample count, concurrency, percentile and failures. Include at least sign-in, order list/search, opening and saving an order, selected financial commands, file upload/download and any selected report. Measure backup and restore separately from interactive performance; do not confuse their targets with RPO/RTO.

**Decision needed:** For each selected operation, set dataset size and file sizes, simultaneous active users and workload mix, acceptable response-time percentile and limit, error/timeout rate and observation period. Set backup duration and restore/verification time limits alongside the recovery policy above, plus who measures and accepts results. No numeric thresholds or office capacity are approved here.

## Next checkpoint

Aram's selections and Q-24 answers need to be recorded in the authoritative decision register only after approval. Then assess selected prerequisites and request separate authorization for any implementation, current-build validation, configuration, rehearsal or real-user pilot. This packet does not close Q-24 or broader Q-16, approve P-16, start R3, complete Z1 or authorize operational use.

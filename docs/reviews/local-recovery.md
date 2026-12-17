# Z1 — single-PC recovery software, review only

[A-FIL-05, A-DEP-71…74](../spec/03_DECISION_REGISTER.md#a-dep--local-backup-and-recovery)
govern. This is **not** authorization to prepare resources or run the commands. No physical
evidence yet. [Local operation](local-operation.md) and [maintenance](office-maintenance.md)
remain prerequisites. Do not use the synthetic rehearsal script, its paths, logins or databases.

## What a point means

`Backup` uses the existing command runner's repeatable-read transaction. It exports that
PostgreSQL snapshot for `pg_dump`, inventories **all** stored-file rows (not just attached
order images), and hashes business rows in the same snapshot. It does not pause the service.
The Files writer promotes a new generated name before committing metadata, never edits those
bytes in place, and records their size and SHA-256. A later upload is outside the snapshot.
A concurrent removal must leave the exact referenced bytes obtainable from the vault or
source, or the point fails. Uncommitted partial uploads and orphan files aren't business data.
Never introduce in-place edits or reuse storage names without revisiting this contract.

Each vault is self-contained. New objects are flushed and reread; unchanged images reuse
content by SHA-256, not timestamp or links into live data. Every referenced object is
rehash-checked before publishing, including reused objects. The custom dump is also rendered
fully by `pg_restore` to the null device, not just listed. The last rename publishes
`<sha256>.point` with the snapshot time, installation UUID, source cluster, latest completed
receipt (protected plan digest, migration, release pin), D2 manifest including source/version,
dump and record digests and image inventory. The UUID also reconstructs the protected
marker and database comment, which a plain database load would not. No usable machine
configuration, private keys, approvals or passwords are copied. The database **does**
contain protected business data and account hashes. Session rows are deliberately excluded.
Checksums detect corruption, not hostile administrators or substitution of both data and
checksums. Keep independent protected records of each accepted digest, identity, release
and plan; keep matching independently verified release media and tools available offline.
An archive read-back is not a restore test.

## Unverified prerequisites and decisions before physical work

* Approve working days/hours, time zone and clock discipline, independent verifier,
  absence cover, access, notification recipients, review cadence and replacement computer.
  Check supported Windows edition/security updates, capacity including temporary writes,
  quotas/reserve so backup cannot fill a live volume, power loss and actual restore times.
  The 1 TB estimate is not sizing evidence. Test full inventories at representative volume:
  data hashing sorts rows and scans stored objects even though image writes are incremental.
* Proposed narrow provider contract, **no grants or credentials supplied**: matching trusted
  PostgreSQL 18 server and clients under 64-bit Program Files `PostgreSQL\18\bin`.
  Review the dedicated `lithograph_beta_office_backup` login separately with the DBA.
  No memberships, inheritance, ownership, role settings, administration, write, create,
  TEMP or sequence usage. Only Office CONNECT, schema USAGE, SELECT on all application
  tables **and sequences**, and EXECUTE on `pg_control_system()` there. Verify functions,
  HBA, role defaults, absence of other connections/grants and effective privileges including
  after upgrades. The existing app login's sequence USAGE isn't sufficient. Never schedule
  the owner login. Check loopback VerifyFull, SCRAM and independent Npgsql and libpq
  trust (including operator profile root.crt); no inherited PG settings. Review child-process
  isolation: only the explicit utility child gets its password via process environment,
  never arguments, task definition, logs or password file. Protect process inspection,
  dumps and diagnostics. Stop if this contract cannot be approved.
* Pre-existing direct fixed NTFS `X:\LithographRecovery` equals `plan.Backup`; require
  a physically independent internal disk, not a folder, partition or drive letter on
  either live disk. Keep the directory separate from installation and all exclusions.
  Same folder name on a different, explicitly
  pinned USB SSD volume for external backup. Service may have ReadAttributes **only on
  the directory itself** for D1 resolution. Require trusted parents and private inherited
  ACLs (SYSTEM and Builtin Administrators only, including ownership and default owner of
  created files); prohibit shares, links and concurrent maintenance. Each vault must have
  its own pre-staged `vault.id`, exact ASCII `<installation UUID> <unique vault UUID>`
  without newline. Do not reuse a marker, change a pin on failure or swap mounted media
  during an operation.
* External writes require positive Windows storage and `Win32_EncryptableVolume` evidence:
  USB, fully encrypted, 100%, protection on. No encryption provisioning, auto-unlock,
  key handling or fallback. **Do not assume Windows 10 Home supports this evidence or
  setup.** Verify provider/edition, device reporting as fixed, approved encryption,
  recovery-key custody separate from both PC and SSD, independent unlock on replacement,
  safe removal and disconnected storage. If unsupported, stop for an owner decision;
  no plaintext workaround. Site loss remains outside the selected scenario.
* Separately stage admin/SYSTEM-only `recovery.json` beside (not in) `Control`. Strict
  JSON with `Installation` (canonical UUID), `PlanHash` (local plan SHA-256), `Internal`
  and `External` (each `{Root, Marker, Serial}`: exact absolute path, vault UUID and
  nonzero unsigned NTFS volume serial; `External` may be null for internal-only checks),
  `BackupDpapi` (separately protected machine-DPAPI ciphertext using D6a encoding),
  `ApprovedPoint` (null for ordinary operations). All these fields are required.
  Ordinary operations also require `DiskReview` and `Schedule` below; an isolated
  restore can read the old vault without the lost computer's hardware or schedule.
  No secret in Git.
  Bind the independently reviewed SHA-256 of this policy to the invocation; no discovery.

### Mandatory independent disk preflight

Before accepting a policy, someone other than the task operator must verify the actual
cluster, PostgreSQL data directory, WAL, tablespaces, artwork path and backup path against
physical storage. Confirm bare, directly attached disks, no shared backing, redirection,
virtualization, pools or spanning. The supported case requires **all** PostgreSQL storage
on one reviewed disk; artwork may share that disk. Record the inventory and approval
independently. Do not approve if mapping is uncertain. Re-review before any change.

Record `DiskReview` in the protected policy with the independent `ReviewerSid`, matching
`ClusterId`, exact direct `DatabaseDirectory` (uppercase drive, also in `plan.Exclusions`),
`AllDatabaseStorageOnReviewedDisk` true only after that check, and `DatabaseDisk`,
`ArtworkDisk`, `BackupDisk` as trimmed `MSFT_Disk.UniqueId` strings. This is a protected
administrator attestation, not a signature or database discovery. The software cannot
infer cluster placement from a connection string or detect an unreported DBA relocation.
It additionally requires an unambiguous live Windows partition-to-disk mapping, approved
IDs and supported bus (ATA, SAS, SATA or NVMe). The backup disk must differ in **both**
number and ID from each source. Unknown, changed or inconsistent evidence blocks vault
use, including publication and pruning. No drive-letter-only or manual bypass.

## Future task and operator contract

`Schedule` must specify the host's exact Windows `TimeZoneId`, `WorkingDays` as distinct
ISO weekday numbers (Monday 1 through Sunday 7), and `Open`, `Close`, `ExternalDue`
as local `HH:mm:ss` times. Require one same-day shift, opening before closing, and a
copy deadline at or after close with enough time for verification. No assumed hours,
holiday exceptions or automatic time-zone fallback. Approve the schedule and match
Scheduler triggers to it before use.

Use the independent D6 tools and invocation, adding `-RecoveryPolicy <policy-sha256>`.
The task action is absolute trusted 64-bit Windows PowerShell, `-NoProfile -NonInteractive
-File "<trusted>\office-maintenance.ps1" -Step Backup -Root <root> -Manifest <manifest>
-Source <commit> -Version <version> -RecoveryPolicy <digest>`. Require a clean protected
task under the elevated authorized operator SID, with controlled working directory,
no concurrent instances, first trigger at opening and repeat per A-DEP-71 through close.
Handle missed starts and verify history, last run result and next trigger. No task is registered
by this code. Keep installation maintenance and scheduling mutually exclusive.

* `Status` returns **0** only for current evidence, **2** for unhealthy backup status
  and **1** for a failed command or unsafe/unreadable prerequisites. Treat any nonzero
  result or missing run as needing investigation. Both internal and external successes
  under the current policy are required, including after policy replacement. Unconfigured
  external media is not healthy. A failed/interrupted attempt overrides earlier success;
  retention failures also surface, but absent retention history is not a missed capture.
  `Attempt` and `Completed` describe the latest attempt. `LastSuccess`, `LastSnapshot`,
  `LastPoint` and `LastPolicy` retain the last successful completion time, snapshot,
  point digest and policy digest independently of that outcome.
* At opening require a new internal point. During work its snapshot must be at most
  30 minutes old. At close require the final snapshot at or after close; it stays
  current overnight and on nonworking days. By `ExternalDue`, require an external
  copy covering that close; until then the previous working day's closing copy suffices.
  Evaluate after scheduled operations complete. Internal status checks the current
  point and referenced objects under the vault lock. External status uses the recorded
  verified copy, **not** a requirement to reconnect the SSD.
* Attempt recording begins in the independently validated, locked private vault before
  receipt, local approval, runtime credential, pairing, schema or database checks. No
  live-office write is involved. **Also check Task Scheduler history, last result and
  next trigger**: missed/disabled tasks, launcher or release rejection, authority or
  policy failures, failed disk preflight, inaccessible or full vault, lock conflict or
  failure to persist the attempt may leave only the previous record. A green record
  cannot clear those failures. Preserve partial files; no automatic repair.
* Daily, after final writes, take a fresh `Backup`, then `External` while that point
  is fresh. Confirm the same digest in both results, record independently, safely eject
  and disconnect. The external operation copies only that complete point and its objects,
  rereads and verifies locally on the SSD. No continuous mirror or deletion propagation.
* Separate `Retain` and `RetainExternal` actions, outside capture windows after successful
  verification. A-DEP-72 uses populated local dates as working days and latest daily,
  Monday-week and monthly representatives, counting current buckets. Missing days err
  toward longer history. External history contains daily captures only. Verify all
  manifests and referenced bytes first, remove expired manifests before unshared objects;
  never sweep unknown files or partial writes. Investigate leftovers and space separately.

## Replacement or isolated rehearsal, never live overwrite

1. Obtain specific approval, preserve/fence the source and independently authenticate
   the chosen point and release. Prepare a **different vacant dedicated cluster** and
   fresh D6b root with empty Artwork, plan-only Control, no local approval, disabled
   service, same release, new operator/role credentials, DPAPI, HTTPS identity and trust.
   Stage roles needed by archived ACLs. Do not import the old plan, start a second writer,
   run the fresh installation steps, grant runtime maintenance authority or reopen setup.
2. Bind target `recovery.json` to its new plan and the original installation, set
   `BackupDpapi` null and `ApprovedPoint` to the independently recorded digest. Select
   explicitly `RestoreInternal` or `RestoreExternal` with the corresponding pinned vault.
   Use the D6 interactive private console, not a task. Confirm the digest and privately
   enter only the **replacement** owner password. After create-only provisioning the DBA
   must revoke CREATEDB and ensure owner `pg_control_system()` visibility on the new
   database before continuing. No connection to the source is required.
3. A pending `Recovery` receipt precedes creation. The isolated load uses create-new
   artwork and a single-transaction `pg_restore` without clean/create or owner replay.
   Verify pairing, cluster, schema, runtime grants, Director, absence of sessions,
   image inventory and hashes, and sorted per-table row content including financial
   allocations, movements and liabilities. Match PostgreSQL settings including time zone.
   Failure or lost response: leave disabled, retain all evidence and investigate;
   never retry over partial state. Success records provenance, **not** activation.
4. Under separate approval for isolated verification, check effective grants and revoked
   access since the snapshot, reconcile uncertain commands without replay, and use the
   [owner packet](z1-q24-owner-decision-packet.md) fresh-session business check. For its
   AMD case use the [rehearsal account movements](office-rehearsal.md) on **new synthetic**
   records. Independently record pre-capture observations and original artwork hash,
   bind them to the resulting point, then separately record restored observations. Stage
   admin-only `before.json` and `after.json` beside Control using the exact
   [AmdEvidence](../../backend/src/Lithograph.Infrastructure/Installation/AmdEvidence.cs)
   fields (identifiers as strings, lowercase digests, whole AMD, signed movements),
   plus `after.artwork` from the verifier's authenticated download. `Compare` checks the
   supplied records, scenario amounts and download against the recovery receipt. It cannot
   authenticate the observer or replace independent sign-off. Record source unchanged,
   lost interval, discrepancies and elapsed recovery through business verification.
5. Only separately reviewed authorization can allow a single-writer cutover, new backup
   policy and local approval. For future four-PC use preserve this verified pair and
   identity, follow the [transition gates](local-operation.md), and keep Office startup
   disabled. No profile flip, automatic rollback or network activation here.

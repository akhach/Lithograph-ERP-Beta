# Office rehearsal — host profile and later walkthrough

Baseline for this profile: `666edec`, after `ab9b6d8`. The provision and restore script was corrected after that commit. The live paired restore below was run on this host from `370e2a1`, with the connection parser included in this change.

This is a synthetic-data rehearsal. It is not a production deployment, not an answer to Q-24, and not the Z1 readiness review. Q-24 stays open. Z1 stays incomplete. Do not start supplier advances, refunds, or settlement cards. Four independent users were tested on this one host. Four physical computers were not.

## What the host can run

The environment name is exactly `Rehearsal`. It accepts two pairs:

| Pair | Database | Login | Files |
| --- | --- | --- | --- |
| Source | `lithograph_beta_rehearsal` | `lithograph_beta_rehearsal_owner` | `D:\LithographBetaFiles\rehearsal` |
| Restore | `lithograph_beta_rehearsal_restore` | `lithograph_beta_rehearsal_restore_owner` | `D:\LithographBetaFiles\rehearsal-restore` |

A source database with the restore directory, or the reverse, is rejected. Development and Testing still accept only `lithograph_beta_dev` / `D:\LithographBetaFiles\dev` and `lithograph_beta_test` / a temporary directory. Those names are rejected in Rehearsal. The rehearsal names are rejected in Development, Testing, and every other environment. The test reset refuses both rehearsal databases. A junction or other reparse point that resolves into `D:\LithographBetaFiles\dev`, the other rehearsal directory, `D:\Lithograph ERP`, or any directory other than the named pair is rejected. The app does not accept an arbitrary database or path.

The host binds only `https://127.0.0.1:5443` and `https://[::1]:5443`. Open `https://localhost:5443/` on this computer. The certificate name is `localhost`, so that URL matches the certificate. `localhost` on another computer is that computer. Session cookies stay Secure. Vite is not used. PostgreSQL client rules and the firewall are not changed.

Passwords are stored in the user-secrets id `lithograph-beta-rehearsal`. They are not in Git and they are not printed.

## Commands

From the repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Preflight -Pair Both
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Provision -Pair Both
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Start -Pair Source
```

Start reads `Database`, `Username`, and `Password` from the stored connection by name. It does not print the password. A generic connection builder returned empty values for this stored string, and the first Source start exited before the host listened. The name parser is what the live start used.

Stop the host with Ctrl+C in that window. Then:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Backup
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Restore
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Start -Pair Restore
```

Preflight only reads. It does not ask for a password and it does not create anything.

`Provision -Pair Both` checks both pairs before the first create. It checks the directory, the stored secret, and the resolved path for both pairs before asking for the postgres password. A path that resolves into `D:\LithographBetaFiles\dev`, `D:\Lithograph ERP`, the other pair, or the store root `D:\LithographBetaFiles` is a conflict. After the password is accepted, it checks the role and the database for both pairs. An existing restore target in any of those checks prevents creation of the source. The command lists every conflict and creates nothing. It does not drop or overwrite an existing object.

Before the first create, Provision launches the pinned local `dotnet-ef` 10.0.12 tool. `dotnet ef` is not used. After `dotnet tool restore`, both `dotnet ef` and `dotnet tool run dotnet-ef` still say to run `dotnet tool restore`. The migration executes the restored `dotnet-ef.dll` through `dotnet exec`. The startup project is Infrastructure, which already references the EF design package and the guarded `RehearsalSource` target. The manifest stays on 10.0.12.

If a later step fails, the command names the steps that completed — role, database, directory, secret, and source migration — and leaves those objects in place. It does not delete them, and it does not print a password. Role passwords are generated in Windows PowerShell and stored through user-secrets. The secret value is not placed on a child process command line. The source database is migrated. The restore database stays empty until `Restore`. If Source already exists and only its migrations are unfinished, run `Migrate -Pair Source` from the repository root. That command does not create or replace a role, database, directory, or secret. Do not run `Provision -Pair Both` again while either pair is present.

Backup refuses to run while port 5443 is listening and refuses to overwrite `D:\LithographBetaFiles\rehearsal-backup`. It records the source order count in `orders.count`.

Restore refuses a target database that already contains a user-created object. That decision is a catalog count of relations, routines, extra schemas, and extensions other than `plpgsql`. It is not a count of `work.orders` and `files.stored_files`. The destination directory must exist, must not be a reparse point, must resolve to exactly `D:\LithographBetaFiles\rehearsal-restore`, and must contain no files. After the load, the restored order count must equal the saved fixture, and the source count must still equal that fixture. The comparison happens before files are copied. Source and restored file hashes are still compared. The script does not open a browser. After `Start -Pair Restore`, sign in at `https://localhost:5443/`, open the restored order, and download its cover. Compare that download with `Get-FileHash -Algorithm SHA256`. Do not continue past a certificate warning.

None of these commands use `lithograph_beta_dev_owner` or touch `lithograph_beta_dev`, `lithograph_beta_test`, or `D:\Lithograph ERP`.

The first page at `https://localhost:5443/` creates the director account. Choose the password there. It is not written into the script.

## Verified on this host

- Guard unit tests `DatabaseOptionsValidatorTests`, `FileStorageRulesTests`, and `CookieSecurityTests`: 55 passed, 0 failed.
- Startup and test-reset tests `StartupConfigurationTests` and `TestDatabaseGuardTests`: 23 passed, 0 failed. A Rehearsal host pointed at `lithograph_beta_dev` does not start, and the failure does not include the password.
- The local ASP.NET Core HTTPS development certificate is already trusted for `CN=localhost`. No trust change was made.
- Script checks, run from this repository with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Check`, exited 0 on Windows PowerShell 5.1.19041.6456. These checks are not a live paired restore. Password generation passed and the generated value was not printed. A disposable user-secrets value was written and read back through the project path that contains spaces; the rehearsal secret store was unchanged. An existing restore target blocked every write. A nonempty disposable directory was blocked. A restored order count of 0 against a fixture of 1 was blocked. A simulated failure after a write listed the completed steps and withheld secret text. The empty-database rule does not use two application table counts. The pinned `dotnet-ef` 10.0.12 tool launched. `dotnet ef` is not the invocation that launches it. The same command, run again after the connection parser was added, also exited 0 and reported that the stored connection parser reads the database and login names without a generic connection builder. That run is not the live restore below.
- `Migrate -Pair Source` then exited 0 and reported that no migrations were applied. The Restore directory was still absent.

## Not tested on another PC

No second computer opened the app. LAN HTTPS was not configured. These three things are still required before another office PC can use the rehearsal, and this checkpoint does not change them:

1. The name the other PCs will use for this computer.
2. A certificate those PCs trust for that name.
3. A firewall rule that allows only the rehearsal HTTPS port from the private network.

PostgreSQL stays limited to `127.0.0.1/32` and `::1/128` in `pg_hba.conf`. Do not add a host line.

## This computer

`Provision -Pair Both` created the Source role `lithograph_beta_rehearsal_owner`, the database `lithograph_beta_rehearsal`, the directory `D:\LithographBetaFiles\rehearsal`, and the Source user secret. It stopped before the Restore pair. `dotnet tool restore` reported `dotnet-ef` 10.0.12, and the following `dotnet ef database update` reported `Run "dotnet tool restore."`

Under Windows PowerShell 5.1, from `backend`, the selected SDK is 10.0.401. `dotnet tool list` shows the local pin 10.0.12. `dotnet tool run dotnet-ef -- --version` and `dotnet ef --version` both stop with that same message. `dotnet exec` of the restored `dotnet-ef.dll` prints 10.0.12.

Read-only inspection before the migration: the saved Source secret names `lithograph_beta_rehearsal` and `lithograph_beta_rehearsal_owner`. A connection to `127.0.0.1:5432` opened that database as that owner, and that owner owns the database. `platform.__ef_migrations` was absent. The catalog contained no user-created objects. The Source directory was not a reparse point and had no children. The Restore role, database, directory, and secret were absent.

The 40 pending Source migrations were applied with the pinned tool. The history ends at `20261119025509_AddSupplierPaymentCorrections`. A later `Migrate -Pair Source` applied nothing. Development, Testing, and the Restore database were not migrated. No existing object or secret was dropped or regenerated.

Do not run `Provision -Pair Both` again. Source is present, so that command still refuses every write. If Source is present and its migrations are not current, resume from the repository root with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Migrate -Pair Source
```

The operator then created the Restore pair with `Provision -Pair Restore`. Do not run Provision again. Both pairs are present.

## Live paired restore on this host

Before Source started, the Source secret named `lithograph_beta_rehearsal` and `lithograph_beta_rehearsal_owner`, and the Restore secret named `lithograph_beta_rehearsal_restore` and `lithograph_beta_rehearsal_restore_owner`. Both directories existed, were not reparse points, and had no children. The backup directory did not exist. Port 5443 was free. Source history ended at `20261119025509_AddSupplierPaymentCorrections`. The Restore catalog had no user-created objects. The Restore database was not migrated before the load.

`Start -Pair Source` printed `Starting Source at https://localhost:5443/ (loopback only).` The host listened on `https://127.0.0.1:5443` and `https://[::1]:5443`, with hosting environment `Rehearsal`. The browser opened `https://localhost:5443/` with the existing `localhost` certificate and no warning bypass. The director account was created in that browser. The password was not written down.

No order type is installed with the application. One active type, Notebooks, was created in Settings. From the new-order page, a company client named Rehearsal Print Shop was created at stage Potential. The standalone order is `ORD-2026-000001`, title `Restore rehearsal — 200 A5 notebooks`, quantity `200`, client Rehearsal Print Shop. A synthetic 64 by 40 PNG, 432 bytes, was attached on that order. Its SHA-256 is `1DD63F6DAB40C9039DB24AF3398505A0799AD4944863E2614403691DCBB35882`. The order was reopened from the list before backup, and the cover loaded from `/api/files/01a1f45d-3083-7763-91a9-787ad9199853/content`. No price, payment, or calculation was saved. The order page reported that the published calculator was not found.

The Source host logged `Application is shutting down...` and exited 0. Backup wrote `D:\LithographBetaFiles\rehearsal-backup` and reported one source order. Restore reported one order in Source and one in Restore, and reported that the source file hashes were unchanged and matched the restore directory. The stored file hash was the same SHA-256. Development, Testing, the firewall, certificate trust, and PostgreSQL client rules were not changed.

`Start -Pair Restore` printed the Restore database name `lithograph_beta_rehearsal_restore` and `Starting Restore at https://localhost:5443/ (loopback only).` It listened on the same two loopback addresses, with hosting environment `Rehearsal`. A copied Source session was logged out. A fresh sign-in as director then succeeded. `ORD-2026-000001` was reopened from the orders list. The title was `Restore rehearsal — 200 A5 notebooks`, the quantity was `200`, and the client was Rehearsal Print Shop. The cover loaded. A request for the original file without the session returned 401. The authenticated download returned 200, `image/png`, and 432 bytes. `Get-FileHash -Algorithm SHA256` of those bytes is `1DD63F6DAB40C9039DB24AF3398505A0799AD4944863E2614403691DCBB35882`. That is also the only file in `D:\LithographBetaFiles\rehearsal` and the only file in `D:\LithographBetaFiles\rehearsal-restore`.

The Restore host logged `Application is shutting down...` and exited 0. Source, Restore, and `D:\LithographBetaFiles\rehearsal-backup` (`source.dump`, `files`, and `orders.count`) were left in place. Nothing was deleted.

## Four independent users on one host

No second computer was available. This was a multi-user application test on this Windows host, not a LAN-connectivity test. Four Chrome profiles used separate cookie stores. The host was the existing Rehearsal Source at `https://localhost:5443/`. Nothing was provisioned, migrated, backed up, or restored. Restore, `D:\LithographBetaFiles\rehearsal-restore`, and `D:\LithographBetaFiles\rehearsal-backup` were not opened. LAN hosting was not added.

The new job is `ORD-2026-000002`. `ORD-2026-000001` stayed the restore fixture. The job was 200 A5 notebooks, one new synthetic cover, an agreed price of 150,000 AMD, one outsourced printing purchase of 100,000 AMD with recoverable tax left unconfirmed, all 100,000 allocated to the order, 60,000 AMD paid now from an account opened at exactly 60,000, a customer receipt of 150,000 AMD allocated in full, then Finish work. The 60,000 AMD payment must not make the cost 160,000 AMD.

| Session | Permissions |
| --- | --- |
| Director | The Director role. Approving the price is the expected Director step. This role also sees costs and balances. |
| Sales | `partners.view_partners`, `partners.create_partners`, `work.view_work`, `work.create_work`, `work.edit_work`. |
| Purchasing and finance | `partners.view_partners`, `partners.create_partners`, `purchasing.record_purchases`, `purchasing.allocate_purchase_costs`, `work.view_work`, `costs.view_actual`, `finance.view_accounts`, `finance.manage_accounts`, `finance.record_supplier_payments`, `finance.view_customer_money`, `finance.record_customer_receipts`, `finance.allocate_customer_receipts`. |
| Production | `work.view_work`, `work.edit_work`, `work.finish_work`, `files.upload`. |

P-31: Production can see the work settlement label and no amount. On the order that label is Price not set, Payment outstanding, or Settled. Production does not see financial amounts, payment history, actual costs, supplier totals, or account balances. Actual costs says “You do not have permission to view actual costs.” Cash & Bank and Purchases are not granted. Confirming recoverable tax is a Director action and is not part of this job. Leave the tax control unconfirmed.

The three additional accounts were Sales, Purchasing/Finance, and Production. Each received only the permissions in the table above. None received the Director role, and `sales.agree_price` was not granted.

| Role | Action | Observed result |
| --- | --- | --- |
| Director | Sign in | Pass. The profile said “Signed in as director”. |
| Sales | Sign in | Pass. The profile said “Signed in as Sales”. |
| Purchasing/Finance | Sign in | Pass. The profile said “Signed in as Purchasing/Finance”. |
| Production | Sign in | Pass. The profile said “Signed in as Production”. |
| Sales | Create the new order | Pass. `ORD-2026-000002`, client Team Workshop, title “Team rehearsal — 200 A5 notebooks”, quantity 200. |
| Sales, then Director | Save the same version | Pass. Sales saved “Team rehearsal — 200 A5 notebooks, sales title”. Director’s later save of “Team rehearsal — director stale title” was rejected with “Someone else saved this record. Your changes were not applied.” The stored title stayed Sales’s title. Director’s browser kept the rejected title as an unsaved local draft until it was discarded. |
| Director | Approve 150,000 AMD | Pass. The tax treatment was “Tax status not recorded” (A-PRC-16). The stored title stayed Sales’s title. |
| Purchasing/Finance | Record the purchase, payment, and allocation | Pass. Supplier Team Print Supplier. The purchase date was 2026-11-19, the supplier total was 100,000 AMD, and recoverable tax was not confirmed. Paid now was 60,000 AMD from Rehearsal cash, opened that day at 60,000 AMD. All 100,000 AMD was allocated to `ORD-2026-000002`. The purchase showed payable 100,000 AMD, already paid 60,000 AMD, remaining 40,000 AMD, and actual cost 100,000 AMD. |
| Purchasing/Finance | Record and allocate the customer receipt | Pass. 150,000 AMD was received into Rehearsal cash and allocated in full. The receipt showed allocated 150,000 AMD, unapplied 0 AMD, and remaining 0 AMD. The order settlement was Settled. The account balance was 150,000 AMD after the opening, the payment, and the receipt. |
| Production | Complete the checklist, upload the cover, and finish | Pass. The checklist item “Print the team rehearsal notebooks” was completed. A new synthetic PNG was saved on this order only. Finish work was clicked. The order was Completed, the settlement was Settled, and the image was shown. |
| Production | Read the finished order | Pass. The page showed Settled, the artwork, “You do not have permission to view actual costs.”, and “Financial information not available yet.” It showed no AMD amount, no supplier cost, and no account balance. |
| Director | Reload after Production finished | Pass. The same reference showed Completed, Settled, Sales’s title, the checklist item, and the image. |
| Fixture | Leave `ORD-2026-000001` unchanged | Pass. The title stayed “Restore rehearsal — 200 A5 notebooks”, the quantity stayed 200, and a fresh download of its cover still hashed to `1DD63F6DAB40C9039DB24AF3398505A0799AD4944863E2614403691DCBB35882`. The new cover’s SHA-256 is `C414CD0E204DE974F73753C7E28D7638E7B3691BB8B1A2BAB6B25BB7FED7CE77`. |

The Source host logged `Application is shutting down...` and exited 0. Port 5443 was free afterward. Source data, Restore, and the backup were left in place.

| Check | Expected | Result |
| --- | --- | --- |
| Rehearsal guards and startup rejection | Two fixed pairs; dev and test targets rejected; secure cookies | Verified on host. |
| Provision, source app, and side-by-side restore | Synthetic order and cover survive a paired restore; source hashes stay the same | Shown on this host. `ORD-2026-000001` survived. At the restore, Source and Restore each kept one order, and the source file hash stayed `1DD63F6DAB40C9039DB24AF3398505A0799AD4944863E2614403691DCBB35882`. Not tested on another PC. |
| Browser setup, login, authenticated request, and cover download | `https://localhost:5443/` with a trusted certificate and no warning bypass | Shown on this host. Fresh director sign-in on Restore. The original cover download matched that SHA-256. An unauthenticated request returned 401. Not tested on another PC. |
| Four physical computers | The four roles above on separate computers | Not tested. No second computer was available. |
| Four independent users on one host | The four roles above, in separate browser profiles | Pass. The role table above is the evidence. |
| Customer remaining, supplier remaining, actual cost | 0 AMD, 40,000 AMD, 100,000 AMD, order Completed | Pass on `ORD-2026-000002`. The actual cost stayed 100,000 AMD. |
| LAN HTTPS | Host name, office-trusted certificate, private-network access to the app port only | Not configured. Not tested on another PC. |

Q-24 is not answered. Z1 is not complete. Remote certificate trust was not changed.

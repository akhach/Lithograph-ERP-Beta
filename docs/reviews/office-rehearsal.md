# Office rehearsal — host profile and later walkthrough

Baseline for this profile: `666edec`, after `ab9b6d8`. The provision and restore script was corrected after that commit. The live paired restore has not been run.

This is a synthetic-data rehearsal. It is not a production deployment, not an answer to Q-24, and not the Z1 readiness review. Q-24 stays open. Z1 stays not started. Do not start supplier advances, refunds, or settlement cards. Do not start the four-computer walkthrough from this checkpoint.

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

Stop the host with Ctrl+C in that window. Then:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Backup
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Restore
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Start -Pair Restore
```

Preflight only reads. It does not ask for a password and it does not create anything.

`Provision -Pair Both` checks both pairs before the first create. It checks the directory, the stored secret, and the resolved path for both pairs before asking for the postgres password. A path that resolves into `D:\LithographBetaFiles\dev`, `D:\Lithograph ERP`, the other pair, or the store root `D:\LithographBetaFiles` is a conflict. After the password is accepted, it checks the role and the database for both pairs. An existing restore target in any of those checks prevents creation of the source. The command lists every conflict and creates nothing. It does not drop or overwrite an existing object.

If a later step fails, the command names the steps that completed — role, database, directory, secret, and source migration — and leaves those objects in place. It does not delete them, and it does not print a password. Role passwords are generated in Windows PowerShell and stored through user-secrets. The secret value is not placed on a child process command line. The source database is migrated. The restore database stays empty until `Restore`.

Backup refuses to run while port 5443 is listening and refuses to overwrite `D:\LithographBetaFiles\rehearsal-backup`. It records the source order count in `orders.count`.

Restore refuses a target database that already contains a user-created object. That decision is a catalog count of relations, routines, extra schemas, and extensions other than `plpgsql`. It is not a count of `work.orders` and `files.stored_files`. The destination directory must exist, must not be a reparse point, must resolve to exactly `D:\LithographBetaFiles\rehearsal-restore`, and must contain no files. After the load, the restored order count must equal the saved fixture, and the source count must still equal that fixture. The comparison happens before files are copied. Source and restored file hashes are still compared. The script does not open a browser. After `Start -Pair Restore`, sign in at `https://localhost:5443/`, open the restored order, and download its cover. Compare that download with `Get-FileHash -Algorithm SHA256`. Do not continue past a certificate warning.

None of these commands use `lithograph_beta_dev_owner` or touch `lithograph_beta_dev`, `lithograph_beta_test`, or `D:\Lithograph ERP`.

The first page at `https://localhost:5443/` creates the director account. Choose the password there. It is not written into the script.

## Verified on this host

- Guard unit tests `DatabaseOptionsValidatorTests`, `FileStorageRulesTests`, and `CookieSecurityTests`: 55 passed, 0 failed.
- Startup and test-reset tests `StartupConfigurationTests` and `TestDatabaseGuardTests`: 23 passed, 0 failed. A Rehearsal host pointed at `lithograph_beta_dev` does not start, and the failure does not include the password.
- The local ASP.NET Core HTTPS development certificate is already trusted for `CN=localhost`. No trust change was made.
- Script checks, run from this repository with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Check`, exited 0 on Windows PowerShell 5.1.19041.6456. These checks are not a live paired restore. Password generation passed and the generated value was not printed. A disposable user-secrets value was written and read back through the project path that contains spaces; the rehearsal secret store stayed absent. An existing restore directory, secret, protected path, role, and database blocked every write, including the source. A nonempty disposable directory was blocked. A restored order count of 0 against a fixture of 1 was blocked, and a matching count of 1 was accepted. A simulated failure after the source role and database were created listed those steps, withheld text containing a password, and did not delete anything. The empty-database rule rejected a non-zero catalog count and does not use the two application tables.
- Preflight with `-Pair Both` then exited 0. Port 5443 was not listening. Neither rehearsal directory existed, neither was a reparse point, and neither secret was stored. `postgres` at `127.0.0.1:5432` still cannot connect without a password. No rehearsal role, database, directory, or secret was created. The live paired restore did not run.

## Not tested on another PC

No second computer opened the app. LAN HTTPS was not configured. These three things are still required before another office PC can use the rehearsal, and this checkpoint does not change them:

1. The name the other PCs will use for this computer.
2. A certificate those PCs trust for that name.
3. A firewall rule that allows only the rehearsal HTTPS port from the private network.

PostgreSQL stays limited to `127.0.0.1/32` and `::1/128` in `pg_hba.conf`. Do not add a host line.

## Prerequisite before the restore can be shown

Run Provision in a terminal on this computer and enter the postgres password when asked:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Provision -Pair Both
```

That is the one-time creation listed above. The script checks already run are not this step and are not a paired restore. After Provision finishes, start Source, create one synthetic order, attach one synthetic cover, stop the host, run Backup, run Restore, and start Restore. Sign in at `https://localhost:5443/`, open the same order, and download the cover. Compare that download with `Get-FileHash -Algorithm SHA256` against the original file. The browser must not proceed past a certificate warning. The restore script's hash comparison does not replace that download.

## Later four-computer walkthrough

Do not run this until the host restore has been shown and the LAN items above exist. One fictional job: 200 A5 notebooks, one synthetic cover, agreed price 150,000 AMD, one outsourced printing purchase of 100,000 AMD with recoverable tax left unconfirmed, all 100,000 allocated to the order, 60,000 AMD Paid now from an account opened at exactly 60,000, a customer receipt of 150,000 AMD allocated in full, then Finish work. Expected end: customer remaining 0 AMD, order Completed, supplier remaining 40,000 AMD, job actual cost 100,000 AMD. The 60,000 AMD payment must not make the cost 160,000 AMD.

| Session | Permissions |
| --- | --- |
| Director | The Director role. Approving the price is the expected Director step. This role also sees costs and balances. |
| Sales | `partners.view_partners`, `partners.create_partners`, `work.view_work`, `work.create_work`, `work.edit_work`. |
| Purchasing and finance | `partners.view_partners`, `partners.create_partners`, `purchasing.record_purchases`, `purchasing.allocate_purchase_costs`, `work.view_work`, `costs.view_actual`, `finance.view_accounts`, `finance.manage_accounts`, `finance.record_supplier_payments`, `finance.view_customer_money`, `finance.record_customer_receipts`, `finance.allocate_customer_receipts`. |
| Production | `work.view_work`, `work.edit_work`, `work.finish_work`, `files.upload`. |

P-31: Production can see the work settlement label and no amount. On the order that label is Price not set, Payment outstanding, or Settled. Production does not see financial amounts, payment history, actual costs, supplier totals, or account balances. Actual costs says “You do not have permission to view actual costs.” Cash & Bank and Purchases are not granted. Confirming recoverable tax is a Director action and is not part of this job. Leave the tax control unconfirmed.

Sales creates the customer and the standalone order, title `A5 notebooks`, quantity `200`. Director and Sales then save from the same version. The second save shows “Someone else saved this record. Your changes were not applied.” and does not replace the first title. Director approves 150,000 AMD. Purchasing and finance records the purchase, the 60,000 AMD payment, the allocation, and the customer receipt. Production adds the checklist line, uploads the cover, and clicks Finish work. The order is Completed only when work is finished and the settlement is settled.

| Check | Expected | Result |
| --- | --- | --- |
| Rehearsal guards and startup rejection | Two fixed pairs; dev and test targets rejected; secure cookies | Verified on host. |
| Provision, source app, and side-by-side restore | Synthetic order and cover survive a paired restore; source hashes stay the same | Script checks passed. The live paired restore did not run. Postgres superuser password required. Not tested on another PC. |
| Browser setup, login, authenticated request, and cover download | `https://localhost:5443/` with a trusted certificate and no warning bypass | Waiting for operator. |
| Four physical computers | The four roles above | Not tested on another PC. The walkthrough was not started. |
| Customer remaining, supplier remaining, actual cost | 0 AMD, 40,000 AMD, 100,000 AMD, order Completed | Waiting for operator. |
| LAN HTTPS | Host name, office-trusted certificate, private-network access to the app port only | Not configured. Not tested on another PC. |

Q-24 is not answered. Z1 is not complete.

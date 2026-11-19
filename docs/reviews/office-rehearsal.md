# Office rehearsal — four computers, synthetic data

Baseline: `main` at `9eddb9f8c988a41fd5ffb51f1cf67cbf9e9952b5`.

This is a synthetic-data rehearsal script. It is not a production deployment, not an answer to Q-24, and not the Z1 readiness review. Q-24 stays open. Z1 stays not started. Do not start supplier advances, refunds, or settlement cards.

## Stop here

The supported setup cannot serve an isolated rehearsal on the office LAN, and it cannot open a restore without overwriting a source the app is allowed to use. No environment change was made. Do not start the API or Vite for this rehearsal. Do not create a database, a login, or a file directory. Do not dump or copy `lithograph_beta_dev` or `D:\LithographBetaFiles\dev`. Do not touch `D:\Lithograph ERP`.

### Blocker A — no isolated place the app will start

| Environment | Database the app accepts | Files the app accepts | Why it cannot be this rehearsal |
| --- | --- | --- | --- |
| Development | exactly `lithograph_beta_dev` | exactly `D:\LithographBetaFiles\dev` | That is the development pair. This rehearsal must not write it. |
| Testing | exactly `lithograph_beta_test` | a directory under the system temp folder, and not under `D:\LithographBetaFiles` | Tests may erase that directory. The test database is reset by the test suite. The README backup is not this pair. |
| Any other name | a database that is neither beta name. `Production` plus `lithograph_company` passes the database check. | Startup fails: "File storage is configured only for the Development and Testing environments." | A copied database cannot be opened. |

Session cookies are plain-HTTP only in Development and in the environment name `Testing`. Any other environment marks the session cookie Secure, so a browser on `http://` does not send it. That is a second reason not to invent a third environment for this LAN. Changing either guard would be a product change and would answer part of open Q-24. Do not do that here.

### Blocker B — the documented restore overwrites the development source

README backup, with the API stopped:

```powershell
& "C:\Program Files\PostgreSQL\18\bin\pg_dump.exe" -h localhost -U lithograph_beta_dev_owner -d lithograph_beta_dev -F c -f C:\Backups\lithograph_beta_dev.dump
Copy-Item -Recurse D:\LithographBetaFiles\dev C:\Backups\files-dev
```

Do not put the database password on the command line. Restoring that pair replaces `lithograph_beta_dev` and `D:\LithographBetaFiles\dev`. A second database name cannot be opened in Development. Opening it as `lithograph_beta_test` would replace the test database. Any other environment fails on file storage before it can show the artwork. Do not run this dump for the rehearsal. It would be development data, not synthetic rehearsal data.

### Blocker C — the supported launch is this computer only

The API profile `http` is `http://localhost:5180` with `ASPNETCORE_ENVIRONMENT=Development`. The API does not serve the React app. Vite listens on port 5173 without a LAN host and proxies `/api` and `/health` to `http://localhost:5180` on the same computer. `localhost` on a colleague’s PC is that colleague’s PC.

Binding Vite with `--host`, or changing the API URL to `0.0.0.0`, is not a supported profile. It would still write the Development database and files. Do not do it.

PostgreSQL must stay unreachable as a database for the other computers. On this host it is already listening on `0.0.0.0:5432` and `[::]:5432` because `listen_addresses = '*'`. `pg_hba.conf` allows clients only from `127.0.0.1/32` and `::1/128`. Do not add a `host` line. Do not change `listen_addresses` as part of this rehearsal. Do not give anyone a database password.

## What was checked on this host

Verified on host, 19 November 2026, at the commit above. Nothing was listening on 5173 or 5180. The guard unit tests `DatabaseOptionsValidatorTests` and `FileStorageRulesTests` passed: 22 passed, 0 failed, 184 ms. They do not open a database. No server was started, no database was created or dumped, no files were copied, and no user was created.

These were not checked, because the rehearsal was not started: a second physical PC, a browser on another PC, the fictional job, the conflict, the production user’s screen, and a backup or restore. Four browser tabs are not four office computers.

## Operator sheet

The host is the computer that would run both processes. The other three computers only open a browser. Until blockers A and C are resolved there is no URL. Do not use the commands below for this rehearsal.

When an isolated target exists, start on the host, from this repository:

```powershell
# window 1, from backend\
dotnet run --project src/Lithograph.Api
# window 2, from frontend\
npm.cmd run dev
```

On the host only, check `http://localhost:5180/health/live` and `http://localhost:5180/health/ready`, then open `http://localhost:5173`. Find the office IPv4 address with `ipconfig`. The other three computers open `http://<that-address>:5173`. They do not open `http://localhost:5173`.

Stop writes by pressing Ctrl+C in the Vite window and then in the API window. Take a backup only after both have stopped, and only of the isolated database and its image directory. Restore that pair to a different database name and a different directory. Do not restore over the source. The current app cannot start against that restored pair; that is blocker A and blocker B.

Passwords are chosen on the Users screen and stay there. Do not put them in Git, in this file, or in chat.

The first account is the Director username created by setup. That role keeps every permission, including agreeing a price. Create three more users on three new roles. Do not put those users on the Director role.

| Session | Computer | Permissions on that role |
| --- | --- | --- |
| Director | Host | The Director role. Expected to approve the price. This role also sees costs and balances. |
| Sales | PC 2 | `partners.view_partners`, `partners.create_partners`, `work.view_work`, `work.create_work`, `work.edit_work`. |
| Purchasing and finance | PC 3 | `partners.view_partners`, `partners.create_partners`, `purchasing.record_purchases`, `purchasing.allocate_purchase_costs`, `work.view_work`, `costs.view_actual`, `finance.view_accounts`, `finance.manage_accounts`, `finance.record_supplier_payments`, `finance.view_customer_money`, `finance.record_customer_receipts`, `finance.allocate_customer_receipts`. |
| Production | PC 4 | `work.view_work`, `work.edit_work`, `work.finish_work`, `files.upload`. |

`sales.agree_price` cannot be granted to Sales. Agreeing 150,000 AMD on the Director PC is the expected Director step, not an unexpected one. Leave recoverable tax unconfirmed. Confirming it needs the Director role and would change the cost. Do not correct a supplier payment. That command also needs the Director role.

## Walkthrough, after an isolated target exists

One fictional job. Use a business date that is not after the company today. Open the test account on that date or earlier.

1. Sales creates a fictional customer and a standalone order. Title `A5 notebooks`, quantity `200`. Do not approve a price.
2. Director and Sales both open that order and wait until both screens show the same saved order. Sales changes the title to `A5 notebooks — sales` and saves. Director, without reloading, changes the title to `A5 notebooks — director` and saves. Director must see “Someone else saved this record. Your changes were not applied.” and **Discard and reload**. After reload the title is the Sales title. The second save must not replace it.
3. Director opens the order and approves the price `150000` AMD. The button is **Approve price**.
4. Purchasing and finance opens one AMD cash account with opening amount exactly `60000`. Creates a fictional supplier. Records an outsourced printing purchase whose lines total `100000` AMD. Leave the tax control on unconfirmed, so the form says “Recoverable tax not confirmed” and “Actual cost: 100,000 AMD”. Enter **Paid now** `60000` from that account. Allocate all `100000` to this order. Do not record a second supplier payment.
5. On the purchase, remaining is `40000` AMD. On the order, allocated cost is `100000` AMD. The `60000` payment must not make the cost `160000`.
6. Purchasing and finance records a customer receipt of `150000` AMD into that same account and allocates all of it to this order. The obligation remaining is `0` AMD. The order’s Customer payments line says **Settled**.
7. Production opens the order, adds a checklist line `Print 200 A5 notebooks`, marks it completed, and uploads one synthetic PNG or JPEG cover created for this rehearsal. Production must not see supplier totals, the `40000` remaining, account balances, or the actual-cost figure. The order should say “You do not have permission to view actual costs.” Customer payments should say “Financial information not available yet.” Cash & Bank and Purchases should refuse this user. Then Production clicks **Finish work**.
8. The order status becomes **Completed** only when work is finished and the customer settlement is settled. Finish before the receipt leaves it **Awaiting payment** until the receipt is allocated.

If a step refuses the planned user and the screen demands the Director role, stop that step, leave the data as it is, and write the step in the table. Do not grant extra permissions to get past it during the rehearsal.

Keep the synthetic cover outside Git. Before upload, on the production PC:

```powershell
Get-FileHash -Algorithm SHA256 .\cover.png
```

Write the hash on paper, not in Git.

## Backup and restore, after the walkthrough and only on an isolated pair

Stop Vite, then stop the API. Dump the isolated rehearsal database and copy its image directory. Restore both into a new database name and a new directory. Do not restore over the rehearsal source, `lithograph_beta_dev`, or `D:\LithographBetaFiles\dev`. Compare the restored cover file with `Get-FileHash -Algorithm SHA256` against the paper hash, and open the same order in a browser pointed at the restored app. The current app cannot do that last part. Leave the live rehearsal running until the physical-PC steps are done; do not reset it from this document.

## Handoff

There is no URL. On the host, do not start the API or Vite, and do not open PostgreSQL to the office. On each of the other three computers, do not open `http://localhost:5173`.

| Check | Expected | Result |
| --- | --- | --- |
| Isolated database and files the app will start against | A pair that is not the development pair and not the test pair | Verified on host: no such pair. Waiting for operator. |
| LAN address serves the app | Other PCs use the host IPv4, not localhost | Waiting for operator. Not started. |
| Four physical computers sign in as the four users | Each user has only the role above | Waiting for operator. |
| Same-order conflict | Second save shows the conflict banner; the first title remains | Waiting for operator. |
| Production screen | Checklist and cover succeed; costs and balances stay hidden | Waiting for operator. |
| Customer remaining | `0` AMD, Customer payments **Settled** | Waiting for operator. |
| Order status | **Completed** after **Finish work** | Waiting for operator. |
| Supplier remaining | `40000` AMD | Waiting for operator. |
| Job actual cost | `100000` AMD, not `160000` | Waiting for operator. |
| Unexpected Director prompt | None beyond **Approve price** | Waiting for operator. |
| Paired backup, writes stopped | Isolated dump plus image directory | Waiting for operator. Do not dump the development pair. |
| Restore without overwriting the source | Same order, figures, cover hash, and the cover opened in a browser | Verified on host: the app cannot start on that restored pair. |

Q-24 is not answered. Z1 is not complete.

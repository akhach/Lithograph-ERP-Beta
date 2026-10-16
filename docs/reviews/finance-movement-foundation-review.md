# Review — finance movement foundation and immediate transfers

Reviewed: `docs/reviews/finance-movement-foundation.md` at commit `77177a1`, with `docs/spec/modules/finance.md` revision 1.2, P-44…P-52 and A-FIN-05/08 in `03_DECISION_REGISTER.md`, `02` §4–§6, and the M1/M2 entries in `04_IMPLEMENTATION_PLAN.md`.

Method: source and design review only. No tests, migrations, or database commands were run. Every "confirmed" finding below was checked against the cited source lines. "Hypothetical" marks a risk that depends on a future implementation choice.

P-50, P-51, and P-52 are evaluated as proposals. Nothing in this review approves them or any M3 behavior.

## Verdict

**Ready for implementation once P-50, P-51, and P-52 are explicitly approved and the two high findings are corrected in the slice specification before the migration is written.** I found no structural defect. The lock order, append-only sequence, runner-owned transaction, and permanent financial idempotency are compatible with the existing code. The two high findings are gaps in the packet, and each has a small fix inside the same checkpoint.

## What holds (confirmed against source)

| Claim in the packet | Evidence | Result |
|---|---|---|
| Two account locks with the same rank and entity order are allowed | `LockPlan.TryRecord` rejects only a position strictly lower than the highest (`CommandContracts.cs` 333–344) | Holds |
| Locks are transaction-scoped and released on rollback | `pg_advisory_xact_lock` (`LockHelper.cs` 26–28) | Holds |
| Reads after the lock see the other transaction's committed rows | Runner write transactions use the default Read Committed (`CommandRunner.cs` 146). Each statement after the lock gets a new snapshot | Holds, if `max(posting_sequence)`, the opening amount, and the walk are all read **after** both locks |
| Concurrent same-key requests cannot both post | The claim is `INSERT … ON CONFLICT DO NOTHING` before the command runs (`CommandRunner.cs` 150–166, 328–336). A second claim waits on the first's uncommitted row, then replays, re-runs after a rollback, or returns 409 `IDEMPOTENCY_IN_PROGRESS` on `lock_timeout` (362–365) | Holds. The waiting request holds no account lock, so it cannot deadlock with the first one |
| Changed payload | `ReadCommittedAsync` returns 422 `IDEMPOTENCY_KEY_REUSED` on a fingerprint mismatch (412–415). A financial row never expires (417–420) | Holds |
| Failure after the first leg leaves nothing | Claim, legs, and completion share one transaction. Any exception rolls all three back (184–200) | Holds |
| Deadlock or lock timeout is a safe failure | `MapConflict` turns 40P01 and 55P03 into 409 `CONFLICT_RETRY` after rollback (273–287). Financial keys are not retried by the runner loop, so the client retries with the same key | Holds |
| Actor-scoped recovery | `ReadCommittedResourceAsync` filters by actor, command, and key (234–259). The account pattern rechecks permissions before rebuilding (`AccountAdministration.cs` 94–110) | Holds, if the transfer copies that pattern |
| Sealed accounts stay untouched | The design writes only new tables. `finance_accounts_seal` and the interceptor branch (`TrackedWriteInterceptor.cs` 55–58) are unchanged | Holds |
| Walk can be written without new raw SQL | The aggregate and ordered read can be LINQ. `ReviewedWriteSourceTests` allow-lists only runner and lock SQL | Holds. No new allow-list entry is needed |
| Opening counted once | The walk starts from `accounts.opening_amount`. No opening movement is inserted, and no transfer writes to `finance.accounts` | Holds in the walk. See H1 for the existing reads |

## Findings, by severity

### H1 — Existing account balances and the AMD total ignore movements (confirmed)

**Where:** `AccountAdministration.cs` line 135 sums `OpeningAmount` for the total. Line 193 sets the balance with `AccountBalances.Current(account.OpeningAmount)`. `MoneyAccount.cs` line 59 defines `Current(openingAmount) => openingAmount`. Packet §9 describes only the new account history. It does not change these reads.

**Failure:** cash account A opens at 5,000 and bank account B at 0. A 1,000 transfer A→B commits. The Accounts list and details still show A 5,000 and B 0. The AMD total of 5,000 happens to be correct, because a fee-free transfer nets to zero, which hides the defect. A user who reads 5,000 on A tries to move 5,000 more. The server correctly rejects it, but the screen contradicts the ledger.

**Smallest correction:** in the same checkpoint, make the account balance the opening amount plus incoming minus outgoing movements, read in the same snapshot by the list, the details, the total, and the account history. Replace `AccountBalances.Current(decimal)` with a function of the opening amount and the signed movement sum. Update `AccountRulesTests` lines 14–15 deliberately. `AccountTests.cs` lines 390–391, which assert that `finance.movements` and `finance.transfers` do not exist, must also change in this slice. That change is expected.

### H2 — Cross-row integrity is listed as "constraints" that a CHECK cannot express (confirmed design gap)

**Where:** packet §8 lists "business date on both movement rows equal to the transfer date" and "movement amount equal to the transfer amount" beside row CHECKs. The proposed deferred trigger only counts one `out` leg and one `in` leg. PostgreSQL CHECK constraints cannot read another row.

**Failure:** a coding error stages `out 1,000` on A and `in 100` on B for a 1,000 transfer. Each row passes its own CHECKs. `(transfer_id, direction)` is unique. The count trigger sees one leg in each direction. The commit succeeds, and 900 drams disappear from the AMD total. The same applies to an `in` leg on the source account, or a leg dated differently from the transfer.

**Smallest correction:** make the deferred constraint trigger (`AFTER INSERT ON finance.transfers … DEFERRABLE INITIALLY DEFERRED`) verify the whole pair. Exactly two movements carry this `transfer_id`. One is `out` on `source_account_id`. One is `in` on `destination_account_id`. Both carry the transfer's amount, currency, and business date. Also add row CHECKs: `direction IN ('in','out')`, `purpose = 'internal_transfer'`, and `transfer_id IS NOT NULL` while `internal_transfer` is the only purpose. A composite foreign key from `(transfer_id, amount, currency, business_on)` to a unique key on transfers is a valid alternative for the equality part. One trigger is smaller.

With that change, these protections hold:

| Committed defect | Prevented by |
|---|---|
| Missing leg | Deferred pair trigger, checked at commit |
| More than two legs | `direction IN ('in','out')` + unique `(transfer_id, direction)` |
| Different amount, currency, or date | Deferred pair trigger |
| Wrong direction or account | Deferred pair trigger |
| Both legs on one account | `source_account_id <> destination_account_id` + pair trigger |
| Duplicate effect from the same key | Idempotency claim + unique `(actor_user_id, idempotency_key)` on transfers |
| Later edit or deletion | Seal triggers on both new tables + `IImmutablePosting` |
| Negative or over-ceiling balance | **Workflow only:** the walk under both locks. See M3 |
| Partial pair after a fault | **Transaction only:** the runner rolls back. The deferred trigger is the backstop for code that commits a partial pair |

A second key for the same draft cannot be detected by the server. The existing client rule applies: one key per draft, and the original key is kept after an uncertain result.

The existing `creation_xid` insert seal (`20261015052247_SealCalculationResultChildren.cs` 13–55) is not needed here. The direction CHECK and the unique key already block a third leg.

### M1 — Transaction list order is not a total order (confirmed in packet text)

**Where:** packet §9: "newest business date first and then higher posting sequence on the source account."

**Failure:** two transfers on 5 October come from different source accounts, each at sequence 4. Their relative order is undefined, so `OFFSET` paging can repeat or skip one between page 1 and page 2. Sequence numbers from different accounts cannot be compared.

**Smallest correction:** order the cross-account list by `business_on DESC, id DESC`. The id is a time-ordered UUIDv7, which gives the same pattern as `ThenBy(account.Id)` in the account list. State that this is display order only. The account history keeps P-46 order, `(business_on, posting_sequence)`, which `(account_id, posting_sequence)` makes total.

### M2 — Id order inside one entity is the caller's job, and the hash can invert it (confirmed; the deadlock is very unlikely)

**Where:** `LockHelper.AcquireAsync` checks only rank and entity (`LockHelper.cs` 13–23). The comment in `CommandContracts.cs` line 67 says "rank, then entity, then id", but nothing checks the id. The key is `(2_000_001, FNV-1a(id))` (`CommandContracts.cs` 225–241). The packet sorts by account id, but PostgreSQL waits on the key.

**Failure:** transfer T1 uses accounts A < B, and T2 uses C < D. If `hash(C) = hash(B)` and `hash(D) = hash(A)`, T1 waits on key(A) then key(B), and T2 waits on key(B) then key(A). That is a deadlock. PostgreSQL detects it, and one side returns 409 `CONFLICT_RETRY`. Money cannot be harmed. A larger risk is a future workflow that sorts differently or forgets to sort. Development would not catch it.

**Smallest correction:** add one helper, for example `FinanceAdvisoryLocks.Accounts(IEnumerable<Guid>)`. It removes duplicate ids, orders by `(Key1, Key2)` and then by id, and returns the lock list. Every movement writer acquires through it. Equal keys need only one acquisition, and repeating it is re-entrant in the same session. Add a unit test for the order and for duplicate removal.

### M3 — Only the workflow enforces the floor and the sequence (confirmed by design; future risk is hypothetical)

**Where:** packet §6–§8. The database does not check P-45 or the ceiling. Unique `(account_id, posting_sequence)` catches a sequence race but does not prevent it.

**Failure:** a later customer-receipt workflow adds a `Movement` without the account lock. Two posts race. One gets a unique violation (23505), which `MapConflict` does not map, so the client sees a 500. If that later workflow also skips the walk, a negative balance can commit.

**Smallest correction:** make one internal Finance operation the only code that creates a movement. That operation takes the locks, assigns the sequence, walks the balances, and adds the row. Add an architecture test in the style of `ReviewedWriteSourceTests` that allows `Movements.Add` only in that file. No database trigger is needed for the floor.

### M4 — The packet's correction consequence depends on an open M3 rule (confirmed text issue)

**Where:** packet §3, final paragraph. finance.md §10, M3 bullet.

The statement "if a later outgoing movement already spent that money … the correction is rejected" is an engineering consequence of P-45 and the walk **only if** the reversal carries the original business date. If a reversal is dated on the day it is recorded, the walk starts from that day. It then fails only when today's destination balance is too small.

**Example:** transfer 1,000 A→B on 2 October. B pays out 1,000 on 3 October and receives 5,000 on 10 October. A reversal dated 2 October drives B to −1,000 on 3–9 October and is rejected. A reversal dated 16 October leaves B at 4,000 and passes.

It is **both**. The rejection under the floor is an engineering consequence. The reversal date, whether both legs must reverse together, and what a user does after a rejection are unresolved M3 rules.

**Smallest correction:** reword the packet in the next task. Any reversal whose walk breaks the floor or ceiling is rejected (P-45). The reversal's business date and the user's remedy belong to M3 and are not decided. Do not record either as approved.

### M5 — Replay and response content need a fixed shape (hypothetical)

**Where:** packet §4 and §9 do not define the transfer response.

**Failure:** if the response includes current balances, a replay after other posts returns different numbers for the same key. Clients and tests then treat that as a mismatch. If the response reuses `AccountResponse`, it could include the responsible employee, which requires `people.view_employees` (`AccountAdministration.cs` 159–167).

**Smallest correction:** the transfer response contains only the transfer facts and committed state:

- id
- source and destination account id, name, and kind
- amount and currency
- business date
- each leg's posting sequence
- recorded time

Balances come from the account reads. Replay and recovery recheck `finance.view_accounts` and `finance.post_account_movements` before rebuilding, as `ReadForActorAsync` does. Recovery for another actor's key returns 404 without account names.

### M6 — The business date must be explicit, and today must be rechecked under the transaction (hypothetical)

**Where:** packet §6 step 1 checks today before the runner only.

**Failure:** a request without a date defaults to today on the server. A retry after midnight in the company time zone fingerprints a different date and returns 422 for a legitimate retry. Separately, a request validated at 23:59:59 could commit the next day with the earlier date. That is harmless for a past date, but the existing account path rechecks anyway.

**Smallest correction:** require `businessOn` in the request and include it in the fingerprint as sent. Include the source and destination in the order sent: A→B is not B→A. Recheck the date inside the command with `context.UtcNow`, as `AccountAdministration.cs` 57–61 does.

### L1 — Walk cost and a simplification (confirmed reasoning)

Under append-only assignment, the staged leg is the last row on its business date D. Rows on D already have lower sequences. The walk therefore reduces to two steps:

- **Prefix:** opening amount plus the signed sum of rows with `business_on <= D`, plus the staged leg. That is one aggregate.
- **Suffix:** the rows with `business_on > D`, in `(business_on, posting_sequence)` order, checking each running balance.

An outgoing leg can only breach the floor, and an incoming leg can only breach the ceiling. Checking both bounds is still cheap. The cost is linear in that account's movements after D. At this company's scale that is acceptable, and no cache is needed.

Add the index `(account_id, business_on, posting_sequence)`. The unique `(account_id, posting_sequence)` index does not serve date order. Put the walk in a pure domain function next to `AccountBalances` so that unit tests can reach the ceiling. Building about 10,000 legs through integration tests to reach the ceiling is not practical.

### L2 — Paging across separate snapshots (confirmed by design)

Each page is its own repeatable-read snapshot. Count, page rows, running balances, and total agree within one response. A backdated transfer committed between page 1 and page 2 shifts rows, so a row can appear twice or be skipped across pages. State this behavior. After the user's own transfer, the UI reloads from page 1. Keyset paging is not required for this checkpoint.

### L3 — Packet and finance.md disagree on movement fields (confirmed text issue)

finance.md §5 lists a note and an idempotency key on each movement. Packet §4 puts the key on the transfer and has no note. The key belongs on the transfer, the command root, and finance.md should say so. Whether a transfer has an optional note is a small product choice. If a note exists, it belongs in the fingerprint.

### L4 — Information only

- A deferred-trigger failure raises at `CommitAsync` and becomes a generic 500. That is correct for an invariant that correct code never breaks. The standard error handler already hides the detail.
- `Caller` permissions are read once per request (`AccountsController.cs` 58–60). A revocation that commits while a transfer request is running is seen on the next request. This is the existing behavior for every slice.
- When non-AMD accounts exist, a movement's currency must equal its account's currency. A composite foreign key to `accounts(id, currency)` can enforce that then. It is not needed while both tables accept only AMD.

## Historical balance examples for tests

Lower bound breached earlier, despite current funds. Source opening 10,000 on 1 October. Outgoing 9,000 on 3 October leaves 1,000. Incoming 100,000 on 12 October leaves 101,000, which is today's balance. A transfer of 5,000 out, dated 2 October, gives 5,000 on 2 October and **−4,000 from 3 to 11 October**. It is rejected, although 101,000 is available today.

Upper bound breached later, by a backdated incoming leg (pure-function test). The destination's balance is 9,999,999,999,999,000 after a movement on 3 October. An outgoing 500,000 on 8 October leaves 9,999,999,999,499,000, which is today's balance. An incoming 2,000 dated 2 October lifts 3 October to **10,000,000,000,001,000**, above the ceiling, so it is rejected. Today's balance plus 2,000 would have fit.

Opening-date boundary. Cash opened 1 October and bank opened 10 October. A transfer dated 5 October is rejected because the bank's opening date is later. A transfer dated 10 October is accepted: the opening amount is the balance at the start of that date.

The three examples in packet §5 were rechecked and their arithmetic is correct.

## Acceptance-test matrix

| # | Scenario | Level | Expected |
|---|---|---|---|
| 1 | Transfer 1,000 from A (5,000) to B (0) | Integration | One transfer and two legs. List and details show 4,000 and 1,000. AMD total unchanged. Account rows unchanged (H1) |
| 2 | Same key, same payload | Integration | Same transfer id. Still one pair. No balances in the response (M5) |
| 3 | Same key, changed amount | Integration | 422. First transfer intact |
| 4 | Fault after the outgoing leg is staged, and after the flush | Integration (fault seam like `IAccountCreateFault`) | 0 transfers, 0 movements, 0 idempotency rows |
| 5 | Direct insert of mismatched legs (amount, account, direction, date), committed | Integration (test-only SQL) | Rejected at commit by the pair trigger (H2) |
| 6 | Direct insert of a third leg, or update or delete of a leg or transfer | Integration | Rejected by the unique key or the seal |
| 7 | Two concurrent outgoing transfers that fit separately and not together | Integration | One commits. The other is rejected by the walk |
| 8 | Concurrent A→B and B→A | Integration | Both finish without deadlock. Sequences are distinct per account |
| 9 | Concurrent same key | Integration | One posts. The other replays or returns 409. Never two pairs |
| 10 | Lock order helper: duplicates and key-then-id order | Unit (M2) | Deterministic list, one entry per key |
| 11 | Backdated lower-bound and same-day examples | Integration | Rejected. Nothing stored |
| 12 | Upper-bound backdated incoming leg | Unit (pure walk) | Rejected |
| 13 | Date before either opening date, date after today in the company zone, missing date | Integration | Rejected. Missing date is not defaulted (M6) |
| 14 | 0, a fraction, a 13-digit amount, non-AMD, same account on both sides | Integration | Rejected and not rounded |
| 15 | Without `finance.post_account_movements`; view only; post only | Integration | 403 to post. A viewer reads both histories |
| 16 | Permission removed, then replay and recovery | Integration | 403 |
| 17 | Another actor's key in recovery | Integration | 404. No account names |
| 18 | Account history over two pages | Integration | Opening shown once and not as a movement. P-46 order. Balance includes rows on other pages |
| 19 | Transaction list with same-date transfers from different sources | Integration | Stable `business_on DESC, id DESC` order across pages (M1) |
| 20 | Obligations, purchases, allocations, prices, and work completion | Integration | Counts and amounts unchanged |
| 21 | Only the internal post operation adds a movement | Unit (architecture, M3) | Passes |

## Business decisions (separate from the engineering fixes)

1. **P-50, immediate transfers only.** Recommend approval with one clarification: record a transfer only when the money left and arrived on the same business date. A bank transfer that leaves on 5 October and arrives on 6 October cannot be shown honestly with one date, so it waits for in-transit handling (Q-20).
2. **P-51, fee-free transfers only.** Recommend approval with the limitation stated plainly. Bank-to-bank and ATM transfers often carry fees. Those transfers cannot be recorded until fees exist as a separate fact (A-FIN-05). The ERP cannot detect a fee the user did not disclose.
3. **P-52, authority.** P-47 already names `finance.post_account_movements` for movement posting in general. If transfers use that code, anyone granted it for transfers will also be able to post customer receipts or supplier payments when those slices reuse it, unless those slices add their own codes. Decide whether transfer authority equals general posting authority. Q-25 stays open.
4. **Confirmation statement (recommended, not approved).** The transfer panel requires the user to confirm that the money has left the source and arrived in the destination on the chosen date, and that no fee was charged. Decide whether that confirmation is only a UI gate or a stored attestation. A stored attestation is not a fee record.
5. **Optional note on a transfer** (L3). Decide whether a transfer carries a free-text note.
6. **Later, not for this checkpoint:** the reversal business date and the remedy when a reversal is rejected (M4) are M3 decisions.

## Out of scope and unchanged

This review does not authorize implementation. It does not amend the decision register or other specifications, and it does not change permissions, migrations, or data. In-transit transfers, fees, corrections, customer and supplier settlement, employee settlements, reconciliation, and foreign currencies remain outside the checkpoint.

## Source paths inspected

- `docs/reviews/finance-movement-foundation.md` §3–§13
- `docs/spec/modules/finance.md` §5, §6, §8, §10
- `docs/spec/03_DECISION_REGISTER.md` P-44…P-52, A-FIN-05, A-FIN-08
- `backend/src/Lithograph.Infrastructure/Platform/CommandRunner.cs` 127–214, 273–287, 317–429
- `backend/src/Lithograph.Infrastructure/Platform/LockHelper.cs` 11–29
- `backend/src/Lithograph.Application/Platform/CommandContracts.cs` 64–67, 192–197, 199–241, 292–311, 318–345
- `backend/src/Lithograph.Infrastructure/Modules/Finance/AccountAdministration.cs` 36–110, 126–151, 191–210
- `backend/src/Lithograph.Domain/Modules/Finance/MoneyAccount.cs` 53–60
- `backend/src/Lithograph.Infrastructure/Platform/TrackedWriteInterceptor.cs` 48–63
- `backend/src/Lithograph.Infrastructure/Persistence/Migrations/20261016101543_AddCashAndBankAccounts.cs` 66–81
- `backend/src/Lithograph.Infrastructure/Persistence/Migrations/20261015052247_SealCalculationResultChildren.cs` 13–55
- `backend/tests/Lithograph.UnitTests/Architecture/ReviewedWriteSourceTests.cs` 5–46
- `backend/tests/Lithograph.UnitTests/Finance/AccountRulesTests.cs` 14–15
- `backend/tests/Lithograph.IntegrationTests/AccountTests.cs` 390–391

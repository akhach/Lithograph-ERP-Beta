using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class TransferTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private const string Today = "2026-10-16";

    [Fact]
    public async Task Transfer_PostsBothLegs_AndAccountReadsIncludeMovements()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var cash = await CreateAccountAsync(director, "Desk cash", "cash", "2026-10-01", "5000");
            var bank = await CreateAccountAsync(director, "City bank", "bank", "2026-10-01", "0");
            var before = await CountsAsync();

            var key = Guid.NewGuid();
            var transfer = await CreateTransferAsync(director, cash.Id, bank.Id, "1000", Today, key, "Petty cash move");
            var raw = await director.GetStringAsync($"/api/finance/transfers/{transfer.Id}", TestContext.Current.CancellationToken);
            Assert.Equal(TransferRules.Declaration, transfer.Declaration);
            Assert.Equal("Petty cash move", transfer.Note);
            Assert.Equal("1000", transfer.Amount);
            Assert.Equal("AMD", transfer.Currency);
            Assert.Equal(Today, transfer.BusinessOn);
            Assert.Equal(1, transfer.SourcePostingSequence);
            Assert.Equal(1, transfer.DestinationPostingSequence);
            Assert.Equal(cash.Id, transfer.SourceAccountId);
            Assert.Equal(bank.Id, transfer.DestinationAccountId);
            Assert.DoesNotContain("balance", raw, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("responsibleEmployee", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("revenue", raw, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("expense", raw, StringComparison.OrdinalIgnoreCase);

            var listed = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal("5000", listed!.BalanceTotal);
            Assert.Equal("4000", listed.Accounts.Single(account => account.Id == cash.Id).Balance);
            Assert.Equal("1000", listed.Accounts.Single(account => account.Id == bank.Id).Balance);
            var searched = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50&search=Desk%20cash", TestContext.Current.CancellationToken);
            Assert.Equal(1, searched!.TotalCount);
            Assert.Equal("4000", searched.BalanceTotal);

            var cashHistory = await HistoryAsync(director, cash.Id);
            var bankHistory = await HistoryAsync(director, bank.Id);
            Assert.Equal("5000", cashHistory.OpeningAmount);
            Assert.Equal("4000", cashHistory.Balance);
            Assert.Equal("Transfer out", cashHistory.Entries.Single().Label);
            Assert.Equal(transfer.Id, cashHistory.Entries.Single().TransferId);
            Assert.Equal("Transfer in", bankHistory.Entries.Single().Label);
            Assert.Equal("Desk cash", bankHistory.Entries.Single().CounterpartyAccountName);
            Assert.Equal(2, await CountAsync("finance.movements"));
            Assert.Equal(1, await CountAsync("finance.transfers"));
            await AssertUnchangedAsync(before, cash.Id, 5000m);

            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.AccountReadFault.ArmLock(entered, release.Task);
            try
            {
                var listing = director.GetAsync("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                await CreateTransferAsync(director, cash.Id, bank.Id, "100", Today, Guid.NewGuid(), null);
                release.TrySetResult();
                var during = await ReadAccountsAsync(await listing);
                Assert.Equal("5000", during.BalanceTotal);
                Assert.Equal("4000", during.Accounts.Single(account => account.Id == cash.Id).Balance);
                Assert.Equal("1000", during.Accounts.Single(account => account.Id == bank.Id).Balance);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.AccountReadFault.Clear();
            }

            var after = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal("3900", after!.Accounts.Single(account => account.Id == cash.Id).Balance);
            Assert.Equal("1100", after.Accounts.Single(account => account.Id == bank.Id).Balance);
            Assert.Equal("5000", after.BalanceTotal);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.AccountReadFault.Clear();
        }
    }

    [Fact]
    public async Task Transfer_RollsBackReplaysRecovers_AndStopsWhenPermissionIsGone()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInAsync("director");
            var cash = await CreateAccountAsync(director, "Desk cash", "cash", Today, "80");
            var bank = await CreateAccountAsync(director, "City bank", "bank", Today, "0");
            var failedKey = Guid.NewGuid();
            fixture.Factory.TransferFault.AfterOutgoing = 1;
            var failed = await PostTransferAsync(director, cash.Id, bank.Id, "20", Today, failedKey, null);
            await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.TransferFault.Clear();
            Assert.Equal(0, await CountAsync("finance.transfers"));
            Assert.Equal(0, await CountAsync("finance.movements"));
            Assert.Equal(0, await CountAsync("platform.idempotency_records", failedKey));

            var saved = await CreateTransferAsync(director, cash.Id, bank.Id, "20", Today, failedKey, null);
            var replay = await CreateTransferAsync(director, cash.Id, bank.Id, "20", Today, failedKey, null);
            Assert.Equal(saved.Id, replay.Id);
            var changed = await PostTransferAsync(director, cash.Id, bank.Id, "21", Today, failedKey, null);
            await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            Assert.Equal(1, await CountAsync("finance.transfers"));
            Assert.Equal(2, await CountAsync("finance.movements"));

            var recovered = await director.GetStringAsync($"/api/finance/transfers/recoveries/{failedKey}", TestContext.Current.CancellationToken);
            Assert.Contains(saved.Id.ToString(), recovered, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("balance", recovered, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("responsibleEmployee", recovered, StringComparison.Ordinal);

            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid IdOf(string code) => permissions.Single(permission => permission.Code == code).Id;
            var view = IdOf(PermissionCatalog.ViewAccountsCode);
            var transfer = IdOf(PermissionCatalog.TransferBetweenAccountsCode);
            var manage = IdOf(PermissionCatalog.ManageAccountsCode);
            var viewerRole = await CreateRoleAsync(director, "Account viewer", [view]);
            await CreateUserAsync(director, "viewer", [viewerRole]);
            await CreateUserAsync(director, "mover", [await CreateRoleAsync(director, "Mover", [view, transfer])]);
            await CreateUserAsync(director, "transferonly", [await CreateRoleAsync(director, "Transfer only", [transfer])]);
            await CreateUserAsync(director, "manager", [await CreateRoleAsync(director, "Manager", [view, manage])]);
            using var viewer = await SignedInAsync("viewer");
            using var mover = await SignedInAsync("mover");
            using var transferOnly = await SignedInAsync("transferonly");
            using var manager = await SignedInAsync("manager");

            await AuthClient.AssertErrorAsync(await PostTransferAsync(viewer, cash.Id, bank.Id, "1", Today, Guid.NewGuid(), null), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostTransferAsync(transferOnly, cash.Id, bank.Id, "1", Today, Guid.NewGuid(), null), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostTransferAsync(manager, cash.Id, bank.Id, "1", Today, Guid.NewGuid(), null), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var viewerHistory = await HistoryAsync(viewer, cash.Id);
            var viewerOther = await HistoryAsync(viewer, bank.Id);
            Assert.Equal("Transfer out", viewerHistory.Entries.Single().Label);
            Assert.Equal("Transfer in", viewerOther.Entries.Single().Label);
            Assert.DoesNotContain(PermissionCatalog.All, definition => definition.Code == AccountRules.PostMovementsCode);

            var moverKey = Guid.NewGuid();
            var moverTransfer = await CreateTransferAsync(mover, cash.Id, bank.Id, "5", Today, moverKey, null);
            var foreign = await director.GetAsync($"/api/finance/transfers/recoveries/{moverKey}", TestContext.Current.CancellationToken);
            var foreignBody = await foreign.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            Assert.DoesNotContain("Desk cash", foreignBody, StringComparison.Ordinal);
            Assert.DoesNotContain("City bank", foreignBody, StringComparison.Ordinal);
            var visible = await viewer.GetFromJsonAsync<TransferBody>($"/api/finance/transfers/{moverTransfer.Id}", TestContext.Current.CancellationToken);
            Assert.Equal(moverTransfer.Id, visible!.Id);

            Guid moverId;
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                moverId = await db.Users.Where(user => user.Username == "mover").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
            }

            var demote = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{moverId}", new
            {
                username = "mover",
                isActive = true,
                roleIds = new[] { viewerRole },
            });
            Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
            await AuthClient.AssertErrorAsync(await PostTransferAsync(mover, cash.Id, bank.Id, "5", Today, moverKey, null), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await mover.GetAsync($"/api/finance/transfers/recoveries/{moverKey}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.Equal(2, await CountAsync("finance.transfers"));

            var raceKey = Guid.NewGuid();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.TransferFault.ArmLock(entered, release.Task);
            try
            {
                var first = PostTransferAsync(director, cash.Id, bank.Id, "10", Today, raceKey, null);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var waiting = await PostTransferAsync(second, cash.Id, bank.Id, "10", Today, raceKey, null);
                await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
                release.TrySetResult();
                var committed = await ReadTransferAsync(await first);
                Assert.Equal(committed.Id, (await director.GetFromJsonAsync<TransferBody>($"/api/finance/transfers/recoveries/{raceKey}", TestContext.Current.CancellationToken))!.Id);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.TransferFault.Clear();
            }

            Assert.Equal(3, await CountAsync("finance.transfers"));
            Assert.Equal(6, await CountAsync("finance.movements"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.TransferFault.Clear();
        }
    }

    [Fact]
    public async Task Transfer_RejectsUnconfirmedDatesBoundsAndUnsupportedMoney()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var early = await CreateAccountAsync(director, "Early cash", "cash", "2026-10-01", "10000");
            var later = await CreateAccountAsync(director, "Later bank", "bank", "2026-10-10", "0");
            var rich = await CreateAccountAsync(director, "Rich cash", "cash", "2026-10-01", "100000");

            await RejectAsync(director, early.Id, early.Id, "1", Today, true, "AMD", "destinationAccountId");
            await RejectAsync(director, early.Id, later.Id, "1.5", Today, true, "AMD", "amount");
            await RejectAsync(director, early.Id, later.Id, "0", Today, true, "AMD", "amount");
            await RejectAsync(director, early.Id, later.Id, "1000000000000", Today, true, "AMD", "amount");
            await RejectAsync(director, early.Id, later.Id, "1", Today, true, "USD", "currency");
            await RejectAsync(director, early.Id, later.Id, "1", Today, true, null, "currency");
            await RejectAsync(director, early.Id, later.Id, "1", null, true, "AMD", "businessOn");
            await RejectAsync(director, early.Id, later.Id, "1", "2026-10-17", true, "AMD", "businessOn");
            await RejectAsync(director, early.Id, later.Id, "1", "2026-10-05", true, "AMD", "businessOn");
            await RejectAsync(director, early.Id, later.Id, "1", Today, false, "AMD", "completionDeclared");
            await RejectAsync(director, early.Id, later.Id, "1", Today, null, "AMD", "completionDeclared");
            var noteKey = Guid.NewGuid();
            var longNote = await PostTransferAsync(director, early.Id, later.Id, "1", "2026-10-10", noteKey, new string('n', 501));
            var noteError = await AuthClient.AssertErrorAsync(longNote, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal("note", noteError.Errors!.Keys.Single());
            Assert.Equal(0, await CountAsync("finance.transfers"));
            Assert.Equal(0, await CountAsync("platform.idempotency_records", noteKey));

            var allowed = await CreateTransferAsync(director, early.Id, later.Id, "1", "2026-10-10", Guid.NewGuid(), null);
            Assert.Equal("2026-10-10", allowed.BusinessOn);

            await CreateTransferAsync(director, early.Id, rich.Id, "9000", "2026-10-03", Guid.NewGuid(), null);
            await CreateTransferAsync(director, rich.Id, early.Id, "100000", "2026-10-12", Guid.NewGuid(), null);
            var backdated = await PostTransferAsync(director, early.Id, rich.Id, "5000", "2026-10-02", Guid.NewGuid(), null);
            var breach = await AuthClient.AssertErrorAsync(backdated, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(TransferRules.BelowZeroMessage, breach.Errors!["sourceAccountId"][0], StringComparison.Ordinal);
            Assert.Equal(3, await CountAsync("finance.transfers"));

            var sameDayFirst = await CreateTransferAsync(director, later.Id, rich.Id, "1", "2026-10-10", Guid.NewGuid(), null);
            var sameDaySecond = await CreateTransferAsync(director, rich.Id, later.Id, "1", "2026-10-10", Guid.NewGuid(), null);
            var history = await HistoryAsync(director, later.Id);
            Assert.Equal([sameDayFirst.Id, sameDaySecond.Id], history.Entries.Select(entry => entry.TransferId).TakeLast(2).ToArray());
            Assert.True(history.Entries[^2].PostingSequence < history.Entries[^1].PostingSequence);

            var current = await director.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/{early.Id}", TestContext.Current.CancellationToken);
            Assert.Equal("100999", current!.Balance);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Database_RejectsAPartialPair_AndSealsTheCommittedPair()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var source = await CreateAccountAsync(director, "Source cash", "cash", Today, "0");
            var destination = await CreateAccountAsync(director, "Destination bank", "bank", Today, "0");
            Guid actorId;
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                actorId = await db.Users.Where(user => user.Username == "director").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
            }

            await AssertPairRejectedAsync(actorId, source.Id, destination.Id, "none");
            await AssertPairRejectedAsync(actorId, source.Id, destination.Id, "one");
            await AssertPairRejectedAsync(actorId, source.Id, destination.Id, "amount");
            await AssertPairRejectedAsync(actorId, source.Id, destination.Id, "swapped");
            await AssertPairRejectedAsync(actorId, source.Id, destination.Id, "date");
            Assert.Equal(0, await CountAsync("finance.transfers"));
            Assert.Equal(0, await CountAsync("finance.movements"));

            var transferId = Guid.CreateVersion7();
            var outgoingId = Guid.CreateVersion7();
            var incomingId = Guid.CreateVersion7();
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
                await InsertTransferAsync(db, transferId, source.Id, destination.Id, 10m, new DateOnly(2026, 10, 16), actorId);
                await InsertMovementAsync(db, outgoingId, source.Id, transferId, "out", 10m, new DateOnly(2026, 10, 16), 1, actorId);
                await InsertMovementAsync(db, incomingId, destination.Id, transferId, "in", 10m, new DateOnly(2026, 10, 16), 1, actorId);
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }

            await using var check = fixture.Factory.Services.CreateAsyncScope();
            var sealedDb = check.ServiceProvider.GetRequiredService<LithographDbContext>();
            var updatedMovement = await Assert.ThrowsAsync<PostgresException>(() => sealedDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE finance.movements SET amount = 11 WHERE id = {outgoingId}",
                TestContext.Current.CancellationToken));
            Assert.Contains("cannot be changed or deleted", updatedMovement.MessageText, StringComparison.Ordinal);
            var updatedTransfer = await Assert.ThrowsAsync<PostgresException>(() => sealedDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE finance.transfers SET note = {"changed"} WHERE id = {transferId}",
                TestContext.Current.CancellationToken));
            Assert.Contains("cannot be changed or deleted", updatedTransfer.MessageText, StringComparison.Ordinal);
            var deleted = await Assert.ThrowsAsync<PostgresException>(() => sealedDb.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM finance.transfers WHERE id = {transferId}",
                TestContext.Current.CancellationToken));
            Assert.Contains("cannot be changed or deleted", deleted.MessageText, StringComparison.Ordinal);
            var extra = await Assert.ThrowsAsync<PostgresException>(() => sealedDb.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.movements (
                    id, account_id, transfer_id, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
                VALUES (
                    {Guid.CreateVersion7()}, {source.Id}, {transferId}, {"out"}, {"internal_transfer"}, {10m}, {"AMD"}, {new DateOnly(2026, 10, 16)}, {2}, {actorId}, {DateTimeOffset.UnixEpoch})
                """,
                TestContext.Current.CancellationToken));
            Assert.Contains("finance_movements_transfer_direction_uq", extra.MessageText, StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.transfers"));
            Assert.Equal(2, await CountAsync("finance.movements"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Transfer_SerializesConcurrentOutgoingAndOppositeTransfers()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInAsync("director");
            var source = await CreateAccountAsync(director, "Shared cash", "cash", Today, "1000");
            var firstDestination = await CreateAccountAsync(director, "Bank one", "bank", Today, "0");
            var secondDestination = await CreateAccountAsync(director, "Bank two", "bank", Today, "0");

            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.TransferFault.ArmLock(entered, release.Task);
            HttpResponseMessage firstResponse;
            HttpResponseMessage secondResponse;
            try
            {
                var first = PostTransferAsync(director, source.Id, firstDestination.Id, "800", Today, Guid.NewGuid(), null);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var waiting = PostTransferAsync(second, source.Id, secondDestination.Id, "800", Today, Guid.NewGuid(), null);
                await Task.Delay(TimeSpan.FromMilliseconds(400), TestContext.Current.CancellationToken);
                release.TrySetResult();
                firstResponse = await first;
                secondResponse = await waiting;
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.TransferFault.Clear();
            }

            var responses = new[] { firstResponse, secondResponse };
            Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
            var rejected = responses.Single(response => response.StatusCode != HttpStatusCode.OK);
            var error = await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(TransferRules.BelowZeroMessage, error.Errors!["sourceAccountId"][0], StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.transfers"));
            var shared = await director.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/{source.Id}", TestContext.Current.CancellationToken);
            Assert.Equal("200", shared!.Balance);

            var left = await CreateAccountAsync(director, "Left cash", "cash", Today, "500");
            var right = await CreateAccountAsync(director, "Right bank", "bank", Today, "500");
            var oppositeEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var oppositeRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.TransferFault.ArmLock(oppositeEntered, oppositeRelease.Task);
            try
            {
                var forward = PostTransferAsync(director, left.Id, right.Id, "100", Today, Guid.NewGuid(), null);
                await oppositeEntered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var backward = PostTransferAsync(second, right.Id, left.Id, "100", Today, Guid.NewGuid(), null);
                await Task.Delay(TimeSpan.FromMilliseconds(400), TestContext.Current.CancellationToken);
                oppositeRelease.TrySetResult();
                Assert.Equal(HttpStatusCode.OK, (await forward).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await backward).StatusCode);
            }
            finally
            {
                oppositeRelease.TrySetResult();
                fixture.Factory.TransferFault.Clear();
            }

            var leftHistory = await HistoryAsync(director, left.Id);
            var rightHistory = await HistoryAsync(director, right.Id);
            Assert.Equal([1, 2], leftHistory.Entries.Select(entry => entry.PostingSequence).Order().ToArray());
            Assert.Equal([1, 2], rightHistory.Entries.Select(entry => entry.PostingSequence).Order().ToArray());
            Assert.Equal("500", (await director.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/{left.Id}", TestContext.Current.CancellationToken))!.Balance);
            Assert.Equal("500", (await director.GetFromJsonAsync<AccountBody>($"/api/finance/accounts/{right.Id}", TestContext.Current.CancellationToken))!.Balance);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.TransferFault.Clear();
        }
    }

    [Fact]
    public async Task Transfer_PagesHistoryAndTransactionsWithoutChangingOtherMoney()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var cash = await CreateAccountAsync(director, "Paged cash", "cash", "2026-10-01", "100");
            var bank = await CreateAccountAsync(director, "Paged bank", "bank", "2026-10-01", "1");
            var before = await CountsAsync();
            var sameDay = new List<Guid>();
            for (var index = 0; index < 51; index++)
            {
                var posted = await CreateTransferAsync(director, cash.Id, bank.Id, "1", Today, Guid.NewGuid(), null);
                sameDay.Add(posted.Id);
            }

            var earlier = await CreateTransferAsync(director, bank.Id, cash.Id, "1", "2026-10-10", Guid.NewGuid(), null);
            var firstHistory = await HistoryAsync(director, cash.Id, 1);
            var secondHistory = await HistoryAsync(director, cash.Id, 2);
            Assert.Equal("100", firstHistory.OpeningAmount);
            Assert.Equal("50", firstHistory.Balance);
            Assert.Equal("50", secondHistory.Balance);
            Assert.Equal(52, firstHistory.TotalCount);
            Assert.Equal(50, firstHistory.Entries.Length);
            Assert.Equal(2, secondHistory.Entries.Length);
            Assert.Equal(earlier.Id, firstHistory.Entries[0].TransferId);
            Assert.Equal("Transfer in", firstHistory.Entries[0].Label);
            Assert.DoesNotContain(firstHistory.Entries, entry => entry.Label is "Opening" or "Revenue" or "Expense");
            Assert.Equal(sameDay[49], secondHistory.Entries[0].TransferId);
            Assert.Equal(sameDay[50], secondHistory.Entries[1].TransferId);

            var firstPage = await director.GetFromJsonAsync<TransferPage>("/api/finance/transfers?page=1&pageSize=50", TestContext.Current.CancellationToken);
            var secondPage = await director.GetFromJsonAsync<TransferPage>("/api/finance/transfers?page=2&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal(52, firstPage!.TotalCount);
            Assert.Equal(50, firstPage.Transfers.Length);
            Assert.All(firstPage.Transfers, transfer => Assert.Equal(Today, transfer.BusinessOn));
            Assert.Equal(sameDay[50], firstPage.Transfers[0].Id);
            Assert.Equal(sameDay[1], firstPage.Transfers[49].Id);
            Assert.Equal(sameDay[0], secondPage!.Transfers[0].Id);
            Assert.Equal(earlier.Id, secondPage.Transfers[1].Id);
            Assert.Equal("2026-10-10", secondPage.Transfers[1].BusinessOn);
            await AssertUnchangedAsync(before, cash.Id, 100m);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private async Task AssertPairRejectedAsync(Guid actorId, Guid sourceId, Guid destinationId, string shape)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var transferId = Guid.CreateVersion7();
        var date = new DateOnly(2026, 10, 16);
        await InsertTransferAsync(db, transferId, sourceId, destinationId, 10m, date, actorId);
        if (shape is "one" or "amount" or "swapped" or "date")
        {
            var outgoingAccount = shape == "swapped" ? destinationId : sourceId;
            var incomingAccount = shape == "swapped" ? sourceId : destinationId;
            var incomingAmount = shape == "amount" ? 11m : 10m;
            var incomingDate = shape == "date" ? new DateOnly(2026, 10, 15) : date;
            await InsertMovementAsync(db, Guid.CreateVersion7(), outgoingAccount, transferId, "out", 10m, date, 1, actorId);
            if (shape != "one")
            {
                await InsertMovementAsync(db, Guid.CreateVersion7(), incomingAccount, transferId, "in", incomingAmount, incomingDate, 1, actorId);
            }
        }

        Exception? exception = null;
        try
        {
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }
        catch (Exception ex)
        {
            exception = ex;
            try
            {
                await transaction.RollbackAsync(TestContext.Current.CancellationToken);
            }
            catch (Exception)
            {
            }
        }

        Assert.NotNull(exception);
        Assert.Contains("matching outgoing", ExceptionText(exception!), StringComparison.Ordinal);
    }

    private static async Task InsertTransferAsync(
        LithographDbContext db,
        Guid transferId,
        Guid sourceId,
        Guid destinationId,
        decimal amount,
        DateOnly businessOn,
        Guid actorId)
    {
        var declaration = TransferRules.Declaration;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.transfers (
                id, source_account_id, destination_account_id, amount, currency, business_on, note, declaration, actor_user_id, idempotency_key, recorded_at)
            VALUES (
                {transferId}, {sourceId}, {destinationId}, {amount}, {"AMD"}, {businessOn}, {(string?)null}, {declaration}, {actorId}, {Guid.CreateVersion7()}, {DateTimeOffset.UnixEpoch})
            """,
            TestContext.Current.CancellationToken);
    }

    private static async Task InsertMovementAsync(
        LithographDbContext db,
        Guid movementId,
        Guid accountId,
        Guid transferId,
        string direction,
        decimal amount,
        DateOnly businessOn,
        int sequence,
        Guid actorId)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.movements (
                id, account_id, transfer_id, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
            VALUES (
                {movementId}, {accountId}, {transferId}, {direction}, {"internal_transfer"}, {amount}, {"AMD"}, {businessOn}, {sequence}, {actorId}, {DateTimeOffset.UnixEpoch})
            """,
            TestContext.Current.CancellationToken);
    }

    private static string ExceptionText(Exception exception)
    {
        var text = exception.Message;
        for (var inner = exception.InnerException; inner is not null; inner = inner.InnerException)
        {
            text += " " + inner.Message;
        }

        return text;
    }

    private async Task AssertUnchangedAsync(MoneyCounts before, Guid accountId, decimal opening)
    {
        var after = await CountsAsync();
        Assert.Equal(before, after);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(opening, await db.Accounts.Where(account => account.Id == accountId).Select(account => account.OpeningAmount).SingleAsync(TestContext.Current.CancellationToken));
    }

    private async Task<MoneyCounts> CountsAsync()
    {
        return new MoneyCounts(
            await CountAsync("finance.obligations"),
            await CountAsync("finance.obligation_adjustments"),
            await CountAsync("purchasing.purchases"),
            await CountAsync("purchasing.cost_allocations"),
            await CountAsync("purchasing.purchase_supplier_prices"),
            await CountAsync("work.orders"),
            await CountAsync("work.agreed_price_versions"));
    }

    private async Task RejectAsync(
        HttpClient client,
        Guid sourceId,
        Guid destinationId,
        string amount,
        string? businessOn,
        bool? confirmed,
        string? currency,
        string field)
    {
        var response = await PostTransferAsync(client, sourceId, destinationId, amount, businessOn, Guid.NewGuid(), null, confirmed, currency);
        var error = await AuthClient.AssertErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(field, error.Errors!.Keys.Single());
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, (await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username)
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = username == "director" ? Password : ClerkPassword })).StatusCode);
        return client;
    }

    private static async Task<AccountBody> CreateAccountAsync(HttpClient client, string name, string kind, string openingOn, string amount)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(),
            name,
            kind,
            currency = "AMD",
            openingAmount = amount,
            openingOn,
            responsibleEmployeeId = (Guid?)null,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<AccountBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<TransferBody> CreateTransferAsync(
        HttpClient client,
        Guid sourceId,
        Guid destinationId,
        string amount,
        string businessOn,
        Guid key,
        string? note)
    {
        var response = await PostTransferAsync(client, sourceId, destinationId, amount, businessOn, key, note);
        return await ReadTransferAsync(response);
    }

    private static async Task<TransferBody> ReadTransferAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<TransferBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<AccountPage> ReadAccountsAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<AccountPage>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostTransferAsync(
        HttpClient client,
        Guid sourceId,
        Guid destinationId,
        string amount,
        string? businessOn,
        Guid key,
        string? note,
        bool? confirmed = true,
        string? currency = "AMD") =>
        AuthClient.PostAsync(client, "/api/finance/transfers", new
        {
            idempotencyKey = key,
            sourceAccountId = sourceId,
            destinationAccountId = destinationId,
            amount,
            currency,
            businessOn,
            note,
            completionDeclared = confirmed,
        });

    private static async Task<HistoryBody> HistoryAsync(HttpClient client, Guid accountId, int page = 1)
    {
        var response = await client.GetAsync($"/api/finance/accounts/{accountId}/history?page={page}&pageSize=50", TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<HistoryBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<IdBody>(TestContext.Current.CancellationToken))!.Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        Assert.DoesNotContain(ClerkPassword, json, StringComparison.Ordinal);
    }

    private Task<int> CountAsync(string table) => CountAsync(table, null);

    private async Task<int> CountAsync(string table, Guid? idempotencyKey)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = idempotencyKey is null
            ? $"SELECT COUNT(*) FROM {table}"
            : $"SELECT COUNT(*) FROM {table} WHERE idempotency_key = @key";
        if (idempotencyKey is Guid key)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "key";
            parameter.Value = key;
            command.Parameters.Add(parameter);
        }

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed record MoneyCounts(
        int Obligations,
        int Adjustments,
        int Purchases,
        int Allocations,
        int SupplierPrices,
        int Orders,
        int AgreedPrices);

    private sealed record AccountBody(Guid Id, string Name, string OpeningAmount, string Balance);

    private sealed record AccountPage(AccountBody[] Accounts, string BalanceTotal, int TotalCount);

    private sealed record TransferBody(
        Guid Id,
        Guid SourceAccountId,
        Guid DestinationAccountId,
        string Amount,
        string Currency,
        string BusinessOn,
        string? Note,
        string Declaration,
        int SourcePostingSequence,
        int DestinationPostingSequence);

    private sealed record TransferPage(TransferBody[] Transfers, int TotalCount);

    private sealed record HistoryEntry(Guid Id, Guid TransferId, string Label, int PostingSequence, string CounterpartyAccountName);

    private sealed record HistoryBody(string OpeningAmount, string Balance, HistoryEntry[] Entries, int TotalCount);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record IdBody(Guid Id);
}

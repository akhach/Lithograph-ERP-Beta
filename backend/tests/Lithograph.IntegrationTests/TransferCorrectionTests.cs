using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class TransferCorrectionTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private const string Today = "2026-10-16";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Correction_VoidsOnce_ReplacesAChain_AndDoesNotReviveAnAncestor()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var before = await CountsAsync();
            var voidCash = await CreateAccountAsync(director, "Void cash", "cash", "2026-10-01", "10000");
            var voidBank = await CreateAccountAsync(director, "Void bank", "bank", "2026-10-01", "0");
            var chainCash = await CreateAccountAsync(director, "Chain cash", "cash", "2026-10-01", "20000");
            var chainBank = await CreateAccountAsync(director, "Chain bank", "bank", "2026-10-01", "0");
            var chainPetty = await CreateAccountAsync(director, "Chain petty", "cash", "2026-10-01", "0");

            var erroneous = await CreateTransferAsync(director, voidCash.Id, voidBank.Id, "1000", Today);
            var voided = await CreateCorrectionAsync(director, Guid.NewGuid(), "void", erroneous.Id, null, null, null, null, null, "This transfer should not exist.");
            Assert.Equal(CorrectionRules.Void, voided.Action);
            Assert.Equal(CorrectionRules.Declaration, voided.Declaration);
            Assert.Equal("voided", voided.Effect);
            Assert.Equal(erroneous.Id, voided.RootTransferId);
            Assert.Contains(voided.AffectedAccounts, account => account.Id == voidCash.Id);
            Assert.Contains(voided.AffectedAccounts, account => account.Id == voidBank.Id);
            Assert.Equal("10000", (await HistoryAsync(director, voidCash.Id)).Balance);
            Assert.Equal(0, (await HistoryAsync(director, voidCash.Id)).TotalCount);
            Assert.Equal("0", (await HistoryAsync(director, voidBank.Id)).Balance);
            await AssertBalanceAsync(director, voidCash.Id, "10000");
            await AssertBalanceAsync(director, voidBank.Id, "0");

            var secondVoid = await PostCorrectionAsync(director, Guid.NewGuid(), "void", erroneous.Id, null, null, null, null, null, "Again");
            var stale = await AuthClient.AssertErrorAsync(secondVoid, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal("targetTransferId", stale.Errors!.Keys.Single());
            Assert.Equal(CorrectionRules.StaleTargetMessage, stale.Errors["targetTransferId"][0]);
            var voidTarget = await PostCorrectionAsync(director, Guid.NewGuid(), "void", null, voided.Id, null, null, null, null, "The void is not a transfer.");
            var voidedTarget = await AuthClient.AssertErrorAsync(voidTarget, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(CorrectionRules.VoidTargetMessage, voidedTarget.Errors!["targetCorrectionId"][0]);
            Assert.Equal(1, await CountAsync("finance.transfer_corrections"));
            Assert.Equal(2, await CountLegsAsync(erroneous.Id));

            var original = await ReadTransferAsync(director, erroneous.Id);
            Assert.Equal("1000", original.Amount);
            Assert.Equal("voided", original.Effect);
            Assert.Null(original.CorrectionTargetId);
            Assert.Null(original.CorrectionTargetKind);
            var voidLink = Assert.Single(original.Chain);
            Assert.Equal(voided.Id, voidLink.Id);
            Assert.Equal(CorrectionRules.Void, voidLink.Action);
            Assert.False(voidLink.Current);

            var wrong = await CreateTransferAsync(director, chainCash.Id, chainBank.Id, "5000", "2026-10-02");
            var replaced = await CreateCorrectionAsync(
                director,
                Guid.NewGuid(),
                "replace",
                wrong.Id,
                null,
                chainCash.Id,
                chainPetty.Id,
                "4000",
                "2026-10-10",
                "Wrong amount, account, and date.");
            Assert.Equal("replaced", replaced.Effect);
            Assert.Equal("4000", replaced.Amount);
            Assert.Equal("2026-10-10", replaced.BusinessOn);
            Assert.Equal(wrong.Id, replaced.RootTransferId);
            Assert.Contains(replaced.AffectedAccounts, account => account.Id == chainBank.Id);
            Assert.Contains(replaced.AffectedAccounts, account => account.Id == chainPetty.Id);
            await AssertBalanceAsync(director, chainCash.Id, "16000");
            await AssertBalanceAsync(director, chainBank.Id, "0");
            await AssertBalanceAsync(director, chainPetty.Id, "4000");
            var bankHistory = await HistoryAsync(director, chainBank.Id);
            Assert.Equal(0, bankHistory.TotalCount);
            Assert.Equal("0", bankHistory.Balance);
            var pettyHistory = await HistoryAsync(director, chainPetty.Id);
            var pettyEntry = Assert.Single(pettyHistory.Entries);
            Assert.Equal(wrong.Id, pettyEntry.TransferId);
            Assert.Equal("Transfer in", pettyEntry.Label);
            Assert.Equal("4000", pettyEntry.Amount);
            Assert.Equal("2026-10-10", pettyEntry.BusinessOn);
            Assert.Equal(1, pettyEntry.PostingSequence);
            Assert.Equal("4000", pettyEntry.BalanceAfter);
            Assert.Equal("Chain cash", pettyEntry.CounterpartyAccountName);
            var cashHistory = await HistoryAsync(director, chainCash.Id);
            var cashEntry = Assert.Single(cashHistory.Entries);
            Assert.Equal("Transfer out", cashEntry.Label);
            Assert.Equal("4000", cashEntry.Amount);
            Assert.Equal("2026-10-10", cashEntry.BusinessOn);
            Assert.Equal(3, cashEntry.PostingSequence);
            Assert.Equal("16000", cashEntry.BalanceAfter);

            var recorded = await ReadTransferAsync(director, wrong.Id);
            Assert.Equal("5000", recorded.Amount);
            Assert.Equal("2026-10-02", recorded.BusinessOn);
            Assert.Equal("replaced", recorded.Effect);
            Assert.Equal(replaced.Id, recorded.CorrectionTargetId);
            Assert.Equal("correction", recorded.CorrectionTargetKind);
            Assert.Equal("4000", Assert.Single(recorded.Chain).Amount);
            Assert.True(recorded.Chain[0].Current);
            var correctOriginal = await PostCorrectionAsync(director, Guid.NewGuid(), "void", wrong.Id, null, null, null, null, null, "The original is no longer current.");
            var originalStale = await AuthClient.AssertErrorAsync(correctOriginal, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(CorrectionRules.StaleTargetMessage, originalStale.Errors!["targetTransferId"][0]);

            var again = await CreateCorrectionAsync(
                director,
                Guid.NewGuid(),
                "replace",
                null,
                replaced.Id,
                chainCash.Id,
                chainPetty.Id,
                "3000",
                "2026-10-10",
                "The corrected amount was still wrong.");
            await AssertBalanceAsync(director, chainCash.Id, "17000");
            await AssertBalanceAsync(director, chainBank.Id, "0");
            await AssertBalanceAsync(director, chainPetty.Id, "3000");
            var currentPetty = Assert.Single((await HistoryAsync(director, chainPetty.Id)).Entries);
            Assert.Equal("3000", currentPetty.Amount);
            Assert.Equal(1, currentPetty.PostingSequence);
            Assert.Equal("3000", currentPetty.BalanceAfter);
            var correctFirst = await PostCorrectionAsync(director, Guid.NewGuid(), "void", null, replaced.Id, null, null, null, null, "That replacement was superseded.");
            var firstStale = await AuthClient.AssertErrorAsync(correctFirst, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(CorrectionRules.StaleTargetMessage, firstStale.Errors!["targetCorrectionId"][0]);

            var terminated = await CreateCorrectionAsync(director, Guid.NewGuid(), "void", null, again.Id, null, null, null, null, "The replacement should not have been recorded.");
            Assert.Equal("voided", terminated.Effect);
            await AssertBalanceAsync(director, chainCash.Id, "20000");
            await AssertBalanceAsync(director, chainBank.Id, "0");
            await AssertBalanceAsync(director, chainPetty.Id, "0");
            Assert.Equal(0, (await HistoryAsync(director, chainCash.Id)).TotalCount);
            Assert.Equal(0, (await HistoryAsync(director, chainBank.Id)).TotalCount);
            Assert.Equal(0, (await HistoryAsync(director, chainPetty.Id)).TotalCount);
            var chain = await ReadTransferAsync(director, wrong.Id);
            Assert.Equal("5000", chain.Amount);
            Assert.Equal("2026-10-02", chain.BusinessOn);
            Assert.Equal(chainCash.Id, chain.SourceAccountId);
            Assert.Equal(chainBank.Id, chain.DestinationAccountId);
            Assert.Equal("voided", chain.Effect);
            Assert.Null(chain.CorrectionTargetId);
            Assert.Equal(3, chain.Chain.Length);
            Assert.All(chain.Chain, link => Assert.False(link.Current));
            Assert.Equal(CorrectionRules.Void, chain.Chain[2].Action);
            Assert.Equal(2, await CountLegsAsync(wrong.Id));
            Assert.Equal(4, await CountAsync("finance.transfer_corrections"));

            var listed = await director.GetFromJsonAsync<TransferPage>("/api/finance/transfers?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal(2, listed!.TotalCount);
            await AssertTotalsMatchOpeningsAsync(director);
            await AssertUnchangedAsync(before, voidCash.Id, 10000m);
            await AssertUnchangedAsync(before, chainCash.Id, 20000m);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Correction_AcceptsTheLaterOutgoing_AndRejectsAnInvalidEffectiveHistory()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var before = await CountsAsync();
            var laterCash = await CreateAccountAsync(director, "Later cash", "cash", "2026-10-01", "10000");
            var laterBank = await CreateAccountAsync(director, "Later bank", "bank", "2026-10-01", "0");
            var badCash = await CreateAccountAsync(director, "Bad cash", "cash", "2026-10-01", "10000");
            var badBank = await CreateAccountAsync(director, "Bad bank", "bank", "2026-10-01", "0");
            var hideCash = await CreateAccountAsync(director, "Hide cash", "cash", "2026-10-01", "20000");
            var hideBank = await CreateAccountAsync(director, "Hide bank", "bank", "2026-10-01", "0");
            var smallCash = await CreateAccountAsync(director, "Small cash", "cash", "2026-10-01", "1000");
            var smallBank = await CreateAccountAsync(director, "Small bank", "bank", "2026-10-01", "0");

            var received = await CreateTransferAsync(director, laterCash.Id, laterBank.Id, "5000", "2026-10-02");
            var returned = await CreateTransferAsync(director, laterBank.Id, laterCash.Id, "4000", "2026-10-10");
            var corrected = await CreateCorrectionAsync(
                director,
                Guid.NewGuid(),
                "replace",
                received.Id,
                null,
                laterCash.Id,
                laterBank.Id,
                "4000",
                "2026-10-02",
                "The received amount was 4,000.");
            var bankHistory = await HistoryAsync(director, laterBank.Id);
            Assert.Equal("0", bankHistory.Balance);
            Assert.Equal("2026-10-02", bankHistory.Entries[0].BusinessOn);
            Assert.Equal("Transfer in", bankHistory.Entries[0].Label);
            Assert.Equal("4000", bankHistory.Entries[0].Amount);
            Assert.Equal(1, bankHistory.Entries[0].PostingSequence);
            Assert.Equal("4000", bankHistory.Entries[0].BalanceAfter);
            Assert.Equal(returned.Id, bankHistory.Entries[1].TransferId);
            Assert.Equal("Transfer out", bankHistory.Entries[1].Label);
            Assert.Equal("4000", bankHistory.Entries[1].Amount);
            Assert.Equal(2, bankHistory.Entries[1].PostingSequence);
            Assert.Equal("0", bankHistory.Entries[1].BalanceAfter);
            Assert.DoesNotContain(bankHistory.Entries, entry => entry.Amount == "5000");
            var cashHistory = await HistoryAsync(director, laterCash.Id);
            Assert.Equal("6000", cashHistory.Entries[0].BalanceAfter);
            Assert.Equal(1, cashHistory.Entries[0].PostingSequence);
            Assert.Equal("10000", cashHistory.Entries[1].BalanceAfter);
            Assert.Equal("10000", cashHistory.Balance);
            await AssertBalanceAsync(director, laterCash.Id, cashHistory.Balance);
            await AssertBalanceAsync(director, laterBank.Id, bankHistory.Balance);
            var nextPage = await HistoryAsync(director, laterBank.Id, 2);
            Assert.Empty(nextPage.Entries);
            Assert.Equal(2, nextPage.TotalCount);
            Assert.Equal("0", nextPage.Balance);
            var chain = await ReadTransferAsync(director, received.Id);
            Assert.Equal("5000", chain.Amount);
            Assert.Equal("replaced", chain.Effect);
            Assert.Equal("4000", chain.Chain.Single(link => link.Current).Amount);
            Assert.Equal("4000", corrected.Amount);
            Assert.Equal("recorded", (await ReadTransferAsync(director, returned.Id)).Effect);
            Assert.Equal("4000", (await ReadTransferAsync(director, returned.Id)).Amount);

            var erroneous = await CreateTransferAsync(director, badCash.Id, badBank.Id, "9000", "2026-10-02");
            await CreateTransferAsync(director, badBank.Id, badCash.Id, "9000", "2026-10-03");
            await AssertBalanceAsync(director, badCash.Id, "10000");
            await AssertBalanceAsync(director, badBank.Id, "0");
            var corrections = await CountAsync("finance.transfer_corrections");
            var rejectedVoid = await PostCorrectionAsync(director, Guid.NewGuid(), "void", erroneous.Id, null, null, null, null, null, "This arrival was a recording mistake.");
            var voidError = await AuthClient.AssertErrorAsync(rejectedVoid, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal("targetTransferId", voidError.Errors!.Keys.Single());
            Assert.Contains("Bad bank", voidError.Errors["targetTransferId"][0], StringComparison.Ordinal);
            Assert.Contains("below zero", voidError.Errors["targetTransferId"][0], StringComparison.OrdinalIgnoreCase);
            Assert.Equal(corrections, await CountAsync("finance.transfer_corrections"));
            Assert.Equal("recorded", (await ReadTransferAsync(director, erroneous.Id)).Effect);
            await AssertBalanceAsync(director, badCash.Id, "10000");
            await AssertBalanceAsync(director, badBank.Id, "0");

            var hidden = await CreateTransferAsync(director, hideCash.Id, hideBank.Id, "5000", "2026-10-02");
            await CreateTransferAsync(director, hideBank.Id, hideCash.Id, "4000", "2026-10-03");
            await CreateTransferAsync(director, hideCash.Id, hideBank.Id, "10000", "2026-10-10");
            await AssertBalanceAsync(director, hideCash.Id, "9000");
            await AssertBalanceAsync(director, hideBank.Id, "11000");
            var rejectedReplace = await PostCorrectionAsync(director, Guid.NewGuid(), "replace", hidden.Id, null, hideCash.Id, hideBank.Id, "1000", "2026-10-02", "The receipt was overstated.");
            var replaceError = await AuthClient.AssertErrorAsync(rejectedReplace, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal("amount", replaceError.Errors!.Keys.Single());
            Assert.Contains("Hide bank", replaceError.Errors["amount"][0], StringComparison.Ordinal);
            Assert.Contains("below zero", replaceError.Errors["amount"][0], StringComparison.OrdinalIgnoreCase);
            Assert.Equal(corrections, await CountAsync("finance.transfer_corrections"));
            var hiddenHistory = await HistoryAsync(director, hideBank.Id);
            Assert.Equal("5000", hiddenHistory.Entries[0].Amount);
            Assert.Equal("1000", hiddenHistory.Entries[1].BalanceAfter);
            Assert.Equal("11000", hiddenHistory.Entries[2].BalanceAfter);
            await AssertBalanceAsync(director, hideBank.Id, "11000");

            var large = await CreateTransferAsync(director, smallCash.Id, smallBank.Id, "800", "2026-10-02");
            await CreateCorrectionAsync(director, Guid.NewGuid(), "replace", large.Id, null, smallCash.Id, smallBank.Id, "100", "2026-10-02", "The outgoing amount was 100.");
            await AssertBalanceAsync(director, smallCash.Id, "900");
            await AssertBalanceAsync(director, smallBank.Id, "100");
            var smallHistory = Assert.Single((await HistoryAsync(director, smallCash.Id)).Entries);
            Assert.Equal("100", smallHistory.Amount);
            Assert.Equal("900", smallHistory.BalanceAfter);
            Assert.Equal("900", (await HistoryAsync(director, smallCash.Id)).Balance);

            await AssertTotalsMatchOpeningsAsync(director);
            await AssertUnchangedAsync(before, laterCash.Id, 10000m);
            await AssertUnchangedAsync(before, hideCash.Id, 20000m);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Correction_ReplaysRecovers_AndStopsWhenAuthorityIsGone()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInAsync("director");
            var cash = await CreateAccountAsync(director, "Desk cash", "cash", Today, "5000");
            var bank = await CreateAccountAsync(director, "City bank", "bank", Today, "0");
            var transfer = await CreateTransferAsync(director, cash.Id, bank.Id, "100", Today);
            var unused = Guid.NewGuid();
            await RejectFieldAsync(director, unused, "void", transfer.Id, null, null, null, null, null, "Mistake", false, "correctionDeclared");
            await RejectFieldAsync(director, Guid.NewGuid(), "replace", transfer.Id, null, cash.Id, bank.Id, "80", null, "Wrong amount", true, "businessOn");
            await RejectFieldAsync(director, Guid.NewGuid(), "replace", transfer.Id, null, cash.Id, bank.Id, "80", "2026-10-17", "Future", true, "businessOn");
            await RejectFieldAsync(director, Guid.NewGuid(), "replace", transfer.Id, null, cash.Id, bank.Id, "80", "2026-10-01", "Before opening", true, "businessOn");
            await RejectFieldAsync(director, Guid.NewGuid(), "void", transfer.Id, null, null, null, null, null, " ", true, "reason");
            await RejectFieldAsync(director, Guid.NewGuid(), "void", transfer.Id, null, null, null, null, null, new string('n', 501), true, "reason");
            await RejectFieldAsync(director, Guid.NewGuid(), "void", transfer.Id, null, cash.Id, null, null, null, "A void has no facts", true, "action");
            await RejectFieldAsync(director, Guid.NewGuid(), "replace", transfer.Id, null, cash.Id, cash.Id, "80", Today, "Same account", true, "destinationAccountId");
            await RejectFieldAsync(director, Guid.NewGuid(), "replace", null, null, cash.Id, bank.Id, "80", Today, "No target", true, "targetTransferId");
            Assert.Equal(0, await CountAsync("finance.transfer_corrections"));
            Assert.Equal(0, await CountAsync("platform.idempotency_records", unused));

            var key = Guid.NewGuid();
            var saved = await CreateCorrectionAsync(director, key, "void", transfer.Id, null, null, null, null, null, "Recorded by mistake.");
            var replay = await CreateCorrectionAsync(director, key, "void", transfer.Id, null, null, null, null, null, "Recorded by mistake.");
            Assert.Equal(saved.Id, replay.Id);
            var changed = await PostCorrectionAsync(director, key, "void", transfer.Id, null, null, null, null, null, "A different reason.");
            await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            Assert.Equal(1, await CountAsync("finance.transfer_corrections"));
            var recovered = await director.GetStringAsync($"/api/finance/transfer-corrections/recoveries/{key}", TestContext.Current.CancellationToken);
            Assert.Contains(saved.Id.ToString(), recovered, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(CorrectionRules.Declaration, recovered, StringComparison.Ordinal);
            Assert.DoesNotContain("balance", recovered, StringComparison.OrdinalIgnoreCase);
            var read = await director.GetStringAsync($"/api/finance/transfer-corrections/{saved.Id}", TestContext.Current.CancellationToken);
            Assert.Contains(saved.Id.ToString(), read, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(CorrectionRules.Declaration, read, StringComparison.Ordinal);

            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid IdOf(string code) => permissions.Single(permission => permission.Code == code).Id;
            var view = IdOf(PermissionCatalog.ViewAccountsCode);
            var transferPermission = IdOf(PermissionCatalog.TransferBetweenAccountsCode);
            var viewerRole = await CreateRoleAsync(director, "Account viewer", [view]);
            await CreateUserAsync(director, "viewer", [viewerRole]);
            await CreateUserAsync(director, "mover", [await CreateRoleAsync(director, "Mover", [view, transferPermission])]);
            using var viewer = await SignedInAsync("viewer");
            using var mover = await SignedInAsync("mover");
            await AuthClient.AssertErrorAsync(await PostCorrectionAsync(mover, Guid.NewGuid(), "void", transfer.Id, null, null, null, null, null, "A mover cannot correct."), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var hidden = await mover.GetAsync($"/api/finance/transfer-corrections/recoveries/{key}", TestContext.Current.CancellationToken);
            var hiddenBody = await hidden.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, hidden.StatusCode);
            Assert.DoesNotContain("Desk cash", hiddenBody, StringComparison.Ordinal);
            Assert.DoesNotContain("City bank", hiddenBody, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/finance/transfer-corrections/{saved.Id}", TestContext.Current.CancellationToken)).StatusCode);
            await AuthClient.AssertErrorAsync(await viewer.GetAsync($"/api/finance/transfer-corrections/recoveries/{key}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

            var directorRole = await RoleIdAsync(DirectorRole.NormalizedName);
            await CreateUserAsync(director, "editor", [directorRole]);
            using var editor = await SignedInAsync("editor");
            var editorTransfer = await CreateTransferAsync(director, cash.Id, bank.Id, "40", Today);
            var editorKey = Guid.NewGuid();
            var editorCorrection = await CreateCorrectionAsync(editor, editorKey, "void", editorTransfer.Id, null, null, null, null, null, "The editor voided this record.");
            Assert.Contains(editorCorrection.Id.ToString(), await editor.GetStringAsync($"/api/finance/transfer-corrections/recoveries/{editorKey}", TestContext.Current.CancellationToken), StringComparison.OrdinalIgnoreCase);
            var editorId = await UserIdAsync("editor");
            var demote = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{editorId}", new
            {
                username = "editor",
                isActive = true,
                roleIds = new[] { viewerRole },
            });
            Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
            await AuthClient.AssertErrorAsync(await PostCorrectionAsync(editor, editorKey, "void", editorTransfer.Id, null, null, null, null, null, "The editor voided this record."), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await editor.GetAsync($"/api/finance/transfer-corrections/recoveries/{editorKey}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var foreign = await director.GetAsync($"/api/finance/transfer-corrections/recoveries/{editorKey}", TestContext.Current.CancellationToken);
            var foreignBody = await foreign.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            Assert.DoesNotContain("Desk cash", foreignBody, StringComparison.Ordinal);
            Assert.Equal(2, await CountAsync("finance.transfer_corrections"));

            var raceTransfer = await CreateTransferAsync(director, cash.Id, bank.Id, "10", Today);
            var raceKey = Guid.NewGuid();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.TransferCorrectionFault.ArmLock(entered, release.Task);
            try
            {
                var first = PostCorrectionAsync(director, raceKey, "void", raceTransfer.Id, null, null, null, null, null, "Race the same key.");
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var waiting = await PostCorrectionAsync(second, raceKey, "void", raceTransfer.Id, null, null, null, null, null, "Race the same key.");
                await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
                release.TrySetResult();
                var committed = await ReadCorrectionAsync(await first);
                Assert.Equal(committed.Id, (await director.GetFromJsonAsync<CorrectionView>($"/api/finance/transfer-corrections/recoveries/{raceKey}", TestContext.Current.CancellationToken))!.Id);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.TransferCorrectionFault.Clear();
            }

            Assert.Equal(3, await CountAsync("finance.transfer_corrections"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.TransferCorrectionFault.Clear();
        }
    }

    [Fact]
    public async Task Correction_SerializesConflicts_RollsBackAPartialPair_AndRejectsMalformedRows()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInAsync("director");
            var faultCash = await CreateAccountAsync(director, "Fault cash", "cash", "2026-10-01", "5000");
            var faultBank = await CreateAccountAsync(director, "Fault bank", "bank", "2026-10-01", "0");
            var faultTransfer = await CreateTransferAsync(director, faultCash.Id, faultBank.Id, "1000", "2026-10-02");
            var faultKey = Guid.NewGuid();
            fixture.Factory.TransferCorrectionFault.AfterOffset = 1;
            var failed = await PostCorrectionAsync(director, faultKey, "replace", faultTransfer.Id, null, faultCash.Id, faultBank.Id, "100", "2026-10-02", "Stop after the offsets.");
            await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.TransferCorrectionFault.Clear();
            Assert.Equal(0, await CountAsync("finance.transfer_corrections"));
            Assert.Equal(2, await CountAsync("finance.movements"));
            Assert.Equal(0, await CountAsync("platform.idempotency_records", faultKey));
            await AssertBalanceAsync(director, faultCash.Id, "4000");
            await AssertBalanceAsync(director, faultBank.Id, "1000");
            var saved = await CreateCorrectionAsync(director, faultKey, "replace", faultTransfer.Id, null, faultCash.Id, faultBank.Id, "100", "2026-10-02", "Stop after the offsets.");
            Assert.Equal(saved.Id, (await CreateCorrectionAsync(director, faultKey, "replace", faultTransfer.Id, null, faultCash.Id, faultBank.Id, "100", "2026-10-02", "Stop after the offsets.")).Id);
            await AssertBalanceAsync(director, faultCash.Id, "4900");
            await AssertBalanceAsync(director, faultBank.Id, "100");
            Assert.Equal(6, await CountAsync("finance.movements"));
            Assert.Equal(2, await CountLegsAsync(faultTransfer.Id));

            var raceCash = await CreateAccountAsync(director, "Race cash", "cash", "2026-10-01", "1000");
            var raceBank = await CreateAccountAsync(director, "Race bank", "bank", "2026-10-01", "0");
            var raceTransfer = await CreateTransferAsync(director, raceCash.Id, raceBank.Id, "900", Today);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.TransferCorrectionFault.ArmLock(entered, release.Task);
            try
            {
                var correction = PostCorrectionAsync(director, Guid.NewGuid(), "replace", raceTransfer.Id, null, raceCash.Id, raceBank.Id, "100", Today, "Reduce the recorded amount.");
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var transfer = PostTransferAsync(second, raceCash.Id, raceBank.Id, "800", Today, Guid.NewGuid(), null);
                release.TrySetResult();
                await ReadCorrectionAsync(await correction);
                await ReadTransferAsync(await transfer);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.TransferCorrectionFault.Clear();
            }

            await AssertBalanceAsync(director, raceCash.Id, "100");
            await AssertBalanceAsync(director, raceBank.Id, "900");

            var pairCash = await CreateAccountAsync(director, "Pair cash", "cash", "2026-10-01", "2000");
            var pairBank = await CreateAccountAsync(director, "Pair bank", "bank", "2026-10-01", "0");
            var pairTransfer = await CreateTransferAsync(director, pairCash.Id, pairBank.Id, "100", Today);
            var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var firstRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.TransferCorrectionFault.ArmLock(firstEntered, firstRelease.Task);
            try
            {
                var first = PostCorrectionAsync(director, Guid.NewGuid(), "void", pairTransfer.Id, null, null, null, null, null, "First key.");
                await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var waiting = PostCorrectionAsync(second, Guid.NewGuid(), "void", pairTransfer.Id, null, null, null, null, null, "Second key.");
                await Task.Delay(300, TestContext.Current.CancellationToken);
                firstRelease.TrySetResult();
                await ReadCorrectionAsync(await first);
                var duplicate = await AuthClient.AssertErrorAsync(await waiting, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Equal(CorrectionRules.StaleTargetMessage, duplicate.Errors!["targetTransferId"][0]);
            }
            finally
            {
                firstRelease.TrySetResult();
                fixture.Factory.TransferCorrectionFault.Clear();
            }

            Assert.Equal(1, await CountTargetAsync(pairTransfer.Id));
            await AssertBalanceAsync(director, pairCash.Id, "2000");
            await AssertBalanceAsync(director, pairBank.Id, "0");

            var actorId = await UserIdAsync("director");
            var sealedTransfer = await CreateTransferAsync(director, pairCash.Id, pairBank.Id, "200", Today);
            var sealedCorrection = await CreateCorrectionAsync(director, Guid.NewGuid(), "void", sealedTransfer.Id, null, null, null, null, null, "Seal this void.");
            var corrections = await CountAsync("finance.transfer_corrections");
            var movements = await CountAsync("finance.movements");
            await AssertSqlRejectedAsync(
                db => InsertCorrectionAsync(db, Guid.CreateVersion7(), sealedTransfer.Id, null, "void", null, null, null, null, actorId),
                "target_transfer_uq");
            await AssertSqlRejectedAsync(
                db => InsertCorrectionAsync(db, Guid.CreateVersion7(), null, sealedCorrection.Id, "void", null, null, null, null, actorId),
                "A voided record cannot be corrected.");
            await AssertSqlRejectedAsync(
                async db =>
                {
                    var sequence = await db.Movements.Where(movement => movement.AccountId == pairCash.Id).MaxAsync(movement => movement.PostingSequence, TestContext.Current.CancellationToken) + 1;
                    await InsertCorrectionMovementAsync(db, Guid.CreateVersion7(), pairCash.Id, sealedCorrection.Id, "replacement_source", "out", 1m, new DateOnly(2026, 10, 16), sequence, actorId);
                },
                "A committed void must have the two offset legs");
            await AssertSqlRejectedAsync(
                db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE finance.transfer_corrections SET reason = {"changed"} WHERE id = {sealedCorrection.Id}", TestContext.Current.CancellationToken),
                "transfer correction cannot be changed or deleted");
            await AssertSqlRejectedAsync(
                db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE finance.transfers SET amount = {2m} WHERE id = {sealedTransfer.Id}", TestContext.Current.CancellationToken),
                "posted transfer cannot be changed or deleted");
            await AssertSqlRejectedAsync(
                async db =>
                {
                    var movementId = await db.Movements.Where(movement => movement.TransferId == sealedTransfer.Id).Select(movement => movement.Id).FirstAsync(TestContext.Current.CancellationToken);
                    await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM finance.movements WHERE id = {movementId}", TestContext.Current.CancellationToken);
                },
                "account movement cannot be changed or deleted");
            Assert.Equal("200", (await ReadTransferAsync(director, sealedTransfer.Id)).Amount);
            Assert.Equal(2, await CountLegsAsync(sealedTransfer.Id));
            Assert.Equal(corrections, await CountAsync("finance.transfer_corrections"));
            Assert.Equal(movements, await CountAsync("finance.movements"));

            var fresh = await CreateTransferAsync(director, pairCash.Id, pairBank.Id, "10", Today);
            await AssertCommitRejectedAsync(
                db => InsertCorrectionAsync(db, Guid.CreateVersion7(), fresh.Id, null, "void", null, null, null, null, actorId),
                "A committed void must have the two offset legs");
            await AssertCommitRejectedAsync(
                async db =>
                {
                    var correctionId = Guid.CreateVersion7();
                    var date = new DateOnly(2026, 10, 16);
                    await InsertCorrectionAsync(db, correctionId, fresh.Id, null, "replace", pairCash.Id, pairBank.Id, 50m, date, actorId);
                    var sourceSequence = await db.Movements.Where(movement => movement.AccountId == pairCash.Id).MaxAsync(movement => movement.PostingSequence, TestContext.Current.CancellationToken);
                    var destinationSequence = await db.Movements.Where(movement => movement.AccountId == pairBank.Id).MaxAsync(movement => movement.PostingSequence, TestContext.Current.CancellationToken);
                    await InsertCorrectionMovementAsync(db, Guid.CreateVersion7(), pairCash.Id, correctionId, "offset_source", "in", 10m, date, sourceSequence + 1, actorId);
                    await InsertCorrectionMovementAsync(db, Guid.CreateVersion7(), pairBank.Id, correctionId, "offset_destination", "out", 10m, date, destinationSequence + 1, actorId);
                    await InsertCorrectionMovementAsync(db, Guid.CreateVersion7(), pairCash.Id, correctionId, "replacement_source", "out", 40m, date, sourceSequence + 2, actorId);
                    await InsertCorrectionMovementAsync(db, Guid.CreateVersion7(), pairBank.Id, correctionId, "replacement_destination", "in", 50m, date, destinationSequence + 2, actorId);
                },
                "A committed replacement must have the two offset legs and the corrected pair.");
            await AssertCommitRejectedAsync(
                async db =>
                {
                    var left = Guid.CreateVersion7();
                    var right = Guid.CreateVersion7();
                    var date = new DateOnly(2026, 10, 16);
                    await InsertCorrectionAsync(db, left, null, right, "replace", pairCash.Id, pairBank.Id, 1m, date, actorId);
                    await InsertCorrectionAsync(db, right, null, left, "replace", pairCash.Id, pairBank.Id, 1m, date, actorId);
                },
                "A correction chain cannot cycle.");
            await AssertCommitRejectedAsync(
                async db =>
                {
                    var transferId = Guid.CreateVersion7();
                    var date = new DateOnly(2026, 10, 16);
                    var sequence = await db.Movements.Where(movement => movement.AccountId == pairCash.Id).MaxAsync(movement => movement.PostingSequence, TestContext.Current.CancellationToken) + 1;
                    await InsertTransferAsync(db, transferId, pairCash.Id, pairBank.Id, 10m, date, actorId);
                    await InsertTransferMovementAsync(db, Guid.CreateVersion7(), pairCash.Id, transferId, "out", 10m, date, sequence, actorId);
                },
                "matching outgoing");
            var selfId = Guid.CreateVersion7();
            await AssertSqlRejectedAsync(
                db => InsertCorrectionAsync(db, selfId, null, selfId, "void", null, null, null, null, actorId),
                "self_ck");
            Assert.Equal("recorded", (await ReadTransferAsync(director, fresh.Id)).Effect);
            Assert.Equal(corrections, await CountAsync("finance.transfer_corrections"));
            Assert.Equal(0, await CountTargetAsync(fresh.Id));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.TransferCorrectionFault.Clear();
        }
    }

    private async Task AssertTotalsMatchOpeningsAsync(HttpClient client)
    {
        var page = await client.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
        var openings = page!.Accounts.Sum(account => Whole(account.OpeningAmount));
        var balances = page.Accounts.Sum(account => Whole(account.Balance));
        Assert.Equal(openings, Whole(page.BalanceTotal));
        Assert.Equal(openings, balances);
    }

    private async Task AssertBalanceAsync(HttpClient client, Guid accountId, string balance)
    {
        var page = await client.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(balance, page!.Accounts.Single(account => account.Id == accountId).Balance);
    }

    private async Task AssertUnchangedAsync(MoneyCounts before, Guid accountId, decimal opening)
    {
        Assert.Equal(before, await CountsAsync());
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(opening, await db.Accounts.Where(account => account.Id == accountId).Select(account => account.OpeningAmount).SingleAsync(TestContext.Current.CancellationToken));
    }

    private async Task<MoneyCounts> CountsAsync() => new(
        await CountAsync("finance.obligations"),
        await CountAsync("finance.obligation_adjustments"),
        await CountAsync("purchasing.purchases"),
        await CountAsync("purchasing.cost_allocations"),
        await CountAsync("purchasing.purchase_supplier_prices"),
        await CountAsync("work.orders"),
        await CountAsync("work.agreed_price_versions"));

    private static async Task RejectFieldAsync(
        HttpClient client,
        Guid key,
        string action,
        Guid? targetTransferId,
        Guid? targetCorrectionId,
        Guid? sourceId,
        Guid? destinationId,
        string? amount,
        string? businessOn,
        string reason,
        bool? confirmed,
        string field)
    {
        var response = await PostCorrectionAsync(client, key, action, targetTransferId, targetCorrectionId, sourceId, destinationId, amount, businessOn, reason, confirmed);
        var error = await AuthClient.AssertErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(field, error.Errors!.Keys.Single());
    }

    private async Task AssertSqlRejectedAsync(Func<LithographDbContext, Task> action, string text)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var exception = await Assert.ThrowsAnyAsync<Exception>(() => action(db));
        Assert.Contains(text, ExceptionText(exception), StringComparison.Ordinal);
    }

    private async Task AssertCommitRejectedAsync(Func<LithographDbContext, Task> arrange, string text)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await arrange(db);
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
        Assert.Contains(text, ExceptionText(exception!), StringComparison.Ordinal);
    }

    private static async Task InsertCorrectionAsync(
        LithographDbContext db,
        Guid correctionId,
        Guid? targetTransferId,
        Guid? targetCorrectionId,
        string action,
        Guid? sourceId,
        Guid? destinationId,
        decimal? amount,
        DateOnly? businessOn,
        Guid actorId)
    {
        var declaration = CorrectionRules.Declaration;
        var reason = "Database shape";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.transfer_corrections (
                id, target_transfer_id, target_correction_id, action, reason, declaration, actor_user_id, idempotency_key, recorded_at,
                replacement_source_account_id, replacement_destination_account_id, replacement_amount, replacement_business_on)
            VALUES (
                {correctionId}, {targetTransferId}, {targetCorrectionId}, {action}, {reason}, {declaration}, {actorId}, {Guid.CreateVersion7()}, {DateTimeOffset.UnixEpoch},
                {sourceId}, {destinationId}, {amount}, {businessOn})
            """,
            TestContext.Current.CancellationToken);
    }

    private static async Task InsertCorrectionMovementAsync(
        LithographDbContext db,
        Guid movementId,
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        DateOnly businessOn,
        int sequence,
        Guid actorId)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.movements (
                id, account_id, transfer_id, correction_id, leg_role, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
            VALUES (
                {movementId}, {accountId}, {(Guid?)null}, {correctionId}, {legRole}, {direction}, {"transfer_correction"}, {amount}, {"AMD"}, {businessOn}, {sequence}, {actorId}, {DateTimeOffset.UnixEpoch})
            """,
            TestContext.Current.CancellationToken);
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

    private static async Task InsertTransferMovementAsync(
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

    private static async Task<TransferView> CreateTransferAsync(HttpClient client, Guid sourceId, Guid destinationId, string amount, string businessOn)
    {
        var response = await PostTransferAsync(client, sourceId, destinationId, amount, businessOn, Guid.NewGuid(), null);
        return await ReadTransferAsync(response);
    }

    private static async Task<TransferView> ReadTransferAsync(HttpClient client, Guid transferId)
    {
        var response = await client.GetAsync($"/api/finance/transfers/{transferId}", TestContext.Current.CancellationToken);
        return await ReadTransferAsync(response);
    }

    private static async Task<TransferView> ReadTransferAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        Assert.DoesNotContain("balance", json, StringComparison.OrdinalIgnoreCase);
        return JsonSerializer.Deserialize<TransferView>(json, Json)!;
    }

    private static Task<HttpResponseMessage> PostTransferAsync(
        HttpClient client,
        Guid sourceId,
        Guid destinationId,
        string amount,
        string businessOn,
        Guid key,
        string? note) =>
        AuthClient.PostAsync(client, "/api/finance/transfers", new
        {
            idempotencyKey = key,
            sourceAccountId = sourceId,
            destinationAccountId = destinationId,
            amount,
            currency = "AMD",
            businessOn,
            note,
            completionDeclared = true,
        });

    private async Task<CorrectionView> CreateCorrectionAsync(
        HttpClient client,
        Guid key,
        string action,
        Guid? targetTransferId,
        Guid? targetCorrectionId,
        Guid? sourceId,
        Guid? destinationId,
        string? amount,
        string? businessOn,
        string reason)
    {
        var response = await PostCorrectionAsync(client, key, action, targetTransferId, targetCorrectionId, sourceId, destinationId, amount, businessOn, reason);
        return await ReadCorrectionAsync(response);
    }

    private async Task<CorrectionView> ReadCorrectionAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var failure = string.Join("\n", fixture.Factory.Logs.Snapshot().Where(line => line.Contains("Exception", StringComparison.Ordinal)));
        Assert.True(response.StatusCode == HttpStatusCode.OK, json + "\n" + failure);
        Assert.DoesNotContain("balance", json, StringComparison.OrdinalIgnoreCase);
        return JsonSerializer.Deserialize<CorrectionView>(json, Json)!;
    }

    private static Task<HttpResponseMessage> PostCorrectionAsync(
        HttpClient client,
        Guid key,
        string action,
        Guid? targetTransferId,
        Guid? targetCorrectionId,
        Guid? sourceId,
        Guid? destinationId,
        string? amount,
        string? businessOn,
        string reason,
        bool? confirmed = true) =>
        AuthClient.PostAsync(client, "/api/finance/transfer-corrections", new
        {
            idempotencyKey = key,
            targetTransferId,
            targetCorrectionId,
            action,
            sourceAccountId = sourceId,
            destinationAccountId = destinationId,
            amount,
            businessOn,
            reason,
            correctionDeclared = confirmed,
        });

    private static async Task<HistoryBody> HistoryAsync(HttpClient client, Guid accountId, int page = 1)
    {
        var response = await client.GetAsync($"/api/finance/accounts/{accountId}/history?page={page}&pageSize=50", TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return JsonSerializer.Deserialize<HistoryBody>(json, Json)!;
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

    private async Task<Guid> UserIdAsync(string username)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Users.Where(user => user.Username == username).Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    private async Task<Guid> RoleIdAsync(string normalizedName)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Roles.Where(role => role.NormalizedName == normalizedName).Select(role => role.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    private Task<int> CountAsync(string table) => CountWhereAsync($"SELECT COUNT(*) FROM {table}", null);

    private Task<int> CountAsync(string table, Guid idempotencyKey) =>
        CountWhereAsync($"SELECT COUNT(*) FROM {table} WHERE idempotency_key = @key", idempotencyKey);

    private Task<int> CountLegsAsync(Guid transferId) =>
        CountWhereAsync("SELECT COUNT(*) FROM finance.movements WHERE transfer_id = @key AND purpose = 'internal_transfer'", transferId);

    private Task<int> CountTargetAsync(Guid transferId) =>
        CountWhereAsync("SELECT COUNT(*) FROM finance.transfer_corrections WHERE target_transfer_id = @key", transferId);

    private async Task<int> CountWhereAsync(string sql, Guid? key)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (key is Guid value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "key";
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    private static long Whole(string amount) => long.Parse(amount, CultureInfo.InvariantCulture);

    private sealed record MoneyCounts(int Obligations, int Adjustments, int Purchases, int Allocations, int SupplierPrices, int Orders, int AgreedPrices);

    private sealed record AccountBody(Guid Id, string Name, string OpeningAmount, string Balance);

    private sealed record AccountPage(AccountBody[] Accounts, string BalanceTotal, int TotalCount);

    private sealed record TransferView(
        Guid Id,
        Guid SourceAccountId,
        Guid DestinationAccountId,
        string Amount,
        string BusinessOn,
        string Effect,
        Guid? CorrectionTargetId,
        string? CorrectionTargetKind,
        ChainEntry[] Chain);

    private sealed record ChainEntry(Guid Id, string Action, string? Amount, string? BusinessOn, bool Current);

    private sealed record TransferPage(TransferView[] Transfers, int TotalCount);

    private sealed record CorrectionView(
        Guid Id,
        string Action,
        Guid? TargetTransferId,
        Guid? TargetCorrectionId,
        Guid RootTransferId,
        string Reason,
        string Declaration,
        string? Amount,
        string? BusinessOn,
        string Effect,
        CorrectionAccountView[] AffectedAccounts);

    private sealed record CorrectionAccountView(Guid Id, string Name);

    private sealed record HistoryEntry(
        Guid Id,
        Guid TransferId,
        string Label,
        string Amount,
        string BusinessOn,
        int PostingSequence,
        string CounterpartyAccountName,
        string BalanceAfter);

    private sealed record HistoryBody(string OpeningAmount, string Balance, HistoryEntry[] Entries, int TotalCount);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record IdBody(Guid Id);
}

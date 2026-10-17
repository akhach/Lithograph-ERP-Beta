using System.Net;
using System.Net.Http.Json;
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
public sealed partial class ReceiptTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private const string Today = "2026-10-16";

    [Fact]
    public async Task Receipt_IncreasesOneAccountOnce_AndStaysUnapplied()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var before = await CountsAsync();
            var cash = await CreateAccountAsync(director, "Desk cash", "cash", "2026-10-01", "1000");
            var bank = await CreateAccountAsync(director, "City bank", "bank", "2026-10-01", "0");
            var company = await CreateCompanyAsync(director, "North Print", true, true);

            var receipt = await CreateReceiptAsync(director, cash.Id, "company", company.Id, "250", Today, Guid.NewGuid(), "October cash");
            var raw = await director.GetStringAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken);
            Assert.Equal("Unapplied", receipt.Effect);
            Assert.Equal("250", receipt.UnappliedAmount);
            Assert.Equal("250", receipt.Amount);
            Assert.Equal("North Print", receipt.CustomerName);
            Assert.Equal("October cash", receipt.Note);
            Assert.Equal(ReceiptRules.Declaration, receipt.Declaration);
            Assert.Equal("current", receipt.State);
            Assert.DoesNotContain("Paid", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("Settled", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("Completed", raw, StringComparison.Ordinal);
            Assert.Equal(1, await CountAsync("finance.receipts"));
            Assert.Equal(1, await CountAsync("finance.movements"));
            Assert.Equal(0, await CountAsync("finance.transfers"));

            var accounts = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal("1250", accounts!.BalanceTotal);
            Assert.Equal("1250", accounts.Accounts.Single(account => account.Id == cash.Id).Balance);
            Assert.Equal("0", accounts.Accounts.Single(account => account.Id == bank.Id).Balance);
            var history = await HistoryAsync(director, cash.Id);
            Assert.Equal("Customer receipt", history.Entries.Single().Label);
            Assert.Null(history.Entries.Single().TransferId);
            Assert.Null(history.Entries.Single().CounterpartyAccountName);
            Assert.Equal("1250", history.Balance);
            Assert.DoesNotContain("North Print", await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken), StringComparison.Ordinal);

            await CreateTransferAsync(director, cash.Id, bank.Id, "250", Today, Guid.NewGuid());
            var afterTransfer = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal("1250", afterTransfer!.BalanceTotal);
            Assert.Equal("1000", afterTransfer.Accounts.Single(account => account.Id == cash.Id).Balance);
            Assert.Equal("250", afterTransfer.Accounts.Single(account => account.Id == bank.Id).Balance);
            var mixed = await HistoryAsync(director, cash.Id);
            Assert.Equal(["Customer receipt", "Transfer out"], mixed.Entries.Select(entry => entry.Label).ToArray());
            await AssertUnchangedAsync(before, cash.Id, 1000m);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Receipt_RejectsInvalidMoneyAndKeepsCompanyMoneyOffTheRepresentative()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var cash = await CreateAccountAsync(director, "Desk cash", "cash", "2026-10-10", "0");
            var company = await CreateCompanyAsync(director, "North Print", true, true);
            var inactive = await CreateCompanyAsync(director, "Old Press", true, false);
            var supplier = await CreateCompanyAsync(director, "Paper Mill", false, true);
            var person = await CreateContactAsync(director, "Ani Barseghyan", null, true);
            var representative = await CreateContactAsync(director, "Office Ani", company.Id, false);
            var linkedClient = await CreateContactAsync(director, "Ani Client", company.Id, true);

            await RejectAsync(director, cash.Id, "company", company.Id, "0", Today, "amount");
            await RejectAsync(director, cash.Id, "company", company.Id, "10.50", Today, "amount");
            await RejectAsync(director, cash.Id, "company", company.Id, "1000000000000", Today, "amount");
            await RejectAsync(director, cash.Id, "company", company.Id, "10", Today, "currency", "USD");
            await RejectAsync(director, cash.Id, "company", company.Id, "10", "2026-13-01", "businessOn");
            await RejectAsync(director, cash.Id, "company", company.Id, "10", "2026-10-17", "businessOn");
            await RejectAsync(director, cash.Id, "company", company.Id, "10", "2026-10-01", "businessOn");
            await RejectAsync(director, cash.Id, "company", supplier.Id, "10", Today, "customerId");
            await RejectAsync(director, cash.Id, "contact", representative.Id, "10", Today, "customerId");

            var personal = await CreateReceiptAsync(director, cash.Id, "contact", person.Id, "15", Today, Guid.NewGuid(), null);
            Assert.Equal("Ani Barseghyan", personal.CustomerName);
            Assert.True(personal.CustomerIsActive);
            var inactiveReceipt = await CreateReceiptAsync(director, cash.Id, "company", inactive.Id, "20", Today, Guid.NewGuid(), null);
            Assert.Equal("Old Press", inactiveReceipt.CustomerName);
            Assert.False(inactiveReceipt.CustomerIsActive);
            var linked = await CreateReceiptAsync(director, cash.Id, "contact", linkedClient.Id, "10", Today, Guid.NewGuid(), null);
            Assert.Equal("Ani Client", linked.CustomerName);
            var accounts = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal("45", accounts!.Accounts.Single().Balance);
            Assert.Equal(3, await CountAsync("finance.movements"));
            var customers = await director.GetFromJsonAsync<CustomerPage>("/api/finance/receipts/customers?search=Ani&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(customers!.Customers, customer => customer.Name == "Ani Barseghyan");
            Assert.Contains(customers.Customers, customer => customer.Name == "Ani Client");
            Assert.DoesNotContain(customers.Customers, customer => customer.Name == "Office Ani");
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Receipt_RecoversTheSamePosting_AndOmitsHiddenFacts()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInAsync("director");
            var cash = await CreateAccountAsync(director, "Desk cash", "cash", Today, "0");
            var company = await CreateCompanyAsync(director, "North Print", true, true);
            var failedKey = Guid.NewGuid();
            fixture.Factory.ReceiptFault.AfterReceipt = 1;
            await AuthClient.AssertErrorAsync(await PostReceiptAsync(director, cash.Id, "company", company.Id, "40", Today, failedKey, "Hidden note"), HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.ReceiptFault.Clear();
            fixture.Factory.ReceiptFault.AfterMovement = 1;
            await AuthClient.AssertErrorAsync(await PostReceiptAsync(director, cash.Id, "company", company.Id, "40", Today, failedKey, "Hidden note"), HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.ReceiptFault.Clear();
            Assert.Equal(0, await CountAsync("finance.receipts"));
            Assert.Equal(0, await CountAsync("finance.movements"));

            var saved = await CreateReceiptAsync(director, cash.Id, "company", company.Id, "40", Today, failedKey, "Hidden note");
            var replay = await CreateReceiptAsync(director, cash.Id, "company", company.Id, "40", Today, failedKey, "Hidden note");
            Assert.Equal(saved.Id, replay.Id);
            await AuthClient.AssertErrorAsync(await PostReceiptAsync(director, cash.Id, "company", company.Id, "41", Today, failedKey, "Hidden note"), HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            var recovered = await director.GetStringAsync($"/api/finance/receipts/recoveries/{failedKey}", TestContext.Current.CancellationToken);
            Assert.Contains(saved.Id.ToString(), recovered, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await CountAsync("finance.receipts"));

            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid IdOf(string code) => permissions.Single(permission => permission.Code == code).Id;
            var view = IdOf(PermissionCatalog.ViewAccountsCode);
            var money = IdOf(PermissionCatalog.ViewCustomerMoneyCode);
            var record = IdOf(PermissionCatalog.RecordCustomerReceiptsCode);
            var transfer = IdOf(PermissionCatalog.TransferBetweenAccountsCode);
            var manage = IdOf(PermissionCatalog.ManageAccountsCode);
            Assert.Contains(PermissionCatalog.All, definition => definition.Code == PermissionCatalog.AllocateCustomerReceiptsCode && definition.Enforced);
            Assert.NotEqual(PermissionCatalog.RecordCustomerReceiptsCode, PermissionCatalog.AgreePrice.Code);
            var viewerRole = await CreateRoleAsync(director, "Account viewer", [view]);
            var recorderRole = await CreateRoleAsync(director, "Receipt recorder", [view, money, record]);
            await CreateUserAsync(director, "viewer", [viewerRole]);
            await CreateUserAsync(director, "cashier", [await CreateRoleAsync(director, "Customer money", [money])]);
            await CreateUserAsync(director, "recorder", [recorderRole]);
            await CreateUserAsync(director, "mover", [await CreateRoleAsync(director, "Mover", [view, money, transfer])]);
            await CreateUserAsync(director, "keeper", [await CreateRoleAsync(director, "Keeper", [view, manage])]);
            using var viewer = await SignedInAsync("viewer");
            using var cashier = await SignedInAsync("cashier");
            using var recorder = await SignedInAsync("recorder");
            using var mover = await SignedInAsync("mover");
            using var keeper = await SignedInAsync("keeper");

            await AuthClient.AssertErrorAsync(await PostReceiptAsync(viewer, cash.Id, "company", company.Id, "1", Today, Guid.NewGuid(), null), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostReceiptAsync(cashier, cash.Id, "company", company.Id, "1", Today, Guid.NewGuid(), null), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostReceiptAsync(mover, cash.Id, "company", company.Id, "1", Today, Guid.NewGuid(), null), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostReceiptAsync(keeper, cash.Id, "company", company.Id, "1", Today, Guid.NewGuid(), null), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var viewerBody = await viewer.GetStringAsync($"/api/finance/receipts/{saved.Id}", TestContext.Current.CancellationToken);
            Assert.DoesNotContain("North Print", viewerBody, StringComparison.Ordinal);
            Assert.DoesNotContain("Hidden note", viewerBody, StringComparison.Ordinal);
            Assert.Contains("Desk cash", viewerBody, StringComparison.Ordinal);
            Assert.Contains("\"effect\":\"Customer receipt\"", viewerBody, StringComparison.Ordinal);
            Assert.Contains("\"unappliedAmount\":null", viewerBody, StringComparison.Ordinal);
            Assert.DoesNotContain("Unapplied", viewerBody, StringComparison.Ordinal);
            var viewerSearch = await viewer.GetFromJsonAsync<ReceiptPage>($"/api/finance/receipts?search=North%20Print&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal(0, viewerSearch!.TotalCount);
            var accountSearch = await viewer.GetFromJsonAsync<ReceiptPage>("/api/finance/receipts?search=Desk%20cash&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal(1, accountSearch!.TotalCount);
            var accountList = await viewer.GetStringAsync("/api/finance/receipts?search=Desk%20cash&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("\"effect\":\"Customer receipt\"", accountList, StringComparison.Ordinal);
            Assert.DoesNotContain("Unapplied", accountList, StringComparison.Ordinal);
            var cashierBody = await cashier.GetStringAsync($"/api/finance/receipts/{saved.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("North Print", cashierBody, StringComparison.Ordinal);
            Assert.Contains("Hidden note", cashierBody, StringComparison.Ordinal);
            Assert.DoesNotContain("Desk cash", cashierBody, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
            var history = await viewer.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("Customer receipt", history, StringComparison.Ordinal);
            Assert.DoesNotContain("Unapplied", history, StringComparison.Ordinal);
            Assert.DoesNotContain("North Print", history, StringComparison.Ordinal);
            var viewerRecovery = await viewer.GetAsync($"/api/finance/receipts/recoveries/{failedKey}", TestContext.Current.CancellationToken);
            var viewerRecoveryBody = await viewerRecovery.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, viewerRecovery.StatusCode);
            Assert.DoesNotContain("Unapplied", viewerRecoveryBody, StringComparison.Ordinal);
            Assert.DoesNotContain("North Print", viewerRecoveryBody, StringComparison.Ordinal);
            Assert.DoesNotContain("40", viewerRecoveryBody, StringComparison.Ordinal);

            var foreign = await recorder.GetAsync($"/api/finance/receipts/recoveries/{failedKey}", TestContext.Current.CancellationToken);
            var foreignBody = await foreign.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            Assert.DoesNotContain("North Print", foreignBody, StringComparison.Ordinal);
            Assert.DoesNotContain("Desk cash", foreignBody, StringComparison.Ordinal);
            Assert.DoesNotContain("40", foreignBody, StringComparison.Ordinal);

            await AuthClient.AssertErrorAsync(await PostCorrectionAsync(recorder, saved.Id, "void", null, null, null, null, null, null, "Wrong drawer", Guid.NewGuid()), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Guid recorderId;
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                recorderId = await db.Users.Where(user => user.Username == "recorder").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
            }

            var recorderKey = Guid.NewGuid();
            var recorderReceipt = await CreateReceiptAsync(recorder, cash.Id, "company", company.Id, "5", Today, recorderKey, null);
            var demote = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{recorderId}", new { username = "recorder", isActive = true, roleIds = new[] { viewerRole } });
            Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
            await AuthClient.AssertErrorAsync(await PostReceiptAsync(recorder, cash.Id, "company", company.Id, "5", Today, recorderKey, null), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await recorder.GetAsync($"/api/finance/receipts/recoveries/{recorderKey}", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.Equal(recorderReceipt.Id, (await director.GetFromJsonAsync<ReceiptBody>($"/api/finance/receipts/{recorderReceipt.Id}", TestContext.Current.CancellationToken))!.Id);

            var raceKey = Guid.NewGuid();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.ReceiptFault.ArmLock(entered, release.Task);
            try
            {
                var first = PostReceiptAsync(director, cash.Id, "company", company.Id, "7", Today, raceKey, null);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var waiting = await PostReceiptAsync(second, cash.Id, "company", company.Id, "7", Today, raceKey, null);
                await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
                release.TrySetResult();
                var committed = await ReadReceiptAsync(await first);
                Assert.Equal("7", committed.Amount);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.ReceiptFault.Clear();
            }
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.ReceiptFault.Clear();
        }
    }

    [Fact]
    public async Task ReceiptCorrection_VoidsOrReplacesWithoutMovingTheMoneyAgain()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInAsync("director");
            var cash = await CreateAccountAsync(director, "Desk cash", "cash", "2026-10-01", "0");
            var bank = await CreateAccountAsync(director, "City bank", "bank", "2026-10-01", "0");
            var company = await CreateCompanyAsync(director, "North Print", true, true);
            var person = await CreateContactAsync(director, "Ani Barseghyan", null, true);
            var mistaken = await CreateReceiptAsync(director, cash.Id, "company", company.Id, "500", "2026-10-02", Guid.NewGuid(), "Wrong customer");
            var replaced = await ReadCorrectionAsync(await PostCorrectionAsync(director, mistaken.Id, "replace", bank.Id, "contact", person.Id, "500", Today, null, "Wrong customer and account", Guid.NewGuid()));
            Assert.Equal("replace", replaced.Action);
            Assert.NotNull(replaced.ReplacementReceiptId);
            Assert.NotEqual(mistaken.Id, replaced.ReplacementReceiptId);
            var original = await director.GetFromJsonAsync<ReceiptBody>($"/api/finance/receipts/{mistaken.Id}", TestContext.Current.CancellationToken);
            var replacement = await director.GetFromJsonAsync<ReceiptBody>($"/api/finance/receipts/{replaced.ReplacementReceiptId}", TestContext.Current.CancellationToken);
            Assert.Equal("superseded", original!.State);
            Assert.Equal("0", original.UnappliedAmount);
            Assert.Equal("current", replacement!.State);
            Assert.Equal("Unapplied", replacement.Effect);
            Assert.Equal("Ani Barseghyan", replacement.CustomerName);
            Assert.Equal(bank.Id, replacement.AccountId);
            Assert.Contains(mistaken.Id, replacement.Chain!.Select(entry => entry.ReceiptId));
            var accounts = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal("0", accounts!.Accounts.Single(account => account.Id == cash.Id).Balance);
            Assert.Equal("500", accounts.Accounts.Single(account => account.Id == bank.Id).Balance);
            var spent = await CreateReceiptAsync(director, cash.Id, "company", company.Id, "500", "2026-10-02", Guid.NewGuid(), null);
            await CreateTransferAsync(director, cash.Id, bank.Id, "400", Today, Guid.NewGuid());
            var tooSmall = await PostCorrectionAsync(director, spent.Id, "replace", cash.Id, "company", company.Id, "100", "2026-10-02", null, "Too small", Guid.NewGuid());
            var breach = await AuthClient.AssertErrorAsync(tooSmall, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains("below zero", breach.Errors!["targetReceiptId"][0], StringComparison.OrdinalIgnoreCase);
            Assert.Equal("100", (await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken))!.Accounts.Single(account => account.Id == cash.Id).Balance);
            var stale = await AuthClient.AssertErrorAsync(await PostCorrectionAsync(director, mistaken.Id, "void", null, null, null, null, null, null, "Again", Guid.NewGuid()), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(CorrectionRules.StaleTargetMessage, stale.Errors!["targetReceiptId"][0]);

            var voidedKey = Guid.NewGuid();
            var voided = await ReadCorrectionAsync(await PostCorrectionAsync(director, replacement.Id, "void", null, null, null, null, null, null, "Not received", voidedKey));
            Assert.Equal("void", voided.Action);
            Assert.Null(voided.ReplacementReceiptId);
            var closed = await director.GetFromJsonAsync<ReceiptBody>($"/api/finance/receipts/{replacement.Id}", TestContext.Current.CancellationToken);
            Assert.Equal("voided", closed!.State);
            var afterVoid = await director.GetFromJsonAsync<AccountPage>("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal("100", afterVoid!.Accounts.Single(account => account.Id == cash.Id).Balance);
            Assert.Equal("400", afterVoid.Accounts.Single(account => account.Id == bank.Id).Balance);
            await AuthClient.AssertErrorAsync(await PostCorrectionAsync(director, mistaken.Id, "replace", cash.Id, "company", company.Id, "500", "2026-10-02", null, "Revive", Guid.NewGuid()), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            var beforeVoidAttempt = await CountAsync("finance.receipt_corrections");
            fixture.Factory.ReceiptFault.AfterOffset = 1;
            var fresh = await CreateReceiptAsync(director, cash.Id, "company", company.Id, "10", Today, Guid.NewGuid(), null);
            await AuthClient.AssertErrorAsync(await PostCorrectionAsync(director, fresh.Id, "void", null, null, null, null, null, null, "Offset fails", Guid.NewGuid()), HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            fixture.Factory.ReceiptFault.Clear();
            Assert.Equal("current", (await director.GetFromJsonAsync<ReceiptBody>($"/api/finance/receipts/{fresh.Id}", TestContext.Current.CancellationToken))!.State);
            Assert.Equal(beforeVoidAttempt, await CountAsync("finance.receipt_corrections"));

            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.ReceiptFault.ArmLock(entered, release.Task);
            try
            {
                var first = PostCorrectionAsync(director, fresh.Id, "void", null, null, null, null, null, null, "Race", Guid.NewGuid());
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
                var other = PostCorrectionAsync(second, fresh.Id, "void", null, null, null, null, null, null, "Other key", Guid.NewGuid());
                release.TrySetResult();
                await ReadCorrectionAsync(await first);
                var duplicate = await AuthClient.AssertErrorAsync(await other, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Equal(CorrectionRules.StaleTargetMessage, duplicate.Errors!["targetReceiptId"][0]);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.ReceiptFault.Clear();
            }

            Assert.Equal("voided", (await director.GetFromJsonAsync<ReceiptBody>($"/api/finance/receipts/{fresh.Id}", TestContext.Current.CancellationToken))!.State);
            var recovered = await director.GetFromJsonAsync<CorrectionBody>($"/api/finance/receipt-corrections/recoveries/{voidedKey}", TestContext.Current.CancellationToken);
            Assert.Equal(voided.Id, recovered!.Id);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.ReceiptFault.Clear();
        }
    }

    [Fact]
    public async Task Receipt_DatabaseRejectsAMissingMismatchedOrLateMovement()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var cash = await CreateAccountAsync(director, "Desk cash", "cash", Today, "0");
            var company = await CreateCompanyAsync(director, "North Print", true, true);
            var saved = await CreateReceiptAsync(director, cash.Id, "company", company.Id, "10", Today, Guid.NewGuid(), null);
            Guid actorId;
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                actorId = await db.Users.Where(user => user.Username == "director").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
            }

            await AssertShapeRejectedAsync(actorId, cash.Id, company.Id, "missing");
            await AssertShapeRejectedAsync(actorId, cash.Id, company.Id, "mismatch");
            await AssertShapeRejectedAsync(actorId, cash.Id, company.Id, "transfer");
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                var late = db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO finance.movements (
                        id, account_id, receipt_id, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
                    VALUES (
                        {Guid.CreateVersion7()}, {cash.Id}, {saved.Id}, {"in"}, {"customer_receipt"}, {10m}, {"AMD"}, {new DateOnly(2026, 10, 16)}, {2}, {actorId}, {DateTimeOffset.UnixEpoch})
                    """,
                    TestContext.Current.CancellationToken);
                await Assert.ThrowsAnyAsync<Exception>(async () => await late);
                var changed = db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE finance.receipts SET note = {"changed"} WHERE id = {saved.Id}",
                    TestContext.Current.CancellationToken);
                var updateError = await Assert.ThrowsAnyAsync<Exception>(async () => await changed);
                Assert.Contains("cannot be changed", ExceptionText(updateError), StringComparison.OrdinalIgnoreCase);
            }

            Assert.Equal(1, await CountAsync("finance.receipts"));
            Assert.Equal(1, await CountAsync("finance.movements"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private async Task AssertShapeRejectedAsync(Guid actorId, Guid accountId, Guid companyId, string shape)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var receiptId = Guid.CreateVersion7();
        var date = new DateOnly(2026, 10, 16);
        var declaration = ReceiptRules.Declaration;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.receipts (
                id, account_id, customer_company_id, customer_contact_id, amount, currency, business_on, note, declaration, actor_user_id, idempotency_key, recorded_at)
            VALUES (
                {receiptId}, {accountId}, {companyId}, {(Guid?)null}, {10m}, {"AMD"}, {date}, {(string?)null}, {declaration}, {actorId}, {Guid.CreateVersion7()}, {DateTimeOffset.UnixEpoch})
            """,
            TestContext.Current.CancellationToken);
        if (shape == "mismatch")
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.movements (
                    id, account_id, receipt_id, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
                VALUES (
                    {Guid.CreateVersion7()}, {accountId}, {receiptId}, {"in"}, {"customer_receipt"}, {11m}, {"AMD"}, {date}, {9}, {actorId}, {DateTimeOffset.UnixEpoch})
                """,
                TestContext.Current.CancellationToken);
        }

        Exception? exception = null;
        try
        {
            if (shape == "missing" || shape == "mismatch")
            {
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }
        }
        catch (Exception ex)
        {
            exception = ex;
        }

        if (shape == "transfer")
        {
            exception = await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.movements (
                    id, account_id, receipt_id, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
                VALUES (
                    {Guid.CreateVersion7()}, {accountId}, {receiptId}, {"in"}, {"internal_transfer"}, {10m}, {"AMD"}, {date}, {9}, {actorId}, {DateTimeOffset.UnixEpoch})
                """,
                TestContext.Current.CancellationToken));
        }

        try
        {
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }
        catch (Exception)
        {
        }

        Assert.NotNull(exception);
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
        return await ReadOkAsync<AccountBody>(response);
    }

    private static async Task<PartyBody> CreateCompanyAsync(HttpClient client, string name, bool isClient, bool isActive)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, isClient, isSupplier = !isClient, stage = "potential", isActive },
            headers: Key(Guid.NewGuid()));
        return await ReadCreatedAsync<PartyBody>(response);
    }

    private static async Task<PartyBody> CreateContactAsync(HttpClient client, string name, Guid? companyId, bool isClient)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/contacts",
            new { name, companyId, isRepresentative = companyId is not null, isClient, isSupplier = false, stage = "potential", isActive = true },
            headers: Key(Guid.NewGuid()));
        return await ReadCreatedAsync<PartyBody>(response);
    }

    private static async Task<ReceiptBody> CreateReceiptAsync(
        HttpClient client,
        Guid accountId,
        string kind,
        Guid customerId,
        string amount,
        string businessOn,
        Guid key,
        string? note) =>
        await ReadOkAsync<ReceiptBody>(await PostReceiptAsync(client, accountId, kind, customerId, amount, businessOn, key, note));

    private static Task<HttpResponseMessage> PostReceiptAsync(
        HttpClient client,
        Guid accountId,
        string kind,
        Guid customerId,
        string amount,
        string? businessOn,
        Guid key,
        string? note,
        bool confirmed = true,
        string? currency = "AMD") =>
        AuthClient.PostAsync(client, "/api/finance/receipts", new
        {
            idempotencyKey = key,
            accountId,
            customerKind = kind,
            customerId,
            amount,
            currency,
            businessOn,
            note,
            receiptDeclared = confirmed,
        });

    private static Task<HttpResponseMessage> PostCorrectionAsync(
        HttpClient client,
        Guid targetId,
        string action,
        Guid? accountId,
        string? kind,
        Guid? customerId,
        string? amount,
        string? businessOn,
        string? note,
        string reason,
        Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/receipt-corrections", new
        {
            idempotencyKey = key,
            targetReceiptId = targetId,
            action,
            accountId,
            customerKind = kind,
            customerId,
            amount,
            businessOn,
            note,
            reason,
            correctionDeclared = true,
        });

    private static async Task CreateTransferAsync(HttpClient client, Guid sourceId, Guid destinationId, string amount, string businessOn, Guid key)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/transfers", new
        {
            idempotencyKey = key,
            sourceAccountId = sourceId,
            destinationAccountId = destinationId,
            amount,
            currency = "AMD",
            businessOn,
            completionDeclared = true,
        });
        await ReadOkAsync<TransferBody>(response);
    }

    private static async Task<HistoryBody> HistoryAsync(HttpClient client, Guid accountId)
    {
        var response = await client.GetAsync($"/api/finance/accounts/{accountId}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
        return await ReadOkAsync<HistoryBody>(response);
    }

    private static async Task RejectAsync(
        HttpClient client,
        Guid accountId,
        string kind,
        Guid customerId,
        string amount,
        string? businessOn,
        string field,
        string? currency = "AMD")
    {
        var response = await PostReceiptAsync(client, accountId, kind, customerId, amount, businessOn, Guid.NewGuid(), null, true, currency);
        var error = await AuthClient.AssertErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(field, error.Errors!.Keys.Single());
    }

    private static async Task<T> ReadOkAsync<T>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<T> ReadCreatedAsync<T>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CorrectionBody> ReadCorrectionAsync(HttpResponseMessage response) =>
        await ReadOkAsync<CorrectionBody>(response);

    private static async Task<ReceiptBody> ReadReceiptAsync(HttpResponseMessage response) =>
        await ReadOkAsync<ReceiptBody>(response);

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        return (await ReadCreatedAsync<IdBody>(response)).Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json);
    }

    private async Task AssertUnchangedAsync(MoneyCounts before, Guid accountId, decimal opening)
    {
        Assert.Equal(before, await CountsAsync());
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(opening, await db.Accounts.Where(account => account.Id == accountId).Select(account => account.OpeningAmount).SingleAsync(TestContext.Current.CancellationToken));
    }

    private async Task<MoneyCounts> CountsAsync() =>
        new(
            await CountAsync("finance.obligations"),
            await CountAsync("finance.obligation_adjustments"),
            await CountAsync("purchasing.purchases"),
            await CountAsync("purchasing.cost_allocations"),
            await CountAsync("work.orders"),
            await CountAsync("work.projects"),
            await CountAsync("work.agreed_price_versions"));

    private async Task<int> CountAsync(string table)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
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

    private static Dictionary<string, string> Key(Guid key) => new() { ["Idempotency-Key"] = key.ToString() };

    private sealed record MoneyCounts(int Obligations, int Adjustments, int Purchases, int Allocations, int Orders, int Projects, int AgreedPrices);

    private sealed record AccountBody(Guid Id, string Balance);

    private sealed record AccountPage(AccountBody[] Accounts, string BalanceTotal);

    private sealed record PartyBody(Guid Id, string Name);

    private sealed record IdBody(Guid Id);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record CustomerPage(CustomerItem[] Customers);

    private sealed record CustomerItem(string Name);

    private sealed record ReceiptPage(int TotalCount);

    private sealed record TransferBody(Guid Id);

    private sealed record HistoryBody(string Balance, HistoryEntry[] Entries);

    private sealed record HistoryEntry(string Label, Guid? TransferId, string? CounterpartyAccountName);

    private sealed record ReceiptBody(
        Guid Id,
        Guid? AccountId,
        string? CustomerName,
        bool? CustomerIsActive,
        string? Amount,
        string? Note,
        string? Effect,
        string? UnappliedAmount,
        string? Declaration,
        string? State,
        ReceiptChainEntry[]? Chain);

    private sealed record ReceiptChainEntry(Guid ReceiptId);

    private sealed record CorrectionBody(Guid Id, string Action, Guid? ReplacementReceiptId);
}

using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Probe;
using Lithograph.Domain.Modules.Reporting;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Lithograph.IntegrationTests;

[CollectionDefinition(nameof(AccessDatabaseCollection))]
public sealed class AccessDatabaseCollection : ICollectionFixture<AccessDatabaseFixture>;

public sealed class AccessDatabaseFixture : IAsyncLifetime
{
    public LithographApiFactory Factory { get; private set; } = null!;

    public string ConnectionString { get; private set; } = string.Empty;

    public ValueTask InitializeAsync() => InitializeAsync(browser: false);

    internal async ValueTask InitializeAsync(bool browser)
    {
        ConnectionString = TestDatabaseGuard.Approve(
            TestSettings.TestingProcess,
            TestSettings.TestConnectionString,
            TestSettings.ApplicationConnectionString);

        var options = new DbContextOptionsBuilder<LithographDbContext>();
        options.UseLithographNpgsql(ConnectionString);
        await using (var db = new LithographDbContext(options.Options, Options.Create(new PersistenceOptions())))
        {
            await db.Database.MigrateAsync();
        }

        Factory = new LithographApiFactory(
            ConnectionString,
            synchronizeCatalog: true,
            enableSetupFault: true,
            loginPermitLimit: 100,
            loginWindowSeconds: 1);
        if (browser)
        {
            Factory.UseKestrel(0);
            Factory.StartServer();
            RequireUnchangedTarget();
        }
        using var client = Factory.CreateClient();
        await ResetAsync();
    }

    public async ValueTask DisposeAsync() => await Factory.DisposeAsync();

    // Cleanup for an already-current browser fixture, without the collection initializer's MigrateAsync.
    internal static async Task ResetExistingBrowserDatabaseAsync()
    {
        var approved = TestDatabaseGuard.Approve(TestSettings.TestingProcess,
            TestSettings.TestConnectionString, TestSettings.ApplicationConnectionString);
        await using var cleanup = new AccessDatabaseFixture { Factory = new LithographApiFactory(approved) };
        using var client = cleanup.Factory.CreateClient();
        await using var scope = cleanup.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(TestDatabaseGuard.AllowedDatabase, db.Database.GetDbConnection().Database);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
        await cleanup.ResetAsync();
        Assert.True((await client.GetFromJsonAsync<SetupStatusBody>("/api/auth/setup-status", TestContext.Current.CancellationToken))!.RequiresSetup);
        Assert.Equal(0, await db.Users.CountAsync(TestContext.Current.CancellationToken));
    }

    internal void RequireUnchangedTarget()
    {
        var approved = TestDatabaseGuard.Approve(TestSettings.TestingProcess,
            TestSettings.TestConnectionString, TestSettings.ApplicationConnectionString);
        if (approved != ConnectionString)
            throw new UnsafeTestDatabaseException("Fixture target changed before reset.");
    }

    public async Task ResetAsync()
    {
        Factory.Clock.Reset();
        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAccessCatalog>().SynchronizeAsync();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            TRUNCATE reporting.allocated_cost_shares, reporting.allocated_cost_versions, reporting.allocated_cost_templates,
                     finance.opening_facts, finance.opening_revisions, finance.loan_epochs,
                     finance.loan_events, finance.balance_checks, finance.salary_advance_applications, finance.salary_advance_epochs, finance.salary_advances,
                     finance.salary_payment_allocations, finance.salary_allocation_epochs, finance.salary_payments,
                     finance.salary_obligations, finance.salary_periods
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.obligation_adjustments DISABLE TRIGGER USER;
                ALTER TABLE purchasing.purchase_corrections DISABLE TRIGGER USER;
                ALTER TABLE purchasing.purchase_lines DISABLE TRIGGER USER;
                ALTER TABLE purchasing.purchases DISABLE TRIGGER USER;
                DELETE FROM finance.obligation_adjustments;
                ALTER TABLE finance.receipt_allocations DISABLE TRIGGER USER;
                DELETE FROM finance.receipt_allocations;
                ALTER TABLE finance.receipt_allocations ENABLE TRIGGER USER;
                ALTER TABLE finance.movements DISABLE TRIGGER USER;
                ALTER TABLE finance.supplier_payment_applications DISABLE TRIGGER USER;
                ALTER TABLE finance.supplier_payments DISABLE TRIGGER USER;
                ALTER TABLE finance.supplier_payment_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.supplier_advance_releases DISABLE TRIGGER USER;
                ALTER TABLE finance.supplier_advance_applications DISABLE TRIGGER USER;
                ALTER TABLE finance.supplier_advance_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.supplier_advances DISABLE TRIGGER USER;
                ALTER TABLE finance.supplier_refund_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.supplier_refunds DISABLE TRIGGER USER;
                DELETE FROM finance.movements
                WHERE supplier_payment_id IS NOT NULL
                   OR supplier_payment_correction_id IS NOT NULL
                   OR supplier_advance_id IS NOT NULL
                   OR supplier_advance_correction_id IS NOT NULL
                   OR supplier_refund_id IS NOT NULL
                   OR supplier_refund_correction_id IS NOT NULL;
                WHILE EXISTS (SELECT 1 FROM finance.supplier_refund_corrections) LOOP
                    DELETE FROM finance.supplier_refund_corrections AS child
                    WHERE NOT EXISTS (
                        SELECT 1 FROM finance.supplier_refund_corrections AS parent
                        WHERE parent.target_correction_id = child.id);
                END LOOP;
                DELETE FROM finance.supplier_refunds;
                ALTER TABLE finance.supplier_refunds ENABLE TRIGGER USER;
                ALTER TABLE finance.supplier_refund_corrections ENABLE TRIGGER USER;
                DELETE FROM finance.supplier_advance_releases;
                DELETE FROM finance.supplier_advance_applications;
                WHILE EXISTS (SELECT 1 FROM finance.supplier_advance_corrections) LOOP
                    DELETE FROM finance.supplier_advance_corrections AS child
                    WHERE NOT EXISTS (
                        SELECT 1 FROM finance.supplier_advance_corrections AS parent
                        WHERE parent.target_correction_id = child.id);
                END LOOP;
                DELETE FROM finance.supplier_advance_epochs;
                DELETE FROM finance.supplier_advances;
                ALTER TABLE finance.supplier_advances ENABLE TRIGGER USER;
                ALTER TABLE finance.supplier_advance_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.supplier_advance_applications ENABLE TRIGGER USER;
                ALTER TABLE finance.supplier_advance_releases ENABLE TRIGGER USER;
                DELETE FROM finance.supplier_payment_applications;
                WHILE EXISTS (SELECT 1 FROM finance.supplier_payment_corrections) LOOP
                    DELETE FROM finance.supplier_payment_corrections AS child
                    WHERE NOT EXISTS (
                        SELECT 1 FROM finance.supplier_payment_corrections AS parent
                        WHERE parent.target_correction_id = child.id);
                END LOOP;
                DELETE FROM finance.supplier_payments;
                ALTER TABLE finance.supplier_payment_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.supplier_payments ENABLE TRIGGER USER;
                ALTER TABLE finance.supplier_payment_applications ENABLE TRIGGER USER;
                ALTER TABLE finance.movements ENABLE TRIGGER USER;
            EXCEPTION
                WHEN OTHERS THEN
                    ALTER TABLE finance.supplier_refunds ENABLE TRIGGER USER;
                    ALTER TABLE finance.supplier_refund_corrections ENABLE TRIGGER USER;
                    ALTER TABLE finance.supplier_advances ENABLE TRIGGER USER;
                    ALTER TABLE finance.supplier_advance_corrections ENABLE TRIGGER USER;
                    ALTER TABLE finance.supplier_advance_applications ENABLE TRIGGER USER;
                    ALTER TABLE finance.supplier_advance_releases ENABLE TRIGGER USER;
                    ALTER TABLE finance.supplier_payment_corrections ENABLE TRIGGER USER;
                    ALTER TABLE finance.supplier_payments ENABLE TRIGGER USER;
                    ALTER TABLE finance.supplier_payment_applications ENABLE TRIGGER USER;
                    ALTER TABLE finance.movements ENABLE TRIGGER USER;
                    ALTER TABLE finance.receipt_allocations ENABLE TRIGGER USER;
                    ALTER TABLE finance.obligation_adjustments ENABLE TRIGGER USER;
                    ALTER TABLE purchasing.purchases ENABLE TRIGGER USER;
                    ALTER TABLE purchasing.purchase_lines ENABLE TRIGGER USER;
                    ALTER TABLE purchasing.purchase_corrections ENABLE TRIGGER USER;
                    RAISE;
            END $$;
            """);
            await db.Database.ExecuteSqlRawAsync(
                """
                DO $$
                BEGIN
                    ALTER TABLE finance.movements DISABLE TRIGGER USER;
                    ALTER TABLE finance.reimbursement_payout_corrections DISABLE TRIGGER USER;
                    ALTER TABLE finance.customer_refund_corrections DISABLE TRIGGER USER;
                    ALTER TABLE finance.customer_refunds DISABLE TRIGGER USER;
                    ALTER TABLE finance.cancellation_decisions DISABLE TRIGGER USER;
                    DELETE FROM finance.movements WHERE reimbursement_payout_correction_id IS NOT NULL;
                    DELETE FROM finance.reimbursement_payout_corrections;
                    DELETE FROM finance.movements WHERE customer_refund_id IS NOT NULL OR customer_refund_correction_id IS NOT NULL OR reimbursement_id IS NOT NULL;
                    DELETE FROM finance.reimbursement_payout_epochs;
                    DELETE FROM finance.customer_refund_corrections;
                    DELETE FROM finance.customer_refunds;
                    DELETE FROM finance.customer_refund_epochs;
                    DELETE FROM finance.cancellation_decisions;
                    ALTER TABLE finance.movements ENABLE TRIGGER USER;
                    ALTER TABLE finance.reimbursement_payout_corrections ENABLE TRIGGER USER;
                    ALTER TABLE finance.customer_refund_corrections ENABLE TRIGGER USER;
                    ALTER TABLE finance.customer_refunds ENABLE TRIGGER USER;
                    ALTER TABLE finance.cancellation_decisions ENABLE TRIGGER USER;
                EXCEPTION
                    WHEN OTHERS THEN
                        ALTER TABLE finance.movements ENABLE TRIGGER USER;
                        ALTER TABLE finance.reimbursement_payout_corrections ENABLE TRIGGER USER;
                        ALTER TABLE finance.customer_refund_corrections ENABLE TRIGGER USER;
                        ALTER TABLE finance.customer_refunds ENABLE TRIGGER USER;
                        ALTER TABLE finance.cancellation_decisions ENABLE TRIGGER USER;
                        RAISE;
                END $$;
                """);

        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.expense_advance_applications DISABLE TRIGGER USER;
                ALTER TABLE finance.approved_reimbursements DISABLE TRIGGER USER;
                ALTER TABLE finance.personal_contributions DISABLE TRIGGER USER;
                DELETE FROM finance.expense_advance_applications;
                DELETE FROM finance.approved_reimbursements;
                DELETE FROM finance.personal_contributions;
                ALTER TABLE finance.personal_contributions ENABLE TRIGGER USER;
                ALTER TABLE finance.approved_reimbursements ENABLE TRIGGER USER;
                ALTER TABLE finance.expense_advance_applications ENABLE TRIGGER USER;
            EXCEPTION
                WHEN OTHERS THEN
                    ALTER TABLE finance.personal_contributions ENABLE TRIGGER USER;
                    ALTER TABLE finance.approved_reimbursements ENABLE TRIGGER USER;
                    ALTER TABLE finance.expense_advance_applications ENABLE TRIGGER USER;
                    RAISE;
            END $$;
            """);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM finance.obligations");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.agreed_price_versions");
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE calculation.results DISABLE TRIGGER USER;
                ALTER TABLE calculation.result_inputs DISABLE TRIGGER USER;
                ALTER TABLE calculation.result_rates DISABLE TRIGGER USER;
                ALTER TABLE calculation.result_outputs DISABLE TRIGGER USER;
                DELETE FROM calculation.result_outputs;
                DELETE FROM calculation.result_inputs;
                DELETE FROM calculation.result_rates;
                DELETE FROM calculation.results;
                ALTER TABLE calculation.results ENABLE TRIGGER USER;
                ALTER TABLE calculation.result_inputs ENABLE TRIGGER USER;
                ALTER TABLE calculation.result_rates ENABLE TRIGGER USER;
                ALTER TABLE calculation.result_outputs ENABLE TRIGGER USER;
            END $$;
            """);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM purchasing.cost_allocation_versions");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM purchasing.cost_allocations");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM purchasing.cost_allocation_revisions");
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE purchasing.purchase_supplier_price_versions DISABLE TRIGGER USER;
                DELETE FROM purchasing.purchase_supplier_price_versions;
                DELETE FROM purchasing.purchase_supplier_prices;
                ALTER TABLE purchasing.purchase_supplier_price_versions ENABLE TRIGGER USER;
                DELETE FROM purchasing.purchase_corrections;
                DELETE FROM purchasing.purchase_lines;
                DELETE FROM purchasing.purchases;
                ALTER TABLE purchasing.purchases ENABLE TRIGGER USER;
                ALTER TABLE purchasing.purchase_lines ENABLE TRIGGER USER;
                ALTER TABLE purchasing.purchase_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.obligation_adjustments ENABLE TRIGGER USER;
            END $$;
            """);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM purchasing.supplier_quotation_versions");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM purchasing.supplier_quotations");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM purchasing.internal_rate_versions");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM purchasing.internal_rates");
        await db.Database.ExecuteSqlRawAsync("UPDATE work.order_types SET calculator_template_id = NULL");
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE calculation.template_versions DISABLE TRIGGER USER;
                ALTER TABLE calculation.template_elements DISABLE TRIGGER USER;
                ALTER TABLE calculation.release_authorizations DISABLE TRIGGER USER;
                ALTER TABLE calculation.unit_codes DISABLE TRIGGER USER;
                DELETE FROM calculation.release_authorizations;
                DELETE FROM calculation.template_elements;
                DELETE FROM calculation.template_versions;
                DELETE FROM calculation.templates;
                DELETE FROM calculation.unit_codes;
                ALTER TABLE calculation.template_versions ENABLE TRIGGER USER;
                ALTER TABLE calculation.template_elements ENABLE TRIGGER USER;
                ALTER TABLE calculation.release_authorizations ENABLE TRIGGER USER;
                ALTER TABLE calculation.unit_codes ENABLE TRIGGER USER;
            END $$;
            """);
        await db.Database.ExecuteSqlRawAsync("UPDATE catalog.field_definitions SET default_choice_id = NULL");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM catalog.field_values");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM catalog.catalog_items");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM catalog.field_choices");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM catalog.field_definition_versions");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM catalog.field_definitions");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM catalog.parameter_categories");
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.obligation_adjustments DISABLE TRIGGER USER;
                DELETE FROM finance.obligation_adjustments;
                ALTER TABLE finance.obligation_adjustments ENABLE TRIGGER USER;
                ALTER TABLE finance.receipt_allocations DISABLE TRIGGER USER;
                DELETE FROM finance.receipt_allocations;
                ALTER TABLE finance.receipt_allocations ENABLE TRIGGER USER;
            END $$;
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.movements DISABLE TRIGGER USER;
                ALTER TABLE finance.reimbursement_payout_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.customer_refund_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.customer_refunds DISABLE TRIGGER USER;
                ALTER TABLE finance.cancellation_decisions DISABLE TRIGGER USER;
                DELETE FROM finance.movements WHERE reimbursement_payout_correction_id IS NOT NULL;
                DELETE FROM finance.reimbursement_payout_corrections;
                DELETE FROM finance.movements WHERE customer_refund_id IS NOT NULL OR customer_refund_correction_id IS NOT NULL OR reimbursement_id IS NOT NULL;
                DELETE FROM finance.reimbursement_payout_epochs;
                DELETE FROM finance.customer_refund_corrections;
                DELETE FROM finance.customer_refunds;
                DELETE FROM finance.customer_refund_epochs;
                DELETE FROM finance.cancellation_decisions;
                ALTER TABLE finance.movements ENABLE TRIGGER USER;
                ALTER TABLE finance.reimbursement_payout_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.customer_refund_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.customer_refunds ENABLE TRIGGER USER;
                ALTER TABLE finance.cancellation_decisions ENABLE TRIGGER USER;
            EXCEPTION
                WHEN OTHERS THEN
                    ALTER TABLE finance.movements ENABLE TRIGGER USER;
                    ALTER TABLE finance.reimbursement_payout_corrections ENABLE TRIGGER USER;
                    ALTER TABLE finance.customer_refund_corrections ENABLE TRIGGER USER;
                    ALTER TABLE finance.customer_refunds ENABLE TRIGGER USER;
                    ALTER TABLE finance.cancellation_decisions ENABLE TRIGGER USER;
                    RAISE;
            END $$;
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.expense_advance_applications DISABLE TRIGGER USER;
                ALTER TABLE finance.approved_reimbursements DISABLE TRIGGER USER;
                ALTER TABLE finance.personal_contributions DISABLE TRIGGER USER;
                DELETE FROM finance.expense_advance_applications;
                DELETE FROM finance.approved_reimbursements;
                DELETE FROM finance.personal_contributions;
                ALTER TABLE finance.personal_contributions ENABLE TRIGGER USER;
                ALTER TABLE finance.approved_reimbursements ENABLE TRIGGER USER;
                ALTER TABLE finance.expense_advance_applications ENABLE TRIGGER USER;
            EXCEPTION
                WHEN OTHERS THEN
                    ALTER TABLE finance.personal_contributions ENABLE TRIGGER USER;
                    ALTER TABLE finance.approved_reimbursements ENABLE TRIGGER USER;
                    ALTER TABLE finance.expense_advance_applications ENABLE TRIGGER USER;
                    RAISE;
            END $$;
            """);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM finance.obligations");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.agreed_price_versions");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.checklist_assignments");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.checklist_items");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.image_attachments");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.folder_links");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.activity");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.team_assignments");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.orders");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.projects");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.order_types");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.reference_counters");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM platform.idempotency_records");
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.movements DISABLE TRIGGER USER;
                ALTER TABLE finance.receipt_allocations DISABLE TRIGGER USER;
                ALTER TABLE finance.receipt_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.receipts DISABLE TRIGGER USER;
                DELETE FROM finance.movements;
                DELETE FROM finance.receipt_allocations;
                DELETE FROM finance.receipt_corrections;
                DELETE FROM finance.allocation_serial;
                DELETE FROM finance.receipts;
                ALTER TABLE finance.receipts ENABLE TRIGGER USER;
                ALTER TABLE finance.receipt_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.receipt_allocations ENABLE TRIGGER USER;
                ALTER TABLE finance.movements ENABLE TRIGGER USER;
            END $$;
            """);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM partners.contacts");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM partners.companies");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM company.profile");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM files.stored_files");
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.movements DISABLE TRIGGER USER;
                ALTER TABLE finance.transfer_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.transfers DISABLE TRIGGER USER;
                DELETE FROM finance.movements;
                WHILE EXISTS (SELECT 1 FROM finance.transfer_corrections) LOOP
                    DELETE FROM finance.transfer_corrections AS child
                    WHERE NOT EXISTS (
                        SELECT 1 FROM finance.transfer_corrections AS parent
                        WHERE parent.target_correction_id = child.id);
                END LOOP;
                DELETE FROM finance.transfers;
                ALTER TABLE finance.transfers ENABLE TRIGGER USER;
                ALTER TABLE finance.transfer_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.movements ENABLE TRIGGER USER;
                ALTER TABLE finance.expense_advance_applications DISABLE TRIGGER USER;
                ALTER TABLE finance.expense_advance_returns DISABLE TRIGGER USER;
                ALTER TABLE finance.expense_advances DISABLE TRIGGER USER;
                DELETE FROM finance.expense_advance_applications;
                DELETE FROM finance.expense_advance_returns;
                DELETE FROM finance.expense_advance_epochs;
                DELETE FROM finance.expense_advances;
                ALTER TABLE finance.expense_advance_applications ENABLE TRIGGER USER;
                ALTER TABLE finance.expense_advance_returns ENABLE TRIGGER USER;
                ALTER TABLE finance.expense_advances ENABLE TRIGGER USER;
                ALTER TABLE finance.accounts DISABLE TRIGGER USER;
                DELETE FROM finance.accounts;
                ALTER TABLE finance.accounts ENABLE TRIGGER USER;
            END $$;
            """);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM people.employees");
        TestStorageCleanup.EraseManagedFiles(Factory.StoragePath);
        Factory.TestOwners.Clear();
        Factory.FileFault.Clear();
        Factory.PriceFault.Clear();
        Factory.PurchaseFault.Clear();
        Factory.AccountFault.Clear();
        Factory.AccountReadFault.Clear();
        Factory.TransferFault.Clear();
        Factory.TransferCorrectionFault.Clear();
        Factory.ReceiptFault.Clear();
        Factory.AllocationFault.Clear();
        Factory.AllocationReadFault.Clear();
        Factory.CorrectionFault.Clear();
        Factory.SupplierPaymentCorrectionFault.Clear();
        Factory.CalculationFault.Clear();
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.changes");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.sessions");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.user_roles");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.users");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM access.role_permissions WHERE role_id IN (SELECT id FROM access.roles WHERE is_system = false)");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.roles WHERE is_system = false");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.permissions WHERE module IN ('salary_test', 'balance_check_test', 'loan_test', 'reporting_test')");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM access.role_permissions WHERE permission_id IN (SELECT id FROM access.permissions WHERE code LIKE 'boundary.%')");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.permissions WHERE code LIKE 'boundary.%'");
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE access.installation_state
            SET initialized_at = NULL, initial_local_director_id = NULL, local_finance_employee_id = NULL
            """);
        if (Factory.SetupFault is not null)
        {
            Factory.SetupFault.Remaining = 0;
        }
    }
}

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class AccessAuthenticationTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ReplacementPassword = "Test-Director-2";

    [Fact]
    public async Task FreshDatabase_ReportsSetupRequired_AndHasNoUsers()
    {
        await fixture.ResetAsync();
        using var client = fixture.Factory.CreateClient();

        var status = await client.GetFromJsonAsync<SetupStatusBody>("/api/auth/setup-status", TestContext.Current.CancellationToken);

        Assert.NotNull(status);
        Assert.True(status.RequiresSetup);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(0, await db.Users.CountAsync(TestContext.Current.CancellationToken));
        Assert.False(await db.Set<AllocatedCostTemplate>().AnyAsync(TestContext.Current.CancellationToken));
        Assert.False(await db.Set<AllocatedCostVersion>().AnyAsync(TestContext.Current.CancellationToken));
        Assert.False(await db.Set<AllocatedCostShare>().AnyAsync(TestContext.Current.CancellationToken));
        Assert.False(await db.BalanceChecks.AnyAsync(TestContext.Current.CancellationToken));
        Assert.False(await db.LoanEvents.AnyAsync(TestContext.Current.CancellationToken));
        Assert.False(await db.Movements.AnyAsync(TestContext.Current.CancellationToken));
        Assert.False(await db.IdempotencyRecords.AnyAsync(r => r.CommandType == LoanAccess.Record, TestContext.Current.CancellationToken));
        var permissionCodes = await db.Permissions.Select(permission => permission.Code).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(PermissionCatalog.All.Select(definition => definition.Code).Order(StringComparer.Ordinal).ToArray(), permissionCodes.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(1, await db.Roles.CountAsync(role => role.IsSystem && role.NormalizedName == DirectorRole.NormalizedName, TestContext.Current.CancellationToken));
        Assert.Equal(PermissionCatalog.All.Count, await db.RolePermissions.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ConcurrentSetup_CreatesOneDirector_AndSetupStaysClosed()
    {
        await fixture.ResetAsync();
        using var first = fixture.Factory.CreateClient();
        using var second = fixture.Factory.CreateClient();
        var firstToken = await AuthClient.TokenAsync(first);
        var secondToken = await AuthClient.TokenAsync(second);

        var results = await Task.WhenAll(
            AuthClient.PostAsync(first, "/api/auth/setup", new { password = Password }, firstToken),
            AuthClient.PostAsync(second, "/api/auth/setup", new { password = Password }, secondToken));

        Assert.Equal(1, results.Count(response => response.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(1, results.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var user = await db.Users.Include(candidate => candidate.RoleAssignments).ThenInclude(assignment => assignment.Role)
            .SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Usernames.Director, user.Username);
        Assert.Equal(Usernames.Normalize(Usernames.Director), user.NormalizedUsername);
        Assert.Equal(DirectorRole.NormalizedName, user.RoleAssignments.Single().Role.NormalizedName);
        Assert.NotEqual(Password, user.PasswordHash);
        Assert.DoesNotContain(Password, user.PasswordHash, StringComparison.Ordinal);

        var again = await AuthClient.PostAsync(first, "/api/auth/setup", new { password = ReplacementPassword });
        await AuthClient.AssertErrorAsync(again, HttpStatusCode.Conflict, "SETUP_ALREADY_COMPLETED");

        await db.Database.ExecuteSqlRawAsync("DELETE FROM finance.obligation_adjustments", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.receipt_allocations DISABLE TRIGGER USER;
                DELETE FROM finance.receipt_allocations;
                ALTER TABLE finance.receipt_allocations ENABLE TRIGGER USER;
            END $$;
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.movements DISABLE TRIGGER USER;
                ALTER TABLE finance.reimbursement_payout_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.customer_refund_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.customer_refunds DISABLE TRIGGER USER;
                ALTER TABLE finance.cancellation_decisions DISABLE TRIGGER USER;
                DELETE FROM finance.movements WHERE reimbursement_payout_correction_id IS NOT NULL;
                DELETE FROM finance.reimbursement_payout_corrections;
                DELETE FROM finance.movements WHERE customer_refund_id IS NOT NULL OR customer_refund_correction_id IS NOT NULL OR reimbursement_id IS NOT NULL;
                DELETE FROM finance.reimbursement_payout_epochs;
                DELETE FROM finance.customer_refund_corrections;
                DELETE FROM finance.customer_refunds;
                DELETE FROM finance.customer_refund_epochs;
                DELETE FROM finance.cancellation_decisions;
                ALTER TABLE finance.movements ENABLE TRIGGER USER;
                ALTER TABLE finance.reimbursement_payout_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.customer_refund_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.customer_refunds ENABLE TRIGGER USER;
                ALTER TABLE finance.cancellation_decisions ENABLE TRIGGER USER;
            EXCEPTION
                WHEN OTHERS THEN
                    ALTER TABLE finance.movements ENABLE TRIGGER USER;
                    ALTER TABLE finance.reimbursement_payout_corrections ENABLE TRIGGER USER;
                    ALTER TABLE finance.customer_refund_corrections ENABLE TRIGGER USER;
                    ALTER TABLE finance.customer_refunds ENABLE TRIGGER USER;
                    ALTER TABLE finance.cancellation_decisions ENABLE TRIGGER USER;
                    RAISE;
            END $$;
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.approved_reimbursements DISABLE TRIGGER USER;
                ALTER TABLE finance.personal_contributions DISABLE TRIGGER USER;
                DELETE FROM finance.approved_reimbursements;
                DELETE FROM finance.personal_contributions;
                ALTER TABLE finance.personal_contributions ENABLE TRIGGER USER;
                ALTER TABLE finance.approved_reimbursements ENABLE TRIGGER USER;
            EXCEPTION
                WHEN OTHERS THEN
                    ALTER TABLE finance.personal_contributions ENABLE TRIGGER USER;
                    ALTER TABLE finance.approved_reimbursements ENABLE TRIGGER USER;
                    RAISE;
            END $$;
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM finance.obligations", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.agreed_price_versions", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.checklist_assignments", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.checklist_items", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.image_attachments", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.folder_links", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.activity", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.team_assignments", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.orders", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.projects", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.order_types", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM work.reference_counters", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM platform.idempotency_records", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM partners.contacts", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM partners.companies", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM company.profile", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM files.stored_files", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            BEGIN
                ALTER TABLE finance.movements DISABLE TRIGGER USER;
                ALTER TABLE finance.transfer_corrections DISABLE TRIGGER USER;
                ALTER TABLE finance.transfers DISABLE TRIGGER USER;
                DELETE FROM finance.movements;
                WHILE EXISTS (SELECT 1 FROM finance.transfer_corrections) LOOP
                    DELETE FROM finance.transfer_corrections AS child
                    WHERE NOT EXISTS (
                        SELECT 1 FROM finance.transfer_corrections AS parent
                        WHERE parent.target_correction_id = child.id);
                END LOOP;
                DELETE FROM finance.transfers;
                ALTER TABLE finance.transfers ENABLE TRIGGER USER;
                ALTER TABLE finance.transfer_corrections ENABLE TRIGGER USER;
                ALTER TABLE finance.movements ENABLE TRIGGER USER;
                ALTER TABLE finance.expense_advance_applications DISABLE TRIGGER USER;
                ALTER TABLE finance.expense_advance_returns DISABLE TRIGGER USER;
                ALTER TABLE finance.expense_advances DISABLE TRIGGER USER;
                DELETE FROM finance.expense_advance_applications;
                DELETE FROM finance.expense_advance_returns;
                DELETE FROM finance.expense_advance_epochs;
                DELETE FROM finance.expense_advances;
                ALTER TABLE finance.expense_advance_applications ENABLE TRIGGER USER;
                ALTER TABLE finance.expense_advance_returns ENABLE TRIGGER USER;
                ALTER TABLE finance.expense_advances ENABLE TRIGGER USER;
                ALTER TABLE finance.accounts DISABLE TRIGGER USER;
                DELETE FROM finance.accounts;
                ALTER TABLE finance.accounts ENABLE TRIGGER USER;
            END $$;
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM people.employees", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.changes", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.sessions", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.user_roles", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM access.users", TestContext.Current.CancellationToken);
        var status = await first.GetFromJsonAsync<SetupStatusBody>("/api/auth/setup-status", TestContext.Current.CancellationToken);
        Assert.False(status!.RequiresSetup);
        var afterDelete = await AuthClient.PostAsync(first, "/api/auth/setup", new { password = ReplacementPassword });
        await AuthClient.AssertErrorAsync(afterDelete, HttpStatusCode.Conflict, "SETUP_ALREADY_COMPLETED");
        Assert.Equal(0, await db.Users.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Login_AcceptsNormalizedUsername_AndHidesUnknownFromWrongPassword()
    {
        await fixture.ResetAsync();
        using var client = fixture.Factory.CreateClient();
        fixture.Factory.Logs.Clear();
        await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });

        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username = " Director ", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var current = await login.Content.ReadFromJsonAsync<CurrentUserBody>(TestContext.Current.CancellationToken);
        Assert.Equal("director", current!.Username);
        Assert.Contains("Director", current.Roles);
        Assert.Equal(PermissionCatalog.All.Count, current.Permissions.Length);
        Assert.Contains(PermissionCatalog.ViewSellingPrice.Code, current.Permissions);
        var sessionCookie = SessionCookieValue(login);
        Assert.DoesNotContain(sessionCookie, body, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, body, StringComparison.Ordinal);
        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);

        using var anonymous = fixture.Factory.CreateClient();
        var wrong = await AuthClient.PostAsync(anonymous, "/api/auth/login", new { username = "director", password = "wrong-password-1" });
        var unknown = await AuthClient.PostAsync(anonymous, "/api/auth/login", new { username = "nobody", password = Password });
        var wrongBody = await AuthClient.AssertErrorAsync(wrong, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        var unknownBody = await AuthClient.AssertErrorAsync(unknown, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.Equal(wrongBody.Message, unknownBody.Message);

        var logs = fixture.Factory.Logs.Snapshot();
        Assert.DoesNotContain(logs, message => message.Contains(Password, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, message => message.Contains(sessionCookie, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnonymousProtectedRequests_AreRejected()
    {
        await fixture.ResetAsync();
        using var client = fixture.Factory.CreateClient();

        var me = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(me, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");

        var change = await AuthClient.PostAsync(client, "/api/auth/change-password", new { currentPassword = Password, newPassword = ReplacementPassword });
        await AuthClient.AssertErrorAsync(change, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task LogoutExpiryAndInactiveUser_InvalidateAccess()
    {
        await fixture.ResetAsync();
        using var client = fixture.Factory.CreateClient();
        await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "DIRECTOR", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var me = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var past = DateTimeOffset.UtcNow.AddMinutes(-5);
            await db.Database.ExecuteSqlAsync($"UPDATE access.sessions SET expires_at = {past}", TestContext.Current.CancellationToken);
        }

        var expired = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(expired, HttpStatusCode.Unauthorized, "SESSION_EXPIRED");

        var relogin = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        var replay = SessionCookieValue(relogin);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var idle = DateTimeOffset.UtcNow.AddHours(-9);
            var future = DateTimeOffset.UtcNow.AddHours(2);
            await db.Database.ExecuteSqlAsync(
                $"UPDATE access.sessions SET revoked_at = NULL, expires_at = {future}, last_activity_at = {idle}",
                TestContext.Current.CancellationToken);
        }

        var idleResponse = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(idleResponse, HttpStatusCode.Unauthorized, "SESSION_EXPIRED");

        await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await db.Database.ExecuteSqlAsync($"UPDATE access.users SET is_active = false", TestContext.Current.CancellationToken);
        }

        var inactive = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(inactive, HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        using var inactiveLogin = fixture.Factory.CreateClient();
        var hidden = await AuthClient.PostAsync(inactiveLogin, "/api/auth/login", new { username = "director", password = Password });
        await AuthClient.AssertErrorAsync(hidden, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await db.Database.ExecuteSqlAsync($"UPDATE access.users SET is_active = true", TestContext.Current.CancellationToken);
        }

        var restored = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        replay = SessionCookieValue(restored);
        var logout = await AuthClient.PostAsync(client, "/api/auth/logout", new { });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var afterLogout = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);

        using var replayClient = fixture.Factory.CreateClient();
        var replayRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        replayRequest.Headers.Add("Cookie", $"{AccessCookies.SessionName}={replay}");
        var replayed = await replayClient.SendAsync(replayRequest, TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(replayed, HttpStatusCode.Unauthorized, "SESSION_REVOKED");
    }

    [Fact]
    public async Task PasswordChange_RejectsTheWrongCurrentPassword_AndRevokesOtherSessions()
    {
        await fixture.ResetAsync();
        using var current = fixture.Factory.CreateClient();
        using var other = fixture.Factory.CreateClient();
        await AuthClient.PostAsync(current, "/api/auth/setup", new { password = Password });
        await AuthClient.PostAsync(current, "/api/auth/login", new { username = "director", password = Password });
        await AuthClient.PostAsync(other, "/api/auth/login", new { username = "director", password = Password });

        var wrong = await AuthClient.PostAsync(current, "/api/auth/change-password", new { currentPassword = "wrong-password-1", newPassword = ReplacementPassword });
        var wrongBody = await AuthClient.AssertErrorAsync(wrong, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        Assert.Contains("currentPassword", wrongBody.Errors!.Keys);
        var otherStillValid = await other.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, otherStillValid.StatusCode);

        var changed = await AuthClient.PostAsync(current, "/api/auth/change-password", new { currentPassword = Password, newPassword = ReplacementPassword });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        var currentStillValid = await current.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, currentStillValid.StatusCode);
        var otherRevoked = await other.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(otherRevoked, HttpStatusCode.Unauthorized, "SESSION_REVOKED");

        using var oldPassword = fixture.Factory.CreateClient();
        var rejected = await AuthClient.PostAsync(oldPassword, "/api/auth/login", new { username = "director", password = Password });
        await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        var accepted = await AuthClient.PostAsync(oldPassword, "/api/auth/login", new { username = "director", password = ReplacementPassword });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task MissingOrInvalidCsrfToken_RejectsStateChangingRequests()
    {
        await fixture.ResetAsync();
        using var client = fixture.Factory.CreateClient();
        await client.GetAsync("/api/auth/setup-status", TestContext.Current.CancellationToken);

        var missing = await client.PostAsJsonAsync("/api/auth/setup", new { password = Password }, TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(missing, HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");
        var invalid = new HttpRequestMessage(HttpMethod.Post, "/api/auth/setup")
        {
            Content = JsonContent.Create(new { password = Password }),
        };
        invalid.Headers.Add(AccessCookies.CsrfHeaderName, "not-a-token");
        var invalidResponse = await client.SendAsync(invalid, TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(invalidResponse, HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");

        var status = await client.GetFromJsonAsync<SetupStatusBody>("/api/auth/setup-status", TestContext.Current.CancellationToken);
        Assert.True(status!.RequiresSetup);

        await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        var missingChange = await client.PostAsJsonAsync(
            "/api/auth/change-password",
            new { currentPassword = Password, newPassword = ReplacementPassword },
            TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(missingChange, HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");
        var stillOld = await AuthClient.PostAsync(fixture.Factory.CreateClient(), "/api/auth/login", new { username = "director", password = Password });
        Assert.Equal(HttpStatusCode.OK, stillOld.StatusCode);
    }

    [Fact]
    public async Task FailedSetup_RollsBackItsWrites()
    {
        await fixture.ResetAsync();
        fixture.Factory.SetupFault!.Remaining = 1;
        using var client = fixture.Factory.CreateClient();

        var response = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("Injected setup failure", body, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, body, StringComparison.Ordinal);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(0, await db.Users.CountAsync(TestContext.Current.CancellationToken));
        var state = await db.InstallationStates.SingleOrDefaultAsync(TestContext.Current.CancellationToken);
        Assert.True(state is null || state.InitializedAt is null);
    }

    [Fact]
    public async Task CatalogSync_RestoresTheProtectedDirectorRole()
    {
        await fixture.ResetAsync();
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE access.roles SET is_system = false WHERE normalized_name = 'DIRECTOR'",
                TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlRawAsync(
                "DELETE FROM access.role_permissions WHERE permission_id IN (SELECT permission_id FROM access.role_permissions LIMIT 1)",
                TestContext.Current.CancellationToken);
        }

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccessCatalog>().SynchronizeAsync(TestContext.Current.CancellationToken);
        }

        await using var check = fixture.Factory.Services.CreateAsyncScope();
        var fresh = check.ServiceProvider.GetRequiredService<LithographDbContext>();
        var restored = await fresh.Roles.Include(role => role.PermissionAssignments)
            .SingleAsync(role => role.NormalizedName == DirectorRole.NormalizedName, TestContext.Current.CancellationToken);
        Assert.True(restored.IsSystem);
        Assert.Equal(PermissionCatalog.All.Count, restored.PermissionAssignments.Count);
    }

    [Fact]
    public async Task ActivityTouch_UpdatesOnlyTheSessionTimestamp()
    {
        await fixture.ResetAsync();
        using var client = fixture.Factory.CreateClient();
        await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        DateTimeOffset recent;
        string hash;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            recent = DateTimeOffset.UtcNow.AddMinutes(-3);
            await db.Database.ExecuteSqlAsync($"UPDATE access.sessions SET last_activity_at = {recent}", TestContext.Current.CancellationToken);
            hash = await db.Users.Select(user => user.PasswordHash).SingleAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken)).StatusCode);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var session = await db.Sessions.SingleAsync(TestContext.Current.CancellationToken);
            Assert.True(Math.Abs((session.LastActivityAt - recent).TotalSeconds) < 2);
            Assert.True(session.LastActivityAt < DateTimeOffset.UtcNow.AddMinutes(-2));
            var user = await db.Users.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Null(user.UpdatedAt);
            Assert.Equal(hash, user.PasswordHash);
        }

        var stale = DateTimeOffset.UtcNow.AddMinutes(-10);
        DateTimeOffset expiresAt;
        string tokenHash;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var before = await db.Sessions.SingleAsync(TestContext.Current.CancellationToken);
            expiresAt = before.ExpiresAt;
            tokenHash = before.TokenHash;
            await db.Database.ExecuteSqlAsync($"UPDATE access.sessions SET last_activity_at = {stale}", TestContext.Current.CancellationToken);
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken)).StatusCode);
        await using var after = fixture.Factory.Services.CreateAsyncScope();
        var afterDb = after.ServiceProvider.GetRequiredService<LithographDbContext>();
        var touched = await afterDb.Sessions.SingleAsync(TestContext.Current.CancellationToken);
        Assert.True(touched.LastActivityAt > stale);
        Assert.Null(touched.RevokedAt);
        Assert.Equal(expiresAt, touched.ExpiresAt);
        Assert.Equal(tokenHash, touched.TokenHash);
        var unchanged = await afterDb.Users.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Null(unchanged.UpdatedAt);
        Assert.Equal(hash, unchanged.PasswordHash);
    }

    [Fact]
    public async Task SessionTouch_DoesNotReviveARevokedOrExpiredSession()
    {
        await fixture.ResetAsync();
        using var client = fixture.Factory.CreateClient();
        await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var session = await db.Sessions.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        var originalHash = session.TokenHash;
        var stale = DateTimeOffset.UtcNow.AddHours(-2);
        var revokedAt = DateTimeOffset.UtcNow;
        await db.Database.ExecuteSqlAsync(
            $"UPDATE access.sessions SET revoked_at = {revokedAt}, last_activity_at = {stale}",
            TestContext.Current.CancellationToken);

        var activity = scope.ServiceProvider.GetRequiredService<SessionActivity>();
        var now = DateTimeOffset.UtcNow;
        var revived = await activity.TouchAsync(session.Id, now, now.AddHours(-8), TestContext.Current.CancellationToken);
        Assert.Equal(0, revived);

        var afterRevoke = await db.Sessions.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(afterRevoke.RevokedAt);
        Assert.True(Math.Abs((afterRevoke.LastActivityAt - stale).TotalSeconds) < 2);
        Assert.Equal(originalHash, afterRevoke.TokenHash);

        var expiredAt = now.AddMinutes(-5);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE access.sessions SET revoked_at = NULL, expires_at = {expiredAt}, last_activity_at = {stale}",
            TestContext.Current.CancellationToken);
        var expired = await activity.TouchAsync(session.Id, now, now.AddHours(-8), TestContext.Current.CancellationToken);
        Assert.Equal(0, expired);
        var afterExpiry = await db.Sessions.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        Assert.True(afterExpiry.ExpiresAt < now);
        Assert.True(Math.Abs((afterExpiry.LastActivityAt - stale).TotalSeconds) < 2);
        Assert.Equal(originalHash, afterExpiry.TokenHash);
        Assert.Null(afterExpiry.RevokedAt);
    }

    [Fact]
    public async Task NewEndpoint_RequiresAuthenticationUntilASessionExists()
    {
        await fixture.ResetAsync();
        await using var host = new LithographApiFactory(fixture.ConnectionString, includeErrorProbe: true, synchronizeCatalog: true);
        using var client = host.CreateClient();

        var anonymous = await client.GetAsync("/test-only/auth/open", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(anonymous, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/auth/csrf", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/setup-status", TestContext.Current.CancellationToken)).StatusCode);

        await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/test-only/auth/open", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task CsrfToken_FollowsTheBrowserSequenceAndRejectsACopiedPair()
    {
        await fixture.ResetAsync();
        using var client = fixture.Factory.CreateClient();
        var bootstrap = await client.GetAsync("/api/auth/csrf", TestContext.Current.CancellationToken);
        var anonymousToken = bootstrap.Headers.GetValues(AccessCookies.CsrfHeaderName).Single();
        var sessionCookie = Assert.Single(
            bootstrap.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith($"{AccessCookies.CsrfCookieName}=", StringComparison.Ordinal));
        Assert.Contains("httponly", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", sessionCookie, StringComparison.OrdinalIgnoreCase);

        var setup = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password }, anonymousToken);
        Assert.Equal(HttpStatusCode.NoContent, setup.StatusCode);

        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password }, anonymousToken);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var signedInToken = login.Headers.GetValues(AccessCookies.CsrfHeaderName).Single();
        Assert.NotEqual(anonymousToken, signedInToken);
        var loginCookie = login.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith($"{AccessCookies.SessionName}=", StringComparison.Ordinal));
        Assert.Contains("httponly", loginCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", loginCookie, StringComparison.OrdinalIgnoreCase);

        var stale = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = Password, newPassword = ReplacementPassword }),
        };
        stale.Headers.Add(AccessCookies.CsrfHeaderName, anonymousToken);
        var staleResponse = await client.SendAsync(stale, TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(staleResponse, HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");

        var accepted = await AuthClient.PostAsync(
            client,
            "/api/auth/change-password",
            new { currentPassword = "wrong-password-1", newPassword = ReplacementPassword },
            signedInToken);
        await AuthClient.AssertErrorAsync(accepted, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        var logout = await AuthClient.PostAsync(client, "/api/auth/logout", new { }, signedInToken);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var loggedOutToken = logout.Headers.GetValues(AccessCookies.CsrfHeaderName).Single();
        var replay = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password }, signedInToken);
        await AuthClient.AssertErrorAsync(replay, HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");
        var again = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password }, loggedOutToken);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);

        using var outsider = fixture.Factory.CreateClient();
        var copied = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { username = "director", password = Password }),
        };
        copied.Headers.TryAddWithoutValidation("Cookie", $"{AccessCookies.CsrfCookieName}=paired-value");
        copied.Headers.Add(AccessCookies.CsrfHeaderName, "paired-value");
        var copiedResponse = await outsider.SendAsync(copied, TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(copiedResponse, HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");
    }

    [Fact]
    public async Task LoginRateLimit_RejectsTheAttemptPastTheBound()
    {
        await fixture.ResetAsync();
        await using var limited = new LithographApiFactory(fixture.ConnectionString, synchronizeCatalog: true, loginPermitLimit: 2);
        using var client = limited.CreateClient();
        await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });

        var first = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = "wrong-password-1" });
        var second = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = "wrong-password-1" });
        var third = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = "wrong-password-1" });

        await AuthClient.AssertErrorAsync(first, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        await AuthClient.AssertErrorAsync(second, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        await AuthClient.AssertErrorAsync(third, HttpStatusCode.TooManyRequests, "LOGIN_RATE_LIMITED");
    }

    [Fact]
    public async Task TrackedWriteAndTransactionGuards_RejectAndRollBack()
    {
        await fixture.ResetAsync();
        await using var probe = new LithographApiFactory(fixture.ConnectionString, includeBoundaryProbe: true);
        await using var scope = probe.Services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<ICommandRunner>();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();

        await Assert.ThrowsAsync<ModuleWriteException>(() => runner.RunAsync(async (context, cancellationToken) =>
        {
            db.Permissions.Add(new Permission
            {
                Id = Guid.CreateVersion7(),
                Code = "boundary.probe",
                Name = "Probe",
                Module = "probe",
                CreatedAt = DateTimeOffset.UtcNow,
            });
            await context.FlushAsync(ModuleNames.Access, cancellationToken);
            db.Set<BoundaryProbeRecord>().Add(new BoundaryProbeRecord { Id = Guid.CreateVersion7() });
            await context.FlushAsync(ModuleNames.Access, cancellationToken);
        }, TestContext.Current.CancellationToken));

        await using var check = probe.Services.CreateAsyncScope();
        var fresh = check.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.False(await fresh.Permissions.AnyAsync(permission => permission.Code == "boundary.probe", TestContext.Current.CancellationToken));

        fresh.Permissions.Add(new Permission
        {
            Id = Guid.CreateVersion7(),
            Code = "boundary.direct",
            Name = "Direct",
            Module = "probe",
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await Assert.ThrowsAsync<TransactionOwnershipException>(() => fresh.SaveChangesAsync(TestContext.Current.CancellationToken));
        await using var direct = probe.Services.CreateAsyncScope();
        var directDb = direct.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.False(await directDb.Permissions.AnyAsync(permission => permission.Code == "boundary.direct", TestContext.Current.CancellationToken));

        var locks = check.ServiceProvider.GetRequiredService<ICommandRunner>();
        await Assert.ThrowsAsync<LockOrderException>(() => locks.RunAsync(async (context, cancellationToken) =>
        {
            await context.AcquireAsync(new AdvisoryLock(ModuleRank.Company, 1, 1002, 1), cancellationToken);
            await context.AcquireAsync(AccessAdvisoryLocks.Director, cancellationToken);
        }, TestContext.Current.CancellationToken));
    }

    private static string SessionCookieValue(HttpResponseMessage response)
    {
        var header = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith($"{AccessCookies.SessionName}=", StringComparison.Ordinal));
        var pair = header.Split(';', 2)[0];
        return pair[(AccessCookies.SessionName.Length + 1)..];
    }
}

internal static class AuthClient
{
    public static async Task<string> TokenAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/auth/setup-status", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response.Headers.GetValues(AccessCookies.CsrfHeaderName).Single();
    }

    public static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string path,
        object body,
        string? token = null,
        IReadOnlyDictionary<string, string>? headers = null) =>
        await SendAsync(client, HttpMethod.Post, path, body, token, headers);

    public static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        object? body = null,
        string? token = null,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        token ??= await TokenAsync(client);
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (method != HttpMethod.Get && method != HttpMethod.Head)
        {
            request.Headers.Add(AccessCookies.CsrfHeaderName, token);
        }

        if (headers is not null)
        {
            foreach (var header in headers)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static async Task<ErrorBody> AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == status, body);
        var error = await response.Content.ReadFromJsonAsync<ErrorBody>(TestContext.Current.CancellationToken);
        Assert.NotNull(error);
        Assert.Equal(code, error.Code);
        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);
        return error;
    }
}

internal sealed record SetupStatusBody(bool RequiresSetup);

internal sealed record CurrentUserBody(Guid Id, string Username, string[] Roles, string[] Permissions);

internal sealed record ErrorBody(string Code, string Message, Dictionary<string, string[]>? Errors);

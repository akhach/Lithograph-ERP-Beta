using System.Reflection;
using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Calculation;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.People;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Domain.Modules.Reporting;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Platform;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Lithograph.UnitTests.Access;

public sealed class PasswordAndUsernameTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("        ")]
    public void UnacceptablePasswords_AreRejected(string? password) =>
        Assert.False(PasswordRules.IsAcceptable(password));

    [Fact]
    public void AcceptablePassword_KeepsItsCharacters() =>
        Assert.True(PasswordRules.IsAcceptable("Test-Director-1"));

    [Theory]
    [InlineData("director", "DIRECTOR")]
    [InlineData(" Director ", "DIRECTOR")]
    [InlineData("DiReCtOr", "DIRECTOR")]
    public void Usernames_NormalizeByTrimAndInvariantUppercase(string value, string expected) =>
        Assert.Equal(expected, Usernames.Normalize(value));
}

public sealed class CookieSecurityTests
{
    [Theory]
    [InlineData("Production", false, true)]
    [InlineData("Production", true, true)]
    [InlineData("Staging", false, true)]
    [InlineData("Development", false, false)]
    [InlineData("Development", true, true)]
    [InlineData("development", false, false)]
    [InlineData("Testing", false, false)]
    [InlineData("Testing", true, true)]
    public void SessionCookie_IsSecureOutsideLocalHttp(string environment, bool https, bool secure) =>
        Assert.Equal(secure, CookieSecurity.SecureSessionCookie(environment, https));

    [Fact]
    public void AntiforgeryCookie_IsAlwaysSecureOutsideLocalHosts()
    {
        Assert.Equal(CookieSecurePolicy.Always, CookieSecurity.AntiforgeryPolicy("Production"));
        Assert.Equal(CookieSecurePolicy.SameAsRequest, CookieSecurity.AntiforgeryPolicy("Development"));
        Assert.Equal(CookieSecurePolicy.SameAsRequest, CookieSecurity.AntiforgeryPolicy("Testing"));
    }
}

public sealed class LockPlanTests
{
    [Fact]
    public void LaterHigherLock_IsAccepted()
    {
        var plan = new LockPlan();

        Assert.True(plan.TryRecord(new LockPosition(ModuleRank.Access, AccessEntityOrder.Director), out _));
        Assert.True(plan.TryRecord(new LockPosition(ModuleRank.Company, 1), out _));
    }

    [Fact]
    public void LaterLowerLock_IsReportedWithoutLoweringTheRecordedPosition()
    {
        var plan = new LockPlan();
        Assert.True(plan.TryRecord(new LockPosition(ModuleRank.Company, 1), out _));

        var accepted = plan.TryRecord(new LockPosition(ModuleRank.Access, AccessEntityOrder.Director), out var disorder);

        Assert.False(accepted);
        Assert.Contains("1:1", disorder, StringComparison.Ordinal);
        Assert.Equal(new LockPosition(ModuleRank.Company, 1), plan.Highest);
    }
}

public sealed class ConflictMappingTests
{
    [Theory]
    [InlineData(PostgresErrorCodes.DeadlockDetected)]
    [InlineData(PostgresErrorCodes.LockNotAvailable)]
    [InlineData(PostgresErrorCodes.SerializationFailure)]
    public void SafeDatabaseAbort_MapsToRetryableConflict(string sqlState)
    {
        var postgres = new PostgresException("driver-detail-sentinel", "ERROR", "ERROR", sqlState);
        var mapped = CommandRunner.MapConflict(postgres);

        var request = Assert.IsType<RequestException>(mapped);
        Assert.Equal(ErrorCodes.ConflictRetry, request.Code);
        Assert.Equal(409, request.StatusCode);
        Assert.Equal("The request conflicted with another change. Try again.", request.Message);
        Assert.DoesNotContain("driver-detail-sentinel", request.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RecognizedTriggerRejection_BecomesTheBusinessMessage()
    {
        var postgres = new PostgresException(
            "A cancellation-pending receivable accepts no new allocation.",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.RaiseException);
        var mapped = CommandRunner.MapConflict(postgres);

        var request = Assert.IsType<RequestException>(mapped);
        Assert.Equal(ErrorCodes.ValidationFailed, request.Code);
        Assert.Equal(400, request.StatusCode);
        Assert.Equal(AllocationRules.PendingMessage, request.Errors!["keptAllocations"][0]);
        Assert.DoesNotContain("finance.", request.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(postgres.MessageText, request.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SupplierPaymentTriggerRejection_BecomesTheBusinessMessage()
    {
        var postgres = new PostgresException(
            SupplierPaymentRules.ExceedsPayableMessage,
            "ERROR",
            "ERROR",
            PostgresErrorCodes.RaiseException);
        var mapped = CommandRunner.MapConflict(postgres);

        var request = Assert.IsType<RequestException>(mapped);
        Assert.Equal(ErrorCodes.ValidationFailed, request.Code);
        Assert.Equal(SupplierPaymentRules.ExceedsPayableMessage, request.Errors!["amount"][0]);
        Assert.DoesNotContain("finance.", request.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CheckViolation_RecognizedRefund_BecomesTheBusinessMessage()
    {
        var postgres = new PostgresException(
            SupplierRefundRules.OverAvailableMessage,
            "ERROR",
            "ERROR",
            PostgresErrorCodes.CheckViolation);
        var mapped = CommandRunner.MapConflict(postgres);

        var request = Assert.IsType<RequestException>(mapped);
        Assert.Equal(SupplierRefundRules.OverAvailableMessage, request.Errors!["amount"][0]);
        Assert.DoesNotContain("finance.", request.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CheckViolation_Unrecognized_StaysUnmapped()
    {
        var postgres = new PostgresException(
            "new row violates check constraint",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.CheckViolation);
        var mapped = CommandRunner.MapConflict(postgres);

        Assert.Same(postgres, mapped);
    }

    [Fact]
    public void TriggerRejection_StaysUnmapped()
    {
        var postgres = new PostgresException(
            "An allocation has no obligation.",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.RaiseException);
        var mapped = CommandRunner.MapConflict(postgres);

        Assert.Same(postgres, mapped);
    }
}

public sealed class AccessModelTests
{
    [Fact]
    public void CrossModuleForeignKeys_StayRestrictAndHaveNoNavigations()
    {
        var options = new DbContextOptionsBuilder<LithographDbContext>();
        options.UseLithographNpgsql("Host=model-only.invalid;Database=model_only;Username=model");
        using var db = new LithographDbContext(options.Options, Options.Create(new PersistenceOptions()));

        var foreignKeys = db.Model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys()).ToArray();
        var cross = foreignKeys.Where(foreignKey => foreignKey.PrincipalEntityType.GetSchema() != foreignKey.DeclaringEntityType.GetSchema()).ToArray();
        var described = cross
            .Select(foreignKey => $"{foreignKey.DeclaringEntityType.GetSchema()}.{foreignKey.DeclaringEntityType.GetTableName()}.{foreignKey.Properties.Single().Name}->{foreignKey.PrincipalEntityType.GetSchema()}.{foreignKey.PrincipalEntityType.GetTableName()}")
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(
            new[]
            {
                $"calculation.release_authorizations.{nameof(ReleaseAuthorization.AuthorizedByUserId)}->access.users",
                $"calculation.result_inputs.{nameof(CalculationResultInput.CatalogFieldVersionId)}->catalog.field_definition_versions",
                $"calculation.result_inputs.{nameof(CalculationResultInput.CatalogItemId)}->catalog.catalog_items",
                $"calculation.result_rates.{nameof(CalculationResultRate.AuthorizedByUserId)}->access.users",
                $"calculation.result_rates.{nameof(CalculationResultRate.InternalRateVersionId)}->purchasing.internal_rate_versions",
                $"calculation.result_rates.{nameof(CalculationResultRate.ItemId)}->catalog.catalog_items",
                $"calculation.result_rates.{nameof(CalculationResultRate.PurchasePriceVersionId)}->purchasing.purchase_supplier_price_versions",
                $"calculation.result_rates.{nameof(CalculationResultRate.QuotationVersionId)}->purchasing.supplier_quotation_versions",
                $"calculation.result_rates.{nameof(CalculationResultRate.SupplierId)}->partners.companies",
                $"calculation.results.{nameof(CalculationResult.ActorUserId)}->access.users",
                $"calculation.results.{nameof(CalculationResult.OrderId)}->work.orders",
                $"calculation.results.{nameof(CalculationResult.OrderTypeId)}->work.order_types",
                $"calculation.template_elements.{nameof(TemplateElement.CatalogFieldId)}->catalog.field_definitions",
                $"calculation.template_elements.{nameof(TemplateElement.CatalogVersionId)}->catalog.field_definition_versions",
                $"calculation.template_versions.{nameof(CalculatorTemplateVersion.CreatedByUserId)}->access.users",
                $"calculation.template_versions.{nameof(CalculatorTemplateVersion.PublishedByUserId)}->access.users",
                $"company.profile.{nameof(CompanyProfile.LogoFileId)}->files.stored_files",
                $"files.stored_files.{nameof(StoredFile.UploadedByUserId)}->access.users",
                $"finance.accounts.{nameof(MoneyAccount.ActorUserId)}->access.users",
                $"finance.accounts.{nameof(MoneyAccount.ResponsibleEmployeeId)}->people.employees",
                $"finance.approved_reimbursements.{nameof(ApprovedReimbursement.EmployeeId)}->people.employees",
                $"finance.balance_checks.{nameof(BalanceCheck.ActorUserId)}->access.users",
                $"finance.expense_advances.{nameof(ExpenseAdvance.EmployeeId)}->people.employees",
                $"finance.movements.{nameof(AccountMovement.ActorUserId)}->access.users",
                $"finance.obligation_adjustments.{nameof(ObligationAdjustment.ActorUserId)}->access.users",
                $"finance.obligation_adjustments.{nameof(ObligationAdjustment.CorrectionId)}->purchasing.purchase_corrections",
                $"finance.obligation_adjustments.{nameof(ObligationAdjustment.PriceVersionId)}->work.agreed_price_versions",
                $"finance.obligations.{nameof(Obligation.CustomerCompanyId)}->partners.companies",
                $"finance.obligations.{nameof(Obligation.CustomerContactId)}->partners.contacts",
                $"finance.opening_facts.{nameof(OpeningFact.SupplierId)}->partners.companies",
                $"finance.opening_revisions.{nameof(OpeningRevision.ActorUserId)}->access.users",
                $"finance.personal_contributions.{nameof(PersonalContribution.EmployeeId)}->people.employees",
                $"finance.receipt_allocations.{nameof(ReceiptAllocation.ActorUserId)}->access.users",
                $"finance.receipt_corrections.{nameof(ReceiptCorrection.ActorUserId)}->access.users",
                $"finance.receipt_corrections.{nameof(ReceiptCorrection.ReplacementCustomerCompanyId)}->partners.companies",
                $"finance.receipt_corrections.{nameof(ReceiptCorrection.ReplacementCustomerContactId)}->partners.contacts",
                $"finance.receipts.{nameof(CustomerReceipt.ActorUserId)}->access.users",
                $"finance.receipts.{nameof(CustomerReceipt.CustomerCompanyId)}->partners.companies",
                $"finance.receipts.{nameof(CustomerReceipt.CustomerContactId)}->partners.contacts",
                $"finance.salary_advance_applications.{nameof(SalaryAdvanceApplication.ActorUserId)}->access.users",
                $"finance.salary_advance_applications.{nameof(SalaryAdvanceApplication.ApplicatorEmployeeId)}->people.employees",
                $"finance.salary_advances.{nameof(SalaryAdvance.EmployeeId)}->people.employees",
                $"finance.salary_advances.{nameof(SalaryAdvance.RecorderEmployeeId)}->people.employees",
                $"finance.salary_obligations.{nameof(SalaryObligation.ActorUserId)}->access.users",
                $"finance.salary_obligations.{nameof(SalaryObligation.ApproverEmployeeId)}->people.employees",
                $"finance.salary_payments.{nameof(SalaryPayment.EmployeeId)}->people.employees",
                $"finance.salary_payments.{nameof(SalaryPayment.RecorderEmployeeId)}->people.employees",
                $"finance.salary_periods.{nameof(SalaryPeriod.EmployeeId)}->people.employees",
                $"finance.supplier_payment_applications.{nameof(SupplierPaymentApplication.ActorUserId)}->access.users",
                $"finance.supplier_payments.{nameof(SupplierPayment.ActorUserId)}->access.users",
                // Conditional purchase_record_id FK is enforced by PostgreSQL for non-opening targets.
                $"finance.transfer_corrections.{nameof(TransferCorrection.ActorUserId)}->access.users",
                $"finance.transfers.{nameof(AccountTransfer.ActorUserId)}->access.users",
                $"people.employees.{nameof(Employee.UserId)}->access.users",
                $"platform.idempotency_records.{nameof(IdempotencyRecord.ActorUserId)}->access.users",
                $"purchasing.cost_allocation_revisions.{nameof(CostAllocationRevision.ActorUserId)}->access.users",
                $"purchasing.cost_allocations.{nameof(CostAllocation.OrderId)}->work.orders",
                $"purchasing.cost_allocations.{nameof(CostAllocation.ProjectId)}->work.projects",
                $"purchasing.purchase_corrections.{nameof(PurchaseCorrection.ActorUserId)}->access.users",
                $"purchasing.purchase_supplier_price_versions.{nameof(PurchaseSupplierPriceVersion.ActorUserId)}->access.users",
                $"purchasing.purchase_supplier_prices.{nameof(PurchaseSupplierPrice.SupplierId)}->partners.companies",
                $"purchasing.purchases.{nameof(Purchase.ActorUserId)}->access.users",
                $"purchasing.purchases.{nameof(Purchase.SupplierId)}->partners.companies",
                $"purchasing.supplier_quotations.{nameof(SupplierQuotation.CatalogItemId)}->catalog.catalog_items",
                $"purchasing.supplier_quotations.{nameof(SupplierQuotation.SupplierId)}->partners.companies",
                $"reporting.allocated_cost_shares.{nameof(AllocatedCostShare.UserId)}->access.users",
                $"work.activity.{nameof(ActivityEntry.ActorUserId)}->access.users",
                $"work.agreed_price_versions.{nameof(AgreedPriceVersion.ActorUserId)}->access.users",
                $"work.agreed_price_versions.{nameof(AgreedPriceVersion.CalculationResultId)}->calculation.results",
                $"work.checklist_assignments.{nameof(ChecklistAssignment.EmployeeId)}->people.employees",
                $"work.image_attachments.{nameof(ImageAttachment.FileId)}->files.stored_files",
                $"work.order_types.{nameof(OrderType.CalculatorTemplateId)}->calculation.templates",
                $"work.orders.{nameof(WorkOrder.CreatedByUserId)}->access.users",
                $"work.orders.{nameof(WorkOrder.CustomerCompanyId)}->partners.companies",
                $"work.orders.{nameof(WorkOrder.CustomerContactId)}->partners.contacts",
                $"work.orders.{nameof(WorkOrder.RepresentativeContactId)}->partners.contacts",
                $"work.projects.{nameof(Project.CreatedByUserId)}->access.users",
                $"work.projects.{nameof(Project.CustomerCompanyId)}->partners.companies",
                $"work.projects.{nameof(Project.CustomerContactId)}->partners.contacts",
                $"work.projects.{nameof(Project.RepresentativeContactId)}->partners.contacts",
                $"work.team_assignments.{nameof(TeamAssignment.EmployeeId)}->people.employees",
            },
            described);
        Assert.All(cross, foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
        Assert.DoesNotContain(typeof(Employee).GetProperties(), property => property.PropertyType == typeof(UserAccount));
        Assert.DoesNotContain(typeof(AllocatedCostShare).GetProperties(), property => property.PropertyType == typeof(UserAccount));
        Assert.DoesNotContain(typeof(StoredFile).GetProperties(), property => property.PropertyType == typeof(UserAccount));
        Assert.DoesNotContain(typeof(CompanyProfile).GetProperties(), property => property.PropertyType == typeof(StoredFile));
        Assert.DoesNotContain(typeof(IdempotencyRecord).GetProperties(), property => property.PropertyType == typeof(UserAccount));
        Assert.DoesNotContain(typeof(Project).GetProperties(), property => property.PropertyType == typeof(PartnerCompany) || property.PropertyType == typeof(Contact) || property.PropertyType == typeof(UserAccount));
        Assert.DoesNotContain(typeof(WorkOrder).GetProperties(), property => property.PropertyType == typeof(PartnerCompany) || property.PropertyType == typeof(Contact) || property.PropertyType == typeof(UserAccount));
        Assert.DoesNotContain(typeof(TeamAssignment).GetProperties(), property => property.PropertyType == typeof(Employee));
        Assert.DoesNotContain(typeof(ActivityEntry).GetProperties(), property => property.PropertyType == typeof(UserAccount));
        Assert.DoesNotContain(typeof(ImageAttachment).GetProperties(), property => property.PropertyType == typeof(StoredFile) || property.PropertyType == typeof(WorkOrder) || property.PropertyType == typeof(Project));
        Assert.DoesNotContain(typeof(ChecklistAssignment).GetProperties(), property => property.PropertyType == typeof(Employee) || property.PropertyType == typeof(ChecklistItem));
        Assert.DoesNotContain(typeof(ChecklistItem).GetProperties(), property => property.PropertyType == typeof(WorkOrder) || property.PropertyType == typeof(ChecklistItem));
        Assert.DoesNotContain(typeof(AgreedPriceVersion).GetProperties(), property => property.PropertyType == typeof(UserAccount) || property.PropertyType == typeof(WorkOrder));
        Assert.DoesNotContain(typeof(ObligationAdjustment).GetProperties(), property => property.PropertyType == typeof(UserAccount) || property.PropertyType == typeof(AgreedPriceVersion) || property.PropertyType == typeof(Obligation) || property.PropertyType == typeof(PurchaseCorrection));
        Assert.DoesNotContain(typeof(MoneyAccount).GetProperties(), property => property.PropertyType == typeof(UserAccount) || property.PropertyType == typeof(Employee));
    }

    [Fact]
    public void Entities_DoNotNavigateToAnotherModule()
    {
        var failures = new List<string>();
        foreach (var type in typeof(UserAccount).Assembly.GetTypes().Where(type => ModuleIdentity.Of(type) is not null))
        {
            var module = ModuleIdentity.Of(type);
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var target = NavigatedEntity(property.PropertyType);
                var targetModule = target is null ? null : ModuleIdentity.Of(target);
                if (targetModule is not null && !string.Equals(targetModule, module, StringComparison.Ordinal))
                {
                    failures.Add($"{type.Name}.{property.Name}");
                }
            }
        }

        Assert.Empty(failures);
    }

    private static Type? NavigatedEntity(Type type)
    {
        if (ModuleIdentity.Of(type) is not null)
        {
            return type;
        }

        if (!type.IsGenericType)
        {
            return null;
        }

        var argument = type.GetGenericArguments().FirstOrDefault(candidate => ModuleIdentity.Of(candidate) is not null);
        return argument;
    }
}

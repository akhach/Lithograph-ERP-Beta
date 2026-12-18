using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Catalog;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Domain.Modules.Calculation;
using Lithograph.Domain.Modules.People;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Work;
using Lithograph.Domain.Modules.Probe;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lithograph.Infrastructure.Persistence;

public sealed class LithographDbContext(DbContextOptions<LithographDbContext> options, IOptions<PersistenceOptions> persistence)
    : DbContext(options)
{
    internal bool IncludeBoundaryProbe { get; } = persistence.Value.IncludeBoundaryProbe;

    public DbSet<UserAccount> Users => Set<UserAccount>();

    public DbSet<UserSession> Sessions => Set<UserSession>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<InstallationState> InstallationStates => Set<InstallationState>();

    public DbSet<AccessChange> AccessChanges => Set<AccessChange>();

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();

    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();

    public DbSet<PartnerCompany> PartnerCompanies => Set<PartnerCompany>();

    public DbSet<Contact> Contacts => Set<Contact>();

    public DbSet<ParameterCategory> ParameterCategories => Set<ParameterCategory>();

    public DbSet<FieldDefinition> FieldDefinitions => Set<FieldDefinition>();

    public DbSet<FieldDefinitionVersion> FieldDefinitionVersions => Set<FieldDefinitionVersion>();

    public DbSet<FieldChoice> FieldChoices => Set<FieldChoice>();

    public DbSet<FieldValue> FieldValues => Set<FieldValue>();

    public DbSet<CatalogItem> CatalogItems => Set<CatalogItem>();

    public DbSet<SupplierQuotation> SupplierQuotations => Set<SupplierQuotation>();

    public DbSet<SupplierQuotationVersion> SupplierQuotationVersions => Set<SupplierQuotationVersion>();

    public DbSet<InternalRate> InternalRates => Set<InternalRate>();

    public DbSet<InternalRateVersion> InternalRateVersions => Set<InternalRateVersion>();

    public DbSet<Purchase> Purchases => Set<Purchase>();

    public DbSet<PurchaseLine> PurchaseLines => Set<PurchaseLine>();

    public DbSet<PurchaseCorrection> PurchaseCorrections => Set<PurchaseCorrection>();

    public DbSet<PurchaseSupplierPrice> PurchaseSupplierPrices => Set<PurchaseSupplierPrice>();

    public DbSet<PurchaseSupplierPriceVersion> PurchaseSupplierPriceVersions => Set<PurchaseSupplierPriceVersion>();

    public DbSet<CostAllocationRevision> CostAllocationRevisions => Set<CostAllocationRevision>();

    public DbSet<CostAllocation> CostAllocations => Set<CostAllocation>();

    public DbSet<CostAllocationVersion> CostAllocationVersions => Set<CostAllocationVersion>();

    public DbSet<OrderType> OrderTypes => Set<OrderType>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();

    public DbSet<TeamAssignment> TeamAssignments => Set<TeamAssignment>();

    public DbSet<ActivityEntry> Activity => Set<ActivityEntry>();

    public DbSet<FolderLink> FolderLinks => Set<FolderLink>();

    public DbSet<ImageAttachment> ImageAttachments => Set<ImageAttachment>();

    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();

    public DbSet<ChecklistAssignment> ChecklistAssignments => Set<ChecklistAssignment>();

    public DbSet<ReferenceCounter> ReferenceCounters => Set<ReferenceCounter>();

    public DbSet<AgreedPriceVersion> AgreedPriceVersions => Set<AgreedPriceVersion>();

    public DbSet<MoneyAccount> Accounts => Set<MoneyAccount>();

    public DbSet<OpeningRevision> OpeningRevisions => Set<OpeningRevision>();
    public DbSet<OpeningFact> OpeningFacts => Set<OpeningFact>();

    public DbSet<BalanceCheck> BalanceChecks => Set<BalanceCheck>();
    public DbSet<LoanEvent> LoanEvents => Set<LoanEvent>();

    public DbSet<AccountTransfer> Transfers => Set<AccountTransfer>();

    public DbSet<AccountMovement> Movements => Set<AccountMovement>();

    public DbSet<TransferCorrection> TransferCorrections => Set<TransferCorrection>();

    public DbSet<CustomerReceipt> Receipts => Set<CustomerReceipt>();

    public DbSet<ReceiptCorrection> ReceiptCorrections => Set<ReceiptCorrection>();

    public DbSet<ReceiptAllocation> ReceiptAllocations => Set<ReceiptAllocation>();

    public DbSet<Obligation> Obligations => Set<Obligation>();

    public DbSet<CancellationDecision> CancellationDecisions => Set<CancellationDecision>();

    public DbSet<ObligationAdjustment> ObligationAdjustments => Set<ObligationAdjustment>();

    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();

    public DbSet<SupplierPaymentApplication> SupplierPaymentApplications => Set<SupplierPaymentApplication>();

    public DbSet<SupplierPaymentCorrection> SupplierPaymentCorrections => Set<SupplierPaymentCorrection>();

    public DbSet<SupplierAdvance> SupplierAdvances => Set<SupplierAdvance>();

    public DbSet<SupplierAdvanceEpoch> SupplierAdvanceEpochs => Set<SupplierAdvanceEpoch>();

    public DbSet<SupplierAdvanceApplication> SupplierAdvanceApplications => Set<SupplierAdvanceApplication>();

    public DbSet<SupplierAdvanceRelease> SupplierAdvanceReleases => Set<SupplierAdvanceRelease>();

    public DbSet<SupplierAdvanceCorrection> SupplierAdvanceCorrections => Set<SupplierAdvanceCorrection>();

    public DbSet<SupplierRefund> SupplierRefunds => Set<SupplierRefund>();

    public DbSet<CustomerRefund> CustomerRefunds => Set<CustomerRefund>();

    public DbSet<CustomerRefundCorrection> CustomerRefundCorrections => Set<CustomerRefundCorrection>();

    public static decimal EffectiveCustomerRefundPaid(Guid decisionId) =>
        throw new InvalidOperationException("Effective customer-refund paid is calculated in the database.");

    public DbSet<CustomerRefundEpoch> CustomerRefundEpochs => Set<CustomerRefundEpoch>();

    public DbSet<ExpenseAdvance> ExpenseAdvances => Set<ExpenseAdvance>();

    public DbSet<ExpenseAdvanceEpoch> ExpenseAdvanceEpochs => Set<ExpenseAdvanceEpoch>();

    public DbSet<ExpenseAdvanceApplication> ExpenseAdvanceApplications => Set<ExpenseAdvanceApplication>();

    public DbSet<ExpenseAdvanceReturn> ExpenseAdvanceReturns => Set<ExpenseAdvanceReturn>();

    public DbSet<PersonalContribution> PersonalContributions => Set<PersonalContribution>();

    public DbSet<ApprovedReimbursement> ApprovedReimbursements => Set<ApprovedReimbursement>();

    public DbSet<SalaryPeriod> SalaryPeriods => Set<SalaryPeriod>();
    public DbSet<SalaryObligation> SalaryObligations => Set<SalaryObligation>();
    public DbSet<SalaryPayment> SalaryPayments => Set<SalaryPayment>();
    public DbSet<SalaryAdvance> SalaryAdvances => Set<SalaryAdvance>();
    public DbSet<SalaryAdvanceApplication> SalaryAdvanceApplications => Set<SalaryAdvanceApplication>();
    public DbSet<SalaryPaymentAllocation> SalaryPaymentAllocations => Set<SalaryPaymentAllocation>();

    public DbSet<ReimbursementPayoutCorrection> ReimbursementPayoutCorrections => Set<ReimbursementPayoutCorrection>();

    public static decimal EffectiveReimbursementPaid(Guid reimbursementId) =>
        throw new InvalidOperationException("Effective reimbursement paid is calculated in the database.");

    public DbSet<SupplierRefundCorrection> SupplierRefundCorrections => Set<SupplierRefundCorrection>();

    public DbSet<UnitCode> UnitCodes => Set<UnitCode>();

    public DbSet<CalculatorTemplate> CalculatorTemplates => Set<CalculatorTemplate>();

    public DbSet<CalculatorTemplateVersion> CalculatorTemplateVersions => Set<CalculatorTemplateVersion>();

    public DbSet<TemplateElement> TemplateElements => Set<TemplateElement>();

    public DbSet<ReleaseAuthorization> ReleaseAuthorizations => Set<ReleaseAuthorization>();

    public DbSet<CalculationResult> CalculationResults => Set<CalculationResult>();

    public DbSet<CalculationResultInput> CalculationResultInputs => Set<CalculationResultInput>();

    public DbSet<CalculationResultRate> CalculationResultRates => Set<CalculationResultRate>();

    public DbSet<CalculationResultOutput> CalculationResultOutputs => Set<CalculationResultOutput>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LithographDbContext).Assembly);
        modelBuilder.HasDbFunction(typeof(LithographDbContext).GetMethod(nameof(EffectiveCustomerRefundPaid))!)
            .HasName("effective_customer_refund_paid")
            .HasSchema("finance");
        modelBuilder.HasDbFunction(typeof(LithographDbContext).GetMethod(nameof(EffectiveReimbursementPaid))!)
            .HasName("effective_reimbursement_paid")
            .HasSchema("finance");
        CrossModuleForeignKeys.Configure(modelBuilder);

        if (IncludeBoundaryProbe)
        {
            modelBuilder.Entity<BoundaryProbeRecord>(entity =>
            {
                entity.ToTable("boundary_records", "probe");
                entity.HasKey(record => record.Id);
                entity.Property(record => record.Id).ValueGeneratedNever();
            });
        }
    }
}

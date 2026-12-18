using Lithograph.Application.Coordination;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Catalog;
using Lithograph.Application.Modules.Company;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Partners;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Modules.Reporting;
using Lithograph.Application.Modules.People;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Infrastructure.Coordination;
using Lithograph.Infrastructure.Health;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Modules.Catalog;
using Lithograph.Infrastructure.Modules.Company;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Modules.Finance;
using Lithograph.Infrastructure.Modules.Partners;
using Lithograph.Infrastructure.Modules.Calculation;
using Lithograph.Infrastructure.Modules.Purchasing;
using Lithograph.Infrastructure.Modules.Reporting;
using Lithograph.Infrastructure.Modules.People;
using Lithograph.Infrastructure.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Lithograph.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddLithographInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();
        services.AddSingleton<IValidateOptions<FileStorageOptions>, FileStorageOptionsValidator>();
        services.AddOptions<FileStorageOptions>()
            .Bind(configuration.GetSection(FileStorageOptions.SectionName))
            .ValidateOnStart();
        services.AddOptions<DatabaseOptions>()
            .Configure(options => options.ConnectionString = configuration[DatabaseOptions.ConnectionStringKey])
            .ValidateOnStart();

        services.AddHostedService<AccessCatalogHostedService>();
        services.AddHostedService<CompanyProfileHostedService>();
        services.AddHealthChecks()
            .AddCheck<DatabaseReadinessCheck>(DatabaseReadinessCheck.Name, tags: [HealthCheckTags.Readiness]);
        return services.AddBusinessServices(configuration);
    }

    internal static IServiceCollection AddBusinessServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(provider =>
            NpgsqlDataSource.Create(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString!));

        services.AddSingleton(TimeProvider.System);
        services.Configure<PersistenceOptions>(configuration.GetSection(PersistenceOptions.SectionName));
        services.AddOptions<WorkLimitOptions>()
            .Bind(configuration.GetSection(WorkLimitOptions.SectionName))
            .Validate(options => options.MaxImages is >= 1 and <= 500, "Work:MaxImages must be from 1 to 500.")
            .ValidateOnStart();
        services.AddScoped<CommandGate>();
        services.AddScoped<TrackedWriteInterceptor>();
        services.AddScoped<LockHelper>();
        services.AddScoped<ICommandRunner, CommandRunner>();

        services.AddDbContext<LithographDbContext>((provider, builder) =>
        {
            builder.UseLithographNpgsql(provider.GetRequiredService<NpgsqlDataSource>());
            builder.AddInterceptors(provider.GetRequiredService<TrackedWriteInterceptor>());
        });

        services.AddSingleton<IValidateOptions<AuthenticationOptions>, AuthenticationOptionsValidator>();
        services.AddOptions<AuthenticationOptions>()
            .Bind(configuration.GetSection(AuthenticationOptions.SectionName))
            .ValidateOnStart();
        services.AddOptions<AccessStartupOptions>().Bind(configuration.GetSection(AccessStartupOptions.SectionName));

        services.AddSingleton<PasswordHashing>();
        services.AddScoped<SessionActivity>();
        services.AddScoped<IAccessSetupFault, NoAccessSetupFault>();
        services.AddScoped<AccessCatalog>();
        services.AddScoped<IAccessCatalog>(provider => provider.GetRequiredService<AccessCatalog>());
        services.AddScoped<AccessService>();
        services.AddScoped<IAccessService>(provider => provider.GetRequiredService<AccessService>());
        services.AddScoped<ICallerAccess, CallerAccess>();
        services.AddScoped<IAccessAdministration, AccessAdministration>();
        services.AddScoped<IDirectorMembership, DirectorMembership>();
        services.AddScoped<IEmployeeAdministration, EmployeeAdministration>();
        services.AddSingleton<IQuickClientFault, NoQuickClientFault>();
        services.AddScoped<IPartnerAdministration, PartnerAdministration>();
        services.AddSingleton<ISettlementStateReader, UnavailableSettlementReader>();
        services.AddScoped<IFinanceAdministration, FinanceAdministration>();
        services.AddScoped<IFinancialOpening, FinancialOpeningWorkflow>();
        services.AddScoped<OpeningPosting>();
        services.AddScoped<ICancellationDecisions, CancellationDecisionAdministration>();
        services.AddSingleton<ICancellationDecisionFault, NoCancellationDecisionFault>();
        services.AddScoped<ICustomerRefunds, CustomerRefundAdministration>();
        services.AddScoped<ICustomerRefundCorrections, CustomerRefundCorrectionAdministration>();
        services.AddSingleton<ICustomerRefundFault, NoCustomerRefundFault>();
        services.AddSingleton<IAccountCreateFault, NoAccountCreateFault>();
        services.AddSingleton<IAccountReadFault, NoAccountReadFault>();
        services.AddScoped<IAccountAdministration, AccountAdministration>();
        services.AddScoped<IBalanceChecks, BalanceCheckAdministration>();
        services.AddScoped<ILoanEvents, LoanEventAdministration>();
        services.AddSingleton<ITransferRecordFault, NoTransferRecordFault>();
        services.AddScoped<ITransferAdministration, TransferAdministration>();
        services.AddSingleton<ICorrectionRecordFault, NoCorrectionRecordFault>();
        services.AddScoped<ICorrectionAdministration, CorrectionAdministration>();
        services.AddSingleton<IReceiptRecordFault, NoReceiptRecordFault>();
        services.AddScoped<IReceiptAdministration, ReceiptAdministration>();
        services.AddSingleton<ISupplierPaymentFault, NoSupplierPaymentFault>();
        services.AddScoped<ISupplierPayments, SupplierPaymentAdministration>();
        services.AddSingleton<ISupplierPaymentCorrectionFault, NoSupplierPaymentCorrectionFault>();
        services.AddScoped<ISupplierPaymentCorrections, SupplierPaymentCorrectionAdministration>();
        services.AddSingleton<ISupplierAdvanceFault, NoSupplierAdvanceFault>();
        services.AddScoped<ISupplierAdvances, SupplierAdvanceAdministration>();
        services.AddSingleton<ISupplierRefundFault, NoSupplierRefundFault>();
        services.AddScoped<ISupplierRefunds, SupplierRefundAdministration>();
        services.AddSingleton<IExpenseAdvanceFault, NoExpenseAdvanceFault>();
        services.AddScoped<IExpenseAdvances, ExpenseAdvanceAdministration>();
        services.AddSingleton<IPersonalContributionFault, NoPersonalContributionFault>();
        services.AddScoped<IPersonalContributions, PersonalContributionAdministration>();
        services.AddScoped<IReimbursementPayouts, ReimbursementPayoutAdministration>();
        services.AddScoped<IReimbursementPayoutCorrections, ReimbursementPayoutCorrectionAdministration>();
        services.AddScoped<ISalaryPeriods, SalaryPeriodAdministration>();
        services.AddScoped<ISalaryPayments, SalaryPeriodAdministration>();
        services.AddScoped<ISalaryAdvances, SalaryPeriodAdministration>();
        services.AddSingleton<IReimbursementPayoutCorrectionFault, NullReimbursementPayoutCorrectionFault>();
        services.AddScoped<IFinishedWorkLookup, FinishedWorkLookup>();
        services.AddSingleton<IAgreedPriceFault, NoAgreedPriceFault>();
        services.AddSingleton<IRecordPurchaseFault, NoRecordPurchaseFault>();
        services.AddSingleton<IAllocatePurchaseFault, NoAllocatePurchaseFault>();
        services.AddSingleton<IPurchaseAllocationReadFault, NoPurchaseAllocationReadFault>();
        services.AddSingleton<ICorrectPurchaseFault, NoCorrectPurchaseFault>();
        services.AddSingleton<ISavePurchasePriceFault, NoSavePurchasePriceFault>();
        services.AddSingleton<ICalculationSaveFault, NoCalculationSaveFault>();
        services.AddSingleton<IOrderEstimateReadFault, NoOrderEstimateReadFault>();
        services.AddScoped<ICatalogAdministration, CatalogAdministration>();
        services.AddScoped<IPurchasingAdministration, PurchasingAdministration>();
        services.AddScoped<IPurchaseRecords, PurchaseAdministration>();
        services.AddScoped<IPurchaseCorrections, PurchaseCorrectionAdministration>();
        services.AddScoped<IPurchasePrices, PurchasePriceAdministration>();
        services.AddScoped<ICostAllocations, CostAllocationAdministration>();
        services.AddScoped<EffectivePurchaseAllocations>();
        services.AddScoped<IAllocatedPurchaseCosts, AllocatedPurchaseCosts>();
        services.AddScoped<IAllocatedCostTemplates, AllocatedCostTemplates>();
        services.AddScoped<IJobCosts, JobCostAdministration>();
        services.AddScoped<IWorkSupplierSettlements, WorkSupplierSettlementAdministration>();
        services.AddScoped<ICalculationAdministration, CalculationAdministration>();
        services.AddScoped<IOrderCalculation, OrderCalculation>();
        services.AddScoped<IWorkAdministration, WorkAdministration>();
        services.AddScoped<OrderView>();
        services.AddScoped<OrderPriceWorkflow>();
        services.AddScoped<RecordPurchaseWorkflow>();
        services.AddScoped<AllocatePurchaseWorkflow>();
        services.AddScoped<CorrectPurchaseWorkflow>();
        services.AddScoped<SavePurchasePriceWorkflow>();
        services.AddScoped<ProjectView>();
        services.AddScoped<ProjectPriceWorkflow>();
        services.AddScoped<OrderTypeTemplateWorkflow>();
        services.AddScoped<IWorkImageFiles, WorkImageFiles>();
        services.AddScoped<SaveWorkDetailsWorkflow>();
        services.AddScoped<CreateOrderWorkflow>();
        services.AddScoped<CreateProjectWorkflow>();
        services.AddScoped<IEmployeeIdentity, EmployeeIdentity>();
        services.AddSingleton<ImageFileStore>();
        services.AddSingleton<IStoredFileFault, NoStoredFileFault>();
        services.AddScoped<StoredFileAdministration>();
        services.AddScoped<IStoredFileAdministration>(provider => provider.GetRequiredService<StoredFileAdministration>());
        services.AddScoped<ICompanyLogoFiles>(provider => provider.GetRequiredService<StoredFileAdministration>());
        services.AddScoped<ICompanyProfile, CompanyProfileService>();
        services.AddScoped<IFileOwnerPolicy, CompanyFileOwnerPolicy>();
        services.AddScoped<IFileOwnerPolicy, OrderImageOwnerPolicy>();
        services.AddScoped<IFileOwnerPolicy, ProjectImageOwnerPolicy>();
        services.AddScoped<SaveCompanySettingsWorkflow>();
        services.AddScoped<ISessionValidator>(provider => provider.GetRequiredService<AccessService>());

        return services;
    }
}

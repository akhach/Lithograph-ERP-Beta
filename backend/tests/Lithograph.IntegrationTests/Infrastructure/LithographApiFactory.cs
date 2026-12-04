using System.Globalization;
using Lithograph.Application.Coordination;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Partners;
using Lithograph.Infrastructure.Modules.Files;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Lithograph.IntegrationTests.Infrastructure;

/// <summary>Hosts the API in the Testing environment with an explicitly supplied connection setting.</summary>
public sealed class LithographApiFactory(
    string? connectionString,
    bool includeErrorProbe = false,
    bool synchronizeCatalog = false,
    bool includeBoundaryProbe = false,
    bool enableSetupFault = false,
    int? loginPermitLimit = null,
    int? loginWindowSeconds = null,
    string? storagePath = null,
    string? environmentName = null,
    Action<IServiceCollection>? configureTestServices = null) : WebApplicationFactory<Program>
{
    /// <summary>A closed local port and no password: lets tests run the host without any database.</summary>
    public const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=lithograph_beta_test;Username=unreachable_probe;Timeout=2;Pooling=false";

    public LogCapture Logs { get; } = new();

    public SetupFaultGate? SetupFault { get; } = enableSetupFault ? new SetupFaultGate() : null;

    public StoredFileFaultGate FileFault { get; } = new();

    public AgreedPriceFaultGate PriceFault { get; } = new();

    public RecordPurchaseFaultGate PurchaseFault { get; } = new();

    public AccountCreateFaultGate AccountFault { get; } = new();

    public AccountReadFaultGate AccountReadFault { get; } = new();

    public TransferRecordFaultGate TransferFault { get; } = new();

    public CorrectionRecordFaultGate TransferCorrectionFault { get; } = new();

    public ReceiptRecordFaultGate ReceiptFault { get; } = new();

    public CancellationDecisionFaultGate CancellationFault { get; } = new();

    public CustomerRefundFaultGate CustomerRefundFault { get; } = new();

    public PersonalContributionFaultGate PersonalContributionFault { get; } = new();

    public ReimbursementPayoutCorrectionFaultGate ReimbursementPayoutCorrectionFault { get; } = new();

    public AllocatePurchaseFaultGate AllocationFault { get; } = new();

    public PurchaseAllocationReadFaultGate AllocationReadFault { get; } = new();

    public CorrectPurchaseFaultGate CorrectionFault { get; } = new();

    public SupplierPaymentFaultGate SupplierPaymentFault { get; } = new();

    public SupplierPaymentCorrectionFaultGate SupplierPaymentCorrectionFault { get; } = new();

    public SupplierAdvanceFaultGate SupplierAdvanceFault { get; } = new();

    public SupplierRefundFaultGate SupplierRefundFault { get; } = new();

    public SavePurchasePriceFaultGate PurchasePriceFault { get; } = new();

    public CalculationSaveFaultGate CalculationFault { get; } = new();

    public OrderEstimateReadFaultGate EstimateReadFault { get; } = new();

    public QuickClientFaultGate QuickClientFault { get; } = new();

    public MutableClock Clock { get; } = new();

    public TestFileOwners TestOwners { get; } = new();

    public string StoragePath { get; } = string.IsNullOrWhiteSpace(storagePath)
        ? Path.Combine(Path.GetTempPath(), "lithograph-beta-files", Guid.NewGuid().ToString("N"))
        : storagePath;

    public bool OwnsStorage { get; } = string.IsNullOrWhiteSpace(storagePath);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(string.IsNullOrWhiteSpace(environmentName)
            ? TestDatabaseGuard.TestingEnvironment
            : environmentName);

        var settings = new Dictionary<string, string?>
        {
            [TestSettings.ApplicationConnectionKey] = connectionString ?? string.Empty,
            ["Access:SynchronizeOnStartup"] = synchronizeCatalog ? "true" : "false",
            ["Persistence:IncludeBoundaryProbe"] = includeBoundaryProbe ? "true" : "false",
            ["Files:StoragePath"] = StoragePath,
        };
        if (loginPermitLimit is int permit)
        {
            settings["Authentication:LoginPermitLimit"] = permit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (loginWindowSeconds is int window)
        {
            settings["Authentication:LoginWindowSeconds"] = window.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(settings));

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILoggerProvider>(Logs);
            if (includeErrorProbe)
            {
                services.AddControllers().AddApplicationPart(typeof(ErrorProbeController).Assembly);
            }

            if (SetupFault is not null)
            {
                services.AddSingleton(SetupFault);
                services.Replace(ServiceDescriptor.Singleton<IAccessSetupFault>(SetupFault));
            }

            services.AddSingleton(TestOwners);
            services.AddSingleton<IFileOwnerPolicy>(TestOwners);
            services.AddSingleton(FileFault);
            services.Replace(ServiceDescriptor.Singleton<IStoredFileFault>(FileFault));
            services.AddSingleton(PriceFault);
            services.Replace(ServiceDescriptor.Singleton<IAgreedPriceFault>(PriceFault));
            services.AddSingleton(PurchaseFault);
            services.Replace(ServiceDescriptor.Singleton<IRecordPurchaseFault>(PurchaseFault));
            services.AddSingleton(AccountFault);
            services.Replace(ServiceDescriptor.Singleton<IAccountCreateFault>(AccountFault));
            services.AddSingleton(AccountReadFault);
            services.Replace(ServiceDescriptor.Singleton<IAccountReadFault>(AccountReadFault));
            services.AddSingleton(TransferFault);
            services.Replace(ServiceDescriptor.Singleton<ITransferRecordFault>(TransferFault));
            services.AddSingleton(TransferCorrectionFault);
            services.Replace(ServiceDescriptor.Singleton<ICorrectionRecordFault>(TransferCorrectionFault));
            services.AddSingleton(ReceiptFault);
            services.Replace(ServiceDescriptor.Singleton<IReceiptRecordFault>(ReceiptFault));
            services.AddSingleton(CancellationFault);
            services.Replace(ServiceDescriptor.Singleton<ICancellationDecisionFault>(CancellationFault));
            services.AddSingleton(CustomerRefundFault);
            services.Replace(ServiceDescriptor.Singleton<ICustomerRefundFault>(CustomerRefundFault));
            services.AddSingleton(PersonalContributionFault);
            services.Replace(ServiceDescriptor.Singleton<IPersonalContributionFault>(PersonalContributionFault));
            services.AddSingleton(ReimbursementPayoutCorrectionFault);
            services.Replace(ServiceDescriptor.Singleton<IReimbursementPayoutCorrectionFault>(ReimbursementPayoutCorrectionFault));
            services.AddSingleton(AllocationFault);
            services.Replace(ServiceDescriptor.Singleton<IAllocatePurchaseFault>(AllocationFault));
            services.AddSingleton(AllocationReadFault);
            services.Replace(ServiceDescriptor.Singleton<IPurchaseAllocationReadFault>(AllocationReadFault));
            services.AddSingleton(CorrectionFault);
            services.Replace(ServiceDescriptor.Singleton<ICorrectPurchaseFault>(CorrectionFault));
            services.AddSingleton(SupplierPaymentFault);
            services.Replace(ServiceDescriptor.Singleton<ISupplierPaymentFault>(SupplierPaymentFault));
            services.AddSingleton(SupplierPaymentCorrectionFault);
            services.Replace(ServiceDescriptor.Singleton<ISupplierPaymentCorrectionFault>(SupplierPaymentCorrectionFault));
            services.AddSingleton(SupplierAdvanceFault);
            services.Replace(ServiceDescriptor.Singleton<ISupplierAdvanceFault>(SupplierAdvanceFault));
            services.AddSingleton(SupplierRefundFault);
            services.Replace(ServiceDescriptor.Singleton<ISupplierRefundFault>(SupplierRefundFault));
            services.AddSingleton(PurchasePriceFault);
            services.Replace(ServiceDescriptor.Singleton<ISavePurchasePriceFault>(PurchasePriceFault));
            services.AddSingleton(CalculationFault);
            services.Replace(ServiceDescriptor.Singleton<ICalculationSaveFault>(CalculationFault));
            services.AddSingleton(EstimateReadFault);
            services.Replace(ServiceDescriptor.Singleton<IOrderEstimateReadFault>(EstimateReadFault));
            services.AddSingleton(QuickClientFault);
            services.Replace(ServiceDescriptor.Singleton<IQuickClientFault>(QuickClientFault));
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
            configureTestServices?.Invoke(services);
        });
    }

    /// <summary>
    /// Keeps cookies the server issued under the test clock. The stock cookie jar drops a
    /// session whose expiry is behind the wall clock even when that session is still valid
    /// for the clock the API is using.
    /// </summary>
    public new HttpClient CreateClient()
    {
        ClientOptions.HandleCookies = false;
        return CreateDefaultClient(new TestCookieJar());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && OwnsStorage)
        {
            TestStorageCleanup.DeleteTree(StoragePath);
        }

        base.Dispose(disposing);
    }

    private sealed class TestCookieJar : DelegatingHandler
    {
        private readonly Dictionary<string, string> cookies = new(StringComparer.Ordinal);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (cookies.Count > 0 && !request.Headers.Contains("Cookie"))
            {
                request.Headers.TryAddWithoutValidation(
                    "Cookie",
                    string.Join("; ", cookies.Select(pair => pair.Key + "=" + pair.Value)));
            }

            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.Headers.TryGetValues("Set-Cookie", out var values))
            {
                foreach (var value in values)
                {
                    Remember(value);
                }
            }

            return response;
        }

        private void Remember(string setCookie)
        {
            var parts = setCookie.Split(';');
            var pair = parts[0];
            var separator = pair.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                return;
            }

            var name = pair[..separator].Trim();
            var raw = pair[(separator + 1)..].Trim();
            if (name.Length == 0 || raw.Length == 0 || Cleared(parts))
            {
                cookies.Remove(name);
                return;
            }

            cookies[name] = raw;
        }

        private static bool Cleared(string[] parts)
        {
            foreach (var part in parts.Skip(1))
            {
                var item = part.Trim();
                if (item.StartsWith("max-age=", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(item.AsSpan("max-age=".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var age)
                    && age <= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}

public sealed class LogCapture : ILoggerProvider
{
    public List<string> Messages { get; } = [];

    public void Clear()
    {
        lock (Messages)
        {
            Messages.Clear();
        }
    }

    public string[] Snapshot()
    {
        lock (Messages)
        {
            return [.. Messages];
        }
    }

    public ILogger CreateLogger(string categoryName) => new CaptureLogger(Messages);

    public void Dispose()
    {
    }

    private sealed class CaptureLogger(List<string> messages) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (messages)
            {
                messages.Add(formatter(state, exception));
                if (exception is not null)
                {
                    messages.Add(exception.GetType().Name + ": " + exception.Message);
                }
            }
        }
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }
}

/// <summary>Test clock. Unset calls follow the system clock so other tests are unchanged.</summary>
public sealed class MutableClock : TimeProvider
{
    private readonly Lock gate = new();

    private DateTimeOffset? utc;

    public void SetUtc(DateTimeOffset utc)
    {
        lock (gate)
        {
            this.utc = utc.ToUniversalTime();
        }
    }

    public void Reset()
    {
        lock (gate)
        {
            utc = null;
        }
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (gate)
        {
            return utc ?? TimeProvider.System.GetUtcNow();
        }
    }
}

public sealed class CalculationSaveFaultGate : ICalculationSaveFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public bool ThrowAfterFlush { get; set; }

    public void ArmHold(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        ThrowAfterFlush = false;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public void AfterResultFlush()
    {
        if (ThrowAfterFlush)
        {
            throw new InvalidOperationException("Calculation save fault.");
        }
    }

    public async Task AfterResultHeldAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class AccountCreateFaultGate : IAccountCreateFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int AfterAccount { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        AfterAccount = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public void AfterAccountFlush()
    {
        if (AfterAccount <= 0)
        {
            return;
        }

        AfterAccount--;
        throw new InvalidOperationException("Account create fault.");
    }

    public async Task AfterAccountHeldAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class AccountReadFaultGate : IAccountReadFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public async Task AfterAccountListCountAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class TransferRecordFaultGate : ITransferRecordFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int AfterOutgoing { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        AfterOutgoing = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public void AfterOutgoingFlush()
    {
        if (AfterOutgoing <= 0)
        {
            return;
        }

        AfterOutgoing--;
        throw new InvalidOperationException("Transfer record fault.");
    }

    public async Task AfterTransferHeldAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class CorrectionRecordFaultGate : ICorrectionRecordFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int AfterOffset { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        AfterOffset = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public void AfterOffsetFlush()
    {
        if (AfterOffset <= 0)
        {
            return;
        }

        AfterOffset--;
        throw new InvalidOperationException("Correction record fault.");
    }

    public async Task AfterCorrectionHeldAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class ReceiptRecordFaultGate : IReceiptRecordFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int AfterReceipt { get; set; }

    public int AfterMovement { get; set; }

    public int AfterCorrection { get; set; }

    public int AfterOffset { get; set; }

    public int AfterAllocation { get; set; }

    private TaskCompletionSource? beforeLocksEntry;

    private Task? beforeLocksRelease;

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void ArmBeforeFinancialLocks(TaskCompletionSource entered, Task releaseLock)
    {
        beforeLocksRelease = releaseLock;
        beforeLocksEntry = entered;
    }

    public void Clear()
    {
        AfterReceipt = 0;
        AfterMovement = 0;
        AfterCorrection = 0;
        AfterOffset = 0;
        AfterAllocation = 0;
        release = null;
        beforeLocksRelease = null;
        Interlocked.Exchange(ref pendingEntry, null);
        Interlocked.Exchange(ref beforeLocksEntry, null);
    }

    public void AfterReceiptFlush() => ThrowOnce(() => AfterReceipt, value => AfterReceipt = value, "Receipt record fault.");

    public void AfterMovementFlush() => ThrowOnce(() => AfterMovement, value => AfterMovement = value, "Receipt movement fault.");

    public void AfterCorrectionFlush() => ThrowOnce(() => AfterCorrection, value => AfterCorrection = value, "Receipt correction fault.");

    public void AfterCorrectionOffsetFlush() => ThrowOnce(() => AfterOffset, value => AfterOffset = value, "Receipt offset fault.");

    public void AfterAllocationFlush() => ThrowOnce(() => AfterAllocation, value => AfterAllocation = value, "Receipt allocation fault.");

    public Task AfterReceiptHeldAsync(CancellationToken cancellationToken) => HoldAsync(cancellationToken);

    public Task AfterCorrectionHeldAsync(CancellationToken cancellationToken) => HoldAsync(cancellationToken);

    public Task AfterAllocationHeldAsync(CancellationToken cancellationToken) => HoldAsync(cancellationToken);

    public async Task BeforeFinancialLocksAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref beforeLocksEntry, null);
        if (entered is null || beforeLocksRelease is null)
        {
            return;
        }

        entered.TrySetResult();
        await beforeLocksRelease.WaitAsync(cancellationToken);
    }

    private static void ThrowOnce(Func<int> read, Action<int> write, string message)
    {
        var remaining = read();
        if (remaining <= 0)
        {
            return;
        }

        write(remaining - 1);
        throw new InvalidOperationException(message);
    }

    private async Task HoldAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class RecordPurchaseFaultGate : IRecordPurchaseFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int AfterPurchase { get; set; }

    public int AfterPayable { get; set; }

    public int AfterPayment { get; set; }

    public int AfterCommitted { get; set; }

    private TaskCompletionSource? beforeResultEntry;

    private Task? beforeResultRelease;

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void ArmBeforeResult(TaskCompletionSource entered, Task releaseLock)
    {
        beforeResultRelease = releaseLock;
        beforeResultEntry = entered;
    }

    public void Clear()
    {
        AfterPurchase = 0;
        AfterPayable = 0;
        AfterPayment = 0;
        AfterCommitted = 0;
        release = null;
        beforeResultRelease = null;
        Interlocked.Exchange(ref pendingEntry, null);
        Interlocked.Exchange(ref beforeResultEntry, null);
    }

    public void AfterPurchaseFlush()
    {
        if (AfterPurchase <= 0)
        {
            return;
        }

        AfterPurchase--;
        throw new InvalidOperationException("Injected purchase failure.");
    }

    public void AfterPayableFlush()
    {
        if (AfterPayable <= 0)
        {
            return;
        }

        AfterPayable--;
        throw new InvalidOperationException("Injected payable failure.");
    }

    public void AfterPaymentFlush()
    {
        if (AfterPayment <= 0)
        {
            return;
        }

        AfterPayment--;
        throw new InvalidOperationException("Injected payment failure.");
    }

    public void AfterCommittedRead()
    {
        if (AfterCommitted <= 0)
        {
            return;
        }

        AfterCommitted--;
        throw new InvalidOperationException("Injected committed read failure.");
    }

    public async Task BeforeResultReadAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref beforeResultEntry, null);
        var pending = beforeResultRelease;
        if (entered is null || pending is null)
        {
            return;
        }

        entered.TrySetResult();
        await pending.WaitAsync(cancellationToken);
    }

    public async Task AfterPurchaseHeldAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class OrderEstimateReadFaultGate : IOrderEstimateReadFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public async Task AfterOrderLoadedAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class PurchaseAllocationReadFaultGate : IPurchaseAllocationReadFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public async Task AfterAllocationsLoadedAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class CorrectPurchaseFaultGate : ICorrectPurchaseFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    private TaskCompletionSource? pendingBeforeWrite;

    private Task? beforeWriteRelease;

    public int AfterCorrection { get; set; }

    public int AfterPayable { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        AfterCorrection = 0;
        AfterPayable = 0;
        release = null;
        beforeWriteRelease = null;
        Interlocked.Exchange(ref pendingEntry, null);
        Interlocked.Exchange(ref pendingBeforeWrite, null);
    }

    public void ArmBeforeWrite(TaskCompletionSource entered, Task releaseLock)
    {
        beforeWriteRelease = releaseLock;
        pendingBeforeWrite = entered;
    }

    public void AfterCorrectionFlush()
    {
        if (AfterCorrection <= 0)
        {
            return;
        }

        AfterCorrection--;
        throw new InvalidOperationException("Injected correction failure.");
    }

    public void AfterPayableFlush()
    {
        if (AfterPayable <= 0)
        {
            return;
        }

        AfterPayable--;
        throw new InvalidOperationException("Injected payable adjustment failure.");
    }

    public async Task AfterCorrectionHeldAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }

    public async Task BeforeCorrectionWriteAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingBeforeWrite, null);
        if (entered is null || beforeWriteRelease is null)
        {
            return;
        }

        entered.TrySetResult();
        await beforeWriteRelease.WaitAsync(cancellationToken);
    }
}

public sealed class SavePurchasePriceFaultGate : ISavePurchasePriceFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int AfterPrice { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        AfterPrice = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public void AfterPriceFlush()
    {
        if (AfterPrice <= 0)
        {
            return;
        }

        AfterPrice--;
        throw new InvalidOperationException("Injected supplier-price failure.");
    }

    public async Task AfterPriceHeldAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class AllocatePurchaseFaultGate : IAllocatePurchaseFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int AfterAllocation { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        AfterAllocation = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public void AfterAllocationFlush()
    {
        if (AfterAllocation <= 0)
        {
            return;
        }

        AfterAllocation--;
        throw new InvalidOperationException("Injected allocation failure.");
    }

    public async Task AfterAllocationHeldAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class PersonalContributionFaultGate : IPersonalContributionFault
{
    public int FailAfterContribution { get; set; }

    public void Clear()
    {
        FailAfterContribution = 0;
    }

    public void AfterContribution()
    {
        if (FailAfterContribution <= 0)
        {
            return;
        }

        FailAfterContribution--;
        throw new InvalidOperationException("Injected personal-contribution failure.");
    }
}

public sealed class CustomerRefundFaultGate : ICustomerRefundFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int FailBeforeCommit { get; set; }

    public int FailCorrectionBeforeCommit { get; set; }

    public int FailCorrectionAfterRead { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        FailBeforeCommit = 0;
        FailCorrectionBeforeCommit = 0;
        FailCorrectionAfterRead = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public async Task AfterLockedAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }

    public void BeforeCommit()
    {
        if (FailBeforeCommit <= 0)
        {
            return;
        }

        FailBeforeCommit--;
        throw new InvalidOperationException("Injected customer-refund failure.");
    }

    public void BeforeCorrectionCommit()
    {
        if (FailCorrectionBeforeCommit <= 0)
        {
            return;
        }

        FailCorrectionBeforeCommit--;
        throw new InvalidOperationException("Injected customer-refund correction failure.");
    }

    public void AfterCorrectionRead()
    {
        if (FailCorrectionAfterRead <= 0)
        {
            return;
        }

        FailCorrectionAfterRead--;
        throw new InvalidOperationException("Injected customer-refund correction read failure.");
    }
}

public sealed class CancellationDecisionFaultGate : ICancellationDecisionFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int FailBeforeCommit { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        FailBeforeCommit = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public async Task AfterLockedAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }

    public void BeforeCommit()
    {
        if (FailBeforeCommit <= 0)
        {
            return;
        }

        FailBeforeCommit--;
        throw new InvalidOperationException("Injected cancellation failure.");
    }
}

public sealed class AgreedPriceFaultGate : IAgreedPriceFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int AfterVersion { get; set; }

    public int AfterAdjustment { get; set; }

    public int AfterReceivable { get; set; }

    public int AfterCommitted { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        AfterVersion = 0;
        AfterAdjustment = 0;
        AfterReceivable = 0;
        AfterCommitted = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public void AfterPriceVersion()
    {
        if (AfterVersion <= 0)
        {
            return;
        }

        AfterVersion--;
        throw new InvalidOperationException("Injected price failure.");
    }

    public Task AfterReceivableAdjustmentAsync(CancellationToken cancellationToken)
    {
        if (AfterAdjustment <= 0)
        {
            return Task.CompletedTask;
        }

        AfterAdjustment--;
        throw new InvalidOperationException("Injected receivable adjustment failure.");
    }

    public void AfterReceivableWrite()
    {
        if (AfterReceivable <= 0)
        {
            return;
        }

        AfterReceivable--;
        throw new InvalidOperationException("Injected receivable failure.");
    }

    public void AfterCommittedRead()
    {
        if (AfterCommitted <= 0)
        {
            return;
        }

        AfterCommitted--;
        throw new InvalidOperationException("Injected committed price response failure.");
    }

    public Task AfterOrderLockedAsync(CancellationToken cancellationToken) => HoldAdjustmentAsync(cancellationToken);

    private async Task HoldAdjustmentAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class QuickClientFaultGate : IQuickClientFault
{
    public int Remaining { get; set; }

    public void ThrowIfArmed()
    {
        if (Remaining <= 0)
        {
            return;
        }

        Remaining--;
        throw new InvalidOperationException("Injected quick-client failure.");
    }
}

public sealed class SetupFaultGate : IAccessSetupFault
{
    public int Remaining { get; set; }

    public void AfterDirectorPersisted()
    {
        if (Remaining <= 0)
        {
            return;
        }

        Remaining--;
        throw new InvalidOperationException("Injected setup failure.");
    }
}

public sealed class SupplierPaymentFaultGate : ISupplierPaymentFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int AfterPayment { get; set; }

    public int AfterApplication { get; set; }

    public int AfterMovement { get; set; }

    public int AfterCommitted { get; set; }

    private TaskCompletionSource? payableEntry;

    private Task? payableRelease;

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void ArmAfterPayableTotal(TaskCompletionSource entered, Task releaseLock)
    {
        payableRelease = releaseLock;
        payableEntry = entered;
    }

    public void Clear()
    {
        AfterPayment = 0;
        AfterApplication = 0;
        AfterMovement = 0;
        AfterCommitted = 0;
        release = null;
        payableRelease = null;
        Interlocked.Exchange(ref pendingEntry, null);
        Interlocked.Exchange(ref payableEntry, null);
    }

    public async Task BeforePaymentWriteAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }

    public void AfterPaymentFlush()
    {
        if (AfterPayment <= 0)
        {
            return;
        }

        AfterPayment--;
        throw new InvalidOperationException("Injected supplier-payment failure.");
    }

    public void AfterApplicationFlush()
    {
        if (AfterApplication <= 0)
        {
            return;
        }

        AfterApplication--;
        throw new InvalidOperationException("Injected supplier-payment application failure.");
    }

    public void AfterMovementFlush()
    {
        if (AfterMovement <= 0)
        {
            return;
        }

        AfterMovement--;
        throw new InvalidOperationException("Injected supplier-payment movement failure.");
    }

    public void AfterCommittedRead()
    {
        if (AfterCommitted <= 0)
        {
            return;
        }

        AfterCommitted--;
        throw new InvalidOperationException("Injected supplier-payment read failure.");
    }

    public async Task AfterPayableTotalAsync(CancellationToken cancellationToken)
    {
        var entered = Interlocked.Exchange(ref payableEntry, null);
        var pending = payableRelease;
        if (entered is null || pending is null)
        {
            return;
        }

        entered.TrySetResult();
        await pending.WaitAsync(cancellationToken);
    }
}

public sealed class SupplierPaymentCorrectionFaultGate : ISupplierPaymentCorrectionFault
{
    public int AfterOffset { get; set; }

    public int AfterCommitted { get; set; }

    public void Clear()
    {
        AfterOffset = 0;
        AfterCommitted = 0;
    }

    public void AfterOffsetFlush()
    {
        if (AfterOffset <= 0)
        {
            return;
        }

        AfterOffset--;
        throw new InvalidOperationException("Injected supplier-payment correction failure.");
    }

    public void AfterCommittedRead()
    {
        if (AfterCommitted <= 0)
        {
            return;
        }

        AfterCommitted--;
        throw new InvalidOperationException("Injected supplier-payment correction read failure.");
    }
}

public sealed class SupplierRefundFaultGate : ISupplierRefundFault
{
    private TaskCompletionSource? pendingEntry;

    private Task? release;

    public int BeforeRefund { get; set; }

    public void ArmLock(TaskCompletionSource entered, Task releaseLock)
    {
        release = releaseLock;
        pendingEntry = entered;
    }

    public void Clear()
    {
        BeforeRefund = 0;
        release = null;
        Interlocked.Exchange(ref pendingEntry, null);
    }

    public async Task BeforeRefundWriteAsync(CancellationToken cancellationToken)
    {
        if (BeforeRefund > 0)
        {
            BeforeRefund--;
            throw new InvalidOperationException("Injected supplier-refund failure.");
        }

        var entered = Interlocked.Exchange(ref pendingEntry, null);
        if (entered is null || release is null)
        {
            return;
        }

        entered.TrySetResult();
        await release.WaitAsync(cancellationToken);
    }
}

public sealed class SupplierAdvanceFaultGate : ISupplierAdvanceFault
{
    public int BeforeAdvance { get; set; }

    public int BeforeApplication { get; set; }

    public void Clear()
    {
        BeforeAdvance = 0;
        BeforeApplication = 0;
    }

    public Task BeforeAdvanceWriteAsync(CancellationToken cancellationToken)
    {
        if (BeforeAdvance <= 0)
        {
            return Task.CompletedTask;
        }

        BeforeAdvance--;
        throw new InvalidOperationException("Injected supplier-advance failure.");
    }

    public Task BeforeApplicationWriteAsync(CancellationToken cancellationToken)
    {
        if (BeforeApplication <= 0)
        {
            return Task.CompletedTask;
        }

        BeforeApplication--;
        throw new InvalidOperationException("Injected supplier-advance application failure.");
    }
}

public sealed class ReimbursementPayoutCorrectionFaultGate : IReimbursementPayoutCorrectionFault
{
    public int BeforeCommit { get; set; }

    public void Clear()
    {
        BeforeCommit = 0;
    }

    public void BeforeCorrectionCommit()
    {
        if (BeforeCommit <= 0)
        {
            return;
        }

        BeforeCommit--;
        throw new InvalidOperationException("Injected reimbursement payout correction failure.");
    }
}

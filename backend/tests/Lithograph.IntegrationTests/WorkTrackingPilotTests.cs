using System.Data;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Company;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Partners;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Modules.Partners;
using Lithograph.Infrastructure.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Lithograph.IntegrationTests;

// TestServer, supplied records and SQL translation only. No application startup or database fixture.
public sealed class WorkTrackingPilotTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly Guid Id = Guid.NewGuid();
    private const string Orders = "/api/work/orders";
    private static readonly string Detail = $"{Orders}/{Id}";
    private static readonly Caller Director = new(FrontendTestHost.DirectorId, "synthetic",
        PermissionCatalog.All.Select(p => p.Code).ToHashSet());

    [Fact]
    public async Task EvenDirectorCannotDispatchOtherOperationsOrOverrideTheInstallation()
    {
        await using var app = await StartAsync("Office");
        using var client = await DirectorAsync(app);
        client.DefaultRequestHeaders.Add("X-Work-Tracking-Only", "false");
        foreach (var path in new[]
        {
            "/api/work/projects", "/api/work/eligible-projects", "/api/work/partner-history",
            $"/api/work/price-approvals/{Id}", $"/api/calculation/orders/{Id}/calculator",
            "/api/calculation/templates", "/API/FINANCE/ACCOUNTS/", "/api/finance/salary-periods",
            $"/api/finance/loan-events/{Id}", "/api/purchasing/purchases", "/api/partners/companies?role=supplier",
            "/api/reports/future", Orders + "?price=5", Orders + "?sort=price", Orders + "?pilot=false",
        })
        {
            using var response = await client.GetAsync(path, Token);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        foreach (var path in new[] { Detail + "/agreed-price", Detail + "/agreed-price/calculation",
            Detail + "/cancel", Detail + "/reopen", "/api/work/projects", $"/api/files/{Id}/owner" })
        {
            using var response = await client.PostAsJsonAsync(path, new { }, Token);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using var employee = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(employee, "valid");
        using var denied = await employee.GetAsync(Orders, Token);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Theory]
    [InlineData("Office", true)]
    [InlineData("Development", false)]
    [InlineData("Testing", false)]
    public async Task SessionAndOrderWireContractsFollowTheHostNotTheRole(string environment, bool pilot)
    {
        await using var app = await StartAsync(environment);
        using var client = await DirectorAsync(app);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me", Token);
        Assert.Equal(pilot, me.TryGetProperty("workTrackingOnly", out var flag) && flag.GetBoolean());
        var permissions = me.GetProperty("permissions").Deserialize<string[]>()!;
        Assert.Contains(PermissionCatalog.CreateWorkCode, permissions);
        Assert.Contains(PermissionCatalog.AdministerUsers.Code, permissions);
        foreach (var code in new[] { PermissionCatalog.ViewSellingPrice.Code, PermissionCatalog.UseCalculatorCode,
            PermissionCatalog.ViewCustomerMoneyCode, PermissionCatalog.RecordPurchasesCode })
            Assert.Equal(!pilot, permissions.Contains(code));

        var order = await client.GetFromJsonAsync<JsonElement>(Detail, Token);
        foreach (var name in new[] { "canApprovePrice", "agreedPrice", "settlementState", "receivable", "projectId" })
            Assert.Equal(!pilot, order.TryGetProperty(name, out _));
        var types = await client.GetFromJsonAsync<JsonElement>("/api/work/order-types", Token);
        Assert.Equal(!pilot, types[0].TryGetProperty("calculatorTemplateId", out _));
        var history = await client.GetFromJsonAsync<JsonElement>(Orders + "?search=print&inProgress=false&page=2", Token);
        var item = history.GetProperty("items")[0];
        Assert.Equal("print", item.GetProperty("title").GetString());
        foreach (var name in new[] { "agreedTotal", "agreedCurrency", "settlementState", "subsection" })
            Assert.Equal(!pilot, item.TryGetProperty(name, out _));
        Assert.Equal(pilot ? 0 : 1, financeReads);
        using var projects = await client.GetAsync("/api/work/projects", Token);
        Assert.Equal(pilot ? HttpStatusCode.Forbidden : HttpStatusCode.OK, projects.StatusCode);
    }

    [Fact]
    public async Task CustomerToArtworkAndFinishUsesNormalWorkflowsIncludingReplay()
    {
        await using var app = await StartAsync("Office");
        using var client = await DirectorAsync(app);
        using var users = await client.GetAsync("/api/access/users", Token);
        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
        using var company = await client.PostAsJsonAsync("/api/partners/companies", new { name = "Shop", isClient = true }, Token);
        Assert.Equal(HttpStatusCode.Created, company.StatusCode);
        Assert.DoesNotContain("isSupplier", await company.Content.ReadAsStringAsync(Token));
        using var quick = await client.PostAsJsonAsync("/api/partners/quick-clients", new { kind = "company", name = "Shop" }, Token);
        Assert.Equal(HttpStatusCode.Created, quick.StatusCode);
        var customers = await client.GetFromJsonAsync<JsonElement>("/api/partners/client-selection?eligible=new", Token);
        Assert.Equal(Id, customers.GetProperty("items")[0].GetProperty("id").GetGuid());

        using var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "synthetic.png" } };
        using var upload = await client.PostAsync("/api/files", form, Token);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var draft = new { kind = WorkKinds.Standalone, customerId = Id, customerKind = "company", orderTypeId = Id,
            title = "print", quantity = 1, workState = WorkStates.InProduction, images = new[] { new { fileId = Id } } };
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var created = await client.PostAsJsonAsync(Orders, draft, Token);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.DoesNotContain("agreedPrice", await created.Content.ReadAsStringAsync(Token));
        }

        Assert.Equal(1, attachments);
        using var content = await client.GetAsync($"/api/files/{Id}/content", Token);
        Assert.Equal("image/png", content.Content.Headers.ContentType?.MediaType);
        using var move = await client.PostAsJsonAsync(Detail + "/move", new { version = 1, mode = "status", target = "on_hold" }, Token);
        Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        using var finished = await client.PostAsJsonAsync(Detail + "/finish", new { version = 2 }, Token);
        var result = await finished.Content.ReadFromJsonAsync<JsonElement>(Token);
        Assert.Equal(DerivedWorkStatus.Finished, result.GetProperty("derivedStatus").GetString());
        Assert.False(result.TryGetProperty("receivable", out _));
        Assert.Equal(0, financeReads);
    }

    [Fact]
    public async Task RejectsHiddenAndNestedInputsBeforeDispatch()
    {
        await using var app = await StartAsync("Office");
        using var client = await DirectorAsync(app);
        foreach (var body in new object[] { new { kind = "standalone", agreedPrice = 45 },
            new { kind = "standalone", images = new[] { new { fileId = Id, amount = 5 } } } })
        {
            using var invalid = await client.PostAsJsonAsync(Orders, body, Token);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using var child = await client.PostAsJsonAsync(Orders, new { kind = "project", projectId = Id }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, child.StatusCode);
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent([1, 2, 3]), "file", "synthetic.png" },
            { new StringContent("project"), "ownerType" },
        };
        using var upload = await client.PostAsync("/api/files", form, Token);
        Assert.Equal(HttpStatusCode.Forbidden, upload.StatusCode);
        Assert.Null(committed);
    }

    [Fact]
    public async Task RealModuleGuardsRejectSupplierProjectAndCalculatorBeforeStorage()
    {
        var pilot = new WorkTrackingPilot(true);
        var partners = new PartnerAdministration(null!, null!, null!, pilot, NullLogger<PartnerAdministration>.Instance);
        await Forbidden(() => partners.CreateCompanyAsync(Director, new("Shop", null, null, true, true, null, true, null), Id, Token));
        await Forbidden(() => partners.CreateContactAsync(Director, new("Shop", null, null, null, false, false, true, null, true, null), Id, Token));
        var work = new WorkAdministration(null!, null!, TimeProvider.System, Options.Create(new WorkLimitOptions()), null!, pilot);
        await Forbidden(() => work.ApplyOrderUpdateAsync(null!, Director, Id,
            new("standalone", Id, null, null, null, Id, "print", null, 1, "on_hold", null, false, null, 1), Token));
        await Assert.ThrowsAsync<RequestException>(() => work.CreateOrderTypeAsync(Director, new("Print", true, null, Id), Token));
        var files = new ProjectImageOwnerPolicy(null!, pilot);
        Assert.Equal(FileOwnerAnswer.Missing, await files.EvaluateAsync(Director, Id, Id, FileOwnerAction.Read, Token));
        var rows = new[] { new WorkOrder { Kind = WorkKinds.Project, ProjectId = Id },
            new WorkOrder { Kind = WorkKinds.Standalone, WorkFinishedAt = DateTimeOffset.UtcNow } }.AsQueryable();
        Assert.NotNull(Assert.Single(pilot.Orders(rows)).WorkFinishedAt);
        Assert.Equal(2, new WorkTrackingPilot(false).Orders(rows).Count());

        static async Task Forbidden(Func<Task> action) =>
            Assert.Equal(403, (await Assert.ThrowsAsync<RequestException>(action)).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DashboardSqlSeparatesWorkFromSettlementBeforePaging(bool inProgress)
    {
        var options = new DbContextOptionsBuilder<LithographDbContext>();
        options.UseLithographNpgsql("Host=synthetic.invalid");
        using var db = new LithographDbContext(options.Options, Options.Create(new PersistenceOptions()));
        string Sql(bool enabled) => new WorkAdministration(db, null!, TimeProvider.System, Options.Create(new WorkLimitOptions()),
            null!, new WorkTrackingPilot(enabled)).FilteredOrders(new("print", inProgress, false, 1, 50, null), null)
            .Take(50).ToQueryString().ToLowerInvariant();
        var query = Sql(true);
        Assert.Contains("standalone", query);
        Assert.Contains("ilike", query);
        Assert.Equal(inProgress, query.Contains("work_finished_at is null", StringComparison.Ordinal));
        Assert.DoesNotContain("finance.", query);
        Assert.DoesNotContain("agreed_price", query);
        var normal = Sql(false);
        Assert.Contains("finance.", normal);
        Assert.Contains("agreed_price", normal);
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    private int attachments;
    private int financeReads;
    private IdempotencyScope? committed;
    private OrderResponse order = new(Id, "ORD", WorkKinds.Standalone, null, null, new("company", Id, "Shop"), null,
        Id, "type", "print", null, 1, WorkStates.InProduction, null, null, null, null, false, SettlementStates.Outstanding,
        WorkStates.InProduction, 1, [], [], [], "UTC", "12:00", [], [], true, new(1, 45, "AMD", "tax", false, []),
        new(Id, 45, "AMD", "pending", []));

    private async Task<WebApplication> StartAsync(string environment)
    {
        var app = FrontendTestHost.BuildApi(environment, configure: services =>
        {
            services.AddSingleton<OrderView>().AddSingleton<ProjectView>().AddSingleton<CreateOrderWorkflow>()
                .AddSingleton<SaveWorkDetailsWorkflow>().AddSingleton<CreateProjectWorkflow>().AddSingleton<OrderPriceWorkflow>()
                .AddSingleton<ProjectPriceWorkflow>().AddSingleton<OrderTypeTemplateWorkflow>()
                .AddSingleton<IAgreedPriceFault, NoAgreedPriceFault>().AddSingleton<IStoredFileFault, NoStoredFileFault>();
            void Supply<T>() where T : class
            {
                var service = DispatchProxy.Create<T, SyntheticModule>();
                ((SyntheticModule)(object)service).Scenario = this;
                services.AddSingleton(service);
            }

            Supply<IAccessAdministration>();
            Supply<IPartnerAdministration>();
            Supply<ICompanyProfile>();
            Supply<IWorkAdministration>();
            Supply<IStoredFileAdministration>();
            Supply<IWorkImageFiles>();
            Supply<ICommandRunner>();
            Supply<IFinanceAdministration>();
            Supply<IOrderCalculation>();
            Supply<ICalculationAdministration>();
            Supply<IDirectorMembership>();
        });
        app.UseAuthorization();
        app.MapControllers();
        app.MapGet("/api/reports/future", () => "not allowed");
        await app.StartAsync(Token);
        return app;
    }

    private static async Task<HttpClient> DirectorAsync(WebApplication app)
    {
        var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client, "director-session");
        client.DefaultRequestHeaders.Add("Idempotency-Key", Id.ToString());
        return client;
    }

    // Only the module calls exercised by the real controllers and workflows are supplied.
    public class SyntheticModule : DispatchProxy
    {
        internal WorkTrackingPilotTests Scenario { get; set; } = null!;
        protected override object Invoke(MethodInfo? method, object?[]? args) => Scenario.Invoke(method!.Name, args!);
    }

    private object Invoke(string method, object?[] args)
    {
        switch (method)
        {
            case nameof(IAccessAdministration.ListUsersAsync): return Task.FromResult<IReadOnlyList<UserSummaryResponse>>([]);
            case nameof(IPartnerAdministration.CreateCompanyAsync):
                return Task.FromResult(new PartnerCompanyResponse(Id, "Shop", null, null, true, true, "active", true, 1, null));
            case nameof(IPartnerAdministration.QuickCreateAsync):
                return Task.FromResult<QuickClientResult>(new QuickClientCreatedResult(new("company", Id, "Shop", true)));
            case nameof(IPartnerAdministration.ListClientSelectionAsync):
                return Task.FromResult(new PartnerPage<ClientSelectionItem>([new("company", Id, "Shop", true)], 1, 50, 1));
            case nameof(ICompanyProfile.EnsureAsync): return Task.CompletedTask;
            case nameof(IStoredFileAdministration.UploadAsync):
                return Task.FromResult(new StoredFileResponse(Id, "synthetic.png", "image/png", 3, 1, 1, "synthetic",
                    DateTimeOffset.UtcNow, Director.UserId, null, null));
            case nameof(IStoredFileAdministration.OpenContentAsync):
                return Task.FromResult(new StoredFileContent(new MemoryStream([1, 2, 3]), "image/png", "synthetic.png"));
            case nameof(IWorkAdministration.FingerprintOrderCreate): return "synthetic";
            case nameof(IWorkAdministration.StageOrderCreateAsync):
                var request = (OrderWrite)args[2]!;
                return Task.FromResult(new StagedOrderCreate(Id, new([request.Images!.Single().FileId], [])));
            case nameof(IWorkImageFiles.ApplyAsync):
                Assert.Equal(WorkImageOwners.Order, args[2]);
                attachments++;
                return Task.CompletedTask;
            case nameof(ICommandRunner.RunIdempotentAsync): return CreateAsync(args);
            case nameof(ICommandRunner.ReadSnapshotAsync): return ((Func<CancellationToken, Task<OrderResponse>>)args[0]!)(Token);
            case nameof(IWorkAdministration.GetOrderAsync): return Task.FromResult(order);
            case nameof(IWorkAdministration.ListProjectsAsync): return Task.FromResult(new ProjectListPageResponse([], 1, 50, 0));
            case nameof(IWorkAdministration.MoveOrderAsync):
                return Task.FromResult(new OrderMoveResponse(Id, 2, null, false, WorkStates.OnHold, true));
            case nameof(IWorkAdministration.FinishOrderAsync):
                order = order with { WorkFinishedAt = DateTimeOffset.UtcNow, DerivedStatus = DerivedWorkStatus.Finished };
                return Task.FromResult(order);
            case nameof(IWorkAdministration.ListOrderTypesAsync): return Task.FromResult<OrderTypeResponse[]>([new(Id, "type", true, 1, Id)]);
            case nameof(IWorkAdministration.ListOrdersAsync):
                var query = (OrderListQuery)args[1]!;
                Assert.False(query.InProgress);
                Assert.Equal(2, query.Page);
                OrderListItemResponse row = new(Id, "order", "ORD", query.Search!, "Shop", "finished", null, false, null,
                    null, null, "outstanding", "payment_pending", false, Id, 3, 45, "AMD");
                return Task.FromResult(new OrderListPageResponse([row], 2, 50, 51, "ready", null, null, DateTimeOffset.UtcNow, "UTC", "12:00"));
            case nameof(IDirectorMembership.IsActiveDirectorAsync): return Task.FromResult(true);
            case nameof(IFinanceAdministration.IsCancellationPendingAsync): return Task.FromResult(false);
            case nameof(IFinanceAdministration.ReadOrderReceivableAsync):
                financeReads++;
                return Task.FromResult(order.Receivable);
            default: throw new NotSupportedException(method);
        }
    }

    private async Task<OrderResponse> CreateAsync(object?[] args)
    {
        var scope = (IdempotencyScope)args[0]!;
        Assert.Equal(Id, scope.Key);
        if (committed is null)
        {
            await ((Func<ICommandContext, CancellationToken, Task<IdempotencyOutcome>>)args[1]!)(null!, Token);
            committed = scope;
        }
        Assert.Equal(committed, scope);
        return await ((Func<Guid, CancellationToken, Task<OrderResponse>>)args[2]!)(Id, Token);
    }
}

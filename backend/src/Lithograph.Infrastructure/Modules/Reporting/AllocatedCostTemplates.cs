using System.Security.Cryptography;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Modules.Reporting;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Reporting;
using Lithograph.Infrastructure.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Lithograph.Infrastructure.Modules.Reporting;

public sealed class AllocatedCostTemplates(LithographDbContext db, ICommandRunner runner, IAllocatedPurchaseCosts costs,
    IHostEnvironment environment, IDataProtectionProvider protection) : IAllocatedCostTemplates
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly IDataProtector receipts = protection.CreateProtector("Lithograph.Reporting.AllocatedCostTemplate.Open.v1");

    public Task<DraftState> CreateAsync(Guid actor, PilotSettings settings, CancellationToken ct) =>
        runner.RunAsync(async (ctx, token) =>
        {
            await RequireDesigner(actor, token);
            var template = new AllocatedCostTemplate { Id = Guid.CreateVersion7(), Revision = 1, Draft = Encode(settings) };
            db.Add(template);
            await ctx.FlushAsync(ModuleNames.Reporting, token);
            return await State(template, token);
        }, ct);

    public Task<DraftState> DraftAsync(Guid actor, Guid id, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireDesigner(actor, token);
            return await State(await Find(id, token), token);
        }, ct);

    public Task<DraftState> EditAsync(Guid actor, Guid id, EditPilot edit, CancellationToken ct) =>
        Change(actor, id, edit.ExpectedRevision, (t, _) =>
        {
            t.Draft = Encode(edit.Settings);
            return Task.CompletedTask;
        }, ct);

    public Task<DraftState> PublishAsync(Guid actor, Guid id, PublishPilot publish, CancellationToken ct) =>
        Change(actor, id, publish.ExpectedRevision, (t, _) =>
        {
            db.Add(new AllocatedCostVersion { TemplateId = id, Version = ++t.PublishedVersion, Definition = t.Draft });
            return Task.CompletedTask;
        }, ct);

    public Task<DraftState> ShareAsync(Guid actor, Guid id, SharePilot share, CancellationToken ct) =>
        Change(actor, id, share.ExpectedRevision, async (_, token) =>
        {
            var wanted = share.Recipients?.ToHashSet();
            if (wanted is null || await db.Users.CountAsync(u => wanted.Contains(u.Id), token) != wanted.Count)
                throw RequestException.Validation("recipients", "Select existing users.");
            var shares = db.Set<AllocatedCostShare>();
            var current = await shares.Where(s => s.TemplateId == id).ToListAsync(token);
            shares.RemoveRange(current.Where(s => !wanted.Contains(s.UserId)));
            shares.AddRange(wanted.Except(current.Select(s => s.UserId))
                .Select(user => new AllocatedCostShare { TemplateId = id, UserId = user }));
        }, ct);

    private Task<DraftState> Change(Guid actor, Guid id, int expected, Func<AllocatedCostTemplate, CancellationToken, Task> change,
        CancellationToken ct) => runner.RunAsync(async (ctx, token) =>
    {
        var keys = AdvisoryLockKeys.For(AdvisoryLockKeys.ReportingTemplate, id);
        await ctx.AcquireAsync(new AdvisoryLock(ModuleRank.Reporting, 1, keys.Key1, keys.Key2), token);
        await RequireDesigner(actor, token);
        var template = await Find(id, token);
        if (template.Revision != expected)
            throw new RequestException(ErrorCodes.ConcurrencyConflict, "Reload the draft before saving.", 409);
        await change(template, token);
        template.Revision++;
        await ctx.FlushAsync(ModuleNames.Reporting, token);
        return await State(template, token);
    }, ct);

    private async Task RequireDesigner(Guid actor, CancellationToken ct)
    {
        if (environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment ||
            !await AllocatedPurchaseCosts.Viewers(db).AnyAsync(u => u.Id == actor &&
                u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == PilotDesignAccess.Design)), ct))
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);
    }

    private async Task<AllocatedCostTemplate> Find(Guid id, CancellationToken ct) =>
        await db.Set<AllocatedCostTemplate>().SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw Unavailable();

    private async Task<DraftState> State(AllocatedCostTemplate template, CancellationToken ct) =>
        new(template.Id, template.Revision, template.PublishedVersion, Decode(template.Draft),
            await db.Set<AllocatedCostShare>().Where(s => s.TemplateId == template.Id)
                .OrderBy(s => s.UserId).Select(s => s.UserId).ToArrayAsync(ct));

    // One eligibility predicate for discovery, opening and running. Even designers use a share on recipient routes.
    private IQueryable<AllocatedCostVersion> Visible(Guid actor, bool latest)
    {
        if (environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment) throw Unavailable();
        return from s in db.Set<AllocatedCostShare>()
               join viewer in AllocatedPurchaseCosts.Viewers(db) on s.UserId equals viewer.Id
               join t in db.Set<AllocatedCostTemplate>() on s.TemplateId equals t.Id
               join v in db.Set<AllocatedCostVersion>() on t.Id equals v.TemplateId
               where viewer.Id == actor && (!latest || t.PublishedVersion == v.Version)
               select v;
    }

    public async Task<ListedPilot[]> ListAsync(Guid actor, CancellationToken ct)
    {
        var latest = await Visible(actor, latest: true).AsNoTracking().OrderBy(v => v.TemplateId).ToArrayAsync(ct);
        return latest.Select(v => new ListedPilot(v.TemplateId, v.Version, Decode(v.Definition).Settings.Title)).ToArray();
    }

    public async Task<PublishedPilot> OpenAsync(Guid actor, Guid id, CancellationToken ct)
    {
        var v = await Visible(actor, latest: true).SingleOrDefaultAsync(v => v.TemplateId == id, ct) ?? throw Unavailable();
        return new(id, v.Version, Decode(v.Definition), receipts.Protect(ReceiptSubject(actor, id, v.Version)));
    }

    public Task<PilotResult> RunAsync(Guid actor, Guid id, int version, string? openReceipt, IReadOnlyDictionary<string, string?[]> inputs, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            RequireReceipt(openReceipt, actor, id, version);
            var v = await Visible(actor, latest: false).SingleOrDefaultAsync(v => v.TemplateId == id && v.Version == version, token)
                ?? throw Unavailable();
            var filter = PilotFilters.Resolve(Decode(v.Definition).Settings, inputs);
            return new PilotResult(id, v.Version, await costs.ReadInSnapshotAsync(actor, filter, token));
        }, ct);

    private static string ReceiptSubject(Guid actor, Guid id, int version) =>
        FormattableString.Invariant($"{actor:N}:{id:N}:{version}");

    private void RequireReceipt(string? receipt, Guid actor, Guid id, int version)
    {
        if (string.IsNullOrEmpty(receipt)) throw Unavailable();
        try
        {
            if (receipts.Unprotect(receipt) == ReceiptSubject(actor, id, version)) return;
        }
        catch (CryptographicException)
        {
            // Invalid, modified, or no longer decryptable: same denial as a missing definition.
        }
        throw Unavailable();
    }

    private static string Encode(PilotSettings settings) => JsonSerializer.Serialize(PilotFilters.Define(settings), Json);
    private static PilotDefinition Decode(string json) => JsonSerializer.Deserialize<PilotDefinition>(json, Json)!;
    private static RequestException Unavailable() => new(ErrorCodes.NotFound, "The requested resource was not found.", 404);
}

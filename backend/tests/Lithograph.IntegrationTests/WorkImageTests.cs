using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task OrderImages_SaveReorderPreviewAndKeepReferencedBytes()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var project = await CreateProjectAsync(director, company.Id, "Spring catalog", null, null);
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        var editId = await PermissionIdAsync(director, PermissionCatalog.EditWorkCode);
        var uploadId = await PermissionIdAsync(director, PermissionCatalog.UploadFilesCode);
        await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Work viewer", [viewId])]);
        await CreateUserAsync(director, "editor", [await CreateRoleAsync(director, "Work editor", [viewId, editId])]);
        await CreateUserAsync(director, "clerk", [await CreateRoleAsync(director, "Work clerk", [viewId, editId, uploadId])]);
        using var viewer = await SignedInAsync("viewer");
        using var editor = await SignedInAsync("editor");
        using var clerk = await SignedInAsync("clerk");

        var wide = EncodePng(wide: true);
        var tall = EncodePng(wide: false);
        var first = await UploadPngAsync(director, wide, "wide.png");
        var second = await UploadPngAsync(director, tall, "tall.png");
        var abandoned = await UploadPngAsync(director, EncodePng(wide: true), "abandoned.png");
        Assert.Equal(FileLifecycle.Temporary, await ImageLifecycleAsync(first.Id));

        var tooMany = await PutImagesAsync(director, order, Enumerable.Range(0, 21).Select(_ => first.Id).ToArray(), order.Version);
        await AuthClient.AssertErrorAsync(tooMany, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var duplicate = await PutImagesAsync(director, order, [first.Id, first.Id], order.Version);
        await AuthClient.AssertErrorAsync(duplicate, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Empty((await GetImagesAsync(director, order.Id)).Images);

        var saved = await SaveImagesAsync(director, order, [first.Id, second.Id], order.Version);
        Assert.Equal([first.Id, second.Id], saved.Images.Select(image => image.FileId).ToArray());
        Assert.Equal([0, 1], saved.Images.Select(image => image.SortOrder).ToArray());
        Assert.True(saved.Images[0].Width > saved.Images[0].Height);
        Assert.Equal("image/png", saved.Images[0].MediaType);
        Assert.Contains(saved.Activity, entry => entry.Summary.Contains("images", StringComparison.Ordinal));
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(first.Id));
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(second.Id));
        Assert.Equal(wide, await DownloadImageAsync(viewer, first.Id));
        using (var decoded = SKBitmap.Decode(wide))
        {
            Assert.Equal(0, decoded.GetPixel(0, 0).Alpha);
        }

        await AuthClient.AssertErrorAsync(
            await viewer.GetAsync($"/api/files/{abandoned.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        var ownerAttach = await AuthClient.PostAsync(director, $"/api/files/{abandoned.Id}/owner", new { ownerType = "order", ownerId = order.Id });
        await AuthClient.AssertErrorAsync(ownerAttach, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var deleteAttached = await AuthClient.SendAsync(director, HttpMethod.Delete, $"/api/files/{first.Id}");
        await AuthClient.AssertErrorAsync(deleteAttached, HttpStatusCode.Conflict, ErrorCodes.FileReferenced);

        using (var capture = new CommandCapture())
        {
            var listed = await director.GetFromJsonAsync<PreviewPage>("/api/work/orders?inProgress=false&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Equal(first.Id, listed!.Items.Single(item => item.Id == order.Id).PreviewFileId);
            var readers = capture.Commands.Where(sql => sql.Contains("image_attachments", StringComparison.Ordinal)).ToArray();
            Assert.NotEmpty(readers);
            Assert.All(readers, sql => Assert.Contains("orders", sql, StringComparison.Ordinal));
        }

        var reordered = await SaveImagesAsync(director, order, [second.Id, first.Id], saved.Version);
        Assert.Equal([second.Id, first.Id], reordered.Images.Select(image => image.FileId).ToArray());
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(first.Id));
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(second.Id));
        var afterReorder = await director.GetFromJsonAsync<PreviewPage>("/api/work/orders?inProgress=false&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(second.Id, afterReorder!.Items.Single(item => item.Id == order.Id).PreviewFileId);

        var titled = await SaveDetailAsync(director, order.Id, new
        {
            orderTypeId = order.OrderTypeId,
            title = "Poster kept",
            quantity = order.Quantity,
            workState = order.WorkState,
            version = reordered.Version,
        });
        Assert.Equal("Poster kept", titled.Title);
        Assert.Equal([second.Id, first.Id], (await GetImagesAsync(director, order.Id)).Images.Select(image => image.FileId).ToArray());

        var stale = await PutImagesAsync(director, order, [first.Id], order.Version);
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal([second.Id, first.Id], (await GetImagesAsync(director, order.Id)).Images.Select(image => image.FileId).ToArray());

        var third = await UploadPngAsync(director, EncodePng(wide: false), "third.png");
        fixture.Factory.FileFault.LifecycleFaults = 1;
        var failed = await PutImagesAsync(director, order, [second.Id, first.Id, third.Id], titled.Version);
        await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        Assert.DoesNotContain("Injected", await failed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var afterFault = await GetImagesAsync(director, order.Id);
        Assert.Equal(titled.Version, afterFault.Version);
        Assert.Equal([second.Id, first.Id], afterFault.Images.Select(image => image.FileId).ToArray());
        Assert.Equal(FileLifecycle.Temporary, await ImageLifecycleAsync(third.Id));
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(second.Id));

        var editorSaved = await SaveImagesAsync(editor, order, [first.Id, second.Id], afterFault.Version);
        Assert.Equal([first.Id, second.Id], editorSaved.Images.Select(image => image.FileId).ToArray());
        var foreign = await PutImagesAsync(editor, order, [first.Id, third.Id], editorSaved.Version);
        await AuthClient.AssertErrorAsync(foreign, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal([first.Id, second.Id], (await GetImagesAsync(director, order.Id)).Images.Select(image => image.FileId).ToArray());
        Assert.Equal(FileLifecycle.Temporary, await ImageLifecycleAsync(third.Id));

        var clerkFile = await UploadPngAsync(clerk, EncodePng(wide: true), "clerk.png");
        var stolen = await PutImagesAsync(clerk, order, [third.Id, first.Id], editorSaved.Version);
        await AuthClient.AssertErrorAsync(stolen, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(FileLifecycle.Temporary, await ImageLifecycleAsync(clerkFile.Id));
        Assert.Equal([first.Id, second.Id], (await GetImagesAsync(director, order.Id)).Images.Select(image => image.FileId).ToArray());
        await AuthClient.AssertErrorAsync(
            await clerk.GetAsync($"/api/files/{third.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);

        var projectFile = await UploadPngAsync(director, EncodePng(wide: false), "project.png");
        var projectSaved = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/work/projects/{project.Id}", new
        {
            title = project.Title,
            project.Description,
            project.Deadline,
            project.IsUrgent,
            representativeContactId = project.Representative?.Id,
            team = Array.Empty<object>(),
            images = new[] { new { fileId = projectFile.Id } },
            project.Version,
        });
        Assert.Equal(HttpStatusCode.OK, projectSaved.StatusCode);
        var projectBody = await projectSaved.Content.ReadFromJsonAsync<ProjectImages>(TestContext.Current.CancellationToken);
        Assert.Equal([projectFile.Id], projectBody!.Images.Select(image => image.FileId).ToArray());
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(projectFile.Id));
        var grouped = await director.GetFromJsonAsync<PreviewPage>("/api/work/orders?inProgress=true&groupBy=status&pageSize=50", TestContext.Current.CancellationToken);
        var shown = grouped!.Groups!.SelectMany(group => group.Items).ToArray();
        Assert.Equal(first.Id, shown.Single(item => item.Id == order.Id).PreviewFileId);
        Assert.Null(shown.Single(item => item.Id == project.Id).PreviewFileId);
        Assert.Equal(wide, await DownloadImageAsync(viewer, first.Id));

        await AgeImageAsync(first.Id, uploadedAt: DateTimeOffset.UtcNow.AddHours(-25));
        await CleanupImagesAsync();
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(first.Id));
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(projectFile.Id));

        var removed = await SaveImagesAsync(director, order, [first.Id], editorSaved.Version);
        Assert.Equal([first.Id], removed.Images.Select(image => image.FileId).ToArray());
        Assert.Equal(FileLifecycle.Retained, await ImageLifecycleAsync(second.Id));
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(first.Id));
        await AuthClient.AssertErrorAsync(
            await viewer.GetAsync($"/api/files/{second.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        var listedAfterRemove = await director.GetFromJsonAsync<PreviewPage>("/api/work/orders?inProgress=false&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Equal(first.Id, listedAfterRemove!.Items.Single(item => item.Id == order.Id).PreviewFileId);

        await AgeImageAsync(second.Id, detachedAt: DateTimeOffset.UtcNow.AddHours(-25));
        await AgeImageAsync(abandoned.Id, uploadedAt: DateTimeOffset.UtcNow.AddHours(-25));
        await AgeImageAsync(third.Id, uploadedAt: DateTimeOffset.UtcNow.AddHours(-25));
        await CleanupImagesAsync();
        Assert.Null(await ImageLifecycleAsync(second.Id));
        Assert.Null(await ImageLifecycleAsync(abandoned.Id));
        Assert.Null(await ImageLifecycleAsync(third.Id));
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(first.Id));
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(projectFile.Id));
        Assert.Equal(wide, await DownloadImageAsync(viewer, first.Id));
    }

    private static async Task<ImageOrder> SaveImagesAsync(HttpClient client, OrderBody order, Guid[] fileIds, int version)
    {
        var response = await PutImagesAsync(client, order, fileIds, version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImageOrder>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PutImagesAsync(HttpClient client, OrderBody order, Guid[] fileIds, int version) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/orders/{order.Id}", new
        {
            orderTypeId = order.OrderTypeId,
            title = order.Title,
            quantity = order.Quantity,
            workState = order.WorkState,
            images = fileIds.Select(fileId => new { fileId }).ToArray(),
            version,
        });

    private static async Task<ImageOrder> GetImagesAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<ImageOrder>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private static async Task<UploadedImage> UploadPngAsync(HttpClient client, byte[] bytes, string fileName)
    {
        var token = await AuthClient.TokenAsync(client);
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var content = new MultipartFormDataContent { { file, "file", fileName } };
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/files") { Content = content };
        request.Headers.TryAddWithoutValidation(AccessCookies.CsrfHeaderName, token);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<UploadedImage>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<byte[]> DownloadImageAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"/api/files/{id}/content", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string?> ImageLifecycleAsync(Guid id)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.StoredFiles.Where(file => file.Id == id).Select(file => file.Lifecycle).SingleOrDefaultAsync(TestContext.Current.CancellationToken);
    }

    private async Task AgeImageAsync(Guid id, DateTimeOffset? uploadedAt = null, DateTimeOffset? detachedAt = null)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        if (uploadedAt is DateTimeOffset uploaded)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE files.stored_files SET uploaded_at = {uploaded} WHERE id = {id}",
                TestContext.Current.CancellationToken);
        }

        if (detachedAt is DateTimeOffset detached)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE files.stored_files SET detached_at = {detached} WHERE id = {id}",
                TestContext.Current.CancellationToken);
        }
    }

    private async Task CleanupImagesAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IStoredFileAdministration>().RemoveAbandonedAsync(TestContext.Current.CancellationToken);
    }

    private static byte[] EncodePng(bool wide)
    {
        var info = new SKImageInfo(wide ? 8 : 2, 2, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        bitmap.Erase(SKColors.Transparent);
        bitmap.SetPixel(wide ? 7 : 1, 1, new SKColor(255, 55, 0, 255));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidOperationException("Could not encode the test image.");
        return data.ToArray();
    }

    private sealed record UploadedImage(Guid Id, string MediaType, int Width, int Height);

    private sealed record ImageRow(Guid FileId, string MediaType, int Width, int Height, int SortOrder);

    private sealed record ImageOrder(Guid Id, string Title, int Version, ImageRow[] Images, ImageActivity[] Activity);

    private sealed record ImageActivity(string Summary);

    private sealed record ProjectImages(Guid Id, int Version, ImageRow[] Images);

    private sealed record PreviewPage(PreviewItem[] Items, PreviewGroup[]? Groups);

    private sealed record PreviewGroup(string Id, PreviewItem[] Items);

    private sealed record PreviewItem(Guid Id, string RecordType, Guid? PreviewFileId);
}

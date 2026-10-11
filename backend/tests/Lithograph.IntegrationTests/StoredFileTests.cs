using System.Net;
using System.Text.Json;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Files;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class StoredFileTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task SupportedImages_KeepTransparencyAndAllowDuplicates()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var png = Encode(SKEncodedImageFormat.Png, alpha: true);
        var jpeg = Encode(SKEncodedImageFormat.Jpeg, alpha: false);
        var webp = Encode(SKEncodedImageFormat.Webp, alpha: true);

        var first = await UploadAsync(director, png, @"..\..\secret.png", "application/octet-stream");
        var second = await UploadAsync(director, png, "copy.png", "image/png");
        var jpegFile = await UploadAsync(director, jpeg, "photo.jpg", "image/jpeg");
        var webpFile = await UploadAsync(director, webp, "mark.webp", "image/webp");

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(first.ChecksumSha256, second.ChecksumSha256);
        Assert.Equal(64, first.ChecksumSha256.Length);
        Assert.Equal("secret.png", first.FileName);
        Assert.Equal("image/png", first.MediaType);
        Assert.Equal("image/jpeg", jpegFile.MediaType);
        Assert.Equal("image/webp", webpFile.MediaType);
        Assert.Equal(2, first.Width);
        Assert.Equal(2, webpFile.Height);
        Assert.Null(first.OwnerType);
        Assert.DoesNotContain("storageName", first.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("storagePath", first.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fixture.Factory.StoragePath, first.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LithographBetaFiles", first.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("..", first.FileName, StringComparison.Ordinal);

        Assert.Equal(png, await DownloadAsync(director, first.Id));
        Assert.Equal(webp, await DownloadAsync(director, webpFile.Id));
        using var decoded = SKBitmap.Decode(await DownloadAsync(director, first.Id));
        Assert.Equal(0, decoded.GetPixel(0, 0).Alpha);
        Assert.Equal(255, decoded.GetPixel(1, 1).Alpha);
        Assert.Equal(4, ManagedFiles().Length);
    }

    [Fact]
    public async Task RejectedImages_LeaveNoStoredFile()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var oversized = new byte[FileLimits.MaxBytes + 1];
        oversized[0] = 0x89;
        oversized[1] = 0x50;
        var exact = new byte[FileLimits.MaxBytes];

        await AssertFileErrorAsync(director, oversized, "big.png", "image/png", "10,485,760");
        await AssertFileErrorAsync(director, exact, "exact.png", "image/png", "not a valid");
        await AssertFileErrorAsync(director, "GIF89a not a png"u8.ToArray(), "photo.png", "image/png", "Only JPEG, PNG, and WebP");
        await AssertFileErrorAsync(director, "%PDF-1.4"u8.ToArray(), "scan.jpg", "image/jpeg", "not a valid");
        await AssertFileErrorAsync(director, PngHeader(1, 1), "broken.png", "image/png", "not a valid");
        await AssertFileErrorAsync(director, PngHeader(8193, 1), "huge.png", "image/png", "8,192");
        await AssertFileErrorAsync(director, PngHeader(8192, 1025), "wide.png", "image/png", "8,388,608");
        Assert.Empty(ManagedFiles());

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(0, await db.StoredFiles.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Access_FollowsTheUploaderUntilAnOwnerPolicyAllowsIt()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var uploadPermission = await PermissionIdAsync(director, PermissionCatalog.UploadFiles.Code);
        var uploaderRole = await CreateRoleAsync(director, "Uploader", [uploadPermission]);
        var readerRole = await CreateRoleAsync(director, "Reader", []);
        var clerk = await CreateUserAsync(director, "clerk", [uploaderRole]);
        var viewer = await CreateUserAsync(director, "viewer", [readerRole]);
        using var clerkClient = await SignedInAsync("clerk");
        using var viewerClient = await SignedInAsync("viewer");

        var uploaded = await UploadAsync(clerkClient, Encode(SKEncodedImageFormat.Png, alpha: true), "mark.png", "image/png");
        using (var anonymous = fixture.Factory.CreateClient())
        {
            var anon = await anonymous.GetAsync($"/api/files/{uploaded.Id}/content", TestContext.Current.CancellationToken);
            await AuthClient.AssertErrorAsync(anon, HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        }

        var missingToken = await UploadRawAsync(clerkClient, Encode(SKEncodedImageFormat.Png, false), "x.png", "image/png", csrf: false);
        await AuthClient.AssertErrorAsync(missingToken, HttpStatusCode.Forbidden, ErrorCodes.CsrfValidationFailed);
        var noPermission = await UploadAsync(viewerClient, Encode(SKEncodedImageFormat.Png, false), "x.png", "image/png");
        await AuthClient.AssertErrorAsync(noPermission.Response, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var crossed = await director.GetAsync($"/api/files/{uploaded.Id}/content", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(crossed, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var traversal = await director.GetAsync("/api/files/%2e%2e%2fsecret.png/content", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, traversal.StatusCode);
        var staticFile = await director.GetAsync("/files/secret.png", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, staticFile.StatusCode);

        var unsupported = await AuthClient.SendAsync(clerkClient, HttpMethod.Post, $"/api/files/{uploaded.Id}/owner", new { ownerType = "work", ownerId = Guid.CreateVersion7() });
        await AuthClient.AssertErrorAsync(unsupported, HttpStatusCode.UnprocessableEntity, ErrorCodes.UnsupportedOwner);
        var stillTemporary = await clerkClient.GetFromJsonAsync<FileBody>($"/api/files/{uploaded.Id}", TestContext.Current.CancellationToken);
        Assert.Null(stillTemporary!.OwnerType);

        var ownerId = Guid.CreateVersion7();
        fixture.Factory.TestOwners.Add(ownerId, [clerk.Id], [viewer.Id], [clerk.Id]);
        var attached = await AuthClient.SendAsync(clerkClient, HttpMethod.Post, $"/api/files/{uploaded.Id}/owner", new { ownerType = "test", ownerId });
        Assert.Equal(HttpStatusCode.OK, attached.StatusCode);
        await AuthClient.AssertErrorAsync(
            await director.GetAsync($"/api/files/{uploaded.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await clerkClient.GetAsync($"/api/files/{uploaded.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        Assert.Equal(HttpStatusCode.OK, (await viewerClient.GetAsync($"/api/files/{uploaded.Id}/content", TestContext.Current.CancellationToken)).StatusCode);
        var viewerPermissions = await viewerClient.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(PermissionCatalog.UploadFiles.Code, viewerPermissions!.Permissions);

        var blockedDelete = await AuthClient.SendAsync(clerkClient, HttpMethod.Delete, $"/api/files/{uploaded.Id}");
        await AuthClient.AssertErrorAsync(blockedDelete, HttpStatusCode.Conflict, ErrorCodes.FileReferenced);
        Assert.Single(ManagedFiles());
        await AuthClient.AssertErrorAsync(
            await AuthClient.SendAsync(viewerClient, HttpMethod.Delete, $"/api/files/{uploaded.Id}/owner"),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await AuthClient.SendAsync(director, HttpMethod.Delete, $"/api/files/{uploaded.Id}/owner"),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        Assert.Equal(FileLifecycle.Attached, await LifecycleAsync(uploaded.Id));

        var detached = await AuthClient.SendAsync(clerkClient, HttpMethod.Delete, $"/api/files/{uploaded.Id}/owner");
        Assert.Equal(HttpStatusCode.OK, detached.StatusCode);
        var released = await detached.Content.ReadFromJsonAsync<FileBody>(TestContext.Current.CancellationToken);
        Assert.Null(released!.OwnerType);
        Assert.Equal(FileLifecycle.Retained, await LifecycleAsync(uploaded.Id));
        Assert.Single(ManagedFiles());
        await AuthClient.AssertErrorAsync(
            await viewerClient.GetAsync($"/api/files/{uploaded.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await clerkClient.GetAsync($"/api/files/{uploaded.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await AuthClient.SendAsync(clerkClient, HttpMethod.Post, $"/api/files/{uploaded.Id}/owner", new { ownerType = "test", ownerId }),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await AuthClient.SendAsync(clerkClient, HttpMethod.Delete, $"/api/files/{uploaded.Id}"),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);

        var again = await UploadAsync(clerkClient, Encode(SKEncodedImageFormat.Png, alpha: false), "again.png", "image/png");
        fixture.Factory.TestOwners.Add(ownerId, [clerk.Id], [viewer.Id], [clerk.Id]);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.SendAsync(clerkClient, HttpMethod.Post, $"/api/files/{again.Id}/owner", new { ownerType = "test", ownerId })).StatusCode);
        fixture.Factory.TestOwners.Remove(ownerId);
        await AuthClient.AssertErrorAsync(
            await viewerClient.GetAsync($"/api/files/{again.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.NotFound,
            ErrorCodes.NotFound);
        await AuthClient.AssertErrorAsync(
            await AuthClient.SendAsync(clerkClient, HttpMethod.Delete, $"/api/files/{again.Id}"),
            HttpStatusCode.Conflict,
            ErrorCodes.FileReferenced);
        await AuthClient.AssertErrorAsync(
            await AuthClient.SendAsync(clerkClient, HttpMethod.Delete, $"/api/files/{again.Id}/owner"),
            HttpStatusCode.NotFound,
            ErrorCodes.NotFound);
        Assert.Equal(FileLifecycle.Attached, await LifecycleAsync(again.Id));
        Assert.Contains(FileNames.StorageName(again.Id, ImageKind.Png), ManagedFiles());
    }

    [Fact]
    public async Task FailedSaveAndAbandonedFiles_AreRemovedWithoutTouchingDevelopmentStorage()
    {
        await fixture.ResetAsync();
        var development = SnapshotDevelopment();
        using var director = await DirectorClientAsync();
        var image = Encode(SKEncodedImageFormat.Png, alpha: false);
        fixture.Factory.FileFault.Remaining = 1;
        var failed = await UploadAsync(director, image, "lost.png", "image/png");
        await AuthClient.AssertErrorAsync(failed.Response, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        Assert.DoesNotContain("Injected", await failed.Response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Empty(ManagedFiles());
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            Assert.Equal(0, await db.StoredFiles.CountAsync(TestContext.Current.CancellationToken));
        }

        var kept = await UploadAsync(director, image, "kept.png", "image/png");
        var abandoned = await UploadAsync(director, image, "old.png", "image/png");
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var old = DateTimeOffset.UtcNow.AddHours(-48);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE files.stored_files SET uploaded_at = {old} WHERE id = {abandoned.Id}",
                TestContext.Current.CancellationToken);
        }

        var oldPartial = Path.Combine(fixture.Factory.StoragePath, $"{Guid.CreateVersion7():N}.partial");
        var recentPartial = Path.Combine(fixture.Factory.StoragePath, $"{Guid.CreateVersion7():N}.partial");
        var oldOrphan = Path.Combine(fixture.Factory.StoragePath, $"{Guid.CreateVersion7():N}.png");
        await File.WriteAllBytesAsync(oldPartial, [1], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(recentPartial, [1], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(oldOrphan, image, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(oldPartial, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(oldOrphan, DateTime.UtcNow.AddHours(-2));
        var sibling = Path.Combine(Path.GetTempPath(), "lithograph-secret-" + Guid.NewGuid().ToString("N"));
        await File.WriteAllTextAsync(sibling, "keep", TestContext.Current.CancellationToken);
        try
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IStoredFileAdministration>().RemoveAbandonedAsync(TestContext.Current.CancellationToken);
            Assert.True(File.Exists(oldPartial));
            Assert.True(File.Exists(oldOrphan));
            Assert.True(File.Exists(recentPartial));
            Assert.Equal("keep", await File.ReadAllTextAsync(sibling, TestContext.Current.CancellationToken));
            Assert.Contains(FileNames.StorageName(kept.Id, ImageKind.Png), ManagedFiles());
            Assert.DoesNotContain(FileNames.StorageName(abandoned.Id, ImageKind.Png), ManagedFiles());
            Assert.Equal(development, SnapshotDevelopment());
            Assert.False(FileStorageRules.CanErase(FileStorageLocations.DevelopmentDirectory));
            Assert.Throws<InvalidOperationException>(() => TestStorageCleanup.EraseManagedFiles(FileStorageLocations.DevelopmentDirectory));
        }
        finally
        {
            File.Delete(sibling);
        }
    }

    [Fact]
    public async Task DetachedFile_ExpiresFromDetachTime_AndUploaderAccessDoesNotReturn()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var uploaded = await UploadAsync(director, Encode(SKEncodedImageFormat.Png, alpha: false), "held.png", "image/png");
        var ownerId = Guid.CreateVersion7();
        fixture.Factory.TestOwners.Add(ownerId, [uploaded.UploadedByUserId], [uploaded.UploadedByUserId], [uploaded.UploadedByUserId]);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.SendAsync(director, HttpMethod.Post, $"/api/files/{uploaded.Id}/owner", new { ownerType = "test", ownerId })).StatusCode);
        await AgeAsync(uploaded.Id, DateTimeOffset.UtcNow.AddHours(-48), null);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.SendAsync(director, HttpMethod.Delete, $"/api/files/{uploaded.Id}/owner")).StatusCode);

        await CleanupAsync();
        Assert.Equal(FileLifecycle.Retained, await LifecycleAsync(uploaded.Id));
        Assert.Contains(FileNames.StorageName(uploaded.Id, ImageKind.Png), ManagedFiles());
        await AuthClient.AssertErrorAsync(
            await director.GetAsync($"/api/files/{uploaded.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);

        await AgeAsync(uploaded.Id, null, DateTimeOffset.UtcNow.AddHours(-48));
        await CleanupAsync();
        Assert.Null(await LifecycleAsync(uploaded.Id));
        Assert.DoesNotContain(FileNames.StorageName(uploaded.Id, ImageKind.Png), ManagedFiles());
    }

    [Fact]
    public async Task LifecycleRollback_LeavesBytesAndThePreviousRow()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var image = Encode(SKEncodedImageFormat.Png, alpha: false);
        var uploaded = await UploadAsync(director, image, "stable.png", "image/png");
        var ownerId = Guid.CreateVersion7();
        fixture.Factory.TestOwners.Add(ownerId, [uploaded.UploadedByUserId], [uploaded.UploadedByUserId], [uploaded.UploadedByUserId]);
        fixture.Factory.FileFault.LifecycleFaults = 1;
        var failedAttach = await AuthClient.SendAsync(director, HttpMethod.Post, $"/api/files/{uploaded.Id}/owner", new { ownerType = "test", ownerId });
        await AuthClient.AssertErrorAsync(failedAttach, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        Assert.DoesNotContain("Injected", await failedAttach.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(FileLifecycle.Temporary, await LifecycleAsync(uploaded.Id));
        Assert.Equal(image, await DownloadAsync(director, uploaded.Id));

        Assert.Equal(HttpStatusCode.OK, (await AuthClient.SendAsync(director, HttpMethod.Post, $"/api/files/{uploaded.Id}/owner", new { ownerType = "test", ownerId })).StatusCode);
        fixture.Factory.FileFault.LifecycleFaults = 1;
        var failedDetach = await AuthClient.SendAsync(director, HttpMethod.Delete, $"/api/files/{uploaded.Id}/owner");
        await AuthClient.AssertErrorAsync(failedDetach, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        Assert.Equal(FileLifecycle.Attached, await LifecycleAsync(uploaded.Id));
        Assert.Equal(image, await DownloadAsync(director, uploaded.Id));
    }

    [Fact]
    public async Task FailedByteDelete_StaysPendingUntilTheNextCleanup()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var uploaded = await UploadAsync(director, Encode(SKEncodedImageFormat.Png, alpha: false), "locked.png", "image/png");
        await AgeAsync(uploaded.Id, DateTimeOffset.UtcNow.AddHours(-48), null);
        var path = Path.Combine(fixture.Factory.StoragePath, FileNames.StorageName(uploaded.Id, ImageKind.Png));
        await using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await CleanupAsync();
            Assert.Equal(FileLifecycle.DeletionPending, await LifecycleAsync(uploaded.Id));
            Assert.True(File.Exists(path));
            Assert.NotNull(locked);
        }

        await CleanupAsync();
        Assert.Null(await LifecycleAsync(uploaded.Id));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Cleanup_DoesNotDeleteBytesWhileAttachHoldsTheFile()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var image = Encode(SKEncodedImageFormat.Png, alpha: false);
        var uploaded = await UploadAsync(director, image, "racing.png", "image/png");
        await AgeAsync(uploaded.Id, DateTimeOffset.UtcNow.AddHours(-48), null);
        var ownerId = Guid.CreateVersion7();
        fixture.Factory.TestOwners.Add(ownerId, [uploaded.UploadedByUserId], [uploaded.UploadedByUserId], [uploaded.UploadedByUserId]);
        var (entered, release) = ArmLock();
        try
        {
            var attachTask = AuthClient.SendAsync(director, HttpMethod.Post, $"/api/files/{uploaded.Id}/owner", new { ownerType = "test", ownerId });
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            var cleanupTask = CleanupAsync();
            await WaitForWaitingAdvisoryLockAsync();
            release.TrySetResult();
            var attached = await attachTask;
            await cleanupTask;
            Assert.Equal(HttpStatusCode.OK, attached.StatusCode);
            Assert.Equal(FileLifecycle.Attached, await LifecycleAsync(uploaded.Id));
            Assert.Equal(image, await DownloadAsync(director, uploaded.Id));
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.FileFault.Clear();
        }
    }

    [Fact]
    public async Task Cleanup_ClaimsAnExpiredFileBeforeAConcurrentAttach()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var uploaded = await UploadAsync(director, Encode(SKEncodedImageFormat.Png, alpha: false), "claimed.png", "image/png");
        await AgeAsync(uploaded.Id, DateTimeOffset.UtcNow.AddHours(-48), null);
        var ownerId = Guid.CreateVersion7();
        fixture.Factory.TestOwners.Add(ownerId, [uploaded.UploadedByUserId], [uploaded.UploadedByUserId], [uploaded.UploadedByUserId]);
        var (entered, release) = ArmLock();
        try
        {
            var cleanupTask = CleanupAsync();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            var attachTask = AuthClient.SendAsync(director, HttpMethod.Post, $"/api/files/{uploaded.Id}/owner", new { ownerType = "test", ownerId });
            await WaitForWaitingAdvisoryLockAsync();
            release.TrySetResult();
            await cleanupTask;
            var attached = await attachTask;
            await AuthClient.AssertErrorAsync(attached, HttpStatusCode.NotFound, ErrorCodes.NotFound);
            Assert.Null(await LifecycleAsync(uploaded.Id));
            Assert.DoesNotContain(FileNames.StorageName(uploaded.Id, ImageKind.Png), ManagedFiles());
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.FileFault.Clear();
        }
    }

    [Fact]
    public async Task TwoCleanups_RemoveOneExpiredFile()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var uploaded = await UploadAsync(director, Encode(SKEncodedImageFormat.Png, alpha: false), "once.png", "image/png");
        await AgeAsync(uploaded.Id, DateTimeOffset.UtcNow.AddHours(-48), null);
        var (entered, release) = ArmLock();
        try
        {
            var first = CleanupAsync();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            var second = CleanupAsync();
            await WaitForWaitingAdvisoryLockAsync();
            release.TrySetResult();
            await first;
            await second;
            Assert.Null(await LifecycleAsync(uploaded.Id));
            Assert.DoesNotContain(FileNames.StorageName(uploaded.Id, ImageKind.Png), ManagedFiles());
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.FileFault.Clear();
        }
    }

    [Fact]
    public async Task Cleanup_RemovesAtMostOneBatch()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var image = Encode(SKEncodedImageFormat.Png, alpha: false);
        for (var index = 0; index < FileLimits.AbandonedBatchSize + 1; index++)
        {
            var uploaded = await UploadAsync(director, image, "batch.png", "image/png");
            Assert.Equal(HttpStatusCode.Created, uploaded.Response.StatusCode);
        }

        await AgeAsync(null, DateTimeOffset.UtcNow.AddHours(-48), null);
        await CleanupAsync();
        Assert.Equal(1, await CountStoredFilesAsync());
        await CleanupAsync();
        Assert.Equal(0, await CountStoredFilesAsync());
        Assert.Empty(ManagedFiles());
    }

    private string[] SnapshotDevelopment()
    {
        var path = FileStorageLocations.DevelopmentDirectory;
        return Directory.Exists(path)
            ? Directory.GetFiles(path).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToArray()
            : [];
    }

    private string[] ManagedFiles() =>
        Directory.Exists(fixture.Factory.StoragePath)
            ? Directory.GetFiles(fixture.Factory.StoragePath).Select(Path.GetFileName).OfType<string>().Where(FileNames.IsManagedName).Order(StringComparer.Ordinal).ToArray()
            : [];

    private async Task<string?> LifecycleAsync(Guid id)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.StoredFiles.Where(file => file.Id == id).Select(file => file.Lifecycle).SingleOrDefaultAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CountStoredFilesAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.StoredFiles.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task AgeAsync(Guid? id, DateTimeOffset? uploadedAt, DateTimeOffset? detachedAt)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        if (uploadedAt is DateTimeOffset uploaded)
        {
            if (id is Guid fileId)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE files.stored_files SET uploaded_at = {uploaded} WHERE id = {fileId}",
                    TestContext.Current.CancellationToken);
            }
            else
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE files.stored_files SET uploaded_at = {uploaded}",
                    TestContext.Current.CancellationToken);
            }
        }

        if (detachedAt is DateTimeOffset detached && id is Guid detachedId)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE files.stored_files SET detached_at = {detached} WHERE id = {detachedId}",
                TestContext.Current.CancellationToken);
        }
    }

    private async Task CleanupAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IStoredFileAdministration>().RemoveAbandonedAsync(TestContext.Current.CancellationToken);
    }

    private (TaskCompletionSource Entered, TaskCompletionSource Release) ArmLock()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.FileFault.ArmLock(entered, release.Task);
        return (entered, release);
    }

    private async Task WaitForWaitingAdvisoryLockAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(4);
        while (DateTime.UtcNow < deadline)
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var connection = db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync(TestContext.Current.CancellationToken);
            }

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted";
            var waiting = Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
            if (waiting > 0)
            {
                return;
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("Timed out waiting for the file lock.");
    }

    private async Task AssertFileErrorAsync(HttpClient client, byte[] bytes, string fileName, string contentType, string message)
    {
        var uploaded = await UploadAsync(client, bytes, fileName, contentType);
        var error = await AuthClient.AssertErrorAsync(uploaded.Response, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains(message, error.Errors!["file"].Single(), StringComparison.Ordinal);
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        var setup = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        Assert.Equal(HttpStatusCode.NoContent, setup.StatusCode);
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username)
    {
        var client = fixture.Factory.CreateClient();
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = ClerkPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task<Guid> PermissionIdAsync(HttpClient client, string code)
    {
        var permissions = await client.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        return permissions!.Single(permission => permission.Code == code).Id;
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var role = await response.Content.ReadFromJsonAsync<IdBody>(TestContext.Current.CancellationToken);
        return role!.Id;
    }

    private static async Task<IdBody> CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<UploadedFile> UploadAsync(HttpClient client, byte[] bytes, string fileName, string contentType)
    {
        var response = await UploadRawAsync(client, bytes, fileName, contentType, csrf: true);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var body = response.StatusCode == HttpStatusCode.Created
            ? JsonSerializer.Deserialize<FileBody>(raw, JsonSerializerOptions.Web)
            : null;
        return new UploadedFile(response, raw, body);
    }

    private static async Task<HttpResponseMessage> UploadRawAsync(HttpClient client, byte[] bytes, string fileName, string contentType, bool csrf)
    {
        string? token = null;
        if (csrf)
        {
            token = await AuthClient.TokenAsync(client);
        }

        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        var content = new MultipartFormDataContent { { file, "file", fileName } };
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/files") { Content = content };
        if (token is not null)
        {
            request.Headers.TryAddWithoutValidation(AccessCookies.CsrfHeaderName, token);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<byte[]> DownloadAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"/api/files/{id}/content", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
        Assert.Equal("nosniff", nosniff!.Single());
        return await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    private static byte[] Encode(SKEncodedImageFormat format, bool alpha)
    {
        var info = new SKImageInfo(2, 2, SKColorType.Rgba8888, alpha ? SKAlphaType.Unpremul : SKAlphaType.Opaque);
        using var bitmap = new SKBitmap(info);
        bitmap.Erase(alpha ? SKColors.Transparent : SKColors.White);
        bitmap.SetPixel(0, 0, new SKColor(0, 0, 0, alpha ? (byte)0 : (byte)255));
        bitmap.SetPixel(1, 1, new SKColor(20, 40, 60, 255));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 100) ?? throw new InvalidOperationException("Could not encode the test image.");
        return data.ToArray();
    }

    private static byte[] PngHeader(int width, int height)
    {
        var bytes = new byte[24];
        bytes[0] = 0x89;
        bytes[1] = 0x50;
        bytes[2] = 0x4E;
        bytes[3] = 0x47;
        bytes[4] = 0x0D;
        bytes[5] = 0x0A;
        bytes[6] = 0x1A;
        bytes[7] = 0x0A;
        bytes[11] = 13;
        bytes[12] = (byte)'I';
        bytes[13] = (byte)'H';
        bytes[14] = (byte)'D';
        bytes[15] = (byte)'R';
        bytes[16] = (byte)(width >> 24);
        bytes[17] = (byte)(width >> 16);
        bytes[18] = (byte)(width >> 8);
        bytes[19] = (byte)width;
        bytes[20] = (byte)(height >> 24);
        bytes[21] = (byte)(height >> 16);
        bytes[22] = (byte)(height >> 8);
        bytes[23] = (byte)height;
        return bytes;
    }

    private sealed record FileBody(
        Guid Id,
        string FileName,
        string MediaType,
        long ByteSize,
        int Width,
        int Height,
        string ChecksumSha256,
        DateTimeOffset UploadedAt,
        Guid UploadedByUserId,
        string? OwnerType,
        Guid? OwnerId);

    private sealed record UploadedFile(HttpResponseMessage Response, string Raw, FileBody? Body)
    {
        public Guid Id => Body!.Id;

        public string FileName => Body!.FileName;

        public string MediaType => Body!.MediaType;

        public int Width => Body!.Width;

        public int Height => Body!.Height;

        public string ChecksumSha256 => Body!.ChecksumSha256;

        public string? OwnerType => Body!.OwnerType;

        public Guid UploadedByUserId => Body!.UploadedByUserId;
    }

    private sealed record PermissionBody(Guid Id, string Code);

    private sealed record IdBody(Guid Id);
}

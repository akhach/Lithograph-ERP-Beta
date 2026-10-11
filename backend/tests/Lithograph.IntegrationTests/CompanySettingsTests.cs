using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Company;
using Lithograph.Application.Modules.Files;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Company;
using Lithograph.Domain.Modules.Files;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SkiaSharp;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class CompanySettingsTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task Defaults_AreCreatedOnce_AndASecondRowIsRejected()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();

        var first = await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);
        var second = await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);
        Assert.NotNull(first);
        Assert.Equal(first.Id, second!.Id);
        Assert.Equal(CompanyRules.DefaultName, first.Name);
        Assert.Equal(CompanyRules.DefaultPrimary, first.PrimaryColor);
        Assert.Equal(CompanyRules.DefaultAccent, first.AccentColor);
        Assert.Equal(CompanyRules.DefaultTimeZone, first.TimeZone);
        Assert.Equal("18:00", first.DefaultDeadline);
        Assert.Null(first.LogoFileId);
        Assert.Equal(1, first.Version);
        Assert.Equal(1, await ProfileCountAsync());

        var saved = await PutAsync(director, first with { Name = "North Press" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICompanyProfile>().EnsureAsync(TestContext.Current.CancellationToken);
        }

        var after = await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);
        Assert.Equal(first.Id, after!.Id);
        Assert.Equal("North Press", after.Name);
        Assert.Equal(2, after.Version);
        Assert.Equal(1, await ProfileCountAsync());

        await using var insertScope = fixture.Factory.Services.CreateAsyncScope();
        var db = insertScope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var inserted = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO company.profile
                (id, singleton, name, primary_color, accent_color, time_zone, default_deadline, logo_file_id, version, updated_at)
            VALUES
                ('00000000-0000-7000-8000-000000000099', TRUE, 'Second', '#112233', '#ABCDEF', 'UTC', TIME '09:00', NULL, 1, NOW())
            """,
            TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, inserted.SqlState);
        Assert.Equal(1, await ProfileCountAsync());
    }

    [Fact]
    public async Task ConcurrentEdits_KeepOneVersion()
    {
        await fixture.ResetAsync();
        using var first = await DirectorClientAsync();
        using var second = await SignedInAsync("director", Password);
        var profile = await first.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);

        var left = PutAsync(first, profile! with { Name = "Left Press" });
        var right = PutAsync(second, profile with { Name = "Right Press" });
        var results = await Task.WhenAll(left, right);
        var statuses = results.Select(result => result.StatusCode).OrderBy(status => status).ToArray();
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], statuses);
        var conflict = results.Single(result => result.StatusCode == HttpStatusCode.Conflict);
        await AuthClient.AssertErrorAsync(conflict, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);

        var saved = await first.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);
        Assert.True(saved!.Name is "Left Press" or "Right Press");
        Assert.Equal(2, saved.Version);
        Assert.Equal(1, await ProfileCountAsync());
    }

    [Fact]
    public async Task Permissions_SeparateBrandingFromAdministration()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewCompanySettingsCode);
        var editId = await PermissionIdAsync(director, PermissionCatalog.EditCompanySettingsCode);
        var uploadId = await PermissionIdAsync(director, PermissionCatalog.UploadFilesCode);
        var viewerRole = await CreateRoleAsync(director, "Company viewer", [viewId]);
        var editorRole = await CreateRoleAsync(director, "Company editor", [viewId, editId]);
        var publisherRole = await CreateRoleAsync(director, "Company publisher", [viewId, editId, uploadId]);
        await CreateUserAsync(director, "viewer", [viewerRole]);
        await CreateUserAsync(director, "editor", [editorRole]);
        await CreateUserAsync(director, "publisher", [publisherRole]);
        await CreateUserAsync(director, "reader", []);
        using var viewer = await SignedInAsync("viewer", ClerkPassword);
        using var editor = await SignedInAsync("editor", ClerkPassword);
        using var publisher = await SignedInAsync("publisher", ClerkPassword);
        using var reader = await SignedInAsync("reader", ClerkPassword);
        using var anonymous = fixture.Factory.CreateClient();

        var branding = await reader.GetAsync("/api/company/branding", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, branding.StatusCode);
        var brandingJson = await branding.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using (var document = JsonDocument.Parse(brandingJson))
        {
            var names = document.RootElement.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            Assert.Equal(["accentColor", "logoFileId", "name", "primaryColor"], names);
        }

        Assert.DoesNotContain("storage", brandingJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fixture.Factory.StoragePath, brandingJson, StringComparison.OrdinalIgnoreCase);
        await AuthClient.AssertErrorAsync(await anonymous.GetAsync("/api/company/branding", TestContext.Current.CancellationToken), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await AuthClient.AssertErrorAsync(await reader.GetAsync("/api/company/profile", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await anonymous.GetAsync("/api/company/profile", TestContext.Current.CancellationToken), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);

        var profile = await viewer.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(await PutAsync(viewer, profile! with { Name = "Hidden Press" }), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var uploaded = await UploadAsync(director, Encode(wide: true), "wide.png");
        await AuthClient.AssertErrorAsync(
            await PutAsync(editor, profile with { LogoFileId = uploaded.Id }),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(
            await PutAsync(publisher, profile with { LogoFileId = uploaded.Id }),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        Assert.Equal(FileLifecycle.Temporary, await LifecycleAsync(uploaded.Id));
        Assert.Null((await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken))!.LogoFileId);

        var renamed = await PutAsync(editor, profile with { Name = "Editor Press" });
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var current = await renamed.Content.ReadFromJsonAsync<ProfileBody>(TestContext.Current.CancellationToken);
        Assert.Equal("Editor Press", current!.Name);
        Assert.Null(current.LogoFileId);

        var randomOwner = await AuthClient.SendAsync(director, HttpMethod.Post, $"/api/files/{uploaded.Id}/owner", new { ownerType = "company", ownerId = Guid.CreateVersion7() });
        await AuthClient.AssertErrorAsync(randomOwner, HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(FileLifecycle.Temporary, await LifecycleAsync(uploaded.Id));

        var owned = await UploadAsync(publisher, Encode(wide: false), "owned.png");
        var attached = await AuthClient.SendAsync(publisher, HttpMethod.Post, $"/api/files/{owned.Id}/owner", new { ownerType = "company", ownerId = current.Id });
        Assert.Equal(HttpStatusCode.OK, attached.StatusCode);
        Assert.Null((await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken))!.LogoFileId);
        await AuthClient.AssertErrorAsync(
            await reader.GetAsync($"/api/files/{owned.Id}/content", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        var detached = await AuthClient.SendAsync(publisher, HttpMethod.Delete, $"/api/files/{owned.Id}/owner");
        Assert.Equal(HttpStatusCode.OK, detached.StatusCode);
        Assert.Equal(FileLifecycle.Retained, await LifecycleAsync(owned.Id));

        var uploaderRole = await CreateRoleAsync(director, "Uploader only", [uploadId]);
        await CreateUserAsync(director, "uploader", [uploaderRole]);
        using var uploader = await SignedInAsync("uploader", ClerkPassword);
        var spare = await UploadAsync(uploader, Encode(wide: false), "spare.png");
        await AuthClient.AssertErrorAsync(
            await AuthClient.SendAsync(uploader, HttpMethod.Post, $"/api/files/{spare.Id}/owner", new { ownerType = "company", ownerId = current.Id }),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        Assert.Equal(FileLifecycle.Temporary, await LifecycleAsync(spare.Id));
    }

    [Fact]
    public async Task LogoReplacement_RollsBack_ThenFollowsTheFileLifecycle()
    {
        await fixture.ResetAsync();
        var development = SnapshotDevelopment();
        using var director = await DirectorClientAsync();
        await CreateUserAsync(director, "reader", []);
        using var reader = await SignedInAsync("reader", ClerkPassword);
        var profile = await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);
        var firstBytes = Encode(wide: true);
        var first = await UploadAsync(director, firstBytes, "wide.png");
        var saved = await PutAsync(director, profile! with { LogoFileId = first.Id });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var withLogo = await saved.Content.ReadFromJsonAsync<ProfileBody>(TestContext.Current.CancellationToken);
        Assert.Equal(first.Id, withLogo!.LogoFileId);
        Assert.Equal(FileLifecycle.Attached, await LifecycleAsync(first.Id));
        Assert.Equal(firstBytes, await DownloadAsync(reader, first.Id));
        using (var decoded = SKBitmap.Decode(firstBytes))
        {
            Assert.True(decoded.Width > decoded.Height);
            Assert.Equal(0, decoded.GetPixel(0, 0).Alpha);
        }

        var profileJson = await (await director.GetAsync("/api/company/profile", TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("storage", profileJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fixture.Factory.StoragePath, profileJson, StringComparison.OrdinalIgnoreCase);
        using (var anonymous = fixture.Factory.CreateClient())
        {
            await AuthClient.AssertErrorAsync(
                await anonymous.GetAsync($"/api/files/{first.Id}/content", TestContext.Current.CancellationToken),
                HttpStatusCode.Unauthorized,
                ErrorCodes.Unauthenticated);
        }

        var secondBytes = Encode(wide: false);
        var second = await UploadAsync(director, secondBytes, "next.png");
        fixture.Factory.FileFault.LifecycleFaults = 1;
        var failed = await PutAsync(director, withLogo with { LogoFileId = second.Id });
        await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        Assert.DoesNotContain("Injected", await failed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(first.Id, (await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken))!.LogoFileId);
        Assert.Equal(FileLifecycle.Attached, await LifecycleAsync(first.Id));
        Assert.Equal(FileLifecycle.Temporary, await LifecycleAsync(second.Id));
        Assert.Equal(firstBytes, await DownloadAsync(reader, first.Id));
        Assert.Equal(secondBytes, await DownloadAsync(director, second.Id));

        var replaced = await PutAsync(director, withLogo with { LogoFileId = second.Id });
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        var current = await replaced.Content.ReadFromJsonAsync<ProfileBody>(TestContext.Current.CancellationToken);
        Assert.Equal(second.Id, current!.LogoFileId);
        Assert.Equal(FileLifecycle.Retained, await LifecycleAsync(first.Id));
        Assert.Equal(FileLifecycle.Attached, await LifecycleAsync(second.Id));
        Assert.Contains(FileNames.StorageName(first.Id, ImageKind.Png), ManagedFiles());
        await AuthClient.AssertErrorAsync(await reader.GetAsync($"/api/files/{first.Id}/content", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(secondBytes, await DownloadAsync(reader, second.Id));

        await AgeAsync(first.Id, detachedAt: DateTimeOffset.UtcNow.AddHours(-25));
        await CleanupAsync();
        Assert.Null(await LifecycleAsync(first.Id));
        Assert.DoesNotContain(FileNames.StorageName(first.Id, ImageKind.Png), ManagedFiles());
        Assert.Equal(secondBytes, await DownloadAsync(reader, second.Id));

        var cancelled = await UploadAsync(director, Encode(wide: false), "cancelled.png");
        Assert.Equal(FileLifecycle.Temporary, await LifecycleAsync(cancelled.Id));
        await AgeAsync(cancelled.Id, uploadedAt: DateTimeOffset.UtcNow.AddHours(-25));
        await CleanupAsync();
        Assert.Null(await LifecycleAsync(cancelled.Id));
        Assert.Equal(FileLifecycle.Attached, await LifecycleAsync(second.Id));

        var orphanId = Guid.CreateVersion7();
        var orphanName = FileNames.StorageName(orphanId, ImageKind.Png);
        var orphanPath = Path.Combine(fixture.Factory.StoragePath, orphanName);
        await File.WriteAllBytesAsync(orphanPath, Encode(wide: false), TestContext.Current.CancellationToken);
        await CleanupAsync();
        Assert.True(File.Exists(orphanPath));
        File.Delete(orphanPath);

        var removed = await PutAsync(director, current with { LogoFileId = null });
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        var cleared = await removed.Content.ReadFromJsonAsync<ProfileBody>(TestContext.Current.CancellationToken);
        Assert.Null(cleared!.LogoFileId);
        Assert.Equal(FileLifecycle.Retained, await LifecycleAsync(second.Id));
        Assert.Contains(FileNames.StorageName(second.Id, ImageKind.Png), ManagedFiles());
        await AuthClient.AssertErrorAsync(await reader.GetAsync($"/api/files/{second.Id}/content", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await AuthClient.AssertErrorAsync(await director.GetAsync($"/api/files/{second.Id}/content", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(development, SnapshotDevelopment());
    }

    [Fact]
    public async Task InvalidSettings_AreRejected_WithoutRewritingTimestamps()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var profile = await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);
        var uploaded = await UploadAsync(director, Encode(wide: false), "clock.png");
        var before = await SnapshotAsync(uploaded.Id);

        var invalid = await PutAsync(director, profile! with { PrimaryColor = "#FFF", AccentColor = "rgb(0,0,50)", TimeZone = "Not/AZone", DefaultDeadline = "24:00" });
        var error = await AuthClient.AssertErrorAsync(invalid, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains("#RRGGBB", error.Errors!["primaryColor"].Single(), StringComparison.Ordinal);
        Assert.Contains("#RRGGBB", error.Errors["accentColor"].Single(), StringComparison.Ordinal);
        Assert.Contains("Asia/Yerevan", error.Errors["timeZone"].Single(), StringComparison.Ordinal);
        Assert.Contains("HH:mm", error.Errors["defaultDeadline"].Single(), StringComparison.Ordinal);
        var unchanged = await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken);
        Assert.Equal(CompanyRules.DefaultPrimary, unchanged!.PrimaryColor);
        Assert.Equal(CompanyRules.DefaultTimeZone, unchanged.TimeZone);
        Assert.Equal("18:00", unchanged.DefaultDeadline);

        var saved = await PutAsync(director, profile with { Name = "Clock Press", TimeZone = "UTC", DefaultDeadline = "09:30" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var after = await SnapshotAsync(uploaded.Id);
        Assert.Equal(before.UploadedAt, after.UploadedAt);
        Assert.Equal(before.UserCreatedAt, after.UserCreatedAt);
        Assert.Equal(before.UserUpdatedAt, after.UserUpdatedAt);
        Assert.Equal(before.SessionCreatedAt, after.SessionCreatedAt);
        Assert.Equal(before.SessionExpiresAt, after.SessionExpiresAt);
        Assert.Equal("UTC", after.TimeZone);
        Assert.Equal("09:30", (await saved.Content.ReadFromJsonAsync<ProfileBody>(TestContext.Current.CancellationToken))!.DefaultDeadline);
        Assert.True(after.ProfileUpdatedAt > before.ProfileUpdatedAt);
    }

    private async Task<HttpResponseMessage> PutAsync(HttpClient client, ProfileBody profile) =>
        await AuthClient.SendAsync(client, HttpMethod.Put, "/api/company/profile", new
        {
            profile.Name,
            profile.PrimaryColor,
            profile.AccentColor,
            profile.TimeZone,
            profile.DefaultDeadline,
            profile.LogoFileId,
            profile.Version,
        });

    private async Task<int> ProfileCountAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.CompanyProfiles.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string?> LifecycleAsync(Guid id)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.StoredFiles.Where(file => file.Id == id).Select(file => file.Lifecycle).SingleOrDefaultAsync(TestContext.Current.CancellationToken);
    }

    private async Task<ClockSnapshot> SnapshotAsync(Guid fileId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var file = await db.StoredFiles.SingleAsync(candidate => candidate.Id == fileId, TestContext.Current.CancellationToken);
        var user = await db.Users.SingleAsync(TestContext.Current.CancellationToken);
        var session = await db.Sessions.SingleAsync(TestContext.Current.CancellationToken);
        var profile = await db.CompanyProfiles.SingleAsync(TestContext.Current.CancellationToken);
        return new ClockSnapshot(file.UploadedAt, user.CreatedAt, user.UpdatedAt, session.CreatedAt, session.ExpiresAt, profile.UpdatedAt, profile.TimeZone);
    }

    private async Task AgeAsync(Guid id, DateTimeOffset? uploadedAt = null, DateTimeOffset? detachedAt = null)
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

    private async Task CleanupAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IStoredFileAdministration>().RemoveAbandonedAsync(TestContext.Current.CancellationToken);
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

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        var setup = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        Assert.Equal(HttpStatusCode.NoContent, setup.StatusCode);
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username, string password)
    {
        var client = fixture.Factory.CreateClient();
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username, password });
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

    private static async Task CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<UploadedFile> UploadAsync(HttpClient client, byte[] bytes, string fileName)
    {
        var token = await AuthClient.TokenAsync(client);
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var content = new MultipartFormDataContent { { file, "file", fileName } };
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/files") { Content = content };
        request.Headers.TryAddWithoutValidation(AccessCookies.CsrfHeaderName, token);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<UploadedFile>(TestContext.Current.CancellationToken);
        return body!;
    }

    private static async Task<byte[]> DownloadAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"/api/files/{id}/content", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    private static byte[] Encode(bool wide)
    {
        var info = new SKImageInfo(wide ? 8 : 2, 2, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        bitmap.Erase(SKColors.Transparent);
        bitmap.SetPixel(1, 1, new SKColor(255, 55, 0, 255));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidOperationException("Could not encode the test image.");
        return data.ToArray();
    }

    private sealed record ProfileBody(
        Guid Id,
        string Name,
        string PrimaryColor,
        string AccentColor,
        string TimeZone,
        string DefaultDeadline,
        Guid? LogoFileId,
        int Version,
        DateTimeOffset UpdatedAt);

    private sealed record UploadedFile(Guid Id);

    private sealed record PermissionBody(Guid Id, string Code);

    private sealed record IdBody(Guid Id);

    private sealed record ClockSnapshot(
        DateTimeOffset UploadedAt,
        DateTimeOffset UserCreatedAt,
        DateTimeOffset? UserUpdatedAt,
        DateTimeOffset SessionCreatedAt,
        DateTimeOffset SessionExpiresAt,
        DateTimeOffset ProfileUpdatedAt,
        string TimeZone);
}

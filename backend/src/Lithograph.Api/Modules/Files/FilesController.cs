using System.Net.Http.Headers;
using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Files;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Files;

[ApiController]
[Route("api/files")]
public sealed class FilesController(IStoredFileAdministration files, ICallerAccess callers, WorkTrackingPilot pilot) : ControllerBase
{
    [PilotOperation]
    [HttpPost]
    [Authorize(Policy = PermissionCatalog.UploadFilesCode)]
    [RequestSizeLimit(FileLimits.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FileLimits.MaxRequestBytes, ValueLengthLimit = 1024)]
    public async Task<ActionResult<StoredFileResponse>> Upload(CancellationToken cancellationToken)
    {
        if (!Request.HasFormContentType)
        {
            throw RequestException.Validation("file", "Choose an image file.");
        }

        var form = await Request.ReadFormAsync(cancellationToken);
        pilot.RejectIf(form.Count != 0 || form.Files.Count != 1);
        var upload = form.Files.GetFile("file") ?? throw RequestException.Validation("file", "Choose an image file.");
        await using var stream = upload.OpenReadStream();
        var created = await files.UploadAsync(await RequireCallerAsync(cancellationToken), stream, upload.FileName, cancellationToken);
        return Created($"/api/files/{created.Id}", created);
    }

    [PilotOperation]
    [HttpGet("{fileId:guid}")]
    public async Task<StoredFileResponse> Get(Guid fileId, CancellationToken cancellationToken) =>
        await files.GetAsync(await RequireCallerAsync(cancellationToken), fileId, cancellationToken);

    [PilotOperation]
    [HttpGet("{fileId:guid}/content")]
    public async Task<IActionResult> Content(Guid fileId, CancellationToken cancellationToken)
    {
        var opened = await files.OpenContentAsync(await RequireCallerAsync(cancellationToken), fileId, cancellationToken);
        Response.Headers.ContentDisposition = InlineDisposition(opened.FileName);
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return new FileStreamResult(opened.Body, opened.MediaType);
    }

    [PilotOperation]
    [HttpDelete("{fileId:guid}")]
    public async Task<IActionResult> Delete(Guid fileId, CancellationToken cancellationToken)
    {
        await files.DeleteAsync(await RequireCallerAsync(cancellationToken), fileId, cancellationToken);
        return NoContent();
    }

    [HttpPost("{fileId:guid}/owner")]
    public async Task<StoredFileResponse> Attach(Guid fileId, [FromBody] OwnerBody? request, CancellationToken cancellationToken) =>
        await files.AttachAsync(
            await RequireCallerAsync(cancellationToken),
            fileId,
            request?.OwnerType,
            request?.OwnerId,
            cancellationToken);

    [HttpDelete("{fileId:guid}/owner")]
    public async Task<StoredFileResponse> Detach(Guid fileId, CancellationToken cancellationToken) =>
        await files.DetachAsync(await RequireCallerAsync(cancellationToken), fileId, cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    private static string InlineDisposition(string fileName)
    {
        var header = new ContentDispositionHeaderValue("inline")
        {
            FileNameStar = fileName,
        };
        return header.ToString();
    }

    public sealed class OwnerBody
    {
        public string? OwnerType { get; set; }

        public Guid? OwnerId { get; set; }
    }
}

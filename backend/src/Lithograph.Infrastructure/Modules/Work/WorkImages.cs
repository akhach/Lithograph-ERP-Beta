using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Work;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Work;

public sealed partial class WorkAdministration
{
    private async Task LockImagesAsync(
        ICommandContext context,
        Guid? orderId,
        Guid? projectId,
        IReadOnlyList<Guid> requested,
        CancellationToken cancellationToken)
    {
        var currentIds = await db.ImageAttachments.AsNoTracking()
            .Where(image => image.OrderId == orderId && image.ProjectId == projectId)
            .Select(image => image.FileId)
            .ToListAsync(cancellationToken);
        foreach (var fileId in currentIds.Concat(requested).Distinct().OrderBy(id => id))
        {
            await context.AcquireAsync(FilesAdvisoryLocks.StoredFile(fileId), cancellationToken);
        }
    }

    private async Task<List<ImageAttachment>> LoadImagesAsync(Guid? orderId, Guid? projectId, CancellationToken cancellationToken) =>
        await db.ImageAttachments
            .Where(image => image.OrderId == orderId && image.ProjectId == projectId)
            .OrderBy(image => image.SortOrder)
            .ThenBy(image => image.Id)
            .ToListAsync(cancellationToken);

    private ImageCommit ReplaceImages(List<ImageAttachment> stored, IReadOnlyList<Guid> next, Guid? orderId, Guid? projectId)
    {
        var current = stored.Select(row => row.FileId).ToArray();
        var byFile = stored.ToDictionary(row => row.FileId);
        foreach (var row in stored)
        {
            if (!next.Contains(row.FileId))
            {
                db.ImageAttachments.Remove(row);
            }
        }

        for (var index = 0; index < next.Count; index++)
        {
            var fileId = next[index];
            if (byFile.TryGetValue(fileId, out var existing))
            {
                existing.SortOrder = index;
            }
            else
            {
                db.ImageAttachments.Add(new ImageAttachment
                {
                    Id = Guid.CreateVersion7(),
                    OrderId = orderId,
                    ProjectId = projectId,
                    FileId = fileId,
                    SortOrder = index,
                });
            }
        }

        return ImageCommit.Between(current, next);
    }

    private async Task<ImageAttachmentResponse[]> ReadImagesAsync(Guid? orderId, Guid? projectId, CancellationToken cancellationToken) =>
        await (
            from image in db.ImageAttachments.AsNoTracking()
            join file in db.StoredFiles.AsNoTracking() on image.FileId equals file.Id
            where image.OrderId == orderId && image.ProjectId == projectId
            orderby image.SortOrder, image.Id
            select new ImageAttachmentResponse(image.FileId, file.MediaType, file.Width, file.Height, image.SortOrder))
        .ToArrayAsync(cancellationToken);
}

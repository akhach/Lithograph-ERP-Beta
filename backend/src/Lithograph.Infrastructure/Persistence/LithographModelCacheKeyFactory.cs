using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Lithograph.Infrastructure.Persistence;

/// <summary>
/// Keeps the test-only probe mapping out of the production model cache.
/// The flag is not otherwise part of the EF options identity.
/// </summary>
internal sealed class LithographModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
    {
        var includeProbe = context is LithographDbContext lithograph && lithograph.IncludeBoundaryProbe;
        return (context.GetType(), designTime, includeProbe);
    }
}

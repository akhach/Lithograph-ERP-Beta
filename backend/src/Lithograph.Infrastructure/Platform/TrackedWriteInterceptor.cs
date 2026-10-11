using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lithograph.Infrastructure.Platform;

/// <summary>
/// Rejects <c>SaveChanges</c> outside a runner transaction, outside a module scope,
/// or when a tracked change belongs to another module. Bulk writes do not pass through here.
/// </summary>
public sealed class TrackedWriteInterceptor(CommandGate gate) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        RejectIfOutOfScope(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        RejectIfOutOfScope(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void RejectIfOutOfScope(DbContext? context)
    {
        if (!gate.TransactionOpen)
        {
            throw new TransactionOwnershipException("SaveChanges requires a command-runner transaction.");
        }

        if (gate.Module is null)
        {
            throw new TransactionOwnershipException("SaveChanges requires an active module write scope.");
        }

        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var module = ModuleIdentity.Of(entry.Entity.GetType());
            if (!string.Equals(module, gate.Module, StringComparison.Ordinal))
            {
                throw new ModuleWriteException(
                    $"Tracked write is in module '{module ?? "unknown"}' while the active scope is '{gate.Module}'.");
            }
        }
    }
}

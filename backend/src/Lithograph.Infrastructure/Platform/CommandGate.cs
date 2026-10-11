namespace Lithograph.Infrastructure.Platform;

/// <summary>Per-request flags the interceptor reads. Only the command runner opens the transaction flag.</summary>
public sealed class CommandGate
{
    public bool TransactionOpen { get; set; }

    public string? Module { get; set; }
}

namespace Lithograph.Domain.Modules.Platform;

public sealed class IdempotencyRecord
{
    public const string Financial = "financial";

    public const string Other = "other";

    public Guid Id { get; set; }

    public Guid ActorUserId { get; set; }

    public string CommandType { get; set; } = "";

    public Guid IdempotencyKey { get; set; }

    public string Fingerprint { get; set; } = "";

    public string CommandClass { get; set; } = Other;

    public string ResourceType { get; set; } = "";

    public Guid ResourceId { get; set; }

    public int StatusCode { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }
}

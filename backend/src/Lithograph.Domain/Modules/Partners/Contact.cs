namespace Lithograph.Domain.Modules.Partners;

public sealed class Contact
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public Guid? CompanyId { get; set; }

    public bool IsRepresentative { get; set; }

    public bool IsClient { get; set; }

    public bool IsSupplier { get; set; }

    public string Stage { get; set; } = PartnerStage.Potential;

    public bool IsActive { get; set; } = true;

    public int Version { get; set; } = 1;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }
}

namespace Lithograph.Domain.Modules.Partners;

/// <summary>
/// The customer on a later order. This is the company or the contact being billed, not the person who handles the order.
/// </summary>
public readonly record struct CustomerParty(CustomerPartyKind Kind, Guid Id)
{
    public const string Company = "company";

    public const string Contact = "contact";

    public string KindCode => Kind switch
    {
        CustomerPartyKind.Company => Company,
        CustomerPartyKind.Contact => Contact,
        _ => throw new InvalidOperationException("The customer party kind is not recognized."),
    };
}

public enum CustomerPartyKind
{
    Company = 1,
    Contact = 2,
}

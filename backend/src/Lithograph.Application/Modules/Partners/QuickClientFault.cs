namespace Lithograph.Application.Modules.Partners;

/// <summary>Test seam for the quick-client command. Production never arms it.</summary>
public interface IQuickClientFault
{
    void ThrowIfArmed();
}

public sealed class NoQuickClientFault : IQuickClientFault
{
    public void ThrowIfArmed()
    {
    }
}

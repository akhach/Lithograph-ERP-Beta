using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Modules.Work;

/// <summary>
/// Payment tracking is not implemented. Standalone orders and projects stay unavailable.
/// Project children have no customer payment of their own.
/// </summary>
public interface ISettlementStateReader
{
    string ForStandaloneOrder();

    string ForProject();

    string ForProjectChild();
}

public sealed class UnavailableSettlementReader : ISettlementStateReader
{
    public string ForStandaloneOrder() => SettlementStates.Unavailable;

    public string ForProject() => SettlementStates.Unavailable;

    public string ForProjectChild() => SettlementStates.NotApplicable;
}

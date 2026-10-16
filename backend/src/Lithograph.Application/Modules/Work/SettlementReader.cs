using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Modules.Work;

/// <summary>
/// The cannot-answer constant. Lists and details derive each record in SQL.
/// This reader is not that answer and is never treated as settled.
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

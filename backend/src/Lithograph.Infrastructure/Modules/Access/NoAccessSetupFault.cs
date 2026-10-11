using Lithograph.Application.Modules.Access;

namespace Lithograph.Infrastructure.Modules.Access;

public sealed class NoAccessSetupFault : IAccessSetupFault
{
    public void AfterDirectorPersisted()
    {
    }
}

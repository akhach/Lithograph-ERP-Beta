using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.UnitTests.Purchasing;

public sealed class AllocationValidationTests
{
    [Fact]
    public void Normalize_RequiresOneTargetAndAPositiveWholeAmount()
    {
        var purchaseId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var both = Assert.Throws<RequestException>(() => AllocationValidation.Normalize(
            purchaseId,
            0,
            [new AllocationLineInput(null, AllocationTargets.Order, orderId, projectId, null, "10")]));
        Assert.Equal("lines[0].orderId", both.Errors!.Keys.Single());
        Assert.Contains("one target", both.Errors["lines[0].orderId"][0], StringComparison.Ordinal);

        var fraction = Assert.Throws<RequestException>(() => AllocationValidation.Normalize(
            purchaseId,
            0,
            [new AllocationLineInput(null, AllocationTargets.Overhead, null, null, null, "10.5")]));
        Assert.Equal("lines[0].amount", fraction.Errors!.Keys.Single());

        var draft = AllocationValidation.Normalize(
            purchaseId,
            0,
            [new AllocationLineInput(null, AllocationTargets.Overhead, null, null, null, "10")]);
        var again = AllocationValidation.Normalize(
            purchaseId,
            0,
            [new AllocationLineInput(null, AllocationTargets.Overhead, null, null, null, "10")]);
        Assert.Equal(AllocationValidation.Fingerprint(draft), AllocationValidation.Fingerprint(again));
        var changed = AllocationValidation.Normalize(
            purchaseId,
            0,
            [new AllocationLineInput(null, AllocationTargets.Overhead, null, null, null, "11")]);
        Assert.NotEqual(AllocationValidation.Fingerprint(draft), AllocationValidation.Fingerprint(changed));
    }
}

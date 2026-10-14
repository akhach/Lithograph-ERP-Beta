using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Calculation;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Calculation;

public static class CalculationSaveValidation
{
    public static SaveCalculationCommand Normalize(
        int expectedSequence,
        int expectedOrderVersion,
        Guid templateVersionId,
        IReadOnlyList<RuntimeInputWrite>? inputs,
        IReadOnlyList<RuntimeRateSelectionWrite>? selections)
    {
        if (expectedSequence < 0)
        {
            throw RequestException.Validation("expectedSequence", "Reload this order before saving a calculation.");
        }

        if (expectedOrderVersion < 1)
        {
            throw RequestException.Validation("expectedOrderVersion", "Reload this order before saving a calculation.");
        }

        if (templateVersionId == Guid.Empty)
        {
            throw RequestException.Validation("templateVersionId", "Choose the published calculator.");
        }

        return new SaveCalculationCommand(
            expectedSequence,
            expectedOrderVersion,
            templateVersionId,
            inputs ?? [],
            selections ?? []);
    }

    public static string Fingerprint(Guid orderId, SaveCalculationCommand command)
    {
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["orderId"] = orderId.ToString("D"),
            ["expectedSequence"] = command.ExpectedSequence.ToString(CultureInfo.InvariantCulture),
            ["expectedOrderVersion"] = command.ExpectedOrderVersion.ToString(CultureInfo.InvariantCulture),
            ["templateVersionId"] = command.TemplateVersionId.ToString("D"),
        };
        foreach (var input in command.Inputs)
        {
            fields["input:" + (input.FieldId ?? "")] = input.Value;
        }

        foreach (var selection in command.Selections)
        {
            fields["selection:" + (selection.FieldId ?? "")] =
                (selection.SourceKind ?? "")
                + "\u001f"
                + selection.VersionId.ToString("D")
                + "\u001f"
                + (selection.QuantityUnitConfirmed ? "1" : "0")
                + "\u001f"
                + (selection.CostBasisConfirmed ? "1" : "0");
        }

        return RequestFingerprint.Of(fields);
    }

    public static IdempotencyScope Scope(Guid actorUserId, Guid orderId, Guid idempotencyKey, SaveCalculationCommand command) =>
        new(actorUserId, CalculationResultRules.SaveCommand, idempotencyKey, Fingerprint(orderId, command), IdempotencyRecord.Financial);
}

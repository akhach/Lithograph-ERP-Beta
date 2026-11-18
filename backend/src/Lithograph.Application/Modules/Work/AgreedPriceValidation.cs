using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Modules.Work;

public static class AgreedPriceValidation
{
    public static AgreedPriceCommand Normalize(
        int expectedSequence,
        int expectedOrderVersion,
        decimal amount,
        string? currency,
        string? taxTreatment,
        string? reason)
    {
        if (expectedSequence < 0)
        {
            throw RequestException.Validation("expectedSequence", "Reload this order before approving a price.");
        }

        if (expectedOrderVersion < 1)
        {
            throw RequestException.Validation("expectedOrderVersion", "Reload this order before approving a price.");
        }

        if (!AgreedPriceRules.IsWholeAmount(amount))
        {
            throw RequestException.Validation("amount", "Enter a whole AMD amount from 1 to 999,999,999,999.");
        }

        if (!string.Equals(currency, AgreedPriceRules.Amd, StringComparison.Ordinal))
        {
            throw RequestException.Validation("currency", "Agreed prices are in AMD.");
        }

        if (!AgreedPriceRules.IsTaxTreatment(taxTreatment))
        {
            throw RequestException.Validation("taxTreatment", "Choose a tax treatment.");
        }

        var cleaned = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (cleaned is not null && !WorkText.IsWithin(cleaned, WorkText.ReasonMax))
        {
            throw RequestException.Validation("reason", "Enter a reason.");
        }

        if (expectedSequence > 0 && cleaned is null)
        {
            throw RequestException.Validation("reason", "Enter a reason for this price change.");
        }

        return new AgreedPriceCommand(
            expectedSequence,
            expectedOrderVersion,
            amount,
            AgreedPriceRules.Amd,
            taxTreatment!,
            cleaned,
            reason);
    }

    public static string Fingerprint(Guid orderId, AgreedPriceCommand command, string? creditConfirmation) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["orderId"] = orderId.ToString("D"),
            ["expectedSequence"] = command.ExpectedSequence.ToString(CultureInfo.InvariantCulture),
            ["expectedOrderVersion"] = command.ExpectedOrderVersion.ToString(CultureInfo.InvariantCulture),
            ["amount"] = command.Amount.ToString("0", CultureInfo.InvariantCulture),
            ["currency"] = command.Currency,
            ["taxTreatment"] = command.TaxTreatment,
            ["reason"] = command.RawReason,
            ["creditConfirmation"] = creditConfirmation,
        });

    // Approvals stored before the confirmation field was added hash this same request without that field.
    // A null confirmation still matches those rows. A supplied confirmation is a different request.
    public static string LegacyFingerprint(Guid orderId, AgreedPriceCommand command) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["orderId"] = orderId.ToString("D"),
            ["expectedSequence"] = command.ExpectedSequence.ToString(CultureInfo.InvariantCulture),
            ["expectedOrderVersion"] = command.ExpectedOrderVersion.ToString(CultureInfo.InvariantCulture),
            ["amount"] = command.Amount.ToString("0", CultureInfo.InvariantCulture),
            ["currency"] = command.Currency,
            ["taxTreatment"] = command.TaxTreatment,
            ["reason"] = command.RawReason,
        });

    public static IdempotencyScope Scope(Guid actorUserId, Guid orderId, Guid idempotencyKey, AgreedPriceCommand command, string? creditConfirmation) =>
        new(
            actorUserId,
            WorkCommands.AgreeOrderPrice,
            idempotencyKey,
            Fingerprint(orderId, command, creditConfirmation),
            IdempotencyRecord.Financial,
            creditConfirmation is null ? LegacyFingerprint(orderId, command) : null);

    public static AgreedPriceCommand NormalizeCalculation(
        int expectedSequence,
        int expectedOrderVersion,
        Guid calculationResultId,
        string? outputFieldId,
        string? taxTreatment,
        string? reason)
    {
        if (expectedSequence < 0)
        {
            throw RequestException.Validation("expectedSequence", "Reload this order before approving a price.");
        }

        if (expectedOrderVersion < 1)
        {
            throw RequestException.Validation("expectedOrderVersion", "Reload this order before approving a price.");
        }

        if (calculationResultId == Guid.Empty)
        {
            throw RequestException.Validation("calculationResultId", "Choose a saved calculation.");
        }

        if (string.IsNullOrWhiteSpace(outputFieldId) || outputFieldId.Trim() != outputFieldId || outputFieldId.Length > 64)
        {
            throw RequestException.Validation("outputFieldId", "Choose a released selling price.");
        }

        if (!AgreedPriceRules.IsTaxTreatment(taxTreatment))
        {
            throw RequestException.Validation("taxTreatment", "Choose a tax treatment.");
        }

        var cleaned = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (cleaned is not null && !WorkText.IsWithin(cleaned, WorkText.ReasonMax))
        {
            throw RequestException.Validation("reason", "Enter a reason.");
        }

        if (expectedSequence > 0 && cleaned is null)
        {
            throw RequestException.Validation("reason", "Enter a reason for this price change.");
        }

        return new AgreedPriceCommand(
            expectedSequence,
            expectedOrderVersion,
            0m,
            AgreedPriceRules.Amd,
            taxTreatment!,
            cleaned,
            reason);
    }

    public static string CalculationFingerprint(Guid orderId, Guid calculationResultId, string outputFieldId, AgreedPriceCommand command, string? creditConfirmation) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["source"] = AgreedPriceRules.Calculation,
            ["orderId"] = orderId.ToString("D"),
            ["expectedSequence"] = command.ExpectedSequence.ToString(CultureInfo.InvariantCulture),
            ["expectedOrderVersion"] = command.ExpectedOrderVersion.ToString(CultureInfo.InvariantCulture),
            ["calculationResultId"] = calculationResultId.ToString("D"),
            ["outputFieldId"] = outputFieldId,
            ["taxTreatment"] = command.TaxTreatment,
            ["reason"] = command.RawReason,
            ["creditConfirmation"] = creditConfirmation,
        });

    public static string LegacyCalculationFingerprint(Guid orderId, Guid calculationResultId, string outputFieldId, AgreedPriceCommand command) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["source"] = AgreedPriceRules.Calculation,
            ["orderId"] = orderId.ToString("D"),
            ["expectedSequence"] = command.ExpectedSequence.ToString(CultureInfo.InvariantCulture),
            ["expectedOrderVersion"] = command.ExpectedOrderVersion.ToString(CultureInfo.InvariantCulture),
            ["calculationResultId"] = calculationResultId.ToString("D"),
            ["outputFieldId"] = outputFieldId,
            ["taxTreatment"] = command.TaxTreatment,
            ["reason"] = command.RawReason,
        });

    public static IdempotencyScope CalculationScope(
        Guid actorUserId,
        Guid orderId,
        Guid idempotencyKey,
        Guid calculationResultId,
        string outputFieldId,
        AgreedPriceCommand command,
        string? creditConfirmation) =>
        new(
            actorUserId,
            WorkCommands.AgreeOrderPrice,
            idempotencyKey,
            CalculationFingerprint(orderId, calculationResultId, outputFieldId, command, creditConfirmation),
            IdempotencyRecord.Financial,
            creditConfirmation is null
                ? LegacyCalculationFingerprint(orderId, calculationResultId, outputFieldId, command)
                : null);

    public static AgreedPriceCommand NormalizeProject(
        int expectedSequence,
        int expectedProjectVersion,
        decimal amount,
        string? currency,
        string? taxTreatment,
        string? reason)
    {
        if (expectedSequence < 0)
        {
            throw RequestException.Validation("expectedSequence", "Reload this project before approving a price.");
        }

        if (expectedProjectVersion < 1)
        {
            throw RequestException.Validation("expectedProjectVersion", "Reload this project before approving a price.");
        }

        return Normalize(expectedSequence, expectedProjectVersion, amount, currency, taxTreatment, reason);
    }

    public static string ProjectFingerprint(Guid projectId, AgreedPriceCommand command, string? creditConfirmation) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["projectId"] = projectId.ToString("D"),
            ["expectedSequence"] = command.ExpectedSequence.ToString(CultureInfo.InvariantCulture),
            ["expectedProjectVersion"] = command.ExpectedOrderVersion.ToString(CultureInfo.InvariantCulture),
            ["amount"] = command.Amount.ToString("0", CultureInfo.InvariantCulture),
            ["currency"] = command.Currency,
            ["taxTreatment"] = command.TaxTreatment,
            ["reason"] = command.RawReason,
            ["creditConfirmation"] = creditConfirmation,
        });

    public static string LegacyProjectFingerprint(Guid projectId, AgreedPriceCommand command) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["projectId"] = projectId.ToString("D"),
            ["expectedSequence"] = command.ExpectedSequence.ToString(CultureInfo.InvariantCulture),
            ["expectedProjectVersion"] = command.ExpectedOrderVersion.ToString(CultureInfo.InvariantCulture),
            ["amount"] = command.Amount.ToString("0", CultureInfo.InvariantCulture),
            ["currency"] = command.Currency,
            ["taxTreatment"] = command.TaxTreatment,
            ["reason"] = command.RawReason,
        });

    public static IdempotencyScope ProjectScope(Guid actorUserId, Guid projectId, Guid idempotencyKey, AgreedPriceCommand command, string? creditConfirmation) =>
        new(
            actorUserId,
            WorkCommands.AgreeProjectPrice,
            idempotencyKey,
            ProjectFingerprint(projectId, command, creditConfirmation),
            IdempotencyRecord.Financial,
            creditConfirmation is null ? LegacyProjectFingerprint(projectId, command) : null);
}

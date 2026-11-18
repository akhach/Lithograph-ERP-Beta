using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.Application.Modules.Purchasing;

public static class PurchaseValidation
{
    public static bool CanRead(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ViewActualCostCode)
        || actor.Permissions.Contains(PermissionCatalog.RecordPurchasesCode);

    public static bool CanRecord(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.RecordPurchasesCode);

    public static bool CanAllocate(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.AllocatePurchaseCostsCode);

    public static bool CanViewWork(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ViewWorkCode);

    public static decimal RequirePositiveWhole(string? text, string field) =>
        ParseWhole(text, field, false, PurchaseRules.WholeAmountMessage);

    public static PurchaseDraft Normalize(PurchaseInput input)
    {
        if (input.SupplierId == Guid.Empty)
        {
            throw RequestException.Validation("supplierId", "Choose a supplier.");
        }

        var purchasedOn = PurchasingValidation.RequireDate(input.PurchasedOn, "purchasedOn", "Enter the purchase date.");
        var taxState = CleanTaxState(input.TaxState);
        if (input.Lines is null || input.Lines.Count == 0)
        {
            throw RequestException.Validation("lines", "Add at least one purchase line.");
        }

        if (input.Lines.Count > PurchaseRules.MaximumLines)
        {
            throw RequestException.Validation("lines", $"A purchase can have at most {PurchaseRules.MaximumLines} lines.");
        }

        var lines = new PurchaseLineDraft[input.Lines.Count];
        decimal supplierTotal = 0;
        for (var index = 0; index < input.Lines.Count; index++)
        {
            lines[index] = NormalizeLine(input.Lines[index], index);
            supplierTotal += lines[index].LineTotal;
            if (supplierTotal > PurchaseRules.MaximumWhole)
            {
                throw RequestException.Validation("lines", "The supplier total is above 999,999,999,999.");
            }
        }

        var recoverable = CleanRecoverable(taxState, input.RecoverableAmount, supplierTotal);
        var actualCost = taxState == PurchaseRules.Confirmed ? supplierTotal - recoverable!.Value : supplierTotal;
        return new PurchaseDraft(input.SupplierId, purchasedOn, taxState, recoverable, supplierTotal, actualCost, lines);
    }

    public static bool PaymentRequested(PurchasePaymentInput? payment) =>
        payment is not null
        && ((payment.AccountId is Guid accountId && accountId != Guid.Empty)
            || !string.IsNullOrWhiteSpace(payment.Amount)
            || !string.IsNullOrWhiteSpace(payment.BusinessOn));

    public static PurchasePaymentDraft NormalizePayment(PurchasePaymentInput payment, DateOnly today)
    {
        var funding = SupplierPaymentValidation.RequireFunding(payment.AccountId, payment.Amount, payment.BusinessOn, today);
        return new PurchasePaymentDraft(funding.AccountId, funding.Amount, PurchaseRules.Currency, funding.BusinessOn);
    }

    public static string Fingerprint(PurchaseDraft draft, PurchasePaymentDraft? payment = null)
    {
        var fields = new Dictionary<string, string?>
        {
            ["supplierId"] = draft.SupplierId.ToString("D"),
            ["purchasedOn"] = draft.PurchasedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["taxState"] = draft.TaxState,
            ["recoverableAmount"] = draft.RecoverableAmount is decimal recoverable ? FormatWhole(recoverable) : null,
            ["supplierTotal"] = FormatWhole(draft.SupplierTotal),
            ["actualCost"] = FormatWhole(draft.ActualCost),
            ["lineCount"] = draft.Lines.Count.ToString(CultureInfo.InvariantCulture),
        };
        for (var index = 0; index < draft.Lines.Count; index++)
        {
            var line = draft.Lines[index];
            fields[$"line.{index}.specifications"] = line.Specifications;
            fields[$"line.{index}.quantityUnit"] = line.QuantityUnit;
            fields[$"line.{index}.priceBasis"] = line.PriceBasis;
            fields[$"line.{index}.quantity"] = PurchasingValidation.FormatAmount(line.Quantity);
            fields[$"line.{index}.unitPrice"] = PurchasingValidation.FormatAmount(line.UnitPrice);
            fields[$"line.{index}.referenceAmount"] = line.ReferenceAmount;
            fields[$"line.{index}.lineTotal"] = FormatWhole(line.LineTotal);
            fields[$"line.{index}.confirmDiscrepancy"] = line.DiscrepancyConfirmed ? "true" : "false";
            fields[$"line.{index}.reason"] = line.DiscrepancyReason;
        }

        if (payment is not null)
        {
            fields["payment.accountId"] = payment.AccountId.ToString("D");
            fields["payment.amount"] = FormatWhole(payment.Amount);
            fields["payment.businessOn"] = payment.BusinessOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            fields["payment.currency"] = payment.Currency;
        }

        return RequestFingerprint.Of(fields);
    }

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, PurchaseDraft draft, PurchasePaymentDraft? payment = null) =>
        new(actorUserId, PurchaseRules.RecordCommand, idempotencyKey, Fingerprint(draft, payment), IdempotencyRecord.Financial);

    public static PurchaseCorrectionDraft NormalizeCorrection(Guid purchaseId, PurchaseCorrectionInput input)
    {
        if (purchaseId == Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", "Choose a purchase.");
        }

        if (input.ExpectedSequence < 0)
        {
            throw RequestException.Validation("expectedSequence", "The purchase changed. Reload it and try again.");
        }

        var supplierTotal = ParseWhole(input.SupplierTotal, "supplierTotal", allowZero: false, PurchaseRules.WholeAmountMessage);
        var taxState = CleanTaxState(input.TaxState);
        var recoverable = CleanRecoverable(taxState, input.RecoverableAmount, supplierTotal);
        var actualCost = taxState == PurchaseRules.Confirmed ? supplierTotal - recoverable!.Value : supplierTotal;
        return new PurchaseCorrectionDraft(
            purchaseId,
            supplierTotal,
            taxState,
            recoverable,
            actualCost,
            CleanCorrectionReason(input.Reason),
            input.ExpectedSequence);
    }

    public static string CorrectionFingerprint(PurchaseCorrectionDraft draft)
    {
        var fields = new Dictionary<string, string?>
        {
            ["purchaseId"] = draft.PurchaseId.ToString("D"),
            ["supplierTotal"] = FormatWhole(draft.SupplierTotal),
            ["taxState"] = draft.TaxState,
            ["recoverableAmount"] = draft.RecoverableAmount is decimal recoverable ? FormatWhole(recoverable) : null,
            ["actualCost"] = FormatWhole(draft.ActualCost),
            ["reason"] = draft.Reason,
            ["expectedSequence"] = draft.ExpectedSequence.ToString(CultureInfo.InvariantCulture),
        };
        return RequestFingerprint.Of(fields);
    }

    public static IdempotencyScope CorrectionScope(Guid actorUserId, Guid idempotencyKey, PurchaseCorrectionDraft draft) =>
        new(actorUserId, PurchaseRules.CorrectCommand, idempotencyKey, CorrectionFingerprint(draft), IdempotencyRecord.Financial);

    public static string FormatWhole(decimal amount)
    {
        if (amount != decimal.Truncate(amount))
        {
            throw new InvalidOperationException("A whole AMD amount has a fraction.");
        }

        return decimal.Truncate(amount).ToString(CultureInfo.InvariantCulture);
    }

    public static ExactDecimal ReferenceProduct(decimal quantity, decimal unitPrice) =>
        ExactDecimal.Multiply(ExactDecimal.FromDecimal(quantity), ExactDecimal.FromDecimal(unitPrice));

    public static string ReferenceAmount(decimal quantity, decimal unitPrice) =>
        ReferenceProduct(quantity, unitPrice).ToCanonicalString();

    private static PurchaseLineDraft NormalizeLine(PurchaseLineInput input, int index)
    {
        var prefix = $"lines[{index}]";
        var quantityUnit = PurchasingValidation.CleanBasis(input.QuantityUnit, $"{prefix}.quantityUnit", "quantity unit");
        var priceBasis = PurchasingValidation.CleanBasis(input.PriceBasis, $"{prefix}.priceBasis", "price basis");
        var quantity = ParseBounded(input.Quantity, $"{prefix}.quantity", PurchasingRules.IsQuantity, PurchasingRules.QuantityMessage);
        var unitPrice = ParseBounded(input.UnitPrice, $"{prefix}.unitPrice", PurchasingRules.IsAmount, PurchasingRules.AmountMessage);
        var lineTotal = ParseWhole(input.LineTotal, $"{prefix}.lineTotal", allowZero: false, PurchaseRules.WholeAmountMessage);
        var product = ReferenceProduct(quantity, unitPrice);
        var reference = product.ToCanonicalString();
        var differs = !product.Equals(ExactDecimal.FromDecimal(lineTotal));
        if (differs && !input.ConfirmDiscrepancy)
        {
            throw RequestException.Validation($"{prefix}.lineTotal", PurchaseRules.DiscrepancyMessage);
        }

        if (!differs && input.ConfirmDiscrepancy)
        {
            throw RequestException.Validation($"{prefix}.lineTotal", "The line total matches the reference amount. Confirmation is not used.");
        }

        var reason = CleanReason(input.DiscrepancyReason, differs, $"{prefix}.discrepancyReason");
        var specifications = PurchasingValidation.CleanOptional(input.Specifications, $"{prefix}.specifications");
        return new PurchaseLineDraft(specifications, quantityUnit, priceBasis, quantity, unitPrice, reference, lineTotal, differs, reason);
    }

    private static string CleanTaxState(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed is not (PurchaseRules.Unconfirmed or PurchaseRules.Confirmed))
        {
            throw RequestException.Validation("taxState", "Choose whether recoverable tax is confirmed.");
        }

        return trimmed;
    }

    private static decimal? CleanRecoverable(string taxState, string? text, decimal supplierTotal)
    {
        var blank = string.IsNullOrWhiteSpace(text);
        if (taxState == PurchaseRules.Unconfirmed)
        {
            if (!blank)
            {
                throw RequestException.Validation("recoverableAmount", "Leave recoverable tax empty until it is confirmed. Confirmed zero is a separate choice.");
            }

            return null;
        }

        if (blank)
        {
            throw RequestException.Validation("recoverableAmount", "Enter the recoverable amount, including zero when none of the tax is recoverable.");
        }

        var amount = ParseWhole(text, "recoverableAmount", allowZero: true, PurchaseRules.RecoverableAmountMessage);
        if (amount > supplierTotal)
        {
            throw RequestException.Validation("recoverableAmount", PurchaseRules.AboveSupplierTotalMessage);
        }

        return amount;
    }

    private static decimal ParseBounded(string? text, string field, Func<decimal, bool> allowed, string message)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (!IsCanonicalDecimal(trimmed)
            || !decimal.TryParse(trimmed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || !allowed(amount))
        {
            throw RequestException.Validation(field, message);
        }

        return amount;
    }

    private static decimal ParseWhole(string? text, string field, bool allowZero, string message)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (!IsCanonicalWhole(trimmed)
            || !decimal.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            || !PurchaseRules.IsWhole(amount, allowZero))
        {
            throw RequestException.Validation(field, message);
        }

        return amount;
    }

    private static string CleanCorrectionReason(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw RequestException.Validation("reason", "Enter the reason for this correction.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > PurchaseRules.ReasonMax || trimmed.Any(char.IsControl))
        {
            throw RequestException.Validation("reason", $"Enter a reason up to {PurchaseRules.ReasonMax} characters.");
        }

        return trimmed;
    }

    private static string? CleanReason(string? value, bool required, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            if (required)
            {
                throw RequestException.Validation(field, "Enter the reason for the difference.");
            }

            return null;
        }

        var trimmed = value.Trim();
        if (!required)
        {
            throw RequestException.Validation(field, "A reason is used only when the supplier line total differs from the reference amount.");
        }

        if (trimmed.Length > PurchaseRules.ReasonMax || trimmed.Any(char.IsControl))
        {
            throw RequestException.Validation(field, $"Enter a reason up to {PurchaseRules.ReasonMax} characters.");
        }

        return trimmed;
    }

    private static bool IsCanonicalDecimal(string text) =>
        text.Length > 0
        && text.Length <= 40
        && System.Text.RegularExpressions.Regex.IsMatch(text, @"^(?:0|[1-9]\d*)(?:\.\d+)?$");

    private static bool IsCanonicalWhole(string text) =>
        System.Text.RegularExpressions.Regex.IsMatch(text, @"^(?:0|[1-9]\d{0,11})$");
}

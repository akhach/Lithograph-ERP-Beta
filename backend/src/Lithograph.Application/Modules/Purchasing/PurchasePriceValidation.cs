using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.Application.Modules.Purchasing;

public static class PurchasePriceValidation
{
    public static bool CanManage(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ManageSupplierPricesCode);

    public static bool CanReadPrice(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ViewSupplierPricesCode)
        || actor.Permissions.Contains(PermissionCatalog.ManageSupplierPricesCode);

    public static void RequireSave(Caller actor)
    {
        if (!CanManage(actor) || !PurchaseValidation.CanRead(actor))
        {
            throw new RequestException(ErrorCodes.Forbidden, PurchasePriceRules.PermissionMessage, 403);
        }
    }

    public static void RequireRead(Caller actor)
    {
        if (!CanReadPrice(actor))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to do that.", 403);
        }
    }

    public static PurchasePriceDraft Normalize(PurchasePriceInput input)
    {
        if (input.PurchaseId == Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", "Choose a purchase.");
        }

        if (input.PurchaseLineId == Guid.Empty)
        {
            throw RequestException.Validation("purchaseLineId", "Choose a purchase line.");
        }

        if (input.ExpectedVersion < 0)
        {
            throw RequestException.Validation("expectedVersion", "This supplier price changed. Reload it and try again.");
        }

        var from = PurchasingValidation.ParseQuantity(input.QuantityFrom, "quantityFrom");
        var to = PurchasingValidation.ParseQuantity(input.QuantityTo, "quantityTo");
        PurchasingValidation.RequireRange(from, to);
        return new PurchasePriceDraft(
            input.PurchaseId,
            input.PurchaseLineId,
            input.ExpectedVersion,
            PurchasingValidation.ParseAmount(input.Amount),
            PurchasingValidation.CleanCurrency(input.Currency),
            PurchasingValidation.CleanBasis(input.PriceBasis),
            PurchasingValidation.CleanBasis(input.QuantityUnit, "quantityUnit", "quantity unit"),
            PurchasingValidation.ParseQuantity(input.QuotedBatchQuantity, "quotedBatchQuantity"),
            from,
            to,
            PurchasingValidation.CleanTax(input.TaxTreatment));
    }

    public static string Fingerprint(PurchasePriceDraft draft)
    {
        var fields = new Dictionary<string, string?>
        {
            ["purchaseId"] = draft.PurchaseId.ToString("D"),
            ["purchaseLineId"] = draft.PurchaseLineId.ToString("D"),
            ["expectedVersion"] = draft.ExpectedVersion.ToString(CultureInfo.InvariantCulture),
            ["amount"] = PurchasingValidation.FormatAmount(draft.Amount),
            ["currency"] = draft.Currency,
            ["priceBasis"] = draft.PriceBasis,
            ["quantityUnit"] = draft.QuantityUnit,
            ["quotedBatchQuantity"] = PurchasingValidation.FormatQuantity(draft.QuotedBatchQuantity),
            ["quantityFrom"] = PurchasingValidation.FormatQuantity(draft.QuantityFrom),
            ["quantityTo"] = PurchasingValidation.FormatQuantity(draft.QuantityTo),
            ["taxTreatment"] = draft.TaxTreatment,
        };
        return RequestFingerprint.Of(fields);
    }

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, PurchasePriceDraft draft) =>
        new(actorUserId, PurchasePriceRules.SaveCommand, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);
}

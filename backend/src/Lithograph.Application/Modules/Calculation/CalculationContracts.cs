using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Calculation;

public sealed record TemplateElementWrite(
    string? FieldId,
    string? Key,
    string? Label,
    string? Role,
    string? Kind,
    string? Unit,
    string? Formula,
    int? InputDecimalPlaces,
    string? ConstantValue,
    string? DefaultValue,
    string? PinnedValue,
    string? SensitivityClass,
    string? RoundingMode,
    int? RoundingDigits,
    bool ForCustomerPrice,
    Guid? CatalogFieldId,
    Guid? CatalogVersionId,
    bool BindingReviewed,
    string? RateSourceKind,
    string? RateBasis,
    string? ParentFieldId,
    string? ParentKey,
    int SortOrder,
    string? LocalId = null,
    bool ForEstimatedTotal = false);

public sealed record TemplateDraftWrite(string? Name, int? Token, TemplateElementWrite[]? Elements);

public sealed record TemplateSummaryResponse(
    Guid Id,
    string Name,
    int? DraftToken,
    Guid? DraftVersionId,
    Guid? PublishedVersionId);

public sealed record TemplateElementResponse(
    string FieldId,
    string? Key,
    string Label,
    string Role,
    string? Kind,
    string? Unit,
    string? Formula,
    int? InputDecimalPlaces,
    string? ConstantValue,
    string? DefaultValue,
    string? PinnedValue,
    bool ValueRestricted,
    string? SensitivityClass,
    string? RoundingMode,
    int? RoundingDigits,
    bool ForCustomerPrice,
    bool ForEstimatedTotal,
    Guid? CatalogFieldId,
    Guid? CatalogVersionId,
    bool BindingReviewed,
    bool BindingNeedsReview,
    string? RateSourceKind,
    string? RateBasis,
    string? ParentFieldId,
    int SortOrder,
    bool ReleaseCurrent,
    bool ReleaseRequired);

public sealed record TemplateVersionSummary(Guid Id, int Sequence, string Status);

public sealed record TemplateDetailResponse(
    Guid Id,
    string Name,
    Guid VersionId,
    int Sequence,
    string Status,
    int? Token,
    string EngineVersion,
    TemplateElementResponse[] Elements,
    TemplateVersionSummary[] Versions);

public sealed record TemplateTestInput(string? FieldId, string? Value);

public sealed record TemplateTestWrite(int? Token, TemplateTestInput[]? Inputs);

public sealed record TemplateTestFieldResponse(
    string FieldId,
    string? Key,
    string Label,
    string Role,
    string State,
    string? Value,
    string? Unit,
    string? Code,
    string? Message);

public sealed record TemplateTestResponse(
    bool TestCalculation,
    Guid VersionId,
    int Token,
    string EngineVersion,
    TemplateTestFieldResponse[] Fields);

public sealed record UnitCodeResponse(Guid Id, string Code, string Label, bool Retired, int Version);

public sealed record UnitCodeWrite(string? Code, string? Label);

public sealed record UnitLabelWrite(string? Label, int? Version);

public interface ICalculationAdministration
{
    Task<TemplateSummaryResponse[]> ListTemplatesAsync(Caller actor, CancellationToken cancellationToken = default);

    Task<TemplateDetailResponse> GetTemplateAsync(Caller actor, Guid templateId, Guid? versionId, CancellationToken cancellationToken = default);

    Task<TemplateDetailResponse> CreateTemplateAsync(Caller actor, TemplateDraftWrite request, CancellationToken cancellationToken = default);

    Task<TemplateDetailResponse> SaveDraftAsync(Caller actor, Guid templateId, TemplateDraftWrite request, CancellationToken cancellationToken = default);

    Task<TemplateDetailResponse> PublishAsync(Caller actor, Guid templateId, int token, CancellationToken cancellationToken = default);

    Task<TemplateDetailResponse> ReviseAsync(Caller actor, Guid templateId, CancellationToken cancellationToken = default);

    Task<TemplateDetailResponse> AuthorizeReleaseAsync(Caller actor, Guid templateId, int token, string? fieldId, CancellationToken cancellationToken = default);

    Task CheckDraftAsync(Caller actor, Guid templateId, TemplateDraftWrite request, CancellationToken cancellationToken = default);

    Task<TemplateTestResponse> TestDraftAsync(Caller actor, Guid templateId, TemplateTestWrite request, CancellationToken cancellationToken = default);

    Task<UnitCodeResponse[]> ListUnitsAsync(Caller actor, CancellationToken cancellationToken = default);

    Task<UnitCodeResponse> CreateUnitAsync(Caller actor, UnitCodeWrite request, CancellationToken cancellationToken = default);

    Task<UnitCodeResponse> RenameUnitAsync(Caller actor, Guid unitId, UnitLabelWrite request, CancellationToken cancellationToken = default);

    Task<UnitCodeResponse> RetireUnitAsync(Caller actor, Guid unitId, int version, CancellationToken cancellationToken = default);

    Task<bool> TemplateExistsAsync(Guid templateId, CancellationToken cancellationToken = default);

    Task<bool> CatalogVersionIsPinnedAsync(Guid versionId, CancellationToken cancellationToken = default);

    Task<bool> CatalogFieldIsPinnedAsync(Guid fieldId, CancellationToken cancellationToken = default);
}

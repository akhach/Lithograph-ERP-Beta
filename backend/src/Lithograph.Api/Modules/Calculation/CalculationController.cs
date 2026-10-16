using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Calculation;

[ApiController]
[Route("api/calculation")]
public sealed class CalculationController(ICalculationAdministration calculation, ICallerAccess callers) : ControllerBase
{
    [HttpGet("templates")]
    [Authorize(Policy = CalculationPolicies.ReadTemplates)]
    public async Task<TemplateSummaryResponse[]> ListTemplates(CancellationToken cancellationToken) =>
        await calculation.ListTemplatesAsync(await RequireCallerAsync(cancellationToken), cancellationToken);

    [HttpGet("templates/{templateId:guid}")]
    [Authorize(Policy = CalculationPolicies.ReadTemplates)]
    public async Task<TemplateDetailResponse> GetTemplate(Guid templateId, CancellationToken cancellationToken) =>
        await calculation.GetTemplateAsync(await RequireCallerAsync(cancellationToken), templateId, null, cancellationToken);

    [HttpGet("templates/{templateId:guid}/versions/{versionId:guid}")]
    [Authorize(Policy = CalculationPolicies.ReadTemplates)]
    public async Task<TemplateDetailResponse> GetVersion(Guid templateId, Guid versionId, CancellationToken cancellationToken) =>
        await calculation.GetTemplateAsync(await RequireCallerAsync(cancellationToken), templateId, versionId, cancellationToken);

    [HttpPost("templates")]
    [Authorize(Policy = PermissionCatalog.DesignTemplatesCode)]
    public async Task<TemplateDetailResponse> Create([FromBody] TemplateBody request, CancellationToken cancellationToken) =>
        await calculation.CreateTemplateAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), cancellationToken);

    [HttpPut("templates/{templateId:guid}/draft")]
    [Authorize(Policy = PermissionCatalog.DesignTemplatesCode)]
    public async Task<TemplateDetailResponse> SaveDraft(Guid templateId, [FromBody] TemplateBody request, CancellationToken cancellationToken) =>
        await calculation.SaveDraftAsync(await RequireCallerAsync(cancellationToken), templateId, request.ToWrite(), cancellationToken);

    [HttpPost("templates/{templateId:guid}/publish")]
    [Authorize(Policy = PermissionCatalog.PublishTemplatesCode)]
    public async Task<TemplateDetailResponse> Publish(Guid templateId, [FromBody] TokenBody request, CancellationToken cancellationToken) =>
        await calculation.PublishAsync(await RequireCallerAsync(cancellationToken), templateId, request.Token, cancellationToken);

    [HttpPost("templates/{templateId:guid}/revisions")]
    [Authorize(Policy = PermissionCatalog.DesignTemplatesCode)]
    public async Task<TemplateDetailResponse> Revise(Guid templateId, CancellationToken cancellationToken) =>
        await calculation.ReviseAsync(await RequireCallerAsync(cancellationToken), templateId, cancellationToken);

    [HttpPost("templates/{templateId:guid}/checks")]
    [Authorize(Policy = PermissionCatalog.DesignTemplatesCode)]
    public async Task<IActionResult> Check(Guid templateId, [FromBody] TemplateBody request, CancellationToken cancellationToken)
    {
        await calculation.CheckDraftAsync(await RequireCallerAsync(cancellationToken), templateId, request.ToWrite(), cancellationToken);
        return NoContent();
    }

    [HttpPost("templates/{templateId:guid}/test")]
    [Authorize(Policy = PermissionCatalog.DesignTemplatesCode)]
    public async Task<TemplateTestResponse> Test(Guid templateId, [FromBody] TestBody request, CancellationToken cancellationToken) =>
        await calculation.TestDraftAsync(
            await RequireCallerAsync(cancellationToken),
            templateId,
            new TemplateTestWrite(request.Token, request.Inputs?.Select(input => new TemplateTestInput(input.FieldId, input.Value)).ToArray()),
            cancellationToken);

    [HttpPost("templates/{templateId:guid}/releases")]
    public async Task<TemplateDetailResponse> Release(Guid templateId, [FromBody] ReleaseBody request, CancellationToken cancellationToken) =>
        await calculation.AuthorizeReleaseAsync(await RequireCallerAsync(cancellationToken), templateId, request.Token, request.FieldId, cancellationToken);

    [HttpGet("units")]
    public async Task<UnitCodeResponse[]> ListUnits(CancellationToken cancellationToken) =>
        await calculation.ListUnitsAsync(await RequireCallerAsync(cancellationToken), cancellationToken);

    [HttpPost("units")]
    public async Task<UnitCodeResponse> CreateUnit([FromBody] UnitBody request, CancellationToken cancellationToken) =>
        await calculation.CreateUnitAsync(await RequireCallerAsync(cancellationToken), new UnitCodeWrite(request.Code, request.Label), cancellationToken);

    [HttpPut("units/{unitId:guid}")]
    public async Task<UnitCodeResponse> RenameUnit(Guid unitId, [FromBody] UnitLabelBody request, CancellationToken cancellationToken) =>
        await calculation.RenameUnitAsync(await RequireCallerAsync(cancellationToken), unitId, new UnitLabelWrite(request.Label, request.Version), cancellationToken);

    [HttpPost("units/{unitId:guid}/retire")]
    public async Task<UnitCodeResponse> RetireUnit(Guid unitId, [FromBody] UnitVersionBody request, CancellationToken cancellationToken) =>
        await calculation.RetireUnitAsync(await RequireCallerAsync(cancellationToken), unitId, request.Version, cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class TemplateBody
    {
        public string? Name { get; set; }

        public int? Token { get; set; }

        public ElementBody[]? Elements { get; set; }

        public TemplateDraftWrite ToWrite() => new(Name, Token, Elements?.Select(element => element.ToWrite()).ToArray());
    }

    public sealed class ElementBody
    {
        public string? FieldId { get; set; }

        public string? Key { get; set; }

        public string? Label { get; set; }

        public string? Role { get; set; }

        public string? Kind { get; set; }

        public string? Unit { get; set; }

        public string? Formula { get; set; }

        public int? InputDecimalPlaces { get; set; }

        public string? ConstantValue { get; set; }

        public string? DefaultValue { get; set; }

        public string? PinnedValue { get; set; }

        public string? SensitivityClass { get; set; }

        public string? RoundingMode { get; set; }

        public int? RoundingDigits { get; set; }

        public bool ForCustomerPrice { get; set; }

        public bool ForEstimatedTotal { get; set; }

        public Guid? CatalogFieldId { get; set; }

        public Guid? CatalogVersionId { get; set; }

        public bool BindingReviewed { get; set; }

        public string? RateSourceKind { get; set; }

        public string? RateBasis { get; set; }

        public string? ParentFieldId { get; set; }

        public string? ParentKey { get; set; }

        public int SortOrder { get; set; }

        public string? LocalId { get; set; }

        public TemplateElementWrite ToWrite() => new(
            FieldId,
            Key,
            Label,
            Role,
            Kind,
            Unit,
            Formula,
            InputDecimalPlaces,
            ConstantValue,
            DefaultValue,
            PinnedValue,
            SensitivityClass,
            RoundingMode,
            RoundingDigits,
            ForCustomerPrice,
            CatalogFieldId,
            CatalogVersionId,
            BindingReviewed,
            RateSourceKind,
            RateBasis,
            ParentFieldId,
            ParentKey,
            SortOrder,
            LocalId,
            ForEstimatedTotal);
    }

    public sealed class TestBody
    {
        public int? Token { get; set; }

        public TestInputBody[]? Inputs { get; set; }
    }

    public sealed class TestInputBody
    {
        public string? FieldId { get; set; }

        public string? Value { get; set; }
    }

    public sealed class TokenBody
    {
        public int Token { get; set; }
    }

    public sealed class ReleaseBody
    {
        public int Token { get; set; }

        public string? FieldId { get; set; }
    }

    public sealed class UnitBody
    {
        public string? Code { get; set; }

        public string? Label { get; set; }
    }

    public sealed class UnitLabelBody
    {
        public string? Label { get; set; }

        public int? Version { get; set; }
    }

    public sealed class UnitVersionBody
    {
        public int Version { get; set; }
    }
}

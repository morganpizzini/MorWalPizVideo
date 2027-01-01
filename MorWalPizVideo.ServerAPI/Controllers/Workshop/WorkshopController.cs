using System.Security.Claims;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using MorWalPiz.Contracts.Contracts;
using MorWalPiz.Contracts.Contracts.Workshop;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Domain.Workshop;
using MorWalPizVideo.Models.Models.Workshop;
using MorWalPizVideo.MvcHelpers.Authentication;
using MorWalPizVideo.Server.Utils;

namespace MorWalPizVideo.ServerAPI.Controllers.Workshop;

[ApiController]
[EnableCors("public-account")]
[Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]
[Route("api/v1/workshop")]
public sealed class WorkshopController(
    WorkshopService service,
    IPublicAccountService accountService,
    IConfiguration configuration) : ControllerBase
{
    private const int CurrentCapabilityGuideVersion = 1;
    private const int CustomInventoryRepresentation = 2;
    private const string CustomSupplyTypesFeature = MyFeatureFlags.EnableWorkshopCustomSupplyTypes;

    [HttpPost("capability-guide/seen")]
    public async Task<ActionResult<WorkshopCapabilityGuideSeenResponse>> MarkCapabilityGuideSeen(
        WorkshopCapabilityGuideSeenRequest request,
        CancellationToken ct)
    {
        if (!HasCsrf()) return StatusCode(StatusCodes.Status403Forbidden);
        if (request.Version != CurrentCapabilityGuideVersion)
            return ValidationProblem($"Workshop capability guide version {request.Version} is not supported.");

        var version = await accountService.MarkWorkshopCapabilityGuideSeenAsync(AccountId(), request.Version, ct);
        return version is null
            ? Unauthorized()
            : Ok(new WorkshopCapabilityGuideSeenResponse { EffectiveVersion = version.Value });
    }

    [HttpGet("firearms")]
    public async Task<IActionResult> Firearms(CancellationToken ct) =>
        Ok(await service.GetFirearmsAsync(AccountId(), ct));

    [HttpGet("firearms/{firearmId}/detail")]
    public async Task<IActionResult> FirearmDetail(string firearmId, [FromQuery] int maintenancePage = 1,
        [FromQuery] int shootingPage = 1, [FromQuery] int installationPage = 1,
        [FromQuery] int pageSize = 15, CancellationToken ct = default)
    {
        var detail = await service.GetFirearmDetailAsync(AccountId(), firearmId, maintenancePage, shootingPage,
            installationPage, pageSize, ct);
        if (detail is null) return NotFound();
        var shooting = detail.Shooting;
        return Ok(new WorkshopFirearmDetailContract(
            detail.Firearm,
            detail.Components.Select(x => new WorkshopComponentConditionContract(x.Component, x.Definition, x.Installation)).ToArray(),
            new(detail.InstallationHistory.Select(x =>
                new WorkshopComponentConditionContract(x.Component, x.Definition, x.Installation)).ToArray(),
                installationPage, Math.Clamp(pageSize, 1, 100), detail.InstallationHistoryHasMore),
            new(detail.Maintenance, maintenancePage, Math.Clamp(pageSize, 1, 100), detail.MaintenanceHasMore),
            new(shooting.Select(x => new WorkshopShootingSessionContract(x.Session, x.Superseded)).ToArray(), shootingPage,
                Math.Clamp(pageSize, 1, 100), detail.ShootingHasMore),
            detail.RoundHistory.Select(x => new WorkshopRoundHistoryPointContract(x.EffectiveAt, x.Delta, x.CumulativeRounds, x.OperationId)).ToArray(),
            detail.ReplacementCandidates, detail.ProjectionState,
            detail.MalfunctionCount));
    }

    [HttpPost("firearms")]
    public async Task<IActionResult> CreateFirearm(CreateWorkshopFirearmRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            return Ok(await service.CreateFirearmAsync(AccountId(), new(request.Manufacturer, request.Model, request.Caliber,
                request.Category, request.Nickname, request.PurchaseDate, request.Notes, request.InitialRounds,
                request.IdempotencyKey), ct));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpPut("firearms/{firearmId}")]
    public async Task<IActionResult> UpdateFirearm(string firearmId, UpdateWorkshopFirearmRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            return Ok(await service.UpdateFirearmAsync(AccountId(), firearmId,
                new(request.Manufacturer, request.Model, request.Caliber, request.Category, request.Nickname,
                    request.PurchaseDate, request.Notes, request.Revision, request.IdempotencyKey ?? string.Empty), ct));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("firearms/{firearmId}/archive")]
    public async Task<IActionResult> ArchiveFirearm(string firearmId, ArchiveWorkshopFirearmRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            return Ok(await service.ArchiveFirearmAsync(AccountId(), firearmId,
                new(request.Revision, request.IdempotencyKey), ct));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpGet("components/definitions")]
    public async Task<IActionResult> Definitions(CancellationToken ct) =>
        Ok(await service.GetComponentDefinitionsAsync(AccountId(), ct));

    [HttpPost("components/definitions")]
    public async Task<IActionResult> CreateDefinition(CreateWorkshopComponentDefinitionRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            return Ok(await service.CreateComponentDefinitionAsync(AccountId(), new(request.Name, request.Manufacturer,
                request.Model, request.Description, request.DefaultServiceInterval, request.TrackingMode, request.Notes,
                request.CompatibilityTags, request.IdempotencyKey), ct));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpPut("components/definitions/{definitionId}")]
    public async Task<IActionResult> UpdateDefinition(string definitionId, UpdateWorkshopComponentDefinitionRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.UpdateComponentDefinitionAsync(AccountId(), definitionId,
            new(request.Name, request.Description, request.Notes, request.Revision, request.IdempotencyKey), ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("components/definitions/{definitionId}/archive")]
    public async Task<IActionResult> ArchiveDefinition(string definitionId, ArchiveWorkshopComponentDefinitionRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.ArchiveComponentDefinitionAsync(AccountId(), definitionId,
            new(request.Revision, request.IdempotencyKey), ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpDelete("components/definitions/{definitionId}")]
    public async Task<IActionResult> DeleteDefinition(string definitionId, DeleteWorkshopComponentDefinitionRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { await service.DeleteComponentDefinitionAsync(AccountId(), definitionId, request.Revision, ct); return NoContent(); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpGet("components")]
    public async Task<IActionResult> Components(CancellationToken ct) =>
        Ok(await service.GetComponentsAsync(AccountId(), ct));

    [HttpGet("inventory")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Inventory([FromQuery] int? representation = null, CancellationToken ct = default)
    {
        if (representation is not null and not CustomInventoryRepresentation)
            return BadRequest(new ProblemDetails { Title = "Unsupported inventory representation." });
        var inventory = await service.GetInventoryAsync(AccountId(), ct);
        var usesCustomRepresentation = representation == CustomInventoryRepresentation;
        if (!usesCustomRepresentation && inventory.Products.Any(x => x.Type == WorkshopSupplyType.Custom))
            return CustomInventoryRepresentationRequired();
        var customTypes = inventory.CustomSupplyTypes.ToDictionary(x => x.Id, StringComparer.Ordinal);
        return Ok(new WorkshopInventoryContract(
            inventory.Products.Select(product => ToInventoryProductContract(product, customTypes)).ToArray(),
            inventory.Lots.Select(ToInventoryLotContract).ToArray(),
            inventory.ComponentPurchases.Select(ToComponentPurchaseContract).ToArray(),
            inventory.Spending.Select(x => new WorkshopCurrencyTotalContract(x.Currency, x.Total)).ToArray(),
            inventory.PartialConsumptionCosts.Select(x => new WorkshopCurrencyTotalContract(x.Currency, x.Total)).ToArray(),
            inventory.MissingComponentPrices,
            SupportsPackageQuantities: true,
            SupportsProductManagement: true,
            SupportsUntrackedProductionSupplies: true,
            SupportsProductWeight: true,
            CustomSupplyTypes: usesCustomRepresentation
                ? inventory.CustomSupplyTypes.Select(ToCustomSupplyTypeContract).ToArray()
                : null,
            SupportsCustomSupplyTypes: true,
            CanCreateCustomSupplyTypes: IsCustomSupplyTypesEnabled()));
    }

    [HttpPost("inventory/product-types")]
    public async Task<IActionResult> CreateCustomSupplyType(
        CreateWorkshopCustomSupplyTypeRequest request, [FromQuery] int? representation, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        if (!IsCustomRepresentation(representation)) return CustomInventoryRepresentationRequired();
        if (!IsCustomSupplyTypesEnabled()) return NotFound();
        if (!Enum.TryParse<WorkshopCustomSupplyBehavior>(request.Behavior, true, out var behavior) ||
            !Enum.IsDefined(behavior) ||
            !string.Equals(Enum.GetName(behavior), request.Behavior, StringComparison.OrdinalIgnoreCase))
            return ValidationProblem("Product type behavior is not supported.");
        try
        {
            var customType = await service.CreateCustomSupplyTypeAsync(
                AccountId(), request.Name, behavior, request.IdempotencyKey, ct);
            return Ok(ToCustomSupplyTypeContract(customType));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("inventory/products")]
    public async Task<IActionResult> CreateSupplyProduct(
        CreateWorkshopSupplyProductRequest request, [FromQuery] int? representation, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        if (request.Type.Equals("custom", StringComparison.OrdinalIgnoreCase) &&
            (!IsCustomRepresentation(representation) || !IsCustomSupplyTypesEnabled()))
            return CustomInventoryRepresentationRequired();
        try
        {
            var product = await service.CreateSupplyProductAsync(AccountId(), request.Type, request.Brand,
                request.Name, request.IdempotencyKey, ct, request.BulletWeight, request.CustomTypeId);
            return Ok(await ToInventoryProductContractAsync(product, ct));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPut("inventory/products/{productId}")]
    public async Task<IActionResult> UpdateSupplyProduct(
        string productId, UpdateWorkshopSupplyProductRequest request,
        [FromQuery] int? representation, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        if (await IsLegacyCustomProductAsync(productId, representation, ct))
            return CustomInventoryRepresentationRequired();
        try
        {
            var product = await service.UpdateSupplyProductAsync(AccountId(), productId,
                request.Brand, request.Name, request.ExpectedRevision, request.IdempotencyKey, ct,
                request.BulletWeight, request.BulletWeightSpecified);
            return Ok(await ToInventoryProductContractAsync(product, ct));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("inventory/products/{productId}/archive")]
    public async Task<IActionResult> SetSupplyProductArchived(
        string productId, SetWorkshopSupplyProductArchivedRequest request,
        [FromQuery] int? representation, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        if (await IsLegacyCustomProductAsync(productId, representation, ct))
            return CustomInventoryRepresentationRequired();
        try
        {
            var product = await service.SetSupplyProductArchivedAsync(AccountId(), productId,
                request.Archived, request.ExpectedRevision, request.IdempotencyKey, ct);
            return Ok(await ToInventoryProductContractAsync(product, ct));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("inventory/products/{productId}/delete")]
    public async Task<IActionResult> DeleteSupplyProduct(
        string productId, DeleteWorkshopSupplyProductRequest request,
        [FromQuery] int? representation, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        if (await IsLegacyCustomProductAsync(productId, representation, ct))
            return CustomInventoryRepresentationRequired();
        try
        {
            await service.DeleteSupplyProductAsync(AccountId(), productId,
                request.ExpectedRevision, request.IdempotencyKey, ct);
            return NoContent();
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("inventory/purchases")]
    public async Task<IActionResult> PurchaseSupply(
        RecordWorkshopSupplyPurchaseRequest request, [FromQuery] int? representation, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        if (await IsLegacyCustomProductAsync(request.ProductId, representation, ct))
            return CustomInventoryRepresentationRequired();
        try
        {
            var result = await service.RecordSupplyPurchaseAsync(AccountId(), request.ProductId, request.PurchaseDate,
                request.Quantity, request.PackageCount, request.UnitsPerPackage,
                request.TotalPrice, request.Currency, request.IdempotencyKey, ct);
            return Ok(new
            {
                id = result.Purchase.Id,
                productId = result.Purchase.ProductId,
                purchaseDate = result.Purchase.PurchasedAt,
                quantity = result.Purchase.Quantity,
                packageCount = result.Purchase.PackageCount,
                unitsPerPackage = result.Purchase.UnitsPerPackage,
                totalPrice = result.Purchase.TotalPrice,
                currency = result.Purchase.Currency,
                lots = result.Lots.Select(ToInventoryLotContract).ToArray()
            });
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("inventory/adjustments")]
    public async Task<IActionResult> AdjustSupplyStock(
        AdjustWorkshopSupplyStockRequest request, [FromQuery] int? representation, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        if (await IsLegacyCustomLotMutationAsync(request.LotId, representation, ct))
            return CustomInventoryRepresentationRequired();
        try
        {
            var lot = await service.AdjustSupplyStockAsync(AccountId(), request.LotId, request.PhysicalCount,
                request.ExpectedRevision, request.Reason, request.IdempotencyKey, ct);
            return Ok(ToInventoryLotContract(lot));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("inventory/lots/{lotId}/status")]
    public async Task<IActionResult> SetSupplyLotStatus(
        string lotId, SetWorkshopSupplyLotStatusRequest request,
        [FromQuery] int? representation, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        if (await IsLegacyCustomLotMutationAsync(lotId, representation, ct))
            return CustomInventoryRepresentationRequired();
        try
        {
            var lot = await service.SetSupplyLotStatusAsync(AccountId(), lotId, request.IsEmpty,
                request.ExpectedRevision, request.IdempotencyKey, ct);
            return Ok(ToInventoryLotContract(lot));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("inventory/components/{componentId}/purchase")]
    public async Task<IActionResult> PurchaseComponent(
        string componentId, RecordWorkshopComponentPurchaseRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            var purchase = await service.RecordComponentPurchaseAsync(AccountId(), componentId,
                request.PurchaseDate, request.TotalPrice, request.Currency, request.IdempotencyKey, ct);
            return Ok(ToComponentPurchaseContract(purchase));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPut("inventory/components/{componentId}/purchase")]
    public async Task<IActionResult> CorrectComponentPurchase(
        string componentId, CorrectWorkshopComponentPurchaseRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            var purchase = await service.CorrectComponentPurchaseAsync(AccountId(), componentId,
                request.PurchaseDate, request.TotalPrice, request.Currency, request.ExpectedRevision,
                request.Reason, request.IdempotencyKey, ct);
            return Ok(ToComponentPurchaseContract(purchase));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpGet("components/installations")]
    public async Task<IActionResult> Installations(CancellationToken ct) =>
        Ok(await service.GetComponentInstallationsAsync(AccountId(), ct));

    [HttpPost("components/installations")]
    public async Task<IActionResult> Install(InstallWorkshopComponentRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.InstallComponentAsync(AccountId(), new(request.ComponentId, request.FirearmId,
            request.InstalledAt, request.InstallationNotes, request.IdempotencyKey), ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("components/installations/{installationId}/remove")]
    public async Task<IActionResult> Remove(string installationId, RemoveWorkshopComponentRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.RemoveComponentAsync(AccountId(), new(installationId, request.RemovedAt,
            request.RemovalNotes, request.Revision, request.IdempotencyKey), ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("maintenance")]
    public async Task<IActionResult> Maintenance(RecordWorkshopMaintenanceRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.RecordMaintenanceAsync(AccountId(), new(request.FirearmId, request.ComponentId,
            request.EventType, request.Date, request.RoundCountAtEvent, request.Description, request.Notes,
            request.IdempotencyKey), ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("components")]
    public async Task<IActionResult> CreateComponent(CreateWorkshopComponentRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.CreateComponentAsync(AccountId(), new(request.DefinitionId, request.IdentificationNote,
            request.Manufacturer, request.Model, request.ServiceInterval, request.TrackingMode, request.Notes,
            request.CompatibilityTags, request.InitialRounds, request.IdempotencyKey), ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpPost("components/install")]
    public async Task<IActionResult> CreateAndInstall(CreateAndInstallWorkshopComponentRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            var result = await service.CreateAndInstallComponentAsync(AccountId(), new(request.DefinitionId, request.FirearmId,
                request.IdentificationNote, request.Manufacturer, request.Model, request.ServiceInterval, request.TrackingMode,
                request.Notes, request.InstalledAt, request.InstallationNotes, request.IdempotencyKey, request.CompatibilityTags,
                request.InitialRounds), ct);
            return Ok(new CreateAndInstallWorkshopComponentResponse(result.Component, result.Installation));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPut("components/{componentId}")]
    public async Task<IActionResult> UpdateComponent(string componentId, UpdateWorkshopComponentRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.UpdateComponentAsync(AccountId(), componentId, new(request.IdentificationNote,
            request.Manufacturer, request.Model, request.ServiceInterval, request.TrackingMode ?? WorkshopTrackingMode.Counter,
            request.Notes, request.CompatibilityTags, request.Revision, request.IdempotencyKey, request.TotalRounds), ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("components/{componentId}/archive")]
    public async Task<IActionResult> ArchiveComponent(string componentId, ArchiveWorkshopComponentRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.ArchiveComponentAsync(AccountId(), componentId,
            new(request.Revision, request.IdempotencyKey), ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpDelete("components/{componentId}")]
    public async Task<IActionResult> DeleteComponent(string componentId, DeleteWorkshopComponentRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { await service.DeleteComponentAsync(AccountId(), componentId, request.Revision, ct); return NoContent(); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpGet("recipes")]
    public async Task<IActionResult> Recipes(CancellationToken ct) =>
        Ok(await service.GetRecipesAsync(AccountId(), ct));

    [HttpGet("recipes/{recipeId}")]
    public async Task<IActionResult> Recipe(string recipeId, CancellationToken ct) =>
        await service.GetActiveRecipeAsync(AccountId(), recipeId, ct) is { } recipe
            ? Ok(recipe)
            : NotFound();

    [HttpPost("recipes")]
    public async Task<IActionResult> CreateRecipe(WorkshopRecipeRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.CreateRecipeAsync(AccountId(), Snapshot(request), ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpPut("recipes/{recipeId}")]
    public async Task<IActionResult> UpdateRecipe(string recipeId, UpdateWorkshopRecipeRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            return Ok(await service.UpdateRecipeAsync(AccountId(), recipeId, request.Version, Snapshot(request),
                request.IdempotencyKey, ct));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("recipes/{recipeId}/archive")]
    public async Task<IActionResult> ArchiveRecipe(string recipeId, ArchiveWorkshopRecipeRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try { return Ok(await service.ArchiveRecipeAsync(AccountId(), recipeId, request.Version, request.IdempotencyKey, ct)); }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpGet("recipes/{recipeId}/journal")]
    public async Task<IActionResult> RecipeJournal(string recipeId, CancellationToken ct)
    {
        var entries = await service.GetRecipeJournalEntriesAsync(AccountId(), recipeId, ct);
        return entries is null
            ? NotFound()
            : Ok(entries.Select(ToContract).ToArray());
    }

    [HttpPost("recipes/{recipeId}/journal")]
    public async Task<IActionResult> CreateRecipeJournalEntry(
        string recipeId, CreateWorkshopRecipeJournalEntryRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            var entry = await service.CreateRecipeJournalEntryAsync(AccountId(), recipeId,
                new(request.EntryDate, request.TimeOfDay, request.Weather, request.Temperature,
                    request.TemperatureUnit, request.PowerFactor, request.Notes, request.IdempotencyKey), ct);
            return Ok(ToContract(entry));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpGet("ammunition/batches")]
    public async Task<IActionResult> Batches(CancellationToken ct) =>
        Ok(await service.GetBatchesAsync(AccountId(), ct));

    [HttpGet("ammunition/production")]
    public async Task<IActionResult> ProductionRecords(CancellationToken ct)
    {
        var records = await service.GetProductionRecordsAsync(AccountId(), ct);
        return Ok(records.Select(record => new WorkshopProductionRecordContract(
            record.Session,
            record.Corrections.Select(x => new WorkshopProductionCorrectionContract(
                x.Operation.Id, x.Operation.RecordedAt, x.Correction)).ToArray(),
            record.ProjectionPending)).ToArray());
    }

    [HttpPost("ammunition/production")]
    public async Task<IActionResult> Produce(RecordWorkshopProductionRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            var result = await service.RecordProductionWithSuppliesAsync(AccountId(), ToProductionCommand(request), ct);
            return Ok(ToProductionContract(result));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPut("ammunition/production/{sessionId}")]
    public async Task<IActionResult> UpdateProduction(
        string sessionId, UpdateWorkshopProductionRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            var result = await service.UpdateProductionAsync(AccountId(), sessionId,
                new(ToProductionCommand(request), request.ExpectedRevision), ct);
            return Ok(ToProductionContract(result));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("sessions/shooting")]
    public async Task<IActionResult> Shoot(RecordWorkshopShootingRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            var result = await service.RecordShootingAsync(AccountId(), new(request.FirearmId, request.Date, request.TotalRounds,
                request.Notes, request.AmmunitionRecords.Select(x => new ShootingRecipeConsumption(x.RecipeId, x.Quantity)).ToArray(),
                request.UntrackedAmmunition, request.UsageSegments.Select(x => new ShootingUsageSegment(x.ComponentId, x.InstallationId, x.Quantity)).ToArray(),
                request.IdempotencyKey), ct);
            return Ok(ToContract(result));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpGet("sessions/shooting")]
    public async Task<IActionResult> ShootingSessions(CancellationToken ct) =>
        Ok((await service.GetShootingSessionsAsync(AccountId(), ct))
            .Select(x => new WorkshopShootingSessionReadContract(x.Session, x.Superseded)));

    [HttpPost("sessions/shooting/correct")]
    public async Task<IActionResult> CorrectShooting(CorrectWorkshopOperationRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            var replacement = request.ReplacementShooting;
            var command = replacement is null ? null : ToShootingCommand(replacement, true);
            var result = await service.CorrectShootingAsync(AccountId(),
                new(request.OriginalOperationId, command, request.IdempotencyKey), ct);
            return Ok(ToContract(result));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("sessions/shooting/{sessionId}/archive")]
    public async Task<IActionResult> ArchiveShootingSession(string sessionId, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            return Ok(await service.ArchiveShootingSessionAsync(AccountId(), sessionId, ct));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpPost("sessions/shooting/{sessionId}/delete")]
    public async Task<IActionResult> DeleteShootingSession(string sessionId,
        DeleteWorkshopShootingSessionRequest request, CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        try
        {
            var result = await service.DeleteShootingSessionAsync(AccountId(),
                new(sessionId, request.IdempotencyKey), ct);
            return Ok(ToContract(result));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
        catch (WorkshopConflictException ex) { return Conflict(new ProblemDetails { Title = ex.Message }); }
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var dashboard = await service.GetDashboardAsync(AccountId(), ct);
        return Ok(new WorkshopDashboardContract(dashboard.FirearmCount, dashboard.ComponentCount,
            dashboard.TotalFirearmRounds, dashboard.ComponentsAtOrAboveInterval, dashboard.TotalProducedRounds,
            dashboard.AvailableRounds, dashboard.RecentActivityCount,
            dashboard.ProjectionState));
    }

    [HttpGet("analytics")]
    public async Task<IActionResult> Analytics([FromQuery] DateTime? from, [FromQuery] DateTime? to,
        CancellationToken ct)
    {
        var end = to ?? DateTime.UtcNow;
        var start = from ?? end.AddDays(-30);
        try
        {
            var analytics = await service.GetAnalyticsAsync(AccountId(), start, end, ct);
            return Ok(new WorkshopAnalyticsContract(analytics.From, analytics.To, analytics.ShootingRounds,
                analytics.ShootingSessions, analytics.TrackedRounds, analytics.UntrackedRounds,
                analytics.ProducedRounds, analytics.AvailableRounds, analytics.MaintenanceEvents,
                analytics.MalfunctionEvents, analytics.CorrectionCount, analytics.ProjectionState,
                analytics.Buckets.Select(x => new WorkshopAnalyticsBucketContract(x.Date, x.ShootingRounds,
                    x.ProducedRounds, x.ShootingSessions, x.Notes)).ToArray()));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpGet("history")]
    public async Task<IActionResult> History([FromQuery] int page = 1, [FromQuery] int pageSize = 100,
        [FromQuery] WorkshopOperationType? type = null, CancellationToken ct = default) =>
        Ok(await service.GetActivitiesAsync(AccountId(), page, pageSize, type, ct));

    [HttpGet("report")]
    public async Task<IActionResult> Report([FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] string? format = null, CancellationToken ct = default)
    {
        var end = to ?? DateTime.UtcNow;
        var start = from ?? end.AddDays(-30);
        try
        {
            var report = await service.GetReportAsync(AccountId(), start, end, ct);
            if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
                return File(Encoding.UTF8.GetBytes(ToCsv(report)), "text/csv",
                    $"workshop-report-{start:yyyyMMdd}-{end:yyyyMMdd}.csv");

            var analytics = report.Analytics;
            return Ok(new WorkshopReportContract(
                new(analytics.From, analytics.To, analytics.ShootingRounds, analytics.ShootingSessions,
                    analytics.TrackedRounds, analytics.UntrackedRounds, analytics.ProducedRounds,
                    analytics.AvailableRounds, analytics.MaintenanceEvents, analytics.MalfunctionEvents,
                    analytics.CorrectionCount, analytics.ProjectionState,
                    analytics.Buckets.Select(x => new WorkshopAnalyticsBucketContract(x.Date, x.ShootingRounds,
                        x.ProducedRounds, x.ShootingSessions, x.Notes)).ToArray()),
                report.Activities.Select(x => new WorkshopReportActivityContract(
                    x.Id, x.OperationId, x.Type, x.EffectiveAt, x.RecordedAt, x.Summary, x.EntityLabel)).ToArray()));
        }
        catch (WorkshopValidationException ex) { return ValidationProblem(ex.Message); }
    }

    [HttpGet("reconciliation")]
    public async Task<IActionResult> Reconciliation(CancellationToken ct)
    {
        var result = await service.ReconcileAsync(AccountId(), false, ct);
        return Ok(new WorkshopReconciliationContract(result.State.ToString(), result.Mismatches.Count, result.CompletedAt, result.Mismatches));
    }

    [HttpPost("reconciliation/rebuild")]
    public async Task<IActionResult> Rebuild(CancellationToken ct)
    {
        if (!HasCsrf()) return CsrfFailure();
        var result = await service.ReconcileAsync(AccountId(), true, ct);
        return Ok(new WorkshopReconciliationContract(result.State.ToString(), result.Mismatches.Count, result.CompletedAt, result.Mismatches));
    }

    private string AccountId() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Authenticated account claim is missing.");
    private bool HasCsrf() => PublicAccountSecurity.HasValidCsrf(Request);
    private bool IsCustomSupplyTypesEnabled() =>
        configuration.GetValue<bool>($"FeatureManagement:{CustomSupplyTypesFeature}");
    private static bool IsCustomRepresentation(int? representation) =>
        representation == CustomInventoryRepresentation;
    private IActionResult CustomInventoryRepresentationRequired() => Conflict(new ProblemDetails
    {
        Title = "Update the Workshop app to view and manage custom product types.",
        Detail = "Reload Workshop to continue with the current inventory representation."
    });

    private async Task<bool> IsLegacyCustomProductAsync(
        string productId, int? representation, CancellationToken ct)
    {
        if (IsCustomRepresentation(representation)) return false;
        var product = await service.GetSupplyProductAsync(AccountId(), productId, ct);
        return product?.Type == WorkshopSupplyType.Custom;
    }

    private async Task<bool> IsLegacyCustomLotMutationAsync(
        string lotId, int? representation, CancellationToken ct)
    {
        if (IsCustomRepresentation(representation)) return false;
        var product = await service.GetSupplyProductForLotAsync(AccountId(), lotId, ct);
        return product?.Type == WorkshopSupplyType.Custom;
    }

    private IActionResult CsrfFailure() => Problem(
        statusCode: StatusCodes.Status403Forbidden,
        title: "The CSRF token is invalid.",
        extensions: new Dictionary<string, object?> { ["code"] = "csrf_invalid" });
    private static RecipeSnapshot Snapshot(WorkshopRecipeRequest request) =>
        new(request.Name, request.Caliber, request.Oal, request.BulletWeight, request.BulletForm,
            request.Primer, request.Powder, request.PowderWeight, request.Notes,
            request.PrimerProductId, request.PowderProductId, Crimp: request.Crimp);
    private static WorkshopRecipeJournalEntryContract ToContract(WorkshopRecipeJournalEntry entry) =>
        new(entry.Id, entry.RecipeId, entry.EntryDate, entry.TimeOfDay, entry.Weather,
            entry.Temperature, entry.TemperatureUnit, entry.PowerFactor, entry.Notes, entry.CreationDateTime);
    private static WorkshopOperationContract ToContract(WorkshopOperationResult result) =>
        new(result.Operation.Id, result.Operation.OperationType, result.Operation.EffectiveAt,
            result.Operation.RecordedAt, result.Operation.ContributionDigest);
    private static WorkshopOperationMutationContract ToProductionContract(WorkshopProductionMutationResult result) =>
        new(result.Operation.Id, result.Operation.OperationType, result.Operation.EffectiveAt,
            result.Operation.RecordedAt, result.Operation.ContributionDigest, result.Idempotent,
            result.Session, result.Batch);
    private static WorkshopProductionCommand ToProductionCommand(RecordWorkshopProductionRequest request) =>
        new(request.RecipeId, request.ProductionDate, request.QuantityProduced, request.Notes, request.IdempotencyKey,
            request.RecipeVersion, request.BulletProductId,
            request.PrimerLotAllocations.Select(x => new WorkshopProductionSelection(x.LotId, x.Quantity)).ToArray(),
            request.BulletLotAllocations.Select(x => new WorkshopProductionSelection(x.LotId, x.Quantity)).ToArray())
        {
            PrimerUntracked = request.PrimerUntracked,
            BulletUntracked = request.BulletUntracked
        };
    private async Task<WorkshopInventoryProductContract> ToInventoryProductContractAsync(
        WorkshopSupplyProduct product, CancellationToken ct)
    {
        var customType = product.Type == WorkshopSupplyType.Custom
            ? await service.GetCustomSupplyTypeAsync(AccountId(), product.CustomTypeId ?? string.Empty, ct)
            : null;
        if (product.Type == WorkshopSupplyType.Custom && customType is null)
            throw new InvalidOperationException("Custom supply product references a missing account-owned type.");
        return ToInventoryProductContract(product, customType is null
            ? new Dictionary<string, WorkshopCustomSupplyType>(StringComparer.Ordinal)
            : new Dictionary<string, WorkshopCustomSupplyType>(StringComparer.Ordinal)
                { [customType.Id] = customType });
    }

    private static WorkshopInventoryProductContract ToInventoryProductContract(
        WorkshopSupplyProduct product, IReadOnlyDictionary<string, WorkshopCustomSupplyType> customTypes)
    {
        if (product.Type != WorkshopSupplyType.Custom)
            return new(product.Id, SupplyTypeName(product.Type), product.Brand, product.Name,
                product.Archived, product.Revision, product.BulletWeight);
        if (product.CustomTypeId is null || !customTypes.TryGetValue(product.CustomTypeId, out var customType))
            throw new InvalidOperationException("Custom supply product references a missing account-owned type.");
        return new(product.Id, SupplyTypeName(product.Type), product.Brand, product.Name,
            product.Archived, product.Revision, null, customType.Id, customType.Name,
            CustomSupplyBehaviorName(customType.Behavior));
    }

    private static WorkshopCustomSupplyTypeContract ToCustomSupplyTypeContract(
        WorkshopCustomSupplyType customType) =>
        new(customType.Id, customType.Name, CustomSupplyBehaviorName(customType.Behavior));

    private static string CustomSupplyBehaviorName(WorkshopCustomSupplyBehavior behavior) => behavior switch
    {
        WorkshopCustomSupplyBehavior.CountedUnits => "countedUnits",
        WorkshopCustomSupplyBehavior.PackagedCountedUnits => "packagedCountedUnits",
        WorkshopCustomSupplyBehavior.IndividualPackages => "individualPackages",
        WorkshopCustomSupplyBehavior.CountedStockWithStatus => "countedStockWithStatus",
        _ => throw new ArgumentOutOfRangeException(nameof(behavior))
    };
    private static WorkshopInventoryLotContract ToInventoryLotContract(WorkshopSupplyLot lot) =>
        new(lot.Id, lot.ProductId, lot.PurchasedAt, lot.PurchasedQuantity, lot.AvailableQuantity,
            lot.TotalPrice, lot.Currency, lot.Status == WorkshopSupplyLotStatus.Empty, lot.ItemCount, lot.Revision,
            lot.PackageCount, lot.UnitsPerPackage);
    private static WorkshopComponentPurchaseContract ToComponentPurchaseContract(WorkshopComponentPurchase purchase) =>
        new(purchase.Id, purchase.ComponentId, purchase.PurchaseDate, purchase.TotalPrice,
            purchase.Currency, purchase.Revision, purchase.History);
    private static string SupplyTypeName(WorkshopSupplyType type) => type switch
    {
        WorkshopSupplyType.Primer => "primer",
        WorkshopSupplyType.Bullet => "bullet",
        WorkshopSupplyType.Powder => "powder",
        WorkshopSupplyType.Case => "case",
        WorkshopSupplyType.CommercialAmmunition => "commercialAmmunition",
        WorkshopSupplyType.Custom => "custom",
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    private static string ToCsv(WorkshopReportData report)
    {
        var builder = new StringBuilder();
        builder.AppendLine("section,date,type,label,summary,shootingRounds,producedRounds,shootingSessions");
        foreach (var bucket in report.Analytics.Buckets)
            builder.AppendLine(string.Join(',', "analytics", Csv(bucket.Date.ToString("O", CultureInfo.InvariantCulture)),
                string.Empty, string.Empty, string.Empty, bucket.ShootingRounds, bucket.ProducedRounds, bucket.ShootingSessions));
        foreach (var activity in report.Activities)
            builder.AppendLine(string.Join(',', "activity", Csv(activity.EffectiveAt.ToString("O", CultureInfo.InvariantCulture)),
                Csv(activity.Type.ToString()), Csv(activity.EntityLabel), Csv(activity.Summary), string.Empty, string.Empty, string.Empty));
        return builder.ToString();
    }

    private static string Csv(string? value) =>
        $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";

    private static WorkshopShootingCommand ToShootingCommand(RecordWorkshopShootingRequest request, bool deriveTotal = false) =>
        new(request.FirearmId, request.Date,
            deriveTotal ? request.AmmunitionRecords.Sum(x => x.Quantity) + request.UntrackedAmmunition : request.TotalRounds,
            request.Notes,
            request.AmmunitionRecords.Select(x => new ShootingRecipeConsumption(x.RecipeId, x.Quantity)).ToArray(),
            request.UntrackedAmmunition,
            request.UsageSegments.Select(x => new ShootingUsageSegment(x.ComponentId, x.InstallationId, x.Quantity)).ToArray(),
            request.IdempotencyKey);
}

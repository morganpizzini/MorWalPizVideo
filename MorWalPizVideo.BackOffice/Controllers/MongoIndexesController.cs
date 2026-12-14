using Microsoft.AspNetCore.Mvc;
using MorWalPizVideo.BackOffice.Authentication;
using MorWalPizVideo.BackOffice.Services;
using MorWalPizVideo.Models.Constraints;

namespace MorWalPizVideo.BackOffice.Controllers;

[ApiKeyAuth]
public class MongoIndexesController(
    IMongoIndexOperationsService? operationsService = null,
    MongoIndexInitializationService? initializationService = null) : ApplicationControllerBase
{
    public sealed class ApplyMongoIndexesRequest
    {
        public string ApprovalToken { get; set; } = string.Empty;
        public string[]? ApprovedKeys { get; set; } = [];
    }

    public sealed class RemoveMongoIndexesRequest
    {
        public string ApprovalToken { get; set; } = string.Empty;
        public string[]? ApprovedRemovalKeys { get; set; } = [];
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit([FromQuery] string[]? keys, CancellationToken cancellationToken)
    {
        if (operationsService is null)
            return OperationsUnavailable();

        var audit = await operationsService.AuditAsync(keys, cancellationToken);
        return Ok(audit);
    }

    [HttpGet("diagnostics")]
    [RequireApiKeyScope(AuthorizationPermissionKeys.MongoIndexesInitialize)]
    public async Task<IActionResult> Diagnostics([FromQuery] string[]? keys, CancellationToken cancellationToken)
    {
        if (operationsService is null)
            return OperationsUnavailable();

        try
        {
            var diagnostics = await operationsService.DiagnoseAsync(keys, cancellationToken);
            return diagnostics.HasInspectionFailures
                ? StatusCode(StatusCodes.Status500InternalServerError, diagnostics)
                : Ok(diagnostics);
        }
        catch (MongoIndexOperationValidationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPost("apply")]
    public async Task<IActionResult> Apply([FromBody] ApplyMongoIndexesRequest request, CancellationToken cancellationToken)
    {
        if (operationsService is null)
            return OperationsUnavailable();

        if (!string.Equals(request.ApprovalToken, "apply-approved-indexes", StringComparison.Ordinal))
        {
            return BadRequest("ApprovalToken must be 'apply-approved-indexes'.");
        }

        if (request.ApprovedKeys is null || request.ApprovedKeys.Length == 0)
        {
            return BadRequest("At least one approved index key is required.");
        }

        try
        {
            var attemptId = Guid.NewGuid().ToString("N");
            var applied = await operationsService.ApplyAsync(request.ApprovedKeys, cancellationToken, attemptId);
            return Ok(applied);
        }
        catch (MongoIndexOperationValidationException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (MongoIndexOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPost("initialize")]
    [RequireApiKeyScope(AuthorizationPermissionKeys.MongoIndexesInitialize)]
    public async Task<IActionResult> Initialize(CancellationToken cancellationToken)
    {
        if (initializationService is null)
            return OperationsUnavailable();

        var result = await initializationService.InitializeAsync(cancellationToken);
        return result.FailedCount == 0 && result.UnverifiedCount == 0
            ? Ok(result)
            : StatusCode(StatusCodes.Status500InternalServerError, result);
    }

    [HttpPost("remove")]
    public async Task<IActionResult> Remove([FromBody] RemoveMongoIndexesRequest request, CancellationToken cancellationToken)
    {
        if (operationsService is null)
            return OperationsUnavailable();

        if (!string.Equals(request.ApprovalToken, "apply-approved-indexes", StringComparison.Ordinal))
        {
            return BadRequest("ApprovalToken must be 'apply-approved-indexes'.");
        }

        if (request.ApprovedRemovalKeys is null || request.ApprovedRemovalKeys.Length == 0)
        {
            return BadRequest("At least one approved removal key is required.");
        }

        try
        {
            var removed = await operationsService.RemoveAsync(request.ApprovedRemovalKeys, cancellationToken);
            return Ok(removed);
        }
        catch (MongoIndexOperationValidationException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (MongoIndexOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    private ObjectResult OperationsUnavailable() =>
        StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
        {
            Status = StatusCodes.Status503ServiceUnavailable,
            Title = "Mongo index operations are unavailable in this host configuration."
        });
}

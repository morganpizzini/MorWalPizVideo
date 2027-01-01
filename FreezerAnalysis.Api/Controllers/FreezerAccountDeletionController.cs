using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FreezerAnalysis.Api.Services;

namespace FreezerAnalysis.Api.Controllers;

[ApiController]
[Route("api/v1/internal/account-deletion")]
[AllowAnonymous]
public sealed class FreezerAccountDeletionController(
    FreezerAccountDeletionService deletionService,
    IConfiguration configuration) : ControllerBase
{
    public const string InternalServiceKeyHeader = "X-Internal-Service-Key";
    private const string InternalServiceKeyConfiguration =
        "FreezerAnalysis:AccountDeletion:InternalServiceKey";

    [HttpPost("{accountId}")]
    public async Task<IActionResult> DeleteAccount(
        string accountId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accountId))
            return BadRequest();

        var configuredKey = configuration[InternalServiceKeyConfiguration];
        if (string.IsNullOrEmpty(configuredKey))
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        if (!Request.Headers.TryGetValue(InternalServiceKeyHeader, out var suppliedValues) ||
            suppliedValues.Count != 1 ||
            !HasValidKey(configuredKey, suppliedValues[0]))
        {
            return Unauthorized();
        }

        await deletionService.DeleteAccountAsync(accountId, cancellationToken);
        return NoContent();
    }

    private static bool HasValidKey(string configuredKey, string? suppliedKey)
    {
        if (string.IsNullOrEmpty(suppliedKey))
            return false;

        var expectedBytes = Encoding.UTF8.GetBytes(configuredKey);
        var suppliedBytes = Encoding.UTF8.GetBytes(suppliedKey);
        return CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
    }
}

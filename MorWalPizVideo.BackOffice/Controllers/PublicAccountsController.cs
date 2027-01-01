using Microsoft.AspNetCore.Mvc;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.BackOffice.Authorization;
using MorWalPizVideo.BackOffice.Jobs;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.BackOffice.Controllers;

[ApiController]
[Route("api/publicaccounts")]
public sealed class PublicAccountsController(
    IPublicAccountRepository accounts,
    IPublicAccountService accountService,
    PublicAccountDeletionJob deletionJob,
    IFreezerAccountDeletionClient freezerClient) : ControllerBase
{
    [HttpGet]
    [AllowUser(AuthorizationPermissionKeys.PublicAccountsView)]
    public async Task<ActionResult<PublicAccountDirectoryPageContract>> List(
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (page is < 1 or > 10000 || pageSize is < 1 or > 50) return BadRequest("Invalid pagination.");
        var items = await accounts.ListAccountsAsync(search, page, pageSize, cancellationToken);
        var total = await accounts.CountAccountsAsync(search, cancellationToken);
        return Ok(new PublicAccountDirectoryPageContract(items.Select(account =>
            new PublicAccountDirectoryItemContract(account.Id, account.Username, account.DisplayName,
                account.IsActive, account.CreationDateTime, account.Email)).ToArray(), page, pageSize, total));
    }

    [HttpPost("{accountId}/disable")]
    [AllowUser(AuthorizationPermissionKeys.PublicAccountsDisable)]
    public async Task<IActionResult> Disable(string accountId, CancellationToken cancellationToken)
    {
        var disabled = await accountService.DisableAsync(accountId, cancellationToken);
        return disabled ? NoContent() : NotFound();
    }

    [HttpDelete("{accountId}")]
    [AllowUser(AuthorizationPermissionKeys.PublicAccountsDelete)]
    public async Task<IActionResult> Delete(string accountId, CancellationToken cancellationToken)
    {
        if (!freezerClient.IsConfigured)
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Permanent account deletion is unavailable.",
                detail: "The FreezerAnalysis erasure endpoint is not configured. No account data was deleted.");

        var deletion = await accountService.StartAdministrativeDeletionAsync(accountId, DateTime.UtcNow, cancellationToken);
        if (deletion is null)
            return await accountService.GetAccountAsync(accountId, cancellationToken) is null
                ? NotFound()
                : Conflict(new ProblemDetails { Title = "The account is already being deleted." });

        await deletionJob.ExecuteAccountAsync(accountId, cancellationToken);
        return NoContent();
    }
}

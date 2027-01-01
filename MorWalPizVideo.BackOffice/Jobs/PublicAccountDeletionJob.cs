using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using MorWalPizVideo.Domain.Accounts;
using MorWalPizVideo.Models.Models;

namespace MorWalPizVideo.BackOffice.Jobs;

public sealed class FreezerAccountDeletionOptions
{
    public string BaseUrl { get; set; } = string.Empty;
    public string InternalServiceKey { get; set; } = string.Empty;

    public bool IsConfigured =>
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        !string.IsNullOrWhiteSpace(InternalServiceKey);
}

public interface IFreezerAccountDeletionClient
{
    bool IsConfigured { get; }
    Task DeleteAccountDataAsync(string accountId, CancellationToken cancellationToken);
}

public sealed class FreezerAccountDeletionClient(
    HttpClient httpClient,
    IOptions<FreezerAccountDeletionOptions> options) : IFreezerAccountDeletionClient
{
    public bool IsConfigured => options.Value.IsConfigured;

    public async Task DeleteAccountDataAsync(string accountId, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(options.Value.BaseUrl, UriKind.Absolute, out var baseAddress) ||
            baseAddress.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrWhiteSpace(options.Value.InternalServiceKey))
            throw new InvalidOperationException("Freezer account erasure is not configured.");

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri(baseAddress, $"api/v1/internal/account-deletion/{Uri.EscapeDataString(accountId)}"));
        request.Headers.Add("X-Internal-Service-Key", options.Value.InternalServiceKey);
        request.Content = JsonContent.Create(new { });
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"Freezer account erasure returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
    }
}

public sealed class MockFreezerAccountDeletionClient : IFreezerAccountDeletionClient
{
    public bool IsConfigured => true;
    public Task DeleteAccountDataAsync(string accountId, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

public sealed class PublicAccountDeletionJob(
    IPublicAccountService accountService,
    IPublicAccountErasureService erasureService,
    IFreezerAccountDeletionClient freezerClient,
    ILogger<PublicAccountDeletionJob> logger)
{
    public const string JobId = "public-account-deletion-reconciliation";
    public const string DefaultCronSchedule = "*/15 * * * *";
    private static readonly TimeSpan ClaimLease = TimeSpan.FromHours(2);

    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var leaseUntil = now.Add(ClaimLease);
        var dueAccounts = await accountService.ClaimDueDeletionRequestsAsync(
            now, leaseUntil, 50, cancellationToken);
        foreach (var account in dueAccounts)
        {
            try
            {
                await EraseClaimedAccountAsync(account, cancellationToken);
            }
            catch (Exception exception)
            {
                await accountService.ReleaseDeletionClaimAsync(account.Id, leaseUntil, cancellationToken);
                logger.LogError("Public-account erasure failed with {FailureType}.", exception.GetType().Name);
            }
        }
    }

    public async Task ExecuteAccountAsync(string accountId, CancellationToken cancellationToken = default)
    {
        var account = await accountService.GetAccountAsync(accountId, cancellationToken);
        if (account is null)
            return;
        if (account.IsActive || account.DeletionProcessingLeaseUntilUtc is null ||
            account.DeletionScheduledAtUtc is null ||
            account.DeletionScheduledAtUtc > DateTime.UtcNow)
            throw new InvalidOperationException("The account is not eligible for deletion.");

        await EraseClaimedAccountAsync(account, cancellationToken);
    }

    private async Task EraseClaimedAccountAsync(PublicAccount account, CancellationToken cancellationToken)
    {
        if (!freezerClient.IsConfigured)
            throw new InvalidOperationException("Freezer account erasure is not configured.");

        await freezerClient.DeleteAccountDataAsync(account.Id, cancellationToken);
        await erasureService.ErasePrivateDataAsync(account, cancellationToken);
        if (!await accountService.CompleteAccountDeletionAsync(account.Id, cancellationToken))
            throw new InvalidOperationException("The account could not be finalized after linked data cleanup.");
        logger.LogInformation("Public-account erasure completed.");
    }
}

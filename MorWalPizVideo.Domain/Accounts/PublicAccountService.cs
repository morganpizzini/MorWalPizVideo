using System.Security.Cryptography;
using System.Text;
using MongoDB.Bson;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain.Security;
using MorWalPizVideo.Models.Models;
using MorWalPizVideo.Server.Services.Interfaces;

namespace MorWalPizVideo.Domain.Accounts;

public sealed record PublicAccountAuthenticationResult(
    PublicAccount Account,
    string SessionToken,
    DateTime SessionExpiresAtUtc);

public sealed record PublicAccountRegistrationCommand(
    string Username,
    string Email,
    string Password,
    string DisplayName,
    bool TermsAccepted,
    bool PrivacyNoticeAcknowledged);
public sealed record PublicAccountLoginCommand(
    string Identifier,
    string Password,
    bool RememberMe = false);
public sealed record PublicAccountProfileUpdateCommand(string DisplayName, string Email);

public sealed record PublicAccountSessionResult(PublicAccount Account, string TokenHash);
public sealed record PublicAccountLoginResult(PublicAccount Account, PublicAccountAuthenticationResult? Authentication);

public interface IPublicAccountService
{
    Task<PublicAccountAuthenticationResult?> RegisterAsync(PublicAccountRegistrationCommand request, CancellationToken cancellationToken = default);
    Task<PublicAccount?> RegisterPendingAsync(PublicAccountRegistrationCommand request, CancellationToken cancellationToken = default);
    Task<PublicAccountLoginResult?> LoginForPublicClientAsync(PublicAccountLoginCommand request, CancellationToken cancellationToken = default);
    Task<PublicAccountAuthenticationResult?> LoginAsync(PublicAccountLoginCommand request, CancellationToken cancellationToken = default);
    Task<PublicAccountSessionResult?> ValidateSessionAsync(string sessionToken, CancellationToken cancellationToken = default);
    Task RevokeSessionAsync(string sessionToken, CancellationToken cancellationToken = default);
    Task<PublicAccount?> UpdateProfileAsync(string accountId, PublicAccountProfileUpdateCommand request, CancellationToken cancellationToken = default);
    Task<int?> MarkWorkshopCapabilityGuideSeenAsync(string accountId, int version, CancellationToken cancellationToken = default);
    Task<PublicAccount?> UpdateContactsAsync(string accountId, IReadOnlyList<PublicAccountContactHandle> handles,
        bool shareContacts, CancellationToken cancellationToken = default);
    Task<PublicAccount?> GetAccountAsync(string accountId, CancellationToken cancellationToken = default);
    Task<bool> DisableAsync(string accountId, CancellationToken cancellationToken = default);
    Task<PublicAccount?> RequestDeletionAsync(string accountId, string recoveryTokenHash, string site,
        int retentionDays, DateTime requestedAtUtc, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PublicAccount>> ClaimDeletionNoticesAsync(DateTime nowUtc, DateTime leaseUntilUtc,
        int limit, CancellationToken cancellationToken = default);
    Task<bool> MarkDeletionNoticeSentAsync(string accountId, DateTime leaseUntilUtc, DateTime sentAtUtc,
        CancellationToken cancellationToken = default);
    Task ReleaseDeletionNoticeClaimAsync(string accountId, DateTime leaseUntilUtc, DateTime retryAtUtc,
        CancellationToken cancellationToken = default);
    Task<bool> CancelDeletionRequestAsync(string accountId, string recoveryTokenHash, CancellationToken cancellationToken = default);
    Task<bool> RestoreDeletionRequestAsync(string accountId, string recoveryTokenHash, DateTime nowUtc,
        CancellationToken cancellationToken = default);
    Task<PublicAccount?> StartAdministrativeDeletionAsync(string accountId, DateTime nowUtc,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PublicAccount>> ClaimDueDeletionRequestsAsync(DateTime nowUtc, DateTime leaseUntilUtc,
        int limit, CancellationToken cancellationToken = default);
    Task ReleaseDeletionClaimAsync(string accountId, DateTime leaseUntilUtc, CancellationToken cancellationToken = default);
    Task<bool> CompleteAccountDeletionAsync(string accountId, CancellationToken cancellationToken = default);
}

public sealed class PublicAccountService(IPublicAccountRepository repository) : IPublicAccountService
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);
    private static readonly TimeSpan PersistentSessionLifetime = TimeSpan.FromDays(30);
    public const string TermsVersion = "2026-10-27";
    public const string PrivacyNoticeVersion = "2026-10-27";

    public async Task<PublicAccountAuthenticationResult?> RegisterAsync(
        PublicAccountRegistrationCommand request,
        CancellationToken cancellationToken = default)
    {
        var account = await CreateAccountAsync(request, false, cancellationToken);
        return account is null ? null : await CreateSessionAsync(account, false, cancellationToken);
    }

    public Task<PublicAccount?> RegisterPendingAsync(PublicAccountRegistrationCommand request, CancellationToken cancellationToken = default) =>
        CreateAccountAsync(request, true, cancellationToken);

    private async Task<PublicAccount?> CreateAccountAsync(
        PublicAccountRegistrationCommand request, bool requireConfirmation, CancellationToken cancellationToken)
    {
        var username = NormalizeUsername(request.Username);
        var email = NormalizeEmail(request.Email);
        if (username is null || email is null || string.IsNullOrWhiteSpace(request.Password) ||
            !request.TermsAccepted || !request.PrivacyNoticeAcknowledged)
            return null;

        if (await repository.FindByUsernameAsync(username, cancellationToken) is not null ||
            await repository.FindByEmailAsync(email, cancellationToken) is not null)
            throw new PublicAccountConflictException();

        var passwordHash = PasswordHashing.HashPassword(request.Password, out var salt);
        var account = new PublicAccount
        {
            Id = ObjectId.GenerateNewId().ToString(),
            Username = request.Username.Trim(),
            NormalizedUsername = username,
            Email = request.Email.Trim(),
            NormalizedEmail = email,
            DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? request.Username.Trim() : request.DisplayName.Trim(),
            PasswordHash = passwordHash,
            Salt = salt,
            CreationDateTime = DateTime.UtcNow,
            TermsVersionAccepted = TermsVersion,
            TermsAcceptedAtUtc = DateTime.UtcNow,
            PrivacyNoticeVersionAcknowledged = PrivacyNoticeVersion,
            PrivacyNoticeAcknowledgedAtUtc = DateTime.UtcNow,
            EmailConfirmationRequired = requireConfirmation,
            WorkshopCapabilityGuideSeenVersion = 0
        };
        await repository.AddAccountAsync(account, cancellationToken);
        return account;
    }

    public async Task<PublicAccountAuthenticationResult?> LoginAsync(
        PublicAccountLoginCommand request,
        CancellationToken cancellationToken = default)
        => (await LoginForPublicClientAsync(request, cancellationToken))?.Authentication;

    public async Task<PublicAccountLoginResult?> LoginForPublicClientAsync(
        PublicAccountLoginCommand request, CancellationToken cancellationToken = default)
    {
        var identifier = request.Identifier.Trim();
        var normalized = identifier.Contains('@', StringComparison.Ordinal)
            ? NormalizeEmail(identifier)
            : NormalizeUsername(identifier);
        if (normalized is null)
            return null;

        var account = identifier.Contains('@', StringComparison.Ordinal)
            ? await repository.FindByEmailAsync(normalized, cancellationToken)
            : await repository.FindByUsernameAsync(normalized, cancellationToken);
        if (account is null || !account.IsActive ||
            !PasswordHashing.VerifyPassword(request.Password, account.PasswordHash, account.Salt))
            return null;

        return new PublicAccountLoginResult(account,
            account.EmailConfirmationRequired && !account.EmailConfirmed
                ? null
                : await CreateSessionAsync(account, request.RememberMe, cancellationToken));
    }

    public async Task<PublicAccountSessionResult?> ValidateSessionAsync(
        string sessionToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionToken))
            return null;

        var tokenHash = HashToken(sessionToken);
        var now = DateTime.UtcNow;
        var session = await repository.FindActiveSessionAsync(tokenHash, now, cancellationToken);
        if (session is null)
            return null;

        var account = await GetAccountAsync(session.AccountId, cancellationToken);
        return account is { IsActive: true } activeAccount && activeAccount.SecurityVersion == session.SecurityVersion &&
            (!activeAccount.EmailConfirmationRequired || activeAccount.EmailConfirmed)
            ? new PublicAccountSessionResult(activeAccount, tokenHash)
            : null;
    }

    public Task RevokeSessionAsync(string sessionToken, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(sessionToken)
            ? Task.CompletedTask
            : repository.RevokeSessionAsync(HashToken(sessionToken), DateTime.UtcNow, cancellationToken);

    public async Task<PublicAccount?> UpdateProfileAsync(
        string accountId,
        PublicAccountProfileUpdateCommand request,
        CancellationToken cancellationToken = default)
    {
        var account = await GetAccountAsync(accountId, cancellationToken);
        if (account is null)
            return null;

        var email = NormalizeEmail(request.Email);
        if (email is null)
            return null;
        var existing = await repository.FindByEmailAsync(email, cancellationToken);
        if (existing is not null && existing.Id != account.Id)
            throw new PublicAccountConflictException();

        var updated = account with
        {
            Email = request.Email.Trim(),
            NormalizedEmail = email,
            DisplayName = request.DisplayName.Trim()
        };
        await repository.UpdateProfileAsync(
            accountId,
            updated.Email,
            updated.NormalizedEmail,
            updated.DisplayName,
            cancellationToken);
        return await GetAccountAsync(accountId, cancellationToken);
    }

    public async Task<PublicAccount?> UpdateContactsAsync(
        string accountId,
        IReadOnlyList<PublicAccountContactHandle> handles,
        bool shareContacts,
        CancellationToken cancellationToken = default)
    {
        var account = await GetAccountAsync(accountId, cancellationToken);
        if (account is null || !account.IsActive)
            return null;

        var normalized = new Dictionary<string, PublicAccountContactHandle>(StringComparer.OrdinalIgnoreCase);
        foreach (var handle in handles)
        {
            var platform = handle.Platform.Trim();
            var value = handle.Handle.Trim();
            if (platform is not ("Facebook" or "Instagram" or "WhatsApp"))
                throw new PublicAccountValidationException();
            if (normalized.ContainsKey(platform) || value.Length is < 2 or > 64)
                throw new PublicAccountValidationException();
            if (LooksLikePhoneNumber(value))
                throw new PublicAccountValidationException();
            normalized[platform] = new PublicAccountContactHandle { Platform = platform, Handle = value };
        }

        var updated = account with
        {
            ContactHandles = normalized.Values.ToArray(),
            ShareContactsWithAttendees = shareContacts
        };
        await repository.UpdateAccountAsync(updated, cancellationToken);
        return updated;
    }

    private static bool LooksLikePhoneNumber(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("+", StringComparison.Ordinal) ||
            trimmed.StartsWith("wa.me/", StringComparison.OrdinalIgnoreCase) ||
            (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
             uri.Host.Equals("wa.me", StringComparison.OrdinalIgnoreCase)))
            return true;
        return trimmed.Any(char.IsDigit) &&
            trimmed.All(ch => char.IsDigit(ch) || char.IsWhiteSpace(ch) || ch is '-' or '.' or '(' or ')');
    }

    public async Task<int?> MarkWorkshopCapabilityGuideSeenAsync(
        string accountId,
        int version,
        CancellationToken cancellationToken = default)
    {
        var account = await GetAccountAsync(accountId, cancellationToken);
        if (account is null || !account.IsActive)
            return null;

        return await repository.AdvanceWorkshopCapabilityGuideSeenVersionAsync(
            accountId, version, cancellationToken);
    }

    public async Task<PublicAccount?> GetAccountAsync(string accountId, CancellationToken cancellationToken = default)
        => await repository.GetAccountAsync(accountId, cancellationToken);

    public Task<bool> DisableAsync(string accountId, CancellationToken cancellationToken = default) =>
        repository.DisableAccountAsync(accountId, cancellationToken);

    public Task<PublicAccount?> RequestDeletionAsync(
        string accountId, string recoveryTokenHash, string site, int retentionDays, DateTime requestedAtUtc,
        CancellationToken cancellationToken = default) =>
        repository.RequestDeletionAsync(accountId, recoveryTokenHash, site, retentionDays, requestedAtUtc, cancellationToken);

    public Task<IReadOnlyList<PublicAccount>> ClaimDeletionNoticesAsync(
        DateTime nowUtc, DateTime leaseUntilUtc, int limit, CancellationToken cancellationToken = default) =>
        repository.ClaimDeletionNoticesAsync(nowUtc, leaseUntilUtc, limit, cancellationToken);

    public Task<bool> MarkDeletionNoticeSentAsync(
        string accountId, DateTime leaseUntilUtc, DateTime sentAtUtc, CancellationToken cancellationToken = default) =>
        repository.MarkDeletionNoticeSentAsync(accountId, leaseUntilUtc, sentAtUtc, cancellationToken);

    public Task ReleaseDeletionNoticeClaimAsync(
        string accountId, DateTime leaseUntilUtc, DateTime retryAtUtc, CancellationToken cancellationToken = default) =>
        repository.ReleaseDeletionNoticeClaimAsync(accountId, leaseUntilUtc, retryAtUtc, cancellationToken);

    public Task<bool> CancelDeletionRequestAsync(
        string accountId, string recoveryTokenHash, CancellationToken cancellationToken = default) =>
        repository.CancelDeletionRequestAsync(accountId, recoveryTokenHash, cancellationToken);

    public Task<bool> RestoreDeletionRequestAsync(
        string accountId, string recoveryTokenHash, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        repository.RestoreDeletionRequestAsync(accountId, recoveryTokenHash, nowUtc, cancellationToken);

    public Task<PublicAccount?> StartAdministrativeDeletionAsync(
        string accountId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        repository.StartAdministrativeDeletionAsync(accountId, nowUtc, cancellationToken);

    public Task<IReadOnlyList<PublicAccount>> ClaimDueDeletionRequestsAsync(
        DateTime nowUtc, DateTime leaseUntilUtc, int limit, CancellationToken cancellationToken = default) =>
        repository.ClaimDueDeletionRequestsAsync(nowUtc, leaseUntilUtc, limit, cancellationToken);

    public Task ReleaseDeletionClaimAsync(
        string accountId, DateTime leaseUntilUtc, CancellationToken cancellationToken = default) =>
        repository.ReleaseDeletionClaimAsync(accountId, leaseUntilUtc, cancellationToken);

    public Task<bool> CompleteAccountDeletionAsync(string accountId, CancellationToken cancellationToken = default) =>
        repository.CompleteAccountDeletionAsync(accountId, cancellationToken);

    private async Task<PublicAccountAuthenticationResult> CreateSessionAsync(
        PublicAccount account,
        bool rememberMe,
        CancellationToken cancellationToken)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var sessionExpiresAtUtc = DateTime.UtcNow.Add(
            rememberMe ? PersistentSessionLifetime : SessionLifetime);
        await repository.AddSessionAsync(new PublicAccountSession
        {
            Id = ObjectId.GenerateNewId().ToString(),
            AccountId = account.Id,
            TokenHash = HashToken(token),
            SecurityVersion = account.SecurityVersion,
            ExpiresAt = sessionExpiresAtUtc,
            CreationDateTime = DateTime.UtcNow
        }, cancellationToken);
        return new PublicAccountAuthenticationResult(account, token, sessionExpiresAtUtc);
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static string? NormalizeUsername(string value)
    {
        var normalized = value.Trim().ToUpperInvariant();
        return normalized.Length is >= 3 and <= 40 && normalized.All(char.IsLetterOrDigit) ? normalized : null;
    }

    public static string? NormalizeEmail(string value)
    {
        var normalized = value.Trim().ToUpperInvariant();
        return normalized.Length is > 3 and <= 256 && normalized.Contains('@', StringComparison.Ordinal) ? normalized : null;
    }
}

public sealed class PublicAccountConflictException : Exception { }
public sealed class PublicAccountValidationException : Exception { }

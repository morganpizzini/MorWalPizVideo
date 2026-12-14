using MorWalPizVideo.Models.Models;

namespace MorWalPizVideo.BackOffice.Services.Interfaces;

public interface IApiKeyService
{
    Task<(ApiKey apiKey, string unhashedKey)> CreateApiKeyAsync(string name, string description, string channelId, int? rateLimitPerMinute = null, List<string>? allowedIpAddresses = null, DateTime? expiresAt = null, IEnumerable<string?>? scopes = null);
    Task<ApiKey?> ValidateApiKeyAsync(string key);
    string HashApiKey(string key);
    string GenerateApiKey();
    Task<bool> UpdateLastUsedAsync(string apiKeyId);
}

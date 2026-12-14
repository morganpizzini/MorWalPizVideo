namespace MorWalPizVideo.BackOffice.Services;

internal static class ApiKeyScopeNormalizer
{
    public static List<string> Normalize(IEnumerable<string?>? scopes)
    {
        var normalizedScopes = new List<string>();
        var seenScopes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var scope in scopes ?? [])
        {
            if (scope is null)
            {
                throw new ArgumentException("API-key scopes cannot contain null values.", nameof(scopes));
            }

            var normalizedScope = scope.Trim().ToLowerInvariant();
            if (normalizedScope.Length > 0 && seenScopes.Add(normalizedScope))
            {
                normalizedScopes.Add(normalizedScope);
            }
        }

        return normalizedScopes;
    }
}

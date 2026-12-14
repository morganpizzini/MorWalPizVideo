using Microsoft.AspNetCore.Authorization;

namespace MorWalPizVideo.BackOffice.Authentication;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class RequireApiKeyScopeAttribute : ApiKeyAuthAttribute, IAuthorizationRequirementData
{
    public RequireApiKeyScopeAttribute(string scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        Scope = scope;
    }

    public string Scope { get; }

    public IEnumerable<IAuthorizationRequirement> GetRequirements()
    {
        yield return new ApiKeyScopeRequirement(Scope);
    }
}

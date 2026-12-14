using Microsoft.AspNetCore.Authorization;

namespace MorWalPizVideo.BackOffice.Authentication;

internal sealed record ApiKeyScopeRequirement(string Scope) : IAuthorizationRequirement;

internal sealed class ApiKeyScopeAuthorizationHandler
    : AuthorizationHandler<ApiKeyScopeRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ApiKeyScopeRequirement requirement)
    {
        var hasRequiredScope = context.User.Identities.Any(identity =>
            string.Equals(
                identity.AuthenticationType,
                ApiKeyAuthenticationDefaults.Scheme,
                StringComparison.Ordinal) &&
            identity.FindAll("scope").Any(claim =>
                string.Equals(claim.Value, requirement.Scope, StringComparison.OrdinalIgnoreCase)));

        if (hasRequiredScope)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

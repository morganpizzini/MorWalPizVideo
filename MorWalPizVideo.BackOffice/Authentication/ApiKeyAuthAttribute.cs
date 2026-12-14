using Microsoft.AspNetCore.Authorization;

namespace MorWalPizVideo.BackOffice.Authentication;

public static class ApiKeyAuthenticationDefaults
{
    public const string Scheme = "ApiKey";
}

public class ApiKeyAuthAttribute : AuthorizeAttribute
{
    public ApiKeyAuthAttribute()
    {
        AuthenticationSchemes = ApiKeyAuthenticationDefaults.Scheme;
    }
}
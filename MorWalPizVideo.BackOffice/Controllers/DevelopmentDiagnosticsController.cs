using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Server.Utils;
using System.Reflection;

namespace MorWalPizVideo.BackOffice.Controllers;

[ApiController]
[Route("api/development-diagnostics")]
[AllowAnonymous]
public sealed class DevelopmentDiagnosticsController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly IOptions<NewsletterSmtpOptions> _smtpOptions;

    public DevelopmentDiagnosticsController(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        IOptions<NewsletterSmtpOptions> smtpOptions)
    {
        _configuration = configuration;
        _environment = environment;
        _smtpOptions = smtpOptions;
    }

    [HttpGet("configuration")]
    public IActionResult GetConfiguration()
    {
        if (!_environment.IsDevelopment() || !_configuration.IsFeatureEnabled(MyFeatureFlags.EnableDev))
        {
            return NotFound();
        }

        var database = _configuration.GetSection("MorWalPizDatabase");
        var jwt = _configuration.GetSection("JwtSettings");
        var azureOpenAi = _configuration.GetSection("AzureConfig:OpenAi");
        var keyVaultUrl = _configuration["KeyVaultUrl"];
        var smtp = _smtpOptions.Value;

        return Ok(new
        {
            environment = _environment.EnvironmentName,
            featureFlags = GetFeatureFlags(),
            keyVault = new
            {
                enabled = _configuration.IsFeatureEnabled(MyFeatureFlags.EnableKeyVault),
                urlConfigured = HasValue(keyVaultUrl),
                host = Uri.TryCreate(keyVaultUrl, UriKind.Absolute, out var keyVaultUri)
                    ? keyVaultUri.Host
                    : null
            },
            mongo = new
            {
                connectionStringConfigured = HasValue(database["ConnectionString"]),
                databaseNameConfigured = HasValue(database["DatabaseName"])
            },
            jwt = new
            {
                secretConfigured = HasValue(jwt["Secret"]),
                secretLength = jwt["Secret"]?.Length ?? 0,
                issuerConfigured = HasValue(jwt["Issuer"]),
                audienceConfigured = HasValue(jwt["Audience"]),
                expirationDays = jwt["ExpirationDays"],
                expirationHours = jwt["ExpiryHours"]
            },
            azureOpenAi = new
            {
                endpointConfigured = HasValue(azureOpenAi["OpenAiEndpoint"]),
                deploymentConfigured = HasValue(azureOpenAi["DeploymentName"]),
                keyConfigured = HasValue(azureOpenAi["OpenAiKey"])
            },
            smtp = new
            {
                host = smtp.Host,
                port = smtp.Port,
                enableSsl = smtp.EnableSsl,
                usernameConfigured = HasValue(smtp.Username),
                passwordConfigured = HasValue(smtp.Password),
                fromConfigured = HasValue(smtp.From)
            },
            siteUrlConfigured = HasValue(_configuration["SiteUrl"])
        });
    }

    private Dictionary<string, bool> GetFeatureFlags() =>
        typeof(MyFeatureFlags)
            .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(field => field.IsLiteral && !field.IsInitOnly && field.FieldType == typeof(string))
            .ToDictionary(
                field =>
                {
                    var name = (string)field.GetRawConstantValue()!;
                    return char.ToLowerInvariant(name[0]) + name[1..];
                },
                field => _configuration.IsFeatureEnabled((string)field.GetRawConstantValue()!));

    private static bool HasValue(string? value) => !string.IsNullOrWhiteSpace(value);
}
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MorWalPizVideo.Domain.Interfaces;
using MorWalPizVideo.Domain;
using MorWalPizVideo.Domain.Scenarios;
using MorWalPizVideo.Server.Services.Interfaces;
using MorWalPizVideo.ServerAPI.Services;

namespace MorWalPizVideo.BackOffice.Tests.Infrastructure;

public sealed class ServerApiWebApplicationFactory : WebApplicationFactory<MorWalPizVideo.ServerAPI.Program>
{
    private readonly bool enableSwagger;
    private readonly bool enableWorkshopCustomSupplyTypes;
    private readonly bool enablePublicAccountDeletion;

    public ServerApiWebApplicationFactory()
    {
    }

    internal ServerApiWebApplicationFactory(bool enableWorkshopCustomSupplyTypes)
        => this.enableWorkshopCustomSupplyTypes = enableWorkshopCustomSupplyTypes;

    private ServerApiWebApplicationFactory(
        bool enableSwagger,
        bool enableWorkshopCustomSupplyTypes,
        bool enablePublicAccountDeletion)
    {
        this.enableSwagger = enableSwagger;
        this.enableWorkshopCustomSupplyTypes = enableWorkshopCustomSupplyTypes;
        this.enablePublicAccountDeletion = enablePublicAccountDeletion;
    }

    public static ServerApiWebApplicationFactory CreateWithSwagger()
    {
        Environment.SetEnvironmentVariable("FeatureManagement__EnableSwagger", "true");
        return new(true, false, false);
    }

    public static ServerApiWebApplicationFactory CreateWithPublicAccountDeletion() => new(false, false, true);

    public YTChannelMockRepository? YTChannelRepository => Services.GetRequiredService<IYTChannelRepository>() as YTChannelMockRepository;
    public MatchMockRepository? MatchRepository => Services.GetRequiredService<IYouTubeContentRepository>() as MatchMockRepository;
    public QuickLinksMockRepository? QuickLinksRepository => Services.GetRequiredService<IQuickLinksRepository>() as QuickLinksMockRepository;
    public ChannelNewsMockRepository? ChannelNewsRepository => Services.GetRequiredService<IChannelNewsRepository>() as ChannelNewsMockRepository;
    public AskCampaignMockRepository? AskCampaignRepository => Services.GetRequiredService<IAskCampaignRepository>() as AskCampaignMockRepository;

    static ServerApiWebApplicationFactory()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Test");
        Environment.SetEnvironmentVariable("FeatureManagement__EnableMock", "true");
        Environment.SetEnvironmentVariable("FeatureManagement__EnableDev", "true");
        Environment.SetEnvironmentVariable("FeatureManagement__EnableSwagger", "false");
        Environment.SetEnvironmentVariable("FeatureManagement__EnableKeyVault", "false");
        Environment.SetEnvironmentVariable("FeatureManagement__EnableCache", "false");
        Environment.SetEnvironmentVariable("FeatureManagement__EnableOutputCache", "false");
        Environment.SetEnvironmentVariable("FeatureManagement__EnableCors", "false");
        Environment.SetEnvironmentVariable("PublicAccount__RegistrationRateLimit__PermitLimit", "1000");
        Environment.SetEnvironmentVariable("PublicAccount__LoginRateLimit__PermitLimit", "1000");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.UseSetting("JwtSettings:Secret", "test-only-signing-material-not-a-live-secret-123456");
        builder.UseSetting("JwtSettings:Issuer", "security-tests");
        builder.UseSetting("JwtSettings:Audience", "security-tests");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FeatureManagement:EnableMock"] = "true",
                ["FeatureManagement:EnableDev"] = "true",
                ["FeatureManagement:EnableSwagger"] = enableSwagger.ToString(),
                ["FeatureManagement:EnableKeyVault"] = "false",
                ["FeatureManagement:EnableCache"] = "false",
                ["FeatureManagement:EnableOutputCache"] = "false",
                ["FeatureManagement:EnableCors"] = "false",
                ["FeatureManagement:EnableWorkshopCustomSupplyTypes"] = enableWorkshopCustomSupplyTypes.ToString(),
                ["PublicAccount:RegistrationRateLimit:PermitLimit"] = "1000",
                ["PublicAccount:LoginRateLimit:PermitLimit"] = "1000",
                ["PublicAccount:Deletion:Enabled"] = enablePublicAccountDeletion.ToString(),
                ["PublicAccount:Deletion:TokenKey"] = enablePublicAccountDeletion
                    ? "test-account-deletion-token-key-is-long-enough-123"
                    : string.Empty,
                ["PublicAccount:Deletion:RetentionDays"] = "7",
                ["YouTubeChannelId"] = PrimaryScenario.ChannelId,
                ["PublicAccount:Mail:WorkshopOrigin"] = "https://workshop.morwalpiz.com",
                ["PublicAccount:Mail:PublicSiteOrigin"] = "https://morwalpiz.com"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRecaptchaService>();
            services.AddSingleton<IRecaptchaService, TestRecaptchaService>();
            services.RemoveAll<IAskModerationProvider>();
            services.AddScoped<IAskModerationProvider, UnavailableAskModerationProvider>();
        });
    }
}

public sealed class TestRecaptchaService : IRecaptchaService
{
    public Task<bool> VerifyAsync(string token, string remoteIp, string expectedAction, CancellationToken ct = default)
        => Task.FromResult(token == "valid-token");
}

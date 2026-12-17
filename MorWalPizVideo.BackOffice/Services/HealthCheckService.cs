using Microsoft.Extensions.Diagnostics.HealthChecks;
using MorWalPizVideo.Server.Utils;
using MorWalPizVideo.Domain;
using MorWalPizVideo.BackOffice.Configuration;
using MorWalPizVideo.Models.Configuration;
using MongoDB.Driver;
using System.Security.Authentication;

namespace MorWalPizVideo.BackOffice.Services;

public static class HealthCheckService
{
    public static IServiceCollection ConfigureHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        var enableMock = configuration.IsFeatureEnabled(MyFeatureFlags.EnableMock);
        var enableHangfire = configuration.IsFeatureEnabled(MyFeatureFlags.EnableHangFire);

        var healthChecksBuilder = services.AddHealthChecks();

        // Note: Basic liveness check ("self") is already added by AddServiceDefaults()
        // Avoiding duplicate registration to prevent MapHealthChecksCore conflicts

        if (!enableMock)
        {
            // MongoDB Health Check
            var dbConfig = configuration.GetSection("MorWalPizDatabase").Get<MorWalPizDatabaseSettings>();
            if (dbConfig != null)
            {
                healthChecksBuilder.AddMongoDb(
                    clientFactory: sp =>
                    {
                        MongoClientSettings settings = MongoClientSettings.FromUrl(new MongoUrl(dbConfig.ConnectionString));
                        settings.SslSettings = new SslSettings() { EnabledSslProtocols = SslProtocols.Tls12 };
                        return new MongoClient(settings);
                    },
                    name: "mongodb",
                    failureStatus: HealthStatus.Unhealthy,
                    tags: ["ready", "database"],
                    timeout: TimeSpan.FromSeconds(10));
            }

            // Azure OpenAI Health Check
            var azureConfig = configuration.GetSection("AzureConfig").Get<AzureConfig>();
            if (azureConfig?.OpenAi != null && !string.IsNullOrEmpty(azureConfig.OpenAi.OpenAiEndpoint))
            {
                var openAiHealthUri = new Uri(azureConfig.OpenAi.OpenAiEndpoint).GetLeftPart(UriPartial.Authority);
                healthChecksBuilder.AddUrlGroup(
                    new Uri(openAiHealthUri),
                    name: "azure-openai",
                    failureStatus: HealthStatus.Degraded,
                    tags: ["ready", "external"],
                    timeout: TimeSpan.FromSeconds(15));
            }

            // YouTube API Health Check
            healthChecksBuilder.AddUrlGroup(
                new Uri("https://www.googleapis.com/youtube/v3/"),
                name: "youtube-api",
                failureStatus: HealthStatus.Degraded,
                tags: ["ready", "external"],
                timeout: TimeSpan.FromSeconds(10));

            // MorWalPiz API Health Check
            var siteUrl = configuration["SiteUrl"];
            if (!string.IsNullOrEmpty(siteUrl))
            {
                healthChecksBuilder.AddUrlGroup(
                    new Uri($"{siteUrl}api/"),
                    name: "morwalpiz-api",
                    failureStatus: HealthStatus.Degraded,
                    tags: ["ready", "internal"],
                    timeout: TimeSpan.FromSeconds(10));
            }
        }
        else
        {
            // Mock mode health checks - always healthy
            healthChecksBuilder.AddCheck("mock-services", () =>
                HealthCheckResult.Healthy("Running in mock mode - all external dependencies are mocked"),
                ["ready", "mock"]);
        }

        if (enableHangfire)
        {
            var hangfireSettings = HangfireConfiguration.GetRequiredMongoSettings(configuration);
            healthChecksBuilder.AddMongoDb(
                clientFactory: serviceProvider => serviceProvider.GetRequiredService<IMongoClient>(),
                databaseNameFactory: _ => hangfireSettings.DatabaseName,
                name: "hangfire-mongodb",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready", "hangfire", "database"],
                timeout: TimeSpan.FromSeconds(10));

            // Hangfire processing health check
            healthChecksBuilder.AddHangfire(
                setup =>
                {
                    setup.MinimumAvailableServers = 1;
                },
                name: "hangfire-processing",
                failureStatus: HealthStatus.Degraded,
                tags: ["ready", "hangfire"],
                timeout: TimeSpan.FromSeconds(5));
        }

        var blobOptions = configuration.GetSection("BlobStorage").Get<BlobStorageOptions>() ?? new BlobStorageOptions();
        if (!enableMock && BlobStorageClientFactory.IsConfigured(blobOptions))
        {
            healthChecksBuilder.AddCheck<BlobStorageHealthCheck>(
                "blob-storage",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready", "storage"]);
        }

        // Feature Management Health Check
        healthChecksBuilder.AddCheck("feature-management", () =>
        {
            try
            {
                var featureEnabled = configuration.IsFeatureEnabled(MyFeatureFlags.EnableSwagger);
                return HealthCheckResult.Healthy("Feature management is working correctly");
            }
            catch (Exception ex)
            {
                return HealthCheckResult.Unhealthy("Feature management configuration error", ex);
            }
        }, ["startup", "configuration"]);

        return services;
    }
}

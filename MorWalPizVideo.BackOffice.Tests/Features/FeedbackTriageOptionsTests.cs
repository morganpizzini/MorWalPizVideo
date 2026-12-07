using Microsoft.Extensions.Configuration;
using MorWalPizVideo.BackOffice.Services;

namespace MorWalPizVideo.BackOffice.Tests.Features;

public sealed class FeedbackTriageOptionsTests
{
    [Fact]
    public void Binds_the_nested_recurrence_key_from_configuration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FeedbackTriage:Enabled"] = "true",
                ["FeedbackTriage:ActivationCutoffUtc"] = "2026-12-07T00:00:00Z",
                ["FeedbackTriage:AdminOrigin"] = "https://admin.example.test",
                ["FeedbackTriage:Recurrence:HmacKey"] = new string('k', 32),
                ["FeedbackTriage:Foundry:Endpoint"] = "https://foundry.example.test",
                ["FeedbackTriage:Foundry:DeploymentName"] = "decision-1-1-v1",
                ["FeedbackTriage:Foundry:ApiKey"] = "test-key",
                ["FeedbackTriage:GitHub:Owner"] = "owner",
                ["FeedbackTriage:GitHub:Repository"] = "repository",
                ["FeedbackTriage:GitHub:Token"] = "test-token"
            })
            .Build();

        var options = configuration.GetSection("FeedbackTriage").Get<FeedbackTriageOptions>();

        Assert.NotNull(options);
        Assert.Equal(new string('k', 32), options.Recurrence.HmacKey);
        options.Validate(mockMode: false);
    }

    [Fact]
    public void Rejects_a_non_utc_activation_cutoff()
    {
        var options = new FeedbackTriageOptions
        {
            Enabled = true,
            ActivationCutoffUtc = new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.FromHours(1)),
            AdminOrigin = "https://admin.example.test",
            Recurrence = new FeedbackTriageOptions.RecurrenceOptions { HmacKey = new string('k', 32) },
            Foundry = new FeedbackTriageOptions.FoundryOptions
            {
                Endpoint = "https://foundry.example.test",
                DeploymentName = "decision-1-1-v1",
                ApiKey = "test-key"
            },
            GitHub = new FeedbackTriageOptions.GitHubOptions
            {
                Owner = "owner",
                Repository = "repository",
                Token = "test-token"
            }
        };

        Assert.Throws<InvalidOperationException>(() => options.Validate(mockMode: false));
    }
}

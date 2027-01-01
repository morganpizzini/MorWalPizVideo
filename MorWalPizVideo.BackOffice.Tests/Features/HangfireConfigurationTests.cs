using System.Net;
using System.Security.Claims;
using Hangfire;
using Hangfire.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MorWalPizVideo.BackOffice.Authentication;
using MorWalPizVideo.BackOffice.Configuration;
using MorWalPizVideo.BackOffice.Jobs;
using MorWalPizVideo.BackOffice.Tests.Infrastructure;
using MorWalPizVideo.Domain.Security;
using MorWalPizVideo.Models.Constraints;
using MorWalPizVideo.Models.Models;

namespace MorWalPizVideo.BackOffice.Tests.Features;

[Trait("Category", "TestGroup:BackOffice")]
public sealed class HangfireConfigurationTests : IClassFixture<BackOfficeWebApplicationFactory>
{
  private readonly BackOfficeWebApplicationFactory _factory;

  public HangfireConfigurationTests(BackOfficeWebApplicationFactory factory)
  {
    _factory = factory;
  }

  [Fact]
  public async Task Disabled_mode_has_no_dashboard_or_hangfire_health_probes()
  {
    using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
      AllowAutoRedirect = false
    });

    using var dashboardResponse = await client.GetAsync("/hangfire");
    Assert.Equal(HttpStatusCode.NotFound, dashboardResponse.StatusCode);

    var healthOptions = _factory.Services
        .GetRequiredService<IOptions<HealthCheckServiceOptions>>()
        .Value;
    Assert.DoesNotContain(healthOptions.Registrations, registration =>
        registration.Name.Contains("hangfire", StringComparison.OrdinalIgnoreCase));
    Assert.Null(_factory.Services.GetService<IBackgroundJobClient>());
    Assert.Null(_factory.Services.GetService<JobStorage>());
    Assert.DoesNotContain(
        _factory.Services.GetServices<IHostedService>(),
        service => service.GetType().Name.Contains("BackgroundJobServer", StringComparison.OrdinalIgnoreCase));
  }

  [Fact]
  public void Enabled_mode_without_mongo_connection_fails_fast()
  {
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
          ["ConnectionStrings:HangfireMongo"] = "",
          ["Hangfire:DatabaseName"] = "hangfire"
        })
        .Build();

    var exception = Assert.Throws<InvalidOperationException>(() =>
        HangfireConfiguration.GetRequiredMongoSettings(configuration));

    Assert.Contains("ConnectionStrings:HangfireMongo", exception.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void Enabled_mode_without_mongo_database_name_fails_fast()
  {
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
          ["ConnectionStrings:HangfireMongo"] = "mongodb://example.invalid"
        })
        .Build();

    var exception = Assert.Throws<InvalidOperationException>(() =>
        HangfireConfiguration.GetRequiredMongoSettings(configuration));

    Assert.Contains("Hangfire:DatabaseName", exception.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void Mongo_settings_use_the_configured_separate_database()
  {
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
          ["ConnectionStrings:HangfireMongo"] = "mongodb://example.invalid",
          ["Hangfire:DatabaseName"] = "hangfire-jobs"
        })
        .Build();

    var settings = HangfireConfiguration.GetRequiredMongoSettings(configuration);

    Assert.Equal("mongodb://example.invalid", settings.ConnectionString);
    Assert.Equal("hangfire-jobs", settings.DatabaseName);
  }

  [Fact]
  public void Hangfire_test_mode_is_safe_by_default_and_can_be_explicitly_disabled()
  {
    var testModeConfiguration = new ConfigurationBuilder().Build();
    var productionModeConfiguration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
          ["Hangfire:TestMode"] = "false"
        })
        .Build();

    Assert.True(HangfireConfiguration.IsTestMode(testModeConfiguration));
    Assert.False(HangfireConfiguration.IsTestMode(productionModeConfiguration));
  }

  [Fact]
  public void Test_mode_registers_jobs_through_the_injected_manager()
  {
    var recurringJobManager = new RecordingRecurringJobManager();
    var configuration = new ConfigurationBuilder().Build();

    HangfireRecurringJobRegistration.Register(
        recurringJobManager,
        configuration,
        testMode: true,
        enableFeedbackTriage: false);

    var scheduledJob = Assert.Single(recurringJobManager.ScheduledJobs);
    Assert.Equal(HangfireStorageTestJob.JobId, scheduledJob.RecurringJobId);
    Assert.Equal(typeof(HangfireStorageTestJob), scheduledJob.Job.Type);
    Assert.Equal(HangfireStorageTestJob.CronSchedule, scheduledJob.CronExpression);
    Assert.Contains("news-job", recurringJobManager.RemovedJobs);
    Assert.Contains("feedback-report-ai-triage", recurringJobManager.RemovedJobs);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Public_account_deletion_schedule_is_gated_by_its_feature_flag(bool enabled)
  {
    var recurringJobManager = new RecordingRecurringJobManager();
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
          ["PublicAccount:Deletion:Enabled"] = enabled.ToString()
        })
        .Build();

    HangfireRecurringJobRegistration.Register(
        recurringJobManager,
        configuration,
        testMode: false,
        enableFeedbackTriage: false);

    if (enabled)
    {
      var job = Assert.Single(recurringJobManager.ScheduledJobs,
          item => item.RecurringJobId == PublicAccountDeletionJob.JobId);
      Assert.Equal(typeof(PublicAccountDeletionJob), job.Job.Type);
      Assert.Equal(PublicAccountDeletionJob.DefaultCronSchedule, job.CronExpression);
    }
    else
    {
      Assert.Contains(PublicAccountDeletionJob.JobId, recurringJobManager.RemovedJobs);
    }
  }

  [Fact]
  public void Checked_in_defaults_keep_hangfire_disabled_and_preserve_recurring_schedules()
  {
    Assert.False(_factory.Services.GetRequiredService<IConfiguration>()
        .GetValue<bool>("FeatureManagement:EnableHangFire"));
    Assert.Equal("news-job", NewsJobs.JobId);
    Assert.Equal("0 18 * * 0", NewsJobs.CronSchedule);
    Assert.Equal("youtube-sync-job", YouTubeSyncJob.JobId);
    Assert.Equal("YouTubeSyncCron", YouTubeSyncJob.CronConfigurationKey);
    Assert.Equal("0 3 * * *", YouTubeSyncJob.DefaultCronSchedule);
  }

  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public async Task Dashboard_requires_authenticated_admin_group(
      bool authenticated,
      bool hasAdminGroup)
  {
    var userId = Guid.NewGuid().ToString("N");
    var identity = new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, userId)],
        authenticated ? "Test" : null);
    var principal = new ClaimsPrincipal(identity);

    var resolver = new TestUserAccessResolver(hasAdminGroup, userId);
    var result = await HangfireAdminAuthorizationFilter.IsAdminAsync(principal, resolver);

    Assert.Equal(authenticated && hasAdminGroup, result);
  }

  [Fact]
  public async Task Dashboard_rejects_an_impersonated_admin_principal()
  {
    var userId = Guid.NewGuid().ToString("N");
    var identity = new ClaimsIdentity(
        [
          new Claim(ClaimTypes.NameIdentifier, "actor-user"),
          new Claim("target_user_id", userId),
          new Claim("impersonation", "true")
        ],
        "Test");
    var principal = new ClaimsPrincipal(identity);

    var resolver = new TestUserAccessResolver(hasAdminGroup: true, expectedUserId: userId);
    var result = await HangfireAdminAuthorizationFilter.IsAdminAsync(principal, resolver);

    Assert.False(result);
  }

  private sealed class TestUserAccessResolver(bool hasAdminGroup, string expectedUserId) : IUserAccessResolver
  {
    public Task<UserAccessProfile?> ResolveAsync(string userId)
    {
      if (!string.Equals(userId, expectedUserId, StringComparison.Ordinal))
      {
        return Task.FromResult<UserAccessProfile?>(null);
      }

      var groups = hasAdminGroup
          ? new HashSet<string>([AuthorizationGroupCodes.Admin], StringComparer.OrdinalIgnoreCase)
          : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

      var profile = new UserAccessProfile(
          new User { Id = userId, IsActive = true },
          groups,
          new HashSet<string>(StringComparer.OrdinalIgnoreCase),
          new HashSet<string>(StringComparer.OrdinalIgnoreCase));

      return Task.FromResult<UserAccessProfile?>(profile);
    }
  }


  private sealed class RecordingRecurringJobManager : IRecurringJobManager
  {
    public List<(string RecurringJobId, Job Job, string CronExpression)> ScheduledJobs { get; } = [];
    public List<string> RemovedJobs { get; } = [];

    public void AddOrUpdate(
        string recurringJobId,
        Job job,
        string cronExpression,
        RecurringJobOptions options) =>
        ScheduledJobs.Add((recurringJobId, job, cronExpression));

    public void RemoveIfExists(string recurringJobId) =>
        RemovedJobs.Add(recurringJobId);

    public void Trigger(string recurringJobId) =>
        throw new NotSupportedException();
  }
}
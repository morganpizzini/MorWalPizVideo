namespace MorWalPizVideo.BackOffice.Configuration;

public static class HangfireConfiguration
{
  public static HangfireMongoSettings GetRequiredMongoSettings(IConfiguration configuration)
  {
    var connectionString = configuration.GetConnectionString("HangfireMongo");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
      throw new InvalidOperationException(
          "FeatureManagement:EnableHangFire requires ConnectionStrings:HangfireMongo.");
    }

    var databaseName = configuration["Hangfire:DatabaseName"];
    if (string.IsNullOrWhiteSpace(databaseName))
    {
      throw new InvalidOperationException(
          "FeatureManagement:EnableHangFire requires Hangfire:DatabaseName.");
    }

    return new HangfireMongoSettings(connectionString, databaseName);
  }

  public static bool IsTestMode(IConfiguration configuration) =>
      configuration.GetValue("Hangfire:TestMode", true);
}

public sealed record HangfireMongoSettings(string ConnectionString, string DatabaseName);
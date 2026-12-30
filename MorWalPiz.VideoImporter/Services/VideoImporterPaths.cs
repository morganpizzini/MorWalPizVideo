using System.IO;

namespace MorWalPiz.VideoImporter.Services;

public static class VideoImporterPaths
{
    private const string ApplicationDataDirectoryName = "MorWalPiz.VideoImporter";

    public static string GetDataDirectory(
        string? environmentName = null,
        string? localApplicationDataPath = null)
    {
        var localApplicationData = localApplicationDataPath
            ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApplicationData))
            throw new InvalidOperationException("The per-user application data directory is unavailable.");

        var directory = Path.Combine(localApplicationData, ApplicationDataDirectoryName);
        environmentName ??= Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");

        return string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(directory, "Development")
            : directory;
    }

    public static string GetDatabasePath(
        string? environmentName = null,
        string? localApplicationDataPath = null) =>
        Path.Combine(GetDataDirectory(environmentName, localApplicationDataPath), "VideoImporter.db");

    public static string GetTenantSettingsPath(
        string? environmentName = null,
        string? localApplicationDataPath = null) =>
        Path.Combine(GetDataDirectory(environmentName, localApplicationDataPath), "tenant-settings.json");
}

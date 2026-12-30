using System.IO;
using System.Text.Json;
using MorWalPiz.VideoImporter.Services;
using Xunit;

namespace MorWalPiz.VideoImporter.Tests;

public sealed class VideoImporterPathTests
{
    [Fact]
    public void Development_data_directory_is_separate_from_installed_user_data()
    {
        var localApplicationData = Path.Combine(Path.GetTempPath(), "importer-path-test");

        Assert.Equal(
            Path.Combine(localApplicationData, "MorWalPiz.VideoImporter"),
            VideoImporterPaths.GetDataDirectory("Production", localApplicationData));
        Assert.Equal(
            Path.Combine(localApplicationData, "MorWalPiz.VideoImporter", "Development"),
            VideoImporterPaths.GetDataDirectory("Development", localApplicationData));
    }

    [Fact]
    public void Tenant_selection_persists_at_its_explicit_path()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"importer-tenant-{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(directory, "tenant-settings.json");

        try
        {
            var tenantContext = new TenantContext(settingsPath);
            tenantContext.SetCurrentTenant(2, "ShootingIta");

            var reopened = new TenantContext(settingsPath);

            Assert.Equal(2, reopened.CurrentTenantId);
            Assert.Equal("ShootingIta", reopened.CurrentTenantName);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Tenant_selection_is_not_changed_when_persistence_fails()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"importer-tenant-blocked-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var blockingFile = Path.Combine(directory, "not-a-directory");
        File.WriteAllText(blockingFile, string.Empty);

        try
        {
            var tenantContext = new TenantContext(Path.Combine(blockingFile, "tenant-settings.json"));
            var tenantChanged = false;
            tenantContext.TenantChanged += (_, _) => tenantChanged = true;

            Assert.Throws<IOException>(() => tenantContext.SetCurrentTenant(2, "ShootingIta"));

            Assert.Equal(1, tenantContext.CurrentTenantId);
            Assert.Equal("MorWalPiz", tenantContext.CurrentTenantName);
            Assert.False(tenantChanged);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Tenant_selection_rejects_invalid_persisted_json()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"importer-tenant-invalid-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var settingsPath = Path.Combine(directory, "tenant-settings.json");

        try
        {
            File.WriteAllText(settingsPath, "{");

            Assert.Throws<JsonException>(() => new TenantContext(settingsPath));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}

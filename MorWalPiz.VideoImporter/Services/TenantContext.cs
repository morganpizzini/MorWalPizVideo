using System.IO;
using System.Text.Json;

namespace MorWalPiz.VideoImporter.Services
{
    public class TenantContext : ITenantContext
    {
        private readonly string _settingsFilePath;
        private int _currentTenantId = 1; // Default tenant ID
        private string _currentTenantName = "MorWalPiz";

        public int CurrentTenantId => _currentTenantId;
        public string CurrentTenantName => _currentTenantName;

        public event EventHandler<TenantChangedEventArgs> TenantChanged;

        public TenantContext()
            : this(VideoImporterPaths.GetTenantSettingsPath())
        {
        }

        public TenantContext(string settingsFilePath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(settingsFilePath);
            _settingsFilePath = Path.GetFullPath(settingsFilePath);
            LoadSettings();
        }

        public void SetCurrentTenant(int tenantId, string tenantName)
        {
            if (_currentTenantId != tenantId)
            {
                SaveSettings(tenantId, tenantName);
                _currentTenantId = tenantId;
                _currentTenantName = tenantName;
                TenantChanged?.Invoke(this, new TenantChangedEventArgs(tenantId, tenantName));
            }
        }

        private void LoadSettings()
        {
            string json;
            try
            {
                json = File.ReadAllText(_settingsFilePath);
            }
            catch (FileNotFoundException)
            {
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }

            var settings = JsonSerializer.Deserialize<TenantSettings>(json)
                ?? throw new InvalidDataException("The saved tenant settings are empty or invalid.");
            _currentTenantId = settings.CurrentTenantId;
            _currentTenantName = settings.CurrentTenantName ?? "MorWalPiz";
        }

        private void SaveSettings(int tenantId, string tenantName)
        {
            var directory = Path.GetDirectoryName(_settingsFilePath)!;
            Directory.CreateDirectory(directory);
            var settings = new TenantSettings
            {
                CurrentTenantId = tenantId,
                CurrentTenantName = tenantName
            };
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_settingsFilePath, json);
        }

        private class TenantSettings
        {
            public int CurrentTenantId { get; set; }
            public string CurrentTenantName { get; set; } = string.Empty;
        }
    }
}

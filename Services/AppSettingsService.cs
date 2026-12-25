using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace CustomPlantClassTemplateCreator.Services;

public sealed class AppSettingsService
{
    private readonly string _settingsPath;

    public AppSettingsService()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            throw new InvalidOperationException("The local application data folder is unavailable.");
        }

        _settingsPath = Path.Combine(localAppData, "CustomPlantClassTemplateCreator", "settings.json");
    }

    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
        {
            return new AppSettings { TargetDirectory = AppContext.BaseDirectory };
        }

        try
        {
            var settings = JsonSerializer.Deserialize<CachedSettings>(File.ReadAllText(_settingsPath));
            if (settings is null)
            {
                throw new InvalidDataException("The cached settings file is empty or invalid.");
            }

            return new AppSettings
            {
                AssetBundlePath = settings.AssetBundlePath ?? string.Empty,
                ProjectName = settings.ProjectName ?? string.Empty,
                TargetDirectory = string.IsNullOrWhiteSpace(settings.TargetDirectory)
                    ? AppContext.BaseDirectory
                    : settings.TargetDirectory,
                IsSettingsSidebarExpanded = settings.IsSettingsSidebarExpanded
            };
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The cached settings file contains invalid JSON.", exception);
        }
    }

    public void Save(AppSettings settings)
    {
        var settingsDirectory = Path.GetDirectoryName(_settingsPath)
            ?? throw new InvalidOperationException("The cached settings directory is invalid.");
        Directory.CreateDirectory(settingsDirectory);

        var contents = JsonSerializer.Serialize(
            settings,
            new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_settingsPath, contents, new UTF8Encoding(false));
    }

    private sealed class CachedSettings
    {
        public CachedSettings()
        {
        }

        public string? AssetBundlePath { get; set; }

        public string? ProjectName { get; set; }

        public string? TargetDirectory { get; set; }

        public bool IsSettingsSidebarExpanded { get; set; } = true;
    }
}

public sealed class AppSettings
{
    public string AssetBundlePath { get; set; } = string.Empty;

    public string ProjectName { get; set; } = string.Empty;

    public string TargetDirectory { get; set; } = AppContext.BaseDirectory;

    public bool IsSettingsSidebarExpanded { get; set; } = true;
}

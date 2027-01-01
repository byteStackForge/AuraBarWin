using System.IO;
using System.Text.Json;
using AuraBarWin.Core;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.App.Services;

public sealed class AppSettingsStore
{
    private readonly string _dataDirectory;
    private readonly string _portableFilePath;
    private readonly string _localFilePath;
    private readonly string _profilesFilePath;
    private readonly IStartupRegistrationService _startupService;

    public PortableSettingsSnapshot Portable { get; private set; }
    public LocalMachineSettings Local { get; private set; }
    public SettingsProfileLibrary ProfileLibrary { get; private set; }

    public event Action? SettingsChanged;

    public AppSettingsStore(IStartupRegistrationService startupService, string? dataDirectory = null)
    {
        _startupService = startupService;
        _dataDirectory = dataDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppMetadata.AppName);
        Directory.CreateDirectory(_dataDirectory);

        _portableFilePath = Path.Combine(_dataDirectory, "settings.json");
        _localFilePath = Path.Combine(_dataDirectory, "local-state.json");
        _profilesFilePath = Path.Combine(_dataDirectory, "profiles.json");

        Portable = NormalizePortableSettings(LoadJsonOrDefault(_portableFilePath, PortableSettingsSnapshot.CreateDefault));
        Local = LoadJsonOrDefault(_localFilePath, () => new LocalMachineSettings()) with
        {
            LaunchAtLogin = _startupService.IsEnabled(),
        };
        ProfileLibrary = LoadProfiles();
    }

    public void UpdatePortable(Func<PortableSettingsSnapshot, PortableSettingsSnapshot> mutator)
    {
        Portable = mutator(Portable);
        SaveJson(_portableFilePath, Portable);
        SettingsChanged?.Invoke();
    }

    public void UpdateLocal(Func<LocalMachineSettings, LocalMachineSettings> mutator)
    {
        var next = mutator(Local);
        if (next.LaunchAtLogin != Local.LaunchAtLogin)
        {
            _startupService.SetEnabled(next.LaunchAtLogin);
        }

        Local = next;
        SaveJson(_localFilePath, Local);
        SettingsChanged?.Invoke();
    }

    public SettingsProfile SaveCurrentAsProfile(string name)
    {
        var profile = ProfileLibrary.SaveNewProfile(name, Portable);
        SaveProfiles();
        SettingsChanged?.Invoke();
        return profile;
    }

    public void ApplyProfile(Guid profileId)
    {
        var profile = ProfileLibrary.ActivateProfile(profileId);
        Portable = profile.Snapshot;
        SaveJson(_portableFilePath, Portable);
        SaveProfiles();
        SettingsChanged?.Invoke();
    }

    public void DeleteProfile(Guid profileId)
    {
        ProfileLibrary.DeleteProfile(profileId);
        SaveProfiles();
        SettingsChanged?.Invoke();
    }

    public void ExportToFile(string filePath)
    {
        var document = SettingsTransferDocument.CreateFrom(Portable);
        File.WriteAllText(filePath, document.ToJson());
    }

    public SettingsProfile ImportFromFile(string filePath, string profileName)
    {
        var json = File.ReadAllText(filePath);
        var document = SettingsTransferDocument.FromJson(json);
        var profile = ProfileLibrary.ImportDocumentAsProfile(profileName, document);
        Portable = profile.Snapshot;
        SaveJson(_portableFilePath, Portable);
        SaveProfiles();
        SettingsChanged?.Invoke();
        return profile;
    }

    private SettingsProfileLibrary LoadProfiles()
    {
        if (!File.Exists(_profilesFilePath))
        {
            return new SettingsProfileLibrary();
        }

        try
        {
            return SettingsProfileLibrary.FromJson(File.ReadAllText(_profilesFilePath));
        }
        catch
        {
            return new SettingsProfileLibrary();
        }
    }

    private void SaveProfiles()
    {
        File.WriteAllText(_profilesFilePath, ProfileLibrary.ToJson());
    }

    private static T LoadJsonOrDefault<T>(string path, Func<T> fallback)
    {
        if (!File.Exists(path))
        {
            return fallback();
        }

        try
        {
            var result = JsonSerializer.Deserialize<T>(File.ReadAllText(path), SettingsTransferDocument.SerializerOptions);
            return result is null ? fallback() : result;
        }
        catch
        {
            return fallback();
        }
    }

    private static PortableSettingsSnapshot NormalizePortableSettings(PortableSettingsSnapshot snapshot)
    {
        var columns = snapshot.MonitorBar.Columns.ToList();
        foreach (var defaultColumn in TaskbarMonitorBarSettings.CreateDefaultColumns())
        {
            if (columns.All(column => column.ColumnId != defaultColumn.ColumnId))
            {
                columns.Add(defaultColumn);
            }
        }

        return snapshot with
        {
            MonitorBar = snapshot.MonitorBar with
            {
                Columns = columns,
                ClickAction = snapshot.MonitorBar.ClickAction == MonitorBarClickAction.OpenBrightnessPopup
                    ? MonitorBarClickAction.None
                    : snapshot.MonitorBar.ClickAction,
            },
        };
    }

    private static void SaveJson<T>(string path, T value)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(value, SettingsTransferDocument.SerializerOptions));
    }
}

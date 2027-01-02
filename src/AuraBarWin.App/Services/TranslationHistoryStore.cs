using System.IO;
using System.Text.Json;
using AuraBarWin.Core;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Translation;

namespace AuraBarWin.App.Services;

public sealed class TranslationHistoryStore
{
    private readonly string _historyPath;
    private readonly List<TranslationHistoryRecord> _records = [];
    private readonly object _sync = new();

    public event Action? HistoryChanged;

    public TranslationHistoryStore(string? baseDirectory = null)
    {
        var dir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppMetadata.AppName,
            "translation");
        Directory.CreateDirectory(dir);
        _historyPath = Path.Combine(dir, "history.json");
        Load();
    }

    public IReadOnlyList<TranslationHistoryRecord> GetSnapshot()
    {
        lock (_sync)
        {
            return _records.ToList();
        }
    }

    public void Record(TranslationHistoryRecord entry, int maxCount)
    {
        lock (_sync)
        {
            _records.RemoveAll(item =>
                string.Equals(item.QueryText, entry.QueryText, StringComparison.Ordinal) &&
                string.Equals(item.TargetLanguage, entry.TargetLanguage, StringComparison.OrdinalIgnoreCase));
            _records.Insert(0, entry);
            var limit = Math.Clamp(maxCount, 10, 1000);
            if (_records.Count > limit)
            {
                _records.RemoveRange(limit, _records.Count - limit);
            }

            SaveUnsafe();
        }

        HistoryChanged?.Invoke();
    }

    public void Delete(string id)
    {
        lock (_sync)
        {
            if (_records.RemoveAll(item => item.Id == id) == 0)
            {
                return;
            }

            SaveUnsafe();
        }

        HistoryChanged?.Invoke();
    }

    public void Clear()
    {
        lock (_sync)
        {
            _records.Clear();
            SaveUnsafe();
        }

        HistoryChanged?.Invoke();
    }

    private void Load()
    {
        if (!File.Exists(_historyPath))
        {
            return;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<List<TranslationHistoryRecord>>(
                File.ReadAllText(_historyPath),
                SettingsTransferDocument.SerializerOptions);
            if (loaded is not null)
            {
                _records.Clear();
                _records.AddRange(loaded);
            }
        }
        catch
        {
        }
    }

    private void SaveUnsafe()
    {
        try
        {
            var temp = _historyPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_records, SettingsTransferDocument.SerializerOptions));
            File.Move(temp, _historyPath, overwrite: true);
        }
        catch
        {
        }
    }
}

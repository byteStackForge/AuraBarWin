using System.IO;
using System.IO.Compression;
using System.Text.Json;
using AuraBarWin.Core;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.App.Services;

public sealed class ClipboardHistoryStore
{
    private readonly string _baseDir;
    private readonly string _historyPath;
    private readonly string _imagesDir;
    private readonly List<ClipboardItem> _items = [];
    private readonly object _sync = new();

    public event Action? HistoryChanged;

    public ClipboardHistoryStore(string? baseDirectory = null)
    {
        _baseDir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppMetadata.AppName,
            "clipboard");
        _imagesDir = Path.Combine(_baseDir, "images");
        Directory.CreateDirectory(_baseDir);
        Directory.CreateDirectory(_imagesDir);
        _historyPath = Path.Combine(_baseDir, "history.json");
        Load();
    }

    public string BaseDirectory => _baseDir;
    public string ImagesDirectory => _imagesDir;

    public IReadOnlyList<ClipboardItem> GetSnapshot()
    {
        lock (_sync)
        {
            return _items.ToList();
        }
    }

    public ClipboardItem AddOrBump(ClipboardItem captured, ClipboardSettings settings)
    {
        ClipboardItem result;
        List<ClipboardItem> removed;
        lock (_sync)
        {
            var now = DateTimeOffset.UtcNow;
            var existingIdx = _items.FindIndex(item => string.Equals(item.ContentHash, captured.ContentHash, StringComparison.Ordinal));
            if (existingIdx >= 0)
            {
                var existing = _items[existingIdx];
                result = existing with
                {
                    LastUsedAtUtc = now,
                    SourceAppName = string.IsNullOrWhiteSpace(captured.SourceAppName) ? existing.SourceAppName : captured.SourceAppName,
                    SourceProcessName = string.IsNullOrWhiteSpace(captured.SourceProcessName) ? existing.SourceProcessName : captured.SourceProcessName,
                    SourceExecutablePath = captured.SourceExecutablePath ?? existing.SourceExecutablePath,
                };
                _items.RemoveAt(existingIdx);
                _items.Insert(0, result);
            }
            else
            {
                result = captured with { CreatedAtUtc = now, LastUsedAtUtc = now };
                _items.Insert(0, result);
            }

            var (kept, pruned) = ClipboardHistoryPolicy.Prune(_items, settings, now);
            _items.Clear();
            _items.AddRange(kept);
            removed = pruned;
            SaveUnsafe();
        }

        CleanupImageFiles(removed);
        HistoryChanged?.Invoke();
        return result;
    }

    public void TouchItem(string itemId)
    {
        lock (_sync)
        {
            var idx = _items.FindIndex(item => item.Id == itemId);
            if (idx < 0) return;
            var updated = _items[idx] with { LastUsedAtUtc = DateTimeOffset.UtcNow };
            _items.RemoveAt(idx);
            _items.Insert(0, updated);
            SaveUnsafe();
        }

        HistoryChanged?.Invoke();
    }

    public void UpdateItem(string itemId, Func<ClipboardItem, ClipboardItem> mutator)
    {
        lock (_sync)
        {
            var idx = _items.FindIndex(item => item.Id == itemId);
            if (idx < 0) return;
            _items[idx] = mutator(_items[idx]);
            SaveUnsafe();
        }

        HistoryChanged?.Invoke();
    }

    public void DeleteItem(string itemId)
    {
        ClipboardItem? removed = null;
        lock (_sync)
        {
            var idx = _items.FindIndex(item => item.Id == itemId);
            if (idx < 0) return;
            removed = _items[idx];
            _items.RemoveAt(idx);
            SaveUnsafe();
        }

        if (removed is not null)
        {
            CleanupImageFiles([removed]);
        }

        HistoryChanged?.Invoke();
    }

    public void ClearGroup(string groupKey, bool keepFavorites)
    {
        List<ClipboardItem> removed;
        lock (_sync)
        {
            removed = _items.Where(item =>
                ClipboardHistoryPolicy.MatchesGroup(item, groupKey) &&
                (!keepFavorites || (!item.IsFavorite && !item.IsPinned))).ToList();
            foreach (var item in removed)
            {
                _items.Remove(item);
            }

            SaveUnsafe();
        }

        CleanupImageFiles(removed);
        HistoryChanged?.Invoke();
    }

    public void ApplyRetentionPolicy(ClipboardSettings settings)
    {
        List<ClipboardItem> removed;
        lock (_sync)
        {
            var (kept, pruned) = ClipboardHistoryPolicy.Prune(_items, settings, DateTimeOffset.UtcNow);
            if (pruned.Count == 0)
            {
                return;
            }

            _items.Clear();
            _items.AddRange(kept);
            removed = pruned;
            SaveUnsafe();
        }

        CleanupImageFiles(removed);
        HistoryChanged?.Invoke();
    }

    public long ComputeTotalDiskUsageBytes()
    {
        long total = 0;
        try
        {
            if (File.Exists(_historyPath))
            {
                total += new FileInfo(_historyPath).Length;
            }

            if (Directory.Exists(_imagesDir))
            {
                foreach (var file in Directory.EnumerateFiles(_imagesDir))
                {
                    total += new FileInfo(file).Length;
                }
            }
        }
        catch
        {
        }

        return total;
    }

    public void ExportBackupZip(string zipPath, ClipboardSettings settings, bool includeHistory, bool includeSettings)
    {
        var manifest = new ClipboardBackupManifest
        {
            ExportedAtUtc = DateTimeOffset.UtcNow,
            Settings = includeSettings ? settings : null,
            HistoryItems = includeHistory ? GetSnapshot().ToList() : [],
        };

        if (File.Exists(zipPath))
        {
            File.Delete(zipPath);
        }

        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        var manifestEntry = archive.CreateEntry("manifest.json");
        using (var writer = new StreamWriter(manifestEntry.Open()))
        {
            writer.Write(JsonSerializer.Serialize(manifest, SettingsTransferDocument.SerializerOptions));
        }

        if (includeHistory && Directory.Exists(_imagesDir))
        {
            var referenced = manifest.HistoryItems
                .Select(item => item.ImageRelativePath)
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var rel in referenced)
            {
                var full = Path.Combine(_imagesDir, rel!);
                if (File.Exists(full))
                {
                    archive.CreateEntryFromFile(full, $"images/{rel}");
                }
            }
        }
    }

    public ClipboardSettings? ImportBackupZip(string zipPath, bool importHistory, bool importSettings)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var manifestEntry = archive.GetEntry("manifest.json")
                            ?? throw new InvalidOperationException("备份文件缺少 manifest.json。");
        ClipboardBackupManifest? manifest;
        using (var reader = new StreamReader(manifestEntry.Open()))
        {
            manifest = JsonSerializer.Deserialize<ClipboardBackupManifest>(reader.ReadToEnd(), SettingsTransferDocument.SerializerOptions);
        }

        if (manifest is null)
        {
            throw new InvalidOperationException("无法解析剪贴板备份清单。");
        }

        if (importHistory && manifest.HistoryItems.Count > 0)
        {
            foreach (var entry in archive.Entries)
            {
                if (!entry.FullName.StartsWith("images/", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(entry.Name))
                {
                    continue;
                }

                var dest = Path.Combine(_imagesDir, entry.Name);
                entry.ExtractToFile(dest, overwrite: true);
            }

            lock (_sync)
            {
                var existingHashes = _items.Select(item => item.ContentHash).ToHashSet(StringComparer.Ordinal);
                foreach (var item in manifest.HistoryItems)
                {
                    if (existingHashes.Add(item.ContentHash))
                    {
                        _items.Add(item);
                    }
                }

                _items.Sort((a, b) => b.LastUsedAtUtc.CompareTo(a.LastUsedAtUtc));
                SaveUnsafe();
            }

            HistoryChanged?.Invoke();
        }

        return importSettings ? manifest.Settings : null;
    }

    private void Load()
    {
        if (!File.Exists(_historyPath))
        {
            return;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<List<ClipboardItem>>(File.ReadAllText(_historyPath), SettingsTransferDocument.SerializerOptions);
            if (loaded is not null)
            {
                _items.Clear();
                _items.AddRange(loaded);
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
            File.WriteAllText(temp, JsonSerializer.Serialize(_items, SettingsTransferDocument.SerializerOptions));
            File.Move(temp, _historyPath, overwrite: true);
        }
        catch
        {
        }
    }

    private void CleanupImageFiles(IEnumerable<ClipboardItem> removed)
    {
        HashSet<string> stillUsed;
        lock (_sync)
        {
            stillUsed = _items
                .Where(item => !string.IsNullOrWhiteSpace(item.ImageRelativePath))
                .Select(item => item.ImageRelativePath!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        foreach (var item in removed)
        {
            if (string.IsNullOrWhiteSpace(item.ImageRelativePath) || stillUsed.Contains(item.ImageRelativePath))
            {
                continue;
            }

            try
            {
                var full = Path.Combine(_imagesDir, item.ImageRelativePath);
                if (File.Exists(full))
                {
                    File.Delete(full);
                }
            }
            catch
            {
            }
        }
    }
}

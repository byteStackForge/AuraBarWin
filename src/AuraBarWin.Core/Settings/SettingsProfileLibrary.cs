using System.Text.Json;

namespace AuraBarWin.Core.Settings;

public sealed record SettingsProfile
{
    public const int MaximumNameLength = 60;

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public PortableSettingsSnapshot Snapshot { get; init; } = PortableSettingsSnapshot.CreateDefault();

    public static string NormalizeName(string rawName)
    {
        var normalized = (rawName ?? string.Empty).Trim();
        if (normalized.Length == 0 || normalized.Length > MaximumNameLength)
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.InvalidProfileName, "Profile name must be 1–60 characters.");
        }

        return normalized;
    }
}

public sealed class SettingsProfileLibrary
{
    public const int CurrentSchemaVersion = 1;
    public const int MaximumProfileCount = 50;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public Guid? ActiveProfileId { get; private set; }
    public List<SettingsProfile> Profiles { get; init; } = [];

    public SettingsProfile SaveNewProfile(string rawName, PortableSettingsSnapshot snapshot, DateTimeOffset? nowUtc = null)
    {
        if (Profiles.Count >= MaximumProfileCount)
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.TooManyProfiles, "Profile limit reached.");
        }

        var name = SettingsProfile.NormalizeName(rawName);
        EnsureUniqueName(name, excludeId: null);

        var timestamp = nowUtc ?? DateTimeOffset.UtcNow;
        var profile = new SettingsProfile
        {
            Id = Guid.NewGuid(),
            Name = name,
            CreatedAtUtc = timestamp,
            UpdatedAtUtc = timestamp,
            Snapshot = snapshot,
        };

        Profiles.Insert(0, profile);
        ActiveProfileId = profile.Id;
        return profile;
    }

    public SettingsProfile ActivateProfile(Guid profileId, DateTimeOffset? nowUtc = null)
    {
        var index = Profiles.FindIndex(item => item.Id == profileId);
        if (index < 0)
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.ProfileNotFound, "Profile not found.");
        }

        var updated = Profiles[index] with { UpdatedAtUtc = nowUtc ?? DateTimeOffset.UtcNow };
        Profiles[index] = updated;
        ActiveProfileId = updated.Id;
        return updated;
    }

    public SettingsProfile RenameProfile(Guid profileId, string newRawName, DateTimeOffset? nowUtc = null)
    {
        var index = Profiles.FindIndex(item => item.Id == profileId);
        if (index < 0)
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.ProfileNotFound, "Profile not found.");
        }

        var normalized = SettingsProfile.NormalizeName(newRawName);
        EnsureUniqueName(normalized, excludeId: profileId);

        var updated = Profiles[index] with { Name = normalized, UpdatedAtUtc = nowUtc ?? DateTimeOffset.UtcNow };
        Profiles[index] = updated;
        return updated;
    }

    public bool DeleteProfile(Guid profileId)
    {
        var deletedActiveProfile = ActiveProfileId == profileId;
        var removed = Profiles.RemoveAll(item => item.Id == profileId);
        if (removed == 0)
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.ProfileNotFound, "Profile not found.");
        }

        if (deletedActiveProfile)
        {
            ActiveProfileId = null;
        }

        return deletedActiveProfile;
    }

    public SettingsProfile ImportDocumentAsProfile(string rawName, SettingsTransferDocument document, DateTimeOffset? nowUtc = null)
    {
        return SaveNewProfile(rawName, document.Preferences, nowUtc);
    }

    public string ToJson() => JsonSerializer.Serialize(this, SettingsTransferDocument.SerializerOptions);

    public static SettingsProfileLibrary FromJson(string json)
    {
        var library = JsonSerializer.Deserialize<SettingsProfileLibrary>(json, SettingsTransferDocument.SerializerOptions);
        return library ?? new SettingsProfileLibrary();
    }

    private void EnsureUniqueName(string normalizedName, Guid? excludeId)
    {
        var exists = Profiles.Any(item =>
            item.Id != excludeId &&
            string.Equals(item.Name, normalizedName, StringComparison.OrdinalIgnoreCase));

        if (exists)
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.DuplicateProfileName, $"Profile '{normalizedName}' already exists.");
        }
    }
}

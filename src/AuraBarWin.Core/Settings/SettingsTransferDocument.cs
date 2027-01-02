using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AuraBarWin.Core.Settings;

public enum SettingsTransferErrorCode
{
    MalformedFile,
    UnsupportedSchemaVersion,
    FileTooLarge,
    InvalidProfileName,
    DuplicateProfileName,
    ProfileNotFound,
    TooManyProfiles,
}

public sealed class SettingsTransferException(SettingsTransferErrorCode code, string message) : Exception(message)
{
    public SettingsTransferErrorCode Code { get; } = code;
}

public sealed class SettingsTransferDocument
{
    public const int CurrentSchemaVersion = 1;
    public const int MaximumFileSizeBytes = 8 * 1024 * 1024;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public DateTimeOffset ExportedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public string AppVersion { get; init; } = AppMetadata.Version;
    public PortableSettingsSnapshot Preferences { get; init; } = PortableSettingsSnapshot.CreateDefault();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownFields { get; init; }

    public static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static SettingsTransferDocument CreateFrom(PortableSettingsSnapshot snapshot, string? appVersion = null, bool includeSecrets = true)
    {
        return new SettingsTransferDocument
        {
            SchemaVersion = CurrentSchemaVersion,
            ExportedAtUtc = DateTimeOffset.UtcNow,
            AppVersion = appVersion ?? AppMetadata.Version,
            Preferences = includeSecrets ? snapshot : SanitizeSecrets(snapshot),
        };
    }

    public static bool ContainsSecrets(PortableSettingsSnapshot snapshot)
    {
        var translation = snapshot.Translation;
        if (translation is null)
        {
            return false;
        }

        return translation.Services.Any(svc => !string.IsNullOrWhiteSpace(svc.ApiKey) || !string.IsNullOrWhiteSpace(svc.ApiSecret)) ||
               translation.OcrServices.Any(svc => !string.IsNullOrWhiteSpace(svc.ApiKey) || !string.IsNullOrWhiteSpace(svc.ApiSecret));
    }

    public static PortableSettingsSnapshot SanitizeSecrets(PortableSettingsSnapshot snapshot)
    {
        var translation = snapshot.Translation;
        if (translation is null)
        {
            return snapshot;
        }

        return snapshot with
        {
            Translation = translation with
            {
                Services = translation.Services
                    .Select(svc => svc with { ApiKey = string.Empty, ApiSecret = string.Empty })
                    .ToList(),
                OcrServices = translation.OcrServices
                    .Select(svc => svc with { ApiKey = string.Empty, ApiSecret = string.Empty })
                    .ToList(),
            },
        };
    }

    public string ToJson()
    {
        var json = JsonSerializer.Serialize(this, SerializerOptions);
        if (Encoding.UTF8.GetByteCount(json) > MaximumFileSizeBytes)
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.FileTooLarge, "Exported configuration exceeds 2 MB limit.");
        }

        return json;
    }

    public static SettingsTransferDocument FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.MalformedFile, "Configuration file is empty.");
        }

        if (Encoding.UTF8.GetByteCount(json) > MaximumFileSizeBytes)
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.FileTooLarge, "Configuration file exceeds 2 MB limit.");
        }

        try
        {
            using var rawDoc = JsonDocument.Parse(json);
            if (rawDoc.RootElement.ValueKind != JsonValueKind.Object ||
                !rawDoc.RootElement.TryGetProperty("schemaVersion", out var versionProp) ||
                versionProp.ValueKind != JsonValueKind.Number ||
                !versionProp.TryGetInt32(out var version))
            {
                throw new SettingsTransferException(SettingsTransferErrorCode.MalformedFile, "Missing or invalid schemaVersion.");
            }

            if (version > CurrentSchemaVersion || version < 1)
            {
                throw new SettingsTransferException(SettingsTransferErrorCode.UnsupportedSchemaVersion, $"Unsupported schema version: {version}.");
            }

            if (!rawDoc.RootElement.TryGetProperty("preferences", out var preferencesProp) ||
                preferencesProp.ValueKind != JsonValueKind.Object)
            {
                throw new SettingsTransferException(SettingsTransferErrorCode.MalformedFile, "Missing preferences object.");
            }

            var document = JsonSerializer.Deserialize<SettingsTransferDocument>(json, SerializerOptions);
            if (document is null || document.Preferences is null)
            {
                throw new SettingsTransferException(SettingsTransferErrorCode.MalformedFile, "Unable to parse configuration document.");
            }

            return document;
        }
        catch (SettingsTransferException)
        {
            throw;
        }
        catch (JsonException exception)
        {
            throw new SettingsTransferException(SettingsTransferErrorCode.MalformedFile, exception.Message);
        }
    }
}

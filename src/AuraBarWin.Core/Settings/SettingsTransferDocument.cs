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

    public static bool ShouldPromptSecretChoice(PortableSettingsSnapshot current, PortableSettingsSnapshot target)
    {
        return ContainsSecrets(current) && HasSecretDifferences(current, target);
    }

    public static bool HasSecretDifferences(PortableSettingsSnapshot current, PortableSettingsSnapshot target)
    {
        var currentServices = ExtractTranslationSecretEntries(current);
        var targetServices = ExtractTranslationSecretEntries(target);
        if (!currentServices.SequenceEqual(targetServices))
        {
            return true;
        }

        var currentOcr = ExtractOcrSecretEntries(current);
        var targetOcr = ExtractOcrSecretEntries(target);
        return !currentOcr.SequenceEqual(targetOcr);
    }

    public static PortableSettingsSnapshot PreserveSecretsFrom(PortableSettingsSnapshot target, PortableSettingsSnapshot current)
    {
        var currentTranslation = current.Translation;
        if (currentTranslation is null || !ContainsSecrets(current))
        {
            return target;
        }

        var targetTranslation = target.Translation ?? new AuraBarWin.Core.Translation.TranslationSettings();
        var currentServicesWithSecrets = (currentTranslation.Services ?? [])
            .Where(HasServiceSecret)
            .ToList();
        var currentOcrWithSecrets = (currentTranslation.OcrServices ?? [])
            .Where(HasOcrSecret)
            .ToList();

        var mergedServices = (targetTranslation.Services ?? [])
            .Select(svc => MergeTranslationServiceSecret(svc, currentServicesWithSecrets))
            .ToList();
        var mergedOcrServices = (targetTranslation.OcrServices ?? [])
            .Select(svc => MergeOcrServiceSecret(svc, currentOcrWithSecrets))
            .ToList();

        return target with
        {
            Translation = targetTranslation with
            {
                Services = mergedServices,
                OcrServices = mergedOcrServices,
            },
        };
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

    private static bool HasServiceSecret(AuraBarWin.Core.Translation.TranslationServiceConfig service) =>
        !string.IsNullOrWhiteSpace(service.ApiKey) || !string.IsNullOrWhiteSpace(service.ApiSecret);

    private static bool HasOcrSecret(AuraBarWin.Core.Translation.OcrServiceConfig service) =>
        !string.IsNullOrWhiteSpace(service.ApiKey) || !string.IsNullOrWhiteSpace(service.ApiSecret);

    private static string NormalizeSecretValue(string? value) => (value ?? string.Empty).Trim();

    private static string NormalizeEndpoint(string? endpoint) => (endpoint ?? string.Empty).Trim().TrimEnd('/');

    private static List<(string Id, AuraBarWin.Core.Translation.TranslationProviderKind Kind, string ApiKey, string ApiSecret)> ExtractTranslationSecretEntries(PortableSettingsSnapshot snapshot)
    {
        var services = snapshot.Translation?.Services;
        if (services is null)
        {
            return [];
        }

        return services
            .Where(HasServiceSecret)
            .Select(svc => (
                Id: (svc.Id ?? string.Empty).Trim().ToLowerInvariant(),
                svc.Kind,
                ApiKey: NormalizeSecretValue(svc.ApiKey),
                ApiSecret: NormalizeSecretValue(svc.ApiSecret)))
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Kind)
            .ThenBy(item => item.ApiKey, StringComparer.Ordinal)
            .ThenBy(item => item.ApiSecret, StringComparer.Ordinal)
            .ToList();
    }

    private static List<(string Id, AuraBarWin.Core.Translation.OcrProviderKind Kind, string ApiKey, string ApiSecret)> ExtractOcrSecretEntries(PortableSettingsSnapshot snapshot)
    {
        var services = snapshot.Translation?.OcrServices;
        if (services is null)
        {
            return [];
        }

        return services
            .Where(HasOcrSecret)
            .Select(svc => (
                Id: (svc.Id ?? string.Empty).Trim().ToLowerInvariant(),
                svc.Kind,
                ApiKey: NormalizeSecretValue(svc.ApiKey),
                ApiSecret: NormalizeSecretValue(svc.ApiSecret)))
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Kind)
            .ThenBy(item => item.ApiKey, StringComparer.Ordinal)
            .ThenBy(item => item.ApiSecret, StringComparer.Ordinal)
            .ToList();
    }

    private static AuraBarWin.Core.Translation.TranslationServiceConfig MergeTranslationServiceSecret(
        AuraBarWin.Core.Translation.TranslationServiceConfig targetService,
        List<AuraBarWin.Core.Translation.TranslationServiceConfig> currentServicesWithSecrets)
    {
        var matched = currentServicesWithSecrets.FirstOrDefault(item =>
            !string.IsNullOrWhiteSpace(targetService.Id) &&
            string.Equals(item.Id, targetService.Id, StringComparison.OrdinalIgnoreCase));

        if (matched is null)
        {
            var targetEndpoint = NormalizeEndpoint(targetService.EndpointUrl);
            var candidates = currentServicesWithSecrets
                .Where(item => item.Kind == targetService.Kind &&
                               string.Equals(NormalizeEndpoint(item.EndpointUrl), targetEndpoint, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (candidates.Count == 1)
            {
                matched = candidates[0];
            }
        }

        if (matched is null)
        {
            return targetService;
        }

        return targetService with
        {
            ApiKey = !string.IsNullOrWhiteSpace(matched.ApiKey) ? matched.ApiKey : targetService.ApiKey,
            ApiSecret = !string.IsNullOrWhiteSpace(matched.ApiSecret) ? matched.ApiSecret : targetService.ApiSecret,
        };
    }

    private static AuraBarWin.Core.Translation.OcrServiceConfig MergeOcrServiceSecret(
        AuraBarWin.Core.Translation.OcrServiceConfig targetService,
        List<AuraBarWin.Core.Translation.OcrServiceConfig> currentServicesWithSecrets)
    {
        var matched = currentServicesWithSecrets.FirstOrDefault(item =>
            !string.IsNullOrWhiteSpace(targetService.Id) &&
            string.Equals(item.Id, targetService.Id, StringComparison.OrdinalIgnoreCase));

        if (matched is null)
        {
            var targetEndpoint = NormalizeEndpoint(targetService.EndpointUrl);
            var candidates = currentServicesWithSecrets
                .Where(item => item.Kind == targetService.Kind &&
                               string.Equals(NormalizeEndpoint(item.EndpointUrl), targetEndpoint, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (candidates.Count == 1)
            {
                matched = candidates[0];
            }
        }

        if (matched is null)
        {
            return targetService;
        }

        return targetService with
        {
            ApiKey = !string.IsNullOrWhiteSpace(matched.ApiKey) ? matched.ApiKey : targetService.ApiKey,
            ApiSecret = !string.IsNullOrWhiteSpace(matched.ApiSecret) ? matched.ApiSecret : targetService.ApiSecret,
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

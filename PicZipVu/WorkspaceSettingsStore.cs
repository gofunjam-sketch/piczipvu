using System;
using System.IO;
using System.Text.Json;

namespace PicZipVu;

/// <summary>JSON 설정 파일의 로드, 저장, 스키마 버전 감지를 처리합니다.</summary>
public class WorkspaceSettingsStore
{
    private readonly string _configPath;

    /// <summary>지정된 경로로 설정 저장소를 초기화합니다.</summary>
    /// <param name="configPath">설정 파일의 전체 경로입니다.</param>
    /// <exception cref="ArgumentException">configPath가 null 또는 빈 문자열인 경우 발생합니다.</exception>
    public WorkspaceSettingsStore(string configPath)
    {
        if (string.IsNullOrWhiteSpace(configPath))
        {
            throw new ArgumentException("Config path is required.", nameof(configPath));
        }

        _configPath = configPath;
    }

    /// <summary>설정 파일을 로드하고 최신 스키마로 업그레이드하여 반환합니다.</summary>
    /// <returns>로드 및 업그레이드된 AppSettings 객체입니다.</returns>
    public AppSettings Load()
    {
        if (!File.Exists(_configPath))
        {
            return SettingsMigrator.Upgrade(new AppSettings(), SettingsSchema.CurrentSchemaVersion);
        }

        var json = File.ReadAllText(_configPath);

        AppSettings settings;
        try
        {
            var schemaVersion = DetectSchemaVersion(json);
            settings = JsonSerializer.Deserialize<AppSettings>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? new AppSettings();
            return SettingsMigrator.Upgrade(settings, schemaVersion);
        }
        catch (JsonException)
        {
            return SettingsMigrator.Upgrade(new AppSettings(), SettingsSchema.CurrentSchemaVersion);
        }
    }

    /// <summary>설정 객체를 JSON 파일로 저장합니다. 필요 시 디렉터리를 생성합니다.</summary>
    /// <param name="settings">저장할 AppSettings 객체입니다.</param>
    /// <exception cref="ArgumentNullException">settings가 null인 경우 발생합니다.</exception>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var dir = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        settings.SchemaVersion = SettingsSchema.CurrentSchemaVersion;
        SettingsMigrator.Normalize(settings);

        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_configPath, json);
    }

    /// <summary>JSON 문자열에서 SchemaVersion 값을 감지합니다.</summary>
    /// <param name="json">설정 JSON 문자열입니다.</param>
    /// <returns>감지된 스키마 버전, 감지할 수 없으면 0을 반환합니다.</returns>
    private static int DetectSchemaVersion(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return 0;
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!prop.Name.Equals(nameof(AppSettings.SchemaVersion), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt32(out var version))
                {
                    return version;
                }

                if (prop.Value.ValueKind == JsonValueKind.String && int.TryParse(prop.Value.GetString(), out version))
                {
                    return version;
                }

                return 0;
            }
        }
        catch (JsonException)
        {
        }

        return 0;
    }
}


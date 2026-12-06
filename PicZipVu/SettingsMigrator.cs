using System;
using System.Collections.Generic;

namespace PicZipVu;

/// <summary>설정 파일의 스키마 버전을 최신 버전으로 업그레이드합니다.</summary>
public static class SettingsMigrator
{
    /// <summary>주어진 설정을 fromSchemaVersion에서 현재 버전까지 순차적으로 업그레이드합니다.</summary>
    /// <param name="settings">업그레이드할 설정 객체입니다.</param>
    /// <param name="fromSchemaVersion">현재 스키마 버전입니다.</param>
    /// <returns>업그레이드된 설정 객체입니다.</returns>
    /// <exception cref="ArgumentNullException">settings가 null인 경우 발생합니다.</exception>
    /// <exception cref="NotSupportedException">fromSchemaVersion이 현재 버전보다 큰 경우 발생합니다.</exception>
    public static AppSettings Upgrade(AppSettings settings, int fromSchemaVersion)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (fromSchemaVersion > SettingsSchema.CurrentSchemaVersion)
        {
            throw new NotSupportedException(
                $"Settings schema version {fromSchemaVersion} is newer than supported version {SettingsSchema.CurrentSchemaVersion}.");
        }

        var version = fromSchemaVersion;
        while (version < SettingsSchema.CurrentSchemaVersion)
        {
            settings = UpgradeOne(settings, version);
            version++;
        }

        settings.SchemaVersion = SettingsSchema.CurrentSchemaVersion;
        Normalize(settings);
        return settings;
    }

    private static AppSettings UpgradeOne(AppSettings settings, int fromVersion)
    {
        return fromVersion switch
        {
            0 => Upgrade0To1(settings),
            1 => Upgrade1To2(settings),
            2 => Upgrade2To3(settings),
            3 => Upgrade3To4(settings),
            4 => Upgrade4To5(settings),
            5 => Upgrade5To6(settings),
            6 => Upgrade6To7(settings),
            7 => Upgrade7To8(settings),
            8 => Upgrade8To9(settings),
            9 => Upgrade9To10(settings),
            _ => throw new NotSupportedException($"No upgrader registered for schema version {fromVersion}.")
        };
    }

    private static AppSettings Upgrade0To1(AppSettings settings)
    {
        settings.SchemaVersion = 1;
        Normalize(settings);
        return settings;
    }

    private static AppSettings Upgrade1To2(AppSettings settings)
    {
        settings.SchemaVersion = 2;
        Normalize(settings);
        return settings;
    }

    private static AppSettings Upgrade2To3(AppSettings settings)
    {
        settings.SchemaVersion = 3;
        Normalize(settings);
        return settings;
    }

    private static AppSettings Upgrade3To4(AppSettings settings)
    {
        settings.SchemaVersion = 4;
        Normalize(settings);
        return settings;
    }

    private static AppSettings Upgrade4To5(AppSettings settings)
    {
        settings.SchemaVersion = 5;
        Normalize(settings);
        return settings;
    }

    private static AppSettings Upgrade5To6(AppSettings settings)
    {
        settings.SchemaVersion = 6;
        Normalize(settings);
        return settings;
    }

    private static AppSettings Upgrade6To7(AppSettings settings)
    {
        settings.SchemaVersion = 7;
        Normalize(settings);
        return settings;
    }

    private static AppSettings Upgrade7To8(AppSettings settings)
    {
        settings.SchemaVersion = 8;
        Normalize(settings);
        return settings;
    }

    private static AppSettings Upgrade8To9(AppSettings settings)
    {
        settings.SchemaVersion = 9;
        Normalize(settings);
        return settings;
    }

    private static AppSettings Upgrade9To10(AppSettings settings)
    {
        settings.SchemaVersion = 10;
        Normalize(settings);
        return settings;
    }

    /// <summary>설정 객체의 모든 필수 속성을 기본값으로 초기화합니다.</summary>
    /// <param name="settings">정규화할 설정 객체입니다.</param>
    public static void Normalize(AppSettings settings)
    {
        settings.Workspaces ??= new Dictionary<string, Workspace>();
        settings.UiLanguage ??= "system";
        settings.ColorTheme ??= "dark";
        settings.ResizeImageProfiles ??= new List<ResizeImageProfile>();

        foreach (var key in new List<string>(settings.Workspaces.Keys))
        {
            var workspace = settings.Workspaces[key];
            if (workspace is null)
            {
                workspace = new Workspace();
                settings.Workspaces[key] = workspace;
            }

            workspace.FavoritePaths ??= new List<string>();
            workspace.HistoryPaths ??= new List<string>();
            workspace.InputFavoritePaths ??= new List<string>();
            workspace.InputHistoryPaths ??= new List<string>();
        }
    }
}


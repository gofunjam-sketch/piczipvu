using System.IO;

namespace PicZipVu.Tests;

/// <summary>SettingsMigrator의 업그레이드 및 정규화를 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class SettingsMigratorTests
{
    [TestMethod]
    public void Upgrade_FromCurrentVersion_ReturnsSameVersion()
    {
        var settings = new AppSettings();
        var result = SettingsMigrator.Upgrade(settings, SettingsSchema.CurrentSchemaVersion);

        Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, result.SchemaVersion);
    }

    [TestMethod]
    public void Upgrade_FromVersion0_MigratesToCurrent()
    {
        var settings = new AppSettings
        {
            SchemaVersion = 0,
            UiLanguage = null,
            ColorTheme = null,
            Workspaces = null
        };

        var result = SettingsMigrator.Upgrade(settings, 0);

        Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, result.SchemaVersion);
        Assert.AreEqual("system", result.UiLanguage);
        Assert.AreEqual("dark", result.ColorTheme);
        Assert.IsNotNull(result.Workspaces);
        Assert.AreEqual(0, result.Workspaces.Count);
    }

    [TestMethod]
    public void Upgrade_WithWorkspaceWithNullLists_NormalizesThem()
    {
        var settings = new AppSettings
        {
            SchemaVersion = 0,
            Workspaces = new()
            {
                ["Test"] = new Workspace
                {
                    FavoritePaths = null!,
                    HistoryPaths = null!,
                    InputFavoritePaths = null!,
                    InputHistoryPaths = null!
                }
            }
        };

        var result = SettingsMigrator.Upgrade(settings, 0);

        Assert.IsNotNull(result.Workspaces["Test"].FavoritePaths);
        Assert.IsNotNull(result.Workspaces["Test"].HistoryPaths);
        Assert.IsNotNull(result.Workspaces["Test"].InputFavoritePaths);
        Assert.IsNotNull(result.Workspaces["Test"].InputHistoryPaths);
    }

    [TestMethod]
    public void Upgrade_FromVersionHigherThanCurrent_Throws()
    {
        var settings = new AppSettings();

        Assert.ThrowsException<NotSupportedException>(
            () => SettingsMigrator.Upgrade(settings, SettingsSchema.CurrentSchemaVersion + 1));
    }

    [TestMethod]
    public void Upgrade_NullSettings_Throws()
    {
        Assert.ThrowsException<ArgumentNullException>(
            () => SettingsMigrator.Upgrade(null!, 0));
    }

    [TestMethod]
    public void Upgrade_FromMiddleVersion_ReachesCurrent()
    {
        // Simulate a settings object at version 3
        var settings = new AppSettings
        {
            SchemaVersion = 3
        };

        var result = SettingsMigrator.Upgrade(settings, 3);

        Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, result.SchemaVersion);
    }

    [TestMethod]
    public void Normalize_NullWorkspaces_InitializesEmpty()
    {
        var settings = new AppSettings { Workspaces = null! };

        SettingsMigrator.Normalize(settings);

        Assert.IsNotNull(settings.Workspaces);
        Assert.AreEqual(0, settings.Workspaces.Count);
    }

    [TestMethod]
    public void Normalize_NullUiLanguage_SetsDefault()
    {
        var settings = new AppSettings { UiLanguage = null! };

        SettingsMigrator.Normalize(settings);

        Assert.AreEqual("system", settings.UiLanguage);
    }

    [TestMethod]
    public void Normalize_NullColorTheme_SetsDefault()
    {
        var settings = new AppSettings { ColorTheme = null! };

        SettingsMigrator.Normalize(settings);

        Assert.AreEqual("dark", settings.ColorTheme);
    }

    [TestMethod]
    public void Normalize_NullWorkspaceInDictionary_ReplacesWithNew()
    {
        var settings = new AppSettings
        {
            Workspaces = new()
            {
                ["corrupt"] = null!
            }
        };

        SettingsMigrator.Normalize(settings);

        Assert.IsNotNull(settings.Workspaces["corrupt"]);
        Assert.IsNotNull(settings.Workspaces["corrupt"].FavoritePaths);
    }

    [TestMethod]
    public void Normalize_NullResizeImageProfiles_InitializesEmpty()
    {
        var settings = new AppSettings { ResizeImageProfiles = null! };

        SettingsMigrator.Normalize(settings);

        Assert.IsNotNull(settings.ResizeImageProfiles);
        Assert.AreEqual(0, settings.ResizeImageProfiles.Count);
    }

    [TestMethod]
    public void Normalize_AlreadySetValues_DoesNotOverride()
    {
        var settings = new AppSettings
        {
            UiLanguage = "ko",
            ColorTheme = "light",
            Workspaces = new()
            {
                ["Work"] = new Workspace { SelectedPath = @"C:\test" }
            }
        };

        SettingsMigrator.Normalize(settings);

        Assert.AreEqual("ko", settings.UiLanguage);
        Assert.AreEqual("light", settings.ColorTheme);
        Assert.AreEqual(1, settings.Workspaces.Count);
        Assert.AreEqual(@"C:\test", settings.Workspaces["Work"].SelectedPath);
    }
}
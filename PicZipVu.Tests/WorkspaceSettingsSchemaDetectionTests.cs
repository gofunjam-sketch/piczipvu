using System.IO;

namespace PicZipVu.Tests;

/// <summary>WorkspaceSettingsStore의 설정 감지(DetectSchemaVersion) 로직을 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class WorkspaceSettingsSchemaDetectionTests
{
    [TestMethod]
    public void Save_ThenLoad_FileMatchesExactly()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var configPath = Path.Combine(tempDir, "settings.json");
        var store = new WorkspaceSettingsStore(configPath);

        try
        {
            var original = new AppSettings
            {
                UiLanguage = "en",
                ColorTheme = "light",
                CurrentWorkspaceName = "Test",
                Workspaces = new()
                {
                    ["Test"] = new Workspace
                    {
                        SelectedPath = @"C:\images",
                        FavoritePaths = new() { @"C:\fav" },
                        HistoryPaths = new() { @"C:\hist" }
                    }
                }
            };

            store.Save(original);
            var loaded = store.Load();

            Assert.AreEqual("en", loaded.UiLanguage);
            Assert.AreEqual("light", loaded.ColorTheme);
            Assert.AreEqual("Test", loaded.CurrentWorkspaceName);
            Assert.AreEqual(@"C:\images", loaded.Workspaces["Test"].SelectedPath);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [TestMethod]
    public void Save_CreatesDirectoryIfNotExists()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var configPath = Path.Combine(tempDir, "sub", "settings.json");
        var store = new WorkspaceSettingsStore(configPath);

        try
        {
            store.Save(new AppSettings());

            Assert.IsTrue(File.Exists(configPath));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [TestMethod]
    public void Load_CorruptedJson_ReturnsDefaultSettings()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var configPath = Path.Combine(tempDir, "settings.json");
        Directory.CreateDirectory(tempDir);
        File.WriteAllText(configPath, "not valid json {{");

        try
        {
            var store = new WorkspaceSettingsStore(configPath);
            var settings = store.Load();

            Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, settings.SchemaVersion);
            Assert.IsNull(settings.CurrentWorkspaceName);
            Assert.AreEqual(0, settings.Workspaces.Count);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [TestMethod]
    public void Load_EmptyJsonObject_ReturnsDefaultSettings()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var configPath = Path.Combine(tempDir, "settings.json");
        Directory.CreateDirectory(tempDir);
        File.WriteAllText(configPath, "{}");

        try
        {
            var store = new WorkspaceSettingsStore(configPath);
            var settings = store.Load();

            Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, settings.SchemaVersion);
            Assert.IsNull(settings.CurrentWorkspaceName);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [TestMethod]
    public void Load_WithValidSchemaVersion_MigratesCorrectly()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var configPath = Path.Combine(tempDir, "settings.json");
        Directory.CreateDirectory(tempDir);
        File.WriteAllText(configPath, """{"SchemaVersion": 3}""");

        try
        {
            var store = new WorkspaceSettingsStore(configPath);
            var settings = store.Load();

            // Should migrate from version 3 to current
            Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, settings.SchemaVersion);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [TestMethod]
    public void Load_NonObjectJson_ReturnsDefault()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var configPath = Path.Combine(tempDir, "settings.json");
        Directory.CreateDirectory(tempDir);
        // A JSON primitive that is not an object — System.Text.Json will fail to
        // deserialize into AppSettings, so the store returns default settings.
        File.WriteAllText(configPath, "42");

        try
        {
            var store = new WorkspaceSettingsStore(configPath);
            var settings = store.Load();

            Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, settings.SchemaVersion);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [TestMethod]
    public void Constructor_EmptyPath_Throws()
    {
        Assert.ThrowsException<ArgumentException>(() => new WorkspaceSettingsStore(string.Empty));
    }

    [TestMethod]
    public void Constructor_NullPath_Throws()
    {
        Assert.ThrowsException<ArgumentException>(() => new WorkspaceSettingsStore(null!));
    }
}
using System.IO;

namespace PicZipVu.Tests;

/// <summary>WorkspaceSettingsStore의 설정 파일 로드/저장/마이그레이션을 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class WorkspaceSettingsStoreTests
{
    [TestMethod]
    public void Constructor_BlankPath_Throws()
    {
        Assert.ThrowsException<ArgumentException>(() => new WorkspaceSettingsStore(" "));
    }

    [TestMethod]
    public void Load_MissingFile_ReturnsEmptySettings()
    {
        var configPath = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}", "settings.json");
        var store = new WorkspaceSettingsStore(configPath);

        var settings = store.Load();

        Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, settings.SchemaVersion);
        Assert.IsFalse(string.IsNullOrWhiteSpace(settings.UiLanguage));
        Assert.IsFalse(string.IsNullOrWhiteSpace(settings.ColorTheme));
        Assert.IsNull(settings.CurrentWorkspaceName);
        Assert.AreEqual(0, settings.Workspaces.Count);
    }

    [TestMethod]
    public void Save_ThenLoad_RoundTripsWorkspaces()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var configPath = Path.Combine(tempDir, "settings.json");
        var store = new WorkspaceSettingsStore(configPath);
        var settings = new AppSettings
        {
            CurrentWorkspaceName = "Main",
            Workspaces =
            {
                ["Main"] = new Workspace
                {
                    SelectedPath = @"C:\images",
                    FavoritePaths = new() { @"C:\favorites\a", @"C:\favorites\b" },
                    HistoryPaths = new() { @"C:\history\a" }
                }
            }
        };

        try
        {
            store.Save(settings);
            var loaded = store.Load();

            Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, loaded.SchemaVersion);
            Assert.IsFalse(string.IsNullOrWhiteSpace(loaded.UiLanguage));
            Assert.IsFalse(string.IsNullOrWhiteSpace(loaded.ColorTheme));
            Assert.AreEqual("Main", loaded.CurrentWorkspaceName);
            Assert.AreEqual(1, loaded.Workspaces.Count);
            Assert.IsTrue(loaded.Workspaces.ContainsKey("Main"));
            Assert.AreEqual(@"C:\images", loaded.Workspaces["Main"].SelectedPath);
            CollectionAssert.AreEqual(new[] { @"C:\favorites\a", @"C:\favorites\b" }, loaded.Workspaces["Main"].FavoritePaths);
            CollectionAssert.AreEqual(new[] { @"C:\history\a" }, loaded.Workspaces["Main"].HistoryPaths);
            Assert.IsNotNull(loaded.Workspaces["Main"]);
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
    public void Save_NullSettings_Throws()
    {
        var configPath = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}", "settings.json");
        var store = new WorkspaceSettingsStore(configPath);

        Assert.ThrowsException<ArgumentNullException>(() => store.Save(null!));
    }

    [TestMethod]
    public void Load_LegacyFileWithoutSchemaVersion_Migrates()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var configPath = Path.Combine(tempDir, "settings.json");
        var store = new WorkspaceSettingsStore(configPath);

        Directory.CreateDirectory(tempDir);
        File.WriteAllText(configPath, """
        {
          "CurrentWorkspaceName": "Legacy",
          "Workspaces": {
            "Legacy": {
              "SelectedPath": "C:\\images"
            }
          }
        }
        """);

        try
        {
            var settings = store.Load();

            Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, settings.SchemaVersion);
            Assert.IsFalse(string.IsNullOrWhiteSpace(settings.UiLanguage));
            Assert.IsFalse(string.IsNullOrWhiteSpace(settings.ColorTheme));
            Assert.AreEqual("Legacy", settings.CurrentWorkspaceName);
            Assert.IsTrue(settings.Workspaces.ContainsKey("Legacy"));
            Assert.AreEqual(@"C:\images", settings.Workspaces["Legacy"].SelectedPath);
            Assert.IsNotNull(settings.Workspaces["Legacy"].FavoritePaths);
            Assert.IsNotNull(settings.Workspaces["Legacy"].HistoryPaths);
            Assert.IsNotNull(settings.Workspaces["Legacy"]);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }
}




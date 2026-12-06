using System.IO;

namespace PicZipVu.Tests;

/// <summary>외부 편집 프로그램 실행 도우미(확인 임계값, 실행 인자 구성)와 편집기 경로 설정의 저장을 검증합니다.</summary>
[TestClass]
public class ExternalEditorLauncherTests
{
    [DataTestMethod]
    [DataRow(0, false)]
    [DataRow(1, false)]
    [DataRow(4, false)]
    [DataRow(5, true)]
    [DataRow(6, true)]
    [DataRow(100, true)]
    public void RequiresConfirmation_FiveOrMoreFiles_RequiresConfirmation(int fileCount, bool expected)
    {
        Assert.AreEqual(expected, ExternalEditorLauncher.RequiresConfirmation(fileCount));
    }

    [TestMethod]
    public void BuildStartInfo_PassesEachFileAsSeparateArgument()
    {
        var files = new[] { @"C:\pics\a.jpg", @"C:\my pics\b c.png", @"D:\한글 폴더\사진.webp" };

        var startInfo = ExternalEditorLauncher.BuildStartInfo(@"C:\Tools\Editor\editor.exe", files);

        Assert.AreEqual(@"C:\Tools\Editor\editor.exe", startInfo.FileName);
        // 공백·한글이 들어간 경로도 하나의 인자로 유지돼야 한다(ArgumentList가 인용을 맡는다).
        CollectionAssert.AreEqual(files, startInfo.ArgumentList.ToArray());
    }

    [TestMethod]
    public void BuildStartInfo_DoesNotUseShellExecute()
    {
        var startInfo = ExternalEditorLauncher.BuildStartInfo(@"C:\Tools\editor.exe", new[] { @"C:\a.jpg" });

        // ArgumentList는 UseShellExecute=false에서만 쓸 수 있고, 인자를 셸이 다시 해석하지 않게 한다.
        Assert.IsFalse(startInfo.UseShellExecute);
    }

    [TestMethod]
    public void BuildStartInfo_NoFiles_HasNoArguments()
    {
        var startInfo = ExternalEditorLauncher.BuildStartInfo(@"C:\Tools\editor.exe", Array.Empty<string>());

        Assert.AreEqual(0, startInfo.ArgumentList.Count);
    }

    [TestMethod]
    public void ExternalEditorPath_Default_IsNull()
    {
        Assert.IsNull(new AppSettings().ExternalEditorPath);
    }

    [TestMethod]
    public void ExternalEditorPath_SaveThenLoad_RoundTrips()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var store = new WorkspaceSettingsStore(Path.Combine(tempDir, "settings.json"));

        try
        {
            store.Save(new AppSettings { ExternalEditorPath = @"C:\Program Files\Editor\editor.exe" });

            Assert.AreEqual(@"C:\Program Files\Editor\editor.exe", store.Load().ExternalEditorPath);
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
    public void AdvancedEditorPath_Default_IsNull()
    {
        Assert.IsNull(new AppSettings().AdvancedEditorPath);
    }

    [TestMethod]
    public void BothEditorPaths_SaveThenLoad_RoundTripIndependently()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        var store = new WorkspaceSettingsStore(Path.Combine(tempDir, "settings.json"));

        try
        {
            store.Save(new AppSettings
            {
                ExternalEditorPath = @"C:\Tools\paint.exe",
                AdvancedEditorPath = @"C:\Program Files\Adobe\Photoshop\Photoshop.exe"
            });

            var loaded = store.Load();

            // 두 슬롯은 서로 독립이다 — 한쪽을 비워도 다른 쪽은 그대로여야 한다.
            Assert.AreEqual(@"C:\Tools\paint.exe", loaded.ExternalEditorPath);
            Assert.AreEqual(@"C:\Program Files\Adobe\Photoshop\Photoshop.exe", loaded.AdvancedEditorPath);

            loaded.ExternalEditorPath = null;
            store.Save(loaded);
            var reloaded = store.Load();

            Assert.IsNull(reloaded.ExternalEditorPath);
            Assert.AreEqual(@"C:\Program Files\Adobe\Photoshop\Photoshop.exe", reloaded.AdvancedEditorPath);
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
    public void Upgrade_FromVersion9_PreservesBothEditorPaths()
    {
        var settings = new AppSettings
        {
            SchemaVersion = 9,
            ExternalEditorPath = @"C:\Tools\editor.exe",
            AdvancedEditorPath = @"C:\Tools\advanced.exe"
        };

        var result = SettingsMigrator.Upgrade(settings, 9);

        Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, result.SchemaVersion);
        Assert.AreEqual(@"C:\Tools\editor.exe", result.ExternalEditorPath);
        Assert.AreEqual(@"C:\Tools\advanced.exe", result.AdvancedEditorPath);
    }

    [TestMethod]
    public void Upgrade_FromVersion8_PreservesExternalEditorPath()
    {
        var settings = new AppSettings { SchemaVersion = 8, ExternalEditorPath = @"C:\Tools\editor.exe" };

        var result = SettingsMigrator.Upgrade(settings, 8);

        Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, result.SchemaVersion);
        Assert.AreEqual(@"C:\Tools\editor.exe", result.ExternalEditorPath);
    }
}

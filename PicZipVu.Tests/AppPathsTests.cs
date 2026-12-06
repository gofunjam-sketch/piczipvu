using System.IO;

namespace PicZipVu.Tests;

/// <summary>AppPaths 경로 계산을 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class AppPathsTests
{
    [TestMethod]
    public void AppName_IsPicZipVu()
    {
        Assert.AreEqual("PicZipVu", AppPaths.AppName);
    }

    [TestMethod]
    public void GetSettingsPath_ReturnsNewAppDataPath()
    {
        var path = AppPaths.GetSettingsPath();

        Assert.IsFalse(string.IsNullOrWhiteSpace(path));
        Assert.IsTrue(path.Contains(AppPaths.AppName), $"Path '{path}' should contain '{AppPaths.AppName}'.");
        Assert.IsTrue(path.EndsWith("settings.json"), $"Path '{path}' should end with 'settings.json'.");
    }

[TestMethod]
    public void GetSettingsPath_ReturnsPicZipVuPath()
    {
        var path = AppPaths.GetSettingsPath();
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var expectedPath = Path.Combine(appData, "PicZipVu", "settings.json");

        Assert.AreEqual(expectedPath, path);
    }
}
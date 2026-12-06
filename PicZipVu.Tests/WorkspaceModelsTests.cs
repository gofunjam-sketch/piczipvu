namespace PicZipVu.Tests;

/// <summary>Workspace 및 AppSettings 모델의 기본값을 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class WorkspaceModelsTests
{
    [TestMethod]
    public void Workspace_DefaultSelectedPath_IsNull()
    {
        var workspace = new Workspace();

        Assert.IsNull(workspace.SelectedPath);
    }

    [TestMethod]
    public void Workspace_DefaultLists_AreEmpty()
    {
        var workspace = new Workspace();

        Assert.IsNotNull(workspace.FavoritePaths);
        Assert.AreEqual(0, workspace.FavoritePaths.Count);

        Assert.IsNotNull(workspace.HistoryPaths);
        Assert.AreEqual(0, workspace.HistoryPaths.Count);

        Assert.IsNotNull(workspace.InputFavoritePaths);
        Assert.AreEqual(0, workspace.InputFavoritePaths.Count);

        Assert.IsNotNull(workspace.InputHistoryPaths);
        Assert.AreEqual(0, workspace.InputHistoryPaths.Count);
    }

    [TestMethod]
    public void AppSettings_DefaultSchemaVersion_IsCurrent()
    {
        var settings = new AppSettings();

        Assert.AreEqual(SettingsSchema.CurrentSchemaVersion, settings.SchemaVersion);
    }

    [TestMethod]
    public void AppSettings_DefaultProperties_AreNull()
    {
        var settings = new AppSettings();

        Assert.IsNull(settings.UiLanguage);
        Assert.IsNull(settings.ColorTheme);
        Assert.IsNull(settings.CurrentWorkspaceName);
    }

    [TestMethod]
    public void AppSettings_DefaultWorkspaces_IsEmpty()
    {
        var settings = new AppSettings();

        Assert.IsNotNull(settings.Workspaces);
        Assert.AreEqual(0, settings.Workspaces.Count);
    }

    [TestMethod]
    public void AppSettings_DefaultResizeImageProfiles_IsEmpty()
    {
        var settings = new AppSettings();

        Assert.IsNotNull(settings.ResizeImageProfiles);
        Assert.AreEqual(0, settings.ResizeImageProfiles.Count);
    }

    [TestMethod]
    public void Workspace_SetAndGetProperties_RoundTrips()
    {
        var workspace = new Workspace
        {
            SelectedPath = @"D:\images",
            FavoritePaths = new() { @"D:\fav1", @"D:\fav2" },
            HistoryPaths = new() { @"D:\hist1" },
            InputFavoritePaths = new() { @"D:\inp1" },
            InputHistoryPaths = new() { @"D:\inp2" }
        };

        Assert.AreEqual(@"D:\images", workspace.SelectedPath);
        Assert.AreEqual(2, workspace.FavoritePaths.Count);
        Assert.AreEqual(1, workspace.HistoryPaths.Count);
        Assert.AreEqual(1, workspace.InputFavoritePaths.Count);
        Assert.AreEqual(1, workspace.InputHistoryPaths.Count);
    }

    [TestMethod]
    public void AppSettings_SetAndGetProperties_RoundTrips()
    {
        var settings = new AppSettings
        {
            UiLanguage = "ko",
            ColorTheme = "light",
            CurrentWorkspaceName = "MyWorkspace",
            Workspaces = new()
            {
                ["MyWorkspace"] = new Workspace { SelectedPath = @"C:\test" }
            }
        };

        Assert.AreEqual("ko", settings.UiLanguage);
        Assert.AreEqual("light", settings.ColorTheme);
        Assert.AreEqual("MyWorkspace", settings.CurrentWorkspaceName);
        Assert.AreEqual(1, settings.Workspaces.Count);
        Assert.AreEqual(@"C:\test", settings.Workspaces["MyWorkspace"].SelectedPath);
    }

    [TestMethod]
    public void Workspace_CanStoreAndRetrieveSelectedPath()
    {
        var workspace = new Workspace { SelectedPath = @"Z:\photos" };

        Assert.AreEqual(@"Z:\photos", workspace.SelectedPath);

        workspace.SelectedPath = @"Z:\vacation";
        Assert.AreEqual(@"Z:\vacation", workspace.SelectedPath);

        workspace.SelectedPath = null;
        Assert.IsNull(workspace.SelectedPath);
    }
}
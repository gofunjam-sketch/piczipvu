using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PicZipVu.Tests;

[TestClass]
public class KeymapManagerTests
{
    [TestMethod]
    public void KeymapManager_DefaultActions_AreInitialized()
    {
        var manager = new KeymapManager();

        Assert.IsTrue(manager.ActionInfos.Count > 0);
        Assert.IsTrue(manager.GetAllActiveBindings().Count > 0);
    }

    [TestMethod]
    public void KeymapManager_ResetToDefaults_RestoresDefaultBindings()
    {
        var manager = new KeymapManager();
        manager.SetBindingsForAction("Viewer.NextImage", new List<KeyBindingConfig>());

        Assert.AreEqual(0, manager.GetBindingsForAction("Viewer.NextImage").Count);

        manager.ResetToDefaults();
        Assert.IsTrue(manager.GetBindingsForAction("Viewer.NextImage").Count > 0);
    }

    [TestMethod]
    public void KeymapManager_SaveAndLoadFromSettings_RoundTrips()
    {
        var manager = new KeymapManager();
        var customBindings = new List<KeyBindingConfig>
        {
            new KeyBindingConfig("Viewer.NextImage", InputTriggerType.Keyboard, "Enter", "None")
        };

        manager.SetBindingsForAction("Viewer.NextImage", customBindings);

        var settings = new AppSettings();
        manager.SaveToSettings(settings);

        Assert.AreEqual(manager.GetAllActiveBindings().Count, settings.Keymaps.Count);

        var newManager = new KeymapManager();
        newManager.LoadFromSettings(settings);

        var loadedNextImageBindings = newManager.GetBindingsForAction("Viewer.NextImage");
        Assert.AreEqual(1, loadedNextImageBindings.Count);
        Assert.AreEqual("Enter", loadedNextImageBindings[0].Key);
    }

    [TestMethod]
    public void KeymapManager_FormatBindingDisplay_FormatsCorrectly()
    {
        var binding1 = new KeyBindingConfig("Viewer.NextImage", InputTriggerType.Keyboard, "Space", "None");
        var display1 = KeymapManager.FormatBindingDisplay(binding1);
        Assert.AreEqual("Space", display1);

        var binding2 = new KeyBindingConfig("Viewer.ZoomIn", InputTriggerType.MouseWheelUp, string.Empty, "Control");
        var display2 = KeymapManager.FormatBindingDisplay(binding2);
        Assert.AreEqual("Control + Mouse Wheel Up", display2);
    }

    // PreferencesWindow 키맵 편집 UI 가드: "바인딩 하나를 편집하면 같은 액션의
    // 다른 바인딩이 전부 사라지는" 버그(2026-08-08)를 고정하는 테스트.

    [TestMethod]
    public void ApplyBindingEdit_EditsOneIndex_LeavesSiblingBindingsUntouched()
    {
        var existing = new List<KeyBindingConfig>
        {
            new("Viewer.FitModeFit", InputTriggerType.Keyboard, "D1", "None"),
            new("Viewer.FitModeFit", InputTriggerType.Keyboard, "NumPad1", "None"),
        };
        var replacement = new KeyBindingConfig("Viewer.FitModeFit", InputTriggerType.Keyboard, "F1", "None");

        var result = KeymapManager.ApplyBindingEdit(existing, isAdding: false, editIndex: 0, replacement);

        Assert.AreEqual(2, result.Count, "다른 바인딩이 사라지면 안 된다.");
        Assert.AreEqual("F1", result[0].Key);
        Assert.AreEqual("NumPad1", result[1].Key, "인덱스 1의 기존 바인딩은 그대로 남아야 한다.");
    }

    [TestMethod]
    public void ApplyBindingEdit_Adding_AppendsWithoutRemovingExisting()
    {
        var existing = new List<KeyBindingConfig>
        {
            new("Viewer.FitModeFit", InputTriggerType.Keyboard, "D1", "None"),
        };
        var added = new KeyBindingConfig("Viewer.FitModeFit", InputTriggerType.Keyboard, "F1", "None");

        var result = KeymapManager.ApplyBindingEdit(existing, isAdding: true, editIndex: -1, added);

        Assert.AreEqual(2, result.Count);
        Assert.AreEqual("D1", result[0].Key);
        Assert.AreEqual("F1", result[1].Key);
    }

    [TestMethod]
    public void ApplyBindingEdit_ClearingAtIndex_RemovesOnlyThatBinding()
    {
        var existing = new List<KeyBindingConfig>
        {
            new("Viewer.FitModeFit", InputTriggerType.Keyboard, "D1", "None"),
            new("Viewer.FitModeFit", InputTriggerType.Keyboard, "NumPad1", "None"),
        };

        var result = KeymapManager.ApplyBindingEdit(existing, isAdding: false, editIndex: 0, newBinding: null);

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("NumPad1", result[0].Key);
    }

    [TestMethod]
    public void ApplyBindingEdit_AddingNull_DoesNotChangeList()
    {
        var existing = new List<KeyBindingConfig>
        {
            new("Viewer.FitModeFit", InputTriggerType.Keyboard, "D1", "None"),
        };

        var result = KeymapManager.ApplyBindingEdit(existing, isAdding: true, editIndex: -1, newBinding: null);

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("D1", result[0].Key);
    }

    /// <summary>창 코드가 IsKeyActionTriggered 등으로 조회하는 액션 ID는 모두 KeymapManager에 기본값이
    /// 등록돼 있어야 한다. 핸들러만 있고 등록이 빠지면 어떤 키로도 트리거되지 않는데, 실제로
    /// Viewer.CopyOverlay(Ctrl+C 오버레이 복사)가 키맵 도입 때부터 이 상태로 한 번도 동작하지 않았다.
    /// 컴파일러가 잡지 못하는 문자열 키 불일치라 소스를 직접 훑어 가드한다.</summary>
    [TestMethod]
    public void KeymapManager_EveryActionIdUsedByWindows_IsRegistered()
    {
        var repoRoot = FindRepoRoot();
        var registered = new HashSet<string>(new KeymapManager().ActionInfos.Select(a => a.ActionId));
        var pattern = new System.Text.RegularExpressions.Regex(
            "Is(?:Key|MouseWheel|MouseButton)ActionTriggered\\(\\s*\"([^\"]+)\"");

        var missing = new List<string>();
        foreach (var relativePath in new[] { "PicZipVu/MainWindow.xaml.cs", "PicZipVu/ImageViewerWindow.xaml.cs" })
        {
            var source = System.IO.File.ReadAllText(System.IO.Path.Combine(repoRoot, relativePath));
            foreach (System.Text.RegularExpressions.Match match in pattern.Matches(source))
            {
                var actionId = match.Groups[1].Value;
                if (!registered.Contains(actionId))
                {
                    missing.Add($"{actionId} ({relativePath})");
                }
            }
        }

        Assert.AreEqual(0, missing.Count,
            "KeymapManager에 기본 바인딩이 등록되지 않은 액션이 있다: " + string.Join(", ", missing.Distinct()));
    }

    private static string FindRepoRoot()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "PicZipVu.sln")))
        {
            dir = dir.Parent;
        }

        Assert.IsNotNull(dir, "PicZipVu.sln을 찾지 못해 저장소 루트를 알 수 없다.");
        return dir!.FullName;
    }
}

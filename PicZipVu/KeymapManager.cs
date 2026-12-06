using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace PicZipVu;

/// <summary>입력 트리거 유형(키보드 또는 마우스)을 나타냅니다.</summary>
public enum InputTriggerType
{
    Keyboard,
    MouseWheelUp,
    MouseWheelDown,
    MouseMiddleClick,
    MouseXButton1, // 마우스 4번 버튼 (뒤로)
    MouseXButton2  // 마우스 5번 버튼 (앞으로)
}

/// <summary>단일 키/마우스 입력 바인딩 설정을 나타냅니다.</summary>
public class KeyBindingConfig
{
    public string ActionId { get; set; } = string.Empty;
    public InputTriggerType TriggerType { get; set; } = InputTriggerType.Keyboard;
    public string Key { get; set; } = string.Empty;
    public string Modifiers { get; set; } = "None";

    public KeyBindingConfig() { }

    public KeyBindingConfig(string actionId, InputTriggerType triggerType, string key, string modifiers)
    {
        ActionId = actionId;
        TriggerType = triggerType;
        Key = key;
        Modifiers = modifiers;
    }

    public KeyBindingConfig Clone()
    {
        return new KeyBindingConfig(ActionId, TriggerType, Key, Modifiers);
    }
}

/// <summary>단축키 액션의 메타데이터 정보입니다.</summary>
public class KeyActionInfo
{
    public string ActionId { get; }
    public string Category { get; }
    public string DisplayName { get; }
    public List<KeyBindingConfig> DefaultBindings { get; }

    public KeyActionInfo(string actionId, string category, string displayName, List<KeyBindingConfig> defaultBindings)
    {
        ActionId = actionId;
        Category = category;
        DisplayName = displayName;
        DefaultBindings = defaultBindings;
    }
}

/// <summary>애플리케이션 전체 키맵 및 마우스 매핑을 관리하는 서비스입니다.</summary>
public class KeymapManager
{
    private static KeymapManager? _instance;
    public static KeymapManager Instance => _instance ??= new KeymapManager();

    private readonly List<KeyActionInfo> _actionInfos = new();
    private List<KeyBindingConfig> _activeBindings = new();

    public IReadOnlyList<KeyActionInfo> ActionInfos => _actionInfos;

    public KeymapManager()
    {
        InitializeDefaultActions();
        ResetToDefaults();
    }

    private void InitializeDefaultActions()
    {
        // ImageViewerWindow Actions
        AddAction("Viewer.NextImage", "뷰어 탐색", "다음 이미지",
            new KeyBindingConfig("Viewer.NextImage", InputTriggerType.Keyboard, Key.Space.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.NextImage", InputTriggerType.Keyboard, Key.PageDown.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.NextImage", InputTriggerType.MouseWheelDown, string.Empty, ModifierKeys.None.ToString()));

        AddAction("Viewer.PrevImage", "뷰어 탐색", "이전 이미지",
            new KeyBindingConfig("Viewer.PrevImage", InputTriggerType.Keyboard, Key.PageUp.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.PrevImage", InputTriggerType.MouseWheelUp, string.Empty, ModifierKeys.None.ToString()));

        AddAction("Viewer.FirstImage", "뷰어 탐색", "첫 이미지로 이동",
            new KeyBindingConfig("Viewer.FirstImage", InputTriggerType.Keyboard, Key.Home.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.LastImage", "뷰어 탐색", "마지막 이미지로 이동",
            new KeyBindingConfig("Viewer.LastImage", InputTriggerType.Keyboard, Key.End.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.PrevContainer", "뷰어 탐색", "이전 컨테이너(폴더/ZIP) 이동",
            new KeyBindingConfig("Viewer.PrevContainer", InputTriggerType.Keyboard, Key.OemOpenBrackets.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.NextContainer", "뷰어 탐색", "다음 컨테이너(폴더/ZIP) 이동",
            new KeyBindingConfig("Viewer.NextContainer", InputTriggerType.Keyboard, Key.OemCloseBrackets.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.PrevSiblingFolder", "뷰어 탐색", "이전 형제 폴더의 첫 컨테이너로 이동",
            new KeyBindingConfig("Viewer.PrevSiblingFolder", InputTriggerType.Keyboard, Key.OemOpenBrackets.ToString(), ModifierKeys.Control.ToString()));

        AddAction("Viewer.NextSiblingFolder", "뷰어 탐색", "다음 형제 폴더의 첫 컨테이너로 이동",
            new KeyBindingConfig("Viewer.NextSiblingFolder", InputTriggerType.Keyboard, Key.OemCloseBrackets.ToString(), ModifierKeys.Control.ToString()));

        // Viewer Mode & Zoom
        AddAction("Viewer.FitModeFit", "보기 & 줌", "Fit 모드 (창 맞춤)",
            new KeyBindingConfig("Viewer.FitModeFit", InputTriggerType.Keyboard, Key.D1.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.FitModeFit", InputTriggerType.Keyboard, Key.NumPad1.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.FitModeHeight", "보기 & 줌", "FitHeight 모드 (세로 맞춤)",
            new KeyBindingConfig("Viewer.FitModeHeight", InputTriggerType.Keyboard, Key.D2.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.FitModeHeight", InputTriggerType.Keyboard, Key.NumPad2.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.FitModeWidth", "보기 & 줌", "FitWidth 모드 (가로 맞춤)",
            new KeyBindingConfig("Viewer.FitModeWidth", InputTriggerType.Keyboard, Key.D3.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.FitModeWidth", InputTriggerType.Keyboard, Key.NumPad3.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.FitModeActual", "보기 & 줌", "Actual 모드 (원본 크기)",
            new KeyBindingConfig("Viewer.FitModeActual", InputTriggerType.Keyboard, Key.D4.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.FitModeActual", InputTriggerType.Keyboard, Key.NumPad4.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.FitModeActual", InputTriggerType.Keyboard, Key.D0.ToString(), ModifierKeys.Control.ToString()));

        AddAction("Viewer.TwoPageLtr", "보기 & 줌", "2페이지 보기 (좌→우 LTR)",
            new KeyBindingConfig("Viewer.TwoPageLtr", InputTriggerType.Keyboard, Key.D5.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.TwoPageLtr", InputTriggerType.Keyboard, Key.NumPad5.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.TwoPageRtl", "보기 & 줌", "2페이지 보기 (우→좌 RTL)",
            new KeyBindingConfig("Viewer.TwoPageRtl", InputTriggerType.Keyboard, Key.D6.ToString(), ModifierKeys.None.ToString()),
            new KeyBindingConfig("Viewer.TwoPageRtl", InputTriggerType.Keyboard, Key.NumPad6.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.ZoomIn", "보기 & 줌", "확대",
            new KeyBindingConfig("Viewer.ZoomIn", InputTriggerType.Keyboard, Key.OemPlus.ToString(), ModifierKeys.Control.ToString()),
            new KeyBindingConfig("Viewer.ZoomIn", InputTriggerType.Keyboard, Key.Add.ToString(), ModifierKeys.Control.ToString()),
            new KeyBindingConfig("Viewer.ZoomIn", InputTriggerType.MouseWheelUp, string.Empty, ModifierKeys.Control.ToString()));

        AddAction("Viewer.ZoomOut", "보기 & 줌", "축소",
            new KeyBindingConfig("Viewer.ZoomOut", InputTriggerType.Keyboard, Key.OemMinus.ToString(), ModifierKeys.Control.ToString()),
            new KeyBindingConfig("Viewer.ZoomOut", InputTriggerType.Keyboard, Key.Subtract.ToString(), ModifierKeys.Control.ToString()),
            new KeyBindingConfig("Viewer.ZoomOut", InputTriggerType.MouseWheelDown, string.Empty, ModifierKeys.Control.ToString()));

        // Viewer Screen & Window Control
        AddAction("Viewer.FullScreen", "창 & 화면", "전체화면 토글",
            new KeyBindingConfig("Viewer.FullScreen", InputTriggerType.Keyboard, Key.Enter.ToString(), ModifierKeys.Alt.ToString()));

        AddAction("Viewer.Close", "창 & 화면", "창 닫기 (전체화면 해제)",
            new KeyBindingConfig("Viewer.Close", InputTriggerType.Keyboard, Key.Escape.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.ToggleChrome", "창 & 화면", "ToolBar / 크롬 토글",
            new KeyBindingConfig("Viewer.ToggleChrome", InputTriggerType.Keyboard, Key.Oem3.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.ShowResolution", "창 & 화면", "해상도 토스트 표시",
            new KeyBindingConfig("Viewer.ShowResolution", InputTriggerType.Keyboard, Key.OemQuestion.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.Slideshow", "창 & 화면", "슬라이드쇼 토글",
            new KeyBindingConfig("Viewer.Slideshow", InputTriggerType.Keyboard, Key.F8.ToString(), ModifierKeys.None.ToString()));

        // Viewer File Manipulation
        AddAction("Viewer.Rename", "파일 조작", "파일명 변경",
            new KeyBindingConfig("Viewer.Rename", InputTriggerType.Keyboard, Key.F2.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.Delete", "파일 조작", "현재 파일 삭제 (폴더 모드)",
            new KeyBindingConfig("Viewer.Delete", InputTriggerType.Keyboard, Key.Delete.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.DeleteArchive", "파일 조작", "ZIP/RAR 파일 자체 삭제",
            new KeyBindingConfig("Viewer.DeleteArchive", InputTriggerType.Keyboard, Key.Delete.ToString(), ModifierKeys.Shift.ToString()));

        AddAction("Viewer.DeleteZipEntry", "파일 조작", "ZIP 안의 현재 이미지만 삭제",
            new KeyBindingConfig("Viewer.DeleteZipEntry", InputTriggerType.Keyboard, Key.Delete.ToString(), ModifierKeys.Alt.ToString()));

        AddAction("Viewer.RotateCCW", "파일 조작", "반시계방향 90도 회전",
            new KeyBindingConfig("Viewer.RotateCCW", InputTriggerType.Keyboard, Key.Left.ToString(), ModifierKeys.Control.ToString()));

        AddAction("Viewer.RotateCW", "파일 조작", "시계방향 90도 회전",
            new KeyBindingConfig("Viewer.RotateCW", InputTriggerType.Keyboard, Key.Right.ToString(), ModifierKeys.Control.ToString()));

        AddAction("Viewer.SaveRotation", "파일 조작", "회전 저장",
            new KeyBindingConfig("Viewer.SaveRotation", InputTriggerType.Keyboard, Key.S.ToString(), ModifierKeys.Control.ToString()));

        AddAction("Viewer.Refresh", "파일 조작", "현재 이미지 새로고침 (디스크에서 다시 읽기)",
            new KeyBindingConfig("Viewer.Refresh", InputTriggerType.Keyboard, Key.F5.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.FileInfoOverlay", "창 & 화면", "파일명/해상도 오버레이 토글",
            new KeyBindingConfig("Viewer.FileInfoOverlay", InputTriggerType.Keyboard, Key.Tab.ToString(), ModifierKeys.None.ToString()));

        // Viewer Overlays
        AddAction("Viewer.Wd14Overlay", "메타데이터 오버레이", "WD14 태그 토글",
            new KeyBindingConfig("Viewer.Wd14Overlay", InputTriggerType.Keyboard, Key.W.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.PngTextOverlay", "메타데이터 오버레이", "PNG 텍스트 토글",
            new KeyBindingConfig("Viewer.PngTextOverlay", InputTriggerType.Keyboard, Key.T.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.ExifOverlay", "메타데이터 오버레이", "EXIF 메타데이터 토글",
            new KeyBindingConfig("Viewer.ExifOverlay", InputTriggerType.Keyboard, Key.X.ToString(), ModifierKeys.None.ToString()));

        AddAction("Viewer.CopyOverlay", "메타데이터 오버레이", "오버레이 내용 복사",
            new KeyBindingConfig("Viewer.CopyOverlay", InputTriggerType.Keyboard, Key.C.ToString(), ModifierKeys.Control.ToString()));

        // MainWindow Actions
        AddAction("Main.Refresh", "메인 탐색기", "새로고침",
            new KeyBindingConfig("Main.Refresh", InputTriggerType.Keyboard, Key.F5.ToString(), ModifierKeys.None.ToString()));

        AddAction("Main.DeleteSelected", "메인 탐색기", "선택 파일 삭제",
            new KeyBindingConfig("Main.DeleteSelected", InputTriggerType.Keyboard, Key.Delete.ToString(), ModifierKeys.None.ToString()));

        AddAction("Main.CopySelected", "메인 탐색기", "선택 파일 복사",
            new KeyBindingConfig("Main.CopySelected", InputTriggerType.Keyboard, Key.C.ToString(), ModifierKeys.Control.ToString()));

        AddAction("Main.CutSelected", "메인 탐색기", "선택 파일 잘라내기",
            new KeyBindingConfig("Main.CutSelected", InputTriggerType.Keyboard, Key.X.ToString(), ModifierKeys.Control.ToString()));

        AddAction("Main.PasteFiles", "메인 탐색기", "파일 붙여넣기",
            new KeyBindingConfig("Main.PasteFiles", InputTriggerType.Keyboard, Key.V.ToString(), ModifierKeys.Control.ToString()));

        AddAction("Main.PrevContainer", "메인 탐색기", "형제 폴더 이전 이동",
            new KeyBindingConfig("Main.PrevContainer", InputTriggerType.Keyboard, Key.OemOpenBrackets.ToString(), ModifierKeys.None.ToString()));

        AddAction("Main.NextContainer", "메인 탐색기", "형제 폴더 다음 이동",
            new KeyBindingConfig("Main.NextContainer", InputTriggerType.Keyboard, Key.OemCloseBrackets.ToString(), ModifierKeys.None.ToString()));

        AddAction("Main.NavigateBack", "메인 탐색기", "폴더 이동 기록 뒤로",
            new KeyBindingConfig("Main.NavigateBack", InputTriggerType.Keyboard, Key.Left.ToString(), ModifierKeys.Alt.ToString()),
            new KeyBindingConfig("Main.NavigateBack", InputTriggerType.MouseXButton1, string.Empty, ModifierKeys.None.ToString()));

        AddAction("Main.NavigateForward", "메인 탐색기", "폴더 이동 기록 앞으로",
            new KeyBindingConfig("Main.NavigateForward", InputTriggerType.Keyboard, Key.Right.ToString(), ModifierKeys.Alt.ToString()),
            new KeyBindingConfig("Main.NavigateForward", InputTriggerType.MouseXButton2, string.Empty, ModifierKeys.None.ToString()));
    }

    private void AddAction(string id, string category, string displayName, params KeyBindingConfig[] defaults)
    {
        _actionInfos.Add(new KeyActionInfo(id, category, displayName, defaults.ToList()));
    }

    public void ResetToDefaults()
    {
        _activeBindings = _actionInfos.SelectMany(a => a.DefaultBindings.Select(b => b.Clone())).ToList();
    }

    public void LoadFromSettings(AppSettings settings)
    {
        if (settings.Keymaps != null && settings.Keymaps.Count > 0)
        {
            _activeBindings = settings.Keymaps.Select(b => b.Clone()).ToList();

            // 저장된 키맵은 저장 시점의 액션 목록만 담고 있다. 이후 버전에서 새로 추가된
            // 액션(예: Viewer.DeleteArchive)은 저장된 목록에 아예 없으므로, 없으면 기본 바인딩을
            // 채워 넣는다 — 그러지 않으면 새 액션은 어떤 키로도 트리거되지 않는다.
            var savedActionIds = new HashSet<string>(_activeBindings.Select(b => b.ActionId));
            foreach (var action in _actionInfos)
            {
                if (!savedActionIds.Contains(action.ActionId))
                {
                    _activeBindings.AddRange(action.DefaultBindings.Select(b => b.Clone()));
                }
            }
        }
        else
        {
            ResetToDefaults();
        }
    }

    public void SaveToSettings(AppSettings settings)
    {
        settings.Keymaps = _activeBindings.Select(b => b.Clone()).ToList();
    }

    public List<KeyBindingConfig> GetBindingsForAction(string actionId)
    {
        return _activeBindings.Where(b => b.ActionId == actionId).Select(b => b.Clone()).ToList();
    }

    public void SetBindingsForAction(string actionId, List<KeyBindingConfig> newBindings)
    {
        _activeBindings.RemoveAll(b => b.ActionId == actionId);
        foreach (var binding in newBindings)
        {
            binding.ActionId = actionId;
            _activeBindings.Add(binding.Clone());
        }
    }

    /// <summary>
    /// 한 액션의 바인딩 목록에 편집 결과 하나를 반영한다 — 나머지 바인딩은 건드리지 않는다.
    /// PreferencesWindow의 키맵 편집 UI가 이 메서드를 통해 "바인딩 하나 추가/교체/삭제"를
    /// 계산한다. 과거엔 이 계산 없이 목록 전체를 새로 만들어 덮어써서, 바인딩 하나를
    /// 수정하면 같은 액션의 다른 바인딩이 전부 사라지는 문제가 있었다.
    /// </summary>
    /// <param name="existingBindings">편집 대상 액션의 현재 바인딩 목록.</param>
    /// <param name="isAdding">true면 새 바인딩을 추가한다. false면 <paramref name="editIndex"/> 위치의 바인딩을 교체/삭제한다.</param>
    /// <param name="editIndex">isAdding이 false일 때 교체·삭제할 바인딩의 인덱스.</param>
    /// <param name="newBinding">저장할 바인딩. null이면(Clear Binding) editIndex 위치를 제거한다. isAdding=true에서 null이면 아무것도 추가하지 않는다.</param>
    public static List<KeyBindingConfig> ApplyBindingEdit(List<KeyBindingConfig> existingBindings, bool isAdding, int editIndex, KeyBindingConfig? newBinding)
    {
        var result = existingBindings.Select(b => b.Clone()).ToList();

        if (isAdding)
        {
            if (newBinding != null)
            {
                result.Add(newBinding.Clone());
            }
            return result;
        }

        if (editIndex < 0 || editIndex >= result.Count)
        {
            return result;
        }

        if (newBinding != null)
        {
            result[editIndex] = newBinding.Clone();
        }
        else
        {
            result.RemoveAt(editIndex);
        }

        return result;
    }

    public List<KeyBindingConfig> GetAllActiveBindings()
    {
        return _activeBindings.Select(b => b.Clone()).ToList();
    }

    public void SetAllActiveBindings(List<KeyBindingConfig> bindings)
    {
        _activeBindings = bindings.Select(b => b.Clone()).ToList();
    }

    public bool IsKeyActionTriggered(string actionId, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;

        return _activeBindings.Any(b =>
            b.ActionId == actionId &&
            b.TriggerType == InputTriggerType.Keyboard &&
            IsKeyMatch(b.Key, key) &&
            IsModifierMatch(b.Modifiers, modifiers));
    }

    public bool IsMouseWheelActionTriggered(string actionId, MouseWheelEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        var triggerType = e.Delta > 0 ? InputTriggerType.MouseWheelUp : InputTriggerType.MouseWheelDown;

        return _activeBindings.Any(b =>
            b.ActionId == actionId &&
            b.TriggerType == triggerType &&
            IsModifierMatch(b.Modifiers, modifiers));
    }

    public bool IsMouseButtonActionTriggered(string actionId, MouseButtonEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        InputTriggerType? triggerType = e.ChangedButton switch
        {
            MouseButton.Middle => InputTriggerType.MouseMiddleClick,
            MouseButton.XButton1 => InputTriggerType.MouseXButton1,
            MouseButton.XButton2 => InputTriggerType.MouseXButton2,
            _ => null
        };

        if (!triggerType.HasValue) return false;

        return _activeBindings.Any(b =>
            b.ActionId == actionId &&
            b.TriggerType == triggerType.Value &&
            IsModifierMatch(b.Modifiers, modifiers));
    }

    public static string FormatBindingDisplay(KeyBindingConfig binding)
    {
        var modStr = FormatModifiers(binding.Modifiers);
        string mainStr = binding.TriggerType switch
        {
            InputTriggerType.Keyboard => FormatKeyDisplay(binding.Key),
            InputTriggerType.MouseWheelUp => "Mouse Wheel Up",
            InputTriggerType.MouseWheelDown => "Mouse Wheel Down",
            InputTriggerType.MouseMiddleClick => "Middle Mouse Button",
            InputTriggerType.MouseXButton1 => "Mouse Button 4 (Back)",
            InputTriggerType.MouseXButton2 => "Mouse Button 5 (Forward)",
            _ => "Unknown"
        };

        return string.IsNullOrEmpty(modStr) ? mainStr : $"{modStr} + {mainStr}";
    }

    private static string FormatModifiers(string modifiersStr)
    {
        if (string.IsNullOrEmpty(modifiersStr) || modifiersStr == "None") return string.Empty;
        var parts = modifiersStr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(" + ", parts);
    }

    private static string FormatKeyDisplay(string keyStr)
    {
        if (Enum.TryParse<Key>(keyStr, out var key))
        {
            return key switch
            {
                Key.OemOpenBrackets => "[",
                Key.OemCloseBrackets => "]",
                Key.Oem3 => "` (Backtick)",
                Key.OemQuestion => "/",
                Key.OemPlus => "+",
                Key.OemMinus => "-",
                Key.Add => "Num +",
                Key.Subtract => "Num -",
                Key.PageUp => "PgUp",
                Key.PageDown => "PgDn",
                Key.D0 => "0",
                Key.D1 => "1",
                Key.D2 => "2",
                Key.D3 => "3",
                Key.D4 => "4",
                Key.D5 => "5",
                Key.D6 => "6",
                Key.D7 => "7",
                Key.D8 => "8",
                Key.D9 => "9",
                Key.NumPad0 => "Num 0",
                Key.NumPad1 => "Num 1",
                Key.NumPad2 => "Num 2",
                Key.NumPad3 => "Num 3",
                Key.NumPad4 => "Num 4",
                _ => key.ToString()
            };
        }
        return keyStr;
    }

    private static bool IsKeyMatch(string configKeyStr, Key actualKey)
    {
        if (Enum.TryParse<Key>(configKeyStr, out var configKey))
        {
            return configKey == actualKey;
        }
        return false;
    }

    private static bool IsModifierMatch(string configModStr, ModifierKeys actualMods)
    {
        if (Enum.TryParse<ModifierKeys>(configModStr, out var configMods))
        {
            return configMods == actualMods;
        }
        return actualMods == ModifierKeys.None;
    }
}

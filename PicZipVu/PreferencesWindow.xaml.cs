using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PicZipVu;

/// <summary>키맵 그리드의 한 행 = 액션의 개별 바인딩 하나. 바인딩이 없는 액션은
/// BindingIndex = -1, HasBinding = false인 자리표시 행으로 표시한다.</summary>
public class KeymapItemViewModel
{
    public string ActionId { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string AssignedDisplay { get; set; } = string.Empty;
    public int BindingIndex { get; set; } = -1;
    public bool HasBinding { get; set; }
}

public class FileExtensionViewModel
{
    public string Extension { get; set; } = string.Empty;
    public bool IsRegistered { get; set; }
}

/// <summary>환경 설정 창입니다. UI 언어, 테마, 단축키/마우스 매핑을 변경할 수 있습니다.</summary>
public partial class PreferencesWindow : Window
{
    private readonly AppSettings _settings;
    private bool _initialized;

    private readonly ObservableCollection<KeymapItemViewModel> _keymapItems = new();
    private KeymapItemViewModel? _editingItem;
    private KeyBindingConfig? _pendingBinding;
    private bool _isAddingNewBinding;

    public PreferencesWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        Loaded += PreferencesWindow_Loaded;
    }

    private void PreferencesWindow_Loaded(object sender, RoutedEventArgs e)
    {
        SelectComboItemByTag(LanguageCombo, _settings.UiLanguage ?? "system");
        SelectComboItemByTag(ThemeCombo, _settings.ColorTheme ?? "dark");

        KeymapDataGrid.ItemsSource = _keymapItems;
        RefreshKeymapGrid();

        // Initialize Explorer Integration checkboxes from registry state
        FolderContextMenuCheck.IsChecked = ShellIntegrationHelper.IsFolderContextMenuRegistered();
        ZipContextMenuCheck.IsChecked = ShellIntegrationHelper.IsZipContextMenuRegistered();

        FileExtensionList.ItemsSource = ShellIntegrationHelper.GetImageExtensions()
            .Select(ext => new FileExtensionViewModel
            {
                Extension = ext,
                IsRegistered = ShellIntegrationHelper.IsExtensionRegistered(ext)
            })
            .ToList();

        if (ShellIntegrationHelper.IsRunningAsPackagedApp())
        {
            ExplorerIntegrationStatus.Text = "MSIX 패키지 앱에서는 'Windows 설정 > 앱 > 기본 앱'에서 셸 연결을 관리합니다.";
            FileAssociationStatus.Text = "MSIX 패키지 앱에서는 'Windows 설정 > 앱 > 기본 앱'에서 파일 연결을 관리합니다.";
        }

        RefreshThirdPartyEditorView();

        NavList.SelectedIndex = 0;
        _initialized = true;
        ShowPanel(0);
    }

    private static void SelectComboItemByTag(ComboBox comboBox, string tag)
    {
        var item = comboBox.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => string.Equals((string?)i.Tag, tag, StringComparison.OrdinalIgnoreCase));
        comboBox.SelectedItem = item ?? comboBox.Items.OfType<ComboBoxItem>().FirstOrDefault();
    }

    private void ShowPanel(int index)
    {
        LanguagePanel.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        ThemePanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        KeymapPanel.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        ExplorerIntegrationPanel.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
        FileAssociationPanel.Visibility = index == 4 ? Visibility.Visible : Visibility.Collapsed;
        ThirdPartyPanel.Visibility = index == 5 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ThirdPartyEditorBrowse_Click(object sender, RoutedEventArgs e) =>
        BrowseForEditor("이미지 편집 프로그램 선택", _settings.ExternalEditorPath, path => _settings.ExternalEditorPath = path);

    private void ThirdPartyEditorClear_Click(object sender, RoutedEventArgs e)
    {
        _settings.ExternalEditorPath = null;
        RefreshThirdPartyEditorView();
    }

    private void AdvancedEditorBrowse_Click(object sender, RoutedEventArgs e) =>
        BrowseForEditor("고급 편집 프로그램 선택", _settings.AdvancedEditorPath, path => _settings.AdvancedEditorPath = path);

    private void AdvancedEditorClear_Click(object sender, RoutedEventArgs e)
    {
        _settings.AdvancedEditorPath = null;
        RefreshThirdPartyEditorView();
    }

    /// <summary>편집 프로그램(exe)을 고르는 대화상자를 열고, 선택하면 assign으로 해당 설정에 저장한다.
    /// Edit / Adv. Edit 두 슬롯이 같은 흐름을 쓴다.</summary>
    private void BrowseForEditor(string title, string? currentPath, Action<string> assign)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = title,
            Filter = "실행 파일 (*.exe)|*.exe|모든 파일 (*.*)|*.*",
            CheckFileExists = true
        };

        if (!string.IsNullOrWhiteSpace(currentPath) && File.Exists(currentPath))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(currentPath);
            dialog.FileName = Path.GetFileName(currentPath);
        }

        if (dialog.ShowDialog(this) != true) return;

        assign(dialog.FileName);
        RefreshThirdPartyEditorView();
    }

    /// <summary>등록된 두 편집 프로그램의 경로와 상태 문구를 화면에 반영한다. 등록 후 파일이 지워지거나
    /// 옮겨졌다면 여기서 바로 알려, Edit를 눌러 보기 전에 다시 등록할 수 있게 한다.</summary>
    private void RefreshThirdPartyEditorView()
    {
        ApplyEditorView(_settings.ExternalEditorPath, ThirdPartyEditorPathBox, ThirdPartyEditorClearButton, ThirdPartyEditorStatus);
        ApplyEditorView(_settings.AdvancedEditorPath, AdvancedEditorPathBox, AdvancedEditorClearButton, AdvancedEditorStatus);
    }

    private static void ApplyEditorView(string? path, TextBox pathBox, Button clearButton, TextBlock status)
    {
        pathBox.Text = path ?? string.Empty;
        clearButton.IsEnabled = !string.IsNullOrWhiteSpace(path);

        status.Text = string.IsNullOrWhiteSpace(path)
            ? "등록된 편집 프로그램이 없습니다."
            : File.Exists(path)
                ? string.Empty
                : "등록된 경로에 파일이 없습니다. 다시 선택해 주세요.";
    }

    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowPanel(NavList.SelectedIndex < 0 ? 0 : NavList.SelectedIndex);
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initialized) return;
        if (LanguageCombo.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            _settings.UiLanguage = tag;
        }
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initialized) return;
        if (ThemeCombo.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            _settings.ColorTheme = tag;
            AppThemeResources.Apply(tag);
        }
    }

    /// <summary>액션당 한 행이 아니라 바인딩당 한 행으로 그리드를 채운다 — 그래야
    /// 바인딩을 개별적으로 선택해 수정·삭제할 수 있다. 바인딩이 없는 액션은
    /// "(None)" 자리표시 행 하나로 표시해 여전히 선택 가능하게(= Add 대상) 둔다.</summary>
    private void RefreshKeymapGrid()
    {
        _keymapItems.Clear();
        foreach (var action in KeymapManager.Instance.ActionInfos)
        {
            var bindings = KeymapManager.Instance.GetBindingsForAction(action.ActionId);

            if (bindings.Count == 0)
            {
                _keymapItems.Add(new KeymapItemViewModel
                {
                    ActionId = action.ActionId,
                    Category = action.Category,
                    DisplayName = action.DisplayName,
                    AssignedDisplay = "(None)",
                    BindingIndex = -1,
                    HasBinding = false
                });
                continue;
            }

            for (int i = 0; i < bindings.Count; i++)
            {
                _keymapItems.Add(new KeymapItemViewModel
                {
                    ActionId = action.ActionId,
                    Category = action.Category,
                    DisplayName = action.DisplayName,
                    AssignedDisplay = KeymapManager.FormatBindingDisplay(bindings[i]),
                    BindingIndex = i,
                    HasBinding = true
                });
            }
        }
    }

    private void KeymapDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        StartEditingSelectedKeymap();
    }

    private void EditKeymapButton_Click(object sender, RoutedEventArgs e)
    {
        StartEditingSelectedKeymap();
    }

    private void StartEditingSelectedKeymap()
    {
        if (KeymapDataGrid.SelectedItem is not KeymapItemViewModel item)
        {
            MessageBox.Show("Please select a shortcut item to edit.", "Keymap", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!item.HasBinding)
        {
            MessageBox.Show("이 액션에는 아직 바인딩이 없습니다. 'Add Key...'로 새로 추가하세요.", "Keymap", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _editingItem = item;
        _isAddingNewBinding = false;
        _pendingBinding = null;

        CaptureTitleText.Text = $"Edit Shortcut: [{item.DisplayName}]";
        CapturedInputText.Text = "Press a key or use mouse wheel / button...";

        KeyCaptureOverlay.Visibility = Visibility.Visible;
        KeyCaptureOverlay.Focus();
    }

    private void AddKeymapButton_Click(object sender, RoutedEventArgs e)
    {
        if (KeymapDataGrid.SelectedItem is not KeymapItemViewModel item)
        {
            MessageBox.Show("바인딩을 추가할 액션을 먼저 선택하세요.", "Keymap", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _editingItem = item;
        _isAddingNewBinding = true;
        _pendingBinding = null;

        CaptureTitleText.Text = $"Add Shortcut: [{item.DisplayName}]";
        CapturedInputText.Text = "Press a key or use mouse wheel / button...";

        KeyCaptureOverlay.Visibility = Visibility.Visible;
        KeyCaptureOverlay.Focus();
    }

    private void DeleteKeymapButton_Click(object sender, RoutedEventArgs e)
    {
        if (KeymapDataGrid.SelectedItem is not KeymapItemViewModel item)
        {
            MessageBox.Show("삭제할 바인딩을 선택하세요.", "Keymap", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!item.HasBinding)
        {
            return;
        }

        var existingBindings = KeymapManager.Instance.GetBindingsForAction(item.ActionId);
        var newBindings = KeymapManager.ApplyBindingEdit(existingBindings, isAdding: false, item.BindingIndex, newBinding: null);

        KeymapManager.Instance.SetBindingsForAction(item.ActionId, newBindings);
        KeymapManager.Instance.SaveToSettings(_settings);
        RefreshKeymapGrid();
    }

    private void KeyCaptureOverlay_KeyDown(object sender, KeyEventArgs e)
    {
        if (KeyCaptureOverlay.Visibility != Visibility.Visible) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Ignore modifier-only keypresses for final selection
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            var modsDisplay = Keyboard.Modifiers.ToString();
            CapturedInputText.Text = string.IsNullOrEmpty(modsDisplay) || modsDisplay == "None" ? "Waiting for key..." : $"{modsDisplay} + ...";
            e.Handled = true;
            return;
        }

        if (key == Key.Escape)
        {
            CancelCapturedBinding_Click(sender, e);
            e.Handled = true;
            return;
        }

        var modifiers = Keyboard.Modifiers.ToString();
        _pendingBinding = new KeyBindingConfig(_editingItem?.ActionId ?? string.Empty, InputTriggerType.Keyboard, key.ToString(), modifiers);
        CapturedInputText.Text = KeymapManager.FormatBindingDisplay(_pendingBinding);
        e.Handled = true;
    }

    private void KeyCaptureOverlay_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (KeyCaptureOverlay.Visibility != Visibility.Visible) return;

        var triggerType = e.Delta > 0 ? InputTriggerType.MouseWheelUp : InputTriggerType.MouseWheelDown;
        var modifiers = Keyboard.Modifiers.ToString();

        _pendingBinding = new KeyBindingConfig(_editingItem?.ActionId ?? string.Empty, triggerType, string.Empty, modifiers);
        CapturedInputText.Text = KeymapManager.FormatBindingDisplay(_pendingBinding);
        e.Handled = true;
    }

    private void KeyCaptureOverlay_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (KeyCaptureOverlay.Visibility != Visibility.Visible) return;

        // Skip left/right click inside dialog buttons
        if (e.ChangedButton == MouseButton.Left || e.ChangedButton == MouseButton.Right)
        {
            return;
        }

        InputTriggerType? triggerType = e.ChangedButton switch
        {
            MouseButton.Middle => InputTriggerType.MouseMiddleClick,
            MouseButton.XButton1 => InputTriggerType.MouseXButton1,
            MouseButton.XButton2 => InputTriggerType.MouseXButton2,
            _ => null
        };

        if (triggerType.HasValue)
        {
            var modifiers = Keyboard.Modifiers.ToString();
            _pendingBinding = new KeyBindingConfig(_editingItem?.ActionId ?? string.Empty, triggerType.Value, string.Empty, modifiers);
            CapturedInputText.Text = KeymapManager.FormatBindingDisplay(_pendingBinding);
            e.Handled = true;
        }
    }

    private void ClearCapturedBinding_Click(object sender, RoutedEventArgs e)
    {
        _pendingBinding = null;
        CapturedInputText.Text = "(Cleared / None)";
    }

    private void SaveCapturedBinding_Click(object sender, RoutedEventArgs e)
    {
        if (_editingItem == null) return;

        // 해당 액션의 기존 바인딩 목록에 "이 하나만" 반영한다 — 나머지 바인딩은 건드리지
        // 않는다(과거엔 전체를 새 목록으로 덮어써서, 하나를 수정하면 같은 액션의 다른
        // 바인딩이 전부 사라지는 문제가 있었다). 병합 계산은 KeymapManagerTests가 검증한다.
        var existingBindings = KeymapManager.Instance.GetBindingsForAction(_editingItem.ActionId);
        var newBindings = KeymapManager.ApplyBindingEdit(existingBindings, _isAddingNewBinding, _editingItem.BindingIndex, _pendingBinding);

        KeymapManager.Instance.SetBindingsForAction(_editingItem.ActionId, newBindings);
        KeymapManager.Instance.SaveToSettings(_settings);

        KeyCaptureOverlay.Visibility = Visibility.Collapsed;
        RefreshKeymapGrid();
    }

    private void CancelCapturedBinding_Click(object sender, RoutedEventArgs e)
    {
        KeyCaptureOverlay.Visibility = Visibility.Collapsed;
    }

    private void ResetKeymapButton_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show("Reset all shortcuts to default values?", "Reset Keymap", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
        {
            KeymapManager.Instance.ResetToDefaults();
            KeymapManager.Instance.SaveToSettings(_settings);
            RefreshKeymapGrid();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ─── Explorer Integration ───────────────────────────────────────

    private void FolderContextMenuCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_initialized) return;
        try
        {
            if (FolderContextMenuCheck.IsChecked == true)
            {
                ShellIntegrationHelper.RegisterFolderContextMenu();
                ExplorerIntegrationStatus.Text = "Folder context menu registered.";
            }
            else
            {
                ShellIntegrationHelper.UnregisterFolderContextMenu();
                ExplorerIntegrationStatus.Text = "Folder context menu unregistered.";
            }
        }
        catch (Exception ex)
        {
            ExplorerIntegrationStatus.Text = $"Error: {ex.Message}";
            FolderContextMenuCheck.IsChecked = ShellIntegrationHelper.IsFolderContextMenuRegistered();
        }
    }

    private void ZipContextMenuCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_initialized) return;
        try
        {
            if (ZipContextMenuCheck.IsChecked == true)
            {
                ShellIntegrationHelper.RegisterZipContextMenu();
                ExplorerIntegrationStatus.Text = "ZIP/CBZ context menu registered.";
            }
            else
            {
                ShellIntegrationHelper.UnregisterZipContextMenu();
                ExplorerIntegrationStatus.Text = "ZIP/CBZ context menu unregistered.";
            }
        }
        catch (Exception ex)
        {
            ExplorerIntegrationStatus.Text = $"Error: {ex.Message}";
            ZipContextMenuCheck.IsChecked = ShellIntegrationHelper.IsZipContextMenuRegistered();
        }
    }

    // ─── File Association ────────────────────────────────────────────

    private void ExtensionCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_initialized) return;
        if (sender is not CheckBox { Tag: string ext } checkBox) return;

        try
        {
            if (checkBox.IsChecked == true)
            {
                ShellIntegrationHelper.RegisterSingleExtension(ext);
                FileAssociationStatus.Text = $"{ext} 연결이 등록되었습니다.";
            }
            else
            {
                ShellIntegrationHelper.UnregisterSingleExtension(ext);
                FileAssociationStatus.Text = $"{ext} 연결이 해제되었습니다.";
            }
        }
        catch (Exception ex)
        {
            FileAssociationStatus.Text = $"Error: {ex.Message}";
            checkBox.IsChecked = ShellIntegrationHelper.IsExtensionRegistered(ext);
        }
    }
}

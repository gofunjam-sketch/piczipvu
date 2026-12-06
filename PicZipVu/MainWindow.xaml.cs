using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PicZipVu;

/// <summary>미리 보기 목록에서 사용하는 이미지 항목 모델입니다. 로드 상태와 BitmapImage를 바인딩합니다.</summary>
public class BitmapImageItem : INotifyPropertyChanged
{
    private ImageSource? _imageSource;
    private string _statusText = "loading";

    /// <summary>로드된 ImageSource입니다. null이면 아직 로드되지 않았거나 실패한 상태입니다.</summary>
    public ImageSource? ImageSource
    {
        get => _imageSource;
        private set
        {
            if (ReferenceEquals(_imageSource, value)) return;
            _imageSource = value;
            OnPropertyChanged();
        }
    }

    /// <summary>로드 상태 텍스트입니다. 성공 시 빈 문자열, 실패 시 "failed", 로딩 중 "loading".</summary>
    public string StatusText
    {
        get => _statusText;
        private set
        {
            if (string.Equals(_statusText, value, StringComparison.Ordinal)) return;
            _statusText = value;
            OnPropertyChanged();
        }
    }

    /// <summary>원본 파일 경로입니다.</summary>
    public string FilePath { get; }

    /// <summary>지정된 파일 경로로 BitmapImageItem을 초기화합니다.</summary>
    /// <param name="filePath">원본 파일 경로입니다.</param>
    public BitmapImageItem(string filePath)
    {
        FilePath = filePath;
    }

    /// <summary>이미지 로드 성공 시 호출하여 BitmapImage를 설정합니다.</summary>
    /// <param name="image">로드된 BitmapImage입니다.</param>
    public void SetLoaded(ImageSource image)
    {
        ImageSource = image;
        StatusText = string.Empty;
    }

    /// <summary>이미지 로드 실패 시 호출하여 실패 상태로 표시합니다.</summary>
    public void SetFailed()
    {
        ImageSource = null;
        StatusText = "failed";
    }

    /// <summary>속성 변경 이벤트입니다.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

/// <summary>WPF 메인 윈도우입니다. 폴더 트리 보기, 파일 목록, 이미지 미리 보기를 제공합니다.</summary>
public partial class MainWindow : Window
{
    private readonly HashSet<string> _inputFavoritePaths = new();
    /// <summary>저장돼 있지만 지금은 폴더에 접근할 수 없어 화면에 올리지 않은 즐겨찾기. 저장 때 그대로 보존한다.</summary>
    private readonly HashSet<string> _unavailableInputFavoritePaths = new();
    private readonly HistoryManager _inputHistoryManager = new();
    private readonly WorkspaceSettingsStore _settingsStore;
    private AppSettings _settings = new();
    /// <summary>현재 선택된 디렉터리 경로입니다.</summary>
    internal string? CurrentDirectoryPath { get; private set; }
    private Control? _lastFocusedControl;
    private CancellationTokenSource? _previewCts;
    private ObservableCollection<BitmapImageItem>? _previewItems;
    private Guid _currentPreviewSessionId;
    private bool _fileDragFromItem;
    private Point _fileDragStartPoint;
    private bool _previewDragFromItem;
    private Point _previewDragStartPoint;

    private bool _isLeftPaneVisible = true;
    private GridLength _leftPaneWidthBeforeHide = new(1, GridUnitType.Star);
    private GridLength _leftPaneSplitterWidthBeforeHide = new(8, GridUnitType.Pixel);

    /// <summary>탐색기 연동이나 파일 연결을 통해 전달된 시작 경로입니다.</summary>
    public string? StartupPath { get; set; }

    /// <summary>MainWindow 생성자입니다. 초기 UI를 설정하고 설정을 로드합니다.</summary>
    public MainWindow()
    {
        InitializeComponent();
        Title = BuildWindowTitle(null);
        _settingsStore = new WorkspaceSettingsStore(AppPaths.GetSettingsPath());
        this.Loaded += MainWindow_Loaded;
        this.Closing += MainWindow_Closing;
        this.KeyDown += MainWindow_KeyDown;
        this.PreviewMouseDown += MainWindow_PreviewMouseDown;
        this.Activated += MainWindow_Activated;
    }

    #region Window Events

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            SetupInitialUI();
            LoadSettings();
            AppThemeResources.Apply(_settings.ColorTheme);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"A critical error occurred during loading: {ex.Message}", "Load Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Application.Current.Shutdown();
            return;
        }

        // Handle startup path from command-line (Explorer context menu or file association)
        if (!string.IsNullOrEmpty(StartupPath))
        {
            Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    OpenViewer(null, StartupPath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to open startup path: {ex.Message}", "Startup Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        SaveSettings();
    }

    /// <summary>다른 프로세스를 활성화했다가 다시 이 창을 foreground로 가져올 때 WPF가 복원하는
    /// 키보드 포커스가 우연히 폴더 트리(leftTreeView)에 남아있는 경우가 있어, 기본 포커스 대상인
    /// fileListView로 되돌린다. 사용자가 의도적으로 focus한 다른 컨트롤(경로 입력창, 입력 이력 등)은
    /// 건드리지 않는다.</summary>
    private void MainWindow_Activated(object? sender, EventArgs e)
    {
        if (_focusFileListOnActivate)
        {
            _focusFileListOnActivate = false;
            FocusFileListNow();
        }
        else if (leftTreeView.IsKeyboardFocusWithin)
        {
            fileListView.Focus();
        }

        // 다른 프로그램(외부 편집기 등)에서 폴더 내용을 바꿨을 수 있으니 확인해 달라졌으면 갱신한다.
        _ = RefreshFileListIfChangedAsync();
    }

    /// <summary>뷰어가 닫힌 직후 true — 이어지는 메인 창 활성화(Activated)에서 파일 목록으로 포커스를 준다.</summary>
    private bool _focusFileListOnActivate;

    /// <summary>ImageViewerWindow가 닫힌 뒤 호출된다. 포커스를 항상 파일 목록(선택 항목)으로 돌린다.
    /// 메인 창 활성화가 이 호출보다 먼저/나중 어느 쪽이든 결과가 같도록, 지금(입력 큐 순서)과
    /// 다음 Activated 양쪽에서 적용한다.</summary>
    internal void FocusFileListAfterViewerClosed()
    {
        _focusFileListOnActivate = true;
        Dispatcher.BeginInvoke(new Action(FocusFileListNow), DispatcherPriority.Input);
    }

    private void FocusFileListNow()
    {
        _lastFocusedControl = fileListView;
        var index = fileListView.SelectedIndex;
        if (index >= 0)
        {
            FocusFileListViewItem(index);
        }
        else
        {
            fileListView.Focus();
        }
    }

    private void Preferences_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new PreferencesWindow(_settings)
            {
                Owner = this
            };
            dialog.ShowDialog();
            SaveSettings(captureCurrentWorkspace: false);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open preferences: {ex.Message}", "Preferences", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void MainWindow_KeyDown(object sender, KeyEventArgs e)
    {
        var km = KeymapManager.Instance;

        if (km.IsKeyActionTriggered("Main.Refresh", e))
        {
            RefreshControl(_lastFocusedControl);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Main.DeleteSelected", e) && _lastFocusedControl == fileListView)
        {
            DeleteSelectedFile();
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Main.CopySelected", e) && _lastFocusedControl == fileListView)
        {
            CopySelectedFilesToClipboard(isCut: false);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Main.CutSelected", e) && _lastFocusedControl == fileListView)
        {
            CopySelectedFilesToClipboard(isCut: true);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Main.PasteFiles", e) && _lastFocusedControl == fileListView)
        {
            _ = PasteFilesFromClipboardAsync();
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Main.NavigateBack", e))
        {
            NavigateFolderHistoryBack();
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Main.NavigateForward", e))
        {
            NavigateFolderHistoryForward();
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Main.PrevContainer", e))
        {
            NavigateSiblingFolderInFileList(-1);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Main.NextContainer", e))
        {
            NavigateSiblingFolderInFileList(1);
            e.Handled = true;
            return;
        }
    }

    private void MainWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        var km = KeymapManager.Instance;

        if (km.IsMouseButtonActionTriggered("Main.NavigateBack", e))
        {
            NavigateFolderHistoryBack();
            e.Handled = true;
            return;
        }

        if (km.IsMouseButtonActionTriggered("Main.NavigateForward", e))
        {
            NavigateFolderHistoryForward();
            e.Handled = true;
            return;
        }
    }

    private void SetupInitialUI()
    {
        // Capture initial layout widths so we can restore them after hiding.
        _leftPaneWidthBeforeHide = LeftPaneColumn.Width;
        _leftPaneSplitterWidthBeforeHide = LeftPaneSplitterColumn.Width;

        foreach (var drive in Directory.GetLogicalDrives())
        {
            var leftItem = new TreeViewItem { Header = drive, Tag = drive };
            leftItem.Items.Add(null);
            leftItem.Expanded += Folder_Expanded;
            leftItem.ContextMenu = CreateInputFolderContextMenu();
            leftTreeView.Items.Add(leftItem);
        }

        leftTreeView.SelectedItemChanged += TreeView_SelectedItemChanged;
        fileListView.SelectionChanged += FileListView_SelectionChanged;
        fileListView.PreviewKeyDown += FileListView_PreviewKeyDown;
        fileListView.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler(FileListViewHeader_Click));
        fileListView.PreviewMouseLeftButtonDown += fileListView_PreviewMouseLeftButtonDown;
        fileListView.PreviewMouseLeftButtonUp += (s, ev) => _fileDragFromItem = false;
        fileListView.MouseMove += fileListView_MouseMove;
        fileListView.SizeChanged += FileListView_SizeChanged;
        imagePreviewList.PreviewMouseLeftButtonDown += imagePreviewList_PreviewMouseLeftButtonDown;
        imagePreviewList.PreviewMouseLeftButtonUp += (s, ev) => _previewDragFromItem = false;
        imagePreviewList.MouseMove += imagePreviewList_MouseMove;
        imagePreviewFit.PreviewMouseLeftButtonDown += imagePreviewFit_PreviewMouseLeftButtonDown;
        imagePreviewFit.PreviewMouseLeftButtonUp += (s, ev) => _previewDragFromItem = false;
        imagePreviewFit.MouseMove += imagePreviewFit_MouseMove;

        leftTreeView.GotFocus += (s, ev) => _lastFocusedControl = leftTreeView;
        fileListView.GotFocus += (s, ev) => _lastFocusedControl = fileListView;
        inputHistoryListView.GotFocus += (s, ev) => _lastFocusedControl = inputHistoryListView;

        UpdateLeftPaneToggleAvailability();
    }

    #endregion

    #region Settings & Workspace Management

/// <summary>LoadSettings가 설정 파일 읽기에 실패했는지 여부. true면 원본 보존을 위해 저장하지 않는다.</summary>
    private bool _settingsLoadFailed;

private void SaveSettings(bool captureCurrentWorkspace = true)
    {
        if (_settingsLoadFailed) return;

        try
        {
            if (captureCurrentWorkspace)
            {
                if (string.IsNullOrEmpty(_settings.CurrentWorkspaceName) ||
                    !_settings.Workspaces.ContainsKey(_settings.CurrentWorkspaceName))
                {
                    // Ensure we have a valid workspace to save into
                    _settings.CurrentWorkspaceName ??= "Default";
                    if (!_settings.Workspaces.ContainsKey(_settings.CurrentWorkspaceName))
                    {
                        _settings.Workspaces[_settings.CurrentWorkspaceName] = new Workspace();
                    }
                }

                var currentWorkspace = _settings.Workspaces[_settings.CurrentWorkspaceName] ?? new Workspace();
                currentWorkspace.InputFavoritePaths = _inputFavoritePaths
                    .Concat(_unavailableInputFavoritePaths.Where(p => !_inputFavoritePaths.Contains(p)))
                    .ToList();
                currentWorkspace.InputHistoryPaths = _inputHistoryManager.Paths.ToList();
                currentWorkspace.SelectedPath = (leftTreeView.SelectedItem as TreeViewItem)?.Tag as string;
                _settings.Workspaces[_settings.CurrentWorkspaceName] = currentWorkspace;
            }

            _settingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to save settings: {ex.Message}");
        }
    }

private void LoadSettings()
    {
        try
        {
            _settings = _settingsStore.Load();
            KeymapManager.Instance.LoadFromSettings(_settings);
        }
        catch (Exception ex)
        {
            // 읽기에 실패한 채로 빈 설정으로 시작하면 곧 이어지는 저장이 원래 파일을 빈 설정으로 덮어써
            // 즐겨찾기·히스토리·단축키가 통째로 사라진다. 특히 더 새로운 스키마로 저장된 파일을 예전 빌드
            // (예: 이전에 만든 MSIX)가 읽을 때 NotSupportedException으로 여기 들어온다. 이번 실행에서는
            // 저장을 막아 원본을 보존한다.
            _settingsLoadFailed = true;
            MessageBox.Show(
                $"Failed to load settings: {ex.Message}\n\n기존 설정 파일을 덮어쓰지 않도록 이번 실행에서는 설정을 저장하지 않습니다.");
            _settings = new AppSettings();
            KeymapManager.Instance.LoadFromSettings(_settings);
        }

        UpdateWorkspaceMenu();
        var workspaceToLoad = _settings.CurrentWorkspaceName ?? _settings.Workspaces.Keys.FirstOrDefault();
        if (!string.IsNullOrEmpty(workspaceToLoad))
        {
            LoadWorkspace(workspaceToLoad);
        }
        else
        {
            // Create initial workspace if none exist
            _settings.CurrentWorkspaceName = "Default";
            _settings.Workspaces["Default"] = new Workspace();
            ClearWorkspace();
            SaveSettings();
        }
    }

    private void LoadWorkspace(string workspaceName)
    {
        if (!_settings.Workspaces.TryGetValue(workspaceName, out var workspace)) return;

        ClearWorkspace();

        // 지금 접근할 수 없는 경로(연결 안 된 외장/네트워크 드라이브 등)는 화면에는 올리지 않되 버리지도
        // 않는다. 버리면 다음 저장 때 파일에서도 영구히 지워진다.
        foreach (var favoritePath in workspace.InputFavoritePaths)
        {
            if (Directory.Exists(favoritePath))
            {
                AddInputFavorite(favoritePath);
            }
            else if (!string.IsNullOrEmpty(favoritePath))
            {
                _unavailableInputFavoritePaths.Add(favoritePath);
            }
        }
        _inputHistoryManager.Load(workspace.InputHistoryPaths);
        RefreshInputHistoryView();

        if (!string.IsNullOrEmpty(workspace.SelectedPath) && Directory.Exists(workspace.SelectedPath))
        {
            SelectTreeViewItemByPath(leftTreeView, workspace.SelectedPath);
        }

        _settings.CurrentWorkspaceName = workspaceName;
        Title = BuildWindowTitle(workspaceName);
    }

    /// <summary>메인 창 제목을 만든다: "PicZipVu 1.0.0 - 워크스페이스" (워크스페이스가 없으면 "PicZipVu 1.0.0").
    /// 버전은 실행 중인 어셈블리 버전(PicZipVu.csproj의 Version)에서 읽는다.</summary>
    private static string BuildWindowTitle(string? workspaceName)
    {
        var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        var appName = version == null ? "PicZipVu" : $"PicZipVu {version.Major}.{version.Minor}.{version.Build}";
        return string.IsNullOrEmpty(workspaceName) ? appName : $"{appName} - {workspaceName}";
    }

    private void ClearWorkspace()
    {
        inputFavoritesPanel.Children.Clear();
        _inputFavoritePaths.Clear();
        _unavailableInputFavoritePaths.Clear();
        _inputHistoryManager.Clear();
        RefreshInputHistoryView();

        if (leftTreeView.Items.Count > 0 && leftTreeView.Items[0] is TreeViewItem item)
        {
            item.IsSelected = true;
        }
        _settings.CurrentWorkspaceName = null;
        Title = BuildWindowTitle(null);
    }

    private void UpdateWorkspaceMenu()
    {
        var itemsToRemove = WorkspaceMenu.Items.OfType<MenuItem>().Where(i => "Workspace".Equals(i.Tag)).ToList();
        itemsToRemove.ForEach(item => WorkspaceMenu.Items.Remove(item));

        // Append saved workspaces after the static items (and the separator already in XAML).
        foreach (var workspaceName in _settings.Workspaces.Keys.OrderBy(k => k))
        {
            var menuItem = new MenuItem
            {
                Header = workspaceName,
                Tag = "Workspace",
                IsCheckable = true,
                IsChecked = string.Equals(_settings.CurrentWorkspaceName, workspaceName, StringComparison.Ordinal)
            };
            menuItem.Click += SavedWorkspace_Click;
            WorkspaceMenu.Items.Add(menuItem);
        }

        if (_settings.Workspaces.Count == 0)
        {
            WorkspaceMenu.Items.Add(new MenuItem
            {
                Header = "(No saved workspaces)",
                Tag = "Workspace",
                IsEnabled = false
            });
        }
    }

    private void StartNewWorkspace_Click(object sender, RoutedEventArgs e) => ClearWorkspace();

    private void SaveWorkspaceAs_Click(object sender, RoutedEventArgs e)
    {
        string suggestedName = $"Workspace {DateTime.Now:yyyy-MM-dd HH.mm.ss}";
        var dialog = new WorkspaceNameDialog("Save Workspace As", "Workspace name", suggestedName)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        string newWorkspaceName = dialog.ResultName.Trim();
        if (string.IsNullOrWhiteSpace(newWorkspaceName))
        {
            return;
        }

        if (_settings.Workspaces.ContainsKey(newWorkspaceName))
        {
            MessageBox.Show("A workspace with that name already exists.", "Workspace", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var newWorkspace = new Workspace
        {
            SelectedPath = (leftTreeView.SelectedItem as TreeViewItem)?.Tag as string,
            InputFavoritePaths = _inputFavoritePaths.ToList(),
            InputHistoryPaths = _inputHistoryManager.Paths.ToList()
        };

        _settings.Workspaces[newWorkspaceName] = newWorkspace;
        _settings.CurrentWorkspaceName = newWorkspaceName;
        Title = BuildWindowTitle(newWorkspaceName);

        UpdateWorkspaceMenu();
        SaveSettings();
        MessageBox.Show($"Workspace '{newWorkspaceName}' saved.", "Workspace Saved");
    }

    private void ManageWorkspaces_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var previousCurrent = _settings.CurrentWorkspaceName;
            SaveSettings();

            var window = new WorkspaceManagerWindow(_settings)
            {
                Owner = this
            };

            var result = window.ShowDialog();

            if (window.HasChanges || result == true)
            {
                SaveSettings(captureCurrentWorkspace: false);
                UpdateWorkspaceMenu();

                if (!string.Equals(previousCurrent, _settings.CurrentWorkspaceName, StringComparison.Ordinal) &&
                    !string.IsNullOrEmpty(_settings.CurrentWorkspaceName) &&
                    _settings.Workspaces.ContainsKey(_settings.CurrentWorkspaceName))
                {
                    Title = BuildWindowTitle(_settings.CurrentWorkspaceName);
                }

                if (!string.IsNullOrEmpty(previousCurrent) && string.IsNullOrEmpty(_settings.CurrentWorkspaceName))
                {
                    ClearWorkspace();
                }
            }

            if (!string.IsNullOrWhiteSpace(window.RequestedOpenWorkspaceName))
            {
                SaveSettings();
                LoadWorkspace(window.RequestedOpenWorkspaceName);
                UpdateWorkspaceMenu();
                SaveSettings(captureCurrentWorkspace: false);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to manage workspaces: {ex.Message}", "Workspace", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SavedWorkspace_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Header: string workspaceName } && !string.IsNullOrEmpty(workspaceName))
        {
            SaveSettings();
            LoadWorkspace(workspaceName);
            UpdateWorkspaceMenu();
        }
    }

    private bool TryGetCurrentWorkspace(out Workspace workspace)
    {
        workspace = null!;

        if (string.IsNullOrWhiteSpace(_settings.CurrentWorkspaceName) ||
            !_settings.Workspaces.TryGetValue(_settings.CurrentWorkspaceName, out var maybeWorkspace) ||
            maybeWorkspace is null)
        {
            MessageBox.Show("No workspace is selected. Save/open a workspace first.", "Workspace",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        workspace = maybeWorkspace;
        return true;
    }

    #endregion

    #region UI Interaction & File Operations

    private void RefreshControl(Control? control)
    {
        if (control == leftTreeView)
        {
            if (((TreeView)control).SelectedItem is TreeViewItem selectedItem) RefreshTreeViewItem(selectedItem);
        }
        else if (control == fileListView)
        {
            RefreshFileListPreservingSelection();
        }
    }

    /// <summary>현재 폴더의 파일 목록을 다시 읽되, 선택 항목을 같은 경로 기준으로 되살린다. UpdateFileListView만
    /// 부르면 목록이 비워지며 선택이 풀리고 미리보기도 사라진다 — 외부 편집기에서 이미지를 저장하고 돌아왔을 때
    /// 선택이 유지돼야 미리보기도 새 이미지로 다시 읽힌다. F5와 창 활성화 시 갱신이 함께 쓴다.</summary>
    private void RefreshFileListPreservingSelection()
    {
        if (leftTreeView.SelectedItem is not TreeViewItem directoryItem) return;

        var selectedPaths = fileListView.SelectedItems.OfType<FileItem>()
            .Where(i => !i.IsParent && !string.IsNullOrEmpty(i.FullPath))
            .Select(i => i.FullPath)
            .ToList();

        // UpdateFileListView는 경로 입력창 내용을 현재 폴더 경로로 덮어쓴다. 사용자가 경로를 입력하던 중에
        // 창 활성화 갱신이 끼어들면 그 입력이 사라지므로, 입력 중이었다면 되돌린다.
        var wasTypingPath = FolderPathTextBox.IsKeyboardFocusWithin;
        var typedPath = FolderPathTextBox.Text;
        var selectionStart = FolderPathTextBox.SelectionStart;
        var selectionLength = FolderPathTextBox.SelectionLength;

        UpdateFileListView(directoryItem);

        if (wasTypingPath)
        {
            FolderPathTextBox.Text = typedPath;
            FolderPathTextBox.Select(selectionStart, selectionLength);
        }

        if (selectedPaths.Count > 0)
        {
            // 사용자가 지금 있는 곳(경로 입력창 등)의 포커스를 빼앗지 않는다.
            SelectFileListItemsByPaths(selectedPaths, focus: false);
        }
    }

    /// <summary>한 번에 하나만 도는 변경 확인이 진행 중인지 여부.</summary>
    private bool _isCheckingFolderChanges;

    /// <summary>창이 다시 활성화됐을 때, 보고 있는 폴더의 내용이 화면의 목록과 달라졌으면 갱신한다.
    /// 외부 편집기에서 저장하고 돌아오는 흐름을 상시 폴더 감시 없이 처리하기 위한 것이다. 디스크 확인은
    /// 백그라운드에서 하므로(느린 네트워크 드라이브여도 창 전환이 멈추지 않는다), 달라진 게 없으면 목록을
    /// 건드리지 않아 창을 오갈 때마다 선택·미리보기가 깜빡이지 않는다.</summary>
    private async Task RefreshFileListIfChangedAsync()
    {
        if (_isCheckingFolderChanges) return;
        if (leftTreeView.SelectedItem is not TreeViewItem item || item.Tag is not string path || string.IsNullOrWhiteSpace(path)) return;

        _isCheckingFolderChanges = true;
        try
        {
            long onDisk;
            try
            {
                onDisk = await Task.Run(() => FolderListingSignature.ComputeForDirectory(path));
            }
            catch (Exception)
            {
                // 폴더가 사라졌거나 드라이브 연결이 끊겼다. 알 수 없으니 화면은 그대로 둔다.
                return;
            }

            // 확인하는 사이 다른 폴더로 이동했다면 이 결과는 낡은 것이다.
            if (leftTreeView.SelectedItem is not TreeViewItem current ||
                !string.Equals(current.Tag as string, path, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var shown = FolderListingSignature.Compute(fileListView.Items.OfType<FileItem>()
                .Where(i => !i.IsParent)
                .Select(i => i.IsDirectory
                    ? FolderListingSignature.Entry.ForDirectory(i.Name)
                    : FolderListingSignature.Entry.ForFile(i.Name, i.SizeBytes, i.LastWriteTime ?? default)));

            if (shown != onDisk)
            {
                RefreshFileListPreservingSelection();
            }
        }
        finally
        {
            _isCheckingFolderChanges = false;
        }
    }

    private void RefreshTreeViewItem(TreeViewItem item)
    {
        var expandedChildren = item.IsExpanded
            ? item.Items
                .OfType<TreeViewItem>()
                .Where(i => i.IsExpanded)
                .Select(i => i.Tag)
                .OfType<string>()
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        item.Items.Clear();
        var path = (string)item.Tag;
        try
        {
            var contextMenu = CreateInputFolderContextMenu();

            foreach (var dir in Directory.GetDirectories(path))
            {
                var subItem = new TreeViewItem { Header = Path.GetFileName(dir), Tag = dir };
                subItem.Items.Add(null);
                subItem.Expanded += Folder_Expanded;
                subItem.ContextMenu = contextMenu;
                item.Items.Add(subItem);
                if (expandedChildren.Contains(dir)) subItem.IsExpanded = true;
            }
        }
        catch { /* Ignore errors */ }
    }

    private void DeleteSelectedFile()
    {
        if (fileListView.SelectedItems.Count == 0) return;
        if (leftTreeView.SelectedItem is not TreeViewItem directoryItem) return;

var directoryPath = (string)directoryItem.Tag;
        var fileItems = fileListView.SelectedItems.OfType<FileItem>().ToList();
        var filePaths = fileItems.Select(item => item.FullPath).Where(p => !string.IsNullOrEmpty(p) && !File.GetAttributes(p).HasFlag(FileAttributes.Directory)).ToList();
        var minIndex = GetMinIndexOfFiles(fileItems);

        var confirmMessage = filePaths.Count <= 5 ? $"Are you sure you want to delete:\n\n{string.Join("\n", fileItems.Select(i => i.Name))}" : $"Are you sure you want to delete {filePaths.Count} file(s)?";
        if (MessageBox.Show(confirmMessage, "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        int errorCount = filePaths.Count(filePath => {
            try
            {
                if (File.Exists(filePath))
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                        filePath,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                return false;
            }
            catch (Exception ex) { Console.WriteLine($"Error deleting file {filePath}: {ex.Message}"); return true; }
        });

        if (errorCount > 0) MessageBox.Show($"Failed to delete {errorCount} file(s).", "Delete Error", MessageBoxButton.OK, MessageBoxImage.Error);
        RefreshFileListAfterRemoval(directoryItem, minIndex);
    }
    
private void MoveFileToFolder(string sourceFilePath, string targetFolder)
    {
        if (!File.Exists(sourceFilePath)) return;
        try
        {
            File.Move(sourceFilePath, Path.Combine(targetFolder, Path.GetFileName(sourceFilePath)));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error moving file: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>선택한 파일을 OS 클립보드(CF_HDROP)에 올린다. Windows 탐색기와 클립보드를 공유하므로
    /// 탐색기 <-> PicZipVu 간 복사/잘라내기/붙여넣기가 서로 호환된다. isCut이면 CF_PREFERREDDROPEFFECT를
    /// Move로 실어, 탐색기가 잘라내기 아이콘(반투명)으로 표시하고 붙여넣을 때 이동을 수행하도록 한다.</summary>
    private void CopySelectedFilesToClipboard(bool isCut)
    {
        var filePaths = fileListView.SelectedItems.OfType<FileItem>()
            .Where(i => !i.IsDirectory && !i.IsParent && !string.IsNullOrEmpty(i.FullPath) && File.Exists(i.FullPath))
            .Select(i => i.FullPath)
            .ToArray();
        if (filePaths.Length == 0) return;

        var fileList = new System.Collections.Specialized.StringCollection();
        fileList.AddRange(filePaths);

        var dataObject = new DataObject();
        dataObject.SetFileDropList(fileList);

        var effect = isCut ? DragDropEffects.Move : DragDropEffects.Copy;
        using var effectStream = new MemoryStream(BitConverter.GetBytes((int)effect));
        dataObject.SetData("Preferred DropEffect", effectStream);

        Clipboard.SetDataObject(dataObject, true);

        ToastPopup.Show(this, isCut ? $"{filePaths.Length}개 파일 잘라내기" : $"{filePaths.Length}개 파일 복사됨");
    }

    /// <summary>선택된 항목 중 실제 이미지 파일(폴더/상위(..) 항목 제외)의 전체 경로 목록을 반환합니다.
    /// 우클릭 메뉴(Edit, Resize)를 보여줄지 판단하는 데도, 실행 시 대상 목록을 만드는 데도 쓰인다.</summary>
    private List<string> GetSelectedImagePaths()
    {
        return fileListView.SelectedItems.OfType<FileItem>()
            .Where(i => !i.IsDirectory && !i.IsParent && !string.IsNullOrEmpty(i.FullPath)
                        && File.Exists(i.FullPath) && ImageFileHelper.IsSupportedImageFile(i.FullPath))
            .Select(i => i.FullPath)
            .ToList();
    }

    /// <summary>선택된 이미지 중 Magick.NET으로 다시 저장해도 되는 것(리사이즈·변환 대상)만 반환합니다. GIF는
    /// 제외한다 — 한 프레임만 다시 저장하면 애니메이션이 깨지는데, 이는 회전 기능이 GIF를 거부하는 것
    /// (ImageViewerWindow.RotateCurrentImage)과 같은 이유다. (Edit는 파일을 외부 프로그램에 넘길 뿐
    /// 다시 쓰지 않으므로 GIF도 허용한다.)</summary>
    private List<string> GetSelectedImagePathsForResize()
    {
        return GetSelectedImagePaths()
            .Where(path => !string.Equals(Path.GetExtension(path), ".gif", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>선택된 항목에 이미지가 하나도 없으면 컨텍스트 메뉴 자체를 띄우지 않는다. 있으면 항목별로
    /// 해당되는 것만 보여준다(예: GIF만 선택하면 Edit만 보이고 Resize는 숨긴다).</summary>
    private void FileListView_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (GetSelectedImagePaths().Count == 0)
        {
            e.Handled = true;
            return;
        }

        // Resize와 Convert는 둘 다 파일을 다시 저장하므로 대상 조건(GIF 제외)이 같다.
        var canRewrite = GetSelectedImagePathsForResize().Count > 0;
        foreach (var item in fileListView.ContextMenu.Items.OfType<MenuItem>())
        {
            if (item.Tag as string is "Resize" or "Convert" or "RemoveTags")
            {
                item.Visibility = canRewrite ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }

    /// <summary>선택된 이미지들을 Preferences에 등록한 일반 편집 프로그램(Edit)으로 연다.</summary>
    private void EditImage_Click(object sender, RoutedEventArgs e) =>
        OpenSelectedImagesInEditor(_settings.ExternalEditorPath, menuName: "Edit", editorLabel: "편집 프로그램");

    /// <summary>선택된 이미지들을 Preferences에 등록한 고급 편집 프로그램(Adv. Edit)으로 연다.
    /// 다중 선택 처리(5개 이상이면 확인)는 Edit와 완전히 같다.</summary>
    private void AdvancedEditImage_Click(object sender, RoutedEventArgs e) =>
        OpenSelectedImagesInEditor(_settings.AdvancedEditorPath, menuName: "Adv. Edit", editorLabel: "고급 편집 프로그램");

    /// <summary>선택된 이미지들을 지정한 외부 편집 프로그램으로 연다. 5개 이상이면 먼저 확인을 받고, '예'일
    /// 때만 실행한다. Edit와 Adv. Edit가 등록 경로와 문구만 달리해 이 흐름을 공유한다.</summary>
    /// <param name="editorPath">등록된 편집 프로그램 경로입니다(미등록이면 null).</param>
    /// <param name="menuName">메시지 상자 제목으로 쓰는 메뉴 이름입니다.</param>
    /// <param name="editorLabel">메시지에서 가리킬 프로그램 이름입니다(예: "편집 프로그램").</param>
    private void OpenSelectedImagesInEditor(string? editorPath, string menuName, string editorLabel)
    {
        var imagePaths = GetSelectedImagePaths();
        if (imagePaths.Count == 0) return;

        // 등록 여부를 먼저 확인한다 — 편집기가 없는데 "5개를 편집하시겠습니까?"를 묻고 실패하면 헛수고다.
        if (string.IsNullOrWhiteSpace(editorPath))
        {
            MessageBox.Show(
                $"{editorLabel}이 등록되어 있지 않습니다.\nPreferences > 3rd Party Software에서 먼저 등록해 주세요.",
                menuName, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!File.Exists(editorPath))
        {
            MessageBox.Show(
                $"등록된 {editorLabel}을 찾을 수 없습니다:\n{editorPath}\n\nPreferences > 3rd Party Software에서 다시 등록해 주세요.",
                menuName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (ExternalEditorLauncher.RequiresConfirmation(imagePaths.Count) &&
            MessageBox.Show($"이미지 {imagePaths.Count}개를 편집하시겠습니까?", menuName,
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            ExternalEditorLauncher.Launch(editorPath, imagePaths);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"{editorLabel}을 실행하지 못했습니다: {ex.Message}", menuName,
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>선택된 이미지 파일들을 일괄 리사이즈하는 대화상자를 연다.</summary>
    private void ResizeImage_Click(object sender, RoutedEventArgs e)
    {
        var imagePaths = GetSelectedImagePathsForResize();
        if (imagePaths.Count == 0) return;

        var dialog = new ResizeImageWindow(_settings, imagePaths) { Owner = this };
        dialog.ShowDialog();

        // 저장된 프리셋이 바뀌었을 수 있으니 취소했든 실행했든 항상 저장한다 (Preferences_Click과 동일 패턴).
        SaveSettings(captureCurrentWorkspace: false);

        if (leftTreeView.SelectedItem is TreeViewItem directoryItem)
        {
            UpdateFileListView(directoryItem);
        }
    }

    /// <summary>선택된 이미지 파일들을 PNG/JPG로 일괄 변환하는 대화상자를 연다. 원본은 지우지 않고 새 파일을
    /// 만들기만 하므로, 끝난 뒤 파일 목록을 갱신해 새 파일이 보이게 한다.</summary>
    private void ConvertImage_Click(object sender, RoutedEventArgs e)
    {
        var imagePaths = GetSelectedImagePathsForResize();
        if (imagePaths.Count == 0) return;

        var dialog = new ConvertImageWindow(imagePaths) { Owner = this };
        dialog.ShowDialog();

        if (leftTreeView.SelectedItem is TreeViewItem directoryItem)
        {
            UpdateFileListView(directoryItem);
        }
    }

    /// <summary>선택된 이미지들에서 WD14/PNG 텍스트/EXIF 태그를 모두 지우는 대화상자를 연다. 파일 내용이
    /// 바뀌므로 끝난 뒤 파일 목록을 갱신한다.</summary>
    private void RemoveTags_Click(object sender, RoutedEventArgs e)
    {
        var imagePaths = GetSelectedImagePathsForResize();
        if (imagePaths.Count == 0) return;

        new RemoveTagsWindow(imagePaths) { Owner = this }.ShowDialog();

        if (leftTreeView.SelectedItem is TreeViewItem directoryItem)
        {
            UpdateFileListView(directoryItem);
        }
    }

    /// <summary>진행률 팝업을 띄우기 전에 기다리는 시간. 이 시간 안에 끝나는 작은 붙여넣기는
    /// 팝업이 깜빡이지 않도록 넘어간다 (탐색기의 복사 대화상자와 동일한 지연 표시 방식).</summary>
    private static readonly TimeSpan FileOperationProgressShowDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>클립보드(CF_HDROP)의 파일들을 현재 폴더에 붙여넣는다. CF_PREFERREDDROPEFFECT가 Move면
    /// 이동(잘라내기), 그 외에는 복사로 처리한다. 대상 폴더에 동명 파일이 있으면 탐색기처럼
    /// "이름 (2).ext" 형태로 고유한 이름을 만들어 붙여넣는다. 대용량 파일에서 UI가 멈춘 것처럼
    /// 보이지 않도록 실제 복사/이동은 백그라운드 스레드에서 수행하고, 작업이 금방 끝나지 않으면
    /// 작은 진행률 팝업(FileOperationProgressWindow)을 띄운다.</summary>
    private async Task PasteFilesFromClipboardAsync()
    {
        if (!Clipboard.ContainsFileDropList()) return;
        if (leftTreeView.SelectedItem is not TreeViewItem directoryItem) return;

        var targetDir = directoryItem.Tag as string;
        if (string.IsNullOrWhiteSpace(targetDir) || !Directory.Exists(targetDir)) return;

        var sourceFiles = Clipboard.GetFileDropList().Cast<string>()
            .Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
            .ToArray();
        if (sourceFiles.Length == 0) return;

        var isCut = IsClipboardPreferredDropEffectMove();

        var plannedOps = new List<(string Source, string Dest, long Size)>();
        foreach (var sourcePath in sourceFiles)
        {
            if (isCut && string.Equals(Path.GetDirectoryName(sourcePath), targetDir.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                // Same-folder cut+paste is a no-op, matching Explorer.
                continue;
            }

            var destPath = GetUniqueDestinationPath(targetDir, Path.GetFileName(sourcePath));
            long size;
            try { size = new FileInfo(sourcePath).Length; } catch { size = 0; }
            plannedOps.Add((sourcePath, destPath, size));
        }
        if (plannedOps.Count == 0) return;

        var totalBytes = plannedOps.Sum(op => op.Size);
        var progressWindow = new FileOperationProgressWindow(isCut, plannedOps.Count, totalBytes) { Owner = this };
        var cts = new CancellationTokenSource();
        progressWindow.CancelRequested += (_, _) => cts.Cancel();

        var progress = new Progress<FileOperationProgressInfo>(progressWindow.UpdateProgress);

        var copyTask = Task.Run(() => RunFileOperations(plannedOps, isCut, totalBytes, progress, cts.Token), cts.Token);

        var firstCompleted = await Task.WhenAny(copyTask, Task.Delay(FileOperationProgressShowDelay));
        var windowShown = firstCompleted != copyTask;
        if (windowShown)
        {
            progressWindow.Show();
        }

        var (pastedPaths, errorCount, canceled) = await copyTask;

        if (windowShown)
        {
            progressWindow.Close();
        }

        if (errorCount > 0)
        {
            MessageBox.Show($"Failed to paste {errorCount} file(s).", "Paste Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        if (canceled && pastedPaths.Count > 0)
        {
            ToastPopup.Show(this, $"{pastedPaths.Count}개 붙여넣고 취소됨");
        }

        if (pastedPaths.Count == 0) return;

        UpdateFileListView(directoryItem);
        SelectFileListItemsByPaths(pastedPaths);
    }

    /// <summary>계획된 파일 작업들을 순서대로 실행한다. 백그라운드 스레드에서 호출된다.
    /// 취소되거나 개별 파일이 실패해도 이미 끝난 항목은 결과에 포함해 반환한다.</summary>
    private static (List<string> PastedPaths, int ErrorCount, bool Canceled) RunFileOperations(
        List<(string Source, string Dest, long Size)> ops,
        bool isCut,
        long totalBytes,
        IProgress<FileOperationProgressInfo> progress,
        CancellationToken token)
    {
        var pasted = new List<string>();
        int errorCount = 0;
        long bytesDone = 0;
        var throttle = Stopwatch.StartNew();

        for (int i = 0; i < ops.Count; i++)
        {
            if (token.IsCancellationRequested) break;

            var (source, dest, size) = ops[i];
            var fileName = Path.GetFileName(source);
            progress.Report(new FileOperationProgressInfo(i + 1, ops.Count, fileName, bytesDone, totalBytes));

            try
            {
                CopyOrMoveFileWithProgress(source, dest, size, isCut, delta =>
                {
                    bytesDone += delta;
                    if (throttle.ElapsedMilliseconds < 80) return;
                    throttle.Restart();
                    progress.Report(new FileOperationProgressInfo(i + 1, ops.Count, fileName, bytesDone, totalBytes));
                }, token);
                pasted.Add(dest);
            }
            catch (OperationCanceledException)
            {
                return (pasted, errorCount, true);
            }
            catch (Exception ex)
            {
                errorCount++;
                Console.WriteLine($"Error pasting file {source}: {ex.Message}");
            }
        }

        progress.Report(new FileOperationProgressInfo(ops.Count, ops.Count, string.Empty, totalBytes, totalBytes));
        return (pasted, errorCount, false);
    }

    /// <summary>파일 하나를 복사하거나 이동하면서 진행 바이트 수를 onBytesCopied로 보고한다.
    /// 같은 드라이브 안에서의 이동은 메타데이터만 바뀌는 순간적인 작업이라 세부 진행률이 의미
    /// 없으므로 File.Move로 처리하고 전체 크기를 한 번에 보고한다. 그 외(복사, 드라이브 간 이동)는
    /// 버퍼 단위 스트림 복사로 처리해 대용량 파일에서도 진행률과 취소가 동작하도록 한다.</summary>
    private static void CopyOrMoveFileWithProgress(string source, string dest, long sourceSize, bool isCut, Action<long> onBytesCopied, CancellationToken token)
    {
        var sameVolume = string.Equals(Path.GetPathRoot(source), Path.GetPathRoot(dest), StringComparison.OrdinalIgnoreCase);
        if (isCut && sameVolume)
        {
            token.ThrowIfCancellationRequested();
            File.Move(source, dest);
            onBytesCopied(sourceSize);
            return;
        }

        const int bufferSize = 4 * 1024 * 1024;
        try
        {
            using (var sourceStream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, FileOptions.SequentialScan))
            using (var destStream = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize))
            {
                var buffer = new byte[bufferSize];
                int read;
                while ((read = sourceStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    destStream.Write(buffer, 0, read);
                    onBytesCopied(read);
                }
            }

            try { File.SetLastWriteTimeUtc(dest, File.GetLastWriteTimeUtc(source)); } catch { /* Cosmetic only. */ }
        }
        catch (OperationCanceledException)
        {
            try { if (File.Exists(dest)) File.Delete(dest); } catch { /* Best-effort cleanup of the partial file. */ }
            throw;
        }

        if (isCut)
        {
            try { File.Delete(source); }
            catch (Exception ex)
            {
                // The copy already succeeded (paste is considered done); losing the source-side
                // delete just means a leftover original file, which we log instead of failing the item.
                Console.WriteLine($"Error deleting source after move {source}: {ex.Message}");
            }
        }
    }

    private static bool IsClipboardPreferredDropEffectMove()
    {
        var dataObject = Clipboard.GetDataObject();
        if (dataObject == null || !dataObject.GetDataPresent("Preferred DropEffect")) return false;

        if (dataObject.GetData("Preferred DropEffect") is not MemoryStream stream) return false;

        var buffer = new byte[4];
        stream.Position = 0;
        if (stream.Read(buffer, 0, buffer.Length) < buffer.Length) return false;

        var effect = (DragDropEffects)BitConverter.ToInt32(buffer, 0);
        return effect.HasFlag(DragDropEffects.Move);
    }

    /// <summary>탐색기의 "이름 (2).ext" 충돌 회피 규칙과 동일하게, targetDir 안에서 겹치지 않는 경로를 만든다.</summary>
    private static string GetUniqueDestinationPath(string targetDir, string fileName)
    {
        var destPath = Path.Combine(targetDir, fileName);
        if (!File.Exists(destPath) && !Directory.Exists(destPath)) return destPath;

        var nameOnly = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);

        for (int counter = 2; ; counter++)
        {
            var candidate = Path.Combine(targetDir, $"{nameOnly} ({counter}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    /// <param name="focus">true면 첫 선택 항목으로 키보드 포커스도 옮긴다. 화면 갱신처럼 사용자가 다른 곳에
    /// 입력 중일 수 있는 경우에는 false로 포커스를 빼앗지 않는다.</param>
    private void SelectFileListItemsByPaths(IReadOnlyCollection<string> paths, bool focus = true)
    {
        var pathSet = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);

        fileListView.UnselectAll();
        var firstIndex = -1;
        for (int i = 0; i < fileListView.Items.Count; i++)
        {
            if (fileListView.Items[i] is not FileItem item || !pathSet.Contains(item.FullPath)) continue;

            fileListView.SelectedItems.Add(item);
            if (firstIndex < 0) firstIndex = i;
        }

        if (firstIndex < 0) return;

        fileListView.ScrollIntoView(fileListView.Items[firstIndex]);
        if (!focus) return;

        _lastFocusedControl = fileListView;
        FocusFileListViewItem(firstIndex);
    }

    #region Drag & Drop

    /// <summary>파일 목록/미리보기에서 외부 프로그램으로 끌어낼 때 허용하는 효과. 탐색기와 같이
    /// Copy·Move·Link를 모두 허용해야 한다. 예전엔 Move 하나만 허용해서, 파일을 열 때 Copy 효과를
    /// 요구하는 편집기(Photoshop, Paint.NET 등)는 드롭을 거부하거나 파일을 읽지 못했다(Windows 그림판처럼
    /// Move도 받아 주는 프로그램만 동작). Move 전용은 지금은 없는 "분류로 이동" 기능의 잔재였다.</summary>
    private const DragDropEffects ExportDragEffects = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;

    /// <summary>이 앱이 시작한 끌어내기가 진행 중인지 여부. 허용 효과를 넓히면 자기 창 위로 놓는 드롭도
    /// 성립하는데, 그 경우 아래 Window_Drop이 "외부 파일 열기" 용도로 처리하려다 의도치 않게 동작하므로
    /// 자기 드래그는 모든 창 드롭 핸들러에서 무시한다.</summary>
    private bool _isDraggingOwnFiles;

    /// <summary>파일 경로들을 외부로 끌어내는 드래그를 시작하고, 끝날 때까지 자기 드래그 표시를 유지한다.</summary>
    private void StartExportDrag(DependencyObject dragSource, string[] filePaths)
    {
        _isDraggingOwnFiles = true;
        try
        {
            DragDrop.DoDragDrop(dragSource, new DataObject(DataFormats.FileDrop, filePaths), ExportDragEffects);
        }
        finally
        {
            _isDraggingOwnFiles = false;
        }
    }

    private void Window_DragEnter(object sender, DragEventArgs e)
    {
        if (!_isDraggingOwnFiles && e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (!_isDraggingOwnFiles && e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (_isDraggingOwnFiles || !e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        var files = (string[])e.Data.GetData(DataFormats.FileDrop);
        if (files == null || files.Length == 0)
        {
            return;
        }

        var first = files[0];

        if (Directory.Exists(first))
        {
            // Drop a folder: select it in the tree view
            SelectFolderInTree(first);
        }
        else if (File.Exists(first))
        {
            // Drop a file: open its parent folder, select it, and open viewer
            var dir = Path.GetDirectoryName(first);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                SelectFolderInTreeSelectFile(dir, first);
            }
        }
    }

    private void SelectFolderInTreeSelectFile(string folderPath, string targetFilePath)
    {
        try
        {
            // First navigate to the folder
            SelectFolderInTree(folderPath);

            // Now try to select the target file and open it
            var fileName = Path.GetFileName(targetFilePath);
            imagePreviewList.Dispatcher.BeginInvoke(new Action(() =>
            {
                // Select the file in the list view
                var fileItem = fileListView.Items.Cast<string>()
                    .FirstOrDefault(f => string.Equals(f, fileName, StringComparison.OrdinalIgnoreCase));

                if (fileItem != null)
                {
                    fileListView.SelectedItem = fileItem;
                    fileListView.ScrollIntoView(fileItem);
                }

                // Determine if it's an image or zip and open viewer accordingly
                var ext = Path.GetExtension(targetFilePath);
                if (ext != null && ImageMagickHelper.GetSupportedExtensions().Contains(ext))
                {
                    // Open ImageViewerWindow
                    var sortedFiles = GetSortedImageFiles(folderPath);
                    if (sortedFiles == null || sortedFiles.Count == 0) return;

                    var index = sortedFiles.IndexOf(targetFilePath);
                    if (index < 0) index = 0;

                    var viewer = new ImageViewerWindow(sortedFiles, index)
                    {
                        Owner = this
                    };
                    viewer.Show();
                }
                else if (ImageFileHelper.IsArchiveFile(targetFilePath))
                {
                    // Open ImageViewerWindow for Archive
                    var entries = ArchiveImageHelper.GetImageEntries(targetFilePath);
                    if (entries.Count > 0)
                    {
                        var viewer = new ImageViewerWindow(targetFilePath, entries, 0)
                        {
                            Owner = this
                        };
                        viewer.Show();
                    }
                }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }
        catch
        {
            // Ignore errors
        }
    }

    private void SelectFolderInTree(string folderPath)
    {
        try
        {
            // Build path segments from root to target
            var segments = new List<string>();
            var current = folderPath;
            while (!string.IsNullOrEmpty(current))
            {
                segments.Insert(0, current);
                var parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                    break;
                current = parent;
            }

            if (segments.Count == 0) return;

            // Find the drive root in the tree
            var rootPath = segments[0];
            TreeViewItem? foundItem = null;
            foreach (var driveItem in leftTreeView.Items.OfType<TreeViewItem>())
            {
                if (string.Equals(driveItem.Tag as string, rootPath, StringComparison.OrdinalIgnoreCase))
                {
                    foundItem = driveItem;
                    break;
                }
            }

            if (foundItem == null) return;

            // Expand down the path (skip root, already in tree)
            for (int i = 1; i < segments.Count; i++)
            {
                var targetSegment = segments[i];

                // Ensure current node is expanded so children are populated
                if (!foundItem.IsExpanded)
                {
                    foundItem.IsExpanded = true;
                    // RefreshTreeViewItem populates children from the filesystem
                    RefreshTreeViewItem(foundItem);
                    foundItem.UpdateLayout();
                }

                TreeViewItem? child = null;
                foreach (var subItem in foundItem.Items.OfType<TreeViewItem>())
                {
                    if (string.Equals(subItem.Tag as string, targetSegment, StringComparison.OrdinalIgnoreCase))
                    {
                        child = subItem;
                        break;
                    }
                }

                if (child == null) break;
                foundItem = child;
            }

            if (foundItem != null)
            {
                foundItem.IsSelected = true;
                foundItem.Focus();

                // Manually trigger file list update (same as TreeView_SelectedItemChanged)
                UpdateFileListView(foundItem);
                _lastFocusedControl = fileListView;
            }
        }
        catch
        {
            // Ignore navigation errors
        }
    }

    #endregion
    
    private string _currentSortColumn = "Name";
    private ListSortDirection _currentSortDirection = ListSortDirection.Ascending;

    private void FileListViewHeader_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is GridViewColumnHeader header && header.Column != null)
        {
            string? headerText = header.Column.Header as string;
            if (!string.IsNullOrEmpty(headerText))
            {
                SortFileListView(headerText, true);
            }
        }
    }

    private void SortFileListView(string sortColumn, bool toggleDirection = false)
    {
        if (toggleDirection)
        {
            if (string.Equals(_currentSortColumn, sortColumn, StringComparison.OrdinalIgnoreCase))
            {
                _currentSortDirection = _currentSortDirection == ListSortDirection.Ascending
                    ? ListSortDirection.Descending
                    : ListSortDirection.Ascending;
            }
            else
            {
                _currentSortColumn = sortColumn;
                _currentSortDirection = ListSortDirection.Ascending;
            }
        }
        else
        {
            _currentSortColumn = sortColumn;
        }

        var items = fileListView.Items.OfType<FileItem>().ToList();
        if (items.Count == 0) return;

        var selectedItem = fileListView.SelectedItem as FileItem;

        var parent = items.FirstOrDefault(i => i.IsParent);
        var dirs = items.Where(i => i.IsDirectory && !i.IsParent).ToList();
        var files = items.Where(i => !i.IsDirectory && !i.IsParent).ToList();

        bool isAsc = _currentSortDirection == ListSortDirection.Ascending;

        dirs = _currentSortColumn switch
        {
            "Size" => isAsc ? dirs.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList() : dirs.OrderByDescending(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "Date" => isAsc ? dirs.OrderBy(d => d.LastWriteTime ?? DateTime.MinValue).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList() : dirs.OrderByDescending(d => d.LastWriteTime ?? DateTime.MinValue).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => isAsc ? dirs.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList() : dirs.OrderByDescending(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList()
        };

        files = _currentSortColumn switch
        {
            "Size" => isAsc ? files.OrderBy(f => f.SizeBytes).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList() : files.OrderByDescending(f => f.SizeBytes).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "Date" => isAsc ? files.OrderBy(f => f.LastWriteTime ?? DateTime.MinValue).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList() : files.OrderByDescending(f => f.LastWriteTime ?? DateTime.MinValue).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => isAsc ? files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList() : files.OrderByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList()
        };

        fileListView.Items.Clear();
        if (parent != null) fileListView.Items.Add(parent);
        foreach (var d in dirs) fileListView.Items.Add(d);
        foreach (var f in files) fileListView.Items.Add(f);

        if (selectedItem != null && fileListView.Items.Contains(selectedItem))
        {
            fileListView.SelectedItem = selectedItem;
        }
    }

    private void UpdateFileListView(TreeViewItem item)
    {
        var path = (string)item.Tag;
        if (!_isNavigatingHistory && !string.IsNullOrEmpty(_currentFolderPath) && !string.Equals(_currentFolderPath, path, StringComparison.OrdinalIgnoreCase))
        {
            _folderHistoryBack.Push(_currentFolderPath);
            _folderHistoryForward.Clear();
        }
        _currentFolderPath = path;

        fileListView.Items.Clear();

        // Update the folder path text box
        FolderPathTextBox.Text = path;

        try
        {
            // Add .. (parent directory) entry
            var parentDir = Path.GetDirectoryName(path.TrimEnd(Path.DirectorySeparatorChar));
            if (!string.IsNullOrEmpty(parentDir) && Directory.Exists(parentDir))
            {
                fileListView.Items.Add(new FileItem
                {
                    Name = "..",
                    IsParent = true,
                    FullPath = parentDir
                });
            }

            // Add child directories
            foreach (var dir in Directory.GetDirectories(path))
            {
                try
                {
                    var dirInfo = new DirectoryInfo(dir);
                    fileListView.Items.Add(new FileItem
                    {
                        Name = dirInfo.Name,
                        IsDirectory = true,
                        FullPath = dir,
                        LastWriteText = dirInfo.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                        LastWriteTime = dirInfo.LastWriteTime,
                        SizeBytes = 0
                    });
                }
                catch { /* Ignore errors */ }
            }

            // Add image and zip files
            foreach (var file in Directory.GetFiles(path))
            {
                if (!ImageFileHelper.IsSupportedImageFile(file) && !ImageFileHelper.IsArchiveFile(file))
                    continue;

                try
                {
                    var fileInfo = new FileInfo(file);
                    fileListView.Items.Add(new FileItem
                    {
                        Name = fileInfo.Name,
                        SizeText = FileItem.FormatSize(fileInfo.Length),
                        LastWriteText = fileInfo.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                        FullPath = file,
                        SizeBytes = fileInfo.Length,
                        LastWriteTime = fileInfo.LastWriteTime
                    });
                }
                catch { /* Ignore errors */ }
            }
        }
        catch { /* Ignore errors */ }

        SortFileListView(_currentSortColumn, false);

        imagePreviewList.ItemsSource = null;
        imagePreviewFit.ItemsSource = null;

        UpdateMainStatusBar();
    }


    private void FileListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateMainStatusBar();

        if (leftTreeView.SelectedItem is not TreeViewItem item)
        {
            CancelPreviewLoading();
            imagePreviewList.ItemsSource = null;
            imagePreviewFit.ItemsSource = null;
            return;
        }

        var directoryPath = item.Tag as string;
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            CancelPreviewLoading();
            imagePreviewList.ItemsSource = null;
            imagePreviewFit.ItemsSource = null;
            return;
        }

var selectedPaths = fileListView.SelectedItems
            .OfType<FileItem>()
            .Select(item => item.FullPath)
            .Where(p => !string.IsNullOrEmpty(p) && File.Exists(p))
            .ToList();

        _ = UpdatePreviewAsync(selectedPaths);
    }

    /// <summary>파일 목록의 항목 수/선택 수를 하단 상태바에 표시합니다.</summary>
    private void UpdateMainStatusBar()
    {
        var totalCount = fileListView.Items.OfType<FileItem>().Count(f => !f.IsParent);
        var selectedCount = fileListView.SelectedItems.OfType<FileItem>().Count(f => !f.IsParent);

        MainStatusText.Text = selectedCount > 0
            ? $"{totalCount} items · {selectedCount} selected"
            : $"{totalCount} items";
    }

    /// <summary>창 크기 변경 시 Name 컬럼이 남는 폭을 채우도록 조정합니다.</summary>
    private void FileListView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (fileListView.View is not GridView gridView) return;

        double otherColumnsWidth = 0;
        foreach (var column in gridView.Columns)
        {
            if (column == FileNameColumn) continue;
            otherColumnsWidth += column.ActualWidth > 0 ? column.ActualWidth : column.Width;
        }

        var available = fileListView.ActualWidth - otherColumnsWidth - SystemParameters.VerticalScrollBarWidth - 8;
        FileNameColumn.Width = Math.Max(120, available);
    }

    #endregion

    #region Favorites

    private void AddInputFavorite(string path)
    {
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path) || !_inputFavoritePaths.Add(path)) return;

        var favoriteLabel = new Label
        {
            Content = Path.GetFileName(path) is "" ? path : Path.GetFileName(path),
            Tag = path,
            ToolTip = path,
            AllowDrop = false
        };
        favoriteLabel.Style = (Style)FindResource("FavoriteChipLabelStyle");
        favoriteLabel.MouseDown += InputFavoriteLabel_MouseDown;

        var contextMenu = new ContextMenu();
        var removeMenuItem = new MenuItem { Header = "Remove" };
        removeMenuItem.Click += RemoveInputFavorite_Click;
        contextMenu.Items.Add(removeMenuItem);
        favoriteLabel.ContextMenu = contextMenu;

        inputFavoritesPanel.Children.Add(favoriteLabel);
    }

    private void InputFavoriteLabel_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is Label { Tag: string path }) SelectTreeViewItemByPath(leftTreeView, path);
    }

    private void RemoveInputFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Parent: ContextMenu { PlacementTarget: Label label } })
        {
            _inputFavoritePaths.Remove((string)label.Tag);
            inputFavoritesPanel.Children.Remove(label);
            SaveSettings();
        }
    }

    #endregion

    #region History

    private void RefreshInputHistoryView()
    {
        inputHistoryListView.ItemsSource = null;
        inputHistoryListView.ItemsSource = _inputHistoryManager.Paths;
    }

    private void InputHistoryListView_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (inputHistoryListView.SelectedItem is string path) SelectTreeViewItemByPath(leftTreeView, path);
    }

    private void RevealInExplorer_Click_InputHistory(object sender, RoutedEventArgs e)
    {
        if (inputHistoryListView.SelectedItem is string path && Directory.Exists(path))
        {
            Process.Start("explorer.exe", path);
        }
    }
    
    #endregion

    #region Helpers

    private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not TreeViewItem item)
        {
            return;
        }

        _lastFocusedControl = leftTreeView;
        UpdateFileListView(item);

        if (item.Tag is string path && !string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            CurrentDirectoryPath = path;
            _inputHistoryManager.Add(path);
            RefreshInputHistoryView();
        }

        UpdateLeftPaneToggleAvailability();
    }

    

    private void UpdateLeftPaneToggleAvailability()
    {
        var canToggle = leftTreeView.SelectedItem is TreeViewItem item &&
                        item.Tag is string path &&
                        !string.IsNullOrWhiteSpace(path) &&
                        Directory.Exists(path);


    }

    private void fileListView_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (!_fileDragFromItem)
        {
            return;
        }

        var pos = e.GetPosition(fileListView);
        if (Math.Abs(pos.X - _fileDragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _fileDragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        if (leftTreeView.SelectedItem is not TreeViewItem directoryItem)
        {
            return;
        }

        var directoryPath = directoryItem.Tag as string;
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            return;
        }

var fileItems = fileListView.SelectedItems.OfType<FileItem>().ToList();
        if (fileItems.Count == 0)
        {
            return;
        }

        var filePaths = fileItems.Select(item => item.FullPath).Where(p => !string.IsNullOrEmpty(p) && File.Exists(p)).ToArray();
        if (filePaths.Length == 0)
        {
            return;
        }

        StartExportDrag(fileListView, filePaths);
    }

    private readonly Stack<string> _folderHistoryBack = new();
    private readonly Stack<string> _folderHistoryForward = new();
    private bool _isNavigatingHistory = false;
    private string _currentFolderPath = string.Empty;

    private void NavigateFolderHistoryBack()
    {
        if (_folderHistoryBack.Count == 0)
        {
            ToastPopup.Show(this, "이전 폴더 기록이 없습니다");
            return;
        }

        var prev = _folderHistoryBack.Pop();
        if (Directory.Exists(prev))
        {
            if (!string.IsNullOrEmpty(_currentFolderPath))
            {
                _folderHistoryForward.Push(_currentFolderPath);
            }
            _isNavigatingHistory = true;
            try
            {
                NavigateToPath(prev);
            }
            finally
            {
                _isNavigatingHistory = false;
            }
        }
    }

    private void NavigateFolderHistoryForward()
    {
        if (_folderHistoryForward.Count == 0)
        {
            ToastPopup.Show(this, "다음 폴더 기록이 없습니다");
            return;
        }

        var next = _folderHistoryForward.Pop();
        if (Directory.Exists(next))
        {
            if (!string.IsNullOrEmpty(_currentFolderPath))
            {
                _folderHistoryBack.Push(_currentFolderPath);
            }
            _isNavigatingHistory = true;
            try
            {
                NavigateToPath(next);
            }
            finally
            {
                _isNavigatingHistory = false;
            }
        }
    }

    private void JumpToFileListItemStartingWith(char keyChar)
    {
        var items = fileListView.Items.OfType<FileItem>().ToList();
        if (items.Count == 0) return;

        int startIndex = fileListView.SelectedIndex >= 0 ? fileListView.SelectedIndex + 1 : 0;
        for (int i = 0; i < items.Count; i++)
        {
            int idx = (startIndex + i) % items.Count;
            var name = items[idx].Name.TrimStart();
            if (!string.IsNullOrEmpty(name) && char.ToUpperInvariant(name[0]) == char.ToUpperInvariant(keyChar))
            {
                fileListView.UnselectAll();
                fileListView.SelectedIndex = idx;
                fileListView.ScrollIntoView(items[idx]);
                break;
            }
        }
    }

    private void NavigateSiblingFolderInFileList(int direction)
    {
        var currentPath = (leftTreeView.SelectedItem as TreeViewItem)?.Tag as string;
        if (!string.IsNullOrEmpty(currentPath) && Directory.Exists(currentPath))
        {
            var parentDir = Path.GetDirectoryName(currentPath.TrimEnd(Path.DirectorySeparatorChar));
            if (!string.IsNullOrEmpty(parentDir) && Directory.Exists(parentDir))
            {
                var containers = Directory.GetDirectories(parentDir).ToList();
                containers.AddRange(Directory.GetFiles(parentDir, "*.zip"));
                containers.AddRange(Directory.GetFiles(parentDir, "*.cbz"));

                var sorted = containers
                    .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var currentIndex = sorted.FindIndex(c =>
                    string.Equals(c.TrimEnd(Path.DirectorySeparatorChar),
                                  currentPath.TrimEnd(Path.DirectorySeparatorChar),
                                  StringComparison.OrdinalIgnoreCase));

                if (currentIndex >= 0)
                {
                    int targetIndex = currentIndex + (direction > 0 ? 1 : -1);
                    if (targetIndex >= 0 && targetIndex < sorted.Count)
                    {
                        NavigateToPath(sorted[targetIndex]);
                        return;
                    }
                    else
                    {
                        string folderName = Path.GetFileName(currentPath.TrimEnd(Path.DirectorySeparatorChar));
                        string msg = direction > 0
                            ? $"{folderName}는 마지막 폴더입니다."
                            : $"{folderName}는 첫 번째 폴더입니다.";
                        ToastPopup.Show(this, msg);
                        return;
                    }
                }
            }
        }

        // Fallback: If current directory has no parent, navigate folder items inside fileListView
        var items = fileListView.Items.OfType<FileItem>().ToList();
        if (items.Count == 0) return;

        var folderItems = items.Where(i => i.IsDirectory || i.IsParent).ToList();
        if (folderItems.Count == 0) return;

        var currentItem = fileListView.SelectedItem as FileItem;
        int currentFolderIdx = currentItem != null ? folderItems.IndexOf(currentItem) : -1;

        int targetIdx;
        if (currentFolderIdx < 0)
        {
            targetIdx = direction > 0 ? 0 : folderItems.Count - 1;
        }
        else
        {
            targetIdx = Math.Clamp(currentFolderIdx + direction, 0, folderItems.Count - 1);
        }

        var targetFolderItem = folderItems[targetIdx];
        fileListView.UnselectAll();
        fileListView.SelectedItem = targetFolderItem;
        fileListView.ScrollIntoView(targetFolderItem);
    }

    private void FileListView_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // WPF ListView treats ESC as a cancel action.
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            return;
        }

        // Alt+Left Arrow: Go back in folder history
        if ((e.Key == Key.Left || e.SystemKey == Key.Left) && Keyboard.Modifiers == ModifierKeys.Alt)
        {
            NavigateFolderHistoryBack();
            e.Handled = true;
            return;
        }

        // Alt+Right Arrow: Go forward in folder history
        if ((e.Key == Key.Right || e.SystemKey == Key.Right) && Keyboard.Modifiers == ModifierKeys.Alt)
        {
            NavigateFolderHistoryForward();
            e.Handled = true;
            return;
        }

        // Alt+Up Arrow: navigate to parent folder
        if ((e.Key == Key.Up || e.SystemKey == Key.Up) && Keyboard.Modifiers == ModifierKeys.Alt)
        {
            NavigateToParentFolder();
            e.Handled = true;
            return;
        }

        // [ and ] keys for prev/next sibling folder selection in fileListView
        if (Keyboard.Modifiers == ModifierKeys.None && (e.Key == Key.OemOpenBrackets || e.Key == Key.OemCloseBrackets))
        {
            e.Handled = true;
            int dir = e.Key == Key.OemOpenBrackets ? -1 : 1;
            NavigateSiblingFolderInFileList(dir);
            return;
        }

        // Alphabet keys (A-Z) for type-ahead / jumping to item starting with pressed letter
        if (Keyboard.Modifiers == ModifierKeys.None || Keyboard.Modifiers == ModifierKeys.Shift)
        {
            if (e.Key >= Key.A && e.Key <= Key.Z)
            {
                char keyChar = (char)('A' + (e.Key - Key.A));
                JumpToFileListItemStartingWith(keyChar);
                e.Handled = true;
                return;
            }
        }

        if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Space)
        {
            MoveFileListSelectionBy(1);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            OpenImageViewerFromFileListSelection();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F2)
        {
            RenameSelectedFileFromFileList();
            e.Handled = true;
        }
    }


    private void MoveFileListSelectionBy(int delta)
    {
        if (fileListView.Items.Count == 0)
        {
            return;
        }

        var idx = fileListView.SelectedIndex;
        if (idx < 0)
        {
            idx = 0;
        }
        else
        {
            idx = Math.Clamp(idx + delta, 0, fileListView.Items.Count - 1);
        }

        fileListView.UnselectAll();
        fileListView.SelectedIndex = idx;
        if (fileListView.SelectedItem != null)
        {
            fileListView.ScrollIntoView(fileListView.SelectedItem);
        }
        FocusFileListViewItem(idx);
    }

private void OpenImageViewerFromFileListSelection()
    {
        if (fileListView.SelectedItems.Count == 0) return;

        var fileItem = fileListView.SelectedItems.OfType<FileItem>().FirstOrDefault();
        if (fileItem == null || string.IsNullOrWhiteSpace(fileItem.FullPath)) return;

        if (fileItem.IsParent || fileItem.IsDirectory)
        {
            SelectTreeViewItemByPath(leftTreeView, fileItem.FullPath);
            // Keep focus on fileListView for continued keyboard navigation
            _lastFocusedControl = fileListView;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                fileListView.Focus();
            }), DispatcherPriority.Input);
            return;
        }

        if (!File.Exists(fileItem.FullPath)) return;

        if (ImageFileHelper.IsArchiveFile(fileItem.FullPath))
            OpenZipViewer(fileItem.FullPath);
        else
            OpenImageViewer(fileItem.FullPath);
    }

    private void RenameSelectedFileFromFileList()
    {
        if (fileListView.SelectedItems.Count != 1)
        {
            return;
        }

        if (leftTreeView.SelectedItem is not TreeViewItem directoryItem ||
            directoryItem.Tag is not string directoryPath ||
            string.IsNullOrWhiteSpace(directoryPath))
        {
            return;
        }

var oldFileItem = fileListView.SelectedItems.OfType<FileItem>().FirstOrDefault();
        if (oldFileItem == null || string.IsNullOrWhiteSpace(oldFileItem.FullPath) || !File.Exists(oldFileItem.FullPath))
        {
            return;
        }

        // Don't allow renaming directories or .. entries
        if (oldFileItem.IsDirectory || oldFileItem.IsParent)
            return;

        var oldFileName = oldFileItem.Name;
        var oldPath = oldFileItem.FullPath;
        if (!File.Exists(oldPath))
        {
            return;
        }

        var dialog = new RenameFileDialog(oldFileName) { Owner = this };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var newFileName = dialog.ResultName;
        if (string.IsNullOrWhiteSpace(newFileName))
        {
            return;
        }

        var newPath = Path.Combine(directoryPath, newFileName);
        if (string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (File.Exists(newPath))
        {
            MessageBox.Show("A file with that name already exists.", "Rename", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            File.Move(oldPath, newPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error renaming file: {ex.Message}", "Rename Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

var oldIndex = fileListView.Items.IndexOf(oldFileItem);
        if (oldIndex >= 0)
        {
            if (fileListView.Items[oldIndex] is FileItem existingItem)
            {
                existingItem.Name = newFileName;
                existingItem.FullPath = newPath;
            }
            fileListView.UnselectAll();
            fileListView.SelectedIndex = oldIndex;
            fileListView.ScrollIntoView(fileListView.SelectedItem);
            FocusFileListViewItem(oldIndex);
        }
    }

    /// <summary>뷰어에서 ZIP/RAR 아카이브 파일 자체를 삭제(Shift+Del)할 때 호출된다. 파일을 휴지통으로
    /// 보낸 뒤 목록을 새로고침하고, 뷰어는 닫지 않은 채 같은 폴더의 다음 압축파일(마지막이었다면 이전
    /// 압축파일)을 이어서 보여준다. 이어서 볼 압축파일이 하나도 없을 때만 뷰어를 닫고 파일 목록으로
    /// 포커스를 돌려준다.</summary>
    /// <returns>삭제에 성공했으면 true. 실패하면 오류 메시지를 이미 띄웠고 뷰어는 건드리지 않았으므로
    /// 호출자가 보던 상태로 복구해야 한다.</returns>
    internal bool DeleteArchiveFileAndShowNext(ImageViewerWindow viewer, string archivePath)
    {
        var folder = Path.GetDirectoryName(archivePath) ?? string.Empty;

        // 삭제 전에 "다음 압축파일"을 정해 둔다 — ]/[ 이동(NavigateToSiblingContainer, ZIP 모드)과 같은
        // 정렬 기준이다. 마지막이었다면 이전 것으로 대신한다(탐색기에서 마지막 항목을 지웠을 때 직전 항목이
        // 선택되는 것과 같은 관례).
        var siblingArchives = GetSortedArchiveFiles(folder);
        var removedArchiveIndex = siblingArchives.FindIndex(p => string.Equals(p, archivePath, StringComparison.OrdinalIgnoreCase));
        string? nextArchive = null;
        if (removedArchiveIndex >= 0)
        {
            if (removedArchiveIndex + 1 < siblingArchives.Count) nextArchive = siblingArchives[removedArchiveIndex + 1];
            else if (removedArchiveIndex > 0) nextArchive = siblingArchives[removedArchiveIndex - 1];
        }

        var removedListIndex = -1;
        for (int i = 0; i < fileListView.Items.Count; i++)
        {
            if (fileListView.Items[i] is FileItem fi && string.Equals(fi.FullPath, archivePath, StringComparison.OrdinalIgnoreCase))
            {
                removedListIndex = i;
                break;
            }
        }

        try
        {
            if (File.Exists(archivePath))
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                    archivePath,
                    Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error deleting file: {ex.Message}", "Delete Error", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        RefreshFileListIfShowingDirectory(folder, null, shouldFocus: false);

        if (nextArchive != null)
        {
            // 다음 압축파일을 뷰어에 이어서 연다. 이미지가 없으면 ]로 연 경우와 같이 "이미지가 없습니다"
            // 오버레이를 보여준다(이후 ]/[로 계속 이동 가능).
            var entries = ArchiveImageHelper.GetImageEntries(nextArchive);
            if (entries.Count > 0)
            {
                viewer.UpdateZipSession(nextArchive, entries, 0);
            }
            else
            {
                viewer.ShowEmptyContainer(nextArchive, isArchive: true);
            }
            return true;
        }

        // 이어서 볼 압축파일이 없다 — 뷰어를 닫고 삭제된 항목이 있던 자리로 파일 목록 포커스를 옮긴다.
        viewer.Close();

        _lastFocusedControl = fileListView;
        fileListView.Focus();

        if (fileListView.Items.Count == 0) return true;

        var targetIndex = removedListIndex >= 0 ? Math.Clamp(removedListIndex, 0, fileListView.Items.Count - 1) : 0;
        fileListView.SelectedIndex = targetIndex;
        if (fileListView.SelectedItem != null)
        {
            fileListView.ScrollIntoView(fileListView.SelectedItem);
        }
        FocusFileListViewItem(targetIndex);
        return true;
    }

    /// <summary>폴더 바로 아래의 압축파일(zip/cbz/rar/cbr)을 이름순(대소문자 무시)으로 반환한다.</summary>
    private static List<string> GetSortedArchiveFiles(string folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return new List<string>();

        return Directory.GetFiles(folder, "*.zip")
            .Concat(Directory.GetFiles(folder, "*.cbz"))
            .Concat(Directory.GetFiles(folder, "*.rar"))
            .Concat(Directory.GetFiles(folder, "*.cbr"))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal void RefreshFileListIfShowingDirectory(string directoryPath, string? fileNameToSelect, bool shouldFocus = true)
    {
        if (leftTreeView.SelectedItem is not TreeViewItem selectedDirectoryItem ||
            selectedDirectoryItem.Tag is not string selectedDirectoryPath ||
            string.IsNullOrWhiteSpace(selectedDirectoryPath))
        {
            return;
        }

        if (!string.Equals(selectedDirectoryPath.TrimEnd(Path.DirectorySeparatorChar), directoryPath.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        UpdateFileListView(selectedDirectoryItem);

        if (string.IsNullOrWhiteSpace(fileNameToSelect))
        {
            return;
        }

var idx = -1;
        for (int i = 0; i < fileListView.Items.Count; i++)
        {
            if (fileListView.Items[i] is FileItem fi &&
                string.Equals(fi.Name, fileNameToSelect, StringComparison.OrdinalIgnoreCase))
            {
                idx = i;
                break;
            }
        }
        if (idx >= 0)
        {
            fileListView.UnselectAll();
            fileListView.SelectedIndex = idx;
            fileListView.ScrollIntoView(fileListView.SelectedItem);
            if (shouldFocus)
            {
                FocusFileListViewItem(idx);
            }
        }
    }

    private void imagePreviewList_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (!_previewDragFromItem)
        {
            return;
        }

        var pos = e.GetPosition(imagePreviewList);
        if (Math.Abs(pos.X - _previewDragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _previewDragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        string[] filePaths = Array.Empty<string>();

// If multiple files are selected in the file list, dragging any preview thumbnail should move all of them.
        if (fileListView.SelectedItems.Count > 1 &&
            leftTreeView.SelectedItem is TreeViewItem selectedDirectoryItem &&
            selectedDirectoryItem.Tag is string selectedDirectoryPath &&
            !string.IsNullOrWhiteSpace(selectedDirectoryPath))
        {
            var selectedFileItems = fileListView.SelectedItems.OfType<FileItem>().ToList();
            filePaths = selectedFileItems
                .Select(item => item.FullPath)
                .Where(p => !string.IsNullOrEmpty(p) && File.Exists(p))
                .ToArray();
        }

        if (filePaths.Length == 0)
        {
            // Prefer drag of selected preview items when possible; otherwise fall back to file selection.
            filePaths = imagePreviewList.SelectedItems
                .OfType<BitmapImageItem>()
                .Select(i => i.FilePath)
                .Where(File.Exists)
                .ToArray();
        }

        if (filePaths.Length == 0)
        {
            if (leftTreeView.SelectedItem is not TreeViewItem directoryItem)
            {
                return;
            }

var directoryPath = directoryItem.Tag as string;
            if (string.IsNullOrWhiteSpace(directoryPath))
            {
                return;
            }

            var fileItems = fileListView.SelectedItems.OfType<FileItem>().ToList();
            if (fileItems.Count == 0)
            {
                return;
            }

            filePaths = fileItems.Select(item => item.FullPath).Where(p => !string.IsNullOrEmpty(p) && File.Exists(p)).ToArray();
        }

        if (filePaths.Length == 0)
        {
            return;
        }

        StartExportDrag(imagePreviewList, filePaths);
    }

    private void Folder_Expanded(object sender, RoutedEventArgs e)
    {
        if (sender is not TreeViewItem item || item.Items.Count != 1 || item.Items[0] != null) return;
        item.Items.Clear();
        var path = (string)item.Tag;
        try
        {
            var contextMenu = CreateInputFolderContextMenu();

            foreach (var dir in Directory.GetDirectories(path))
            {
                var subItem = new TreeViewItem { Header = Path.GetFileName(dir), Tag = dir };
                subItem.Items.Add(null);
                subItem.Expanded += Folder_Expanded;
                subItem.ContextMenu = contextMenu;
                item.Items.Add(subItem);
            }
        }
        catch { /* Ignore */ }
    }

    private void AddInputFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: TreeViewItem item })
        {
            AddInputFavorite((string)item.Tag);
            // 종료 시점에만 저장하면 강제 종료·MSIX 업데이트 설치(실행 중인 앱을 종료시킨다) 때 이번
            // 세션에서 추가한 즐겨찾기가 통째로 사라진다. 바뀐 즉시 저장한다.
            SaveSettings();
        }
    }

    private void RevealInExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: TreeViewItem { Tag: string path } } && Directory.Exists(path))
        {
            Process.Start("explorer.exe", path);
        }
    }
    
    private void SelectTreeViewItemByPath(TreeView treeView, string path, bool focus = true)
    {
        var pathParts = path.TrimEnd(Path.DirectorySeparatorChar).Split(Path.DirectorySeparatorChar);
        if (pathParts.Length == 0) return;

        var drivePath = pathParts[0] + Path.DirectorySeparatorChar;
        var currentItem = treeView.Items.OfType<TreeViewItem>().FirstOrDefault(i => drivePath.Equals(i.Tag as string, StringComparison.OrdinalIgnoreCase));
        if (currentItem == null) return;

        for (int i = 1; i < pathParts.Length; i++)
        {
            if (!currentItem.IsExpanded) { currentItem.IsExpanded = true; currentItem.UpdateLayout(); }
            var nextPart = pathParts[i];
            currentItem = currentItem.Items.OfType<TreeViewItem>().FirstOrDefault(item => nextPart.Equals(item.Header.ToString(), StringComparison.OrdinalIgnoreCase));
            if (currentItem == null) return;
        }

        currentItem.IsSelected = true;
        currentItem.BringIntoView();
        if (focus)
        {
            currentItem.Focus();
        }
    }

    /// <summary>ImageViewerWindow가 현재 보여주는 파일(폴더 모드) 또는 아카이브(ZIP/RAR 모드)에 맞춰
    /// fileListView의 폴더 위치와 선택 항목을 따라가게 한다. 뷰어를 보는 중 호출되므로 창 활성화·키보드
    /// 포커스를 절대 MainWindow로 가져오지 않는다(<see cref="SelectTreeViewItemByPath"/>의 focus:false).</summary>
    internal void SyncFileListSelection(string directoryPath, string fileNameToSelect)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath)) return;
        if (string.IsNullOrWhiteSpace(fileNameToSelect)) return;

        var isDifferentDirectory =
            leftTreeView.SelectedItem is not TreeViewItem currentDirItem ||
            currentDirItem.Tag is not string currentDirPath ||
            !string.Equals(currentDirPath.TrimEnd(Path.DirectorySeparatorChar), directoryPath.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

        if (isDifferentDirectory)
        {
            SelectTreeViewItemByPath(leftTreeView, directoryPath, focus: false);
        }

        // 트리에 아직 해당 경로가 없는 등 이동이 실패했을 수 있으니 재확인한다.
        if (leftTreeView.SelectedItem is not TreeViewItem directoryItem ||
            directoryItem.Tag is not string selectedPath ||
            !string.Equals(selectedPath.TrimEnd(Path.DirectorySeparatorChar), directoryPath.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        for (int i = 0; i < fileListView.Items.Count; i++)
        {
            if (fileListView.Items[i] is FileItem fi && string.Equals(fi.Name, fileNameToSelect, StringComparison.OrdinalIgnoreCase))
            {
                if (fileListView.SelectedIndex != i)
                {
                    fileListView.UnselectAll();
                    fileListView.SelectedIndex = i;
                    fileListView.ScrollIntoView(fileListView.SelectedItem);
                }
                break;
            }
        }
    }

    private void fileListView_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _fileDragStartPoint = e.GetPosition(fileListView);

        if (IsInScrollBar(e.OriginalSource as DependencyObject))
        {
            _fileDragFromItem = false;
            return;
        }

if (e.ClickCount == 2)
        {
            _fileDragFromItem = false;
            var container = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
            if (container?.DataContext is FileItem fileItem && !string.IsNullOrWhiteSpace(fileItem.FullPath))
            {
                // Ensure the double-clicked item is the active selection.
                container.IsSelected = true;

                if (fileItem.IsParent || fileItem.IsDirectory)
                {
                    // Navigate into the directory (parent or child)
                    SelectTreeViewItemByPath(leftTreeView, fileItem.FullPath);
                }
                else if (ImageFileHelper.IsArchiveFile(fileItem.FullPath))
                {
                    OpenZipViewer(fileItem.FullPath);
                }
                else
                {
                    OpenImageViewer(fileItem.FullPath);
                }
            }

            e.Handled = true;
            return;
        }

        // Keep multi-selection when clicking an already-selected item to start a drag.
        if (Keyboard.Modifiers != ModifierKeys.None)
        {
            _fileDragFromItem = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject) != null;
            return;
        }

var item = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
        _fileDragFromItem = item != null;

        if (item is { IsSelected: true })
        {
            // When clicking an already-selected item without modifiers, clear multi-selection
            // and select only this item. (Keeps drag support via MouseMove + _fileDragFromItem.)
            if (fileListView.SelectedItems.Count > 1)
            {
                fileListView.SelectedItems.Clear();
                item.IsSelected = true;
            }
            e.Handled = true;
            _lastFocusedControl = fileListView;
            fileListView.Focus();
        }
    }

private int GetMinIndexOfFiles(IEnumerable<FileItem> fileItems)
    {
        int min = int.MaxValue;
        bool found = false;

        foreach (var item in fileItems)
        {
            int idx = fileListView.Items.IndexOf(item);
            if (idx >= 0)
            {
                found = true;
                if (idx < min) min = idx;
            }
        }

        return found ? min : -1;
    }

    private void RefreshFileListAfterRemoval(TreeViewItem directoryItem, int minRemovedIndex)
    {
        UpdateFileListView(directoryItem);

        _lastFocusedControl = fileListView;
        fileListView.Focus();

        if (fileListView.Items.Count == 0)
        {
            return;
        }

        if (minRemovedIndex < 0)
        {
            // Non-internal drag/drop or unknown source; keep default selection behavior.
            return;
        }

        int targetIndex = minRemovedIndex > 0 ? (minRemovedIndex - 1) : 0;
        targetIndex = Math.Clamp(targetIndex, 0, fileListView.Items.Count - 1);

        fileListView.SelectedIndex = targetIndex;
        if (fileListView.SelectedItem != null)
        {
            fileListView.ScrollIntoView(fileListView.SelectedItem);
        }

        // Ensure keyboard navigation continues from the current focused item.
        FocusFileListViewItem(targetIndex);
    }

    private void FocusFileListViewItem(int index)
    {
        if (index < 0)
        {
            return;
        }

        void TryFocus()
        {
            var container = fileListView.ItemContainerGenerator.ContainerFromIndex(index) as ListViewItem;
            container?.Focus();
        }

        TryFocus();
        Dispatcher.BeginInvoke((Action)TryFocus, DispatcherPriority.Loaded);
    }

    private void imagePreviewList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _previewDragStartPoint = e.GetPosition(imagePreviewList);

        if (IsInScrollBar(e.OriginalSource as DependencyObject))
        {
            _previewDragFromItem = false;
            return;
        }

        if (e.ClickCount == 2)
        {
            _previewDragFromItem = false;
            var container = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
            if (container?.DataContext is BitmapImageItem item)
            {
                OpenImageViewer(item.FilePath);
            }

            // Prevent preview panel items from being selected/highlighted.
            e.Handled = true;
            return;
        }

        _previewDragFromItem = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject) != null;

        // Prevent preview panel items from being selected/highlighted.
        // Drag & drop still works via MouseMove + our `_previewDragFromItem` flag.
        e.Handled = true;
    }

    private void OpenImageViewer(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return;
        }

        if (ImageFileHelper.IsArchiveFile(filePath))
        {
            OpenZipViewer(filePath);
            return;
        }

        var viewer = CreateImageViewer(filePath);
        viewer.Owner = this;
        viewer.Show();
        viewer.Activate();
        viewer.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                viewer.Activate();
                viewer.Focus();
            }
            catch
            {
            }
        }, DispatcherPriority.Loaded);
    }

    private void OpenZipViewer(string zipPath)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
        {
            return;
        }

        var entries = ArchiveImageHelper.GetImageEntries(zipPath);
        if (entries.Count == 0)
        {
            ToastPopup.Show(this, $"{Path.GetFileName(zipPath)}에 표시할 이미지가 없습니다");
            return;
        }

        var viewer = new ImageViewerWindow(zipPath, entries, 0)
        {
            Owner = this
        };
        viewer.Show();
        viewer.Activate();
        viewer.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                viewer.Activate();
                viewer.Focus();
            }
            catch { }
        }, DispatcherPriority.Loaded);
    }

    private ImageViewerWindow CreateImageViewer(string filePath)
    {
        if (leftTreeView.SelectedItem is not TreeViewItem directoryItem ||
            directoryItem.Tag is not string directoryPath ||
            string.IsNullOrWhiteSpace(directoryPath))
        {
            return new ImageViewerWindow(filePath);
        }

var orderedPaths = fileListView.Items
            .OfType<FileItem>()
            .Where(item => !item.IsDirectory && !item.IsParent)
            .Select(item => item.FullPath)
            .Where(File.Exists)
            .ToList();

        if (orderedPaths.Count == 0)
        {
            return new ImageViewerWindow(filePath);
        }

        var startIndex = orderedPaths.FindIndex(p => string.Equals(p, filePath, StringComparison.OrdinalIgnoreCase));
        if (startIndex < 0)
        {
            startIndex = 0;
        }

        return new ImageViewerWindow(orderedPaths, startIndex);
    }

    private static bool IsInScrollBar(DependencyObject? source)
    {
        return FindAncestor<ScrollBar>(source) != null;
    }

    private static T? FindAncestor<T>(DependencyObject? source) where T : DependencyObject
    {
        var current = source;
        while (current != null)
        {
            if (current is T match)
            {
                return match;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private static ImageSource? LoadImage(string path)
    {
        return ImageMagickHelper.LoadImageSource(path);
    }

    private static ImageSource? LoadImage(string path, int decodePixelWidth)
    {
        return ImageMagickHelper.LoadImageSource(path, decodePixelWidth);
    }

    private ContextMenu CreateInputFolderContextMenu()
    {
        var contextMenu = new ContextMenu();
        var addFavoriteItem = new MenuItem { Header = "Add Favorite" };
        addFavoriteItem.Click += AddInputFavorite_Click;
        var revealItem = new MenuItem { Header = "Reveal in file explorer" };
        revealItem.Click += RevealInExplorer_Click;
        contextMenu.Items.Add(addFavoriteItem);
        contextMenu.Items.Add(revealItem);
        contextMenu.SetBinding(DataContextProperty, new Binding("PlacementTarget") { RelativeSource = RelativeSource.Self });
        return contextMenu;
    }

    #endregion

    private void CancelPreviewLoading()
    {
        try
        {
            _previewCts?.Cancel();
        }
        catch
        {
            // Ignore cancellation races.
        }
        finally
        {
            _previewCts?.Dispose();
            _previewCts = null;
            _currentPreviewSessionId = Guid.Empty;
        }
    }

    private async Task UpdatePreviewAsync(List<string> selectedPaths)
    {
        CancelPreviewLoading();
        var cts = new CancellationTokenSource();
        _previewCts = cts;
        var previewSessionId = Guid.NewGuid();
        var localSessionId = previewSessionId;
        _currentPreviewSessionId = previewSessionId;

        // Apply layout immediately to keep the UI responsive.
        ApplyPreviewLayout(selectedPaths.Count);
        _previewItems = new ObservableCollection<BitmapImageItem>(selectedPaths.Select(p => new BitmapImageItem(p)));
        imagePreviewList.ItemsSource = _previewItems;
        imagePreviewFit.ItemsSource = _previewItems;
        imagePreviewList.UnselectAll();

        if (selectedPaths.Count == 0)
        {
            return;
        }

        bool many = selectedPaths.Count > 4;
        int decodeWidth = many ? 240 : 1200;
        int firstBatchCount = many ? 12 : selectedPaths.Count; // <=4 is small enough to fully prioritize.

        var loadOrder = Enumerable.Range(0, selectedPaths.Count)
            .OrderBy(i => i < firstBatchCount ? 0 : 1)
            .ThenBy(i => i)
            .ToList();

        try
        {
            await Task.Run(() =>
            {
                foreach (var index in loadOrder)
                {
                    if (cts.IsCancellationRequested)
                    {
                        break;
                    }

                    var path = selectedPaths[index];
                    var image = ImageFileHelper.IsArchiveFile(path)
                        ? ArchiveImageHelper.LoadFirstImageFromArchive(path, decodeWidth)
                        : LoadImage(path, decodeWidth);
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (cts.IsCancellationRequested) return;
                        if (_currentPreviewSessionId != localSessionId) return;
                        if (_previewItems == null) return;
                        if (index < 0 || index >= _previewItems.Count) return;

                        if (image != null)
                        {
                            _previewItems[index].SetLoaded(image);
                        }
                        else
                        {
                            _previewItems[index].SetFailed();
                        }
                    });
                }
            }, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
    }

    private void ApplyPreviewLayout(int itemCount)
    {
        if (itemCount > 4)
        {
            imagePreviewFit.Visibility = Visibility.Collapsed;
            imagePreviewList.Visibility = Visibility.Visible;
            imagePreviewList.ItemTemplate = (DataTemplate)FindResource("PreviewThumbTemplate");
            ScrollViewer.SetVerticalScrollBarVisibility(imagePreviewList, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(imagePreviewList, ScrollBarVisibility.Disabled);
            ScrollViewer.SetCanContentScroll(imagePreviewList, false);
            imagePreviewList.ItemsPanel = (ItemsPanelTemplate)FindResource("PreviewPanelMany");
            return;
        }

        imagePreviewList.Visibility = Visibility.Collapsed;
        imagePreviewFit.Visibility = Visibility.Visible;

        imagePreviewFit.ItemsPanel = itemCount switch
        {
            1 => (ItemsPanelTemplate)FindResource("PreviewPanel1"),
            2 => (ItemsPanelTemplate)FindResource("PreviewPanel2"),
            3 => (ItemsPanelTemplate)FindResource("PreviewPanel3"),
            4 => (ItemsPanelTemplate)FindResource("PreviewPanel4"),
            _ => (ItemsPanelTemplate)FindResource("PreviewPanelMany"),
        };
    }

    private void imagePreviewFit_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (!_previewDragFromItem)
        {
            return;
        }

        var pos = e.GetPosition(imagePreviewFit);
        if (Math.Abs(pos.X - _previewDragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _previewDragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        string[] filePaths = Array.Empty<string>();

// If multiple files are selected in the file list, dragging any preview should move all of them.
        if (fileListView.SelectedItems.Count > 1 &&
            leftTreeView.SelectedItem is TreeViewItem selectedDirectoryItem &&
            selectedDirectoryItem.Tag is string selectedDirectoryPath &&
            !string.IsNullOrWhiteSpace(selectedDirectoryPath))
        {
            var selectedFileItems = fileListView.SelectedItems.OfType<FileItem>().ToList();
            filePaths = selectedFileItems
                .Select(item => item.FullPath)
                .Where(p => !string.IsNullOrEmpty(p) && File.Exists(p))
                .ToArray();
        }

        if (filePaths.Length == 0)
        {
            var item = TryGetPreviewItemFromSource(e.OriginalSource as DependencyObject);
            if (item != null && File.Exists(item.FilePath))
            {
                filePaths = new[] { item.FilePath };
            }
        }

        if (filePaths.Length == 0)
        {
            if (leftTreeView.SelectedItem is not TreeViewItem directoryItem)
            {
                return;
            }

var directoryPath = directoryItem.Tag as string;
            if (string.IsNullOrWhiteSpace(directoryPath))
            {
                return;
            }

            var fileItems = fileListView.SelectedItems.OfType<FileItem>().ToList();
            if (fileItems.Count == 0)
            {
                return;
            }

            filePaths = fileItems.Select(item => item.FullPath).Where(p => !string.IsNullOrEmpty(p) && File.Exists(p)).ToArray();
        }

        if (filePaths.Length == 0)
        {
            return;
        }

        StartExportDrag(imagePreviewFit, filePaths);
    }

    private void imagePreviewFit_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _previewDragStartPoint = e.GetPosition(imagePreviewFit);

        if (e.ClickCount == 2)
        {
            _previewDragFromItem = false;
            var item = TryGetPreviewItemFromSource(e.OriginalSource as DependencyObject);
            if (item != null)
            {
                OpenImageViewer(item.FilePath);
            }

            e.Handled = true;
            return;
        }

        _previewDragFromItem = TryGetPreviewItemFromSource(e.OriginalSource as DependencyObject) != null;
        e.Handled = true;
    }

    private static BitmapImageItem? TryGetPreviewItemFromSource(DependencyObject? source)
    {
        var current = source;
        while (current != null)
        {
            if (current is FrameworkElement fe && fe.DataContext is BitmapImageItem item)
            {
                return item;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    #region Viewer navigation helpers

    /// <summary>주어진 경로(폴더 또는 ZIP)를 최적의 뷰어로 엽니다.</summary>
    internal void OpenViewer(Window? caller, string path, string? fileNameToSelect = null)
    {
        if (Directory.Exists(path))
        {
            var images = GetSortedImageFiles(path);
            if (images.Count > 0)
            {
                var index = 0;
                if (!string.IsNullOrEmpty(fileNameToSelect))
                {
                    index = images.FindIndex(f => string.Equals(Path.GetFileName(f), fileNameToSelect, StringComparison.OrdinalIgnoreCase));
                    if (index < 0) index = 0;
                }

                if (caller is ImageViewerWindow ivw)
                {
                    ivw.UpdateSession(path, images, index);
                }
                else
                {
                    var newViewer = new ImageViewerWindow(images, index) { Owner = this };
                    newViewer.Show();
                    caller?.Close();
                }
                return;
            }
            
            // 폴더에 이미지가 없으면 첫 번째 ZIP 확인
            var firstZip = Directory.GetFiles(path, "*.zip")
                .Concat(Directory.GetFiles(path, "*.cbz"))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (firstZip != null)
            {
                OpenViewer(caller, firstZip);
                return;
            }
        }
        else if (File.Exists(path))
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ImageFileHelper.IsSupportedImageFile(path))
            {
                // 단일 이미지 파일의 경우 해당 폴더를 세션으로 엶
                var dir = Path.GetDirectoryName(path) ?? string.Empty;
                OpenViewer(caller, dir, Path.GetFileName(path));
            }
            else if (ImageFileHelper.IsArchiveFile(path))
            {
                var entries = ArchiveImageHelper.GetImageEntries(path);
                if (entries.Count > 0)
                {
                    if (caller is ImageViewerWindow ivw && ivw.IsInZip && string.Equals(ivw.ZipPath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        // 이미 같은 ZIP을 보고 있으면 아무것도 안 함 (또는 첫 번째로 이동)
                        return;
                    }
                    else if (caller is ImageViewerWindow ivw2)
                    {
                        ivw2.UpdateZipSession(path, entries, 0);
                    }
                    else
                    {
                        var newViewer = new ImageViewerWindow(path, entries, 0) { Owner = this };
                        newViewer.Show();
                        caller?.Close();
                    }
                }
            }
        }
    }

    /// <summary>현재 컨테이너(폴더 또는 ZIP)의 형제 컨테이너로 이동합니다.</summary>
    internal void NavigateToSiblingContainer(Window caller, string currentPath, int direction)
    {
        string parentDir;
        bool currentIsDirectory = Directory.Exists(currentPath);
        if (currentIsDirectory)
        {
            parentDir = Path.GetDirectoryName(currentPath.TrimEnd(Path.DirectorySeparatorChar)) ?? string.Empty;
        }
        else if (File.Exists(currentPath))
        {
            parentDir = Path.GetDirectoryName(currentPath) ?? string.Empty;
        }
        else
        {
            return;
        }

        if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir)) return;

        // ZIP을 보고 있을 때는 형제 ZIP 파일끼리만 순회한다 — 하위 폴더를 목록에 섞으면 폴더명이
        // ZIP 파일명보다 알파벳순으로 뒤에 와도 앞에 와도 순회 도중 불쑥 하위 폴더의 ZIP으로 튀는
        // 문제가 있었다(사용자 리포트). 폴더를 보고 있을 때는 기존대로 형제 폴더/ZIP을 함께 순회한다.
        var containers = new List<string>();
        if (currentIsDirectory)
        {
            containers.AddRange(Directory.GetDirectories(parentDir));
        }
        containers.AddRange(Directory.GetFiles(parentDir, "*.zip"));
        containers.AddRange(Directory.GetFiles(parentDir, "*.cbz"));
        containers.AddRange(Directory.GetFiles(parentDir, "*.rar"));
        containers.AddRange(Directory.GetFiles(parentDir, "*.cbr"));
        
        var sorted = containers
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var currentIndex = sorted.FindIndex(c => 
            string.Equals(c.TrimEnd(Path.DirectorySeparatorChar), 
                          currentPath.TrimEnd(Path.DirectorySeparatorChar), 
                          StringComparison.OrdinalIgnoreCase));

        if (currentIndex < 0) return;

        int targetIndex = currentIndex + (direction > 0 ? 1 : -1);
        string currentName = Path.GetFileName(currentPath.TrimEnd(Path.DirectorySeparatorChar));

        if (targetIndex < 0 || targetIndex >= sorted.Count)
        {
            string boundaryText = direction > 0
                ? $"{currentName}는 마지막 폴더이며 이미지가 없습니다"
                : $"{currentName}는 첫 번째 폴더이며 이미지가 없습니다";

            // 뷰어에 보이던 이미지·목록은 그대로 두고 Toast로만 알린다 — 화면을 비우면
            // _orderedFiles가 비어 PageUp/PageDown 등 다른 탐색이 전부 먹통이 된다.
            ToastPopup.Show(caller, boundaryText);
            return;
        }

        var target = sorted[targetIndex];

        // 이미지가 없는 대상은 여기서 끝내지 않고 "빈 컨테이너"로 뷰어의 현재 위치를 옮긴다
        // (ShowEmptyContainerInViewer). 그래야 다음 ]/[가 이 대상을 기준으로 계속 진행된다.
        if (Directory.Exists(target))
        {
            var images = GetSortedImageFiles(target);
            if (images.Count > 0)
            {
                OpenViewer(caller, target);
                return;
            }

            OpenFirstArchiveOrShowEmpty(caller, target);
        }
        else if (File.Exists(target))
        {
            var entries = ArchiveImageHelper.GetImageEntries(target);
            if (entries.Count > 0)
            {
                OpenViewer(caller, target);
                return;
            }

            ShowEmptyContainerInViewer(caller, target, isArchive: true);
        }
    }

    /// <summary>직접 이미지가 없는 폴더로 이동했을 때 그 폴더의 **첫 번째 압축파일**만 확인해 연다.
    /// 첫 번째 압축파일이 비어 있어도 자동으로 다음 압축파일을 찾지 않는다 — 그러면 첫 번째가 비었다는
    /// 사실을 사용자가 알 수 없다. 대신 그 압축파일을 현재 위치로 삼아 오버레이로 알리고, 이어서
    /// ]를 누르면 두 번째 압축파일로 넘어가게 한다. 압축파일이 아예 없으면 빈 폴더로 안내한다.</summary>
    private void OpenFirstArchiveOrShowEmpty(Window caller, string folder)
    {
        var archives = GetSortedArchiveFiles(folder);
        if (archives.Count == 0)
        {
            ShowEmptyContainerInViewer(caller, folder, isArchive: false);
            return;
        }

        var first = archives[0];
        if (ArchiveImageHelper.GetImageEntries(first).Count > 0)
        {
            OpenViewer(caller, first);
            return;
        }

        var message = archives.Count == 1
            ? "폴더의 유일한 압축파일에 이미지가 없습니다"
            : "첫번째 압축파일에 이미지가 없습니다";
        ShowEmptyContainerInViewer(caller, first, isArchive: true, message);
    }

    /// <summary>이동 대상 컨테이너에 이미지가 없을 때, 뷰어를 "이미지가 없습니다" 오버레이 상태로 전환한다.
    /// 뷰어가 아닌 호출자(현재는 없음)에게는 예전처럼 Toast만 보여준다.</summary>
    private static void ShowEmptyContainerInViewer(Window caller, string containerPath, bool isArchive, string? message = null)
    {
        if (caller is ImageViewerWindow viewer)
        {
            viewer.ShowEmptyContainer(containerPath, isArchive, message);
            return;
        }

        ToastPopup.Show(caller, message ?? (isArchive ? "압축파일에 이미지가 없습니다" : "폴더에 이미지가 없습니다"));
    }


    internal (string directoryPath, IReadOnlyList<string> orderedFiles)? GetSiblingImageFolder(string currentDirectory, int direction)
    {
        // Replaced by NavigateToSiblingContainer, but keeping for compatibility if needed elsewhere
        if (string.IsNullOrWhiteSpace(currentDirectory) || !Directory.Exists(currentDirectory))
            return null;

        var parent = Path.GetDirectoryName(currentDirectory.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent))
            return null;

        var siblingDirs = Directory.GetDirectories(parent)
            .Where(Directory.Exists)
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var currentIndex = siblingDirs.FindIndex(d =>
            string.Equals(d.TrimEnd(Path.DirectorySeparatorChar),
                          currentDirectory.TrimEnd(Path.DirectorySeparatorChar),
                          StringComparison.OrdinalIgnoreCase));

        if (currentIndex < 0)
            return null;

        var targetIndex = currentIndex + direction;
        if (targetIndex < 0 || targetIndex >= siblingDirs.Count)
            return null;

        var targetDir = siblingDirs[targetIndex];
        var imageFiles = GetSortedImageFiles(targetDir);

        if (imageFiles.Count == 0)
            return null;

        return (targetDir, imageFiles);
    }

    internal string? GetSiblingZipFile(string currentZipPath, int direction)
    {
        // Replaced by NavigateToSiblingContainer logic
        if (string.IsNullOrWhiteSpace(currentZipPath))
            return null;

        var directory = Path.GetDirectoryName(currentZipPath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            return null;

        var currentName = Path.GetFileName(currentZipPath);
        var zipFiles = Directory.GetFiles(directory, "*.zip")
            .Concat(Directory.GetFiles(directory, "*.cbz"))
            .Where(File.Exists)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var currentIndex = zipFiles.FindIndex(z =>
            string.Equals(Path.GetFileName(z), currentName, StringComparison.OrdinalIgnoreCase));

        if (currentIndex < 0)
        {
            zipFiles.Add(currentZipPath);
            zipFiles = zipFiles.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            currentIndex = zipFiles.FindIndex(z => string.Equals(z, currentZipPath, StringComparison.OrdinalIgnoreCase));
            if (currentIndex < 0) return null;

            var targetIndex = currentIndex + (direction > 0 ? 1 : -1);
            if (targetIndex < 0 || targetIndex >= zipFiles.Count || zipFiles[targetIndex] == currentZipPath)
                return null;

            return zipFiles[targetIndex];
        }

        var targetIndex2 = currentIndex + direction;
        if (targetIndex2 < 0 || targetIndex2 >= zipFiles.Count)
            return null;

        return zipFiles[targetIndex2];
    }

    /// <summary>현재 컨테이너(zip/폴더)가 들어있는 폴더 자체의 형제 폴더로 이동해 그 폴더의 첫 번째
    /// 컨테이너(이미지 또는 zip/cbz/rar/cbr)를 연다. `[`/`]`(NavigateToSiblingContainer)는 같은 폴더
    /// 안의 형제 컨테이너만 순회하는 반면, 이건 폴더 계층을 한 단계 건너뛴다 — 예: a폴더\1~3.zip을
    /// 보던 중 형제 폴더 b폴더로 건너가 b폴더\4.zip을 연다.</summary>
    internal void NavigateToSiblingFolderContainer(Window caller, string currentContainerFolder, int direction)
    {
        if (string.IsNullOrWhiteSpace(currentContainerFolder) || !Directory.Exists(currentContainerFolder)) return;

        var parentDir = Path.GetDirectoryName(currentContainerFolder.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir)) return;

        var siblingFolders = Directory.GetDirectories(parentDir)
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var currentIndex = siblingFolders.FindIndex(d =>
            string.Equals(d.TrimEnd(Path.DirectorySeparatorChar),
                          currentContainerFolder.TrimEnd(Path.DirectorySeparatorChar),
                          StringComparison.OrdinalIgnoreCase));

        if (currentIndex < 0) return;

        var targetIndex = currentIndex + direction;
        if (targetIndex < 0 || targetIndex >= siblingFolders.Count)
        {
            string boundaryText = direction > 0 ? "마지막 폴더입니다" : "첫 번째 폴더입니다";
            ToastPopup.Show(caller, boundaryText);
            return;
        }

        var targetFolder = siblingFolders[targetIndex];

        var images = GetSortedImageFiles(targetFolder);
        if (images.Count > 0)
        {
            OpenViewer(caller, targetFolder);
            return;
        }

        // Ctrl+]/[도 ]/[와 같은 규칙: 첫 번째 압축파일만 확인하고, 비었으면 그 파일을 현재 위치로 삼아 안내한다.
        OpenFirstArchiveOrShowEmpty(caller, targetFolder);
    }

#endregion

    /// <summary>현재 선택된 폴더의 부모 폴더로 이동합니다 (Alt+Up Arrow).</summary>
    private void NavigateToParentFolder()
    {
        if (leftTreeView.SelectedItem is not TreeViewItem selectedItem ||
            selectedItem.Tag is not string currentPath ||
            string.IsNullOrWhiteSpace(currentPath))
        {
            return;
        }

        var parentPath = Path.GetDirectoryName(currentPath.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(parentPath) || !Directory.Exists(parentPath))
        {
            return;
        }

        SelectTreeViewItemByPath(leftTreeView, parentPath);

        // Keep focus on fileListView for continued keyboard navigation
        _lastFocusedControl = fileListView;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            fileListView.Focus();
        }), DispatcherPriority.Input);
    }

    #region FolderPathTextBox Events

    private void FolderPathTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            var path = FolderPathTextBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
            {
                NavigateToPath(path);
            }
            else
            {
                ToastPopup.Show(this, $"폴더를 찾을 수 없습니다: {path}");
            }
        }
    }

    private void FolderPathTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        // Select all text when entering the text box for quick replacement
        // Use Dispatcher to ensure it happens after the mouse click resets it
        Dispatcher.BeginInvoke(new Action(() => FolderPathTextBox.SelectAll()), DispatcherPriority.Input);
    }

    private void FolderPathTextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!FolderPathTextBox.IsFocused)
        {
            FolderPathTextBox.Focus();
            e.Handled = true;
        }
    }

    private void FolderPathTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        // Restore the current path in case the user typed something invalid
        if (leftTreeView.SelectedItem is TreeViewItem selectedItem &&
            selectedItem.Tag is string currentPath)
        {
            FolderPathTextBox.Text = currentPath;
        }
    }

    /// <summary>FolderPathTextBox에 입력된 경로로 TreeView 선택과 fileListView를 업데이트합니다.</summary>
    private void NavigateToPath(string path)
    {
        path = path.TrimEnd(Path.DirectorySeparatorChar);

        // Try to select the path in the TreeView
        SelectTreeViewItemByPath(leftTreeView, path);

        // Verify the TreeView selection was updated
        if (leftTreeView.SelectedItem is TreeViewItem selectedItem &&
            selectedItem.Tag is string selectedPath &&
            string.Equals(selectedPath.TrimEnd(Path.DirectorySeparatorChar), path, StringComparison.OrdinalIgnoreCase))
        {
            // TreeView selection worked, fileListView already updated via TreeView_SelectedItemChanged
            _lastFocusedControl = fileListView;
            Dispatcher.BeginInvoke(new Action(() => fileListView.Focus()), DispatcherPriority.Input);
        }
        else
        {
            // TreeView selection failed (e.g., already on this node), manually trigger update
            if (leftTreeView.SelectedItem is TreeViewItem item)
            {
                UpdateFileListView(item);
            }
        }
    }

    #endregion

    private static List<string> GetSortedImageFiles(string folderPath)
    {
        return Directory.GetFiles(folderPath)
            .Where(f => ImageMagickHelper.GetSupportedExtensions().Contains(Path.GetExtension(f)))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void AboutLicenses_Click(object sender, RoutedEventArgs e)
    {
        var noticeText = GetOpenSourceLicenseNoticeText();
        var window = new TextReportWindow("About PicZipVu & Open Source Licenses", noticeText)
        {
            Owner = this
        };
        window.ShowDialog();
    }

    public static string GetOpenSourceLicenseNoticeText()
    {
        return @"========================================================================
PicZipVu - Image & Archive Viewer
========================================================================

Third-Party Open Source Software Notices
------------------------------------------------------------------------

1. Magick.NET
   License: Apache License 2.0
   Copyright: Copyright 2013-2026 Dirk Lemstra
   Website: https://github.com/dlemstra/Magick.NET
   Summary: Used for reading and processing image formats including WebP and AVIF.
   Bundled ImageMagick (ImageMagick License, Copyright ImageMagick Studio LLC,
   https://imagemagick.org/license/) and its libraries (libwebp, libheif, libpng, etc.);
   see THIRD-PARTY-NOTICES.md for the full list.

2. SharpCompress
   License: MIT License
   Copyright: Copyright (c) 2025 Adam Hathcock
   Website: https://github.com/adamhathcock/sharpcompress
   Summary: Used for archive file reading (ZIP, CBZ, RAR, CBR).

3. UnRAR Restriction Notice (Required by UnRAR License)
   ""이 소프트웨어는 RAR 호환 압축기 개발에 사용될 수 없습니다""
   Notice: The UnRAR library and port contained in SharpCompress are used solely
   for archive extraction and reading. The creation of RAR archives or development
   of a RAR-compatible compressor is strictly prohibited under the UnRAR license.

========================================================================";
    }
}


using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PicZipVu;

/// <summary>워크스페이스 관리 창입니다. 워크스페이스 열기, 이름 변경, 삭제 기능을 제공합니다.</summary>
public partial class WorkspaceManagerWindow : Window
{
    private readonly AppSettings _settings;

    /// <summary>워크스페이스가 변경되었는지 여부를 나타냅니다.</summary>
    public bool HasChanges { get; private set; }

    /// <summary>다이얼로그 종료 후 열도록 요청된 워크스페이스 이름입니다.</summary>
    public string? RequestedOpenWorkspaceName { get; private set; }

    /// <summary>지정된 설정으로 워크스페이스 관리 창을 초기화합니다.</summary>
    /// <param name="settings">애플리케이션 설정 객체입니다.</param>
    /// <exception cref="ArgumentNullException">settings가 null인 경우 발생합니다.</exception>
    public WorkspaceManagerWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

        Loaded += (_, _) =>
        {
            RefreshList(select: _settings.CurrentWorkspaceName);
            UpdateDetails(GetSelectedName());
        };
    }

    private void RefreshList(string? select)
    {
        var names = _settings.Workspaces.Keys.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
        WorkspaceList.ItemsSource = names;
        WorkspaceList.SelectedItem = select != null && names.Contains(select) ? select : names.FirstOrDefault();
        UpdateButtonsEnabled();
    }

    private string? GetSelectedName() => WorkspaceList.SelectedItem as string;

    private void UpdateButtonsEnabled()
    {
        bool hasSelection = GetSelectedName() != null;
        OpenButton.IsEnabled = hasSelection;
        RenameButton.IsEnabled = hasSelection;
        DeleteButton.IsEnabled = hasSelection;
    }

    private void UpdateDetails(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || !_settings.Workspaces.TryGetValue(name, out var ws) || ws == null)
        {
            TitleText.Text = "Workspace";
            SubtitleText.Text = "Select a workspace on the left.";
            SelectedPathText.Text = "-";
            CountsText.Text = "-";
            UpdateButtonsEnabled();
            return;
        }

        TitleText.Text = name;
        SubtitleText.Text = string.Equals(_settings.CurrentWorkspaceName, name, StringComparison.Ordinal)
            ? "This is the current workspace."
            : "Saved workspace.";

        SelectedPathText.Text = string.IsNullOrWhiteSpace(ws.SelectedPath) ? "-" : ws.SelectedPath;
        int favorites = ws.FavoritePaths?.Count ?? 0;
        int history = ws.HistoryPaths?.Count ?? 0;
        CountsText.Text = $"Favorites: {favorites}, History: {history}";
        UpdateButtonsEnabled();
    }

    private void WorkspaceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateDetails(GetSelectedName());
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var name = GetSelectedName();
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        RequestedOpenWorkspaceName = name;
        DialogResult = true;
        Close();
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        var oldName = GetSelectedName();
        if (string.IsNullOrWhiteSpace(oldName))
        {
            return;
        }

        var dialog = new WorkspaceNameDialog("Rename Workspace", "New workspace name", oldName)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var newName = dialog.ResultName.Trim();
        if (string.IsNullOrWhiteSpace(newName) || string.Equals(newName, oldName, StringComparison.CurrentCulture))
        {
            return;
        }

        if (_settings.Workspaces.ContainsKey(newName))
        {
            MessageBox.Show("A workspace with that name already exists.", "Rename Workspace", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!_settings.Workspaces.TryGetValue(oldName, out var ws) || ws == null)
        {
            return;
        }

        _settings.Workspaces.Remove(oldName);
        _settings.Workspaces[newName] = ws;

        if (string.Equals(_settings.CurrentWorkspaceName, oldName, StringComparison.Ordinal))
        {
            _settings.CurrentWorkspaceName = newName;
        }

        HasChanges = true;
        RefreshList(select: newName);
        UpdateDetails(newName);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var name = GetSelectedName();
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var result = MessageBox.Show(
            $"Delete workspace '{name}'?",
            "Delete Workspace",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        if (_settings.Workspaces.Remove(name))
        {
            if (string.Equals(_settings.CurrentWorkspaceName, name, StringComparison.Ordinal))
            {
                _settings.CurrentWorkspaceName = null;
            }

            HasChanges = true;
            RefreshList(select: _settings.CurrentWorkspaceName);
            UpdateDetails(GetSelectedName());
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = HasChanges;
        Close();
    }
}



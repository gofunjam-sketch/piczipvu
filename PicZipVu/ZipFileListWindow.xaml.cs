using System.Windows;
using System.Windows.Input;

namespace PicZipVu;

/// <summary>ZIP 파일 내 이미지 엔트리 목록을 표시하는 창입니다.</summary>
public partial class ZipFileListWindow : Window
{
    private readonly List<EntryItem> _entries;
    private readonly Action<int> _onSelected;

    /// <summary>ZIP 파일 내 단일 이미지 엔트리를 나타내는 레코드입니다.</summary>
    /// <param name="EntryName">ZIP 내부의 전체 경로명입니다.</param>
    /// <param name="DisplayName">화면에 표시할 파일 이름입니다.</param>
    /// <param name="Index">목록 내 인덱스입니다.</param>
    public record EntryItem(string EntryName, string DisplayName, int Index);

    /// <summary>ZIP 이미지 목록 창을 초기화합니다.</summary>
    /// <param name="entryNames">ZIP 파일 내 이미지 엔트리 이름 목록입니다.</param>
    /// <param name="currentIndex">현재 선택된 인덱스입니다.</param>
    /// <param name="onSelected">엔트리 선택 시 호출될 콜백입니다.</param>
    public ZipFileListWindow(List<string> entryNames, int currentIndex, Action<int> onSelected)
    {
        InitializeComponent();

        _onSelected = onSelected;
        _entries = entryNames.Select((name, i) => new EntryItem(name, ZipImageHelper.GetEntryFileName(name), i)).ToList();

        FileListView.ItemsSource = _entries;
        HeaderText.Text = $"Images ({_entries.Count})";

        if (currentIndex >= 0 && currentIndex < _entries.Count)
        {
            FileListView.SelectedIndex = currentIndex;
            FileListView.ScrollIntoView(FileListView.SelectedItem);
        }
    }

    private void SelectAndClose(int index)
    {
        _onSelected(index);
        Close();
    }

    private void FileListView_PreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FileListView.SelectedItem is EntryItem item)
        {
            SelectAndClose(item.Index);
        }
    }

    private void FileListView_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && FileListView.SelectedItem is EntryItem item)
        {
            SelectAndClose(item.Index);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
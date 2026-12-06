using System;
using System.Windows;
using System.Windows.Input;

namespace PicZipVu;

/// <summary>파일 복사/이동 진행 상황을 나타내는 값입니다. 백그라운드 스레드에서 생성되어
/// IProgress&lt;T&gt;를 통해 UI 스레드로 전달됩니다.</summary>
public readonly record struct FileOperationProgressInfo(int CurrentIndex, int TotalCount, string CurrentFileName, long BytesDone, long TotalBytes);

/// <summary>대용량 파일 복사/이동 중 진행률을 보여주는 작은 팝업입니다.
/// 빠르게 끝나는 작업에서는 호출자가 아예 Show()하지 않고 넘어갈 수 있도록 모덜리스(Show)로 동작한다.</summary>
public partial class FileOperationProgressWindow : Window
{
    /// <summary>사용자가 취소 버튼을 누르거나 ESC를 눌렀을 때 발생합니다.</summary>
    public event EventHandler? CancelRequested;

    public FileOperationProgressWindow(bool isCut, int totalCount, long totalBytes)
    {
        InitializeComponent();

        TitleText.Text = isCut ? "파일 이동 중..." : "파일 복사 중...";
        Title = TitleText.Text;
        ProgressBarControl.Maximum = totalBytes > 0 ? totalBytes : 1;
        CountText.Text = $"0 / {totalCount}";
    }

    /// <summary>바이트 단위 진행률이 의미 없는 작업(예: 이미지 리사이즈)용 생성자입니다.
    /// UpdateProgress에 넘기는 FileOperationProgressInfo의 BytesDone/TotalBytes 자리에
    /// 처리한 항목 수/전체 항목 수를 그대로 넣으면 된다.</summary>
    public FileOperationProgressWindow(string title, int totalCount)
    {
        InitializeComponent();

        TitleText.Text = title;
        Title = title;
        ProgressBarControl.Maximum = totalCount > 0 ? totalCount : 1;
        CountText.Text = $"0 / {totalCount}";
    }

    /// <summary>백그라운드 작업 스레드가 IProgress&lt;T&gt;.Report를 통해 호출한다 (자동으로 UI 스레드에서 실행됨).</summary>
    public void UpdateProgress(FileOperationProgressInfo info)
    {
        ProgressBarControl.Value = Math.Clamp((double)info.BytesDone, 0, ProgressBarControl.Maximum);
        FileNameText.Text = info.CurrentFileName;
        CountText.Text = $"{info.CurrentIndex} / {info.TotalCount}";
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        CancelButton.IsEnabled = false;
        CancelRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelButton_Click(sender, e);
            e.Handled = true;
        }
    }
}

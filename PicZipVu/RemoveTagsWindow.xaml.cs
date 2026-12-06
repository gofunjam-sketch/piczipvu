using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace PicZipVu;

/// <summary>선택된 이미지들에서 WD14/PNG 텍스트/EXIF 태그를 모두 지우는 대화상자입니다. 저장 위치는
/// 같은 폴더(원본 덮어쓰기)/보관 폴더/다른 폴더 중 고르며, 백그라운드에서 처리합니다.</summary>
public partial class RemoveTagsWindow : Window
{
    private const string BackupSubfolderName = "notags";

    private readonly IReadOnlyList<string> _imagePaths;

    public RemoveTagsWindow(IReadOnlyList<string> imagePaths)
    {
        InitializeComponent();
        _imagePaths = imagePaths;
        SelectedCountText.Text = $"{imagePaths.Count}개 파일 선택됨";
        BackupFolderRadio.IsChecked = true; // 덮어쓰기가 기본이면 실수로 원본을 잃기 쉽다.
    }

    private void SaveModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (OtherFolderTextBox == null || BrowseOtherFolderButton == null) return;

        bool otherFolder = OtherFolderRadio.IsChecked == true;
        OtherFolderTextBox.IsEnabled = otherFolder;
        BrowseOtherFolderButton.IsEnabled = otherFolder;
    }

    private void BrowseOtherFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "저장할 폴더 선택" };
        if (!string.IsNullOrWhiteSpace(OtherFolderTextBox.Text) && Directory.Exists(OtherFolderTextBox.Text))
        {
            dialog.InitialDirectory = OtherFolderTextBox.Text;
        }

        if (dialog.ShowDialog(this) == true)
        {
            OtherFolderTextBox.Text = dialog.FolderName;
        }
    }

    private async void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        var overwrite = SameFolderRadio.IsChecked == true;
        var otherFolderPath = (OtherFolderTextBox.Text ?? string.Empty).Trim();
        if (OtherFolderRadio.IsChecked == true && string.IsNullOrWhiteSpace(otherFolderPath))
        {
            MessageBox.Show("저장할 다른 폴더를 지정하세요.", "모든 태그 제거", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (overwrite &&
            MessageBox.Show(
                "원본 파일을 태그가 제거된 파일로 덮어씁니다. 같은 이름의 .txt(WD14 태그) 파일이 있으면 휴지통으로 이동합니다.\n계속할까요?",
                "모든 태그 제거", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        var sourceFolder = Path.GetDirectoryName(_imagePaths[0]) ?? string.Empty;
        var outputFolder = overwrite ? sourceFolder
            : BackupFolderRadio.IsChecked == true ? Path.Combine(sourceFolder, BackupSubfolderName)
            : otherFolderPath;
        try
        {
            Directory.CreateDirectory(outputFolder);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"대상 폴더를 준비하지 못했습니다: {ex.Message}", "모든 태그 제거", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var jobs = new List<(string Source, string Dest)>();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in _imagePaths)
        {
            // 덮어쓰기가 아니면 이름이 겹칠 때 "이름 (2)"로 피한다(원본·기존 파일을 건드리지 않는다).
            var dest = overwrite
                ? source
                : ImageConvertNaming.GetUniqueDestinationPath(outputFolder, Path.GetFileName(source), reserved);
            reserved.Add(dest);
            jobs.Add((source, dest));
        }

        RemoveButton.IsEnabled = false;
        CancelButton.IsEnabled = false;

        var progressWindow = new FileOperationProgressWindow("태그 제거 중...", jobs.Count) { Owner = this };
        var cts = new CancellationTokenSource();
        progressWindow.CancelRequested += (_, _) => cts.Cancel();
        var progress = new Progress<FileOperationProgressInfo>(progressWindow.UpdateProgress);

        var task = Task.Run(() => RunJobs(jobs, overwrite, progress, cts.Token), cts.Token);

        var windowShown = await Task.WhenAny(task, Task.Delay(TimeSpan.FromMilliseconds(400))) != task;
        if (windowShown) progressWindow.Show();

        var (successCount, errorCount, canceled) = await task;

        if (windowShown) progressWindow.Close();

        RemoveButton.IsEnabled = true;
        CancelButton.IsEnabled = true;

        if (errorCount > 0)
        {
            MessageBox.Show($"{errorCount}개 파일의 태그 제거에 실패했습니다.", "모든 태그 제거", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        if (Owner is Window owner)
        {
            ToastPopup.Show(owner, canceled ? $"{successCount}개 처리 후 취소됨" : $"{successCount}개 파일 태그 제거 완료");
        }
        if (canceled) return;

        DialogResult = true;
        Close();
    }

    /// <summary>백그라운드 스레드에서 호출된다. 덮어쓰기 모드에서는 성공한 파일의 .txt 사이드카를 휴지통으로 보낸다.</summary>
    private static (int SuccessCount, int ErrorCount, bool Canceled) RunJobs(
        List<(string Source, string Dest)> jobs,
        bool overwrite,
        IProgress<FileOperationProgressInfo> progress,
        CancellationToken token)
    {
        int success = 0;
        int errors = 0;

        for (int i = 0; i < jobs.Count; i++)
        {
            if (token.IsCancellationRequested) return (success, errors, true);

            var (source, dest) = jobs[i];
            progress.Report(new FileOperationProgressInfo(i, jobs.Count, Path.GetFileName(source), i, jobs.Count));

            if (!ImageMagickHelper.RemoveTagsAndSave(source, dest))
            {
                errors++;
                continue;
            }
            success++;

            var sidecar = Path.ChangeExtension(source, ".txt");
            if (overwrite && File.Exists(sidecar))
            {
                try
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                        sidecar,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                catch
                {
                    errors++;
                }
            }
        }

        progress.Report(new FileOperationProgressInfo(jobs.Count, jobs.Count, string.Empty, jobs.Count, jobs.Count));
        return (success, errors, false);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
    }
}

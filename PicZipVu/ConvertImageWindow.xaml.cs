using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PicZipVu;

/// <summary>선택된 이미지 파일들을 PNG 또는 JPG로 일괄 변환하는 대화상자입니다. 변환할 포맷(JPG는 품질 포함)과
/// 저장 위치(같은 폴더/보관 폴더/다른 폴더)를 입력받아 백그라운드에서 처리합니다. 원본은 항상 보존합니다.</summary>
public partial class ConvertImageWindow : Window
{
    private const uint DefaultJpegQuality = 95;

    private readonly IReadOnlyList<string> _imagePaths;

    public ConvertImageWindow(IReadOnlyList<string> imagePaths)
    {
        InitializeComponent();
        _imagePaths = imagePaths;

        SelectedCountText.Text = $"{imagePaths.Count}개 파일 선택됨";

        PngRadio.IsChecked = true;
        SameFolderRadio.IsChecked = true;

        UpdateFormatState();
        UpdateSaveModeState();
    }

    private ConvertTargetFormat SelectedFormat =>
        JpegRadio.IsChecked == true ? ConvertTargetFormat.Jpeg : ConvertTargetFormat.Png;

    // ─── 포맷 ────────────────────────────────────────────────────────

    private void FormatRadio_Checked(object sender, RoutedEventArgs e) => UpdateFormatState();

    private void UpdateFormatState()
    {
        // InitializeComponent 도중 라디오의 Checked가 먼저 불리면 아래 컨트롤이 아직 없을 수 있다.
        if (QualityTextBox == null || PreviewFileNameText == null) return;

        bool isJpeg = SelectedFormat == ConvertTargetFormat.Jpeg;
        QualityTextBox.IsEnabled = isJpeg;
        QualityLabelText.Opacity = isJpeg ? 1.0 : 0.5;
        FormatHintText.Text = isJpeg ? "투명 영역은 흰색으로 채워집니다." : "투명도가 유지됩니다.";
        UpdatePreview();
    }

    // ─── 파일 저장 위치 ──────────────────────────────────────────────

    private void SaveModeRadio_Checked(object sender, RoutedEventArgs e) => UpdateSaveModeState();

    private void UpdateSaveModeState()
    {
        if (OtherFolderTextBox == null || BrowseOtherFolderButton == null) return;

        bool otherFolder = OtherFolderRadio.IsChecked == true;
        OtherFolderTextBox.IsEnabled = otherFolder;
        BrowseOtherFolderButton.IsEnabled = otherFolder;
        UpdatePreview();
    }

    private void OtherFolderTextBox_TextChanged(object sender, TextChangedEventArgs e) => UpdatePreview();

    private void BrowseOtherFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "저장할 폴더 선택"
        };
        if (!string.IsNullOrWhiteSpace(OtherFolderTextBox.Text) && Directory.Exists(OtherFolderTextBox.Text))
        {
            dialog.InitialDirectory = OtherFolderTextBox.Text;
        }

        if (dialog.ShowDialog(this) == true)
        {
            OtherFolderTextBox.Text = dialog.FolderName;
        }
    }

    private void UpdatePreview()
    {
        if (PreviewFileNameText == null) return;

        if (_imagePaths.Count == 0)
        {
            PreviewFileNameText.Text = string.Empty;
            return;
        }

        PreviewFileNameText.Text = ImageConvertNaming.BuildOutputFileName(Path.GetFileName(_imagePaths[0]), SelectedFormat);
    }

    // ─── 실행 ────────────────────────────────────────────────────────

    /// <summary>화면 입력값을 검사해 JPG 품질을 돌려준다. PNG를 고른 경우 품질은 쓰이지 않으므로 기본값을 돌려준다.</summary>
    private bool TryReadJpegQuality(out uint quality, out string error)
    {
        error = string.Empty;
        quality = DefaultJpegQuality;
        if (SelectedFormat != ConvertTargetFormat.Jpeg) return true;

        if (!uint.TryParse(QualityTextBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out quality)
            || quality < 1 || quality > 100)
        {
            error = "JPG 품질은 1~100 사이의 숫자여야 합니다.";
            return false;
        }
        return true;
    }

    private async void ConvertButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadJpegQuality(out var quality, out var error))
        {
            MessageBox.Show(error, "이미지 변환", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var saveMode = BackupFolderRadio.IsChecked == true ? ResizeSaveMode.BackupSubfolder
                     : OtherFolderRadio.IsChecked == true ? ResizeSaveMode.OtherFolder
                     : ResizeSaveMode.SameFolder;
        var otherFolderPath = (OtherFolderTextBox.Text ?? string.Empty).Trim();
        if (saveMode == ResizeSaveMode.OtherFolder && string.IsNullOrWhiteSpace(otherFolderPath))
        {
            MessageBox.Show("저장할 다른 폴더를 지정하세요.", "이미지 변환", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var format = SelectedFormat;
        string outputFolder;
        try
        {
            outputFolder = ResolveOutputFolder(saveMode, otherFolderPath);
            Directory.CreateDirectory(outputFolder);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"대상 폴더를 준비하지 못했습니다: {ex.Message}", "이미지 변환", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var jobs = new List<(string Source, string Dest)>();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int skipped = 0;
        foreach (var sourcePath in _imagePaths)
        {
            // 같은 폴더에서 이미 대상 포맷인 파일은 다시 인코딩해 봐야 "이름 (2)" 사본만 늘어난다. 건너뛴다.
            if (ImageConvertNaming.IsAlreadyTargetFormat(sourcePath, format) &&
                string.Equals(Path.GetDirectoryName(sourcePath), outputFolder, StringComparison.OrdinalIgnoreCase))
            {
                skipped++;
                continue;
            }

            var outputName = ImageConvertNaming.BuildOutputFileName(Path.GetFileName(sourcePath), format);
            var destPath = ImageConvertNaming.GetUniqueDestinationPath(outputFolder, outputName, reserved);
            reserved.Add(destPath);
            jobs.Add((sourcePath, destPath));
        }

        if (jobs.Count == 0)
        {
            MessageBox.Show("선택한 파일이 모두 이미 같은 포맷이라 변환할 것이 없습니다.", "이미지 변환",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        ConvertButton.IsEnabled = false;
        CancelButton.IsEnabled = false;

        var progressWindow = new FileOperationProgressWindow("이미지 변환 중...", jobs.Count) { Owner = this };
        var cts = new CancellationTokenSource();
        progressWindow.CancelRequested += (_, _) => cts.Cancel();
        var progress = new Progress<FileOperationProgressInfo>(progressWindow.UpdateProgress);

        var convertTask = Task.Run(() => RunConvertJobs(jobs, format, quality, progress, cts.Token), cts.Token);

        var firstCompleted = await Task.WhenAny(convertTask, Task.Delay(TimeSpan.FromMilliseconds(400)));
        var windowShown = firstCompleted != convertTask;
        if (windowShown)
        {
            progressWindow.Show();
        }

        var (successCount, errorCount, canceled) = await convertTask;

        if (windowShown)
        {
            progressWindow.Close();
        }

        ConvertButton.IsEnabled = true;
        CancelButton.IsEnabled = true;

        if (errorCount > 0)
        {
            MessageBox.Show($"{errorCount}개 파일 변환에 실패했습니다.", "이미지 변환", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        if (canceled)
        {
            ShowOwnerToast($"{successCount}개 처리 후 취소됨");
            return;
        }

        ShowOwnerToast(skipped > 0
            ? $"{successCount}개 파일 변환 완료 (이미 같은 포맷 {skipped}개 제외)"
            : $"{successCount}개 파일 변환 완료");
        DialogResult = true;
        Close();
    }

    private void ShowOwnerToast(string message)
    {
        if (Owner is Window ownerWindow)
        {
            ToastPopup.Show(ownerWindow, message);
        }
    }

    private string ResolveOutputFolder(ResizeSaveMode saveMode, string otherFolderPath)
    {
        var sourceFolder = Path.GetDirectoryName(_imagePaths[0]) ?? string.Empty;
        return saveMode switch
        {
            ResizeSaveMode.BackupSubfolder => Path.Combine(sourceFolder, ImageConvertNaming.BackupSubfolderName),
            ResizeSaveMode.OtherFolder => otherFolderPath,
            _ => sourceFolder
        };
    }

    /// <summary>계획된 변환 작업들을 순서대로 실행한다. 백그라운드 스레드에서 호출된다.</summary>
    private static (int SuccessCount, int ErrorCount, bool Canceled) RunConvertJobs(
        List<(string Source, string Dest)> jobs,
        ConvertTargetFormat format,
        uint jpegQuality,
        IProgress<FileOperationProgressInfo> progress,
        CancellationToken token)
    {
        int success = 0;
        int errors = 0;

        for (int i = 0; i < jobs.Count; i++)
        {
            if (token.IsCancellationRequested)
            {
                return (success, errors, true);
            }

            var (source, dest) = jobs[i];
            progress.Report(new FileOperationProgressInfo(i, jobs.Count, Path.GetFileName(source), i, jobs.Count));

            bool ok;
            try
            {
                ok = ImageMagickHelper.ConvertAndSave(source, dest, format, jpegQuality);
            }
            catch
            {
                ok = false;
            }

            if (ok) success++; else errors++;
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

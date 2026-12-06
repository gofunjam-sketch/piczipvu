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
using ImageMagick;

namespace PicZipVu;

/// <summary>선택된 이미지 파일들을 일괄 리사이즈하는 대화상자입니다. 크기(픽셀/퍼센트, 비율 유지/맞추기),
/// 저장 위치(같은 폴더/보관 폴더/다른 폴더), 파일명 접두·접미를 입력받아 백그라운드에서 처리합니다.</summary>
public partial class ResizeImageWindow : Window
{
    /// <summary>"파일 보관 폴더에 저장"을 선택했을 때 원본 폴더 안에 만드는 고정 하위 폴더 이름입니다.</summary>
    private const string BackupSubfolderName = "resized";

    private static readonly (int Width, int Height)[] PixelPresets =
    {
        (160, 120), (320, 240), (640, 480), (720, 576),
        (800, 600), (1024, 768), (1280, 1024), (1600, 1200)
    };

    private static readonly int[] PercentPresets = { 25, 50, 75, 200, 300, 400, 500 };

    private readonly AppSettings _settings;
    private readonly IReadOnlyList<string> _imagePaths;

    public ResizeImageWindow(AppSettings settings, IReadOnlyList<string> imagePaths)
    {
        InitializeComponent();
        _settings = settings;
        _imagePaths = imagePaths;

        SelectedCountText.Text = $"{imagePaths.Count}개 파일 선택됨";
        RefreshProfileCombo(selectName: null);

        PixelModeRadio.IsChecked = true;
        KeepAspectCheck.IsChecked = true;
        SameFolderRadio.IsChecked = true;
        PrefixRadio.IsChecked = true;

        UpdateModeState();
        UpdateSaveModeState();
        UpdatePreview();
    }

    // ─── 크기 모드(픽셀/%, 비율 유지/맞추기) ────────────────────────────

    private void SizeModeRadio_Checked(object sender, RoutedEventArgs e) => UpdateModeState();

    private void SizeTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (PercentModeRadio.IsChecked == true)
        {
            // %모드는 가로/세로를 항상 같은 비율로 늘리므로, 높이 칸은 너비 칸을 그대로 따라간다.
            HeightTextBox.Text = WidthTextBox.Text;
        }
        UpdatePreview();
    }

    /// <summary>비율 유지와 맞추기는 화면상 체크박스라 상호 배타적으로 코드에서 직접 관리해야 한다
    /// (RadioButton의 GroupName 같은 자동 배타 처리가 없다). "먼저 상대를 끄고 나를 켠다" 순서를 지키면
    /// Checked 이벤트가 서로를 다시 꺼도 최종 상태가 항상 올바르게 수렴한다.</summary>
    private void KeepAspectCheck_Checked(object sender, RoutedEventArgs e)
    {
        FitBoxCheck.IsChecked = false;
        UpdateModeState();
    }

    private void FitBoxCheck_Checked(object sender, RoutedEventArgs e)
    {
        KeepAspectCheck.IsChecked = false;
        UpdateModeState();
    }

    private void UpdateModeState()
    {
        bool isPercent = PercentModeRadio.IsChecked == true;

        // 맞추기(박스 안에 fit)는 픽셀 모드 전용 개념이라 %모드에서는 끄고 비활성화한다.
        FitBoxCheck.IsEnabled = !isPercent;
        if (isPercent && FitBoxCheck.IsChecked == true)
        {
            FitBoxCheck.IsChecked = false;
            KeepAspectCheck.IsChecked = true;
        }

        // %모드는 높이가 너비를 그대로 따라가므로 직접 입력할 필요가 없다.
        HeightTextBox.IsEnabled = !isPercent;

        WidthLabelText.Text = isPercent ? "너비 (%)" : "너비";
        HeightLabelText.Text = isPercent ? "높이 (%)" : "높이";

        if (isPercent)
        {
            HeightTextBox.Text = WidthTextBox.Text;
        }

        UpdatePreview();
    }

    private void PresetButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = PresetButton };

        if (PercentModeRadio.IsChecked == true)
        {
            foreach (var percent in PercentPresets)
            {
                var value = percent;
                var item = new MenuItem { Header = $"{value}%" };
                item.Click += (_, _) =>
                {
                    WidthTextBox.Text = value.ToString(CultureInfo.InvariantCulture);
                    HeightTextBox.Text = WidthTextBox.Text;
                };
                menu.Items.Add(item);
            }
        }
        else
        {
            foreach (var (width, height) in PixelPresets)
            {
                var w = width;
                var h = height;
                var item = new MenuItem { Header = $"{w}x{h}" };
                item.Click += (_, _) =>
                {
                    // 명시적으로 너비와 높이를 둘 다 고른 것이므로 맞추기 모드로 전환한다.
                    FitBoxCheck.IsChecked = true;
                    WidthTextBox.Text = w.ToString(CultureInfo.InvariantCulture);
                    HeightTextBox.Text = h.ToString(CultureInfo.InvariantCulture);
                };
                menu.Items.Add(item);
            }
        }

        menu.IsOpen = true;
    }

    // ─── 파일 저장 위치 ──────────────────────────────────────────────

    private void SaveModeRadio_Checked(object sender, RoutedEventArgs e) => UpdateSaveModeState();

    private void UpdateSaveModeState()
    {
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

    private void AffixPositionRadio_Checked(object sender, RoutedEventArgs e) => UpdatePreview();

    private void AffixTextBox_TextChanged(object sender, TextChangedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        if (_imagePaths.Count == 0)
        {
            PreviewFileNameText.Text = string.Empty;
            return;
        }

        var originalName = Path.GetFileName(_imagePaths[0]);
        var isPrefix = PrefixRadio.IsChecked == true;
        var affix = AffixTextBox.Text ?? string.Empty;
        PreviewFileNameText.Text = BuildOutputFileName(originalName, isPrefix, affix);
    }

    private static string BuildOutputFileName(string originalFileName, bool isPrefix, string affix)
    {
        if (string.IsNullOrEmpty(affix)) return originalFileName;

        var nameOnly = Path.GetFileNameWithoutExtension(originalFileName);
        var ext = Path.GetExtension(originalFileName);
        return isPrefix ? $"{affix}{nameOnly}{ext}" : $"{nameOnly}{affix}{ext}";
    }

    // ─── 프리셋 프로필 저장/불러오기 ─────────────────────────────────

    private void ProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is ResizeImageProfile profile)
        {
            ApplyProfile(profile);
        }
    }

    private void ApplyProfile(ResizeImageProfile profile)
    {
        PercentModeRadio.IsChecked = profile.UsePercent;
        PixelModeRadio.IsChecked = !profile.UsePercent;

        WidthTextBox.Text = profile.WidthValue > 0 ? FormatNumber(profile.WidthValue) : string.Empty;
        HeightTextBox.Text = profile.HeightValue > 0 ? FormatNumber(profile.HeightValue) : string.Empty;

        // 순서 중요: 먼저 둘 다 끄고, 프로필이 가리키는 쪽만 마지막에 켠다 (상호 배타 처리와 충돌 방지).
        KeepAspectCheck.IsChecked = false;
        FitBoxCheck.IsChecked = false;
        if (profile.FitMode == ResizeFitMode.FitBox)
        {
            FitBoxCheck.IsChecked = true;
        }
        else
        {
            KeepAspectCheck.IsChecked = true;
        }

        SameFolderRadio.IsChecked = profile.SaveMode == ResizeSaveMode.SameFolder;
        BackupFolderRadio.IsChecked = profile.SaveMode == ResizeSaveMode.BackupSubfolder;
        OtherFolderRadio.IsChecked = profile.SaveMode == ResizeSaveMode.OtherFolder;
        OtherFolderTextBox.Text = profile.OtherFolderPath;

        PrefixRadio.IsChecked = profile.AffixPosition == ResizeAffixPosition.Prefix;
        SuffixRadio.IsChecked = profile.AffixPosition == ResizeAffixPosition.Suffix;
        AffixTextBox.Text = profile.AffixText;

        UpdateModeState();
        UpdateSaveModeState();
    }

    private static string FormatNumber(double value) =>
        value == Math.Floor(value) ? ((long)value).ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);

    private void SaveProfileButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildProfileFromUi(out var profile, out var error))
        {
            MessageBox.Show(error, "리사이즈 프리셋", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var existingName = (ProfileCombo.SelectedItem as ResizeImageProfile)?.Name ?? string.Empty;
        var dialog = new WorkspaceNameDialog("프리셋 저장", "프리셋 이름", existingName) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var name = dialog.ResultName;
        if (string.IsNullOrWhiteSpace(name)) return;
        profile.Name = name;

        var existing = _settings.ResizeImageProfiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            _settings.ResizeImageProfiles.Remove(existing);
        }
        _settings.ResizeImageProfiles.Add(profile);
        RefreshProfileCombo(selectName: name);
    }

    private void DeleteProfileButton_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not ResizeImageProfile profile) return;

        if (MessageBox.Show($"'{profile.Name}' 프리셋을 삭제할까요?", "리사이즈 프리셋", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        _settings.ResizeImageProfiles.Remove(profile);
        RefreshProfileCombo(selectName: null);
    }

    private void RefreshProfileCombo(string? selectName)
    {
        ProfileCombo.ItemsSource = null;
        ProfileCombo.ItemsSource = _settings.ResizeImageProfiles;
        if (selectName != null)
        {
            ProfileCombo.SelectedItem = _settings.ResizeImageProfiles.FirstOrDefault(p => p.Name == selectName);
        }
    }

    // ─── 실행 ────────────────────────────────────────────────────────

    /// <summary>화면 입력값으로부터 ResizeImageProfile을 만들고 유효성을 검사한다. Name은 비워둔 채
    /// 반환한다(프로필 저장 시에만 별도로 채운다).</summary>
    private bool TryBuildProfileFromUi(out ResizeImageProfile profile, out string error)
    {
        error = string.Empty;
        profile = new ResizeImageProfile
        {
            UsePercent = PercentModeRadio.IsChecked == true,
            FitMode = FitBoxCheck.IsChecked == true ? ResizeFitMode.FitBox : ResizeFitMode.KeepAspect,
            SaveMode = BackupFolderRadio.IsChecked == true ? ResizeSaveMode.BackupSubfolder
                     : OtherFolderRadio.IsChecked == true ? ResizeSaveMode.OtherFolder
                     : ResizeSaveMode.SameFolder,
            OtherFolderPath = (OtherFolderTextBox.Text ?? string.Empty).Trim(),
            AffixPosition = SuffixRadio.IsChecked == true ? ResizeAffixPosition.Suffix : ResizeAffixPosition.Prefix,
            AffixText = AffixTextBox.Text ?? string.Empty
        };

        var width = ParseOrZero(WidthTextBox.Text);
        var height = profile.UsePercent ? width : ParseOrZero(HeightTextBox.Text);
        profile.WidthValue = width;
        profile.HeightValue = height;

        if (profile.UsePercent)
        {
            if (width <= 0)
            {
                error = "퍼센트 값을 입력하세요.";
                return false;
            }
        }
        else if (profile.FitMode == ResizeFitMode.FitBox)
        {
            if (width <= 0 || height <= 0)
            {
                error = "맞추기 모드에서는 너비와 높이를 모두 입력해야 합니다.";
                return false;
            }
        }
        else if (width <= 0 && height <= 0)
        {
            error = "너비 또는 높이 중 하나를 입력하세요.";
            return false;
        }

        if (profile.SaveMode == ResizeSaveMode.OtherFolder && string.IsNullOrWhiteSpace(profile.OtherFolderPath))
        {
            error = "저장할 다른 폴더를 지정하세요.";
            return false;
        }

        return true;
    }

    private static double ParseOrZero(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private async void ResizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildProfileFromUi(out var profile, out var error))
        {
            MessageBox.Show(error, "이미지 리사이즈", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (profile.SaveMode == ResizeSaveMode.SameFolder && string.IsNullOrEmpty(profile.AffixText))
        {
            var confirm = MessageBox.Show(
                "파일명에 붙일 문자가 없으면 원본 파일을 덮어씁니다. 계속할까요?",
                "이미지 리사이즈", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;
        }

        string outputFolder;
        try
        {
            outputFolder = ResolveOutputFolder(profile);
            Directory.CreateDirectory(outputFolder);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"대상 폴더를 준비하지 못했습니다: {ex.Message}", "이미지 리사이즈", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var jobs = new List<(string Source, string Dest)>();
        foreach (var sourcePath in _imagePaths)
        {
            var outputName = BuildOutputFileName(Path.GetFileName(sourcePath), profile.AffixPosition == ResizeAffixPosition.Prefix, profile.AffixText);
            var destPath = GetUniqueDestinationPath(outputFolder, outputName, sourcePath);
            jobs.Add((sourcePath, destPath));
        }

        ResizeButton.IsEnabled = false;
        CancelButton.IsEnabled = false;

        var progressWindow = new FileOperationProgressWindow("이미지 리사이즈 중...", jobs.Count) { Owner = this };
        var cts = new CancellationTokenSource();
        progressWindow.CancelRequested += (_, _) => cts.Cancel();
        var progress = new Progress<FileOperationProgressInfo>(progressWindow.UpdateProgress);

        var resizeTask = Task.Run(() => RunResizeJobs(jobs, profile, progress, cts.Token), cts.Token);

        var firstCompleted = await Task.WhenAny(resizeTask, Task.Delay(TimeSpan.FromMilliseconds(400)));
        var windowShown = firstCompleted != resizeTask;
        if (windowShown)
        {
            progressWindow.Show();
        }

        var (successCount, errorCount, canceled) = await resizeTask;

        if (windowShown)
        {
            progressWindow.Close();
        }

        ResizeButton.IsEnabled = true;
        CancelButton.IsEnabled = true;

        if (errorCount > 0)
        {
            MessageBox.Show($"{errorCount}개 파일 리사이즈에 실패했습니다.", "이미지 리사이즈", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        if (canceled)
        {
            ShowOwnerToast($"{successCount}개 처리 후 취소됨");
            return;
        }

        ShowOwnerToast($"{successCount}개 파일 리사이즈 완료");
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

    private string ResolveOutputFolder(ResizeImageProfile profile)
    {
        var sourceFolder = Path.GetDirectoryName(_imagePaths[0]) ?? string.Empty;
        return profile.SaveMode switch
        {
            ResizeSaveMode.BackupSubfolder => Path.Combine(sourceFolder, BackupSubfolderName),
            ResizeSaveMode.OtherFolder => profile.OtherFolderPath,
            _ => sourceFolder
        };
    }

    /// <summary>탐색기의 "이름 (2).ext" 충돌 회피 규칙과 동일하게 targetDir 안에서 겹치지 않는 경로를
    /// 만든다. 단, "같은 폴더 + 접두/접미 없음"처럼 결과 경로가 원본과 완전히 같아지는 경우는 의도된
    /// 덮어쓰기이므로(ResizeButton_Click에서 이미 사용자 확인을 받았다) 그대로 반환한다.</summary>
    private static string GetUniqueDestinationPath(string targetDir, string fileName, string sourcePath)
    {
        var destPath = Path.Combine(targetDir, fileName);
        if (string.Equals(destPath, sourcePath, StringComparison.OrdinalIgnoreCase))
        {
            return destPath;
        }

        if (!File.Exists(destPath) && !Directory.Exists(destPath)) return destPath;

        var nameOnly = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (int counter = 2; ; counter++)
        {
            var candidate = Path.Combine(targetDir, $"{nameOnly} ({counter}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    /// <summary>계획된 리사이즈 작업들을 순서대로 실행한다. 백그라운드 스레드에서 호출된다.</summary>
    private static (int SuccessCount, int ErrorCount, bool Canceled) RunResizeJobs(
        List<(string Source, string Dest)> jobs,
        ResizeImageProfile profile,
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
                if (profile.UsePercent)
                {
                    ok = ImageMagickHelper.ResizeAndSave(source, dest, new Percentage(profile.WidthValue));
                }
                else
                {
                    var (width, height) = ComputePixelTarget(profile);
                    ok = ImageMagickHelper.ResizeAndSave(source, dest, width, height);
                }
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

    /// <summary>KeepAspect 모드에서 너비/높이가 모두 입력된 경우 너비를 우선한다(문서화된 동작).</summary>
    private static (uint Width, uint Height) ComputePixelTarget(ResizeImageProfile profile)
    {
        if (profile.FitMode == ResizeFitMode.FitBox)
        {
            return ((uint)Math.Max(0, profile.WidthValue), (uint)Math.Max(0, profile.HeightValue));
        }

        if (profile.WidthValue > 0)
        {
            return ((uint)profile.WidthValue, 0);
        }

        return (0, (uint)Math.Max(0, profile.HeightValue));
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

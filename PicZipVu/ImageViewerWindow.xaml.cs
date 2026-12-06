using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace PicZipVu;

/// <summary>이미지 파일 뷰어 창입니다. 폴더 내 이미지 탐색, 확대/축소, 전체화면, 파일 삭제/이름변경을 지원합니다.</summary>
public partial class ImageViewerWindow : Window
{
    private string? _zipPath; // If null, we are in folder mode.
    private IReadOnlyList<string> _orderedFiles;
    private int _currentIndex;
    private string _filePath;
    private readonly ScaleTransform _scale = new(1.0, 1.0);
    private double _zoom = 1.0;
    private ViewerFitMode _fitMode = ViewerFitMode.Fit;
    private TwoPageMode _twoPageMode = TwoPageMode.SinglePage;
    private bool _isPanning;
    private Point _panStartPoint;
    private double _panStartH;
    private double _panStartV;
    private int _loadVersion;
    private string _currentDirectoryPath;
    private bool _isFullScreen;
    private bool _isToolBarVisible = false;
private Rect _savedWindowRect;
    private WindowState _savedWindowState;
    private DispatcherTimer? _gifTimer;
    private DispatcherTimer? _slideshowTimer;
    private bool _isSlideshowActive;
    private int _rotationAngle; // 누적 회전 각도 (0, 90, 180, 270) — Ctrl+S로 저장
    // PreloadNearbyAsync가 여러 개의 Task.Run을 병렬로(Task.WhenAll) 돌리며 이 캐시에 동시에 쓴다.
    // 일반 Dictionary는 스레드 안전하지 않아 동시 쓰기 시 내부 구조가 깨질 수 있고, 이는 버킷 재해시
    // 도중 무한루프에 빠지는 형태로 나타날 수 있다 — 이미지가 많은 폴더에서 빠르게 넘기다 보면
    // Del 키를 비롯한 UI 스레드 조작이 몇 초~십수 초간 먹통이 되던 증상의 유력한 원인이었다.
    private readonly ConcurrentDictionary<string, ImageSource> _imageCache = new();
    private System.IO.Compression.ZipArchive? _activeZipArchive;
    private SharpCompress.Archives.Rar.IRarArchive? _activeRarArchive;
    private readonly object _zipLock = new();
    private int _targetIndex;
    private bool _isNavigating;

    private enum LoadResult { Success, Failed, Cancelled }

    public bool IsInZip => _zipPath != null;
    public string? ZipPath => _zipPath;

    /// <summary>메타데이터 오버레이 표시 모드입니다.</summary>
    private enum OverlayMode { None, Wd14, PngText, Exif }
    private OverlayMode _currentOverlayMode = OverlayMode.None;

    /// <summary>단일 파일로 이미지 뷰어를 초기화합니다.</summary>
    /// <param name="filePath">열 이미지 파일 경로입니다.</param>
    public ImageViewerWindow(string filePath)
        : this(new[] { filePath }, 0)
    {
    }

    /// <summary>정렬된 파일 목록과 시작 인덱스로 이미지 뷰어를 초기화합니다.</summary>
    /// <param name="orderedFiles">정렬된 파일 경로 목록입니다.</param>
    /// <param name="startIndex">시작할 인덱스입니다.</param>
    public ImageViewerWindow(IReadOnlyList<string> orderedFiles, int startIndex)
    {
        _zipPath = null;
        _orderedFiles = orderedFiles ?? Array.Empty<string>();
        if (_orderedFiles.Count == 0)
        {
            _orderedFiles = new[] { string.Empty };
        }

        _currentIndex = Math.Clamp(startIndex, 0, _orderedFiles.Count - 1);
        _targetIndex = _currentIndex;
        _filePath = _orderedFiles[_currentIndex];
        _currentDirectoryPath = _orderedFiles.Count > 0 && !string.IsNullOrWhiteSpace(_orderedFiles[0])
            ? (Path.GetDirectoryName(_orderedFiles[0]) ?? string.Empty)
            : string.Empty;
        InitializeComponent();
        FileListButton.Visibility = Visibility.Collapsed;
        ApplyToolBarChromeVisibility();

        ImageDisplayGrid.LayoutTransform = _scale;
        Loaded += async (_, _) =>
        {
            await LoadAsync(_filePath);
            SetFitMode(ViewerFitMode.Fit);
        };

        SizeChanged += (_, _) =>
        {
            UpdateZoomText();
            ReapplyFitModeIfNeeded();
        };

        Closed += (_, _) => CloseActiveArchives();
    }

    /// <summary>ZIP 파일 경로, 정렬된 엔트리 목록, 시작 인덱스로 초기화합니다.</summary>
    public ImageViewerWindow(string zipPath, IReadOnlyList<string> orderedEntries, int startIndex)
    {
        _zipPath = zipPath;
        _orderedFiles = orderedEntries ?? Array.Empty<string>();
        if (_orderedFiles.Count == 0)
        {
            _orderedFiles = new[] { string.Empty };
        }

        _currentIndex = Math.Clamp(startIndex, 0, _orderedFiles.Count - 1);
        _targetIndex = _currentIndex;
        _filePath = _orderedFiles[_currentIndex];
        _currentDirectoryPath = Path.GetDirectoryName(_zipPath) ?? string.Empty;
        InitializeComponent();
        FileListButton.Visibility = Visibility.Visible;
        ApplyToolBarChromeVisibility();

        ImageDisplayGrid.LayoutTransform = _scale;
        Loaded += async (_, _) =>
        {
            await LoadAsync(_filePath);
            SetFitMode(ViewerFitMode.Fit);
        };

        SizeChanged += (_, _) =>
        {
            UpdateZoomText();
            ReapplyFitModeIfNeeded();
        };

        Closed += (_, _) => CloseActiveArchives();
    }

    // Closed 시점에는 Owner가 이미 비워져 있어, 닫히기 직전(Closing)에 메인 창을 잡아 둔다.
    private MainWindow? _ownerAtClose;

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        _ownerAtClose = Owner as MainWindow;
    }

    /// <summary>뷰어가 어떤 경로로 닫히든(Esc, Shift+Del 후 더 볼 파일 없음 등) 메인 창의 포커스를
    /// 항상 파일 목록(fileListView)으로 돌려준다. WPF의 기본 포커스 복원은 닫히기 전 메인 창의
    /// 마지막 포커스 요소를 되살리는데, Ctrl+[/]나 ]로 다른 폴더를 보면 뷰어가 열려 있는 동안 메인
    /// 창의 파일 목록이 다른 폴더 내용으로 다시 만들어져 그 요소가 사라지므로 포커스가 엉뚱한 곳
    /// (폴더 트리 등)에 남는다.</summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _ownerAtClose?.FocusFileListAfterViewerClosed();
    }

    private ZipArchive? GetOrOpenZipArchive(string zipPath)
    {
        lock (_zipLock)
        {
            if (_activeZipArchive != null && string.Equals(_zipPath, zipPath, StringComparison.OrdinalIgnoreCase))
            {
                return _activeZipArchive;
            }

            CloseActiveArchives();
            try
            {
                if (File.Exists(zipPath))
                {
                    _activeZipArchive = System.IO.Compression.ZipFile.OpenRead(zipPath);
                    return _activeZipArchive;
                }
            }
            catch { }
            return null;
        }
    }

    /// <summary>RAR 아카이브를 열어 재사용한다. WI-03: RAR도 ZIP과 동일하게 아카이브 핸들을 세션 동안 유지해
    /// 엔트리를 볼 때마다 아카이브 전체를 다시 여는 것을 피한다.</summary>
    private SharpCompress.Archives.Rar.IRarArchive? GetOrOpenRarArchive(string rarPath)
    {
        lock (_zipLock)
        {
            if (_activeRarArchive != null && string.Equals(_zipPath, rarPath, StringComparison.OrdinalIgnoreCase))
            {
                return _activeRarArchive;
            }

            CloseActiveArchives();
            try
            {
                if (File.Exists(rarPath))
                {
                    _activeRarArchive = SharpCompress.Archives.Rar.RarArchive.OpenArchive(rarPath);
                    return _activeRarArchive;
                }
            }
            catch { }
            return null;
        }
    }

    private void CloseActiveArchives()
    {
        lock (_zipLock)
        {
            if (_activeZipArchive != null)
            {
                try { _activeZipArchive.Dispose(); } catch { }
                _activeZipArchive = null;
            }
            if (_activeRarArchive != null)
            {
                try { _activeRarArchive.Dispose(); } catch { }
                _activeRarArchive = null;
            }
        }
    }

    /// <summary>]/[로 이동한 대상(압축파일 또는 폴더)에 이미지가 없을 때 호출한다. 이미지 영역을 비우고
    /// "이미지가 없습니다" 오버레이만 보여주되, "현재 컨테이너"는 이 빈 대상으로 옮겨 둔다. 그래야 다음
    /// ]/[ 입력이 이 빈 대상을 기준으로 그 다음/이전 컨테이너를 계산해 계속 진행할 수 있다.
    /// (예전엔 Toast만 띄우고 현재 컨테이너를 그대로 둬서, 매번 같은 빈 대상을 다시 계산하며 제자리에
    /// 걸렸다.) 이미지 목록은 비어 있지만 PageUp/PageDown 등 다른 이동 함수는 모두 빈 목록 가드가
    /// 있어 안전하다.</summary>
    /// <param name="containerPath">빈 압축파일 경로 또는 빈 폴더 경로입니다.</param>
    /// <param name="isArchive">압축파일이면 true, 폴더면 false입니다.</param>
    /// <param name="message">오버레이 문구입니다. null이면 압축파일/폴더에 맞는 기본 문구를 씁니다.</param>
    public void ShowEmptyContainer(string containerPath, bool isArchive, string? message = null)
    {
        // 진행 중이던 로드가 뒤늦게 이미지를 그려 빈 상태를 덮어쓰지 못하도록 버전을 올려 취소한다.
        _loadVersion++;
        _gifTimer?.Stop();
        _gifTimer = null;
        CloseActiveArchives();

        _zipPath = isArchive ? containerPath : null;
        _currentDirectoryPath = isArchive ? (Path.GetDirectoryName(containerPath) ?? string.Empty) : containerPath;
        _orderedFiles = Array.Empty<string>();
        _currentIndex = 0;
        _targetIndex = 0;
        _isNavigating = false;
        _filePath = string.Empty;
        _rotationAngle = 0;
        _imageCache.Clear();
        FileListButton.Visibility = isArchive ? Visibility.Visible : Visibility.Collapsed;

        MainImage.Source = null;
        LeftImage.Source = null;
        RightImage.Source = null;
        LoadingOverlay.Visibility = Visibility.Collapsed;

        EmptyContainerText.Text = message ?? (isArchive ? "압축파일에 이미지가 없습니다" : "폴더에 이미지가 없습니다");
        EmptyContainerOverlay.Visibility = Visibility.Visible;

        var name = Path.GetFileName(containerPath.TrimEnd(Path.DirectorySeparatorChar));
        Title = $"{name} (이미지 없음)";
        StatusIndex.Text = "0 / 0";
        StatusFileName.Text = name;
        StatusResolution.Text = "—";
        UpdateFileInfoOverlay();
        UpdateZoomText();

        // 압축파일이면 메인 창 파일 목록도 이 압축파일을 가리키게 한다(폴더는 목록에 대응 항목이 없다).
        if (isArchive)
        {
            SyncFileListToCurrentFile();
        }
    }

    private void HideEmptyContainerOverlay()
    {
        EmptyContainerOverlay.Visibility = Visibility.Collapsed;
    }

    public async void UpdateSession(string folderPath, IReadOnlyList<string> files, int startIndex)
    {
        HideEmptyContainerOverlay();
        CloseActiveArchives();
        _zipPath = null;
        _currentDirectoryPath = folderPath;
        _orderedFiles = files;
        _currentIndex = Math.Clamp(startIndex, 0, _orderedFiles.Count - 1);
        _targetIndex = _currentIndex;
        _isNavigating = false;
        _filePath = _orderedFiles[_currentIndex];
        _rotationAngle = 0;
        _imageCache.Clear();
        FileListButton.Visibility = Visibility.Collapsed;
        // SetFitMode는 새 이미지의 실제 크기를 기준으로 줌을 계산하므로, 로드가 끝나기 전에
        // 부르면 직전 컨테이너의 이미지 크기로 계산돼 줌이 어긋난다(await 없이 fire-and-forget할
        // 때 재현됨 — 첫 컨테이너는 생성자의 awaited LoadAsync 뒤에 SetFitMode를 불러 문제없었다).
        await LoadAsync(_filePath);
        SetFitMode(_fitMode);
    }

    public async void UpdateZipSession(string zipPath, IReadOnlyList<string> entries, int startIndex)
    {
        HideEmptyContainerOverlay();
        CloseActiveArchives();
        _zipPath = zipPath;
        _currentDirectoryPath = Path.GetDirectoryName(zipPath) ?? string.Empty;
        _orderedFiles = entries;
        _currentIndex = Math.Clamp(startIndex, 0, _orderedFiles.Count - 1);
        _targetIndex = _currentIndex;
        _isNavigating = false;
        _filePath = _orderedFiles[_currentIndex];
        _rotationAngle = 0;
        _imageCache.Clear();
        FileListButton.Visibility = Visibility.Visible;
        await LoadAsync(_filePath);
        SetFitMode(_fitMode);
    }

    private async Task<LoadResult> LoadAsync(string filePathOrEntry)
    {
        var localVersion = ++_loadVersion;

        // 새 대상이 캐시에 있어 바로 표시되는 경로(Fast Path)도 예외 없이 이전 GIF/WebP 타이머를
        // 멈춰야 한다. 예전엔 이 정지 호출이 아래 캐시 분기 다음에 있어서, 캐시 적중 시 건너뛰고
        // 넘어가 재생 중이던 애니메이션 타이머가 계속 살아남았다 — 화면은 이미 다음(정지) 이미지로
        // 바뀌었는데 타이머 Tick이 MainImage.Source를 계속 이전 GIF 프레임으로 덮어써서, 다음 파일로
        // 넘겨도 화면이 안 바뀌는 것처럼 보이던 원인이었다.
        _gifTimer?.Stop();
        _gifTimer = null;

        // Check cache first
        if (_imageCache.TryGetValue(filePathOrEntry, out var cachedImage))
        {
            if (localVersion != _loadVersion) return LoadResult.Cancelled;
            ApplyLoadedImage(cachedImage, localVersion, filePathOrEntry);
            _ = PreloadNearbyAsync(_currentIndex);
            return LoadResult.Success;
        }

        LoadingOverlay.Visibility = Visibility.Visible;

        try
        {
            _filePath = filePathOrEntry;
            ImageSource? image = null;

            var ext = Path.GetExtension(filePathOrEntry)?.ToLowerInvariant();
            bool isAnimated = ext == ".gif" || ext == ".webp";

            try
            {
                if (IsInZip)
                {
                    if (isAnimated)
                    {
                        image = await LoadAnimatedFromZipAsync(_zipPath!, filePathOrEntry);
                    }
                    else
                    {
                        image = await Task.Run(() =>
                        {
                            if (ImageFileHelper.IsZipFile(_zipPath!))
                            {
                                lock (_zipLock)
                                {
                                    var archive = GetOrOpenZipArchive(_zipPath!);
                                    if (archive != null)
                                    {
                                        return ZipImageHelper.LoadImageSourceFromZipArchive(archive, filePathOrEntry);
                                    }
                                }
                            }
                            else if (ImageFileHelper.IsRarFile(_zipPath!))
                            {
                                lock (_zipLock)
                                {
                                    var rarArchive = GetOrOpenRarArchive(_zipPath!);
                                    if (rarArchive != null)
                                    {
                                        return ArchiveImageHelper.LoadImageFromOpenRarArchive(rarArchive, filePathOrEntry);
                                    }
                                }
                            }
                            return ArchiveImageHelper.LoadImageFromArchive(_zipPath!, filePathOrEntry);
                        });
                    }
                }
                else
                {
                    if (isAnimated)
                    {
                        image = await LoadAnimatedImageAsync(filePathOrEntry);
                    }
                    else
                    {
                        image = await Task.Run(() => LoadFullImage(filePathOrEntry));
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load image '{filePathOrEntry}': {ex.Message}");
                image = null;
            }

            if (localVersion != _loadVersion)
            {
                return LoadResult.Cancelled;
            }

            if (image == null)
            {
                var fileName = IsInZip ? ArchiveImageHelper.GetEntryFileName(filePathOrEntry) : Path.GetFileName(filePathOrEntry);
                ToastPopup.Show(this, $"이미지를 로드할 수 없습니다: {fileName}");

                MainImage.Source = null;
                if (IsInZip)
                {
                    Title = $"{fileName} - ({_currentIndex + 1}/{_orderedFiles.Count}) (로드 오류)";
                }
                else
                {
                    Title = $"{fileName} (로드 오류)";
                }
                StatusFileName.Text = fileName;
                StatusIndex.Text = $"{_currentIndex + 1} / {_orderedFiles.Count}";
                StatusResolution.Text = "오류";
                UpdateFileInfoOverlay();
                return LoadResult.Failed;
            }

            // Cache the loaded image
            if (_gifTimer == null)
            {
                _imageCache[filePathOrEntry] = image;
            }

            ApplyLoadedImage(image, localVersion, filePathOrEntry);

            // Preload nearby images
            _ = PreloadNearbyAsync(_currentIndex);
            return LoadResult.Success;
        }
        finally
        {
            if (localVersion == _loadVersion)
            {
                LoadingOverlay.Visibility = Visibility.Collapsed;
                UpdateZoomText();

                // Ensure focus stays on the window after loading
                this.Focus();
            }
        }
    }

    private void ApplyLoadedImage(ImageSource image, int localVersion, string filePathOrEntry)
    {
        if (localVersion != _loadVersion) return;

        // 캐시 적중 경로(LoadAsync의 캐시 분기, NavigateStepAsync의 Fast Path)는 이 함수만 거치고
        // LoadAsync 본문의 `_filePath = filePathOrEntry` 대입을 지나가지 않는다. 그래서 여기서도
        // 갱신하지 않으면 Next/Prev로 캐시된 이미지를 넘길 때마다 _filePath가 예전 값에 멈춰
        // 있었다 — 삭제/이름변경/회전이 화면과 다른 파일을 대상으로 하고, fileListView 동기화도
        // 같은 파일만 반복 선택하는 두 가지 버그의 공통 원인이었다.
        _filePath = filePathOrEntry;

        // A stale in-flight load may have shown this and never reached its own
        // Collapse (its `finally` is version-gated). Any image we're about to
        // display means nothing is loading anymore, so force it closed here.
        LoadingOverlay.Visibility = Visibility.Collapsed;

        ApplyTwoPageModeIfNeeded(image, filePathOrEntry);
        _rotationAngle = 0;
        
        var name = IsInZip ? ArchiveImageHelper.GetEntryFileName(filePathOrEntry) : Path.GetFileName(filePathOrEntry);
        if (IsInZip)
        {
            Title = $"{name} - ({_currentIndex + 1}/{_orderedFiles.Count}) ({FormatImageDimensions(image)})";
        }
        else
        {
            Title = $"{name} ({FormatImageDimensions(image)})";
        }

        if (!IsInZip && _currentOverlayMode != OverlayMode.None)
        {
            LoadInfoText();
        }

        UpdateStatusBar();
    }

    private void TwoPageMode_Click(object sender, RoutedEventArgs e)
    {
        var nextMode = _twoPageMode switch
        {
            TwoPageMode.SinglePage => TwoPageMode.Ltr,
            TwoPageMode.Ltr => TwoPageMode.Rtl,
            _ => TwoPageMode.SinglePage
        };
        SetTwoPageMode(nextMode);
    }

    private void SetTwoPageMode(TwoPageMode mode)
    {
        _twoPageMode = mode;
        TwoPageButton.Content = mode switch
        {
            TwoPageMode.Ltr => "2-Page LTR",
            TwoPageMode.Rtl => "2-Page RTL",
            _ => "1-Page"
        };

        if (_orderedFiles != null && _orderedFiles.Count > 0 && _currentIndex >= 0 && _currentIndex < _orderedFiles.Count)
        {
            _ = LoadAsync(_orderedFiles[_currentIndex]);
        }
    }

    private async void ApplyTwoPageModeIfNeeded(ImageSource firstImage, string filePathOrEntry)
    {
        if (_twoPageMode == TwoPageMode.SinglePage)
        {
            MainImage.Visibility = Visibility.Visible;
            TwoPagePanel.Visibility = Visibility.Collapsed;
            MainImage.Source = firstImage;
            return;
        }

        MainImage.Visibility = Visibility.Collapsed;
        TwoPagePanel.Visibility = Visibility.Visible;

        // 아래 await 도중 더 최신 탐색이 먼저 끝나 화면을 갱신할 수 있다(예: End 직후 연달아
        // Home). 그 경우 이 결과는 낡은 것이므로, 완료 시 인덱스가 그대로인지 다시 확인한다.
        int expectedIndex = _currentIndex;
        string? secondPath = (_currentIndex + 1 < _orderedFiles.Count) ? _orderedFiles[_currentIndex + 1] : null;
        ImageSource? secondImage = null;

        if (secondPath != null)
        {
            if (!_imageCache.TryGetValue(secondPath, out secondImage))
            {
                secondImage = await Task.Run(() =>
                {
                    if (IsInZip)
                        return ArchiveImageHelper.LoadImageFromArchive(_zipPath!, secondPath);
                    else
                        return ImageMagickHelper.LoadImageSource(secondPath);
                });

                if (_currentIndex != expectedIndex || _twoPageMode == TwoPageMode.SinglePage)
                {
                    // 낡은 결과 — 그사이 다른 인덱스로 이동했거나 1페이지 모드로 전환됨.
                    // 화면에 반영하지 않는다(이미 더 최신 상태가 표시돼 있다).
                    return;
                }

                if (secondImage != null && _gifTimer == null)
                {
                    _imageCache[secondPath] = secondImage;
                }
            }
        }

        double targetH = 1000.0;
        double r1 = GetAspectRatio(firstImage);

        if (secondImage == null)
        {
            RightImage.Visibility = Visibility.Collapsed;
            RightImage.Source = null;

            LeftImage.Visibility = Visibility.Visible;
            LeftImage.Source = firstImage;
            LeftImage.Height = targetH;
            LeftImage.Width = targetH * r1;
            LeftImage.Stretch = Stretch.Fill;
        }
        else
        {
            double r2 = GetAspectRatio(secondImage);

            LeftImage.Visibility = Visibility.Visible;
            RightImage.Visibility = Visibility.Visible;

            if (_twoPageMode == TwoPageMode.Ltr)
            {
                LeftImage.Source = firstImage;
                LeftImage.Height = targetH;
                LeftImage.Width = targetH * r1;
                LeftImage.Stretch = Stretch.Fill;

                RightImage.Source = secondImage;
                RightImage.Height = targetH;
                RightImage.Width = targetH * r2;
                RightImage.Stretch = Stretch.Fill;
            }
            else // RTL
            {
                LeftImage.Source = secondImage;
                LeftImage.Height = targetH;
                LeftImage.Width = targetH * r2;
                LeftImage.Stretch = Stretch.Fill;

                RightImage.Source = firstImage;
                RightImage.Height = targetH;
                RightImage.Width = targetH * r1;
                RightImage.Stretch = Stretch.Fill;
            }
        }

        ReapplyFitModeIfNeeded();
    }

    private static double GetAspectRatio(ImageSource image)
    {
        if (image is BitmapSource bmp && bmp.PixelHeight > 0)
        {
            return (double)bmp.PixelWidth / bmp.PixelHeight;
        }
        if (image != null && image.Height > 0)
        {
            return image.Width / image.Height;
        }
        return 1.0;
    }

    private static ImageSource? LoadFullImage(string path)
    {
        return ImageMagickHelper.LoadImageSource(path);
    }

    /// <summary>애니메이션 이미지(GIF, WebP)를 Magick.NET을 사용하여 로드하고 프레임별로 애니메이션을 실행합니다.</summary>
    private Task<ImageSource?> LoadAnimatedImageAsync(string path)
    {
        if (!File.Exists(path)) return Task.FromResult<ImageSource?>(null);

        var tcs = new TaskCompletionSource<ImageSource?>();
        
        // We do the heavy loading on a background thread
        Task.Run(() =>
        {
            try
            {
                var framesWithDelay = ImageMagickHelper.LoadAnimationFrames(path);

                if (framesWithDelay == null)
                {
                    // 프레임 디코딩 자체가 실패한 경우에만 단일 이미지 로드로 재시도한다.
                    tcs.SetResult(ImageMagickHelper.LoadImageSource(path));
                    return;
                }

                if (framesWithDelay.Count <= 1)
                {
                    // 애니메이션이 아닌 경우(정지 GIF/WebP) — 이미 디코딩된 첫 프레임을 그대로
                    // 쓴다. 예전에는 여기서 LoadImageSource를 다시 호출해 같은 파일을 두 번
                    // 디코딩했는데, 이게 정지 GIF/WebP가 훨씬 큰 JPEG보다 느리게 로드되는
                    // 원인이었다.
                    tcs.SetResult(framesWithDelay.Count == 1 ? framesWithDelay[0].frame : null);
                    return;
                }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var frames = framesWithDelay.Select(f => f.frame).ToList();
                    var delays = framesWithDelay.Select(f => f.delayMs).ToList();
                    var frameIndex = 0;

                    var timer = new DispatcherTimer();
                    timer.Tick += (s, e) =>
                    {
                        timer.Stop();
                        frameIndex = (frameIndex + 1) % frames.Count;
                        MainImage.Source = frames[frameIndex];
                        timer.Interval = TimeSpan.FromMilliseconds(delays[frameIndex]);
                        timer.Start();
                    };
                    timer.Interval = TimeSpan.FromMilliseconds(delays[0]);
                    timer.Start();

                    _gifTimer?.Stop();
                    _gifTimer = timer;

                    tcs.SetResult(frames[0]);
                }));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Animation load error: {ex.Message}");
                tcs.SetResult(null);
            }
        });

        return tcs.Task;
    }

    private void SetZoom(double zoom, bool markManual = true)
    {
        zoom = Math.Clamp(zoom, 0.05, 32.0);
        _zoom = zoom;
        _scale.ScaleX = zoom;
        _scale.ScaleY = zoom;
        if (markManual)
        {
            _fitMode = ViewerFitMode.Manual;
        }
        UpdateZoomText();
    }

    private void UpdateZoomText()
    {
        ZoomLabel.Text = $"{_zoom * 100:0}%";
    }

    private bool GetDisplayBounds(out double width, out double height)
    {
        width = 0;
        height = 0;

        if (_twoPageMode == TwoPageMode.SinglePage)
        {
            if (MainImage.Source is BitmapSource src)
            {
                width = src.Width;
                height = src.Height;
                return true;
            }
            return false;
        }

        double w1 = 0, h1 = 0, w2 = 0, h2 = 0;
        if (LeftImage.Visibility == Visibility.Visible && LeftImage.Source is BitmapSource)
        {
            w1 = LeftImage.Width;
            h1 = LeftImage.Height;
        }
        if (RightImage.Visibility == Visibility.Visible && RightImage.Source is BitmapSource)
        {
            w2 = RightImage.Width;
            h2 = RightImage.Height;
        }

        if (w1 <= 0 && w2 <= 0) return false;

        width = w1 + (w2 > 0 ? w2 + 4 : 0);
        height = Math.Max(h1, h2);
        return true;
    }

    private void FitToWindow()
    {
        if (!GetDisplayBounds(out double contentW, out double contentH) || contentW <= 0 || contentH <= 0)
        {
            return;
        }

        Scroller.UpdateLayout();

        // ScrollViewer viewport size can be 0 before layout; handle gracefully.
        var viewportW = Math.Max(0, Scroller.ViewportWidth);
        var viewportH = Math.Max(0, Scroller.ViewportHeight);
        if (viewportW <= 1 || viewportH <= 1)
        {
            Dispatcher.BeginInvoke(new Action(FitToWindow));
            return;
        }

        var zoomX = viewportW / contentW;
        var zoomY = viewportH / contentH;
        var fitZoom = Math.Min(zoomX, zoomY);

        if (double.IsNaN(fitZoom) || double.IsInfinity(fitZoom) || fitZoom <= 0)
        {
            return;
        }

        SetZoom(fitZoom, markManual: false);
        Scroller.ScrollToHorizontalOffset(0);
        Scroller.ScrollToVerticalOffset(0);
    }

    private void FitWidth()
    {
        if (!GetDisplayBounds(out double contentW, out _) || contentW <= 0)
        {
            return;
        }

        Scroller.UpdateLayout();

        var viewportW = Math.Max(0, Scroller.ViewportWidth);
        if (viewportW <= 1)
        {
            Dispatcher.BeginInvoke(new Action(FitWidth));
            return;
        }

        var zoom = viewportW / contentW;
        if (double.IsNaN(zoom) || double.IsInfinity(zoom) || zoom <= 0)
        {
            return;
        }

        SetZoom(zoom, markManual: false);
        Scroller.ScrollToHorizontalOffset(0);
    }

    private void FitHeight()
    {
        if (!GetDisplayBounds(out _, out double contentH) || contentH <= 0)
        {
            return;
        }

        Scroller.UpdateLayout();

        var viewportH = Math.Max(0, Scroller.ViewportHeight);
        if (viewportH <= 1)
        {
            Dispatcher.BeginInvoke(new Action(FitHeight));
            return;
        }

        var zoom = viewportH / contentH;
        if (double.IsNaN(zoom) || double.IsInfinity(zoom) || zoom <= 0)
        {
            return;
        }

        SetZoom(zoom, markManual: false);
        Scroller.ScrollToVerticalOffset(0);
    }

    private double GetActualDpiZoom()
    {
        var imgSource = (_twoPageMode == TwoPageMode.SinglePage ? MainImage.Source : (LeftImage.Source ?? RightImage.Source));
        if (imgSource is BitmapSource src && src.DpiX > 0)
        {
            return src.DpiX / 96.0;
        }
        return 1.0;
    }

    private void SetFitMode(ViewerFitMode mode)
    {
        _fitMode = mode;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            switch (_fitMode)
            {
                case ViewerFitMode.Fit:
                    FitToWindow();
                    break;
                case ViewerFitMode.FitWidth:
                    FitWidth();
                    break;
                case ViewerFitMode.FitHeight:
                    FitHeight();
                    break;
                case ViewerFitMode.Actual:
                    var actualZoom = GetActualDpiZoom();
                    SetZoom(actualZoom, markManual: false);
                    break;
                default:
                    break;
            }
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void ReapplyFitModeIfNeeded()
    {
        if (_fitMode is ViewerFitMode.Fit or ViewerFitMode.FitWidth or ViewerFitMode.FitHeight)
        {
            SetFitMode(_fitMode);
        }
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom * 1.15);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom / 1.15);
    private void Fit_Click(object sender, RoutedEventArgs e)
    {
        SetTwoPageMode(TwoPageMode.SinglePage);
        SetFitMode(ViewerFitMode.Fit);
    }

    private void Actual_Click(object sender, RoutedEventArgs e)
    {
        SetTwoPageMode(TwoPageMode.SinglePage);
        SetFitMode(ViewerFitMode.Actual);
    }

    private void Scroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var km = KeymapManager.Instance;

        if (km.IsMouseWheelActionTriggered("Viewer.ZoomIn", e))
        {
            var pos = e.GetPosition(MainImage);
            var oldZoom = _zoom;
            var newZoom = _zoom * 1.15;
            SetZoom(newZoom);

            var scaleRatio = _zoom / oldZoom;
            Scroller.ScrollToHorizontalOffset((Scroller.HorizontalOffset + pos.X) * scaleRatio - pos.X);
            Scroller.ScrollToVerticalOffset((Scroller.VerticalOffset + pos.Y) * scaleRatio - pos.Y);

            e.Handled = true;
            return;
        }

        if (km.IsMouseWheelActionTriggered("Viewer.ZoomOut", e))
        {
            var pos = e.GetPosition(MainImage);
            var oldZoom = _zoom;
            var newZoom = _zoom / 1.15;
            SetZoom(newZoom);

            var scaleRatio = _zoom / oldZoom;
            Scroller.ScrollToHorizontalOffset((Scroller.HorizontalOffset + pos.X) * scaleRatio - pos.X);
            Scroller.ScrollToVerticalOffset((Scroller.VerticalOffset + pos.Y) * scaleRatio - pos.Y);

            e.Handled = true;
            return;
        }

        if (km.IsMouseWheelActionTriggered("Viewer.NextImage", e))
        {
            _ = MoveNextAsync();
            e.Handled = true;
            return;
        }

        if (km.IsMouseWheelActionTriggered("Viewer.PrevImage", e))
        {
            _ = MovePrevAsync();
            e.Handled = true;
            return;
        }
    }

    private bool CanPan()
    {
        // Only pan when scrollbars would be meaningful (image larger than viewport in either direction).
        return (Scroller.ExtentWidth - Scroller.ViewportWidth) > 0.5 ||
               (Scroller.ExtentHeight - Scroller.ViewportHeight) > 0.5;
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

    private static bool TryJumpScrollBarToClickPoint(DependencyObject? originalSource, MouseButtonEventArgs e)
    {
        // Only handle clicks on the scroll track (not the thumb, not the arrow buttons).
        if (FindAncestor<Thumb>(originalSource) != null)
        {
            return false;
        }

        var track = FindAncestor<Track>(originalSource);
        if (track == null)
        {
            return false;
        }

        var scrollBar = FindAncestor<ScrollBar>(originalSource);
        if (scrollBar == null)
        {
            return false;
        }

        if (track.Thumb == null)
        {
            return false;
        }

        double trackLength = scrollBar.Orientation == Orientation.Horizontal ? track.ActualWidth : track.ActualHeight;
        double thumbLength = scrollBar.Orientation == Orientation.Horizontal ? track.Thumb.ActualWidth : track.Thumb.ActualHeight;
        if (trackLength <= 1 || thumbLength <= 0 || thumbLength >= trackLength)
        {
            return false;
        }

        var p = e.GetPosition(track);
        double clickPos = scrollBar.Orientation == Orientation.Horizontal ? p.X : p.Y;
        double min = scrollBar.Minimum;
        double max = scrollBar.Maximum;
        if (max <= min)
        {
            return false;
        }

        // Put the thumb center around the clicked point.
        double normalized = (clickPos - (thumbLength / 2.0)) / (trackLength - thumbLength);
        normalized = Math.Clamp(normalized, 0.0, 1.0);
        double newValue = min + (max - min) * normalized;
        scrollBar.Value = newValue;
        return true;
    }

    private void Scroller_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Allow scrollbar thumb drag to work normally; implement "jump to point" when clicking the track.
        var originalSource = e.OriginalSource as DependencyObject;
        if (TryJumpScrollBarToClickPoint(originalSource, e))
        {
            e.Handled = true;
            return;
        }

        if (FindAncestor<Thumb>(originalSource) != null)
        {
            return;
        }

        if (!CanPan())
        {
            return;
        }

        _isPanning = true;
        _panStartPoint = e.GetPosition(Scroller);
        _panStartH = Scroller.HorizontalOffset;
        _panStartV = Scroller.VerticalOffset;
        Cursor = Cursors.Hand;
        Scroller.CaptureMouse();
        e.Handled = true;
    }

    private void Scroller_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPanning || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var pos = e.GetPosition(Scroller);
        var dx = pos.X - _panStartPoint.X;
        var dy = pos.Y - _panStartPoint.Y;

        Scroller.ScrollToHorizontalOffset(_panStartH - dx);
        Scroller.ScrollToVerticalOffset(_panStartV - dy);
        e.Handled = true;
    }

    private void Scroller_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPanning)
        {
            return;
        }

        _isPanning = false;
        Scroller.ReleaseMouseCapture();
        Cursor = Cursors.Arrow;
        e.Handled = true;
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        if (PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource hwndSource)
        {
            hwndSource.AddHook(WndProc);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_SYSKEYDOWN = 0x0104;
        if (msg == WM_SYSKEYDOWN)
        {
            // Alt+Enter
            if (wParam == (IntPtr)13) // VK_RETURN
            {
                ToggleFullScreen();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        var km = KeymapManager.Instance;

        if (km.IsKeyActionTriggered("Viewer.Close", e))
        {
            if (_isFullScreen)
            {
                ToggleFullScreen();
                e.Handled = true;
                return;
            }
            Close();
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.FullScreen", e))
        {
            ToggleFullScreen();
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.ToggleChrome", e))
        {
            e.Handled = true;
            ToggleToolBarChrome();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.ShowResolution", e))
        {
            e.Handled = true;
            ShowResolutionToast();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.FileInfoOverlay", e))
        {
            e.Handled = true;
            FileInfoOverlay.Visibility = FileInfoOverlay.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.NextImage", e))
        {
            e.Handled = true;
            _ = MoveNextAsync();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.PrevImage", e))
        {
            e.Handled = true;
            _ = MovePrevAsync();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.FirstImage", e))
        {
            e.Handled = true;
            _ = GoToFirstAsync();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.LastImage", e))
        {
            e.Handled = true;
            _ = GoToLastAsync();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.PrevContainer", e))
        {
            e.Handled = true;
            _ = NavigateToSiblingFolderAsync(-1);
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.NextContainer", e))
        {
            e.Handled = true;
            _ = NavigateToSiblingFolderAsync(+1);
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.PrevSiblingFolder", e))
        {
            e.Handled = true;
            _ = NavigateToSiblingFolderContainerAsync(-1);
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.NextSiblingFolder", e))
        {
            e.Handled = true;
            _ = NavigateToSiblingFolderContainerAsync(+1);
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.Slideshow", e))
        {
            e.Handled = true;
            ToggleSlideshow();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.Rename", e))
        {
            RenameCurrentFile();
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.Delete", e))
        {
            e.Handled = true;
            if (IsInZip)
            {
                return;
            }
            if (_twoPageMode != TwoPageMode.SinglePage)
            {
                ToastPopup.Show(this, "2페이지 보기에서는 삭제할 수 없습니다. 1페이지 보기로 전환 후 삭제하세요.");
                return;
            }
            DeleteCurrentFile();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.DeleteArchive", e))
        {
            e.Handled = true;
            if (IsInZip)
            {
                DeleteCurrentArchiveFile();
            }
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.DeleteZipEntry", e))
        {
            e.Handled = true;
            if (IsInZip)
            {
                DeleteCurrentZipEntry();
            }
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.Wd14Overlay", e))
        {
            ToggleOverlay(OverlayMode.Wd14);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.PngTextOverlay", e))
        {
            ToggleOverlay(OverlayMode.PngText);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.ExifOverlay", e))
        {
            ToggleOverlay(OverlayMode.Exif);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.FitModeFit", e))
        {
            SetTwoPageMode(TwoPageMode.SinglePage);
            SetFitMode(ViewerFitMode.Fit);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.FitModeHeight", e))
        {
            SetTwoPageMode(TwoPageMode.SinglePage);
            SetFitMode(ViewerFitMode.FitHeight);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.FitModeWidth", e))
        {
            SetTwoPageMode(TwoPageMode.SinglePage);
            SetFitMode(ViewerFitMode.FitWidth);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.FitModeActual", e))
        {
            SetTwoPageMode(TwoPageMode.SinglePage);
            SetFitMode(ViewerFitMode.Actual);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.TwoPageLtr", e))
        {
            SetTwoPageMode(TwoPageMode.Ltr);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.TwoPageRtl", e))
        {
            SetTwoPageMode(TwoPageMode.Rtl);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.RotateCCW", e))
        {
            e.Handled = true;
            RotateCurrentImage(-90);
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.RotateCW", e))
        {
            e.Handled = true;
            RotateCurrentImage(90);
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.ZoomIn", e))
        {
            SetZoom(_zoom * 1.15);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.ZoomOut", e))
        {
            SetZoom(_zoom / 1.15);
            e.Handled = true;
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.SaveRotation", e))
        {
            e.Handled = true;
            SaveRotation();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.Refresh", e))
        {
            e.Handled = true;
            _ = RefreshCurrentImageAsync();
            return;
        }

        if (km.IsKeyActionTriggered("Viewer.CopyOverlay", e))
        {
            if (InfoOverlay.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(InfoText.Text))
            {
                try
                {
                    Clipboard.SetText(InfoText.Text);
                    ToastPopup.Show(this, "복사되었습니다");
                }
                catch
                {
                    // 클립보드를 다른 프로세스가 잡고 있으면 실패할 수 있다. 복사된 것처럼 보이면 안 되므로
                    // 성공 Toast 대신 실패를 알린다.
                    ToastPopup.Show(this, "복사하지 못했습니다");
                }
                e.Handled = true;
            }
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None &&
            (e.Key is Key.Down or Key.Up or Key.Left or Key.Right))
        {
            if (TryPanInActualMode(e.Key))
            {
                e.Handled = true;
                return;
            }
        }
    }

    private void ShowResolutionToast()
    {
        if (MainImage.Source is BitmapSource src)
        {
            var displayW = (int)(src.PixelWidth * _zoom);
            var displayH = (int)(src.PixelHeight * _zoom);
            ToastPopup.Show(this, $"{displayW} x {displayH}");
        }
    }

    /// <summary>현재 화면 상태를 기준으로 "다음"으로 이동할 스텝을 계산한다. 2페이지 모드에서 실제로 두
    /// 페이지(RightImage)가 표시 중이면 스프레드 단위로 2칸 전진한다. 키보드/버튼 내비게이션과
    /// 슬라이드쇼(<see cref="SlideshowTimer_Tick"/>)가 동일한 계산을 공유해야 두 경로의 페어링이 어긋나지 않는다.</summary>
    private int GetForwardStep()
    {
        if (_twoPageMode != TwoPageMode.SinglePage && RightImage.Visibility == Visibility.Visible && RightImage.Source != null)
        {
            return 2;
        }
        return 1;
    }

    private async Task MoveNextAsync()
    {
        await NavigateStepAsync(GetForwardStep());
    }

    private async Task MovePrevAsync()
    {
        int step = 1;
        if (_twoPageMode != TwoPageMode.SinglePage && _currentIndex >= 2)
        {
            step = 2;
        }
        await NavigateStepAsync(-step);
    }

    private async Task GoToFirstAsync()
    {
        if (_orderedFiles.Count == 0) return;
        _targetIndex = 0;
        await NavigateStepAsync(0);
    }

    private async Task GoToLastAsync()
    {
        if (_orderedFiles.Count == 0) return;
        _targetIndex = _orderedFiles.Count - 1;
        await NavigateStepAsync(0);
    }

    private async Task NavigateStepAsync(int step)
    {
        if (_orderedFiles.Count <= 1) return;

        if (step > 0 && _targetIndex >= _orderedFiles.Count - 1)
        {
            ToastPopup.Show(this, "마지막 이미지입니다");
            return;
        }
        if (step < 0 && _targetIndex <= 0)
        {
            ToastPopup.Show(this, "첫 번째 이미지입니다");
            return;
        }

        // Fast Path(캐시 적중, 아래)와 슬로우 패스 내부의 캐시 적중 분기 둘 다 LoadAsync를 거치지
        // 않고 ApplyLoadedImage를 직접 부르므로, LoadAsync 안의 타이머 정지 로직이 닿지 않는다.
        // 여기서 한 번 멈춰 두면 두 분기 모두 커버된다.
        _gifTimer?.Stop();
        _gifTimer = null;

        if (step != 0)
        {
            // During loading, cap target to at most 1 step ahead of current.
            // This prevents rapid key presses from accumulating a large jump.
            int desired = _targetIndex + step;
            int maxAhead = _currentIndex + 1;
            int maxBehind = _currentIndex - 1;

            if (step > 0)
            {
                _targetIndex = Math.Clamp(desired, _targetIndex, Math.Max(maxAhead, _targetIndex));
            }
            else
            {
                _targetIndex = Math.Clamp(desired, Math.Min(maxBehind, _targetIndex), _targetIndex);
            }
            _targetIndex = Math.Clamp(_targetIndex, 0, _orderedFiles.Count - 1);
        }

        // Fast Path: Target image is already in cache -> Display immediately without queuing
        var targetFile = _orderedFiles[_targetIndex];
        if (_imageCache.TryGetValue(targetFile, out var cachedImage))
        {
            _currentIndex = _targetIndex;
            _loadVersion++; // Cancel any pending disk load
            ApplyLoadedImage(cachedImage, _loadVersion, targetFile);
            SetFitMode(_fitMode);
            _ = PreloadNearbyAsync(_currentIndex);
            return;
        }

        // Slow Path: Ensure only ONE background navigation loop runs at a time
        if (_isNavigating)
        {
            return;
        }

        _isNavigating = true;
        try
        {
            while (_currentIndex != _targetIndex)
            {
                int pendingIndex = _targetIndex;
                if (pendingIndex < 0 || pendingIndex >= _orderedFiles.Count) break;

                var fileToLoad = _orderedFiles[pendingIndex];

                if (_imageCache.TryGetValue(fileToLoad, out var cached))
                {
                    _currentIndex = pendingIndex;
                    _loadVersion++;
                    ApplyLoadedImage(cached, _loadVersion, fileToLoad);
                    SetFitMode(_fitMode);
                    _ = PreloadNearbyAsync(_currentIndex);
                    continue;
                }

                // _currentIndex를 LoadAsync 호출 전에 먼저 갱신한다. LoadAsync 내부에서
                // 동기적으로 호출되는 ApplyLoadedImage/ApplyTwoPageModeIfNeeded가 2페이지
                // 짝(다음 인덱스)을 _currentIndex 기준으로 계산하는데, 이걸 호출 후로 미루면
                // 그 시점엔 아직 갱신 전 인덱스라 엉뚱한 이미지를 오른쪽 페이지로 잘못 짝짓는다.
                // 실패/취소 시에는 되돌린다.
                int previousIndex = _currentIndex;
                _currentIndex = pendingIndex;
                var result = await LoadAsync(fileToLoad);
                if (result == LoadResult.Success)
                {
                    SetFitMode(_fitMode);
                }
                else if (result == LoadResult.Failed)
                {
                    _currentIndex = previousIndex;
                    if (step >= 0 && pendingIndex < _orderedFiles.Count - 1)
                    {
                        _targetIndex++;
                    }
                    else if (step < 0 && pendingIndex > 0)
                    {
                        _targetIndex--;
                    }
                    else
                    {
                        break;
                    }
                }
                else if (result == LoadResult.Cancelled)
                {
                    _currentIndex = previousIndex;
                    break;
                }
            }
        }
        finally
        {
            _isNavigating = false;
        }
    }

    /// <summary>이미지 캐시가 상한을 넘었을 때 제거할 키를 고른다. 현재 인덱스에서 가장 먼 항목부터
    /// 제거 대상으로 선택한다. WI-03 가드: 실제 트림 로직과 동일한 이 메서드를 테스트가 직접 호출해야
    /// 프로덕션 코드와 테스트가 어긋나지 않는다(<c>ArchiveCacheTests</c> 참고).</summary>
    internal static List<string> SelectCacheEvictionKeys(IEnumerable<string> cacheKeys, IReadOnlyList<string> orderedFiles, int currentIndex, int maxCacheSize)
    {
        var keys = cacheKeys.ToList();
        int overflow = keys.Count - maxCacheSize;
        if (overflow <= 0) return new List<string>();

        return keys
            .Select(k =>
            {
                int foundIdx = -1;
                for (int i = 0; i < orderedFiles.Count; i++)
                {
                    if (orderedFiles[i] == k) { foundIdx = i; break; }
                }
                return (Key: k, Dist: foundIdx >= 0 ? Math.Abs(foundIdx - currentIndex) : 999999);
            })
            .OrderByDescending(x => x.Dist)
            .Take(overflow)
            .Select(x => x.Key)
            .ToList();
    }

private async Task PreloadNearbyAsync(int currentIndex)
{
    if (_orderedFiles.Count == 0) return;

    // Preload next 3 images and previous 2 images
    var indicesToPreload = new List<int>
    {
        currentIndex + 1,
        currentIndex + 2,
        currentIndex + 3,
        currentIndex - 1,
        currentIndex - 2
    };

    var tasks = new List<Task>();

    foreach (var idx in indicesToPreload)
    {
        if (idx < 0 || idx >= _orderedFiles.Count) continue;

        var pathOrEntry = _orderedFiles[idx];
        if (_imageCache.ContainsKey(pathOrEntry)) continue;

        tasks.Add(Task.Run(() =>
        {
            try
            {
                var ext = Path.GetExtension(pathOrEntry).ToLowerInvariant();
                if (ext == ".gif" || ext == ".webp") return;

                ImageSource? image = null;
                if (IsInZip)
                {
                    if (ImageFileHelper.IsZipFile(_zipPath!))
                    {
                        lock (_zipLock)
                        {
                            var archive = GetOrOpenZipArchive(_zipPath!);
                            if (archive != null)
                            {
                                image = ZipImageHelper.LoadImageSourceFromZipArchive(archive, pathOrEntry);
                            }
                        }
                    }
                    else if (ImageFileHelper.IsRarFile(_zipPath!))
                    {
                        lock (_zipLock)
                        {
                            var rarArchive = GetOrOpenRarArchive(_zipPath!);
                            if (rarArchive != null)
                            {
                                image = ArchiveImageHelper.LoadImageFromOpenRarArchive(rarArchive, pathOrEntry);
                            }
                        }
                    }
                    if (image == null)
                    {
                        image = ArchiveImageHelper.LoadImageFromArchive(_zipPath!, pathOrEntry);
                    }
                }
                else
                {
                    image = ImageMagickHelper.LoadImageSource(pathOrEntry);
                }

                if (image != null)
                {
                    _imageCache[pathOrEntry] = image;
                }
            }
            catch { }
        }));
    }

    await Task.WhenAll(tasks);

    // Keep cache size strictly capped at 35 images to prevent memory leaks in large archives
    const int maxCacheSize = 35;
    if (_imageCache.Count > maxCacheSize)
    {
        var keysToRemove = SelectCacheEvictionKeys(_imageCache.Keys, _orderedFiles, currentIndex, maxCacheSize);
        foreach (var key in keysToRemove)
        {
            _imageCache.TryRemove(key, out _);
        }
    }
}

private Task<ImageSource?> LoadAnimatedFromZipAsync(string zipPath, string entryName)
{
    var tcs = new TaskCompletionSource<ImageSource?>();
    Task.Run(() =>
    {
        try
        {
            var framesWithDelay = ArchiveImageHelper.LoadAnimationFramesFromArchive(zipPath, entryName);

            if (framesWithDelay == null)
            {
                // 프레임 디코딩 자체가 실패한 경우에만 단일 이미지 로드로 재시도한다.
                tcs.SetResult(ArchiveImageHelper.LoadImageFromArchive(zipPath, entryName));
                return;
            }

            if (framesWithDelay.Count <= 1)
            {
                // 애니메이션이 아닌 경우 — 이미 디코딩된 첫 프레임을 재사용해 중복 디코딩을 피한다.
                tcs.SetResult(framesWithDelay.Count == 1 ? framesWithDelay[0].frame : null);
                return;
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                var frames = framesWithDelay.Select(f => f.frame).ToList();
                var delays = framesWithDelay.Select(f => f.delayMs).ToList();
                var frameIndex = 0;

                var timer = new DispatcherTimer();
                timer.Tick += (s, e) =>
                {
                    timer.Stop();
                    frameIndex = (frameIndex + 1) % frames.Count;
                    MainImage.Source = frames[frameIndex];
                    timer.Interval = TimeSpan.FromMilliseconds(delays[frameIndex]);
                    timer.Start();
                };
                timer.Interval = TimeSpan.FromMilliseconds(delays[0]);
                timer.Start();

                _gifTimer?.Stop();
                _gifTimer = timer;

                tcs.SetResult(frames[0]);
            }));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Zip Animation load error: {ex.Message}");
            tcs.SetResult(null);
        }
    });

    return tcs.Task;
}

/// <summary>보고 있는 이미지를 디스크에서 다시 읽는다(F5). 외부 편집기에서 저장한 결과를 뷰어를 닫지
/// 않고 확인하기 위한 것이다. 이미지 캐시는 현재 이미지뿐 아니라 미리 읽어 둔 이웃 이미지도 낡았을 수
/// 있으므로(여러 장을 한꺼번에 편집한 경우) 통째로 비우고, 압축파일이면 세션 동안 열어 둔 핸들도 놓는다 —
/// 핸들이 아카이브 목록을 들고 있어 파일이 바뀌어도 이전 내용을 계속 읽는다. 화면에서 회전만 해 둔 상태는
/// 파일 기준으로 되돌아간다. 확대/맞춤 모드는 유지한다.</summary>
private async Task RefreshCurrentImageAsync()
{
    // 빈 컨테이너 상태(ShowEmptyContainer)에는 다시 읽을 이미지가 없다.
    if (_currentIndex < 0 || _currentIndex >= _orderedFiles.Count) return;

    _imageCache.Clear();
    CloseActiveArchives();

    var result = await LoadAsync(_orderedFiles[_currentIndex]);
    if (result == LoadResult.Success)
    {
        SetFitMode(_fitMode);
        ToastPopup.Show(this, "새로고침했습니다");
    }
}

private void DeleteCurrentFile()
{
    if (string.IsNullOrWhiteSpace(_filePath) || !File.Exists(_filePath))
    {
        return;
    }

    var fileName = Path.GetFileName(_filePath);
    var result = MessageBox.Show(
        $"Delete '{fileName}'?",
        "Confirm Delete",
        MessageBoxButton.YesNo,
        MessageBoxImage.Warning);

    if (result != MessageBoxResult.Yes)
    {
        return;
    }

    try
    {
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
            _filePath,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }
    catch (Exception ex)
    {
        MessageBox.Show($"Error deleting file: {ex.Message}", "Delete Error", MessageBoxButton.OK, MessageBoxImage.Error);
        return;
    }

    // Notify owner to refresh
    var directory = Path.GetDirectoryName(_filePath) ?? string.Empty;
    if (Owner is MainWindow main)
    {
        main.RefreshFileListIfShowingDirectory(directory, null, shouldFocus: false);
    }

    RemoveCurrentFromListAndNavigate();
}

/// <summary>보고 있는 압축파일 자체를 삭제(Shift+Del)한다. 뷰어는 닫지 않고, 삭제 후 같은 폴더의
/// 다음 압축파일(없으면 이전 것)을 이어서 보여준다 — 실제 삭제와 다음 파일 선택은 MainWindow가 한다.</summary>
private async void DeleteCurrentArchiveFile()
{
    if (_zipPath == null || !File.Exists(_zipPath)) return;
    if (Owner is not MainWindow owner) return;

    var fileName = Path.GetFileName(_zipPath);
    var result = MessageBox.Show(
        $"'{fileName}' 파일 자체를 삭제하시겠습니까? 이 작업은 되돌릴 수 없습니다.",
        "Confirm Delete",
        MessageBoxButton.YesNo,
        MessageBoxImage.Warning);

    if (result != MessageBoxResult.Yes) return;

    var zipPath = _zipPath;

    // 뷰어가 세션 동안 열어 둔 아카이브 핸들이나 미리 로드(PreloadNearbyAsync)가 파일을 잡고 있으면
    // 삭제가 공유 위반으로 실패한다. 예전엔 삭제 전에 Close()를 해서 Closed 핸들러가 핸들을 정리해줬지만,
    // 이제 뷰어를 닫지 않으므로 직접 놓아야 한다. _zipPath를 null로 떼어 두면 그 사이 도는 미리 로드가
    // 같은 아카이브를 다시 열지 못한다(IsInZip이 false가 되어 파일 경로 분기로 빠지고 조용히 실패).
    _loadVersion++;
    _gifTimer?.Stop();
    _gifTimer = null;
    lock (_zipLock)
    {
        CloseActiveArchives();
        _zipPath = null;
    }

    if (owner.DeleteArchiveFileAndShowNext(this, zipPath)) return;

    // 삭제 실패(오류 메시지는 MainWindow가 이미 띄웠다) — 보던 압축파일 상태로 되돌린다.
    _zipPath = zipPath;
    if (_currentIndex >= 0 && _currentIndex < _orderedFiles.Count)
    {
        await LoadAsync(_orderedFiles[_currentIndex]);
        SetFitMode(_fitMode);
    }
}

private async void DeleteCurrentZipEntry()
{
    if (_currentIndex < 0 || _currentIndex >= _orderedFiles.Count || _zipPath == null) return;

    if (ImageFileHelper.IsRarFile(_zipPath))
    {
        ToastPopup.Show(this, "RAR 아카이브는 수정할 수 없습니다 (UnRAR 라이선스 제약).");
        return;
    }

    var entryName = _orderedFiles[_currentIndex];
    var fileName = ArchiveImageHelper.GetEntryFileName(entryName);
    var result = MessageBox.Show(
        $"Delete '{fileName}' from archive?",
        "Confirm Delete",
        MessageBoxButton.YesNo,
        MessageBoxImage.Warning);

    if (result != MessageBoxResult.Yes) return;

    // 세션 동안 재사용 중인 ZipArchive 핸들(_activeZipArchive)이 열려 있으면 파일 교체
    // (File.Delete+File.Move)가 공유 위반으로 실패한다 — 예전에 이 기능이 항상 실패했던 원인.
    CloseActiveArchives();

    // RemoveEntryFromArchive는 삭제할 엔트리를 뺀 아카이브 전체를 다시 압축한다 — 아카이브가
    // 크면 수 초가 걸리는데, 예전엔 UI 스레드에서 동기 실행해 그동안 창이 그대로 멈춰 있었다
    // (화면 갱신 자체가 안 됨). 백그라운드 스레드로 옮기고 대기 오버레이를 띄운다.
    LoadingOverlayText.Text = "삭제 중입니다. 잠시 기다려주세요...";
    LoadingOverlay.Visibility = Visibility.Visible;
    try
    {
        await Task.Run(() => ArchiveImageHelper.RemoveEntryFromArchive(_zipPath, entryName));
    }
    catch (Exception ex)
    {
        MessageBox.Show($"Error deleting entry: {ex.Message}", "Delete Error", MessageBoxButton.OK, MessageBoxImage.Error);
        return;
    }
    finally
    {
        LoadingOverlayText.Text = "Loading...";
        LoadingOverlay.Visibility = Visibility.Collapsed;
    }

    RemoveCurrentFromListAndNavigate();
}

private async void RemoveCurrentFromListAndNavigate()
{
    var newList = new List<string>(_orderedFiles);
    newList.RemoveAt(_currentIndex);
    _orderedFiles = newList;

    if (_orderedFiles.Count == 0)
    {
        Close();
        return;
    }

    if (_currentIndex >= _orderedFiles.Count)
    {
        _currentIndex = _orderedFiles.Count - 1;
    }

    await LoadAsync(_orderedFiles[_currentIndex]);
    SetFitMode(_fitMode);
}

private void RenameCurrentFile()
{
    if (IsInZip)
    {
        ToastPopup.Show(this, "ZIP 내 파일 이름 변경은 지원되지 않습니다");
        return;
    }

    if (string.IsNullOrWhiteSpace(_filePath) || !File.Exists(_filePath))
        return;

    var directoryPath = Path.GetDirectoryName(_filePath);
    var oldFileName = Path.GetFileName(_filePath);
    if (string.IsNullOrEmpty(directoryPath) || string.IsNullOrEmpty(oldFileName))
        return;

    var dialog = new RenameFileDialog(oldFileName) { Owner = this };
    if (dialog.ShowDialog() != true)
        return;

    var newFileName = dialog.ResultName;
    if (string.IsNullOrWhiteSpace(newFileName) || string.Equals(oldFileName, newFileName, StringComparison.OrdinalIgnoreCase))
        return;

    var newPath = Path.Combine(directoryPath, newFileName);
    if (File.Exists(newPath))
    {
        MessageBox.Show("같은 이름의 파일이 이미 존재합니다.", "이름 변경", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    try
    {
        File.Move(_filePath, newPath);
        var list = _orderedFiles.ToList();
        var index = list.IndexOf(_filePath);
        if (index >= 0)
        {
            list[index] = newPath;
            _orderedFiles = list;
        }
        _filePath = newPath;
        Title = $"{Path.GetFileName(_filePath)}";
        UpdateStatusBar();
        ToastPopup.Show(this, "이름 변경 완료");
    }
    catch (Exception ex)
    {
        MessageBox.Show($"파일 이름 변경 실패: {ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}

    private void ToggleOverlay(OverlayMode mode)
    {
        if (_currentOverlayMode == mode)
        {
            _currentOverlayMode = OverlayMode.None;
            InfoOverlay.Visibility = Visibility.Collapsed;
        }
        else
        {
            _currentOverlayMode = mode;
            LoadInfoText();
            InfoOverlay.Visibility = Visibility.Visible;
        }
    }

    private bool TryPanInActualMode(Key key)
    {
        if (!CanPan()) return false;

        const double panStep = 50.0;
        switch (key)
        {
            case Key.Up:
                Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset - panStep);
                return true;
            case Key.Down:
                Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + panStep);
                return true;
            case Key.Left:
                Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset - panStep);
                return true;
            case Key.Right:
                Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset + panStep);
                return true;
        }
        return false;
    }

    private void LoadInfoText()
    {
        if (string.IsNullOrWhiteSpace(_filePath)) return;

        InfoText.Text = "Loading...";

        string? textToShow = null;

        if (_currentOverlayMode == OverlayMode.Wd14)
        {
            textToShow = ReadWd14Tags();
        }
        else if (_currentOverlayMode == OverlayMode.PngText)
        {
            textToShow = ReadPngTextChunks();
        }
        else if (_currentOverlayMode == OverlayMode.Exif)
        {
            textToShow = ReadExifData();
        }

        if (string.IsNullOrWhiteSpace(textToShow))
        {
            InfoText.Text = $"No data found for {_currentOverlayMode}.";
        }
        else
        {
            InfoText.Text = textToShow.Trim();
        }
    }

    private void DumpMetadataRecursive(BitmapMetadata meta, string prefix, List<string> output)
    {
        if (meta == null) return;
        try
        {
            foreach (string query in meta)
            {
                try
                {
                    var fullQuery = prefix + query;
                    object val = meta.GetQuery(query);
                    if (val is BitmapMetadata innerMeta)
                    {
                        DumpMetadataRecursive(innerMeta, fullQuery, output);
                    }
                    else if (val != null)
                    {
                        output.Add($"{fullQuery}: {FormatMetadataValue(fullQuery, val)}");
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    /// <summary>
    /// 타이틀바에 표시할 "가로 x 세로" 문자열을 만듭니다.
    /// <see cref="ImageSource.Width"/>/<see cref="ImageSource.Height"/>는 DPI로 나눈 DIP(디바이스 독립 픽셀)
    /// 단위 double이라, 96이 아닌 DPI(예: 72)를 가진 이미지는 나눗셈이 딱 떨어지지 않아 긴 소수로 표시된다.
    /// 사용자가 보는 "해상도"는 실제 픽셀 수이므로 <see cref="BitmapSource.PixelWidth"/>/
    /// <see cref="BitmapSource.PixelHeight"/>(정수)를 대신 사용한다.
    /// </summary>
    public static string FormatImageDimensions(ImageSource image)
    {
        if (image is BitmapSource bmp)
        {
            return $"{bmp.PixelWidth} x {bmp.PixelHeight}";
        }
        return $"{image.Width:0} x {image.Height:0}";
    }

    /// <summary>EXIF/TIFF 태그 282(XResolution)·283(YResolution) 쿼리인지 판별합니다.</summary>
    public static bool IsResolutionMetadataQuery(string query)
    {
        return query.EndsWith("{ushort=282}", StringComparison.Ordinal)
            || query.EndsWith("{ushort=283}", StringComparison.Ordinal);
    }

    /// <summary>
    /// 메타데이터 값을 표시용 문자열로 변환합니다.
    /// XResolution/YResolution은 WIC가 EXIF RATIONAL(분수)을 double로 변환할 때 생기는 부동소수점 오차
    /// (예: 28.346456692913385)를 그대로 노출하므로, 이 두 필드에 한해 자연수로 반올림해 표시한다.
    /// 그 외 필드(조리개값·노출시간 등)는 원래 정밀도를 유지한다.
    /// </summary>
    public static string FormatMetadataValue(string query, object value)
    {
        if (value is double d && IsResolutionMetadataQuery(query))
        {
            return Math.Round(d).ToString("0", CultureInfo.InvariantCulture);
        }
        return value?.ToString() ?? string.Empty;
    }

    private string? ReadWd14Tags()
    {
        string? tags = null;
        try
        {
            using (var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                if (decoder.Frames.Count > 0 && decoder.Frames[0].Metadata is BitmapMetadata metadata)
                {
                    var queries = new[]
                    {
                        "/tEXt/{str=parameters}",
                        "/tEXt/{str=Description}",
                        "/tEXt/{str=Comment}",
                        "/iTXt/{str=parameters}",
                        "/iTXt/{str=Description}",
                        "/iTXt/{str=Comment}"
                    };

                    foreach (var query in queries)
                    {
                        try
                        {
                            if (metadata.ContainsQuery(query))
                            {
                                var val = metadata.GetQuery(query);
                                if (val != null)
                                {
                                    if (tags == null) tags = "";
                                    tags += $"{val}\n\n";
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
        }
        catch { }

        if (string.IsNullOrWhiteSpace(tags))
        {
            var txtPath = Path.ChangeExtension(_filePath, ".txt");
            if (File.Exists(txtPath))
            {
                try
                {
                    tags = File.ReadAllText(txtPath);
                }
                catch { }
            }
        }

        return tags;
    }

    private string? ReadPngTextChunks()
    {
        string? result = null;
        try
        {
            using (var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                if (decoder.Frames.Count > 0 && decoder.Frames[0].Metadata is BitmapMetadata metadata)
                {
                    var output = new List<string>();
                    DumpMetadataRecursive(metadata, "", output);
                    
                    var filtered = new System.Collections.Generic.List<string>();
                    foreach (var item in output)
                    {
                        if (item.StartsWith("/tEXt") || item.StartsWith("/iTXt"))
                        {
                            filtered.Add(item);
                        }
                    }

                    if (filtered.Count > 0) result = string.Join("\n\n", filtered);
                }
            }
        }
        catch { }
        return result;
    }

    private string? ReadExifData()
    {
        string? result = null;
        try
        {
            using (var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                if (decoder.Frames.Count > 0 && decoder.Frames[0].Metadata is BitmapMetadata metadata)
                {
                    var output = new List<string>();
                    DumpMetadataRecursive(metadata, "", output);
                    
                    var filtered = new System.Collections.Generic.List<string>();
                    foreach (var item in output)
                    {
                        if (!item.StartsWith("/tEXt") && !item.StartsWith("/iTXt"))
                        {
                            filtered.Add(item);
                        }
                    }

                    if (filtered.Count > 0) result = string.Join("\n", filtered);
                }
            }
        }
        catch { }
        return result;
    }

    private void ToggleFullScreen()
    {
        if (!_isFullScreen)
        {
            _isFullScreen = true;
            _savedWindowRect = new Rect(Left, Top, Width, Height);
            _savedWindowState = WindowState;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
MainToolBar.Visibility = Visibility.Collapsed;
            InfoOverlay.Visibility = Visibility.Collapsed;
            ImageStatusBar.Visibility = Visibility.Collapsed;
            WindowState = WindowState.Maximized;
        }
        else
        {
            _isFullScreen = false;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            Topmost = false;
            if (_savedWindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Maximized;
            }
            else
            {
                WindowState = WindowState.Normal;
                Left = _savedWindowRect.Left;
                Top = _savedWindowRect.Top;
                Width = _savedWindowRect.Width;
                Height = _savedWindowRect.Height;
            }
MainToolBar.Visibility = Visibility.Visible;
            ImageStatusBar.Visibility = Visibility.Visible;
            if (_currentOverlayMode != OverlayMode.None)
            {
                InfoOverlay.Visibility = Visibility.Visible;
            }
        }
    }

/// <summary>_isToolBarVisible 상태에 맞춰 툴바/상태바/창 테두리를 반영한다. 토글(백틱 키)과
/// 생성자의 초기 상태 적용이 이 로직을 공유한다 — 기본값은 숨김(D-016).</summary>
private void ApplyToolBarChromeVisibility()
    {
        if (_isToolBarVisible)
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            MainToolBar.Visibility = Visibility.Visible;
            ImageStatusBar.Visibility = Visibility.Visible;
        }
        else
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            MainToolBar.Visibility = Visibility.Collapsed;
            ImageStatusBar.Visibility = Visibility.Collapsed;
        }
    }

    private void ToggleToolBarChrome()
    {
        _isToolBarVisible = !_isToolBarVisible;
        ApplyToolBarChromeVisibility();
        Dispatcher.BeginInvoke(new Action(() => SetFitMode(_fitMode)));
    }

    private void FitWidth_Click(object sender, RoutedEventArgs e)
    {
        SetTwoPageMode(TwoPageMode.SinglePage);
        SetFitMode(ViewerFitMode.FitWidth);
    }

    private void FitHeight_Click(object sender, RoutedEventArgs e)
    {
        SetTwoPageMode(TwoPageMode.SinglePage);
        SetFitMode(ViewerFitMode.FitHeight);
    }


    private void FileList_Click(object sender, RoutedEventArgs e)
    {
        if (IsInZip && _orderedFiles.Count > 0)
        {
            var win = new ZipFileListWindow(_orderedFiles.ToList(), _currentIndex, idx =>
            {
                _currentIndex = idx;
                _targetIndex = idx;
                _ = LoadAsync(_orderedFiles[_currentIndex]);
            })
            {
                Owner = this
            };
            win.ShowDialog();
        }
    }


    private async Task NavigateToSiblingFolderAsync(int direction)
    {
        if (Owner is MainWindow main)
        {
            string currentContainer = IsInZip ? _zipPath! : _currentDirectoryPath;
            main.NavigateToSiblingContainer(this, currentContainer, direction);
        }
        await Task.CompletedTask;
    }

    /// <summary>현재 컨테이너(zip/폴더)가 들어있는 폴더 자체를 기준으로 형제 폴더로 이동한 뒤,
    /// 그 폴더의 첫 번째 컨테이너를 연다. `[`/`]`(NavigateToSiblingFolderAsync)는 같은 폴더 안의
    /// 형제 컨테이너만 순회하는 반면, 이건 폴더 계층을 한 단계 건너뛴다.</summary>
    private async Task NavigateToSiblingFolderContainerAsync(int direction)
    {
        if (Owner is MainWindow main)
        {
            string currentContainerFolder = IsInZip ? (Path.GetDirectoryName(_zipPath!) ?? string.Empty) : _currentDirectoryPath;
            main.NavigateToSiblingFolderContainer(this, currentContainerFolder, direction);
        }
        await Task.CompletedTask;
    }


    private void UpdateStatusBar()
    {
        var total = _orderedFiles.Count;
        var idx = _currentIndex + 1;
        StatusIndex.Text = $"{idx} / {total}";

        string resolutionText;
        if (MainImage.Source is BitmapSource src)
        {
            resolutionText = $"{src.PixelWidth} x {src.PixelHeight}";
        }
        else
        {
            resolutionText = "—";
        }
        StatusResolution.Text = resolutionText;

        StatusFileName.Text = Path.GetFileName(_filePath);
        UpdateFileInfoOverlay();

        SyncFileListToCurrentFile();
    }

    /// <summary>좌상단 파일명/해상도 오버레이 문구를 상태바 값과 맞춘다. 상태바가 SoT이므로 값을 따로 계산하지 않는다.</summary>
    private void UpdateFileInfoOverlay()
    {
        FileInfoText.Text = $"{StatusFileName.Text}\n{StatusResolution.Text}";
    }

    /// <summary>MainWindow의 fileListView가 현재 뷰어에서 보고 있는 파일/아카이브를 따라가도록 동기화한다.
    /// 폴더 모드는 현재 이미지 파일, ZIP/RAR 모드는 아카이브 파일 자체를 대상으로 한다(fileListView는
    /// 아카이브 내부 엔트리를 보여주지 않으므로).</summary>
    private void SyncFileListToCurrentFile()
    {
        if (Owner is not MainWindow main) return;

        string directoryPath;
        string fileNameToSelect;
        if (IsInZip)
        {
            directoryPath = Path.GetDirectoryName(_zipPath!) ?? string.Empty;
            fileNameToSelect = Path.GetFileName(_zipPath!);
        }
        else
        {
            directoryPath = _currentDirectoryPath;
            fileNameToSelect = Path.GetFileName(_filePath);
        }

        main.SyncFileListSelection(directoryPath, fileNameToSelect);
    }

    /// <summary>현재 이미지를 화면상에서만 회전합니다. 실제 저장은 Ctrl+S로 수행합니다.</summary>
    private void RotateCurrentImage(int degrees)
    {
        if (string.IsNullOrWhiteSpace(_filePath) || !File.Exists(_filePath))
            return;

        var ext = Path.GetExtension(_filePath).ToLowerInvariant();
        if (ext == ".gif")
        {
            ToastPopup.Show(this, "GIF 회전은 지원되지 않습니다");
            return;
        }

        // Accumulate rotation angle (keep 0/90/180/270 range)
        _rotationAngle = (_rotationAngle + degrees) % 360;
        if (_rotationAngle < 0) _rotationAngle += 360;

        // Reload from disk and apply the accumulated rotation
        _ = LoadAndRotateAsync(_filePath, _rotationAngle);
    }

    /// <summary>파일을 로드한 후 지정된 각도만큼 화면 회전하여 표시합니다. 저장은 하지 않습니다.</summary>
    private async Task LoadAndRotateAsync(string filePath, int angle)
    {
        var localVersion = ++_loadVersion;
        LoadingOverlay.Visibility = Visibility.Visible;
        _gifTimer?.Stop();

        try
        {
            ImageSource? image = await Task.Run(() =>
                ImageMagickHelper.LoadRotatedImageSource(filePath, angle));

            if (localVersion != _loadVersion) return;
            if (image == null)
            {
                ToastPopup.Show(this, "회전 실패");
                return;
            }

            MainImage.Source = image;
            if (IsInZip)
            {
                var name = ArchiveImageHelper.GetEntryFileName(_filePath);
                Title = $"{name} - ({_currentIndex + 1}/{_orderedFiles.Count}) ({FormatImageDimensions(image)})";
            }
            else
            {
                Title = $"{Path.GetFileName(_filePath)} ({FormatImageDimensions(image)})";
            }
            UpdateStatusBar();

            // Reset zoom/fit since dimensions may have changed
            if (_fitMode == ViewerFitMode.Fit || _fitMode == ViewerFitMode.FitWidth || _fitMode == ViewerFitMode.FitHeight)
            {
                SetFitMode(_fitMode);
            }
        }
        finally
        {
            if (localVersion == _loadVersion)
            {
                LoadingOverlay.Visibility = Visibility.Collapsed;
                UpdateZoomText();
            }
        }
    }

    /// <summary>누적된 회전 각도를 디스크에 저장합니다 (Ctrl+S).</summary>
    private void SaveRotation()
    {
        if (_rotationAngle == 0)
        {
            ToastPopup.Show(this, "회전 없음");
            return;
        }

        if (string.IsNullOrWhiteSpace(_filePath) || !File.Exists(_filePath))
            return;

        var ext = Path.GetExtension(_filePath).ToLowerInvariant();
        if (ext == ".gif")
        {
            ToastPopup.Show(this, "GIF 회전 저장은 지원되지 않습니다");
            return;
        }

        var success = ImageMagickHelper.RotateAndSave(_filePath, _rotationAngle);
        if (!success)
        {
            ToastPopup.Show(this, "회전 저장 실패");
            return;
        }

        _rotationAngle = 0;
        ToastPopup.Show(this, "회전 저장 완료");

        // Notify MainWindow to refresh thumbnail
        if (Owner is MainWindow main)
        {
            var directory = Path.GetDirectoryName(_filePath) ?? string.Empty;
            var fileName = Path.GetFileName(_filePath);
            main.RefreshFileListIfShowingDirectory(directory, fileName, shouldFocus: false);
            
            // Re-focus this window as RefreshFileListIfShowingDirectory might have shifted focus to MainWindow
            // Use Dispatcher.BeginInvoke to ensure it happens after MainWindow's internal refresh/layout logic
            Dispatcher.BeginInvoke(() => {
                this.Activate();
                this.Focus();
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private void ToggleSlideshow()
    {
        _isSlideshowActive = !_isSlideshowActive;

        if (_isSlideshowActive)
        {
            ToastPopup.Show(this, "슬라이드 쇼 시작");
            _slideshowTimer ??= new DispatcherTimer();
            _slideshowTimer.Interval = TimeSpan.FromSeconds(3);
            _slideshowTimer.Tick += SlideshowTimer_Tick;
            _slideshowTimer.Start();
        }
        else
        {
            ToastPopup.Show(this, "슬라이드 쇼 중지");
            _slideshowTimer?.Stop();
            if (_slideshowTimer != null)
            {
                _slideshowTimer.Tick -= SlideshowTimer_Tick;
            }
        }
    }

    private async void SlideshowTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isSlideshowActive) return;

        // 빈 컨테이너(ShowEmptyContainer) 상태에서는 넘길 이미지가 없다 — 아래 _orderedFiles[0] 접근 방지.
        if (_orderedFiles.Count == 0) return;

        var nextIndex = _currentIndex + GetForwardStep();
        if (nextIndex >= _orderedFiles.Count)
        {
            // Loop to start or stop
            nextIndex = 0;
        }

        _currentIndex = nextIndex;
        await LoadAsync(_orderedFiles[_currentIndex]);
        SetFitMode(_fitMode);
    }
}

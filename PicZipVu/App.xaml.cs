using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using ImageMagick;

namespace PicZipVu;

/// <summary>응용 프로그램의 진입점입니다. 시작 시 설정을 로드하고 테마를 적용합니다.</summary>
public partial class App : Application
{
    /// <summary>응용 프로그램 시작 시 호출됩니다. 설정 파일을 로드하고 테마를 적용합니다.</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var configPath = AppPaths.GetSettingsPath();
            var store = new WorkspaceSettingsStore(configPath);
            var settings = store.Load();

            AppThemeResources.Apply(settings.ColorTheme);
        }
        catch
        {
            // Ignore theme load failures; app can still start.
        }

        // Determine startup path from command-line arguments
        string? startupPath = null;
        if (e.Args.Length > 0)
        {
            var arg = e.Args[0].Trim('"');
            if (Directory.Exists(arg) || File.Exists(arg))
            {
                startupPath = arg;
            }
        }

        var mainWindow = new MainWindow();
        mainWindow.StartupPath = startupPath;
        mainWindow.Show();

        WarmUpMagickNet();
    }

    /// <summary>Magick.NET 네이티브 라이브러리는 프로세스에서 처음 쓰일 때 로드/초기화 비용이 1.5~2초가량
    /// 든다. 이 비용이 사용자가 처음 여는 이미지(특히 WPF 네이티브 디코더가 못 여는 파일이나 GIF/WebP)에
    /// 그대로 얹혀서 "이유 없이 첫 이미지만 느리다"는 증상으로 나타난다. 앱 시작 직후 백그라운드에서
    /// 1x1 더미 이미지를 한 번 디코딩해 미리 초기화해 두면, 실제 사용자 조작 시점에는 비용이 이미
    /// 지불된 상태가 된다.</summary>
    private static void WarmUpMagickNet()
    {
        Task.Run(() =>
        {
            try
            {
                using var warmup = new MagickImage(MagickColors.Transparent, 1, 1);
            }
            catch
            {
                // Warm-up failures are harmless; the real load will retry and surface any real error.
            }
        });
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace PicZipVu;

/// <summary>Windows 탐색기 셸 통합(컨텍스트 메뉴, 파일 연결)을 관리하는 헬퍼 클래스입니다.</summary>
public static class ShellIntegrationHelper
{
    private const string AppName = "PicZipVu";
    private const string ProgId = "PicZipVu.Image";
    private const string FolderShellKey = @"Software\Classes\Directory\shell\PicZipVu";
    private const string DirectoryBgShellKey = @"Software\Classes\Directory\Background\shell\PicZipVu";

    private static readonly string[] ZipExtensions = { ".zip", ".cbz", ".rar", ".cbr" };

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, System.Text.StringBuilder? packageFullName);

    /// <summary>
    /// 테스트 전용 오버라이드입니다. null이 아니면 <see cref="IsRunningAsPackagedApp"/>이 실제 Win32 API
    /// 대신 이 값을 반환합니다. 단위 테스트 환경은 항상 비패키지(false)이므로, 이 오버라이드 없이는
    /// "패키지 환경일 때 레지스트리 쓰기를 건너뛴다"는 분기를 테스트로 실제 검증할 방법이 없다(D-008 가드).
    /// 프로덕션 코드에서는 절대 설정하지 않는다.
    /// </summary>
    internal static bool? PackagedOverrideForTests { get; set; }

    /// <summary>현재 프로세스가 MSIX 패키지 환경(AppX/MSIX) 내에서 실행 중인지 여부를 검사합니다.</summary>
    public static bool IsRunningAsPackagedApp()
    {
        if (PackagedOverrideForTests.HasValue)
        {
            return PackagedOverrideForTests.Value;
        }

        try
        {
            int length = 0;
            int result = GetCurrentPackageFullName(ref length, null);
            // 15700 = APPMODEL_ERROR_NO_PACKAGE
            return result != 15700 && length > 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>현재 실행 중인 exe의 전체 경로를 반환합니다.</summary>
    private static string GetExePath()
    {
        var exePath = Process.GetCurrentProcess().MainModule?.FileName;
        if (string.IsNullOrEmpty(exePath))
        {
            exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PicZipVu.exe");
        }
        return exePath;
    }

    // ─── Folder Context Menu ────────────────────────────────────────────

    /// <summary>폴더 우클릭 컨텍스트 메뉴에 "Open with PicZipVu" 항목을 등록합니다.</summary>
    public static void RegisterFolderContextMenu()
    {
        if (IsRunningAsPackagedApp()) return;
        var exePath = GetExePath();

        // Directory (right-click on folder)
        using (var key = Registry.CurrentUser.CreateSubKey(FolderShellKey))
        {
            key?.SetValue(null, $"Open with {AppName}");
            key?.SetValue("Icon", $"\"{exePath}\",0");
        }
        using (var key = Registry.CurrentUser.CreateSubKey(FolderShellKey + @"\command"))
        {
            key?.SetValue(null, $"\"{exePath}\" \"%V\"");
        }

        // Directory\Background (right-click inside folder background)
        using (var key = Registry.CurrentUser.CreateSubKey(DirectoryBgShellKey))
        {
            key?.SetValue(null, $"Open with {AppName}");
            key?.SetValue("Icon", $"\"{exePath}\",0");
        }
        using (var key = Registry.CurrentUser.CreateSubKey(DirectoryBgShellKey + @"\command"))
        {
            key?.SetValue(null, $"\"{exePath}\" \"%V\"");
        }

        NotifyShellChange();
    }

    /// <summary>폴더 컨텍스트 메뉴 등록을 해제합니다.</summary>
    public static void UnregisterFolderContextMenu()
    {
        if (IsRunningAsPackagedApp()) return;
        Registry.CurrentUser.DeleteSubKeyTree(FolderShellKey, throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree(DirectoryBgShellKey, throwOnMissingSubKey: false);
        NotifyShellChange();
    }

    /// <summary>폴더 컨텍스트 메뉴가 등록되어 있는지 확인합니다.</summary>
    public static bool IsFolderContextMenuRegistered()
    {
        using var key = Registry.CurrentUser.OpenSubKey(FolderShellKey);
        return key != null;
    }

    // ─── ZIP Context Menu ───────────────────────────────────────────────

    /// <summary>ZIP/CBZ 파일 우클릭 컨텍스트 메뉴에 "Open with PicZipVu" 항목을 등록합니다.</summary>
    public static void RegisterZipContextMenu()
    {
        if (IsRunningAsPackagedApp()) return;
        var exePath = GetExePath();

        foreach (var ext in ZipExtensions)
        {
            var shellKey = $@"Software\Classes\SystemFileAssociations\{ext}\shell\PicZipVu";

            using (var key = Registry.CurrentUser.CreateSubKey(shellKey))
            {
                key?.SetValue(null, $"Open with {AppName}");
                key?.SetValue("Icon", $"\"{exePath}\",0");
            }
            using (var key = Registry.CurrentUser.CreateSubKey(shellKey + @"\command"))
            {
                key?.SetValue(null, $"\"{exePath}\" \"%1\"");
            }
        }

        NotifyShellChange();
    }

    /// <summary>ZIP/CBZ 컨텍스트 메뉴 등록을 해제합니다.</summary>
    public static void UnregisterZipContextMenu()
    {
        if (IsRunningAsPackagedApp()) return;
        foreach (var ext in ZipExtensions)
        {
            var shellKey = $@"Software\Classes\SystemFileAssociations\{ext}\shell\PicZipVu";
            Registry.CurrentUser.DeleteSubKeyTree(shellKey, throwOnMissingSubKey: false);
        }

        NotifyShellChange();
    }

    /// <summary>ZIP/CBZ 컨텍스트 메뉴가 등록되어 있는지 확인합니다.</summary>
    public static bool IsZipContextMenuRegistered()
    {
        var shellKey = $@"Software\Classes\SystemFileAssociations\.zip\shell\PicZipVu";
        using var key = Registry.CurrentUser.OpenSubKey(shellKey);
        return key != null;
    }

    // ─── Image File Association ─────────────────────────────────────────

    /// <summary>지원되는 이미지 확장자 목록을 반환합니다.</summary>
    public static IReadOnlyList<string> GetImageExtensions()
    {
        return new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tiff", ".tif", ".webp", ".avif" };
    }

    /// <summary>ProgId 및 Applications 키를 등록합니다 (개별 확장자 등록 전 한 번 호출).</summary>
    public static void EnsureProgIdRegistered()
    {
        if (IsRunningAsPackagedApp()) return;
        var exePath = GetExePath();

        var progIdKey = $@"Software\Classes\{ProgId}";
        using (var key = Registry.CurrentUser.CreateSubKey(progIdKey))
        {
            key?.SetValue(null, "PicZipVu Image");
        }
        using (var key = Registry.CurrentUser.CreateSubKey(progIdKey + @"\DefaultIcon"))
        {
            key?.SetValue(null, $"\"{exePath}\",0");
        }
        using (var key = Registry.CurrentUser.CreateSubKey(progIdKey + @"\shell\open\command"))
        {
            key?.SetValue(null, $"\"{exePath}\" \"%1\"");
        }

        var appKey = $@"Software\Classes\Applications\PicZipVu.exe";
        using (var key = Registry.CurrentUser.CreateSubKey(appKey + @"\shell\open\command"))
        {
            key?.SetValue(null, $"\"{exePath}\" \"%1\"");
        }
    }

    /// <summary>등록된 확장자가 하나도 없으면 ProgId와 Applications 키를 제거합니다.</summary>
    public static void CleanupProgIdIfEmpty()
    {
        bool anyRegistered = GetImageExtensions().Any(IsExtensionRegistered);
        if (!anyRegistered)
        {
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{ProgId}", throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\Applications\PicZipVu.exe", throwOnMissingSubKey: false);
        }
    }

    /// <summary>단일 확장자에 대해 파일 연결을 등록합니다.</summary>
    public static void RegisterSingleExtension(string ext)
    {
        if (IsRunningAsPackagedApp()) return;
        EnsureProgIdRegistered();

        var openWithKey = $@"Software\Classes\{ext}\OpenWithProgids";
        using (var key = Registry.CurrentUser.CreateSubKey(openWithKey))
        {
            key?.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
        }

        var appKey = $@"Software\Classes\Applications\PicZipVu.exe\SupportedTypes";
        using (var key = Registry.CurrentUser.CreateSubKey(appKey))
        {
            key?.SetValue(ext, string.Empty);
        }

        NotifyShellChange();
    }

    /// <summary>단일 확장자에 대해 파일 연결을 해제합니다.</summary>
    public static void UnregisterSingleExtension(string ext)
    {
        if (IsRunningAsPackagedApp()) return;
        var openWithKey = $@"Software\Classes\{ext}\OpenWithProgids";
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(openWithKey, writable: true);
            key?.DeleteValue(ProgId, throwOnMissingValue: false);
        }
        catch { /* Ignore */ }

        var appKey = $@"Software\Classes\Applications\PicZipVu.exe\SupportedTypes";
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(appKey, writable: true);
            key?.DeleteValue(ext, throwOnMissingValue: false);
        }
        catch { /* Ignore */ }

        CleanupProgIdIfEmpty();
        NotifyShellChange();
    }

    /// <summary>특정 확장자가 등록되어 있는지 확인합니다.</summary>
    public static bool IsExtensionRegistered(string ext)
    {
        var openWithKey = $@"Software\Classes\{ext}\OpenWithProgids";
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(openWithKey);
            return key?.GetValue(ProgId) != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>모든 이미지 확장자를 일괄 등록합니다.</summary>
    public static void RegisterImageFileAssociations()
    {
        foreach (var ext in GetImageExtensions())
        {
            RegisterSingleExtension(ext);
        }
    }

    /// <summary>모든 이미지 확장자를 일괄 해제합니다.</summary>
    public static void UnregisterImageFileAssociations()
    {
        foreach (var ext in GetImageExtensions())
        {
            UnregisterSingleExtension(ext);
        }
        CleanupProgIdIfEmpty();
    }

    // ─── Shell Notification ─────────────────────────────────────────────

    /// <summary>셸에 파일 연결 변경을 알립니다.</summary>
    private static void NotifyShellChange()
    {
        try
        {
            NativeMethods.SHChangeNotify(
                NativeMethods.SHCNE_ASSOCCHANGED,
                NativeMethods.SHCNF_IDLIST,
                IntPtr.Zero,
                IntPtr.Zero);
        }
        catch
        {
            // Ignore notification failures
        }
    }

    private static class NativeMethods
    {
        public const int SHCNE_ASSOCCHANGED = 0x08000000;
        public const int SHCNF_IDLIST = 0x0000;

        [System.Runtime.InteropServices.DllImport("shell32.dll")]
        public static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using SharpCompress.Archives;

namespace PicZipVu;

/// <summary>
/// ZIP/CBZ 및 RAR/CBR 아카이브 내 이미지 엔트리 열거, 디코딩, 관리를 지원하는 추상화 유틸리티 클래스입니다.
/// </summary>
public static class ArchiveImageHelper
{
    /// <summary>
    /// 지정된 파일 경로가 지원하는 아카이브(.zip, .cbz, .rar, .cbr)인지 검사합니다.
    /// </summary>
    public static bool IsArchiveFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return ImageFileHelper.IsArchiveFile(path);
    }

    /// <summary>
    /// 아카이브 파일 내 지원되는 이미지 엔트리 목록을 오름차순 정렬하여 반환합니다.
    /// </summary>
    public static List<string> GetImageEntries(string archivePath)
    {
        if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
        {
            return new List<string>();
        }

        if (ImageFileHelper.IsZipFile(archivePath))
        {
            return ZipImageHelper.GetImageEntries(archivePath);
        }

        if (ImageFileHelper.IsRarFile(archivePath))
        {
            return GetRarImageEntries(archivePath);
        }

        return new List<string>();
    }

    private static List<string> GetRarImageEntries(string rarPath)
    {
        var entries = new List<string>();
        try
        {
            using var archive = SharpCompress.Archives.Rar.RarArchive.OpenArchive(rarPath);
            foreach (var entry in archive.Entries)
            {
                if (!entry.IsDirectory && entry.Key != null && ImageFileHelper.IsSupportedImageExtension(Path.GetExtension(entry.Key)))
                {
                    entries.Add(entry.Key);
                }
            }
        }
        catch
        {
            // Ignore corrupted or encrypted archives
        }

        return entries.OrderBy(e => e, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// 이미 열려있는 RAR 아카이브 핸들에서 엔트리 데이터를 메모리 스트림으로 추출합니다.
    /// 호출자가 반환된 스트림을 dispose해야 합니다.
    /// </summary>
    private static MemoryStream? ExtractRarEntryStream(SharpCompress.Archives.Rar.IRarArchive archive, string entryName)
    {
        var entry = archive.Entries.FirstOrDefault(e => string.Equals(e.Key, entryName, StringComparison.OrdinalIgnoreCase));
        if (entry == null || entry.IsDirectory) return null;

        using var entryStream = entry.OpenEntryStream();
        var memoryStream = new MemoryStream();
        entryStream.CopyTo(memoryStream);
        memoryStream.Position = 0;
        return memoryStream;
    }

    /// <summary>
    /// 이미 열려있는 RAR 아카이브 핸들에서 이미지를 로드합니다. WI-03: 뷰어가 세션 동안 아카이브 핸들을
    /// 재사용할 때(<c>ImageViewerWindow.GetOrOpenRarArchive</c>) 매 엔트리마다 아카이브를 다시 여는 것을 피하기 위해 사용한다.
    /// </summary>
    public static ImageSource? LoadImageFromOpenRarArchive(SharpCompress.Archives.Rar.IRarArchive archive, string entryName, int decodePixelWidth = 0)
    {
        try
        {
            using var memoryStream = ExtractRarEntryStream(archive, entryName);
            if (memoryStream == null) return null;
            return ImageMagickHelper.LoadImageSourceFromStream(memoryStream, decodePixelWidth);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 아카이브 파일의 첫 번째 이미지 엔트리 이름을 반환합니다.
    /// </summary>
    public static string? GetFirstImageEntry(string archivePath)
    {
        var entries = GetImageEntries(archivePath);
        return entries.Count > 0 ? entries[0] : null;
    }

    /// <summary>
    /// 아카이브에서 지정된 엔트리의 이미지를 로드합니다.
    /// </summary>
    public static ImageSource? LoadImageFromArchive(string archivePath, string entryName, int decodePixelWidth = 0)
    {
        if (string.IsNullOrWhiteSpace(archivePath) || string.IsNullOrWhiteSpace(entryName))
            return null;

        if (ImageFileHelper.IsZipFile(archivePath))
        {
            return ZipImageHelper.LoadImageSourceFromZip(archivePath, entryName, decodePixelWidth);
        }

        if (ImageFileHelper.IsRarFile(archivePath))
        {
            return LoadImageFromRar(archivePath, entryName, decodePixelWidth);
        }

        return null;
    }

    private static ImageSource? LoadImageFromRar(string rarPath, string entryName, int decodePixelWidth)
    {
        try
        {
            using var archive = SharpCompress.Archives.Rar.RarArchive.OpenArchive(rarPath);
            return LoadImageFromOpenRarArchive(archive, entryName, decodePixelWidth);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 아카이브 파일의 첫 번째 이미지를 로드합니다.
    /// </summary>
    public static ImageSource? LoadFirstImageFromArchive(string archivePath, int decodePixelWidth = 0)
    {
        var entry = GetFirstImageEntry(archivePath);
        if (entry == null) return null;
        return LoadImageFromArchive(archivePath, entry, decodePixelWidth);
    }

    /// <summary>
    /// 아카이브 내 애니메이션 프레임 목록을 로드합니다.
    /// </summary>
    public static List<(ImageSource frame, int delayMs)>? LoadAnimationFramesFromArchive(string archivePath, string entryName)
    {
        if (string.IsNullOrWhiteSpace(archivePath) || string.IsNullOrWhiteSpace(entryName))
            return null;

        if (ImageFileHelper.IsZipFile(archivePath))
        {
            return ZipImageHelper.LoadAnimationFramesFromZip(archivePath, entryName);
        }

        if (ImageFileHelper.IsRarFile(archivePath))
        {
            return LoadAnimationFramesFromRar(archivePath, entryName);
        }

        return null;
    }

    private static List<(ImageSource frame, int delayMs)>? LoadAnimationFramesFromRar(string rarPath, string entryName)
    {
        try
        {
            using var archive = SharpCompress.Archives.Rar.RarArchive.OpenArchive(rarPath);
            using var memoryStream = ExtractRarEntryStream(archive, entryName);
            if (memoryStream == null) return null;

            return ImageMagickHelper.LoadAnimationFramesFromStream(memoryStream);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 아카이브 엔트리 이름에서 파일 이름만 추출합니다.
    /// </summary>
    public static string GetEntryFileName(string entryFullName)
    {
        return ZipImageHelper.GetEntryFileName(entryFullName);
    }

    /// <summary>
    /// 아카이브에서 엔트리를 삭제합니다. (ZIP만 지원, RAR은 쓰기가 금지되어 NotSupportedException을 발생시킵니다.)
    /// </summary>
    public static void RemoveEntryFromArchive(string archivePath, string entryName)
    {
        if (ImageFileHelper.IsRarFile(archivePath))
        {
            throw new NotSupportedException("RAR archives do not support modification (UnRAR license constraint).");
        }

        ZipImageHelper.RemoveEntryFromZip(archivePath, entryName);
    }
}

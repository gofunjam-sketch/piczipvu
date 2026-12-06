using System;
using System.IO;

namespace PicZipVu;

/// <summary>이미지 파일 및 ZIP 파일 확장자 검사 유틸리티를 제공합니다.</summary>
public static class ImageFileHelper
{
    /// <summary>파일 경로가 지원되는 이미지 파일(.jpg/.jpeg/.png/.gif/.bmp)인지 확인합니다.</summary>
    /// <param name="path">검사할 파일 경로입니다.</param>
    /// <returns>지원되는 이미지 파일이면 true입니다.</returns>
    public static bool IsSupportedImageFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".gif" || ext == ".bmp"
            || ext == ".webp" || ext == ".avif";
    }

    /// <summary>파일 경로가 ZIP/CBZ 파일인지 확인합니다.</summary>
    /// <param name="path">검사할 파일 경로입니다.</param>
    /// <returns>ZIP 또는 CBZ 파일이면 true입니다.</returns>
    public static bool IsZipFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string ext = Path.GetExtension(path);
        return ".zip".Equals(ext, StringComparison.OrdinalIgnoreCase) || ".cbz".Equals(ext, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>파일 경로가 RAR/CBR 파일인지 확인합니다.</summary>
    /// <param name="path">검사할 파일 경로입니다.</param>
    /// <returns>RAR 또는 CBR 파일이면 true입니다.</returns>
    public static bool IsRarFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string ext = Path.GetExtension(path);
        return ".rar".Equals(ext, StringComparison.OrdinalIgnoreCase) || ".cbr".Equals(ext, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>파일 경로가 지원되는 아카이브(ZIP/CBZ/RAR/CBR) 파일인지 확인합니다.</summary>
    /// <param name="path">검사할 파일 경로입니다.</param>
    /// <returns>아카이브 파일이면 true입니다.</returns>
    public static bool IsArchiveFile(string path)
    {
        return IsZipFile(path) || IsRarFile(path);
    }

    /// <summary>확장자가 지원되는 이미지 확장자인지 확인합니다.</summary>
    /// <param name="ext">확장자(".jpg" 또는 "jpg" 형식)입니다.</param>
    /// <returns>지원되는 이미지 확장자이면 true입니다.</returns>
    public static bool IsSupportedImageExtension(string ext)
    {
        if (string.IsNullOrWhiteSpace(ext)) return false;
        ext = ext.StartsWith('.') ? ext.ToLowerInvariant() : "." + ext.ToLowerInvariant();
        return ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".gif" || ext == ".bmp"
            || ext == ".webp" || ext == ".avif";
    }
}


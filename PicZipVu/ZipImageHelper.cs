using System.IO;
using System.IO.Compression;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PicZipVu;

/// <summary>ZIP 파일 내 이미지 엔트리 읽기, 로드, 제거 기능을 제공합니다.</summary>
public static class ZipImageHelper
{
    /// <summary>ZIP 파일 내 이미지 엔트리 목록을 가져옵니다.</summary>
    /// <param name="zipPath">ZIP 파일 경로입니다.</param>
    /// <returns>이미지 엔트리 전체 이름 목록입니다. 실패 시 빈 목록을 반환합니다.</returns>
    public static List<string> GetImageEntries(string zipPath)
    {
        var entries = new List<string>();
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            foreach (var entry in archive.Entries)
            {
                if (ImageFileHelper.IsSupportedImageExtension(Path.GetExtension(entry.FullName)))
                {
                    entries.Add(entry.FullName);
                }
            }
        }
        catch
        {
            // Ignore corrupted/inaccessible zips
        }

        return entries.OrderBy(e => e, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>ZIP 파일의 첫 번째 이미지 엔트리 이름을 반환합니다.</summary>
    /// <param name="zipPath">ZIP 파일 경로입니다.</param>
    /// <returns>첫 번째 이미지 엔트리 이름, 없으면 null입니다.</returns>
    public static string? GetFirstImageEntry(string zipPath)
    {
        var entries = GetImageEntries(zipPath);
        return entries.Count > 0 ? entries[0] : null;
    }

    /// <summary>ZIP 파일에서 지정한 엔트리의 이미지를 로드합니다.</summary>
    /// <param name="zipPath">ZIP 파일 경로입니다.</param>
    /// <param name="entryName">로드할 엔트리 이름입니다.</param>
    /// <returns>ImageSource 객체, 실패 시 null입니다.</returns>
    public static ImageSource? LoadImageFromZip(string zipPath, string entryName)
    {
        return LoadImageSourceFromZip(zipPath, entryName, 0);
    }

    /// <summary>ZIP 파일에서 지정한 엔트리의 이미지를 지정된 디코딩 너비로 로드합니다.</summary>
    /// <param name="zipPath">ZIP 파일 경로입니다.</param>
    /// <param name="entryName">로드할 엔트리 이름입니다.</param>
    /// <param name="decodePixelWidth">디코딩 픽셀 너비 (0이면 원본 크기).</param>
    /// <returns>ImageSource 객체, 실패 시 null입니다.</returns>
    public static ImageSource? LoadImageSourceFromZip(string zipPath, string entryName, int decodePixelWidth)
    {
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var zipEntry = archive.GetEntry(entryName);
            if (zipEntry == null) return null;

            using var entryStream = zipEntry.Open();
            var memoryStream = new MemoryStream();
            entryStream.CopyTo(memoryStream);
            memoryStream.Position = 0;

            return ImageMagickHelper.LoadImageSourceFromStream(memoryStream, decodePixelWidth);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>열려 있는 ZipArchive 객체에서 지정한 엔트리의 이미지를 로드합니다.</summary>
    /// <param name="archive">열려 있는 ZipArchive 객체입니다.</param>
    /// <param name="entryName">로드할 엔트리 이름입니다.</param>
    /// <param name="decodePixelWidth">디코딩 픽셀 너비 (0이면 원본 크기).</param>
    /// <returns>ImageSource 객체, 실패 시 null입니다.</returns>
    public static ImageSource? LoadImageSourceFromZipArchive(ZipArchive archive, string entryName, int decodePixelWidth = 0)
    {
        try
        {
            var zipEntry = archive.GetEntry(entryName);
            if (zipEntry == null) return null;

            using var entryStream = zipEntry.Open();
            var memoryStream = new MemoryStream();
            entryStream.CopyTo(memoryStream);
            memoryStream.Position = 0;

            return ImageMagickHelper.LoadImageSourceFromStream(memoryStream, decodePixelWidth);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>ZIP 파일의 첫 번째 이미지를 로드합니다.</summary>
    /// <param name="zipPath">ZIP 파일 경로입니다.</param>
    /// <param name="decodePixelWidth">디코딩 픽셀 너비 (0이면 원본 크기). 기본값 0입니다.</param>
    /// <returns>ImageSource 객체, 실패 시 null입니다.</returns>
    public static ImageSource? LoadFirstImageFromZip(string zipPath, int decodePixelWidth = 0)
    {
        var entry = GetFirstImageEntry(zipPath);
        if (entry == null) return null;
        return LoadImageSourceFromZip(zipPath, entry, decodePixelWidth);
    }

    /// <summary>ZIP 파일 내 애니메이션 이미지 엔트리의 프레임 목록을 로드합니다.</summary>
    public static List<(ImageSource frame, int delayMs)>? LoadAnimationFramesFromZip(string zipPath, string entryName)
    {
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var zipEntry = archive.GetEntry(entryName);
            if (zipEntry == null) return null;

            using var entryStream = zipEntry.Open();
            var memoryStream = new MemoryStream();
            entryStream.CopyTo(memoryStream);
            memoryStream.Position = 0;

            return ImageMagickHelper.LoadAnimationFramesFromStream(memoryStream);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>ZIP 엔트리 전체 이름에서 파일 이름만 추출합니다.</summary>
    /// <param name="entryFullName">ZIP 엔트리 전체 경로 이름입니다.</param>
    /// <returns>파일 이름 부분입니다.</returns>
    public static string GetEntryFileName(string entryFullName)
    {
        // Zip entries use forward slashes as path separators
        var name = entryFullName.Replace('/', Path.DirectorySeparatorChar);
        return Path.GetFileName(name);
    }

    /// <summary>ZIP 파일에서 지정된 엔트리를 제거합니다.
    /// 새 ZIP 파일을 생성하여 교체하는 방식으로 동작합니다. 호출자는 대상 ZIP 파일을 여는 다른
    /// 핸들(예: 뷰어가 세션 동안 재사용하는 ZipArchive)을 미리 닫아야 한다 — 열려 있으면 파일
    /// 교체(File.Delete+File.Move)가 공유 위반으로 실패한다.</summary>
    /// <param name="zipPath">ZIP 파일 경로입니다.</param>
    /// <param name="entryName">제거할 엔트리 이름입니다.</param>
    /// <exception cref="Exception">ZIP 파일 처리 중 오류가 발생한 경우 throw됩니다.</exception>
    public static void RemoveEntryFromZip(string zipPath, string entryName)
    {
        // .NET's ZipArchive does not support in-place removal.
        // Create a new zip excluding the target entry, then replace the original.
        var tempPath = zipPath + ".tmp";
        try
        {
            using (var archive = ZipFile.OpenRead(zipPath))
            using (var newArchive = ZipFile.Open(tempPath, ZipArchiveMode.Create))
            {
                foreach (var entry in archive.Entries)
                {
                    if (string.Equals(entry.FullName, entryName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    using var srcStream = entry.Open();
                    var newEntry = newArchive.CreateEntry(entry.FullName);
                    using var dstStream = newEntry.Open();
                    srcStream.CopyTo(dstStream);
                }
            }

            File.Delete(zipPath);
            File.Move(tempPath, zipPath);
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
            throw;
        }
    }
}
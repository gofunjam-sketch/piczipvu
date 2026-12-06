using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;

namespace PicZipVu;

/// <summary>Magick.NET을 사용하여 WebP/AVIF 등 WPF 네이티브 미지원 포맷의 이미지를 로드합니다.</summary>
public static class ImageMagickHelper
{
    /// <summary>파일에서 이미지를 로드합니다. 기존 포맷은 WPF 네이티브, WebP/AVIF는 Magick.NET fallback을 사용합니다.</summary>
    public static ImageSource? LoadImageSource(string path)
    {
        if (!File.Exists(path)) return null;

        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (IsNativeWpfFormat(ext))
        {
            var native = TryLoadNativeBitmapImage(path);
            if (native != null) return native;
        }

        return LoadWithMagick(path, decodePixelWidth: 0);
    }

    /// <summary>파일에서 DecodePixelWidth 지정하여 이미지를 로드합니다.</summary>
    public static ImageSource? LoadImageSource(string path, int decodePixelWidth)
    {
        if (!File.Exists(path)) return null;

        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (IsNativeWpfFormat(ext))
        {
            var native = TryLoadNativeBitmapImage(path, decodePixelWidth);
            if (native != null) return native;
        }

        return LoadWithMagick(path, decodePixelWidth);
    }

    /// <summary>스트림에서 이미지를 로드합니다.</summary>
    public static ImageSource? LoadImageSourceFromStream(Stream stream)
    {
        return LoadImageSourceFromStream(stream, decodePixelWidth: 0);
    }

    /// <summary>스트림에서 DecodePixelWidth 지정하여 이미지를 로드합니다.</summary>
    public static ImageSource? LoadImageSourceFromStream(Stream stream, int decodePixelWidth)
    {
        if (stream == null || stream.Length == 0) return null;

        var native = TryLoadNativeFromStream(stream, decodePixelWidth);
        if (native != null) return native;

        stream.Position = 0;
        return LoadWithMagick(stream, decodePixelWidth);
    }

    /// <summary>지원되는 모든 이미지 확장자 목록을 반환합니다.</summary>
    public static HashSet<string> GetSupportedExtensions()
    {
        return new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".gif", ".bmp",
            ".tiff", ".tif",
            ".webp", ".avif"
        };
    }

    /// <summary>Magick.NET을 사용해 EXIF Orientation을 자동 적용하여 이미지를 로드합니다.
    /// JPEG 파일의 경우 네이티브 WPF 로더가 EXIF Orientation을 무시하므로 Magick.NET을 우선 사용합니다.</summary>
    public static ImageSource? LoadImageSourceAutoRotate(string path)
    {
        if (!File.Exists(path)) return null;
        return LoadWithMagick(path, decodePixelWidth: 0);
    }

    /// <summary>Magick.NET을 사용해 EXIF Orientation을 자동 적용하여 스트림에서 이미지를 로드합니다.</summary>
    public static ImageSource? LoadImageSourceFromStreamAutoRotate(Stream stream)
    {
        if (stream == null || stream.Length == 0) return null;
        return LoadWithMagick(stream, decodePixelWidth: 0);
    }

    /// <summary>지정된 각도(90의 배수)로 이미지를 회전하여 저장합니다.
    /// JPEG 파일의 경우 EXIF Orientation을 업데이트하여 무손실 회전을 시도하고,
    /// 실패 시 이미지 데이터를 회전하여 저장합니다.</summary>
    /// <param name="path">원본 파일 경로</param>
    /// <param name="degrees">회전 각도 (90, 180, 270)</param>
    /// <returns>성공 여부</returns>
    public static bool RotateAndSave(string path, int degrees)
    {
        try
        {
            using var image = new MagickImage(path);

            // EXIF Orientation 기반으로 자동 회전 먼저 적용
            image.AutoOrient();

            // 요청된 각도로 회전
            image.Rotate(degrees);

            // JPEG의 경우 EXIF Orientation 재설정 후 원본 포맷 유지하여 저장
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".jpg" || ext == ".jpeg")
            {
                // Clear orientation since we've physically rotated the pixels
                image.SetAttribute("exif:Orientation", "1");
            }

            // Quality 유지
            if (ext == ".jpg" || ext == ".jpeg")
            {
                image.Quality = 95;
            }

            image.Write(path);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>이미지를 지정된 픽셀 크기로 리사이즈하여 다른 경로에 저장합니다.
    /// targetWidth/targetHeight 중 하나를 0으로 주면 나머지 값 기준으로 원본 비율을 유지해 계산합니다
    /// (ImageMagick의 표준 geometry 규칙). 둘 다 0이 아니면 그 박스 안에 비율을 유지한 채 맞춥니다
    /// (넘치지 않게 축소/확대 — 박스를 꽉 채우려고 잘라내거나 늘리지 않습니다).</summary>
    /// <param name="sourcePath">원본 파일 경로입니다.</param>
    /// <param name="destPath">저장할 파일 경로입니다. 확장자에 따라 저장 포맷이 결정됩니다.</param>
    /// <param name="targetWidth">목표 너비(px). 0이면 targetHeight 기준으로 비율 계산.</param>
    /// <param name="targetHeight">목표 높이(px). 0이면 targetWidth 기준으로 비율 계산.</param>
    /// <returns>성공 여부</returns>
    public static bool ResizeAndSave(string sourcePath, string destPath, uint targetWidth, uint targetHeight)
    {
        try
        {
            using var image = new MagickImage(sourcePath);
            image.AutoOrient();
            ApplyJpegQuality(image, destPath);
            image.Resize(targetWidth, targetHeight);
            WriteToPath(image, destPath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>이미지를 지정된 퍼센트 비율로 리사이즈하여 다른 경로에 저장합니다. 가로/세로 모두 같은
    /// 비율로 축소/확대되므로 원본 비율이 항상 유지됩니다.</summary>
    /// <param name="sourcePath">원본 파일 경로입니다.</param>
    /// <param name="destPath">저장할 파일 경로입니다.</param>
    /// <param name="percentage">적용할 비율(예: 50%면 new Percentage(50)).</param>
    /// <returns>성공 여부</returns>
    public static bool ResizeAndSave(string sourcePath, string destPath, Percentage percentage)
    {
        try
        {
            using var image = new MagickImage(sourcePath);
            image.AutoOrient();
            ApplyJpegQuality(image, destPath);
            image.Resize(percentage);
            WriteToPath(image, destPath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>이미지를 PNG 또는 JPEG로 변환하여 다른 경로에 저장합니다. 원본은 건드리지 않습니다.
    /// JPEG는 투명도를 표현할 수 없으므로 투명 영역을 흰색으로 합성해 저장합니다(그대로 쓰면 검은 배경이 됩니다).</summary>
    /// <param name="sourcePath">원본 파일 경로입니다.</param>
    /// <param name="destPath">저장할 파일 경로입니다. 확장자가 대상 포맷과 맞아야 합니다.</param>
    /// <param name="format">대상 포맷입니다.</param>
    /// <param name="jpegQuality">JPEG 품질(1~100). PNG에서는 무시됩니다.</param>
    /// <returns>성공 여부</returns>
    public static bool ConvertAndSave(string sourcePath, string destPath, ConvertTargetFormat format, uint jpegQuality)
    {
        try
        {
            using var image = new MagickImage(sourcePath);
            image.AutoOrient();
            if (format == ConvertTargetFormat.Jpeg)
            {
                image.BackgroundColor = MagickColors.White;
                image.Alpha(AlphaOption.Remove);
                image.Quality = Math.Clamp(jpegQuality, 1u, 100u);
            }
            WriteToPath(image, destPath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static readonly string[] TagProfileNames = { "exif", "xmp", "iptc" };

    /// <summary>이미지에서 EXIF/XMP/IPTC 프로필과 텍스트 태그(PNG tEXt/iTXt, WD14·Stable Diffusion의
    /// parameters 등)를 모두 지워 destPath에 저장합니다. ICC 색상 프로필은 색이 달라지므로 남깁니다.
    /// 지울 것이 없으면 다시 인코딩하지 않고(JPEG 화질 손실 방지) 그대로 복사합니다.
    /// sourcePath와 destPath가 같으면 임시 파일에 쓴 뒤 바꿔치기해, 쓰다 실패해도 원본이 깨지지 않습니다.</summary>
    /// <returns>성공 여부</returns>
    public static bool RemoveTagsAndSave(string sourcePath, string destPath)
    {
        var tempPath = destPath + ".tmp";
        try
        {
            using var image = new MagickImage(sourcePath);
            // ':'가 든 이름은 exif:*, png:* 같은 파생 값이라 파일에 쓰이지 않는다. 텍스트 태그만 남도록 거른다.
            var attributes = image.AttributeNames.Where(n => !n.Contains(':')).ToList();
            var profiles = image.ProfileNames
                .Where(n => TagProfileNames.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();

            var dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            if (attributes.Count == 0 && profiles.Count == 0)
            {
                if (!string.Equals(sourcePath, destPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(sourcePath, destPath);
                }
                return true;
            }

            // EXIF를 지우면 회전 정보가 사라지므로, 먼저 픽셀에 반영해 둔다.
            image.AutoOrient();
            foreach (var name in attributes) image.RemoveAttribute(name);
            foreach (var name in profiles) image.RemoveProfile(name);

            image.Write(tempPath, image.Format);
            File.Move(tempPath, destPath, overwrite: true);
            return true;
        }
        catch
        {
            try { File.Delete(tempPath); } catch { }
            return false;
        }
    }

    /// <summary>JPEG로 저장될 경우 회전 저장(RotateAndSave)과 동일한 품질(95)을 적용합니다.</summary>
    private static void ApplyJpegQuality(MagickImage image, string destPath)
    {
        var ext = Path.GetExtension(destPath).ToLowerInvariant();
        if (ext == ".jpg" || ext == ".jpeg")
        {
            image.Quality = 95;
        }
    }

    private static void WriteToPath(MagickImage image, string destPath)
    {
        var dir = Path.GetDirectoryName(destPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        image.Write(destPath);
    }

    /// <summary>스트림에서 이미지를 회전하여 MemoryStream으로 반환합니다.
    /// ZIP 파일 내 이미지 등 파일 시스템에 직접 쓸 수 없는 경우 사용합니다.</summary>
    public static MemoryStream? RotateImageInStream(Stream inputStream, int degrees)
    {
        try
        {
            using var image = new MagickImage(inputStream);
            image.AutoOrient();
            image.Rotate(degrees);
            var ms = new MemoryStream();
            image.Write(ms, MagickFormat.Png);
            ms.Position = 0;
            return ms;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>파일의 EXIF Orientation 값을 읽습니다. 없으면 0을 반환합니다.</summary>
    public static int GetExifOrientation(string path)
    {
        try
        {
            using var image = new MagickImage(path);
            var orientation = image.GetAttribute("exif:Orientation");
            if (!string.IsNullOrEmpty(orientation) && int.TryParse(orientation, out var value))
            {
                return value;
            }
        }
        catch { }
        return 0;
    }

    /// <summary>EXIF Orientation 값에 따라 이미지를 자동 회전하여 새 ImageSource를 반환합니다.</summary>
    public static ImageSource? AutoOrientImageSource(string path)
    {
        try
        {
            using var image = new MagickImage(path);
            image.AutoOrient();
            return MagickImageToBitmapSource(image);
        }
        catch
        {
            return null;
        }
    }

    private static bool IsNativeWpfFormat(string ext)
    {
        return ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".gif" || ext == ".bmp"
            || ext == ".tiff" || ext == ".tif";
    }

    private static BitmapImage? TryLoadNativeBitmapImage(string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
            }
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapImage? TryLoadNativeBitmapImage(string path, int decodePixelWidth)
    {
        if (decodePixelWidth <= 0) return TryLoadNativeBitmapImage(path);
        try
        {
            var bitmap = new BitmapImage();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = decodePixelWidth;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
            }
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapImage? TryLoadNativeFromStream(Stream stream, int decodePixelWidth)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            if (decodePixelWidth > 0)
            {
                bitmap.DecodePixelWidth = decodePixelWidth;
            }
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? LoadWithMagick(string path, int decodePixelWidth)
    {
        try
        {
            using var image = new MagickImage(path);
            // EXIF Orientation 자동 적용
            image.AutoOrient();
            if (decodePixelWidth > 0 && image.Width > decodePixelWidth)
            {
                image.Resize((uint)decodePixelWidth, 0);
            }
            return MagickImageToBitmapSource(image);
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? LoadWithMagick(Stream stream, int decodePixelWidth)
    {
        try
        {
            using var image = new MagickImage(stream);
            // EXIF Orientation 자동 적용
            image.AutoOrient();
            if (decodePixelWidth > 0 && image.Width > decodePixelWidth)
            {
                image.Resize((uint)decodePixelWidth, 0);
            }
            return MagickImageToBitmapSource(image);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>파일에서 이미지를 로드하고 AutoOrient + 지정 각도 회전하여 ImageSource로 반환합니다. 저장은 하지 않습니다.</summary>
    public static ImageSource? LoadRotatedImageSource(string path, int angleDegrees)
    {
        try
        {
            using var image = new MagickImage(path);
            image.AutoOrient();
            if (angleDegrees != 0)
                image.Rotate(angleDegrees);
            return MagickImageToBitmapSource(image);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>애니메이션 이미지(GIF, WebP 등)의 프레임 목록을 로드합니다.</summary>
    public static List<(ImageSource frame, int delayMs)>? LoadAnimationFrames(string path)
    {
        try
        {
            using (var collection = new MagickImageCollection(path))
            {
                return GetFramesFromCollection(collection);
            }
        }
        catch
        {
            return null;
        }
    }

    /// <summary>스트림에서 애니메이션 이미지의 프레임 목록을 로드합니다.</summary>
    public static List<(ImageSource frame, int delayMs)>? LoadAnimationFramesFromStream(Stream stream)
    {
        try
        {
            using (var collection = new MagickImageCollection(stream))
            {
                return GetFramesFromCollection(collection);
            }
        }
        catch
        {
            return null;
        }
    }

    private static List<(ImageSource frame, int delayMs)>? GetFramesFromCollection(MagickImageCollection collection)
    {
        if (collection.Count == 0) return null;

        var frames = new List<(ImageSource frame, int delayMs)>();

        // Coalesce frames to handle transparency and disposal methods correctly
        collection.Coalesce();

        foreach (var image in collection)
        {
            // image.AnimationDelay is in 1/100ths of a second
            int delay = (int)image.AnimationDelay * 10;
            if (delay <= 0) delay = 100; // Default 100ms

            frames.Add((MagickImageToBitmapSource((MagickImage)image), delay));
        }

        return frames;
    }

    /// <summary>MagickImage를 WPF WriteableBitmap으로 변환합니다.</summary>
    public static WriteableBitmap MagickImageToBitmapSource(MagickImage image)
    {
        int width = (int)image.Width;
        int height = (int)image.Height;
        int stride = width * 4; // BGRA = 4 bytes per pixel

        var pixelData = new byte[height * stride];
        using (var pixels = image.GetPixels())
        {
            var mapped = pixels.ToByteArray(PixelMapping.BGRA);
            if (mapped != null)
            {
                pixelData = mapped;
            }
        }

        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixelData, stride, 0);
        bitmap.Freeze();
        return bitmap;
    }
}
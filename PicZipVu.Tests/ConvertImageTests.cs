using ImageMagick;

namespace PicZipVu.Tests;

/// <summary>이미지 포맷 변환(ImageConvertNaming, ImageMagickHelper.ConvertAndSave)을 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class ConvertImageTests
{
    private string _dir = string.Empty;

    [TestInitialize]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "piczipvu_convert_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    [TestCleanup]
    public void TearDown()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string CreateImage(string fileName, MagickColor color, uint width = 8, uint height = 4)
    {
        var path = Path.Combine(_dir, fileName);
        using var image = new MagickImage(color, width, height);
        image.Write(path);
        return path;
    }

    // ─── 파일명 규칙 ─────────────────────────────────────────────────

    [TestMethod]
    public void BuildOutputFileName_ReplacesExtensionWithTargetFormat()
    {
        Assert.AreEqual("photo.png", ImageConvertNaming.BuildOutputFileName("photo.jpg", ConvertTargetFormat.Png));
        Assert.AreEqual("photo.jpg", ImageConvertNaming.BuildOutputFileName("photo.webp", ConvertTargetFormat.Jpeg));
        Assert.AreEqual("a.b.jpg", ImageConvertNaming.BuildOutputFileName("a.b.png", ConvertTargetFormat.Jpeg));
    }

    [TestMethod]
    public void IsAlreadyTargetFormat_TreatsJpegAndJpgAsSame_CaseInsensitive()
    {
        Assert.IsTrue(ImageConvertNaming.IsAlreadyTargetFormat(@"C:\a\x.JPEG", ConvertTargetFormat.Jpeg));
        Assert.IsTrue(ImageConvertNaming.IsAlreadyTargetFormat(@"C:\a\x.jpg", ConvertTargetFormat.Jpeg));
        Assert.IsTrue(ImageConvertNaming.IsAlreadyTargetFormat(@"C:\a\x.PNG", ConvertTargetFormat.Png));
        Assert.IsFalse(ImageConvertNaming.IsAlreadyTargetFormat(@"C:\a\x.png", ConvertTargetFormat.Jpeg));
        Assert.IsFalse(ImageConvertNaming.IsAlreadyTargetFormat(@"C:\a\x.jpg", ConvertTargetFormat.Png));
    }

    [TestMethod]
    public void GetUniqueDestinationPath_ExistingFile_AddsCounter()
    {
        File.WriteAllText(Path.Combine(_dir, "a.png"), "x");
        File.WriteAllText(Path.Combine(_dir, "a (2).png"), "x");

        var result = ImageConvertNaming.GetUniqueDestinationPath(_dir, "a.png");

        Assert.AreEqual(Path.Combine(_dir, "a (3).png"), result);
    }

    [TestMethod]
    public void GetUniqueDestinationPath_ReservedInSameBatch_AvoidsCollision()
    {
        // 같은 폴더의 a.jpg와 a.bmp를 한꺼번에 PNG로 바꾸면 둘 다 a.png가 되는 경우.
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var first = ImageConvertNaming.GetUniqueDestinationPath(_dir, "a.png", reserved);
        reserved.Add(first);
        var second = ImageConvertNaming.GetUniqueDestinationPath(_dir, "a.png", reserved);

        Assert.AreEqual(Path.Combine(_dir, "a.png"), first);
        Assert.AreEqual(Path.Combine(_dir, "a (2).png"), second);
    }

    // ─── 변환 ────────────────────────────────────────────────────────

    [TestMethod]
    public void ConvertAndSave_JpgToPng_WritesPngAndKeepsSource()
    {
        var source = CreateImage("src.jpg", MagickColors.Red);
        var dest = Path.Combine(_dir, "out.png");

        var ok = ImageMagickHelper.ConvertAndSave(source, dest, ConvertTargetFormat.Png, 95);

        Assert.IsTrue(ok);
        Assert.IsTrue(File.Exists(source), "원본은 보존되어야 한다.");
        using var result = new MagickImage(dest);
        Assert.AreEqual(MagickFormat.Png, result.Format);
        Assert.AreEqual(8u, result.Width);
        Assert.AreEqual(4u, result.Height);
    }

    [TestMethod]
    public void ConvertAndSave_PngToJpg_WritesJpeg()
    {
        var source = CreateImage("src.png", MagickColors.Blue);
        var dest = Path.Combine(_dir, "out.jpg");

        var ok = ImageMagickHelper.ConvertAndSave(source, dest, ConvertTargetFormat.Jpeg, 80);

        Assert.IsTrue(ok);
        using var result = new MagickImage(dest);
        Assert.AreEqual(MagickFormat.Jpeg, result.Format);
    }

    [TestMethod]
    public void ConvertAndSave_TransparentPngToJpg_FlattensOntoWhite()
    {
        // 투명 PNG를 JPG로 바꿀 때 투명 영역이 검은색이 되면 안 된다 — 흰색으로 합성되어야 한다.
        var source = Path.Combine(_dir, "transparent.png");
        using (var image = new MagickImage(MagickColors.Transparent, 8, 8))
        {
            image.Write(source);
        }
        var dest = Path.Combine(_dir, "flat.jpg");

        var ok = ImageMagickHelper.ConvertAndSave(source, dest, ConvertTargetFormat.Jpeg, 95);

        Assert.IsTrue(ok);
        using var result = new MagickImage(dest);
        using var pixels = result.GetPixels();
        var pixel = pixels.GetPixel(4, 4).ToColor()!;
        Assert.IsTrue(IsNearWhite(pixel), $"투명 영역이 흰색이어야 하는데 {pixel} 였다.");
    }

    private static bool IsNearWhite(IMagickColor<byte> c)
    {
        // Magick.NET-Q8이라 채널이 8비트다. JPEG 손실 압축을 감안해 255 대신 250 이상을 흰색으로 본다.
        const int threshold = 250;
        return c.R >= threshold && c.G >= threshold && c.B >= threshold;
    }

    [TestMethod]
    public void ConvertAndSave_InvalidSource_ReturnsFalse()
    {
        var ok = ImageMagickHelper.ConvertAndSave(
            Path.Combine(_dir, "missing.jpg"), Path.Combine(_dir, "out.png"), ConvertTargetFormat.Png, 95);

        Assert.IsFalse(ok);
        Assert.IsFalse(File.Exists(Path.Combine(_dir, "out.png")));
    }
}

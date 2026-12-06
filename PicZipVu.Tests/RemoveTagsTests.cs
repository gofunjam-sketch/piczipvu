using ImageMagick;

namespace PicZipVu.Tests;

/// <summary>ImageMagickHelper.RemoveTagsAndSave(WD14/PNG 텍스트/EXIF 일괄 제거)를 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class RemoveTagsTests
{
    private string _dir = string.Empty;

    [TestInitialize]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "piczipvu_tags_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    [TestCleanup]
    public void TearDown()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string CreatePng(string name, string? parameters = null, string? comment = null)
    {
        var path = Path.Combine(_dir, name);
        using var image = new MagickImage(MagickColors.Red, 8, 4);
        if (parameters != null) image.SetAttribute("parameters", parameters);
        if (comment != null) image.SetAttribute("Comment", comment);
        image.Write(path);
        return path;
    }

    [TestMethod]
    public void RemoveTagsAndSave_PngTextChunks_AreRemoved()
    {
        var source = CreatePng("a.png", parameters: "1girl, solo", comment: "wd14");
        using (var check = new MagickImage(source))
        {
            Assert.AreEqual("1girl, solo", check.GetAttribute("parameters"), "전제: 원본에 텍스트 청크가 있어야 한다.");
        }
        var dest = Path.Combine(_dir, "out", "a.png");

        Assert.IsTrue(ImageMagickHelper.RemoveTagsAndSave(source, dest));

        using var result = new MagickImage(dest);
        Assert.IsNull(result.GetAttribute("parameters"));
        Assert.IsNull(result.GetAttribute("Comment"));
        Assert.AreEqual(8u, result.Width);
        Assert.IsTrue(File.Exists(source), "복사 모드에서 원본은 보존되어야 한다.");
        Assert.AreEqual("1girl, solo", new MagickImage(source).GetAttribute("parameters"));
    }

    [TestMethod]
    public void RemoveTagsAndSave_JpegExif_IsRemoved()
    {
        var source = Path.Combine(_dir, "a.jpg");
        using (var image = new MagickImage(MagickColors.Blue, 8, 4))
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Software, "secret-tool");
            image.SetProfile(exif);
            image.Write(source);
        }
        using (var check = new MagickImage(source))
        {
            Assert.IsNotNull(check.GetExifProfile(), "전제: 원본에 EXIF가 있어야 한다.");
        }
        var dest = Path.Combine(_dir, "out.jpg");

        Assert.IsTrue(ImageMagickHelper.RemoveTagsAndSave(source, dest));

        using var result = new MagickImage(dest);
        Assert.IsNull(result.GetExifProfile());
    }

    [TestMethod]
    public void RemoveTagsAndSave_InPlace_OverwritesSourceAndLeavesNoTempFile()
    {
        var source = CreatePng("a.png", parameters: "tags");

        Assert.IsTrue(ImageMagickHelper.RemoveTagsAndSave(source, source));

        using var result = new MagickImage(source);
        Assert.IsNull(result.GetAttribute("parameters"));
        Assert.IsFalse(File.Exists(source + ".tmp"));
    }

    [TestMethod]
    public void RemoveTagsAndSave_NoTags_CopiesBytesUnchanged()
    {
        var source = CreatePng("plain.png");
        var dest = Path.Combine(_dir, "copy.png");

        Assert.IsTrue(ImageMagickHelper.RemoveTagsAndSave(source, dest));

        CollectionAssert.AreEqual(File.ReadAllBytes(source), File.ReadAllBytes(dest),
            "태그가 없으면 다시 인코딩하지 않고 그대로 복사해야 한다(JPEG 화질 손실 방지).");
    }

    [TestMethod]
    public void RemoveTagsAndSave_InvalidSource_ReturnsFalseAndKeepsNoTemp()
    {
        var dest = Path.Combine(_dir, "out.png");

        Assert.IsFalse(ImageMagickHelper.RemoveTagsAndSave(Path.Combine(_dir, "missing.png"), dest));
        Assert.IsFalse(File.Exists(dest));
        Assert.IsFalse(File.Exists(dest + ".tmp"));
    }
}



namespace PicZipVu.Tests;

/// <summary>ImageFileHelper 유틸리티 메서드를 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class ImageFileHelperTests
{
    [TestMethod]
    public void IsSupportedImageFile_KnownImageExtensions_ReturnsTrue()
    {
        string[] paths =
        {
            @"C:\images\photo.jpg",
            @"C:\images\photo.jpeg",
            @"C:\images\photo.png",
            @"C:\images\photo.gif",
            @"C:\images\photo.bmp",
            @"C:\images\PHOTO.PNG",
            @"C:\images\photo.webp",
            @"C:\images\photo.avif"
        };

        foreach (var path in paths)
        {
            Assert.IsTrue(ImageFileHelper.IsSupportedImageFile(path), $"Expected '{path}' to be supported.");
        }
    }

    [TestMethod]
    public void IsSupportedImageFile_UnknownExtension_ReturnsFalse()
    {
        Assert.IsFalse(ImageFileHelper.IsSupportedImageFile(@"C:\images\document.txt"));
    }

    [TestMethod]
    public void IsSupportedImageFile_NullOrWhitespace_ReturnsFalse()
    {
        Assert.IsFalse(ImageFileHelper.IsSupportedImageFile(null!));
        Assert.IsFalse(ImageFileHelper.IsSupportedImageFile(string.Empty));
        Assert.IsFalse(ImageFileHelper.IsSupportedImageFile(" "));
    }

    [TestMethod]
    public void IsZipFile_ZipExtension_ReturnsTrue()
    {
        Assert.IsTrue(ImageFileHelper.IsZipFile(@"C:\archive\test.zip"));
    }

    [TestMethod]
    public void IsZipFile_UpperCaseExtension_ReturnsTrue()
    {
        Assert.IsTrue(ImageFileHelper.IsZipFile(@"C:\archive\TEST.ZIP"));
    }

    [TestMethod]
    public void IsZipFile_NonZipExtension_ReturnsFalse()
    {
        Assert.IsFalse(ImageFileHelper.IsZipFile(@"C:\archive\test.jpg"));
        Assert.IsFalse(ImageFileHelper.IsZipFile(@"C:\archive\test.rar"));
        Assert.IsFalse(ImageFileHelper.IsZipFile(@"C:\archive\test.7z"));
    }

    [TestMethod]
    public void IsZipFile_NullOrWhitespace_ReturnsFalse()
    {
        Assert.IsFalse(ImageFileHelper.IsZipFile(null!));
        Assert.IsFalse(ImageFileHelper.IsZipFile(string.Empty));
        Assert.IsFalse(ImageFileHelper.IsZipFile(" "));
    }

    [TestMethod]
    public void IsSupportedImageExtension_WithDotPrefix_ReturnsTrue()
    {
        Assert.IsTrue(ImageFileHelper.IsSupportedImageExtension(".jpg"));
        Assert.IsTrue(ImageFileHelper.IsSupportedImageExtension(".jpeg"));
        Assert.IsTrue(ImageFileHelper.IsSupportedImageExtension(".png"));
        Assert.IsTrue(ImageFileHelper.IsSupportedImageExtension(".gif"));
        Assert.IsTrue(ImageFileHelper.IsSupportedImageExtension(".bmp"));
        Assert.IsTrue(ImageFileHelper.IsSupportedImageExtension(".webp"));
        Assert.IsTrue(ImageFileHelper.IsSupportedImageExtension(".avif"));
    }

    [TestMethod]
    public void IsSupportedImageExtension_WithoutDotPrefix_ReturnsTrue()
    {
        Assert.IsTrue(ImageFileHelper.IsSupportedImageExtension("jpg"));
        Assert.IsTrue(ImageFileHelper.IsSupportedImageExtension("PNG"));
    }

    [TestMethod]
    public void IsSupportedImageExtension_UnknownExtension_ReturnsFalse()
    {
        Assert.IsFalse(ImageFileHelper.IsSupportedImageExtension(".txt"));
        Assert.IsFalse(ImageFileHelper.IsSupportedImageExtension(".pdf"));
    }

    [TestMethod]
    public void IsSupportedImageExtension_NullOrWhitespace_ReturnsFalse()
    {
        Assert.IsFalse(ImageFileHelper.IsSupportedImageExtension(null!));
        Assert.IsFalse(ImageFileHelper.IsSupportedImageExtension(string.Empty));
        Assert.IsFalse(ImageFileHelper.IsSupportedImageExtension(" "));
    }
}



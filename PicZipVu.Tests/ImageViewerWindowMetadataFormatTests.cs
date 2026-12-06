using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PicZipVu.Tests;

/// <summary>ImageViewerWindow의 EXIF 메타데이터 표시 포맷팅(해상도 반올림)을 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class ImageViewerWindowMetadataFormatTests
{
    [TestMethod]
    public void FormatImageDimensions_NonStandardDpi_UsesPixelDimensionsNotDips()
    {
        // 72 DPI 이미지는 DIP 단위 Width/Height가 PixelWidth와 달라진다.
        // (1000px @ 72dpi → ImageSource.Width = 1000 * 96/72 = 1333.333...)
        var pixels = new byte[1000 * 500 * 4];
        var bitmap = BitmapSource.Create(1000, 500, 72, 72, PixelFormats.Bgra32, null, pixels, 1000 * 4);

        var result = ImageViewerWindow.FormatImageDimensions(bitmap);

        Assert.AreEqual("1000 x 500", result);
    }

    [TestMethod]
    public void FormatImageDimensions_StandardDpi_MatchesPixelDimensions()
    {
        var pixels = new byte[800 * 600 * 4];
        var bitmap = BitmapSource.Create(800, 600, 96, 96, PixelFormats.Bgra32, null, pixels, 800 * 4);

        var result = ImageViewerWindow.FormatImageDimensions(bitmap);

        Assert.AreEqual("800 x 600", result);
    }

    [TestMethod]
    public void IsResolutionMetadataQuery_XResolutionOrYResolutionTag_ReturnsTrue()
    {
        Assert.IsTrue(ImageViewerWindow.IsResolutionMetadataQuery("/app1/ifd/{ushort=282}"));
        Assert.IsTrue(ImageViewerWindow.IsResolutionMetadataQuery("/app1/ifd/{ushort=283}"));
    }

    [TestMethod]
    public void IsResolutionMetadataQuery_UnrelatedTag_ReturnsFalse()
    {
        // {ushort=33434} = ExposureTime, 해상도 태그가 아니므로 원래 정밀도를 유지해야 한다.
        Assert.IsFalse(ImageViewerWindow.IsResolutionMetadataQuery("/app1/ifd/exif/{ushort=33434}"));
        Assert.IsFalse(ImageViewerWindow.IsResolutionMetadataQuery("/app1/ifd/{ushort=282}/extra"));
    }

    [TestMethod]
    public void FormatMetadataValue_ResolutionWithFloatingPointNoise_RoundsToWholeNumber()
    {
        // RATIONAL(예: 2834646/100000)을 double로 변환할 때 생기는 전형적인 부동소수점 오차.
        var result = ImageViewerWindow.FormatMetadataValue("/app1/ifd/{ushort=282}", 28.346456692913385);

        Assert.AreEqual("28", result);
    }

    [TestMethod]
    public void FormatMetadataValue_ResolutionExactValue_StaysWholeNumber()
    {
        var result = ImageViewerWindow.FormatMetadataValue("/app1/ifd/{ushort=283}", 300.0);

        Assert.AreEqual("300", result);
    }

    [TestMethod]
    public void FormatMetadataValue_NonResolutionDouble_KeepsOriginalPrecision()
    {
        // ExposureTime(1/250초 = 0.004)처럼 해상도가 아닌 필드는 반올림하면 안 된다.
        var result = ImageViewerWindow.FormatMetadataValue("/app1/ifd/exif/{ushort=33434}", 0.004);

        Assert.AreEqual((0.004).ToString(), result);
    }

    [TestMethod]
    public void FormatMetadataValue_NonDoubleValue_UsesDefaultToString()
    {
        var result = ImageViewerWindow.FormatMetadataValue("/app1/ifd/{ushort=282}", 72);

        Assert.AreEqual("72", result);
    }
}

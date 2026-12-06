using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PicZipVu.Tests;

/// <summary>서드파티 오픈소스 라이선스 고지문 및 UnRAR 필수 문구를 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class AboutLicenseTests
{
    [TestMethod]
    public void GetOpenSourceLicenseNoticeText_ContainsAllRequiredNotices()
    {
        var notice = MainWindow.GetOpenSourceLicenseNoticeText();

        Assert.IsFalse(string.IsNullOrWhiteSpace(notice));
        Assert.IsTrue(notice.Contains("Magick.NET"), "Magick.NET 고지가 누락되었습니다.");
        Assert.IsTrue(notice.Contains("SharpCompress"), "SharpCompress 고지가 누락되었습니다.");
        Assert.IsTrue(notice.Contains("UnRAR"), "UnRAR 고지가 누락되었습니다.");
        Assert.IsTrue(notice.Contains("이 소프트웨어는 RAR 호환 압축기 개발에 사용될 수 없습니다"), "UnRAR 필수 금지 문구가 누락되었습니다.");
    }
}

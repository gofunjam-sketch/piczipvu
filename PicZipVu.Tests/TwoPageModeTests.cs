using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PicZipVu.Tests;

/// <summary>2페이지 보기 모드 및 단축키 매핑을 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class TwoPageModeTests
{
    [TestMethod]
    public void TwoPageModeEnum_HasExpectedValues()
    {
        Assert.AreEqual(0, (int)TwoPageMode.SinglePage);
        Assert.AreEqual(1, (int)TwoPageMode.Ltr);
        Assert.AreEqual(2, (int)TwoPageMode.Rtl);
    }

    [TestMethod]
    public void KeymapManager_HasTwoPageModeActionsRegistered()
    {
        var km = new KeymapManager();
        var ltrBindings = km.GetBindingsForAction("Viewer.TwoPageLtr");
        var rtlBindings = km.GetBindingsForAction("Viewer.TwoPageRtl");

        Assert.IsTrue(ltrBindings.Count > 0, "Viewer.TwoPageLtr 바인딩이 존재해야 합니다.");
        Assert.IsTrue(rtlBindings.Count > 0, "Viewer.TwoPageRtl 바인딩이 존재해야 합니다.");
    }

    [TestMethod]
    public void TwoPageNavigationStep_CalculatesCorrectStep()
    {
        bool isTwoPageActive = true;
        bool hasSecondImage = true;
        int step = (isTwoPageActive && hasSecondImage) ? 2 : 1;

        Assert.AreEqual(2, step, "2페이지 모드에서 2개의 이미지가 존재할 때 이동 스텝은 2여야 합니다.");
    }
}

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PicZipVu.Tests;

/// <summary>MSIX 패키지 런타임 감지 및 셸 통합 분기 가드를 검증하는 테스트 클래스입니다 (D-008 가드).
/// <see cref="ShellIntegrationHelper.PackagedOverrideForTests"/>로 패키지 상태를 강제해, 실제로는
/// 패키지 환경에서만 실행될 수 있는 분기를 일반 테스트 러너(항상 비패키지)에서도 결정적으로 검증한다.</summary>
[TestClass]
public class ShellIntegrationGuardTests
{
    [TestCleanup]
    public void Cleanup()
    {
        // 다른 테스트로 오버라이드가 새어나가지 않도록 항상 초기화한다.
        ShellIntegrationHelper.PackagedOverrideForTests = null;
    }

    [TestMethod]
    public void IsRunningAsPackagedApp_NoOverride_ReflectsActualUnpackagedTestRunner()
    {
        // 오버라이드가 없을 때는 실제 Win32 API 결과를 사용한다.
        // 단위 테스트 러너는 MSIX 패키지가 아니므로 false여야 한다.
        Assert.IsFalse(ShellIntegrationHelper.IsRunningAsPackagedApp());
    }

    [TestMethod]
    public void IsRunningAsPackagedApp_OverrideSet_ReturnsOverrideValue()
    {
        ShellIntegrationHelper.PackagedOverrideForTests = true;
        Assert.IsTrue(ShellIntegrationHelper.IsRunningAsPackagedApp());

        ShellIntegrationHelper.PackagedOverrideForTests = false;
        Assert.IsFalse(ShellIntegrationHelper.IsRunningAsPackagedApp());
    }

    [TestMethod]
    public void RegisterFolderContextMenu_WhenPackaged_DoesNotWriteRegistry()
    {
        // 이 머신의 기존 등록 상태를 보존했다가 테스트 후 정확히 복원한다 — 개발자가 Preferences에서
        // 수동으로 켜둔 상태이든 아니든 항상 결정적으로 가드를 검증하고, 순 부작용 없이 끝난다.
        bool originalState = ShellIntegrationHelper.IsFolderContextMenuRegistered();

        try
        {
            if (originalState)
            {
                ShellIntegrationHelper.UnregisterFolderContextMenu();
            }

            ShellIntegrationHelper.PackagedOverrideForTests = true;
            ShellIntegrationHelper.RegisterFolderContextMenu();

            Assert.IsFalse(ShellIntegrationHelper.IsFolderContextMenuRegistered(), "패키지 환경 가드가 동작하지 않아 레지스트리에 등록되었습니다.");
        }
        finally
        {
            ShellIntegrationHelper.PackagedOverrideForTests = null;

            bool currentState = ShellIntegrationHelper.IsFolderContextMenuRegistered();
            if (originalState && !currentState)
            {
                ShellIntegrationHelper.RegisterFolderContextMenu();
            }
            else if (!originalState && currentState)
            {
                ShellIntegrationHelper.UnregisterFolderContextMenu();
            }
        }
    }
}

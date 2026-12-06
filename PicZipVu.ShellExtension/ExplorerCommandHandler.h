#pragma once

#include <windows.h>
#include <shobjidl.h>
#include <atomic>

// D-014: MSIX 패키지에서 "우클릭 → PicZipVu로 열기"를 제공하는 IExplorerCommand 구현.
// ATL 없이 순수 Win32 COM으로 작성한다(ATL 컴포넌트 미설치 환경 대응).
class ExplorerCommandHandler : public IExplorerCommand
{
public:
    ExplorerCommandHandler();

    // IUnknown
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    IFACEMETHODIMP_(ULONG) AddRef() override;
    IFACEMETHODIMP_(ULONG) Release() override;

    // IExplorerCommand
    IFACEMETHODIMP GetTitle(IShellItemArray* psiItemArray, LPWSTR* ppszName) override;
    IFACEMETHODIMP GetIcon(IShellItemArray* psiItemArray, LPWSTR* ppszIcon) override;
    IFACEMETHODIMP GetToolTip(IShellItemArray* psiItemArray, LPWSTR* ppszInfotip) override;
    IFACEMETHODIMP GetCanonicalName(GUID* pguidCommandName) override;
    IFACEMETHODIMP GetState(IShellItemArray* psiItemArray, BOOL fOkToBeSlow, EXPCMDSTATE* pCmdState) override;
    IFACEMETHODIMP Invoke(IShellItemArray* psiItemArray, IBindCtx* pbc) override;
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* pFlags) override;
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** ppEnum) override;

private:
    ~ExplorerCommandHandler() = default;

    std::atomic<ULONG> _refCount{ 1 };
};

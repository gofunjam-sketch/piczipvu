#pragma once

#include <windows.h>
#include <unknwn.h>
#include <atomic>

// D-014: ExplorerCommandHandler 인스턴스를 생성하는 IClassFactory 구현.
// ATL 없이 순수 Win32 COM으로 작성한다.
class ClassFactory : public IClassFactory
{
public:
    ClassFactory() = default;

    // IUnknown
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
    IFACEMETHODIMP_(ULONG) AddRef() override;
    IFACEMETHODIMP_(ULONG) Release() override;

    // IClassFactory
    IFACEMETHODIMP CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) override;
    IFACEMETHODIMP LockServer(BOOL fLock) override;

private:
    ~ClassFactory() = default;

    std::atomic<ULONG> _refCount{ 1 };
};

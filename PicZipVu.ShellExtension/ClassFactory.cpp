#include "ClassFactory.h"
#include "ExplorerCommandHandler.h"

extern std::atomic<LONG> g_dllRefCount;

IFACEMETHODIMP ClassFactory::QueryInterface(REFIID riid, void** ppv)
{
    if (riid == IID_IUnknown || riid == IID_IClassFactory)
    {
        *ppv = static_cast<IClassFactory*>(this);
        AddRef();
        return S_OK;
    }
    *ppv = nullptr;
    return E_NOINTERFACE;
}

IFACEMETHODIMP_(ULONG) ClassFactory::AddRef()
{
    return ++_refCount;
}

IFACEMETHODIMP_(ULONG) ClassFactory::Release()
{
    ULONG count = --_refCount;
    if (count == 0)
    {
        delete this;
    }
    return count;
}

IFACEMETHODIMP ClassFactory::CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv)
{
    *ppv = nullptr;
    if (pUnkOuter != nullptr)
    {
        return CLASS_E_NOAGGREGATION;
    }

    auto* handler = new (std::nothrow) ExplorerCommandHandler();
    if (handler == nullptr)
    {
        return E_OUTOFMEMORY;
    }

    HRESULT hr = handler->QueryInterface(riid, ppv);
    handler->Release();
    return hr;
}

IFACEMETHODIMP ClassFactory::LockServer(BOOL fLock)
{
    if (fLock)
    {
        ++g_dllRefCount;
    }
    else
    {
        --g_dllRefCount;
    }
    return S_OK;
}

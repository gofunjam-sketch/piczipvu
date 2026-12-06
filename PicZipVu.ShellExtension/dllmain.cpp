#include <windows.h>
#include <initguid.h> // Guids.h의 DEFINE_GUID가 이 TU에서 실제 정의를 생성하도록 guiddef.h보다 먼저 포함한다.
#include "ClassFactory.h"
#include "Guids.h"
#include <atomic>

// 패키지 매니페스트가 이 DLL의 활성화 수명을 관리하므로 정교한 언로드 정책은
// 필요 없다. DllCanUnloadNow가 참조를 보수적으로 세는 정도로 충분하다.
std::atomic<LONG> g_dllRefCount{ 0 };

BOOL APIENTRY DllMain(HMODULE /*hModule*/, DWORD /*reason*/, LPVOID /*reserved*/)
{
    return TRUE;
}

STDAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, void** ppv)
{
    *ppv = nullptr;
    if (rclsid != CLSID_PicZipVuExplorerCommand)
    {
        return CLASS_E_CLASSNOTAVAILABLE;
    }

    auto* factory = new (std::nothrow) ClassFactory();
    if (factory == nullptr)
    {
        return E_OUTOFMEMORY;
    }

    HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

STDAPI DllCanUnloadNow()
{
    return g_dllRefCount.load() == 0 ? S_OK : S_FALSE;
}

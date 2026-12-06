#include "ExplorerCommandHandler.h"
#include "Guids.h"
#include <shlobj.h>
#include <shlwapi.h>
#include <appmodel.h>
#include <string>

namespace
{
    // 패키지 설치 루트를 조회해 그 안의 PicZipVu.exe 전체 경로를 구성한다.
    // 매니페스트의 Identity/Publisher는 Partner Center 연결 전까지 자리표시자이므로
    // 경로를 하드코딩하지 않고 런타임에 조회한다.
    //
    // IApplicationActivationManager::ActivateForFile을 먼저 시도했으나 dllhost.exe
    // surrogate 안에서 응답 없이 블로킹되어 탐색기가 ~20초간 멈추는 문제(Application Hang,
    // 이벤트 뷰어 확인됨)가 있었다. Windows.FullTrustApplication은 일반 Win32 프로세스로
    // 실행되므로, 활성화 브로커를 거치지 않고 CreateProcess로 직접 실행한다
    // (옛 ShellIntegrationHelper의 레지스트리 command 문자열과 동일한 방식).
    bool TryGetExePath(std::wstring& exePath)
    {
        UINT32 length = 0;
        LONG result = GetCurrentPackagePath(&length, nullptr);
        if (result != ERROR_INSUFFICIENT_BUFFER || length == 0)
        {
            return false;
        }

        std::wstring installPath(length, L'\0');
        result = GetCurrentPackagePath(&length, installPath.data());
        if (result != ERROR_SUCCESS)
        {
            return false;
        }
        installPath.resize(length > 0 ? length - 1 : 0); // 널 종료 문자 제거

        // PicZipVu.csproj가 wapproj의 ProjectReference로 패키징될 때, 이 DLL과 마찬가지로
        // 프로젝트 이름의 서브폴더(PicZipVu\PicZipVu.exe) 아래에 배치된다(패키지 루트가 아님).
        exePath = installPath + L"\\PicZipVu\\PicZipVu.exe";
        return !installPath.empty();
    }

    bool TryGetFirstItemPath(IShellItemArray* psiItemArray, std::wstring& itemPath)
    {
        DWORD count = 0;
        if (FAILED(psiItemArray->GetCount(&count)) || count == 0)
        {
            return false;
        }

        IShellItem* item = nullptr;
        if (FAILED(psiItemArray->GetItemAt(0, &item)))
        {
            return false;
        }

        PWSTR path = nullptr;
        HRESULT hr = item->GetDisplayName(SIGDN_FILESYSPATH, &path);
        item->Release();
        if (FAILED(hr))
        {
            return false;
        }

        itemPath = path;
        CoTaskMemFree(path);
        return true;
    }

    HRESULT LaunchPicZipVu(IShellItemArray* psiItemArray)
    {
        std::wstring exePath;
        if (!TryGetExePath(exePath))
        {
            return E_FAIL;
        }

        std::wstring itemPath;
        if (!TryGetFirstItemPath(psiItemArray, itemPath))
        {
            return E_FAIL;
        }

        std::wstring commandLine = L"\"" + exePath + L"\" \"" + itemPath + L"\"";

        STARTUPINFOW startupInfo{};
        startupInfo.cb = sizeof(startupInfo);
        PROCESS_INFORMATION processInfo{};

        BOOL created = CreateProcessW(
            exePath.c_str(),
            commandLine.data(),
            nullptr, nullptr, FALSE, 0, nullptr, nullptr,
            &startupInfo, &processInfo);
        if (!created)
        {
            return HRESULT_FROM_WIN32(GetLastError());
        }

        CloseHandle(processInfo.hThread);
        CloseHandle(processInfo.hProcess);
        return S_OK;
    }
}

ExplorerCommandHandler::ExplorerCommandHandler() = default;

IFACEMETHODIMP ExplorerCommandHandler::QueryInterface(REFIID riid, void** ppv)
{
    static const QITAB qit[] = {
        QITABENT(ExplorerCommandHandler, IExplorerCommand),
        { nullptr, 0 },
    };
    return QISearch(this, qit, riid, ppv);
}

IFACEMETHODIMP_(ULONG) ExplorerCommandHandler::AddRef()
{
    return ++_refCount;
}

IFACEMETHODIMP_(ULONG) ExplorerCommandHandler::Release()
{
    ULONG count = --_refCount;
    if (count == 0)
    {
        delete this;
    }
    return count;
}

IFACEMETHODIMP ExplorerCommandHandler::GetTitle(IShellItemArray* /*psiItemArray*/, LPWSTR* ppszName)
{
    return SHStrDupW(L"PicZipVu로 열기", ppszName);
}

IFACEMETHODIMP ExplorerCommandHandler::GetIcon(IShellItemArray* /*psiItemArray*/, LPWSTR* ppszIcon)
{
    // 패키지 설치 위치를 알 수 없으므로(자체 서명 개발 빌드마다 경로가 바뀜)
    // 커스텀 아이콘 대신 셸 기본 아이콘을 사용한다. 우클릭 메뉴 기능 자체와 무관하다.
    *ppszIcon = nullptr;
    return E_NOTIMPL;
}

IFACEMETHODIMP ExplorerCommandHandler::GetToolTip(IShellItemArray* /*psiItemArray*/, LPWSTR* ppszInfotip)
{
    *ppszInfotip = nullptr;
    return E_NOTIMPL;
}

IFACEMETHODIMP ExplorerCommandHandler::GetCanonicalName(GUID* pguidCommandName)
{
    *pguidCommandName = CLSID_PicZipVuExplorerCommand;
    return S_OK;
}

IFACEMETHODIMP ExplorerCommandHandler::GetState(IShellItemArray* /*psiItemArray*/, BOOL /*fOkToBeSlow*/, EXPCMDSTATE* pCmdState)
{
    *pCmdState = ECS_ENABLED;
    return S_OK;
}

IFACEMETHODIMP ExplorerCommandHandler::Invoke(IShellItemArray* psiItemArray, IBindCtx* /*pbc*/)
{
    if (psiItemArray == nullptr)
    {
        return E_INVALIDARG;
    }
    return LaunchPicZipVu(psiItemArray);
}

IFACEMETHODIMP ExplorerCommandHandler::GetFlags(EXPCMDFLAGS* pFlags)
{
    *pFlags = ECF_DEFAULT;
    return S_OK;
}

IFACEMETHODIMP ExplorerCommandHandler::EnumSubCommands(IEnumExplorerCommand** ppEnum)
{
    *ppEnum = nullptr;
    return E_NOTIMPL;
}

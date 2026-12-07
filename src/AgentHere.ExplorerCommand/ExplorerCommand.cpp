#include "Module.h"

#include "ActivationClient.h"
#include "SelectionResolver.h"

#include <shlwapi.h>

#include <atomic>
#include <cwctype>
#include <memory>
#include <new>
#include <string>
#include <utility>

namespace
{
constexpr wchar_t DefaultMenuTitle[] = L"Ask Agent Here";
constexpr wchar_t SettingsRegistrySubKey[] = L"Software\\AgentHere";
constexpr wchar_t ContextMenuTitleValueName[] = L"ContextMenuTitle";
constexpr size_t MaxContextMenuTitleLength = 64;
constexpr wchar_t DevelopmentMarkerFileName[] = L"AgentHere.dev";
constexpr wchar_t DevelopmentTitleSuffix[] = L" (Dev)";

std::wstring LoadCustomMenuTitle()
{
    wchar_t buffer[128]{};
    DWORD byteCount = sizeof(buffer);
    const LSTATUS status = RegGetValueW(
        HKEY_CURRENT_USER,
        SettingsRegistrySubKey,
        ContextMenuTitleValueName,
        RRF_RT_REG_SZ,
        nullptr,
        buffer,
        &byteCount);
    if (status != ERROR_SUCCESS || byteCount < sizeof(wchar_t))
    {
        return DefaultMenuTitle;
    }

    buffer[ARRAYSIZE(buffer) - 1] = L'\0';
    std::wstring value(buffer);

    size_t start = 0;
    while (start < value.size() && std::iswspace(value[start]) != 0)
    {
        ++start;
    }

    size_t end = value.size();
    while (end > start && std::iswspace(value[end - 1]) != 0)
    {
        --end;
    }

    value = value.substr(start, end - start);
    if (value.empty())
    {
        return DefaultMenuTitle;
    }

    if (value.size() > MaxContextMenuTitleLength)
    {
        value.resize(MaxContextMenuTitleLength);
        while (!value.empty() && std::iswspace(value.back()) != 0)
        {
            value.pop_back();
        }
    }

    return value.empty() ? DefaultMenuTitle : value;
}

HRESULT GetModuleDirectory(std::wstring& directory)
{
    constexpr DWORD pathCapacity = 32768;
    std::wstring path(pathCapacity, L'\0');
    const DWORD pathLength = GetModuleFileNameW(ModuleHandle(), path.data(), pathCapacity);
    if (pathLength == 0)
    {
        return HRESULT_FROM_WIN32(GetLastError());
    }

    if (pathLength >= pathCapacity)
    {
        return HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER);
    }

    path.resize(pathLength);
    const size_t separator = path.find_last_of(L"\\/");
    if (separator == std::wstring::npos)
    {
        return E_UNEXPECTED;
    }

    path.resize(separator + 1);
    directory = std::move(path);
    return S_OK;
}

bool IsExistingFile(const std::wstring& path)
{
    const DWORD attributes = GetFileAttributesW(path.c_str());
    return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) == 0;
}

// Development and release installs share the package identity, CLSID, and title setting, so the
// suffix is decided from the DLL's own folder rather than stored anywhere shared.
bool IsDevelopmentDeployment()
{
    std::wstring markerPath;
    if (FAILED(GetModuleDirectory(markerPath)))
    {
        return false;
    }

    markerPath.append(DevelopmentMarkerFileName);
    return IsExistingFile(markerPath);
}

class ExplorerCommand final : public IExplorerCommand, public IObjectWithSite, public IInitializeCommand
{
public:
    ExplorerCommand() noexcept
    {
        ModuleAddRef();
    }

    ExplorerCommand(const ExplorerCommand&) = delete;
    ExplorerCommand& operator=(const ExplorerCommand&) = delete;

    IFACEMETHODIMP QueryInterface(REFIID interfaceId, void** result) override
    {
        if (result == nullptr)
        {
            return E_POINTER;
        }

        *result = nullptr;
        if (IsEqualIID(interfaceId, IID_IUnknown) || IsEqualIID(interfaceId, IID_IExplorerCommand))
        {
            *result = static_cast<IExplorerCommand*>(this);
        }
        else if (IsEqualIID(interfaceId, IID_IObjectWithSite))
        {
            *result = static_cast<IObjectWithSite*>(this);
        }
        else if (IsEqualIID(interfaceId, IID_IInitializeCommand))
        {
            *result = static_cast<IInitializeCommand*>(this);
        }
        else
        {
            return E_NOINTERFACE;
        }

        AddRef();
        return S_OK;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override
    {
        return ++references_;
    }

    IFACEMETHODIMP_(ULONG) Release() override
    {
        const ULONG references = --references_;
        if (references == 0)
        {
            delete this;
        }

        return references;
    }

    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* title) override
    {
        if (title == nullptr)
        {
            return E_POINTER;
        }

        std::wstring menuTitle = LoadCustomMenuTitle();
        if (IsDevelopmentDeployment())
        {
            menuTitle.append(DevelopmentTitleSuffix);
        }

        return SHStrDupW(menuTitle.c_str(), title);
    }

    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override
    {
        if (icon == nullptr)
        {
            return E_POINTER;
        }

        *icon = nullptr;
        std::wstring iconPath;
        const HRESULT hr = GetModuleDirectory(iconPath);
        if (FAILED(hr))
        {
            return hr;
        }

        iconPath.append(L"AgentHere.ico");
        if (!IsExistingFile(iconPath))
        {
            return HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND);
        }

        return SHStrDupW(iconPath.c_str(), icon);
    }

    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* toolTip) override
    {
        if (toolTip == nullptr)
        {
            return E_POINTER;
        }

        *toolTip = nullptr;
        return E_NOTIMPL;
    }

    IFACEMETHODIMP GetCanonicalName(GUID* commandName) override
    {
        if (commandName == nullptr)
        {
            return E_POINTER;
        }

        *commandName = CLSID_AgentHereCommand;
        return S_OK;
    }

    IFACEMETHODIMP GetState(IShellItemArray*, BOOL, EXPCMDSTATE* state) override
    {
        if (state == nullptr)
        {
            return E_POINTER;
        }

        *state = ECS_ENABLED;
        return S_OK;
    }

    IFACEMETHODIMP Invoke(IShellItemArray* selectedItems, IBindCtx*) override
    {
        auto context = std::unique_ptr<ExplorerSelectionContext>(new (std::nothrow) ExplorerSelectionContext());
        if (!context)
        {
            return E_OUTOFMEMORY;
        }

        const bool isDirectoryBackground =
            commandName_.find(L"Background") != std::wstring::npos ||
            selectedItems == nullptr;
        const HRESULT result = ResolveSelectionContext(
            selectedItems,
            site_,
            isDirectoryBackground,
            *context);
        if (FAILED(result))
        {
            return result;
        }

        if (SHCreateThread(
                [](void* state) -> DWORD
                {
                    const std::unique_ptr<ExplorerSelectionContext> activation(
                        static_cast<ExplorerSelectionContext*>(state));
                    static_cast<void>(SendExplorerActivation(*activation));
                    return 0;
                },
                context.get(),
                CTF_COINIT_STA | CTF_PROCESS_REF,
                nullptr) == FALSE)
        {
            return HRESULT_FROM_WIN32(GetLastError());
        }

        static_cast<void>(context.release());
        return S_OK;
    }

    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        if (flags == nullptr)
        {
            return E_POINTER;
        }

        *flags = ECF_DEFAULT;
        return S_OK;
    }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override
    {
        if (commands == nullptr)
        {
            return E_POINTER;
        }

        *commands = nullptr;
        return E_NOTIMPL;
    }

    IFACEMETHODIMP SetSite(IUnknown* site) override
    {
        if (site != nullptr)
        {
            site->AddRef();
        }

        if (site_ != nullptr)
        {
            site_->Release();
        }

        site_ = site;
        return S_OK;
    }

    IFACEMETHODIMP GetSite(REFIID interfaceId, void** result) override
    {
        if (result == nullptr)
        {
            return E_POINTER;
        }

        *result = nullptr;
        return site_ == nullptr ? E_FAIL : site_->QueryInterface(interfaceId, result);
    }

    IFACEMETHODIMP Initialize(PCWSTR commandName, IPropertyBag*) override
    {
        commandName_ = commandName == nullptr ? L"" : commandName;
        return S_OK;
    }

private:
    ~ExplorerCommand()
    {
        if (site_ != nullptr)
        {
            site_->Release();
        }

        ModuleRelease();
    }

    std::atomic<ULONG> references_{1};
    IUnknown* site_{nullptr};
    std::wstring commandName_;
};
}

HRESULT CreateExplorerCommand(REFIID interfaceId, void** result) noexcept
{
    if (result == nullptr)
    {
        return E_POINTER;
    }

    *result = nullptr;
    auto* command = new (std::nothrow) ExplorerCommand();
    if (command == nullptr)
    {
        return E_OUTOFMEMORY;
    }

    const HRESULT queryResult = command->QueryInterface(interfaceId, result);
    command->Release();
    return queryResult;
}

#include <windows.h>
#include <shlobj.h>
#include <strsafe.h>
#include <new>
#include <string>

namespace
{
const CLSID HandlerId = {0x6aa8e20a, 0x08dd, 0x49ab, {0xa1, 0x3d, 0xa1, 0xf9, 0xb2, 0xeb, 0x85, 0x5b}};
const wchar_t Label[] = L"复制路径";
const wchar_t Verb[] = L"CopyPathMenu.CopyAbsolutePath";
const char VerbAnsi[] = "CopyPathMenu.CopyAbsolutePath";
LONG moduleReferences = 0;

bool IsSeparator(HMENU menu, UINT position)
{
    MENUITEMINFOW item = { sizeof(item) };
    item.fMask = MIIM_FTYPE;
    return GetMenuItemInfoW(menu, position, TRUE, &item) && (item.fType & MFT_SEPARATOR);
}

bool IsCopyLabel(wchar_t* label)
{
    wchar_t* output = label;
    for (const wchar_t* input = label; *input; ++input)
        if (*input != L'&')
            *output++ = *input;

    // The translated caption can end with a keyboard mnemonic such as (C).
    if (output - label >= 3 && output[-3] == L'(' && output[-1] == L')')
        output -= 3;
    while (output > label && output[-1] == L' ')
        --output;
    *output = L'\0';

    return !_wcsicmp(label, L"Copy") || !wcscmp(label, L"复制") || !wcscmp(label, L"複製");
}

UINT PositionAfterCopy(HMENU menu, UINT fallback)
{
    const int count = GetMenuItemCount(menu);
    for (int index = 0; index < count; ++index)
    {
        wchar_t label[128] = {};
        if (GetMenuStringW(menu, index, label, ARRAYSIZE(label), MF_BYPOSITION) && IsCopyLabel(label))
            return static_cast<UINT>(index + 1);
    }
    return fallback;
}

HRESULT LaunchCopy(const std::wstring& path)
{
    HMODULE module;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
        reinterpret_cast<LPCWSTR>(&HandlerId), &module))
        return HRESULT_FROM_WIN32(GetLastError());

    std::wstring helper(32768, L'\0');
    const DWORD length = GetModuleFileNameW(module, &helper[0], static_cast<DWORD>(helper.size()));
    if (!length)
        return HRESULT_FROM_WIN32(GetLastError());
    if (length >= helper.size())
        return HRESULT_FROM_WIN32(ERROR_FILENAME_EXCED_RANGE);
    helper.resize(length);
    helper.resize(helper.find_last_of(L'\\') + 1);
    helper.append(L"CopyPath.exe");

    const size_t trailingSlashes = path.size() - (path.find_last_not_of(L'\\') + 1);
    std::wstring commandLine = L"\"" + helper + L"\" \"" + path + std::wstring(trailingSlashes, L'\\') + L"\"";
    STARTUPINFOW startup = { sizeof(startup) };
    PROCESS_INFORMATION process = {};
    if (!CreateProcessW(helper.c_str(), &commandLine[0], nullptr, nullptr, FALSE, 0,
        nullptr, nullptr, &startup, &process))
        return HRESULT_FROM_WIN32(GetLastError());

    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
    return S_OK;
}

class CopyPathHandler final : public IShellExtInit, public IContextMenu
{
public:
    CopyPathHandler() { InterlockedIncrement(&moduleReferences); }

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** result) override
    {
        *result = nullptr;
        if (iid == IID_IUnknown || iid == IID_IShellExtInit)
            *result = static_cast<IShellExtInit*>(this);
        else if (iid == IID_IContextMenu)
            *result = static_cast<IContextMenu*>(this);
        else
            return E_NOINTERFACE;
        AddRef();
        return S_OK;
    }

    ULONG STDMETHODCALLTYPE AddRef() override { return InterlockedIncrement(&references); }

    ULONG STDMETHODCALLTYPE Release() override
    {
        const ULONG remaining = InterlockedDecrement(&references);
        if (!remaining)
            delete this;
        return remaining;
    }

    HRESULT STDMETHODCALLTYPE Initialize(PCIDLIST_ABSOLUTE, IDataObject* selection, HKEY) override
    {
        selectedPath.clear();
        if (!selection)
            return E_INVALIDARG;

        FORMATETC format = { CF_HDROP, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
        STGMEDIUM data = {};
        HRESULT status = selection->GetData(&format, &data);
        if (FAILED(status))
            return status;

        status = E_INVALIDARG;
        const HDROP drop = static_cast<HDROP>(data.hGlobal);
        if (DragQueryFileW(drop, UINT_MAX, nullptr, 0) == 1)
        {
            const UINT length = DragQueryFileW(drop, 0, nullptr, 0);
            if (length)
            {
                try
                {
                    selectedPath.resize(static_cast<size_t>(length) + 1);
                    if (DragQueryFileW(drop, 0, &selectedPath[0], length + 1) == length)
                    {
                        selectedPath.resize(length);
                        status = S_OK;
                    }
                    else
                        selectedPath.clear();
                }
                catch (const std::bad_alloc&)
                {
                    selectedPath.clear();
                    status = E_OUTOFMEMORY;
                }
            }
        }
        ReleaseStgMedium(&data);
        return status;
    }

    HRESULT STDMETHODCALLTYPE QueryContextMenu(HMENU menu, UINT index, UINT firstId, UINT lastId, UINT flags) override
    {
        if (selectedPath.empty() || (flags & (CMF_DEFAULTONLY | CMF_NOVERBS)) || firstId > lastId)
            return S_OK;

        // CMF_VERBSONLY also occurs while Explorer builds the visible .lnk menu.
        UINT position = PositionAfterCopy(menu, index);
        const bool addBefore = position > 0 && !IsSeparator(menu, position - 1);
        if (addBefore)
        {
            if (!InsertMenuW(menu, position, MF_BYPOSITION | MF_SEPARATOR, 0, nullptr))
                return HRESULT_FROM_WIN32(GetLastError());
            ++position;
        }

        if (!InsertMenuW(menu, position, MF_BYPOSITION | MF_STRING, firstId, Label))
        {
            const DWORD error = GetLastError();
            if (addBefore)
                DeleteMenu(menu, position - 1, MF_BYPOSITION);
            return HRESULT_FROM_WIN32(error);
        }

        if (!IsSeparator(menu, position + 1))
            InsertMenuW(menu, position + 1, MF_BYPOSITION | MF_SEPARATOR, 0, nullptr);

        return MAKE_HRESULT(SEVERITY_SUCCESS, 0, 1);
    }

    HRESULT STDMETHODCALLTYPE InvokeCommand(CMINVOKECOMMANDINFO* command) override
    {
        if (!command || selectedPath.empty())
            return E_INVALIDARG;

        if (IS_INTRESOURCE(command->lpVerb))
        {
            if (LOWORD(command->lpVerb) != 0)
                return E_INVALIDARG;
        }
        else if (command->cbSize >= sizeof(CMINVOKECOMMANDINFOEX) && (command->fMask & CMIC_MASK_UNICODE))
        {
            const auto extended = reinterpret_cast<const CMINVOKECOMMANDINFOEX*>(command);
            if (IS_INTRESOURCE(extended->lpVerbW) || _wcsicmp(extended->lpVerbW, Verb))
                return E_INVALIDARG;
        }
        else if (_stricmp(command->lpVerb, VerbAnsi))
            return E_INVALIDARG;

        try
        {
            return LaunchCopy(selectedPath);
        }
        catch (const std::bad_alloc&)
        {
            return E_OUTOFMEMORY;
        }
    }

    HRESULT STDMETHODCALLTYPE GetCommandString(UINT_PTR offset, UINT type, UINT*, LPSTR value, UINT length) override
    {
        if (offset != 0)
            return E_INVALIDARG;
        switch (type)
        {
            case GCS_VERBA: return StringCchCopyA(value, length, VerbAnsi);
            case GCS_VERBW: return StringCchCopyW(reinterpret_cast<LPWSTR>(value), length, Verb);
            case GCS_VALIDATEA:
            case GCS_VALIDATEW: return S_OK;
            default: return E_NOTIMPL;
        }
    }

private:
    ~CopyPathHandler() { InterlockedDecrement(&moduleReferences); }
    LONG references = 1;
    std::wstring selectedPath;
};

class CopyPathFactory final : public IClassFactory
{
public:
    CopyPathFactory() { InterlockedIncrement(&moduleReferences); }

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** result) override
    {
        *result = nullptr;
        if (iid != IID_IUnknown && iid != IID_IClassFactory)
            return E_NOINTERFACE;
        *result = static_cast<IClassFactory*>(this);
        AddRef();
        return S_OK;
    }

    ULONG STDMETHODCALLTYPE AddRef() override { return InterlockedIncrement(&references); }

    ULONG STDMETHODCALLTYPE Release() override
    {
        const ULONG remaining = InterlockedDecrement(&references);
        if (!remaining)
            delete this;
        return remaining;
    }

    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID iid, void** result) override
    {
        *result = nullptr;
        if (outer)
            return CLASS_E_NOAGGREGATION;
        auto handler = new (std::nothrow) CopyPathHandler;
        if (!handler)
            return E_OUTOFMEMORY;
        const HRESULT status = handler->QueryInterface(iid, result);
        handler->Release();
        return status;
    }

    HRESULT STDMETHODCALLTYPE LockServer(BOOL lock) override
    {
        if (lock)
            InterlockedIncrement(&moduleReferences);
        else
            InterlockedDecrement(&moduleReferences);
        return S_OK;
    }

private:
    ~CopyPathFactory() { InterlockedDecrement(&moduleReferences); }
    LONG references = 1;
};
}

STDAPI DllCanUnloadNow()
{
    return InterlockedCompareExchange(&moduleReferences, 0, 0) == 0 ? S_OK : S_FALSE;
}

STDAPI DllGetClassObject(REFCLSID id, REFIID iid, void** result)
{
    *result = nullptr;
    if (id != HandlerId)
        return CLASS_E_CLASSNOTAVAILABLE;
    auto factory = new (std::nothrow) CopyPathFactory;
    if (!factory)
        return E_OUTOFMEMORY;
    const HRESULT status = factory->QueryInterface(iid, result);
    factory->Release();
    return status;
}

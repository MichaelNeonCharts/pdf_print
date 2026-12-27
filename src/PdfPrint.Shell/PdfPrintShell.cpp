// PDF View/Print: Windows 11 File Explorer context menu handler (IExplorerCommand).
//
// Registered through the sparse package manifest (Package/AppxManifest.xml) so it shows on the
// top-level Windows 11 menu for .pdf files. Shows a "PDF View/Print" flyout whose items launch
// PdfPrint.exe (next to this DLL) with every selected file in one process.
//
// Build: build.ps1 (MSVC, WRL from the Windows SDK; no other dependencies).

#include <windows.h>
#include <shobjidl_core.h>
#include <shlwapi.h>
#include <wrl/module.h>
#include <wrl/implements.h>
#include <wrl/client.h>
#include <new>
#include <string>
#include <vector>

#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "runtimeobject.lib")

using namespace Microsoft::WRL;

namespace
{
    HMODULE g_module = nullptr;

    std::wstring ModuleDirectory()
    {
        wchar_t path[MAX_PATH * 4] = {};
        DWORD len = GetModuleFileNameW(g_module, path, ARRAYSIZE(path));
        if (len == 0 || len >= ARRAYSIZE(path))
            return {};
        PathRemoveFileSpecW(path);
        return path;
    }

    std::wstring ExePath() { return ModuleDirectory() + L"\\PdfPrint.exe"; }

    // Collects file-system paths of the selected items.
    std::vector<std::wstring> SelectedPaths(IShellItemArray* items)
    {
        std::vector<std::wstring> paths;
        DWORD count = 0;
        if (!items || FAILED(items->GetCount(&count)))
            return paths;

        for (DWORD i = 0; i < count; i++)
        {
            ComPtr<IShellItem> item;
            if (FAILED(items->GetItemAt(i, &item)))
                continue;
            PWSTR path = nullptr;
            if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path)
            {
                paths.emplace_back(path);
                CoTaskMemFree(path);
            }
        }
        return paths;
    }

    HRESULT Launch(const std::wstring& args, IShellItemArray* items)
    {
        std::wstring exe = ExePath();
        std::wstring cmd = L"\"" + exe + L"\"";
        if (!args.empty())
            cmd += L" " + args;
        for (const auto& p : SelectedPaths(items))
            cmd += L" \"" + p + L"\"";

        STARTUPINFOW si = { sizeof(si) };
        PROCESS_INFORMATION pi = {};
        std::vector<wchar_t> buffer(cmd.begin(), cmd.end());
        buffer.push_back(L'\0');

        if (!CreateProcessW(exe.c_str(), buffer.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi))
            return HRESULT_FROM_WIN32(GetLastError());

        AllowSetForegroundWindow(pi.dwProcessId);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return S_OK;
    }

    // ---- One item in the flyout ---------------------------------------------------------

    class SubCommand : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand>
    {
    public:
        SubCommand(const wchar_t* title, const wchar_t* args, EXPCMDFLAGS flags)
            : m_title(title), m_args(args), m_flags(flags) {}

        IFACEMETHODIMP GetTitle(IShellItemArray*, LPWSTR* name) override { return SHStrDupW(m_title.c_str(), name); }
        IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override { *icon = nullptr; return E_NOTIMPL; }
        IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
        IFACEMETHODIMP GetCanonicalName(GUID* guid) override { *guid = GUID_NULL; return S_OK; }
        IFACEMETHODIMP GetState(IShellItemArray*, BOOL, EXPCMDSTATE* state) override { *state = ECS_ENABLED; return S_OK; }
        IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = m_flags; return S_OK; }
        IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** e) override { *e = nullptr; return E_NOTIMPL; }
        IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override { return Launch(m_args, items); }

    private:
        std::wstring m_title;
        std::wstring m_args;
        EXPCMDFLAGS m_flags;
    };

    class SubCommandEnum : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IEnumExplorerCommand>
    {
    public:
        SubCommandEnum()
        {
            Add(L"View", L"--view", ECF_DEFAULT);
            Add(L"Single-sided A4", L"--mode single", ECF_DEFAULT);
            Add(L"Double-sided A4", L"--mode duplex", ECF_DEFAULT);
            Add(L"Booklet (A3)", L"--mode booklet", ECF_DEFAULT);
            Add(L"Booklet (A4)", L"--mode booklet-a4", ECF_DEFAULT);
            Add(L"Open PDF View/Print…", L"", ECF_SEPARATORBEFORE);
        }

        IFACEMETHODIMP Next(ULONG count, IExplorerCommand** out, ULONG* fetched) override
        {
            ULONG n = 0;
            while (n < count && m_pos < m_commands.size())
            {
                m_commands[m_pos++].CopyTo(&out[n]);
                n++;
            }
            if (fetched)
                *fetched = n;
            return n == count ? S_OK : S_FALSE;
        }

        IFACEMETHODIMP Skip(ULONG count) override
        {
            m_pos = (std::min)(m_pos + count, m_commands.size());
            return m_pos < m_commands.size() ? S_OK : S_FALSE;
        }

        IFACEMETHODIMP Reset() override { m_pos = 0; return S_OK; }
        IFACEMETHODIMP Clone(IEnumExplorerCommand** e) override { *e = nullptr; return E_NOTIMPL; }

    private:
        void Add(const wchar_t* title, const wchar_t* args, EXPCMDFLAGS flags)
        {
            auto cmd = Make<SubCommand>(title, args, flags);
            if (cmd)
                m_commands.push_back(cmd);
        }

        std::vector<ComPtr<IExplorerCommand>> m_commands;
        size_t m_pos = 0;
    };
}

// ---- Root "PDF View/Print" flyout --------------------------------------------------------------

class __declspec(uuid("434B4221-8757-4595-9FE3-0840FB4212AC")) RootCommand
    : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand>
{
public:
    IFACEMETHODIMP GetTitle(IShellItemArray*, LPWSTR* name) override { return SHStrDupW(L"PDF View/Print", name); }

    IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override
    {
        std::wstring spec = ExePath() + L",0";
        return SHStrDupW(spec.c_str(), icon);
    }

    IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* guid) override { *guid = __uuidof(RootCommand); return S_OK; }
    IFACEMETHODIMP GetState(IShellItemArray*, BOOL, EXPCMDSTATE* state) override { *state = ECS_ENABLED; return S_OK; }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = ECF_HASSUBCOMMANDS; return S_OK; }
    IFACEMETHODIMP Invoke(IShellItemArray*, IBindCtx*) override { return E_NOTIMPL; }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** e) override
    {
        *e = nullptr;
        auto en = Make<SubCommandEnum>();
        return en ? en.CopyTo(e) : E_OUTOFMEMORY;
    }
};

CoCreatableClass(RootCommand)

// ---- DLL exports ------------------------------------------------------------------------------

STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** ppv)
{
    return Module<InProc>::GetModule().GetClassObject(clsid, iid, ppv);
}

STDAPI DllCanUnloadNow()
{
    return Module<InProc>::GetModule().GetObjectCount() == 0 ? S_OK : S_FALSE;
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_module = module;
        DisableThreadLibraryCalls(module);
    }
    return TRUE;
}

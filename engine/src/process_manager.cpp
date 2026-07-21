#include "internal.h"
#include <tlhelp32.h>
#include <psapi.h>

#pragma comment(lib, "psapi.lib")
#pragma comment(lib, "advapi32.lib")

namespace gme {

static thread_local std::string g_lastError;

void SetLastErrorMsg(const char* msg) {
    g_lastError = msg ? msg : "";
}

const char* GetLastErrorMsg() {
    return g_lastError.c_str();
}

DWORD GetValueSize(GME_ValueType type) {
    switch (type) {
    case GME_TYPE_BYTE: return 1;
    case GME_TYPE_INT16: return 2;
    case GME_TYPE_INT32: return 4;
    case GME_TYPE_INT64: return 8;
    case GME_TYPE_FLOAT: return 4;
    case GME_TYPE_DOUBLE: return 8;
    case GME_TYPE_ALL: return 4;
    case GME_TYPE_UTF8:
    case GME_TYPE_UTF16: return 1;
    default: return 4;
    }
}

ProcessManager& ProcessManager::Instance() {
    static ProcessManager inst;
    return inst;
}

static bool IsProcess64Bit(HANDLE hProcess) {
    BOOL wow64 = FALSE;
    if (!IsWow64Process(hProcess, &wow64))
        return sizeof(void*) == 8;
    SYSTEM_INFO si{};
    GetNativeSystemInfo(&si);
    if (si.wProcessorArchitecture == PROCESSOR_ARCHITECTURE_INTEL) {
        return false;
    }
    return !wow64;
}

bool ProcessManager::EnableDebugPrivilege() {
    HANDLE token = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &token)) {
        SetLastErrorMsg("OpenProcessToken failed");
        return false;
    }
    LUID luid{};
    if (!LookupPrivilegeValueA(nullptr, SE_DEBUG_NAME, &luid)) {
        CloseHandle(token);
        SetLastErrorMsg("LookupPrivilegeValue failed");
        return false;
    }
    TOKEN_PRIVILEGES tp{};
    tp.PrivilegeCount = 1;
    tp.Privileges[0].Luid = luid;
    tp.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;
    if (!AdjustTokenPrivileges(token, FALSE, &tp, sizeof(tp), nullptr, nullptr)) {
        CloseHandle(token);
        SetLastErrorMsg("AdjustTokenPrivileges failed");
        return false;
    }
    CloseHandle(token);
    return true;
}

bool ProcessManager::Attach(DWORD pid) {
    if (processHandle_) {
        Detach();
    }
    HANDLE h = OpenProcess(
        PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_VM_OPERATION |
        PROCESS_QUERY_INFORMATION | PROCESS_CREATE_THREAD | PROCESS_SUSPEND_RESUME,
        FALSE, pid);
    if (!h) {
        SetLastErrorMsg("OpenProcess failed - try Run as Administrator");
        return false;
    }
    processHandle_ = h;
    pid_ = pid;
    is64Bit_ = IsProcess64Bit(h);
    suspended_ = false;
    suspendedThreads_.clear();
    return true;
}

void ProcessManager::Detach() {
    InjectManager::Instance().OnDetach();
    DetachCore();
}

void ProcessManager::DetachFast() {
    InjectManager::Instance().OnDetachFast();
    DetachCore();
}

void ProcessManager::DetachCore() {
    if (suspended_) {
        ForEachThread(false);
        suspended_ = false;
        suspendedThreads_.clear();
    }
    if (processHandle_) {
        CloseHandle(processHandle_);
        processHandle_ = nullptr;
    }
    pid_ = 0;
    is64Bit_ = false;
}

bool ProcessManager::ReadMemory(GME_UINT64 addr, void* buf, DWORD size) {
    if (!processHandle_) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }
    SIZE_T read = 0;
    if (!ReadProcessMemory(processHandle_, reinterpret_cast<LPCVOID>(addr), buf, size, &read) || read != size) {
        SetLastErrorMsg("ReadProcessMemory failed");
        return false;
    }
    return true;
}

bool ProcessManager::WriteMemory(GME_UINT64 addr, const void* buf, DWORD size) {
    if (!processHandle_) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }
    SIZE_T written = 0;
    if (!WriteProcessMemory(processHandle_, reinterpret_cast<LPVOID>(addr), buf, size, &written) || written != size) {
        SetLastErrorMsg("WriteProcessMemory failed");
        return false;
    }
    return true;
}

bool ProcessManager::QueryModuleInfo(GME_UINT64 addr, char* moduleName, DWORD nameSize, GME_UINT64* moduleOffset) {
    if (!processHandle_ || !moduleName || !moduleOffset) {
        return false;
    }
    moduleName[0] = '\0';
    *moduleOffset = 0;

    HMODULE modules[1024];
    DWORD needed = 0;
    if (!EnumProcessModulesEx(processHandle_, modules, sizeof(modules), &needed, LIST_MODULES_ALL)) {
        return false;
    }
    DWORD count = needed / sizeof(HMODULE);
    for (DWORD i = 0; i < count; ++i) {
        MODULEINFO mi{};
        if (!GetModuleInformation(processHandle_, modules[i], &mi, sizeof(mi)))
            continue;
        GME_UINT64 base = reinterpret_cast<GME_UINT64>(mi.lpBaseOfDll);
        GME_UINT64 end = base + mi.SizeOfImage;
        if (addr >= base && addr < end) {
            char name[MAX_PATH]{};
            GetModuleBaseNameA(processHandle_, modules[i], name, MAX_PATH);
            strncpy_s(moduleName, nameSize, name, _TRUNCATE);
            *moduleOffset = addr - base;
            return true;
        }
    }
    return false;
}

bool ProcessManager::QueryAddressInfo(GME_UINT64 addr, char* moduleName, DWORD nameSize, GME_UINT64* moduleOffset, DWORD* protect) {
    if (!processHandle_) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }
    if (moduleName && nameSize > 0)
        moduleName[0] = '\0';
    if (moduleOffset)
        *moduleOffset = 0;
    if (protect)
        *protect = 0;

    MEMORY_BASIC_INFORMATION mbi{};
    if (VirtualQueryEx(processHandle_, reinterpret_cast<LPCVOID>(addr), &mbi, sizeof(mbi)) == sizeof(mbi)) {
        if (protect)
            *protect = mbi.Protect;
    }

    if (moduleName && moduleOffset)
        QueryModuleInfo(addr, moduleName, nameSize, moduleOffset);

    return protect != nullptr || (moduleName != nullptr && moduleOffset != nullptr);
}

namespace {

bool IsSystemModulePathA(const char* path) {
    if (!path || !path[0]) return false;
    std::string lower(path);
    for (auto& c : lower) {
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
        if (c == '/') c = '\\';
    }
    return lower.find("\\windows\\system32\\") != std::string::npos ||
           lower.find("\\windows\\syswow64\\") != std::string::npos ||
           lower.find("\\windows\\winsxs\\") != std::string::npos ||
           lower.find("\\windows\\systemapps\\") != std::string::npos;
}

} // namespace

bool ProcessManager::EnumerateModules(GME_ModuleInfo* buffer, DWORD capacity, DWORD* outCount) {
    if (!buffer || !outCount) return false;
    *outCount = 0;
    if (!processHandle_) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }

    HMODULE modules[1024];
    DWORD needed = 0;
    if (!EnumProcessModulesEx(processHandle_, modules, sizeof(modules), &needed, LIST_MODULES_ALL)) {
        SetLastErrorMsg("EnumProcessModulesEx failed");
        return false;
    }
    DWORD count = needed / sizeof(HMODULE);
    for (DWORD i = 0; i < count && *outCount < capacity; ++i) {
        MODULEINFO mi{};
        if (!GetModuleInformation(processHandle_, modules[i], &mi, sizeof(mi)))
            continue;
        GME_ModuleInfo& info = buffer[(*outCount)++];
        memset(&info, 0, sizeof(info));
        GetModuleBaseNameA(processHandle_, modules[i], info.name, GME_MAX_MODULE_NAME);
        info.base = reinterpret_cast<GME_UINT64>(mi.lpBaseOfDll);
        info.size = mi.SizeOfImage;
        char path[MAX_PATH]{};
        if (GetModuleFileNameExA(processHandle_, modules[i], path, MAX_PATH))
            info.isSystem = IsSystemModulePathA(path) ? TRUE : FALSE;
        else
            info.isSystem = FALSE;
    }
    return true;
}

bool ProcessManager::EnumerateProcesses(GME_ProcessInfo* buffer, DWORD capacity, DWORD* outCount) {
    if (!buffer || !outCount) return false;
    *outCount = 0;

    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap == INVALID_HANDLE_VALUE) {
        SetLastErrorMsg("CreateToolhelp32Snapshot failed");
        return false;
    }

    PROCESSENTRY32W pe{};
    pe.dwSize = sizeof(pe);
    if (Process32FirstW(snap, &pe)) {
        do {
            if (*outCount >= capacity) break;
            if (pe.th32ProcessID == 0) continue;

            GME_ProcessInfo& info = buffer[(*outCount)++];
            info.pid = pe.th32ProcessID;
            WideCharToMultiByte(CP_UTF8, 0, pe.szExeFile, -1, info.name, MAX_PATH, nullptr, nullptr);
            info.is64Bit = FALSE;

            HANDLE h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pe.th32ProcessID);
            if (h) {
                info.is64Bit = IsProcess64Bit(h) ? TRUE : FALSE;
                CloseHandle(h);
            }
        } while (Process32NextW(snap, &pe));
    }
    CloseHandle(snap);
    return true;
}

bool ProcessManager::ForEachThread(bool suspend) {
    if (!processHandle_ || pid_ == 0) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }

    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
    if (snap == INVALID_HANDLE_VALUE) {
        SetLastErrorMsg("CreateToolhelp32Snapshot failed");
        return false;
    }

    THREADENTRY32 te{};
    te.dwSize = sizeof(te);
    DWORD okCount = 0;
    if (Thread32First(snap, &te)) {
        do {
            if (te.th32OwnerProcessID != pid_) continue;
            HANDLE ht = OpenThread(THREAD_SUSPEND_RESUME, FALSE, te.th32ThreadID);
            if (!ht) continue;
            if (suspend) {
                if (SuspendThread(ht) != static_cast<DWORD>(-1)) {
                    suspendedThreads_.push_back(te.th32ThreadID);
                    ++okCount;
                }
            } else {
                ResumeThread(ht);
                ++okCount;
            }
            CloseHandle(ht);
        } while (Thread32Next(snap, &te));
    }
    CloseHandle(snap);

    if (suspend) {
        if (okCount == 0) {
            SetLastErrorMsg("Cannot suspend process (protected or access denied)");
            suspendedThreads_.clear();
            return false;
        }
        suspended_ = true;
        return true;
    }

    return okCount > 0;
}

bool ProcessManager::SuspendTarget() {
    if (!processHandle_) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }
    if (suspended_) {
        SetLastErrorMsg("Process already suspended");
        return false;
    }
    suspendedThreads_.clear();
    return ForEachThread(true);
}

bool ProcessManager::ResumeTarget() {
    if (!processHandle_) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }
    if (!suspended_) {
        SetLastErrorMsg("Process is not suspended");
        return false;
    }
    const bool ok = ForEachThread(false);
    suspended_ = false;
    suspendedThreads_.clear();
    if (!ok)
        SetLastErrorMsg("ResumeThread failed");
    return ok;
}

} // namespace gme

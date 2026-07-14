#include "internal.h"
#include "../include/gme_ipc_types.h"
#include <tlhelp32.h>

namespace gme {

InjectManager& InjectManager::Instance() {
    static InjectManager inst;
    return inst;
}

bool InjectManager::Inject(const wchar_t* hookDllPath) {
    auto& pm = ProcessManager::Instance();
    if (!pm.IsAttached()) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }
    if (injected_) return true;

    BreakpointManager::Instance().StopDebugSession();

    if (!HookIpc_OpenMapping(pm.GetPid()))
        HookIpc_CreateMapping(pm.GetPid());

    size_t bytes = (wcslen(hookDllPath) + 1) * sizeof(wchar_t);
    LPVOID remote = VirtualAllocEx(pm.GetHandle(), nullptr, bytes, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!remote) {
        SetLastErrorMsg("VirtualAllocEx failed");
        return false;
    }
    if (!WriteProcessMemory(pm.GetHandle(), remote, hookDllPath, bytes, nullptr)) {
        VirtualFreeEx(pm.GetHandle(), remote, 0, MEM_RELEASE);
        SetLastErrorMsg("WriteProcessMemory failed for DLL path");
        return false;
    }

    HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
    auto pLoadLibraryW = GetProcAddress(k32, "LoadLibraryW");
    HANDLE th = CreateRemoteThread(pm.GetHandle(), nullptr, 0,
        (LPTHREAD_START_ROUTINE)pLoadLibraryW, remote, 0, nullptr);
    if (!th) {
        VirtualFreeEx(pm.GetHandle(), remote, 0, MEM_RELEASE);
        SetLastErrorMsg("CreateRemoteThread failed");
        return false;
    }
    WaitForSingleObject(th, 15000);
    DWORD exitCode = 0;
    GetExitCodeThread(th, &exitCode);
    CloseHandle(th);
    VirtualFreeEx(pm.GetHandle(), remote, 0, MEM_RELEASE);

    if (exitCode == 0) {
        SetLastErrorMsg("LoadLibraryW in target failed");
        return false;
    }

    remoteModule_ = (HMODULE)(ULONG_PTR)exitCode;
    injected_ = true;
    if (!HookIpc_OpenMapping(pm.GetPid())) {
        SetLastErrorMsg("Hook DLL loaded but IPC mapping missing");
        return false;
    }
    return true;
}

bool InjectManager::UninjectInternal(DWORD waitMs) {
    if (!injected_) return true;
    auto& pm = ProcessManager::Instance();
    if (!pm.IsAttached()) {
        injected_ = false;
        HookIpc_CloseMapping();
        return true;
    }
    HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
    auto pFreeLibrary = GetProcAddress(k32, "FreeLibrary");
    HANDLE th = CreateRemoteThread(pm.GetHandle(), nullptr, 0,
        (LPTHREAD_START_ROUTINE)pFreeLibrary, remoteModule_, 0, nullptr);
    if (th) {
        WaitForSingleObject(th, waitMs);
        CloseHandle(th);
    }
    injected_ = false;
    remoteModule_ = nullptr;
    HookIpc_CloseMapping();
    return true;
}

bool InjectManager::Uninject() {
    return UninjectInternal(5000);
}

bool InjectManager::UninjectFast() {
    return UninjectInternal(500);
}

bool InjectManager::SendCommand(DWORD cmdType) {
    if (!block_) return false;
    InterlockedExchange(&block_->command.cmdAck, 0);
    InterlockedExchange(&block_->command.cmdType, (LONG)cmdType);
    for (int i = 0; i < 100; ++i) {
        if (InterlockedCompareExchange(&block_->command.cmdAck, 0, 0) == 1)
            return true;
        Sleep(10);
    }
    return false;
}

bool InjectManager::GdiTraceStart(int x, int y, int w, int h) {
    if (!EnsureBlock()) return false;
    block_->command.filterX = x;
    block_->command.filterY = y;
    block_->command.filterW = w;
    block_->command.filterH = h;
    return SendCommand(GME_HOOK_CMD_GDI_START);
}

bool InjectManager::GdiTraceStop() {
    if (!EnsureBlock()) return false;
    return SendCommand(GME_HOOK_CMD_GDI_STOP);
}

bool InjectManager::GdiTracePoll(GME_GdiTextEvent* out, DWORD capacity, DWORD* outCount) {
    if (!outCount) return false;
    *outCount = 0;
    if (!EnsureBlock()) return false;
    DWORD n = 0;
    GME_GdiTextEvent tmp{};
    while (n < capacity && PopEvent(&tmp)) {
        out[n++] = tmp;
    }
    *outCount = n;
    return true;
}

void InjectManager::GdiTraceClear() {
    if (!block_) return;
    InterlockedExchange(&block_->readIndex, InterlockedCompareExchange(&block_->writeIndex, 0, 0));
}

bool InjectManager::GdiTraceSetFilter(const wchar_t* filterText) {
    if (!EnsureBlock()) return false;
    if (filterText)
        wcsncpy_s(block_->command.filterText, filterText, _TRUNCATE);
    else
        block_->command.filterText[0] = L'\0';
    return SendCommand(GME_HOOK_CMD_GDI_SET_FILTER);
}

bool InjectManager::HookSetMultiply(GME_UINT64 addr, GME_ValueType type, float mult) {
    if (!EnsureBlock()) return false;
    DWORD size = GetValueSize(type);
    if (size == 0) size = 4;
    block_->command.hookAddr = addr;
    block_->command.hookType = GME_INLINE_MULTIPLY_WRITE;
    block_->command.multiplier = mult;
    block_->command.freezeSize = size > 8 ? 8u : size;
    return SendCommand(GME_HOOK_CMD_INLINE_SET);
}

bool InjectManager::HookSetFreeze(GME_UINT64 addr, const void* value, DWORD size) {
    if (!EnsureBlock()) return false;
    block_->command.hookAddr = addr;
    block_->command.hookType = GME_INLINE_FREEZE_VALUE;
    block_->command.freezeSize = size > 8 ? 8u : size;
    memset(block_->command.freezeValue, 0, 8);
    if (value && size > 0)
        memcpy(block_->command.freezeValue, value, block_->command.freezeSize);
    return SendCommand(GME_HOOK_CMD_INLINE_SET);
}

bool InjectManager::HookSetIntercept(GME_UINT64 funcAddr, float mult) {
    if (!EnsureBlock()) return false;
    block_->command.funcAddr = funcAddr;
    block_->command.hookAddr = funcAddr;
    block_->command.hookType = GME_INLINE_INTERCEPT_FUNC;
    block_->command.multiplier = mult;
    return SendCommand(GME_HOOK_CMD_INLINE_SET);
}

bool InjectManager::HookSetInterceptFloat(GME_UINT64 funcAddr, float mult) {
    if (!EnsureBlock()) return false;
    block_->command.funcAddr = funcAddr;
    block_->command.hookAddr = funcAddr;
    block_->command.hookType = GME_INLINE_INTERCEPT_FUNC_FLOAT;
    block_->command.multiplier = mult;
    return SendCommand(GME_HOOK_CMD_INLINE_SET);
}

bool InjectManager::HookRemove(GME_UINT64 addr) {
    if (!EnsureBlock()) return false;
    block_->command.hookAddr = addr;
    return SendCommand(GME_HOOK_CMD_INLINE_REMOVE);
}

bool InjectManager::HookRemoveAll() {
    if (!EnsureBlock()) return false;
    return SendCommand(GME_HOOK_CMD_INLINE_REMOVE_ALL);
}

void InjectManager::OnDetach() {
    Uninject();
}

void InjectManager::OnDetachFast() {
    UninjectFast();
}

bool InjectManager::HookIpc_CreateMapping(DWORD pid) {
    HookIpc_CloseMapping();
    wchar_t name[64]{};
    swprintf_s(name, L"%s%u", GME_HOOK_MAPPING_PREFIX, pid);
    mapping_ = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0,
        sizeof(GME_HookSharedBlock), name);
    if (!mapping_) return false;
    block_ = static_cast<GME_HookSharedBlock*>(MapViewOfFile(mapping_, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(GME_HookSharedBlock)));
    if (!block_) {
        CloseHandle(mapping_);
        mapping_ = nullptr;
        return false;
    }
    ZeroMemory(block_, sizeof(GME_HookSharedBlock));
    return true;
}

bool InjectManager::HookIpc_OpenMapping(DWORD pid) {
    if (block_) return true;
    wchar_t name[64]{};
    swprintf_s(name, L"%s%u", GME_HOOK_MAPPING_PREFIX, pid);
    mapping_ = OpenFileMappingW(FILE_MAP_ALL_ACCESS, FALSE, name);
    if (!mapping_) return false;
    block_ = static_cast<GME_HookSharedBlock*>(MapViewOfFile(mapping_, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(GME_HookSharedBlock)));
    return block_ != nullptr;
}

void InjectManager::HookIpc_CloseMapping() {
    if (block_) {
        UnmapViewOfFile(block_);
        block_ = nullptr;
    }
    if (mapping_) {
        CloseHandle(mapping_);
        mapping_ = nullptr;
    }
}

bool InjectManager::EnsureBlock() {
    if (block_) return true;
    if (!ProcessManager::Instance().IsAttached()) {
        SetLastErrorMsg("Not attached");
        return false;
    }
    if (!injected_) {
        SetLastErrorMsg("Hook DLL not injected");
        return false;
    }
    return HookIpc_OpenMapping(ProcessManager::Instance().GetPid());
}

bool InjectManager::PopEvent(GME_GdiTextEvent* out) {
    if (!block_ || !out) return false;
    LONG r = InterlockedCompareExchange(&block_->readIndex, 0, 0);
    LONG w = InterlockedCompareExchange(&block_->writeIndex, 0, 0);
    if (r == w) return false;
    *out = block_->events[r];
    InterlockedExchange(&block_->readIndex, (r + 1) % GME_HOOK_EVENT_CAPACITY);
    return true;
}

} // namespace gme

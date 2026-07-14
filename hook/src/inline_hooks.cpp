#include "ipc_shared.h"
#include "inline_hooks.h"
#include "gdi_hooks.h"
#include "../include/gme_hook_ipc.h"
#include "../../engine/third_party/detours/src/detours.h"
#include <windows.h>
#include <cstring>

static PVOID g_vehHandle = nullptr;
static CRITICAL_SECTION g_hookCs;
static bool g_csInit = false;

struct FuncIntercept {
    GME_UINT64 funcAddr = 0;
    float multiplier = 1.f;
    PVOID target = nullptr;
    bool attached = false;
    int kind = 0; // 0=int, 1=float
};
static FuncIntercept g_funcHooks[GME_HOOK_MAX_INLINE]{};

static GME_InlineHookSlot* FindMemSlot(GME_UINT64 addr) {
    auto* block = HookIpc_GetBlock();
    if (!block) return nullptr;
    for (int i = 0; i < GME_HOOK_MAX_INLINE; ++i) {
        if (block->inlineHooks[i].active && block->inlineHooks[i].addr == addr)
            return &block->inlineHooks[i];
    }
    return nullptr;
}

static GME_InlineHookSlot* AllocMemSlot() {
    auto* block = HookIpc_GetBlock();
    if (!block) return nullptr;
    for (int i = 0; i < GME_HOOK_MAX_INLINE; ++i) {
        if (!block->inlineHooks[i].active)
            return &block->inlineHooks[i];
    }
    return nullptr;
}

static void ApplyMultiplyAt(GME_InlineHookSlot& slot) {
    if (slot.freezeSize >= 4) {
        int* p = (int*)(ULONG_PTR)slot.addr;
        __try { *p = (int)(*p * slot.multiplier); } __except (EXCEPTION_EXECUTE_HANDLER) {}
    } else if (slot.freezeSize >= 1) {
        unsigned char* p = (unsigned char*)(ULONG_PTR)slot.addr;
        __try { *p = (unsigned char)(*p * slot.multiplier); } __except (EXCEPTION_EXECUTE_HANDLER) {}
    }
}

static LONG WINAPI VehHandler(PEXCEPTION_POINTERS info) {
    if (!info || !info->ExceptionRecord) return EXCEPTION_CONTINUE_SEARCH;
    if (info->ExceptionRecord->ExceptionCode != EXCEPTION_GUARD_PAGE)
        return EXCEPTION_CONTINUE_SEARCH;

    EnterCriticalSection(&g_hookCs);
    auto* block = HookIpc_GetBlock();
    if (!block) { LeaveCriticalSection(&g_hookCs); return EXCEPTION_CONTINUE_SEARCH; }

    for (int i = 0; i < GME_HOOK_MAX_INLINE; ++i) {
        auto& slot = block->inlineHooks[i];
        if (!slot.active) continue;
        GME_UINT64 page = slot.addr & ~0xFFFull;
        GME_UINT64 faultPage = (GME_UINT64)(ULONG_PTR)info->ExceptionRecord->ExceptionAddress & ~0xFFFull;
        if (page != faultPage) continue;

        if (slot.hookType == GME_INLINE_FREEZE_VALUE && slot.freezeSize > 0) {
            memcpy((void*)(ULONG_PTR)slot.addr, slot.freezeValue,
                slot.freezeSize > 8 ? 8 : slot.freezeSize);
        } else if (slot.hookType == GME_INLINE_MULTIPLY_WRITE) {
            ApplyMultiplyAt(slot);
        }
        DWORD oldProt = 0;
        VirtualProtect((LPVOID)page, 0x1000, PAGE_READWRITE | PAGE_GUARD, &oldProt);
        LeaveCriticalSection(&g_hookCs);
        return EXCEPTION_CONTINUE_EXECUTION;
    }
    LeaveCriticalSection(&g_hookCs);
    return EXCEPTION_CONTINUE_SEARCH;
}

static bool ApplyPageGuard(GME_InlineHookSlot* slot) {
    if (!slot || !slot->active) return false;
    GME_UINT64 page = slot->addr & ~0xFFFull;
    DWORD old = 0;
    if (!VirtualProtect((LPVOID)page, 0x1000, PAGE_READWRITE | PAGE_GUARD, &old))
        return false;
    if (!g_vehHandle)
        g_vehHandle = AddVectoredExceptionHandler(1, VehHandler);
    return g_vehHandle != nullptr;
}

typedef int(__stdcall* IntFunc)();
static IntFunc g_trueIntFunc = nullptr;
static float g_interceptMult = 2.f;

static int __stdcall Hook_IntFunc() {
    int r = g_trueIntFunc ? g_trueIntFunc() : 0;
    return (int)(r * g_interceptMult);
}

typedef float(__fastcall* FloatFunc)();
static FloatFunc g_trueFloatFunc = nullptr;
static float g_floatInterceptMult = 2.f;

static float __fastcall Hook_FloatFunc() {
    float r = g_trueFloatFunc ? g_trueFloatFunc() : 0.f;
    return r * g_floatInterceptMult;
}

static bool AttachFuncIntercept(GME_UINT64 funcAddr, float mult, int kind) {
    for (int i = 0; i < GME_HOOK_MAX_INLINE; ++i) {
        if (g_funcHooks[i].attached && g_funcHooks[i].funcAddr == funcAddr)
            return true;
    }
    int slot = -1;
    for (int i = 0; i < GME_HOOK_MAX_INLINE; ++i) {
        if (!g_funcHooks[i].attached) { slot = i; break; }
    }
    if (slot < 0) return false;

    DetourTransactionBegin();
    DetourUpdateThread(GetCurrentThread());
    LONG err = NO_ERROR;

    if (kind == 1) {
        g_floatInterceptMult = mult;
        g_trueFloatFunc = (FloatFunc)(ULONG_PTR)funcAddr;
        g_funcHooks[slot].funcAddr = funcAddr;
        g_funcHooks[slot].multiplier = mult;
        g_funcHooks[slot].target = (PVOID)(ULONG_PTR)funcAddr;
        g_funcHooks[slot].kind = 1;
        err = DetourAttach(&g_funcHooks[slot].target, Hook_FloatFunc);
    } else {
        g_interceptMult = mult;
        g_trueIntFunc = (IntFunc)(ULONG_PTR)funcAddr;
        g_funcHooks[slot].funcAddr = funcAddr;
        g_funcHooks[slot].multiplier = mult;
        g_funcHooks[slot].target = (PVOID)(ULONG_PTR)funcAddr;
        g_funcHooks[slot].kind = 0;
        err = DetourAttach(&g_funcHooks[slot].target, Hook_IntFunc);
    }

    if (err != NO_ERROR) {
        DetourTransactionAbort();
        return false;
    }
    if (DetourTransactionCommit() != NO_ERROR) return false;
    g_funcHooks[slot].attached = true;
    return true;
}

static void DetachAllFuncIntercepts() {
    DetourTransactionBegin();
    DetourUpdateThread(GetCurrentThread());
    for (int i = 0; i < GME_HOOK_MAX_INLINE; ++i) {
        if (!g_funcHooks[i].attached) continue;
        if (g_funcHooks[i].kind == 1)
            DetourDetach(&g_funcHooks[i].target, Hook_FloatFunc);
        else
            DetourDetach(&g_funcHooks[i].target, Hook_IntFunc);
        g_funcHooks[i] = {};
    }
    DetourTransactionCommit();
    g_trueIntFunc = nullptr;
    g_trueFloatFunc = nullptr;
}

bool InlineHooks_Init() {
    if (!g_csInit) {
        InitializeCriticalSection(&g_hookCs);
        g_csInit = true;
    }
    return true;
}

bool InlineHooks_Set(const GME_HookCommand& cmd) {
    InlineHooks_Init();
    if (cmd.hookType == GME_INLINE_INTERCEPT_FUNC) {
        return AttachFuncIntercept(cmd.funcAddr ? cmd.funcAddr : cmd.hookAddr, cmd.multiplier, 0);
    }
    if (cmd.hookType == GME_INLINE_INTERCEPT_FUNC_FLOAT) {
        return AttachFuncIntercept(cmd.funcAddr ? cmd.funcAddr : cmd.hookAddr, cmd.multiplier, 1);
    }

    EnterCriticalSection(&g_hookCs);
    GME_InlineHookSlot* existing = FindMemSlot(cmd.hookAddr);
    GME_InlineHookSlot* slot = existing ? existing : AllocMemSlot();
    if (!slot) { LeaveCriticalSection(&g_hookCs); return false; }

    slot->addr = cmd.hookAddr;
    slot->hookType = cmd.hookType;
    slot->multiplier = cmd.multiplier;
    slot->freezeSize = cmd.freezeSize > 8 ? 8u : cmd.freezeSize;
    memcpy(slot->freezeValue, cmd.freezeValue, slot->freezeSize);
    slot->active = TRUE;

    if (cmd.hookType == GME_INLINE_MULTIPLY_WRITE)
        ApplyMultiplyAt(*slot);

    bool ok = ApplyPageGuard(slot);
    LeaveCriticalSection(&g_hookCs);
    return ok;
}

bool InlineHooks_Remove(GME_UINT64 addr) {
    EnterCriticalSection(&g_hookCs);
    GME_InlineHookSlot* slot = FindMemSlot(addr);
    if (slot) slot->active = FALSE;
    LeaveCriticalSection(&g_hookCs);
    return true;
}

void InlineHooks_RemoveAll() {
    EnterCriticalSection(&g_hookCs);
    auto* block = HookIpc_GetBlock();
    if (block) {
        for (int i = 0; i < GME_HOOK_MAX_INLINE; ++i)
            block->inlineHooks[i].active = FALSE;
    }
    LeaveCriticalSection(&g_hookCs);
    DetachAllFuncIntercepts();
}

void InlineHooks_ProcessCommand() {
    auto* block = HookIpc_GetBlock();
    if (!block) return;
    LONG cmd = InterlockedCompareExchange(&block->command.cmdType, 0, 0);
    if (cmd == GME_HOOK_CMD_NONE) return;

    switch (cmd) {
    case GME_HOOK_CMD_GDI_START:
        GdiHooks_SetEnabled(true);
        InterlockedExchange(&block->command.cmdAck, 1);
        break;
    case GME_HOOK_CMD_GDI_STOP:
        GdiHooks_SetEnabled(false);
        InterlockedExchange(&block->command.cmdAck, 1);
        break;
    case GME_HOOK_CMD_GDI_SET_FILTER:
        InterlockedExchange(&block->command.cmdAck, 1);
        break;
    case GME_HOOK_CMD_INLINE_SET:
        InlineHooks_Set(block->command);
        InterlockedExchange(&block->command.cmdAck, 1);
        break;
    case GME_HOOK_CMD_INLINE_REMOVE:
        InlineHooks_Remove(block->command.hookAddr);
        InterlockedExchange(&block->command.cmdAck, 1);
        break;
    case GME_HOOK_CMD_INLINE_REMOVE_ALL:
        InlineHooks_RemoveAll();
        InterlockedExchange(&block->command.cmdAck, 1);
        break;
    default:
        break;
    }
    InterlockedExchange(&block->command.cmdType, GME_HOOK_CMD_NONE);
}

void InlineHooks_Shutdown() {
    InlineHooks_RemoveAll();
    if (g_vehHandle) {
        RemoveVectoredExceptionHandler(g_vehHandle);
        g_vehHandle = nullptr;
    }
}

#include "ipc_shared.h"
#include "../include/gme_hook_ipc.h"
#include <stdio.h>

static GME_HookSharedBlock* g_block = nullptr;
static HANDLE g_mapping = nullptr;

static void BuildMappingName(wchar_t* out, DWORD cap, DWORD pid) {
    swprintf_s(out, cap, L"%s%u", GME_HOOK_MAPPING_PREFIX, pid);
}

bool HookIpc_Create(DWORD pid) {
    if (g_block) return true;
    wchar_t name[64]{};
    BuildMappingName(name, 64, pid);
    g_mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0,
        sizeof(GME_HookSharedBlock), name);
    if (!g_mapping) return false;
    g_block = static_cast<GME_HookSharedBlock*>(MapViewOfFile(g_mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(GME_HookSharedBlock)));
    if (!g_block) {
        CloseHandle(g_mapping);
        g_mapping = nullptr;
        return false;
    }
    ZeroMemory(g_block, sizeof(GME_HookSharedBlock));
    g_block->dllReady = 1;
    return true;
}

bool HookIpc_Open(DWORD pid) {
    if (g_block) return true;
    wchar_t name[64]{};
    BuildMappingName(name, 64, pid);
    g_mapping = OpenFileMappingW(FILE_MAP_ALL_ACCESS, FALSE, name);
    if (!g_mapping) return false;
    g_block = static_cast<GME_HookSharedBlock*>(MapViewOfFile(g_mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(GME_HookSharedBlock)));
    return g_block != nullptr;
}

GME_HookSharedBlock* HookIpc_GetBlock() { return g_block; }

void HookIpc_Close() {
    if (g_block) {
        UnmapViewOfFile(g_block);
        g_block = nullptr;
    }
    if (g_mapping) {
        CloseHandle(g_mapping);
        g_mapping = nullptr;
    }
}

bool HookIpc_TextFilterPass(const wchar_t* text) {
    if (!g_block || !text) return true;
    if (g_block->command.filterText[0] == L'\0') return true;
    return wcsstr(text, g_block->command.filterText) != nullptr;
}

void HookIpc_PushGdiEvent(int x, int y, GME_UINT64 rip, const wchar_t* text) {
    if (!g_block || !g_block->gdiEnabled) return;
    if (!HookIpc_TextFilterPass(text)) return;
    LONG w = InterlockedCompareExchange(&g_block->writeIndex, 0, 0);
    LONG r = InterlockedCompareExchange(&g_block->readIndex, 0, 0);
    LONG next = (w + 1) % GME_HOOK_EVENT_CAPACITY;
    if (next == r) return;

    GME_GdiTextEvent& ev = g_block->events[w];
    ev.tick = GetTickCount();
    ev.x = x;
    ev.y = y;
    ev.rip = rip;
    ev.stackDepth = 0;
    void* frames[GME_GDI_MAX_STACK_FRAMES + 2]{};
    USHORT captured = CaptureStackBackTrace(2, GME_GDI_MAX_STACK_FRAMES, frames, nullptr);
    ev.stackDepth = captured;
    for (USHORT i = 0; i < captured && i < GME_GDI_MAX_STACK_FRAMES; ++i)
        ev.stackFrames[i] = (GME_UINT64)(ULONG_PTR)frames[i];
    wcsncpy_s(ev.text, text ? text : L"", _TRUNCATE);
    InterlockedExchange(&g_block->writeIndex, next);
}

bool HookIpc_PopGdiEvent(GME_GdiTextEvent* out) {
    if (!g_block || !out) return false;
    LONG r = InterlockedCompareExchange(&g_block->readIndex, 0, 0);
    LONG w = InterlockedCompareExchange(&g_block->writeIndex, 0, 0);
    if (r == w) return false;
    *out = g_block->events[r];
    InterlockedExchange(&g_block->readIndex, (r + 1) % GME_HOOK_EVENT_CAPACITY);
    return true;
}

bool HookIpc_RectFilterPass(int x, int y) {
    if (!g_block) return true;
    const auto& cmd = g_block->command;
    if (cmd.filterW <= 0 || cmd.filterH <= 0) return true;
    return x >= cmd.filterX && x < cmd.filterX + cmd.filterW &&
           y >= cmd.filterY && y < cmd.filterY + cmd.filterH;
}

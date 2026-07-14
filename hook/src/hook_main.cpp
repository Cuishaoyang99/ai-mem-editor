#include "ipc_shared.h"
#include "gdi_hooks.h"
#include "inline_hooks.h"
#include "../include/gme_hook_ipc.h"
#include <windows.h>

static HANDLE g_cmdThread = nullptr;
static volatile LONG g_stop = 0;

static DWORD WINAPI CommandThread(LPVOID) {
    while (InterlockedCompareExchange(&g_stop, 0, 0) == 0) {
        InlineHooks_ProcessCommand();
        Sleep(50);
    }
    return 0;
}

BOOL APIENTRY DllMain(HMODULE hModule, DWORD reason, LPVOID) {
    switch (reason) {
    case DLL_PROCESS_ATTACH:
        DisableThreadLibraryCalls(hModule);
        if (!HookIpc_Create(GetCurrentProcessId())) return FALSE;
        if (!GdiHooks_Install()) return FALSE;
        InlineHooks_Init();
        InterlockedExchange(&g_stop, 0);
        g_cmdThread = CreateThread(nullptr, 0, CommandThread, nullptr, 0, nullptr);
        break;
    case DLL_PROCESS_DETACH:
        InterlockedExchange(&g_stop, 1);
        if (g_cmdThread) {
            WaitForSingleObject(g_cmdThread, 2000);
            CloseHandle(g_cmdThread);
            g_cmdThread = nullptr;
        }
        InlineHooks_Shutdown();
        GdiHooks_Remove();
        HookIpc_Close();
        break;
    }
    return TRUE;
}

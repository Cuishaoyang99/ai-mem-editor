#pragma once

#include "../include/gme_hook_ipc.h"

bool HookIpc_Create(DWORD pid);
bool HookIpc_Open(DWORD pid);
GME_HookSharedBlock* HookIpc_GetBlock();
void HookIpc_Close();
void HookIpc_PushGdiEvent(int x, int y, unsigned long long rip, const wchar_t* text);
bool HookIpc_PopGdiEvent(GME_GdiTextEvent* out);
bool HookIpc_RectFilterPass(int x, int y);
bool HookIpc_TextFilterPass(const wchar_t* text);

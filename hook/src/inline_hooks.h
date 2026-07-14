#pragma once

#include "../include/gme_hook_ipc.h"

bool InlineHooks_Init();
bool InlineHooks_Set(const GME_HookCommand& cmd);
bool InlineHooks_Remove(unsigned long long addr);
void InlineHooks_RemoveAll();
void InlineHooks_ProcessCommand();
void InlineHooks_Shutdown();

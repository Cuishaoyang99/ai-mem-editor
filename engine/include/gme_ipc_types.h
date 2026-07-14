#pragma once

#include <windows.h>

#ifndef GME_UINT64
typedef unsigned long long GME_UINT64;
#endif

#define GME_HOOK_MAPPING_PREFIX L"Local\\GME_Hook_"
#define GME_HOOK_EVENT_CAPACITY 256
#define GME_HOOK_MAX_TEXT 256
#define GME_HOOK_MAX_INLINE 8
#define GME_HOOK_MAX_MODULE 260

#define GME_HOOK_CMD_NONE           0
#define GME_HOOK_CMD_GDI_START      1
#define GME_HOOK_CMD_GDI_STOP       2
#define GME_HOOK_CMD_INLINE_SET     3
#define GME_HOOK_CMD_INLINE_REMOVE  4
#define GME_HOOK_CMD_INLINE_REMOVE_ALL 5
#define GME_HOOK_CMD_GDI_SET_FILTER    6
#define GME_HOOK_MAX_FILTER_TEXT 64
#define GME_GDI_MAX_STACK_FRAMES 8

#define GME_INLINE_MULTIPLY_WRITE   0
#define GME_INLINE_FREEZE_VALUE     1
#define GME_INLINE_INTERCEPT_FUNC   2
#define GME_INLINE_INTERCEPT_FUNC_FLOAT 3

typedef struct {
    volatile LONG cmdType;
    volatile LONG cmdAck;
    int filterX;
    int filterY;
    int filterW;
    int filterH;
    GME_UINT64 hookAddr;
    DWORD hookType;
    float multiplier;
    unsigned char freezeValue[8];
    DWORD freezeSize;
    GME_UINT64 funcAddr;
    wchar_t filterText[GME_HOOK_MAX_FILTER_TEXT];
} GME_HookCommand;

typedef struct {
    DWORD tick;
    int x;
    int y;
    GME_UINT64 rip;
    DWORD stackDepth;
    GME_UINT64 stackFrames[GME_GDI_MAX_STACK_FRAMES];
    wchar_t text[GME_HOOK_MAX_TEXT];
} GME_GdiTextEvent;

typedef struct {
    GME_UINT64 addr;
    DWORD hookType;
    float multiplier;
    unsigned char freezeValue[8];
    DWORD freezeSize;
    BOOL active;
} GME_InlineHookSlot;

typedef struct {
    volatile LONG writeIndex;
    volatile LONG readIndex;
    volatile LONG gdiEnabled;
    volatile LONG dllReady;
    GME_HookCommand command;
    GME_InlineHookSlot inlineHooks[GME_HOOK_MAX_INLINE];
    GME_GdiTextEvent events[GME_HOOK_EVENT_CAPACITY];
} GME_HookSharedBlock;

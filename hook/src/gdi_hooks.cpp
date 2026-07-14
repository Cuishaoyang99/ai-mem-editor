#include "ipc_shared.h"
#include "../include/gme_hook_ipc.h"
#include "../../engine/third_party/detours/src/detours.h"
#include <intrin.h>
#include <windows.h>
#include <wingdi.h>
#include <winuser.h>

#pragma comment(lib, "gdi32.lib")
#pragma comment(lib, "user32.lib")

static BOOL (WINAPI* True_TextOutW)(HDC, int, int, LPCWSTR, int) = TextOutW;
static BOOL (WINAPI* True_ExtTextOutW)(HDC, int, int, UINT, const RECT*, LPCWSTR, UINT, const INT*) = ExtTextOutW;
static int  (WINAPI* True_DrawTextW)(HDC, LPCWSTR, int, LPRECT, UINT) = DrawTextW;
static int  (WINAPI* True_DrawTextExW)(HDC, LPWSTR, int, LPRECT, UINT, LPDRAWTEXTPARAMS) = DrawTextExW;

static void RecordText(int x, int y, LPCWSTR text, int cch) {
    if (!text || cch <= 0) return;
    if (!HookIpc_RectFilterPass(x, y)) return;
    wchar_t buf[GME_HOOK_MAX_TEXT]{};
    wcsncpy_s(buf, text, (cch < 0) ? wcslen(text) : (size_t)cch);
    HookIpc_PushGdiEvent(x, y, (GME_UINT64)(ULONG_PTR)_ReturnAddress(), buf);
}

static BOOL WINAPI Hook_TextOutW(HDC hdc, int x, int y, LPCWSTR lpString, int c) {
    RecordText(x, y, lpString, c);
    return True_TextOutW(hdc, x, y, lpString, c);
}

static BOOL WINAPI Hook_ExtTextOutW(HDC hdc, int x, int y, UINT o, const RECT* r, LPCWSTR s, UINT c, const INT* dx) {
    RecordText(x, y, s, (int)c);
    return True_ExtTextOutW(hdc, x, y, o, r, s, c, dx);
}

static int WINAPI Hook_DrawTextW(HDC hdc, LPCWSTR lpchText, int cchText, LPRECT lprc, UINT format) {
    if (lprc) RecordText(lprc->left, lprc->top, lpchText, cchText);
    return True_DrawTextW(hdc, lpchText, cchText, lprc, format);
}

static int WINAPI Hook_DrawTextExW(HDC hdc, LPWSTR lpchText, int cchText, LPRECT lprc, UINT format, LPDRAWTEXTPARAMS lpdtp) {
    if (lprc) RecordText(lprc->left, lprc->top, lpchText, cchText);
    return True_DrawTextExW(hdc, lpchText, cchText, lprc, format, lpdtp);
}

bool GdiHooks_Install() {
    DetourRestoreAfterWith();
    DetourTransactionBegin();
    DetourUpdateThread(GetCurrentThread());
    DetourAttach(&(PVOID&)True_TextOutW, Hook_TextOutW);
    DetourAttach(&(PVOID&)True_ExtTextOutW, Hook_ExtTextOutW);
    DetourAttach(&(PVOID&)True_DrawTextW, Hook_DrawTextW);
    DetourAttach(&(PVOID&)True_DrawTextExW, Hook_DrawTextExW);
    return DetourTransactionCommit() == NO_ERROR;
}

void GdiHooks_Remove() {
    DetourTransactionBegin();
    DetourUpdateThread(GetCurrentThread());
    DetourDetach(&(PVOID&)True_TextOutW, Hook_TextOutW);
    DetourDetach(&(PVOID&)True_ExtTextOutW, Hook_ExtTextOutW);
    DetourDetach(&(PVOID&)True_DrawTextW, Hook_DrawTextW);
    DetourDetach(&(PVOID&)True_DrawTextExW, Hook_DrawTextExW);
    DetourTransactionCommit();
}

void GdiHooks_SetEnabled(bool enabled) {
    auto* block = HookIpc_GetBlock();
    if (block) InterlockedExchange(&block->gdiEnabled, enabled ? 1 : 0);
}

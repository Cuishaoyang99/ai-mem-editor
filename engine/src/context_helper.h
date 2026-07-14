#pragma once

#include "../include/gme_api.h"
#include <windows.h>

#ifdef _WIN64

inline DWORD64 GmeCtxPc(const CONTEXT& ctx) { return ctx.Rip; }
inline DWORD64 GmeCtxSp(const CONTEXT& ctx) { return ctx.Rsp; }
inline DWORD64 GmeCtxBp(const CONTEXT& ctx) { return ctx.Rbp; }
inline void GmeCtxSetDr(CONTEXT& ctx, int i, DWORD64 addr) {
    switch (i) {
    case 0: ctx.Dr0 = addr; break;
    case 1: ctx.Dr1 = addr; break;
    case 2: ctx.Dr2 = addr; break;
    case 3: ctx.Dr3 = addr; break;
    }
}
inline DWORD64& GmeCtxDr7(CONTEXT& ctx) { return ctx.Dr7; }
inline DWORD64& GmeCtxDr6(CONTEXT& ctx) { return ctx.Dr6; }

inline void GmeFillHitRegisters(const CONTEXT& ctx, GME_BpHitInfo* out) {
    out->rax = ctx.Rax; out->rbx = ctx.Rbx; out->rcx = ctx.Rcx; out->rdx = ctx.Rdx;
    out->rsi = ctx.Rsi; out->rdi = ctx.Rdi; out->rsp = ctx.Rsp; out->rbp = ctx.Rbp;
    out->rip = ctx.Rip;
    out->r8 = ctx.R8; out->r9 = ctx.R9; out->r10 = ctx.R10; out->r11 = ctx.R11;
    out->r12 = ctx.R12; out->r13 = ctx.R13; out->r14 = ctx.R14; out->r15 = ctx.R15;
}

#else

inline DWORD64 GmeCtxPc(const CONTEXT& ctx) { return ctx.Eip; }
inline DWORD64 GmeCtxSp(const CONTEXT& ctx) { return ctx.Esp; }
inline DWORD64 GmeCtxBp(const CONTEXT& ctx) { return ctx.Ebp; }
inline void GmeCtxSetDr(CONTEXT& ctx, int i, DWORD64 addr) {
    switch (i) {
    case 0: ctx.Dr0 = static_cast<DWORD>(addr); break;
    case 1: ctx.Dr1 = static_cast<DWORD>(addr); break;
    case 2: ctx.Dr2 = static_cast<DWORD>(addr); break;
    case 3: ctx.Dr3 = static_cast<DWORD>(addr); break;
    }
}
inline DWORD64& GmeCtxDr7(CONTEXT& ctx) { return reinterpret_cast<DWORD64&>(ctx.Dr7); }

inline void GmeFillHitRegisters(const CONTEXT& ctx, GME_BpHitInfo* out) {
    out->rax = ctx.Eax; out->rbx = ctx.Ebx; out->rcx = ctx.Ecx; out->rdx = ctx.Edx;
    out->rsi = ctx.Esi; out->rdi = ctx.Edi; out->rsp = ctx.Esp; out->rbp = ctx.Ebp;
    out->rip = ctx.Eip;
    out->r8 = out->r9 = out->r10 = out->r11 = out->r12 = out->r13 = out->r14 = out->r15 = 0;
}

#endif

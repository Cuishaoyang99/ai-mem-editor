#include "internal.h"
#include "context_helper.h"
#include <tlhelp32.h>

#pragma comment(lib, "dbghelp.lib")

namespace gme {

extern bool DisassembleAround(GME_UINT64 rip, GME_BpHitInfo* out, int lineCount);
extern bool CaptureStackWalk(HANDLE hThread, const CONTEXT& ctx, GME_BpHitInfo* out);

BreakpointManager& BreakpointManager::Instance() {
    static BreakpointManager inst;
    return inst;
}

static DWORD GetAccessType(GME_BpAccess access) {
    switch (access) {
    case GME_BP_ACCESS_WRITE: return 1;      // DR7: write
    case GME_BP_ACCESS_READWRITE: return 3;  // DR7: read/write
    case GME_BP_ACCESS_READ:
        // x86 硬件断点无纯 read；映射为 read/write，避免 type=0（执行断点）
        return 3;
    default: return 3;
    }
}

static DWORD64 GetDr7LenEncoding(DWORD sizeBytes) {
    switch (sizeBytes) {
    case 1: return 0ull;
    case 2: return 1ull;
    case 8: return 3ull;
    default: return 2ull; // 4 bytes
    }
}

static void SetDr7Bits(DWORD64& dr7, DWORD slot, GME_BpAccess access, bool enable, DWORD sizeBytes) {
    dr7 &= ~(0xFull << (16 + slot * 4));
    dr7 &= ~(3ull << (slot * 2));
    if (enable) {
        dr7 |= (GetDr7LenEncoding(sizeBytes) << (18 + slot * 4));
        dr7 |= (static_cast<DWORD64>(GetAccessType(access)) << (16 + slot * 4));
        dr7 |= (1ull << (slot * 2));
        dr7 |= (1ull << (slot * 2 + 1));
    }
}

bool BreakpointManager::ApplyHwBreakpointsToThread(HANDLE hThread) {
    CONTEXT ctx{};
    ctx.ContextFlags = CONTEXT_DEBUG_REGISTERS;
    if (!GetThreadContext(hThread, &ctx))
        return false;

    GmeCtxSetDr(ctx, 0, breakpoints_[0].active ? breakpoints_[0].address : 0);
    GmeCtxSetDr(ctx, 1, breakpoints_[1].active ? breakpoints_[1].address : 0);
    GmeCtxSetDr(ctx, 2, breakpoints_[2].active ? breakpoints_[2].address : 0);
    GmeCtxSetDr(ctx, 3, breakpoints_[3].active ? breakpoints_[3].address : 0);

    GmeCtxDr7(ctx) = 0;
    for (DWORD i = 0; i < 4; ++i) {
        if (breakpoints_[i].active)
            SetDr7Bits(GmeCtxDr7(ctx), i, breakpoints_[i].access, true, breakpoints_[i].sizeBytes);
    }

    return SetThreadContext(hThread, &ctx) != FALSE;
}

void BreakpointManager::CaptureHitInfo(const CONTEXT& ctx, GME_BpHitInfo* out) {
    if (!out) return;
    GmeFillHitRegisters(ctx, out);
}

void BreakpointManager::CaptureDisasm(GME_UINT64 rip, GME_BpHitInfo* out) {
    DisassembleAround(rip, out, GME_MAX_DISASM_LINES);
}

void BreakpointManager::CaptureStackTrace(HANDLE hThread, const CONTEXT& ctx, GME_BpHitInfo* out) {
    CaptureStackWalk(hThread, ctx, out);
}

bool BreakpointManager::StartDebugSession() {
    if (debugActive_.load()) return true;
    if (!ProcessManager::Instance().IsAttached()) {
        SetLastErrorMsg("Not attached");
        return false;
    }

    debugEvent_ = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    hitEvent_ = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!debugEvent_ || !hitEvent_) {
        SetLastErrorMsg("CreateEvent failed");
        return false;
    }

    stopDebug_.store(false);
    debugPid_ = ProcessManager::Instance().GetPid();
    debugThread_ = std::thread(&BreakpointManager::DebugThreadProc, this);
    debugActive_.store(true);
    return true;
}

bool BreakpointManager::StopDebugSession() {
    if (!debugActive_.load()) return true;
    stopDebug_.store(true);
    if (debugEvent_) SetEvent(debugEvent_);
    if (debugThread_.joinable()) debugThread_.join();
    debugActive_.store(false);
    if (debugEvent_) { CloseHandle(debugEvent_); debugEvent_ = nullptr; }
    if (hitEvent_) { CloseHandle(hitEvent_); hitEvent_ = nullptr; }
    RemoveAllHwBreakpoints();
    return true;
}

bool BreakpointManager::SetHwBreakpoint(GME_UINT64 addr, GME_BpAccess access, DWORD slot) {
    return SetHwBreakpointEx(addr, access, slot, 4, false);
}

bool BreakpointManager::SetHwBreakpointEx(GME_UINT64 addr, GME_BpAccess access, DWORD slot, DWORD sizeBytes, bool oneShot) {
    if (slot > 3) {
        SetLastErrorMsg("Invalid breakpoint slot (0-3)");
        return false;
    }
    if (sizeBytes != 1 && sizeBytes != 2 && sizeBytes != 4 && sizeBytes != 8)
        sizeBytes = 4;
    if (!debugActive_.load()) {
        if (!StartDebugSession()) return false;
    }

    std::lock_guard<std::mutex> lock(mutex_);
    breakpoints_[slot].active = true;
    breakpoints_[slot].address = addr;
    breakpoints_[slot].access = access;
    breakpoints_[slot].sizeBytes = sizeBytes;
    breakpoints_[slot].oneShot = oneShot;

    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
    if (snap != INVALID_HANDLE_VALUE) {
        THREADENTRY32 te{};
        te.dwSize = sizeof(te);
        if (Thread32First(snap, &te)) {
            do {
                if (te.th32OwnerProcessID == debugPid_) {
                    HANDLE ht = OpenThread(THREAD_GET_CONTEXT | THREAD_SET_CONTEXT | THREAD_SUSPEND_RESUME, FALSE, te.th32ThreadID);
                    if (ht) {
                        ApplyHwBreakpointsToThread(ht);
                        CloseHandle(ht);
                    }
                }
            } while (Thread32Next(snap, &te));
        }
        CloseHandle(snap);
    }
    return true;
}

bool BreakpointManager::RemoveHwBreakpoint(DWORD slot) {
    if (slot > 3) return false;
    std::lock_guard<std::mutex> lock(mutex_);
    breakpoints_[slot] = {};
    return true;
}

bool BreakpointManager::RemoveAllHwBreakpoints() {
    std::lock_guard<std::mutex> lock(mutex_);
    for (auto& bp : breakpoints_) bp = {};
    return true;
}

void BreakpointManager::DebugThreadProc() {
    if (!DebugActiveProcess(debugPid_)) {
        SetLastErrorMsg("DebugActiveProcess failed");
        debugActive_.store(false);
        return;
    }

    DEBUG_EVENT de{};
    while (!stopDebug_.load()) {
        if (!WaitForDebugEvent(&de, 100)) continue;

        DWORD continueStatus = DBG_CONTINUE;
        if (de.dwDebugEventCode == EXCEPTION_DEBUG_EVENT) {
            const EXCEPTION_RECORD& er = de.u.Exception.ExceptionRecord;
            if (er.ExceptionCode == EXCEPTION_SINGLE_STEP ||
                er.ExceptionCode == EXCEPTION_BREAKPOINT ||
                er.ExceptionCode == 0x80000004L) {
                CONTEXT ctx{};
                ctx.ContextFlags = CONTEXT_FULL | CONTEXT_DEBUG_REGISTERS;
                HANDLE hThread = OpenThread(THREAD_GET_CONTEXT | THREAD_ALL_ACCESS, FALSE, de.dwThreadId);
                if (hThread) {
                    if (GetThreadContext(hThread, &ctx)) {
                        DWORD hitSlot = 4;
                        bool oneShot = false;
                        {
                            std::lock_guard<std::mutex> lock(mutex_);
                            lastHit_ = {};
                            lastHit_.rip = GmeCtxPc(ctx);
                            const DWORD64 dr6 = GmeCtxDr6(ctx);
                            for (DWORD i = 0; i < 4; ++i) {
                                if (breakpoints_[i].active && (dr6 & (1ull << i))) {
                                    lastHit_.slot = i;
                                    lastHit_.address = breakpoints_[i].address;
                                    lastHit_.access = breakpoints_[i].access;
                                    hitSlot = i;
                                    oneShot = breakpoints_[i].oneShot;
                                    break;
                                }
                            }
                            if (lastHit_.slot == 0 && lastHit_.address == 0) {
                                for (DWORD i = 0; i < 4; ++i) {
                                    if (breakpoints_[i].active) {
                                        lastHit_.slot = i;
                                        lastHit_.address = breakpoints_[i].address;
                                        lastHit_.access = breakpoints_[i].access;
                                        hitSlot = i;
                                        oneShot = breakpoints_[i].oneShot;
                                        break;
                                    }
                                }
                            }
                            CaptureHitInfo(ctx, &lastHit_);
                            CaptureDisasm(GmeCtxPc(ctx), &lastHit_);
                            CaptureStackTrace(hThread, ctx, &lastHit_);
                            hitPending_ = true;
                            if (oneShot && hitSlot < 4)
                                breakpoints_[hitSlot] = {};
                        }
                        if (hitEvent_) SetEvent(hitEvent_);
                        GmeCtxDr6(ctx) = 0;
                        SetThreadContext(hThread, &ctx);
                        if (oneShot && hitSlot < 4)
                            ApplyHwBreakpointsToThread(hThread);
                    }
                    CloseHandle(hThread);
                }
                continueStatus = DBG_CONTINUE;
            }
        } else if (de.dwDebugEventCode == CREATE_THREAD_DEBUG_EVENT) {
            ApplyHwBreakpointsToThread(de.u.CreateThread.hThread);
        }

        ContinueDebugEvent(de.dwProcessId, de.dwThreadId, continueStatus);
    }

    DebugActiveProcessStop(debugPid_);
}

bool BreakpointManager::WaitBreakpoint(GME_BpHitInfo* out, DWORD timeoutMs) {
    if (!hitEvent_) return false;
    DWORD wait = WaitForSingleObject(hitEvent_, timeoutMs);
    if (wait != WAIT_OBJECT_0) return false;
    std::lock_guard<std::mutex> lock(mutex_);
    if (!hitPending_ || !out) return false;
    *out = lastHit_;
    hitPending_ = false;
    ResetEvent(hitEvent_);
    return true;
}

bool BreakpointManager::ContinueDebug() {
    return true;
}

} // namespace gme

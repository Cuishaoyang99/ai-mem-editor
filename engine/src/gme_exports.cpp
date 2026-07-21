#include "../include/gme_api.h"
#include "internal.h"

extern "C" {

GME_EXPORT const char* GME_CALL GME_GetLastErrorMessage(void) {
    return gme::GetLastErrorMsg();
}

GME_EXPORT DWORD GME_CALL GME_GetValueTypeSize(GME_ValueType type) {
    return gme::GetValueSize(type);
}

GME_EXPORT BOOL GME_CALL GME_EnableDebugPrivilege(void) {
    return gme::ProcessManager::Instance().EnableDebugPrivilege() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_AttachProcess(DWORD pid) {
    return gme::ProcessManager::Instance().Attach(pid) ? TRUE : FALSE;
}

GME_EXPORT void GME_CALL GME_DetachProcess(void) {
    gme::BreakpointManager::Instance().StopDebugSession();
    gme::ProcessManager::Instance().Detach();
}

GME_EXPORT void GME_CALL GME_DetachProcessFast(void) {
    gme::BreakpointManager::Instance().StopDebugSession();
    gme::ProcessManager::Instance().DetachFast();
}

GME_EXPORT BOOL GME_CALL GME_IsAttached(void) {
    return gme::ProcessManager::Instance().IsAttached() ? TRUE : FALSE;
}

GME_EXPORT DWORD GME_CALL GME_GetAttachedPid(void) {
    return gme::ProcessManager::Instance().GetPid();
}

GME_EXPORT BOOL GME_CALL GME_EnumProcesses(GME_ProcessInfo* buffer, DWORD capacity, DWORD* outCount) {
    return gme::ProcessManager::Instance().EnumerateProcesses(buffer, capacity, outCount) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_SuspendProcess(void) {
    return gme::ProcessManager::Instance().SuspendTarget() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_ResumeProcess(void) {
    return gme::ProcessManager::Instance().ResumeTarget() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_IsProcessSuspended(void) {
    return gme::ProcessManager::Instance().IsSuspended() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_ReadMemory(GME_UINT64 addr, void* buf, DWORD size) {
    return gme::ProcessManager::Instance().ReadMemory(addr, buf, size) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_WriteMemory(GME_UINT64 addr, const void* buf, DWORD size) {
    return gme::ProcessManager::Instance().WriteMemory(addr, buf, size) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_QueryModuleInfo(GME_UINT64 addr, char* moduleName, DWORD nameSize, GME_UINT64* moduleOffset) {
    return gme::ProcessManager::Instance().QueryModuleInfo(addr, moduleName, nameSize, moduleOffset) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_QueryAddressInfo(GME_UINT64 addr, char* moduleName, DWORD nameSize, GME_UINT64* moduleOffset, DWORD* protect) {
    return gme::ProcessManager::Instance().QueryAddressInfo(addr, moduleName, nameSize, moduleOffset, protect) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_EnumModules(GME_ModuleInfo* buffer, DWORD capacity, DWORD* outCount) {
    return gme::ProcessManager::Instance().EnumerateModules(buffer, capacity, outCount) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_StartScan(GME_ScanMode mode, GME_ValueType type, const void* value, DWORD valueSize, DWORD encRules, DWORD scanFlags) {
    return gme::MemoryScanner::Instance().StartScan(mode, type, value, valueSize, encRules, scanFlags) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_NextScan(GME_FuzzyFilter filter) {
    return gme::MemoryScanner::Instance().NextScan(filter) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_NextScanEx(GME_FuzzyFilter filter, GME_ValueType type, const void* value, DWORD valueSize, DWORD scanFlags) {
    return gme::MemoryScanner::Instance().NextScanEx(filter, type, value, valueSize, scanFlags) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_GetLastScanMode(GME_ScanMode* mode) {
    return gme::MemoryScanner::Instance().GetLastScanMode(mode) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_RestoreFuzzyBaseline(void) {
    return gme::MemoryScanner::Instance().RestoreFuzzyBaseline() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_CancelScan(void) {
    return gme::MemoryScanner::Instance().CancelScan() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_IsScanRunning(void) {
    return gme::MemoryScanner::Instance().IsRunning() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_GetScanProgress(float* progress) {
    if (!progress) return FALSE;
    *progress = gme::MemoryScanner::Instance().GetProgress();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_GetScanResultCount(DWORD* count) {
    if (!count) return FALSE;
    *count = gme::MemoryScanner::Instance().GetResultCount();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_GetScanResult(DWORD index, GME_ScanResult* out) {
    return gme::MemoryScanner::Instance().GetResult(index, out) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_ResetScanResults(void) {
    gme::MemoryScanner::Instance().ResetResults();
    return TRUE;
}

GME_EXPORT void GME_CALL GME_SetScanResultLimit(DWORD limit) {
    gme::MemoryScanner::Instance().SetResultLimit(limit);
}

GME_EXPORT DWORD GME_CALL GME_GetScanResultLimit(void) {
    return static_cast<DWORD>(gme::MemoryScanner::Instance().GetResultLimit());
}

GME_EXPORT BOOL GME_CALL GME_UndoScan(void) {
    return gme::MemoryScanner::Instance().UndoScan() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_CanUndoScan(void) {
    return gme::MemoryScanner::Instance().CanUndoScan() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_SnapshotTake(void) {
    return gme::MemoryScanner::Instance().SnapshotTake() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_SnapshotDiff(GME_ValueType type) {
    return gme::MemoryScanner::Instance().SnapshotDiff(type) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_HasSnapshot(void) {
    return gme::MemoryScanner::Instance().HasSnapshot() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_IsSnapshotRunning(void) {
    return gme::MemoryScanner::Instance().IsSnapshotRunning() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_GetSnapshotProgress(float* progress) {
    if (!progress) return FALSE;
    *progress = gme::MemoryScanner::Instance().GetSnapshotProgress();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_StartDebugSession(void) {
    return gme::BreakpointManager::Instance().StartDebugSession() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_StopDebugSession(void) {
    return gme::BreakpointManager::Instance().StopDebugSession() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_IsDebugSessionActive(void) {
    return gme::BreakpointManager::Instance().IsActive() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_SetHwBreakpoint(GME_UINT64 addr, GME_BpAccess access, DWORD slot) {
    return gme::BreakpointManager::Instance().SetHwBreakpoint(addr, access, slot) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_SetHwBreakpointEx(GME_UINT64 addr, GME_BpAccess access, DWORD slot, DWORD sizeBytes, BOOL oneShot) {
    return gme::BreakpointManager::Instance().SetHwBreakpointEx(addr, access, slot, sizeBytes, oneShot != FALSE) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_RemoveHwBreakpoint(DWORD slot) {
    return gme::BreakpointManager::Instance().RemoveHwBreakpoint(slot) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_RemoveAllHwBreakpoints(void) {
    return gme::BreakpointManager::Instance().RemoveAllHwBreakpoints() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_WaitBreakpoint(GME_BpHitInfo* out, DWORD timeoutMs) {
    return gme::BreakpointManager::Instance().WaitBreakpoint(out, timeoutMs) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_ContinueDebug(void) {
    return gme::BreakpointManager::Instance().ContinueDebug() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_InjectHookDll(const wchar_t* hookDllPath) {
    return gme::InjectManager::Instance().Inject(hookDllPath) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_UninjectHookDll(void) {
    return gme::InjectManager::Instance().Uninject() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_IsHookDllInjected(void) {
    return gme::InjectManager::Instance().IsInjected() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_GdiTraceStart(int x, int y, int w, int h) {
    return gme::InjectManager::Instance().GdiTraceStart(x, y, w, h) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_GdiTraceStop(void) {
    return gme::InjectManager::Instance().GdiTraceStop() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_GdiTracePoll(GME_GdiTextEvent* out, DWORD capacity, DWORD* outCount) {
    return gme::InjectManager::Instance().GdiTracePoll(out, capacity, outCount) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_GdiTraceClear(void) {
    gme::InjectManager::Instance().GdiTraceClear();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_GdiTraceSetFilter(const wchar_t* filterTextOrNull) {
    return gme::InjectManager::Instance().GdiTraceSetFilter(filterTextOrNull) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_HookSetMultiply(GME_UINT64 addr, GME_ValueType type, float multiplier) {
    return gme::InjectManager::Instance().HookSetMultiply(addr, type, multiplier) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_HookSetFreeze(GME_UINT64 addr, const void* value, DWORD valueSize) {
    return gme::InjectManager::Instance().HookSetFreeze(addr, value, valueSize) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_HookSetIntercept(GME_UINT64 funcAddr, float multiplier) {
    return gme::InjectManager::Instance().HookSetIntercept(funcAddr, multiplier) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_HookSetInterceptFloat(GME_UINT64 funcAddr, float multiplier) {
    return gme::InjectManager::Instance().HookSetInterceptFloat(funcAddr, multiplier) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_HookRemove(GME_UINT64 addr) {
    return gme::InjectManager::Instance().HookRemove(addr) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_HookRemoveAll(void) {
    return gme::InjectManager::Instance().HookRemoveAll() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_AobScan(const char* pattern, const char* moduleNameOrNull) {
    return gme::AobScanner::Instance().StartScan(pattern, moduleNameOrNull) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_CancelAobScan(void) {
    gme::AobScanner::Instance().Cancel();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_IsAobScanRunning(void) {
    return gme::AobScanner::Instance().IsRunning() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_GetAobScanProgress(float* progress) {
    if (!progress) return FALSE;
    *progress = gme::AobScanner::Instance().GetProgress();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_GetAobResultCount(DWORD* count) {
    if (!count) return FALSE;
    *count = gme::AobScanner::Instance().GetResultCount();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_GetAobResult(DWORD index, GME_AobResult* out) {
    return gme::AobScanner::Instance().GetResult(index, out) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_ResetAobResults(void) {
    gme::AobScanner::Instance().Reset();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_PointerScan(GME_UINT64 targetAddr, DWORD maxLevel, DWORD maxOffset, BOOL staticBaseOnly) {
    return gme::PointerScanner::Instance().StartScan(targetAddr, maxLevel, maxOffset, staticBaseOnly != FALSE) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_CancelPointerScan(void) {
    gme::PointerScanner::Instance().Cancel();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_IsPointerScanRunning(void) {
    return gme::PointerScanner::Instance().IsRunning() ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_GetPointerScanProgress(float* progress) {
    if (!progress) return FALSE;
    *progress = gme::PointerScanner::Instance().GetProgress();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_GetPointerChainCount(DWORD* count) {
    if (!count) return FALSE;
    *count = gme::PointerScanner::Instance().GetResultCount();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_GetPointerChain(DWORD index, GME_PointerChain* out) {
    return gme::PointerScanner::Instance().GetResult(index, out) ? TRUE : FALSE;
}

GME_EXPORT BOOL GME_CALL GME_ResetPointerResults(void) {
    gme::PointerScanner::Instance().Reset();
    return TRUE;
}

GME_EXPORT BOOL GME_CALL GME_ResolvePointerChain(const GME_PointerChain* chain, GME_UINT64* outAddr) {
    return gme::PointerScanner::Instance().ResolveChain(chain, outAddr) ? TRUE : FALSE;
}

} // extern "C"

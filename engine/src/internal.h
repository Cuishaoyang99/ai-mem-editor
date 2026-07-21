#pragma once

#include "../include/gme_api.h"
#include "scan_helper.h"
#include <string>
#include <vector>
#include <mutex>
#include <atomic>
#include <thread>
#include <memory>
#include <cstring>
#include "../include/gme_ipc_types.h"

namespace gme {

void SetLastErrorMsg(const char* msg);
const char* GetLastErrorMsg();
DWORD GetValueSize(GME_ValueType type);

class ProcessManager {
public:
    static ProcessManager& Instance();

    bool EnableDebugPrivilege();
    bool Attach(DWORD pid);
    void Detach();
    void DetachFast();
    bool IsAttached() const { return processHandle_ != nullptr; }
    DWORD GetPid() const { return pid_; }
    HANDLE GetHandle() const { return processHandle_; }
    bool IsTarget64Bit() const { return is64Bit_; }

    bool ReadMemory(GME_UINT64 addr, void* buf, DWORD size);
    bool WriteMemory(GME_UINT64 addr, const void* buf, DWORD size);
    bool QueryModuleInfo(GME_UINT64 addr, char* moduleName, DWORD nameSize, GME_UINT64* moduleOffset);
    bool QueryAddressInfo(GME_UINT64 addr, char* moduleName, DWORD nameSize, GME_UINT64* moduleOffset, DWORD* protect);
    bool EnumerateModules(GME_ModuleInfo* buffer, DWORD capacity, DWORD* outCount);
    bool EnumerateProcesses(GME_ProcessInfo* buffer, DWORD capacity, DWORD* outCount);

    bool SuspendTarget();
    bool ResumeTarget();
    bool IsSuspended() const { return suspended_; }

private:
    ProcessManager() = default;
    void DetachCore();
    bool ForEachThread(bool suspend);
    HANDLE processHandle_ = nullptr;
    DWORD pid_ = 0;
    bool is64Bit_ = false;
    bool suspended_ = false;
    std::vector<DWORD> suspendedThreads_;
};

struct ScanCandidate {
    GME_UINT64 address = 0;
    GME_ValueType valueType = GME_TYPE_INT32;
    unsigned char raw[8]{};
    char note[GME_MAX_NOTE]{};
    int encRuleId = 0;
};

class MemoryScanner {
public:
    static MemoryScanner& Instance();

    bool StartScan(GME_ScanMode mode, GME_ValueType type, const void* value, DWORD valueSize, DWORD encRules, DWORD scanFlags);
    bool NextScan(GME_FuzzyFilter filter);
    bool NextScanEx(GME_FuzzyFilter filter, GME_ValueType type, const void* value, DWORD valueSize, DWORD scanFlags);
    bool GetLastScanMode(GME_ScanMode* mode) const;
    bool RestoreFuzzyBaseline();
    bool UndoScan();
    bool CanUndoScan() const;
    bool CancelScan();
    bool IsRunning() const { return scanRunning_.load(); }
    float GetProgress() const { return scanProgress_.load(); }
    DWORD GetResultCount() const;
    bool GetResult(DWORD index, GME_ScanResult* out) const;
    void ResetResults();
    void SetResultLimit(size_t limit);
    size_t GetResultLimit() const { return maxResultLimit_; }

    bool SnapshotTake();
    bool SnapshotDiff(GME_ValueType type);
    bool HasSnapshot() const { return hasSnapshot_; }
    bool IsSnapshotRunning() const { return snapshotRunning_.load(); }
    float GetSnapshotProgress() const { return snapshotProgress_.load(); }

private:
    MemoryScanner() = default;

    void ScanThreadExact(GME_ValueType type, const void* value, DWORD valueSize);
    void ScanThreadString(GME_ValueType type, std::vector<unsigned char> pattern);
    void ScanThreadEncrypted(GME_ValueType type, const void* value, DWORD valueSize, DWORD encRules);
    void ScanThreadFuzzyFirst(GME_ValueType type);
    void ScanThreadFuzzyNext(GME_FuzzyFilter filter);
    void ScanThreadExactNext(const void* value, DWORD valueSize);
    void ScanThreadEncryptedNext(GME_ValueType type, const void* value, DWORD valueSize);
    void ScanThreadSnapshotDiff(GME_ValueType type);
    void SnapshotThreadProc();
    void WaitSnapshotThread();

    bool IsReadableRegion(const MEMORY_BASIC_INFORMATION& mbi) const;
    void FillScanResult(const ScanCandidate& c, GME_ScanResult* out) const;
    bool CompareValue(GME_ValueType type, const void* mem, const void* target) const;
    bool CompareFuzzy(GME_ValueType type, const void* oldVal, const void* newVal, GME_FuzzyFilter filter) const;
    void WaitScanThread();
    void PushUndoStateLocked();

    struct ScanHistoryEntry {
        std::vector<ScanCandidate> results;
        std::vector<ScanCandidate> fuzzyBaseline;
        std::vector<ScanCandidate> fuzzyFirstBaseline;
        bool fuzzyInitialized = false;
        GME_ValueType currentType = GME_TYPE_INT32;
        GME_ScanMode currentMode = GME_SCAN_EXACT;
    };

    mutable std::mutex mutex_;
    std::vector<ScanHistoryEntry> undoStack_;
    ScanRegionCache regionCache_;
    std::vector<ScanCandidate> results_;
    std::vector<ScanCandidate> fuzzyBaseline_;
    std::vector<ScanCandidate> fuzzyFirstBaseline_;
    std::atomic<bool> scanRunning_{false};
    std::atomic<bool> cancelScan_{false};
    std::atomic<float> scanProgress_{0.f};
    std::thread scanThread_;
    GME_ValueType currentType_ = GME_TYPE_INT32;
    GME_ScanMode currentMode_ = GME_SCAN_EXACT;
    bool fuzzyInitialized_ = false;
    unsigned char nextScanValue_[8]{};
    DWORD nextScanValueSize_ = 0;
    DWORD lastEncRules_ = 0;
    DWORD scanFlags_ = 0;
    size_t maxResultLimit_ = 100000;

    struct SnapshotRegion {
        GME_UINT64 base = 0;
        std::vector<unsigned char> data;
    };
    std::vector<SnapshotRegion> snapshot_;
    bool hasSnapshot_ = false;
    std::atomic<bool> snapshotRunning_{false};
    std::atomic<float> snapshotProgress_{0.f};
    std::thread snapshotThread_;
};

class BreakpointManager {
public:
    static BreakpointManager& Instance();

    bool StartDebugSession();
    bool StopDebugSession();
    bool IsActive() const { return debugActive_.load(); }
    bool SetHwBreakpoint(GME_UINT64 addr, GME_BpAccess access, DWORD slot);
    bool SetHwBreakpointEx(GME_UINT64 addr, GME_BpAccess access, DWORD slot, DWORD sizeBytes, bool oneShot);
    bool RemoveHwBreakpoint(DWORD slot);
    bool RemoveAllHwBreakpoints();
    bool WaitBreakpoint(GME_BpHitInfo* out, DWORD timeoutMs);
    bool ContinueDebug();

private:
    BreakpointManager() = default;
    void DebugThreadProc();
    bool ApplyHwBreakpointsToThread(HANDLE hThread);
    void CaptureHitInfo(const CONTEXT& ctx, GME_BpHitInfo* out);
    void CaptureDisasm(GME_UINT64 rip, GME_BpHitInfo* out);
    void CaptureStackTrace(HANDLE hThread, const CONTEXT& ctx, GME_BpHitInfo* out);

    struct HwBp {
        bool active = false;
        GME_UINT64 address = 0;
        GME_BpAccess access = GME_BP_ACCESS_READ;
        DWORD sizeBytes = 4;
        bool oneShot = false;
    };

    std::mutex mutex_;
    std::atomic<bool> debugActive_{false};
    std::atomic<bool> stopDebug_{false};
    std::thread debugThread_;
    HANDLE debugEvent_ = nullptr;
    HANDLE hitEvent_ = nullptr;
    GME_BpHitInfo lastHit_{};
    bool hitPending_ = false;
    HwBp breakpoints_[4]{};
    DWORD debugPid_ = 0;
};

class InjectManager {
public:
    static InjectManager& Instance();

    bool Inject(const wchar_t* hookDllPath);
    bool Uninject();
    bool UninjectFast();
    bool IsInjected() const { return injected_; }
    bool GdiTraceStart(int x, int y, int w, int h);
    bool GdiTraceStop();
    bool GdiTracePoll(GME_GdiTextEvent* out, DWORD capacity, DWORD* outCount);
    void GdiTraceClear();
    bool GdiTraceSetFilter(const wchar_t* filterText);
    bool HookSetMultiply(GME_UINT64 addr, GME_ValueType type, float mult);
    bool HookSetFreeze(GME_UINT64 addr, const void* value, DWORD size);
    bool HookSetIntercept(GME_UINT64 funcAddr, float mult);
    bool HookSetInterceptFloat(GME_UINT64 funcAddr, float mult);
    bool HookRemove(GME_UINT64 addr);
    bool HookRemoveAll();
    void OnDetach();
    void OnDetachFast();

private:
    InjectManager() = default;
    bool UninjectInternal(DWORD waitMs);
    bool SendCommand(DWORD cmdType);
    bool EnsureBlock();
    bool HookIpc_CreateMapping(DWORD pid);
    bool HookIpc_OpenMapping(DWORD pid);
    void HookIpc_CloseMapping();
    bool PopEvent(GME_GdiTextEvent* out);

    bool injected_ = false;
    HMODULE remoteModule_ = nullptr;
    HANDLE mapping_ = nullptr;
    GME_HookSharedBlock* block_ = nullptr;
};

class AobScanner {
public:
    static AobScanner& Instance();

    bool StartScan(const char* pattern, const char* moduleName);
    void Cancel();
    bool IsRunning() const { return running_.load(); }
    float GetProgress() const { return progress_.load(); }
    DWORD GetResultCount() const;
    bool GetResult(DWORD index, GME_AobResult* out) const;
    void Reset();

private:
    AobScanner() = default;
    struct AobPatternByte { bool wildcard = false; unsigned char value = 0; };
    bool ParsePattern(const char* pattern, std::vector<AobPatternByte>& out);
    void ScanThread();

    mutable std::mutex mutex_;
    std::vector<GME_AobResult> results_;
    std::vector<AobPatternByte> pattern_;
    std::string moduleFilter_;
    ScanRegionCache regionCache_;
    std::atomic<bool> running_{ false };
    std::atomic<bool> cancel_{ false };
    std::atomic<float> progress_{ 0.f };
    std::thread thread_;
};

class PointerScanner {
public:
    static PointerScanner& Instance();

    bool StartScan(GME_UINT64 target, DWORD maxLevel, DWORD maxOffset, bool staticBaseOnly);
    void Cancel();
    bool IsRunning() const { return running_.load(); }
    float GetProgress() const { return progress_.load(); }
    DWORD GetResultCount() const;
    bool GetResult(DWORD index, GME_PointerChain* out) const;
    void Reset();
    bool ResolveChain(const GME_PointerChain* chain, GME_UINT64* outAddr);

private:
    PointerScanner() = default;
    struct PtrPoint {
        GME_UINT64 address = 0;
        char moduleName[GME_MAX_MODULE_NAME]{};
        GME_UINT64 moduleOffset = 0;
    };
    void ScanThread();

    mutable std::mutex mutex_;
    std::vector<GME_PointerChain> results_;
    ScanRegionCache regionCache_;
    GME_UINT64 target_ = 0;
    DWORD maxLevel_ = 4;
    DWORD maxOffset_ = 4096;
    bool staticBaseOnly_ = true;
    std::atomic<bool> running_{ false };
    std::atomic<bool> cancel_{ false };
    std::atomic<float> progress_{ 0.f };
    std::thread thread_;
};

} // namespace gme

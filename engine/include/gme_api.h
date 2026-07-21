#pragma once

#ifdef GME_EXPORTS
#define GME_EXPORT __declspec(dllexport)
#else
#define GME_EXPORT __declspec(dllimport)
#endif
#define GME_CALL __stdcall

#include <windows.h>
#include "gme_ipc_types.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef enum {
    GME_TYPE_BYTE = 0,
    GME_TYPE_INT16 = 1,
    GME_TYPE_INT32 = 2,
    GME_TYPE_INT64 = 3,
    GME_TYPE_FLOAT = 4,
    GME_TYPE_DOUBLE = 5,
    GME_TYPE_ALL = 6,
    GME_TYPE_UTF8 = 7,
    GME_TYPE_UTF16 = 8
} GME_ValueType;

typedef enum {
    GME_SCAN_EXACT = 0,
    GME_SCAN_FUZZY = 1,
    GME_SCAN_ENCRYPTED = 2,
    GME_SCAN_SNAPSHOT = 3
} GME_ScanMode;

typedef enum {
    GME_FUZZY_UNKNOWN = 0,
    GME_FUZZY_CHANGED = 1,
    GME_FUZZY_UNCHANGED = 2,
    GME_FUZZY_INCREASED = 3,
    GME_FUZZY_DECREASED = 4,
    GME_FUZZY_ALL = 5
} GME_FuzzyFilter;

typedef enum {
    GME_BP_ACCESS_READ = 0,
    GME_BP_ACCESS_WRITE = 1,
    GME_BP_ACCESS_READWRITE = 2
} GME_BpAccess;

#define GME_MAX_MODULE_NAME 260
#define GME_MAX_NOTE 128
#define GME_MAX_DISASM_LINES 40
#define GME_MAX_DISASM_LINE 256
#define GME_MAX_STACK_FRAMES 32
#define GME_MAX_STACK_LINE 512

typedef struct {
    GME_UINT64 address;
    GME_ValueType valueType;
    union {
        unsigned char byteVal;
        short int16Val;
        int int32Val;
        long long int64Val;
        float floatVal;
        double doubleVal;
        unsigned char raw[8];
    } value;
    char moduleName[GME_MAX_MODULE_NAME];
    GME_UINT64 moduleOffset;
    DWORD protect;
    char note[GME_MAX_NOTE];
    int encRuleId;
} GME_ScanResult;

typedef struct {
    GME_UINT64 address;
    GME_BpAccess access;
    DWORD slot;
    GME_UINT64 rax, rbx, rcx, rdx, rsi, rdi, rsp, rbp;
    GME_UINT64 rip, r8, r9, r10, r11, r12, r13, r14, r15;
    char disasm[GME_MAX_DISASM_LINES][GME_MAX_DISASM_LINE];
    int disasmLineCount;
    char stackTrace[GME_MAX_STACK_FRAMES][GME_MAX_STACK_LINE];
    int stackFrameCount;
} GME_BpHitInfo;

typedef struct {
    DWORD pid;
    char name[MAX_PATH];
    BOOL is64Bit;
} GME_ProcessInfo;

#define GME_MAX_AOB_PATTERN 512
#define GME_MAX_POINTER_OFFSETS 8
#define GME_MAX_POINTER_CHAINS 5000

typedef struct {
    GME_UINT64 address;
    char moduleName[GME_MAX_MODULE_NAME];
    GME_UINT64 moduleOffset;
} GME_AobResult;

typedef struct {
    char moduleName[GME_MAX_MODULE_NAME];
    GME_UINT64 baseOffset;
    DWORD offsetCount;
    GME_UINT64 offsets[GME_MAX_POINTER_OFFSETS];
    GME_UINT64 resolvedTarget;
} GME_PointerChain;

/* Process */
GME_EXPORT BOOL GME_CALL GME_EnableDebugPrivilege(void);
GME_EXPORT BOOL GME_CALL GME_AttachProcess(DWORD pid);
GME_EXPORT void GME_CALL GME_DetachProcess(void);
GME_EXPORT void GME_CALL GME_DetachProcessFast(void);
GME_EXPORT BOOL GME_CALL GME_IsAttached(void);
GME_EXPORT DWORD GME_CALL GME_GetAttachedPid(void);
GME_EXPORT BOOL GME_CALL GME_EnumProcesses(GME_ProcessInfo* buffer, DWORD capacity, DWORD* outCount);
GME_EXPORT BOOL GME_CALL GME_SuspendProcess(void);
GME_EXPORT BOOL GME_CALL GME_ResumeProcess(void);
GME_EXPORT BOOL GME_CALL GME_IsProcessSuspended(void);

/* Memory R/W */
GME_EXPORT BOOL GME_CALL GME_ReadMemory(GME_UINT64 addr, void* buf, DWORD size);
GME_EXPORT BOOL GME_CALL GME_WriteMemory(GME_UINT64 addr, const void* buf, DWORD size);
GME_EXPORT BOOL GME_CALL GME_QueryModuleInfo(GME_UINT64 addr, char* moduleName, DWORD nameSize, GME_UINT64* moduleOffset);
GME_EXPORT BOOL GME_CALL GME_QueryAddressInfo(GME_UINT64 addr, char* moduleName, DWORD nameSize, GME_UINT64* moduleOffset, DWORD* protect);

typedef struct {
    char name[GME_MAX_MODULE_NAME];
    GME_UINT64 base;
    GME_UINT64 size;
    BOOL isSystem;
} GME_ModuleInfo;

GME_EXPORT BOOL GME_CALL GME_EnumModules(GME_ModuleInfo* buffer, DWORD capacity, DWORD* outCount);

/* Scan flags */
#define GME_SCAN_FLAG_TRUNCATED              0x00000001u
#define GME_SCAN_FLAG_EXCLUDE_SYSTEM_MODULES 0x00000002u
#define GME_SCAN_FLAG_WRITABLE               0x00000004u
#define GME_SCAN_FLAG_PRIVATE                0x00000008u
#define GME_SCAN_FLAG_IMAGE                  0x00000010u
#define GME_SCAN_FLAG_COMPARE_GT             0x00000020u
#define GME_SCAN_FLAG_COMPARE_LT             0x00000040u

/* Scan */
GME_EXPORT BOOL GME_CALL GME_StartScan(GME_ScanMode mode, GME_ValueType type, const void* value, DWORD valueSize, DWORD encRules, DWORD scanFlags);
GME_EXPORT BOOL GME_CALL GME_NextScan(GME_FuzzyFilter filter);
GME_EXPORT BOOL GME_CALL GME_NextScanEx(GME_FuzzyFilter filter, GME_ValueType type, const void* value, DWORD valueSize, DWORD scanFlags);
GME_EXPORT BOOL GME_CALL GME_GetLastScanMode(GME_ScanMode* mode);
GME_EXPORT BOOL GME_CALL GME_RestoreFuzzyBaseline(void);
GME_EXPORT BOOL GME_CALL GME_CancelScan(void);
GME_EXPORT BOOL GME_CALL GME_IsScanRunning(void);
GME_EXPORT BOOL GME_CALL GME_GetScanProgress(float* progress);
GME_EXPORT BOOL GME_CALL GME_GetScanResultCount(DWORD* count);
GME_EXPORT BOOL GME_CALL GME_GetScanResult(DWORD index, GME_ScanResult* out);
GME_EXPORT BOOL GME_CALL GME_ResetScanResults(void);
GME_EXPORT void GME_CALL GME_SetScanResultLimit(DWORD limit);
GME_EXPORT DWORD GME_CALL GME_GetScanResultLimit(void);
GME_EXPORT BOOL GME_CALL GME_UndoScan(void);
GME_EXPORT BOOL GME_CALL GME_CanUndoScan(void);

/* Snapshot */
GME_EXPORT BOOL GME_CALL GME_SnapshotTake(void);
GME_EXPORT BOOL GME_CALL GME_SnapshotDiff(GME_ValueType type);
GME_EXPORT BOOL GME_CALL GME_HasSnapshot(void);
GME_EXPORT BOOL GME_CALL GME_IsSnapshotRunning(void);
GME_EXPORT BOOL GME_CALL GME_GetSnapshotProgress(float* progress);

/* Breakpoints */
GME_EXPORT BOOL GME_CALL GME_StartDebugSession(void);
GME_EXPORT BOOL GME_CALL GME_StopDebugSession(void);
GME_EXPORT BOOL GME_CALL GME_IsDebugSessionActive(void);
GME_EXPORT BOOL GME_CALL GME_SetHwBreakpoint(GME_UINT64 addr, GME_BpAccess access, DWORD slot);
GME_EXPORT BOOL GME_CALL GME_SetHwBreakpointEx(GME_UINT64 addr, GME_BpAccess access, DWORD slot, DWORD sizeBytes, BOOL oneShot);
GME_EXPORT BOOL GME_CALL GME_RemoveHwBreakpoint(DWORD slot);
GME_EXPORT BOOL GME_CALL GME_RemoveAllHwBreakpoints(void);
GME_EXPORT BOOL GME_CALL GME_WaitBreakpoint(GME_BpHitInfo* out, DWORD timeoutMs);
GME_EXPORT BOOL GME_CALL GME_ContinueDebug(void);

/* Injection & GDI trace */
GME_EXPORT BOOL GME_CALL GME_InjectHookDll(const wchar_t* hookDllPath);
GME_EXPORT BOOL GME_CALL GME_UninjectHookDll(void);
GME_EXPORT BOOL GME_CALL GME_IsHookDllInjected(void);
GME_EXPORT BOOL GME_CALL GME_GdiTraceStart(int x, int y, int w, int h);
GME_EXPORT BOOL GME_CALL GME_GdiTraceStop(void);
GME_EXPORT BOOL GME_CALL GME_GdiTracePoll(GME_GdiTextEvent* out, DWORD capacity, DWORD* outCount);
GME_EXPORT BOOL GME_CALL GME_GdiTraceClear(void);
GME_EXPORT BOOL GME_CALL GME_GdiTraceSetFilter(const wchar_t* filterTextOrNull);

/* Inline hooks (via injected GameMemHook.dll) */
GME_EXPORT BOOL GME_CALL GME_HookSetMultiply(GME_UINT64 addr, GME_ValueType type, float multiplier);
GME_EXPORT BOOL GME_CALL GME_HookSetFreeze(GME_UINT64 addr, const void* value, DWORD valueSize);
GME_EXPORT BOOL GME_CALL GME_HookSetIntercept(GME_UINT64 funcAddr, float multiplier);
GME_EXPORT BOOL GME_CALL GME_HookSetInterceptFloat(GME_UINT64 funcAddr, float multiplier);
GME_EXPORT BOOL GME_CALL GME_HookRemove(GME_UINT64 addr);
GME_EXPORT BOOL GME_CALL GME_HookRemoveAll(void);

/* AOB scan */
GME_EXPORT BOOL GME_CALL GME_AobScan(const char* pattern, const char* moduleNameOrNull);
GME_EXPORT BOOL GME_CALL GME_CancelAobScan(void);
GME_EXPORT BOOL GME_CALL GME_IsAobScanRunning(void);
GME_EXPORT BOOL GME_CALL GME_GetAobScanProgress(float* progress);
GME_EXPORT BOOL GME_CALL GME_GetAobResultCount(DWORD* count);
GME_EXPORT BOOL GME_CALL GME_GetAobResult(DWORD index, GME_AobResult* out);
GME_EXPORT BOOL GME_CALL GME_ResetAobResults(void);

/* Pointer scan */
GME_EXPORT BOOL GME_CALL GME_PointerScan(GME_UINT64 targetAddr, DWORD maxLevel, DWORD maxOffset, BOOL staticBaseOnly);
GME_EXPORT BOOL GME_CALL GME_CancelPointerScan(void);
GME_EXPORT BOOL GME_CALL GME_IsPointerScanRunning(void);
GME_EXPORT BOOL GME_CALL GME_GetPointerScanProgress(float* progress);
GME_EXPORT BOOL GME_CALL GME_GetPointerChainCount(DWORD* count);
GME_EXPORT BOOL GME_CALL GME_GetPointerChain(DWORD index, GME_PointerChain* out);
GME_EXPORT BOOL GME_CALL GME_ResetPointerResults(void);
GME_EXPORT BOOL GME_CALL GME_ResolvePointerChain(const GME_PointerChain* chain, GME_UINT64* outAddr);

/* Utility */
GME_EXPORT const char* GME_CALL GME_GetLastErrorMessage(void);
GME_EXPORT DWORD GME_CALL GME_GetValueTypeSize(GME_ValueType type);

#ifdef __cplusplus
}
#endif

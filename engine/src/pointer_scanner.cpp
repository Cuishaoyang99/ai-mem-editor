#include "internal.h"
#include <cstdint>
#include <psapi.h>
#include <unordered_map>

namespace gme {

PointerScanner& PointerScanner::Instance() {
    static PointerScanner inst;
    return inst;
}

namespace {

struct ScanNode {
    GME_UINT64 ptrAddress = 0;
    char moduleName[GME_MAX_MODULE_NAME]{};
    GME_UINT64 moduleOffset = 0;
    GME_UINT64 offsets[GME_MAX_POINTER_OFFSETS]{};
    DWORD offsetCount = 0;
};

using PtrIndex = std::unordered_map<GME_UINT64, std::vector<size_t>>;

static SIZE_T PointerWidthBytes() {
    return ProcessManager::Instance().IsTarget64Bit() ? sizeof(GME_UINT64) : sizeof(uint32_t);
}

static bool ReadPtrAt(HANDLE hProcess, GME_UINT64 addr, SIZE_T ptrSize, GME_UINT64* out) {
    if (!out) return false;
    *out = 0;
    if (ptrSize >= sizeof(GME_UINT64)) {
        GME_UINT64 val = 0;
        SIZE_T read = 0;
        if (!ReadProcessMemory(hProcess, reinterpret_cast<LPCVOID>(addr), &val, sizeof(val), &read) ||
            read != sizeof(val))
            return false;
        *out = val;
        return true;
    }
    uint32_t val32 = 0;
    SIZE_T read = 0;
    if (!ReadProcessMemory(hProcess, reinterpret_cast<LPCVOID>(addr), &val32, sizeof(val32), &read) ||
        read != sizeof(val32))
        return false;
    *out = val32;
    return true;
}

static GME_UINT64 LoadPtrFromBuffer(const unsigned char* data, SIZE_T ptrSize) {
    if (ptrSize >= sizeof(GME_UINT64)) {
        GME_UINT64 val = 0;
        memcpy(&val, data, sizeof(val));
        return val;
    }
    uint32_t val32 = 0;
    memcpy(&val32, data, sizeof(val32));
    return val32;
}

static void IndexPointersInRange(
    HANDLE hProcess,
    const ScanRegionCache& cache,
    GME_UINT64 lo,
    GME_UINT64 hi,
    bool staticBaseOnly,
    ProcessManager& pm,
    SIZE_T ptrSize,
    std::vector<ScanNode>& out,
    size_t maxNodes)
{
    std::vector<unsigned char> buffer;
    const auto& blocks = cache.Blocks();
    for (const auto& b : blocks) {
        if (out.size() >= maxNodes) break;
        if (b.size < ptrSize) continue;
        buffer.resize(b.size);
        SIZE_T read = 0;
        if (!ReadProcessMemory(hProcess, reinterpret_cast<LPCVOID>(b.base), buffer.data(), b.size, &read))
            continue;
        for (SIZE_T i = 0; i + ptrSize <= read; i += ptrSize) {
            if (out.size() >= maxNodes) break;
            GME_UINT64 val = LoadPtrFromBuffer(buffer.data() + i, ptrSize);
            if (val < lo || val > hi) continue;
            ScanNode node{};
            node.ptrAddress = b.base + i;
            pm.QueryModuleInfo(node.ptrAddress, node.moduleName, GME_MAX_MODULE_NAME, &node.moduleOffset);
            if (staticBaseOnly && node.moduleName[0] == '\0') continue;
            out.push_back(node);
        }
    }
}

static void BuildPtrIndex(
    HANDLE hProcess,
    const ScanRegionCache& cache,
    SIZE_T ptrSize,
    PtrIndex& index)
{
    std::vector<unsigned char> buffer;
    const auto& blocks = cache.Blocks();
    for (const auto& b : blocks) {
        if (b.size < ptrSize) continue;
        buffer.resize(b.size);
        SIZE_T read = 0;
        if (!ReadProcessMemory(hProcess, reinterpret_cast<LPCVOID>(b.base), buffer.data(), b.size, &read))
            continue;
        for (SIZE_T i = 0; i + ptrSize <= read; i += ptrSize) {
            GME_UINT64 val = LoadPtrFromBuffer(buffer.data() + i, ptrSize);
            GME_UINT64 bucket = val >> 12;
            index[bucket].push_back(b.base + i);
        }
    }
}

static void FindPointersToAddress(
    HANDLE hProcess,
    const PtrIndex& index,
    GME_UINT64 targetAddr,
    GME_UINT64 maxOffset,
    bool staticBaseOnly,
    ProcessManager& pm,
    SIZE_T ptrSize,
    std::vector<ScanNode>& parents,
    const ScanNode& child,
    size_t maxNodes)
{
    const GME_UINT64 lo = (targetAddr > maxOffset) ? targetAddr - maxOffset : 0;
    const GME_UINT64 hi = targetAddr + maxOffset;

    for (GME_UINT64 bucket = (lo >> 12); bucket <= (hi >> 12) && parents.size() < maxNodes; ++bucket) {
        auto it = index.find(bucket);
        if (it == index.end()) continue;
        for (GME_UINT64 ptrLoc : it->second) {
            if (parents.size() >= maxNodes) break;
            GME_UINT64 val = 0;
            if (!ReadPtrAt(hProcess, ptrLoc, ptrSize, &val))
                continue;
            if (val < lo || val > hi) continue;
            GME_UINT64 off = (targetAddr >= val) ? (targetAddr - val) : 0;
            if (off > maxOffset) continue;

            ScanNode node{};
            node.ptrAddress = ptrLoc;
            pm.QueryModuleInfo(ptrLoc, node.moduleName, GME_MAX_MODULE_NAME, &node.moduleOffset);
            if (staticBaseOnly && node.moduleName[0] == '\0') continue;

            node.offsetCount = child.offsetCount + 1;
            if (node.offsetCount > GME_MAX_POINTER_OFFSETS) continue;
            node.offsets[0] = off;
            for (DWORD i = 0; i < child.offsetCount; ++i)
                node.offsets[i + 1] = child.offsets[i];
            parents.push_back(node);
        }
    }
}

static GME_PointerChain ToChain(const ScanNode& node, GME_UINT64 target) {
    GME_PointerChain chain{};
    if (node.moduleName[0]) {
        strncpy_s(chain.moduleName, node.moduleName, _TRUNCATE);
        chain.baseOffset = node.moduleOffset;
    } else {
        chain.moduleName[0] = '\0';
        chain.baseOffset = node.ptrAddress;
    }
    chain.offsetCount = node.offsetCount;
    for (DWORD i = 0; i < node.offsetCount && i < GME_MAX_POINTER_OFFSETS; ++i)
        chain.offsets[i] = node.offsets[i];
    chain.resolvedTarget = target;
    return chain;
}

} // namespace

bool PointerScanner::StartScan(GME_UINT64 target, DWORD maxLevel, DWORD maxOffset, bool staticBaseOnly) {
    if (running_.load()) return false;
    if (!ProcessManager::Instance().IsAttached()) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }
    if (maxLevel == 0 || maxLevel > GME_MAX_POINTER_OFFSETS) maxLevel = 4;
    target_ = target;
    maxLevel_ = maxLevel;
    maxOffset_ = maxOffset ? maxOffset : 4096;
    staticBaseOnly_ = staticBaseOnly;
    cancel_ = false;
    progress_ = 0.f;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_.clear();
    }
    running_ = true;
    thread_ = std::thread([this]() { ScanThread(); });
    return true;
}

void PointerScanner::Cancel() { cancel_ = true; }

DWORD PointerScanner::GetResultCount() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return static_cast<DWORD>(results_.size());
}

bool PointerScanner::GetResult(DWORD index, GME_PointerChain* out) const {
    if (!out) return false;
    std::lock_guard<std::mutex> lock(mutex_);
    if (index >= results_.size()) return false;
    *out = results_[index];
    return true;
}

void PointerScanner::Reset() {
    Cancel();
    if (thread_.joinable()) thread_.join();
    std::lock_guard<std::mutex> lock(mutex_);
    results_.clear();
    running_ = false;
    progress_ = 0.f;
}

bool PointerScanner::ResolveChain(const GME_PointerChain* chain, GME_UINT64* outAddr) {
    if (!chain || !outAddr) return false;
    auto& pm = ProcessManager::Instance();
    if (!pm.IsAttached()) return false;

    const SIZE_T ptrSize = PointerWidthBytes();
    GME_UINT64 addr = 0;
    if (chain->moduleName[0]) {
        HMODULE modules[1024];
        DWORD needed = 0;
        if (!EnumProcessModulesEx(pm.GetHandle(), modules, sizeof(modules), &needed, LIST_MODULES_ALL))
            return false;
        DWORD count = needed / sizeof(HMODULE);
        bool found = false;
        for (DWORD i = 0; i < count; ++i) {
            char name[MAX_PATH]{};
            GetModuleBaseNameA(pm.GetHandle(), modules[i], name, MAX_PATH);
            if (_stricmp(name, chain->moduleName) != 0) continue;
            MODULEINFO mi{};
            GetModuleInformation(pm.GetHandle(), modules[i], &mi, sizeof(mi));
            addr = (GME_UINT64)(ULONG_PTR)mi.lpBaseOfDll + chain->baseOffset;
            found = true;
            break;
        }
        if (!found) return false;
    } else {
        addr = chain->baseOffset;
    }

    for (DWORD i = 0; i < chain->offsetCount; ++i) {
        GME_UINT64 ptr = 0;
        if (!pm.ReadMemory(addr, &ptr, static_cast<DWORD>(ptrSize))) return false;
        if (ptrSize < sizeof(GME_UINT64))
            ptr &= 0xFFFFFFFFull;
        addr = ptr + chain->offsets[i];
    }
    *outAddr = addr;
    return true;
}

void PointerScanner::ScanThread() {
    auto& pm = ProcessManager::Instance();
    const SIZE_T ptrSize = PointerWidthBytes();
    regionCache_.Build(pm.GetHandle());

    const GME_UINT64 lo = (target_ > maxOffset_) ? target_ - maxOffset_ : 0;
    const GME_UINT64 hi = target_ + maxOffset_;

    std::vector<ScanNode> current;
    current.reserve(2048);

    for (DWORD level = 0; level < maxLevel_ && !cancel_; ++level) {
        progress_.store(static_cast<float>(level) / static_cast<float>(maxLevel_));

        if (level == 0) {
            current.clear();
            IndexPointersInRange(pm.GetHandle(), regionCache_, lo, hi, staticBaseOnly_, pm, ptrSize, current, 3000);
            for (auto& node : current) {
                GME_UINT64 val = 0;
                if (!ReadPtrAt(pm.GetHandle(), node.ptrAddress, ptrSize, &val))
                    continue;
                node.offsetCount = 1;
                node.offsets[0] = (target_ >= val) ? (target_ - val) : 0;
            }
        } else {
            PtrIndex index;
            BuildPtrIndex(pm.GetHandle(), regionCache_, ptrSize, index);
            std::vector<ScanNode> next;
            next.reserve(2048);
            for (const auto& child : current) {
                if (cancel_ || next.size() >= 3000) break;
                FindPointersToAddress(pm.GetHandle(), index, child.ptrAddress, maxOffset_,
                    staticBaseOnly_, pm, ptrSize, next, child, 3000);
            }
            current = std::move(next);
        }

        if (current.empty()) break;
    }

    std::vector<GME_PointerChain> chains;
    chains.reserve(current.size());
    for (const auto& node : current) {
        if (cancel_) break;
        chains.push_back(ToChain(node, target_));
        if (chains.size() >= GME_MAX_POINTER_CHAINS) break;
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(chains);
    }
    progress_ = 1.f;
    running_ = false;
}

} // namespace gme

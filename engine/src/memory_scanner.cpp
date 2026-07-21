#include "internal.h"
#include <cmath>
#include <algorithm>
#include <functional>

namespace gme {

static constexpr size_t kMaxScanResults = 500000;
static constexpr size_t kDefaultScanResultLimit = 100000;
static constexpr size_t kMaxFuzzyResults = 5000000;
static constexpr size_t kMaxUndoDepth = 32;

MemoryScanner& MemoryScanner::Instance() {
    static MemoryScanner inst;
    return inst;
}

void MemoryScanner::WaitScanThread() {
    if (scanThread_.joinable())
        scanThread_.join();
}

void MemoryScanner::WaitSnapshotThread() {
    if (snapshotThread_.joinable())
        snapshotThread_.join();
}

bool MemoryScanner::IsReadableRegion(const MEMORY_BASIC_INFORMATION& mbi) const {
    if (mbi.State != MEM_COMMIT) return false;
    if (mbi.Protect & PAGE_GUARD) return false;
    if (mbi.Protect & PAGE_NOACCESS) return false;
    DWORD p = mbi.Protect & 0xFF;
    return p == PAGE_READONLY || p == PAGE_READWRITE || p == PAGE_WRITECOPY ||
           p == PAGE_EXECUTE_READ || p == PAGE_EXECUTE_READWRITE || p == PAGE_EXECUTE_WRITECOPY;
}

bool MemoryScanner::CompareValue(GME_ValueType type, const void* mem, const void* target) const {
    const bool truncated = (scanFlags_ & GME_SCAN_FLAG_TRUNCATED) != 0;
    const bool cmpGt = (scanFlags_ & GME_SCAN_FLAG_COMPARE_GT) != 0;
    const bool cmpLt = (scanFlags_ & GME_SCAN_FLAG_COMPARE_LT) != 0;

    auto rel = [&](auto a, auto b) -> bool {
        if (cmpGt) return a > b;
        if (cmpLt) return a < b;
        return a == b;
    };

    switch (type) {
    case GME_TYPE_BYTE:
        return rel(*static_cast<const unsigned char*>(mem), *static_cast<const unsigned char*>(target));
    case GME_TYPE_INT16:
        return rel(*static_cast<const short*>(mem), *static_cast<const short*>(target));
    case GME_TYPE_INT32:
        return rel(*static_cast<const int*>(mem), *static_cast<const int*>(target));
    case GME_TYPE_INT64:
        return rel(*static_cast<const long long*>(mem), *static_cast<const long long*>(target));
    case GME_TYPE_FLOAT: {
        const float a = *static_cast<const float*>(mem);
        const float b = *static_cast<const float*>(target);
        if (cmpGt || cmpLt) {
            if (truncated)
                return rel(static_cast<int>(a), static_cast<int>(b));
            return rel(a, b);
        }
        if (truncated)
            return static_cast<int>(a) == static_cast<int>(b);
        return std::fabs(a - b) < 0.0001f;
    }
    case GME_TYPE_DOUBLE: {
        const double a = *static_cast<const double*>(mem);
        const double b = *static_cast<const double*>(target);
        if (cmpGt || cmpLt) {
            if (truncated)
                return rel(static_cast<int>(a), static_cast<int>(b));
            return rel(a, b);
        }
        if (truncated)
            return static_cast<int>(a) == static_cast<int>(b);
        return std::fabs(a - b) < 0.0000001;
    }
    default:
        return false;
    }
}

bool MemoryScanner::CompareFuzzy(GME_ValueType type, const void* oldVal, const void* newVal, GME_FuzzyFilter filter) const {
    if (filter == GME_FUZZY_UNKNOWN) return true;

    auto cmpInt = [&](auto readOld, auto readNew) {
        if (filter == GME_FUZZY_CHANGED) return readOld != readNew;
        if (filter == GME_FUZZY_UNCHANGED) return readOld == readNew;
        if (filter == GME_FUZZY_INCREASED) return readNew > readOld;
        if (filter == GME_FUZZY_DECREASED) return readNew < readOld;
        return false;
    };

    switch (type) {
    case GME_TYPE_BYTE:
        return cmpInt(*static_cast<const unsigned char*>(oldVal), *static_cast<const unsigned char*>(newVal));
    case GME_TYPE_INT16:
        return cmpInt(*static_cast<const short*>(oldVal), *static_cast<const short*>(newVal));
    case GME_TYPE_INT32:
        return cmpInt(*static_cast<const int*>(oldVal), *static_cast<const int*>(newVal));
    case GME_TYPE_INT64:
        return cmpInt(*static_cast<const long long*>(oldVal), *static_cast<const long long*>(newVal));
    case GME_TYPE_FLOAT: {
        float o = *static_cast<const float*>(oldVal);
        float n = *static_cast<const float*>(newVal);
        if (filter == GME_FUZZY_CHANGED) return o != n;
        if (filter == GME_FUZZY_UNCHANGED) return o == n;
        if (filter == GME_FUZZY_INCREASED) return n > o;
        if (filter == GME_FUZZY_DECREASED) return n < o;
        return false;
    }
    case GME_TYPE_DOUBLE: {
        double o = *static_cast<const double*>(oldVal);
        double n = *static_cast<const double*>(newVal);
        if (filter == GME_FUZZY_CHANGED) return o != n;
        if (filter == GME_FUZZY_UNCHANGED) return o == n;
        if (filter == GME_FUZZY_INCREASED) return n > o;
        if (filter == GME_FUZZY_DECREASED) return n < o;
        return false;
    }
    default:
        return false;
    }
}

void MemoryScanner::FillScanResult(const ScanCandidate& c, GME_ScanResult* out) const {
    memset(out, 0, sizeof(*out));
    out->address = c.address;
    out->valueType = c.valueType;
    memcpy(out->value.raw, c.raw, 8);
    out->encRuleId = c.encRuleId;
    strncpy_s(out->note, c.note, _TRUNCATE);
    ProcessManager::Instance().QueryModuleInfo(c.address, out->moduleName, GME_MAX_MODULE_NAME, &out->moduleOffset);
}

DWORD MemoryScanner::GetResultCount() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return static_cast<DWORD>(results_.size());
}

bool MemoryScanner::GetResult(DWORD index, GME_ScanResult* out) const {
    if (!out) return false;
    std::lock_guard<std::mutex> lock(mutex_);
    if (index >= results_.size()) return false;
    FillScanResult(results_[index], out);
    return true;
}

void MemoryScanner::SetResultLimit(size_t limit) {
    if (limit == 0) limit = kDefaultScanResultLimit;
    maxResultLimit_ = (std::min)(limit, kMaxScanResults);
}

void MemoryScanner::ResetResults() {
    WaitScanThread();
    WaitSnapshotThread();
    std::lock_guard<std::mutex> lock(mutex_);
    results_.clear();
    fuzzyBaseline_.clear();
    fuzzyFirstBaseline_.clear();
    fuzzyInitialized_ = false;
    undoStack_.clear();
    regionCache_.Clear();
}

void MemoryScanner::PushUndoStateLocked() {
    if (results_.empty() && !fuzzyInitialized_) return;
    ScanHistoryEntry entry;
    entry.results = results_;
    entry.fuzzyBaseline = fuzzyBaseline_;
    entry.fuzzyFirstBaseline = fuzzyFirstBaseline_;
    entry.fuzzyInitialized = fuzzyInitialized_;
    entry.currentType = currentType_;
    entry.currentMode = currentMode_;
    undoStack_.push_back(std::move(entry));
    if (undoStack_.size() > kMaxUndoDepth)
        undoStack_.erase(undoStack_.begin());
}

bool MemoryScanner::UndoScan() {
    if (scanRunning_.load() || snapshotRunning_.load()) {
        SetLastErrorMsg("Scan running");
        return false;
    }
    WaitScanThread();
    std::lock_guard<std::mutex> lock(mutex_);
    if (undoStack_.empty()) {
        SetLastErrorMsg("Nothing to undo");
        return false;
    }
    ScanHistoryEntry entry = std::move(undoStack_.back());
    undoStack_.pop_back();
    results_ = std::move(entry.results);
    fuzzyBaseline_ = std::move(entry.fuzzyBaseline);
    fuzzyFirstBaseline_ = std::move(entry.fuzzyFirstBaseline);
    fuzzyInitialized_ = entry.fuzzyInitialized;
    currentType_ = entry.currentType;
    currentMode_ = entry.currentMode;
    return true;
}

bool MemoryScanner::CanUndoScan() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return !undoStack_.empty();
}

bool MemoryScanner::CancelScan() {
    cancelScan_.store(true);
    WaitScanThread();
    scanRunning_.store(false);
    return true;
}

bool MemoryScanner::StartScan(GME_ScanMode mode, GME_ValueType type, const void* value, DWORD valueSize, DWORD encRules, DWORD scanFlags) {
    if (scanRunning_.load() || snapshotRunning_.load()) {
        SetLastErrorMsg("Scan already running");
        return false;
    }
    if (!ProcessManager::Instance().IsAttached()) {
        SetLastErrorMsg("Not attached");
        return false;
    }

    if ((type == GME_TYPE_UTF8 || type == GME_TYPE_UTF16) && mode != GME_SCAN_EXACT) {
        SetLastErrorMsg("String scan supports exact mode only");
        return false;
    }

    WaitScanThread();
    cancelScan_.store(false);
    scanProgress_.store(0.f);
    currentType_ = type;
    currentMode_ = mode;
    scanFlags_ = scanFlags;

    {
        std::lock_guard<std::mutex> lock(mutex_);
        if (!results_.empty() || fuzzyInitialized_)
            PushUndoStateLocked();
    }

    if (mode == GME_SCAN_FUZZY) {
        std::lock_guard<std::mutex> lock(mutex_);
        results_.clear();
        fuzzyBaseline_.clear();
        fuzzyFirstBaseline_.clear();
        fuzzyInitialized_ = false;
        scanRunning_.store(true);
        scanThread_ = std::thread(&MemoryScanner::ScanThreadFuzzyFirst, this, type);
        return true;
    }

    if (mode == GME_SCAN_SNAPSHOT) {
        return SnapshotDiff(type);
    }

    std::lock_guard<std::mutex> lock(mutex_);
    results_.clear();
    fuzzyBaseline_.clear();
    fuzzyFirstBaseline_.clear();
    fuzzyInitialized_ = false;
    scanRunning_.store(true);

    if (mode == GME_SCAN_ENCRYPTED) {
        lastEncRules_ = encRules;
        scanThread_ = std::thread(&MemoryScanner::ScanThreadEncrypted, this, type, value, valueSize, encRules);
    } else if (type == GME_TYPE_UTF8 || type == GME_TYPE_UTF16) {
        if (!value || valueSize == 0) {
            scanRunning_.store(false);
            SetLastErrorMsg("Empty string pattern");
            return false;
        }
        std::vector<unsigned char> pat(static_cast<const unsigned char*>(value),
            static_cast<const unsigned char*>(value) + valueSize);
        scanThread_ = std::thread(&MemoryScanner::ScanThreadString, this, type, std::move(pat));
    } else
        scanThread_ = std::thread(&MemoryScanner::ScanThreadExact, this, type, value, valueSize);

    return true;
}

bool MemoryScanner::GetLastScanMode(GME_ScanMode* mode) const {
    if (!mode) return false;
    std::lock_guard<std::mutex> lock(mutex_);
    *mode = currentMode_;
    return true;
}

bool MemoryScanner::NextScan(GME_FuzzyFilter filter) {
    return NextScanEx(filter, currentType_, nullptr, 0, 0);
}

bool MemoryScanner::NextScanEx(GME_FuzzyFilter filter, GME_ValueType type, const void* value, DWORD valueSize, DWORD scanFlags) {
    if (scanRunning_.load() || snapshotRunning_.load()) {
        SetLastErrorMsg("Scan already running");
        return false;
    }
    if (!ProcessManager::Instance().IsAttached()) {
        SetLastErrorMsg("Not attached");
        return false;
    }

    GME_ScanMode mode;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        mode = currentMode_;
    }

    if (mode == GME_SCAN_FUZZY) {
        if (!fuzzyInitialized_) {
            SetLastErrorMsg("Run unknown-initial-value scan first");
            return false;
        }
        if (filter == GME_FUZZY_ALL)
            return RestoreFuzzyBaseline();

        WaitScanThread();
        {
            std::lock_guard<std::mutex> lock(mutex_);
            PushUndoStateLocked();
        }
        cancelScan_.store(false);
        scanProgress_.store(0.f);
        scanRunning_.store(true);
        scanThread_ = std::thread(&MemoryScanner::ScanThreadFuzzyNext, this, filter);
        return true;
    }

    if (mode != GME_SCAN_EXACT && mode != GME_SCAN_ENCRYPTED) {
        SetLastErrorMsg("Run a new scan first");
        return false;
    }

    if (!value || valueSize == 0) {
        SetLastErrorMsg("Enter a new scan value");
        return false;
    }

    WaitScanThread();
    {
        std::lock_guard<std::mutex> lock(mutex_);
        if (results_.empty()) {
            SetLastErrorMsg("Found list is empty - run new scan first");
            return false;
        }
        PushUndoStateLocked();
        memcpy(nextScanValue_, value, valueSize > 8 ? 8 : valueSize);
        nextScanValueSize_ = valueSize;
        currentType_ = type;
        scanFlags_ = scanFlags;
    }

    cancelScan_.store(false);
    scanProgress_.store(0.f);
    scanRunning_.store(true);

    if (mode == GME_SCAN_ENCRYPTED)
        scanThread_ = std::thread(&MemoryScanner::ScanThreadEncryptedNext, this, type, value, valueSize);
    else
        scanThread_ = std::thread(&MemoryScanner::ScanThreadExactNext, this, value, valueSize);

    return true;
}

bool MemoryScanner::RestoreFuzzyBaseline() {
    if (!fuzzyInitialized_) {
        SetLastErrorMsg("Run unknown-initial-value scan first");
        return false;
    }
    WaitScanThread();
    std::lock_guard<std::mutex> lock(mutex_);
    results_ = fuzzyFirstBaseline_;
    fuzzyBaseline_ = fuzzyFirstBaseline_;
    return true;
}

void MemoryScanner::ScanThreadExact(GME_ValueType type, const void* value, DWORD /*valueSize*/) {
    auto& pm = ProcessManager::Instance();
    DWORD vsize = GetValueSize(type);
    std::vector<ScanCandidate> local;
    local.reserve(4096);
    regionCache_.Build(pm.GetHandle(), scanFlags_);

    const int targetInt32 = (type == GME_TYPE_INT32 || type == GME_TYPE_ALL)
        ? *static_cast<const int*>(value) : 0;
    const ScanAllTargets allTargets = (type == GME_TYPE_ALL)
        ? BuildScanAllTargets(targetInt32) : ScanAllTargets{};
    const bool truncated = (scanFlags_ & GME_SCAN_FLAG_TRUNCATED) != 0;
    const bool cmpRel = (scanFlags_ & (GME_SCAN_FLAG_COMPARE_GT | GME_SCAN_FLAG_COMPARE_LT)) != 0;
    const size_t maxResults = maxResultLimit_;

    ScanReadableBlocksParallel(pm.GetHandle(), regionCache_,
        [&](GME_UINT64 blockBase, const unsigned char* data, SIZE_T size,
            std::vector<ScanCandidate>& tl, size_t cap) {
            if (tl.size() >= cap) return;
            if (cmpRel || (type != GME_TYPE_ALL && type != GME_TYPE_INT32 && type != GME_TYPE_FLOAT && type != GME_TYPE_DOUBLE)) {
                for (SIZE_T off = 0; off + vsize <= size; off += vsize) {
                    if (CompareValue(type, data + off, value)) {
                        ScanCandidate c{};
                        c.address = blockBase + off;
                        c.valueType = type;
                        memcpy(c.raw, data + off, vsize);
                        strncpy_s(c.note, cmpRel
                            ? ((scanFlags_ & GME_SCAN_FLAG_COMPARE_GT) ? "gt" : "lt")
                            : "exact", _TRUNCATE);
                        tl.push_back(c);
                        if (tl.size() >= cap) return;
                    }
                }
                return;
            }
            if (type == GME_TYPE_ALL) {
                ScanExactAllTypesInBuffer(data, size, blockBase, allTargets, tl, cap, scanFlags_);
            } else if (type == GME_TYPE_INT32) {
                ScanExactInt32InBuffer(data, size, blockBase, targetInt32, tl, cap);
            } else if (type == GME_TYPE_FLOAT) {
                if (truncated) {
                    const int ti = static_cast<int>(*static_cast<const float*>(value));
                    ScanExactFloatTruncInBuffer(data, size, blockBase, ti, tl, cap);
                } else {
                    ScanExactFloatInBuffer(data, size, blockBase, *static_cast<const float*>(value), tl, cap);
                }
            } else if (type == GME_TYPE_DOUBLE) {
                if (truncated) {
                    const int ti = static_cast<int>(*static_cast<const double*>(value));
                    ScanExactDoubleTruncInBuffer(data, size, blockBase, ti, tl, cap);
                } else {
                    ScanExactDoubleInBuffer(data, size, blockBase, *static_cast<const double*>(value), tl, cap);
                }
            }
        },
        local, maxResults, cancelScan_, scanProgress_);

    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(local);
    }
    scanProgress_.store(1.f);
    scanRunning_.store(false);
}

void MemoryScanner::ScanThreadString(GME_ValueType type, std::vector<unsigned char> pattern) {
    auto& pm = ProcessManager::Instance();
    std::vector<ScanCandidate> local;
    local.reserve(4096);
    regionCache_.Build(pm.GetHandle(), scanFlags_);
    const size_t maxResults = maxResultLimit_;

    ScanReadableBlocksParallel(pm.GetHandle(), regionCache_,
        [&](GME_UINT64 blockBase, const unsigned char* data, SIZE_T size,
            std::vector<ScanCandidate>& tl, size_t cap) {
            if (tl.size() >= cap) return;
            ScanExactStringInBuffer(data, size, blockBase, pattern.data(), pattern.size(), type, tl, cap);
        },
        local, maxResults, cancelScan_, scanProgress_);

    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(local);
    }
    scanProgress_.store(1.f);
    scanRunning_.store(false);
}

using EncTransformFn = std::function<bool(GME_ValueType, const void*, unsigned char*, DWORD)>;

struct EncRule {
    int id;
    const char* name;
    EncTransformFn transform;
};

static void writeInt32(unsigned char* out, int v) { memcpy(out, &v, 4); }
static void writeInt64(unsigned char* out, long long v) { memcpy(out, &v, 8); }
static void writeFloat(unsigned char* out, float v) { memcpy(out, &v, 4); }
static void writeDouble(unsigned char* out, double v) { memcpy(out, &v, 8); }

void MemoryScanner::ScanThreadEncrypted(GME_ValueType type, const void* value, DWORD /*valueSize*/, DWORD encRules) {
    auto& pm = ProcessManager::Instance();
    DWORD vsize = GetValueSize(type);
    std::vector<ScanCandidate> local;

    std::vector<EncRule> rules;
    auto addRule = [&](int id, const char* name, EncTransformFn transform) {
        if (encRules == 0 || (encRules & (1u << id)))
            rules.push_back({id, name, transform});
    };

    addRule(0, "direct", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        memcpy(o, v, sz);
        (void)t;
        return true;
    });

    addRule(1, "x2", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) * 2; writeInt32(o, x); return true; }
        if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) * 2; writeInt64(o, x); return true; }
        if (t == GME_TYPE_FLOAT) { float x = *static_cast<const float*>(v) * 2.f; writeFloat(o, x); return true; }
        if (t == GME_TYPE_DOUBLE) { double x = *static_cast<const double*>(v) * 2.0; writeDouble(o, x); return true; }
        return false;
    });

    addRule(2, "x4", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) * 4; writeInt32(o, x); return true; }
        if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) * 4; writeInt64(o, x); return true; }
        if (t == GME_TYPE_FLOAT) { float x = *static_cast<const float*>(v) * 4.f; writeFloat(o, x); return true; }
        if (t == GME_TYPE_DOUBLE) { double x = *static_cast<const double*>(v) * 4.0; writeDouble(o, x); return true; }
        return false;
    });

    addRule(3, "div2", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) / 2; writeInt32(o, x); return true; }
        if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) / 2; writeInt64(o, x); return true; }
        return false;
    });

    addRule(4, "div4", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) / 4; writeInt32(o, x); return true; }
        if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) / 4; writeInt64(o, x); return true; }
        return false;
    });

    const int offsets[] = {1, 10, 100, 1000, -1, -10, -100, -1000};
    for (int i = 0; i < 8; ++i) {
        int off = offsets[i];
        addRule(5 + i, off > 0 ? "+offset" : "-offset", [off](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
            if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) + off; writeInt32(o, x); return true; }
            if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) + off; writeInt64(o, x); return true; }
            return false;
        });
    }

    const unsigned char xorKeys[] = {0xFF, 0xAA, 0x55, 0x5A, 0xA5};
    for (int i = 0; i < 5; ++i) {
        unsigned char key = xorKeys[i];
        addRule(13 + i, "xor", [key](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
            memcpy(o, v, sz);
            for (DWORD b = 0; b < sz; ++b) o[b] ^= key;
            (void)t;
            return true;
        });
    }

    std::vector<std::vector<unsigned char>> targets;
    std::vector<std::pair<int, std::string>> targetMeta;
    for (const auto& rule : rules) {
        unsigned char buf[8]{};
        if (rule.transform(type, value, buf, vsize)) {
            targets.emplace_back(buf, buf + vsize);
            targetMeta.emplace_back(rule.id, rule.name);
        }
    }

    SYSTEM_INFO si{};
    GetSystemInfo(&si);
    GME_UINT64 addr = reinterpret_cast<GME_UINT64>(si.lpMinimumApplicationAddress);
    GME_UINT64 maxAddr = reinterpret_cast<GME_UINT64>(si.lpMaximumApplicationAddress);
    GME_UINT64 total = maxAddr - addr;
    GME_UINT64 scanned = 0;
    regionCache_.Build(pm.GetHandle(), scanFlags_);
    const size_t maxResults = maxResultLimit_;

    ScanReadableBlocksParallel(pm.GetHandle(), regionCache_,
        [&](GME_UINT64 blockBase, const unsigned char* data, SIZE_T size,
            std::vector<ScanCandidate>& tl, size_t cap) {
            if (tl.size() >= cap) return;
            for (SIZE_T off = 0; off + vsize <= size; off += vsize) {
                for (size_t ti = 0; ti < targets.size(); ++ti) {
                    if (memcmp(data + off, targets[ti].data(), vsize) == 0) {
                        ScanCandidate c{};
                        c.address = blockBase + off;
                        c.valueType = type;
                        memcpy(c.raw, data + off, vsize);
                        c.encRuleId = targetMeta[ti].first;
                        snprintf(c.note, GME_MAX_NOTE, "enc:%s", targetMeta[ti].second.c_str());
                        tl.push_back(c);
                        break;
                    }
                }
                if (tl.size() >= cap) return;
            }
        },
        local, maxResults, cancelScan_, scanProgress_);
    (void)addr;
    (void)maxAddr;
    (void)total;
    (void)scanned;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(local);
    }
    scanProgress_.store(1.f);
    scanRunning_.store(false);
}

void MemoryScanner::ScanThreadFuzzyFirst(GME_ValueType type) {
    auto& pm = ProcessManager::Instance();
    std::vector<ScanCandidate> local;
    local.reserve(100000);
    regionCache_.Build(pm.GetHandle(), scanFlags_);
    const size_t maxResults = kMaxFuzzyResults;

    ScanReadableBlocksParallel(pm.GetHandle(), regionCache_,
        [&](GME_UINT64 blockBase, const unsigned char* data, SIZE_T size,
            std::vector<ScanCandidate>& tl, size_t cap) {
            if (tl.size() >= cap) return;
            if (type == GME_TYPE_ALL) {
                ScanFuzzyAllTypesInBuffer(data, size, blockBase, tl, cap);
            } else {
                DWORD vsize = GetValueSize(type);
                for (SIZE_T off = 0; off + vsize <= size; off += vsize) {
                    ScanCandidate c{};
                    c.address = blockBase + off;
                    c.valueType = type;
                    memcpy(c.raw, data + off, vsize);
                    strncpy_s(c.note, "fuzzy", _TRUNCATE);
                    tl.push_back(c);
                    if (tl.size() >= cap) return;
                }
            }
        },
        local, maxResults, cancelScan_, scanProgress_);
    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(local);
        fuzzyBaseline_ = results_;
        fuzzyFirstBaseline_ = results_;
        fuzzyInitialized_ = true;
    }
    scanProgress_.store(1.f);
    scanRunning_.store(false);
}

void MemoryScanner::ScanThreadFuzzyNext(GME_FuzzyFilter filter) {
    auto& pm = ProcessManager::Instance();
    std::vector<ScanCandidate> local;
    std::vector<ScanCandidate> baseline;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        baseline = fuzzyBaseline_;
    }

    size_t total = baseline.size();
    for (size_t i = 0; i < baseline.size() && !cancelScan_.load(); ++i) {
        const auto& item = baseline[i];
        const DWORD vsize = GetValueSize(item.valueType);
        unsigned char cur[8]{};
        if (!pm.ReadMemory(item.address, cur, vsize))
            continue;
        if (CompareFuzzy(item.valueType, item.raw, cur, filter)) {
            ScanCandidate c = item;
            memcpy(c.raw, cur, vsize);
            local.push_back(c);
        }
        if (i % 10000 == 0)
            scanProgress_.store(static_cast<float>(i) / static_cast<float>(total));
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(local);
        fuzzyBaseline_ = results_;
    }
    scanProgress_.store(1.f);
    scanRunning_.store(false);
}

void MemoryScanner::ScanThreadExactNext(const void* value, DWORD /*valueSize*/) {
    auto& pm = ProcessManager::Instance();
    std::vector<ScanCandidate> baseline;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        baseline = results_;
    }

    std::vector<ScanCandidate> local;
    local.reserve(baseline.size() / 4 + 1);
    const size_t total = baseline.size();

    for (size_t i = 0; i < baseline.size() && !cancelScan_.load(); ++i) {
        const auto& item = baseline[i];
        const DWORD vsize = GetValueSize(item.valueType);
        unsigned char cur[8]{};
        if (!pm.ReadMemory(item.address, cur, vsize))
            continue;
        if (CompareValue(item.valueType, cur, value)) {
            ScanCandidate c = item;
            memcpy(c.raw, cur, vsize);
            local.push_back(c);
        }
        if (i % 10000 == 0 && total > 0)
            scanProgress_.store(static_cast<float>(i) / static_cast<float>(total));
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(local);
    }
    scanProgress_.store(1.f);
    scanRunning_.store(false);
}

static void buildEncRules(DWORD encRules, std::vector<EncRule>& rules) {
    auto addRule = [&](int id, const char* name, EncTransformFn transform) {
        if (encRules == 0 || (encRules & (1u << id)))
            rules.push_back({id, name, transform});
    };

    addRule(0, "direct", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        memcpy(o, v, sz);
        (void)t;
        return true;
    });

    addRule(1, "x2", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) * 2; writeInt32(o, x); return true; }
        if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) * 2; writeInt64(o, x); return true; }
        if (t == GME_TYPE_FLOAT) { float x = *static_cast<const float*>(v) * 2.f; writeFloat(o, x); return true; }
        if (t == GME_TYPE_DOUBLE) { double x = *static_cast<const double*>(v) * 2.0; writeDouble(o, x); return true; }
        return false;
    });

    addRule(2, "x4", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) * 4; writeInt32(o, x); return true; }
        if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) * 4; writeInt64(o, x); return true; }
        if (t == GME_TYPE_FLOAT) { float x = *static_cast<const float*>(v) * 4.f; writeFloat(o, x); return true; }
        if (t == GME_TYPE_DOUBLE) { double x = *static_cast<const double*>(v) * 4.0; writeDouble(o, x); return true; }
        return false;
    });

    addRule(3, "div2", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) / 2; writeInt32(o, x); return true; }
        if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) / 2; writeInt64(o, x); return true; }
        return false;
    });

    addRule(4, "div4", [](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
        if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) / 4; writeInt32(o, x); return true; }
        if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) / 4; writeInt64(o, x); return true; }
        return false;
    });

    const int offsets[] = {1, 10, 100, 1000, -1, -10, -100, -1000};
    for (int i = 0; i < 8; ++i) {
        int off = offsets[i];
        addRule(5 + i, off > 0 ? "+offset" : "-offset", [off](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
            if (t == GME_TYPE_INT32) { int x = *static_cast<const int*>(v) + off; writeInt32(o, x); return true; }
            if (t == GME_TYPE_INT64) { long long x = *static_cast<const long long*>(v) + off; writeInt64(o, x); return true; }
            return false;
        });
    }

    const unsigned char xorKeys[] = {0xFF, 0xAA, 0x55, 0x5A, 0xA5};
    for (int i = 0; i < 5; ++i) {
        unsigned char key = xorKeys[i];
        addRule(13 + i, "xor", [key](GME_ValueType t, const void* v, unsigned char* o, DWORD sz) {
            memcpy(o, v, sz);
            for (DWORD b = 0; b < sz; ++b) o[b] ^= key;
            (void)t;
            return true;
        });
    }
}

void MemoryScanner::ScanThreadEncryptedNext(GME_ValueType type, const void* value, DWORD /*valueSize*/) {
    auto& pm = ProcessManager::Instance();
    DWORD vsize = GetValueSize(type);
    std::vector<ScanCandidate> baseline;
    DWORD encRules = 0;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        baseline = results_;
        encRules = lastEncRules_;
    }

    std::vector<EncRule> rules;
    buildEncRules(encRules, rules);

    std::vector<std::vector<unsigned char>> targets;
    std::vector<std::pair<int, std::string>> targetMeta;
    for (const auto& rule : rules) {
        unsigned char buf[8]{};
        if (rule.transform(type, value, buf, vsize)) {
            targets.emplace_back(buf, buf + vsize);
            targetMeta.emplace_back(rule.id, rule.name);
        }
    }

    std::vector<ScanCandidate> local;
    local.reserve(baseline.size() / 4 + 1);
    const size_t total = baseline.size();

    for (size_t i = 0; i < baseline.size() && !cancelScan_.load(); ++i) {
        const auto& item = baseline[i];
        const DWORD itemSize = GetValueSize(item.valueType);
        unsigned char cur[8]{};
        if (!pm.ReadMemory(item.address, cur, itemSize))
            continue;

        bool matched = false;
        for (size_t ti = 0; ti < targets.size(); ++ti) {
            if (targetMeta[ti].first != item.encRuleId)
                continue;
            if (memcmp(cur, targets[ti].data(), itemSize) == 0) {
                ScanCandidate c = item;
                memcpy(c.raw, cur, itemSize);
                c.encRuleId = targetMeta[ti].first;
                snprintf(c.note, GME_MAX_NOTE, "enc:%s", targetMeta[ti].second.c_str());
                local.push_back(std::move(c));
                matched = true;
                break;
            }
        }
        (void)matched;

        if (i % 10000 == 0 && total > 0)
            scanProgress_.store(static_cast<float>(i) / static_cast<float>(total));
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(local);
    }
    scanProgress_.store(1.f);
    scanRunning_.store(false);
}

bool MemoryScanner::SnapshotTake() {
    if (scanRunning_.load() || snapshotRunning_.load()) {
        SetLastErrorMsg("Scan running");
        return false;
    }
    if (!ProcessManager::Instance().IsAttached()) {
        SetLastErrorMsg("Not attached");
        return false;
    }

    WaitScanThread();
    WaitSnapshotThread();
    snapshotProgress_.store(0.f);
    snapshotRunning_.store(true);
    snapshotThread_ = std::thread(&MemoryScanner::SnapshotThreadProc, this);
    return true;
}

void MemoryScanner::SnapshotThreadProc() {
    auto& pm = ProcessManager::Instance();
    std::vector<SnapshotRegion> localSnap;

    SYSTEM_INFO si{};
    GetSystemInfo(&si);
    GME_UINT64 addr = reinterpret_cast<GME_UINT64>(si.lpMinimumApplicationAddress);
    GME_UINT64 maxAddr = reinterpret_cast<GME_UINT64>(si.lpMaximumApplicationAddress);
    GME_UINT64 total = maxAddr - addr;
    GME_UINT64 scanned = 0;

    while (addr < maxAddr) {
        MEMORY_BASIC_INFORMATION mbi{};
        if (VirtualQueryEx(pm.GetHandle(), reinterpret_cast<LPCVOID>(addr), &mbi, sizeof(mbi)) != sizeof(mbi))
            break;

        if (IsReadableRegion(mbi)) {
            SnapshotRegion region;
            region.base = reinterpret_cast<GME_UINT64>(mbi.BaseAddress);
            region.data.resize(mbi.RegionSize);
            SIZE_T read = 0;
            if (ReadProcessMemory(pm.GetHandle(), mbi.BaseAddress, region.data.data(), mbi.RegionSize, &read) && read > 0) {
                region.data.resize(read);
                localSnap.push_back(std::move(region));
            }
        }
        scanned += mbi.RegionSize;
        if (total > 0)
            snapshotProgress_.store(static_cast<float>(scanned) / static_cast<float>(total));
        addr = reinterpret_cast<GME_UINT64>(mbi.BaseAddress) + mbi.RegionSize;
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        snapshot_ = std::move(localSnap);
        hasSnapshot_ = !snapshot_.empty();
    }
    snapshotProgress_.store(1.f);
    snapshotRunning_.store(false);
}

bool MemoryScanner::SnapshotDiff(GME_ValueType type) {
    if (snapshotRunning_.load()) {
        SetLastErrorMsg("Snapshot in progress");
        return false;
    }
    if (!hasSnapshot_) {
        SetLastErrorMsg("No snapshot - call GME_SnapshotTake first");
        return false;
    }
    WaitScanThread();
    cancelScan_.store(false);
    scanProgress_.store(0.f);
    scanRunning_.store(true);
    currentType_ = type;
    scanThread_ = std::thread(&MemoryScanner::ScanThreadSnapshotDiff, this, type);
    return true;
}

void MemoryScanner::ScanThreadSnapshotDiff(GME_ValueType type) {
    auto& pm = ProcessManager::Instance();
    DWORD vsize = GetValueSize(type);
    std::vector<ScanCandidate> local;
    std::vector<SnapshotRegion> snap;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        snap = snapshot_;
    }

    size_t total = snap.size();
    for (size_t ri = 0; ri < snap.size() && !cancelScan_.load(); ++ri) {
        const auto& region = snap[ri];
        std::vector<unsigned char> cur(region.data.size());
        SIZE_T read = 0;
        if (!ReadProcessMemory(pm.GetHandle(), reinterpret_cast<LPCVOID>(region.base), cur.data(), region.data.size(), &read))
            continue;
        read = min(read, region.data.size());
        for (SIZE_T off = 0; off + vsize <= read; off += vsize) {
            if (memcmp(region.data.data() + off, cur.data() + off, vsize) != 0) {
                ScanCandidate c{};
                c.address = region.base + off;
                c.valueType = type;
                memcpy(c.raw, cur.data() + off, vsize);
                strncpy_s(c.note, "snapshot_diff", _TRUNCATE);
                local.push_back(c);
            }
        }
        scanProgress_.store(static_cast<float>(ri + 1) / static_cast<float>(total));
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(local);
    }
    scanProgress_.store(1.f);
    scanRunning_.store(false);
}

} // namespace gme

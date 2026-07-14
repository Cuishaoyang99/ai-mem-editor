#include "internal.h"
#include "scan_helper.h"
#include <cctype>
#include <thread>
#include <algorithm>

namespace gme {

static const char* ModuleBasename(const char* path) {
    if (!path) return "";
    const char* base = path;
    for (const char* p = path; *p; ++p) {
        if (*p == '\\' || *p == '/') base = p + 1;
    }
    return base;
}

static void StripExtension(char* stem, size_t stemSize) {
    if (!stem || stemSize == 0) return;
    char* dot = strrchr(stem, '.');
    if (dot) *dot = '\0';
}

static bool ModuleNameMatchesFilter(const char* moduleName, const char* filter) {
    if (!filter || filter[0] == '\0') return true;
    if (!moduleName || moduleName[0] == '\0') return false;
    if (_stricmp(moduleName, filter) == 0) return true;

    const char* modBase = ModuleBasename(moduleName);
    const char* filtBase = ModuleBasename(filter);
    if (_stricmp(modBase, filtBase) == 0) return true;

    char modStem[260]{};
    char filtStem[260]{};
    strncpy_s(modStem, modBase, _TRUNCATE);
    strncpy_s(filtStem, filtBase, _TRUNCATE);
    StripExtension(modStem, sizeof(modStem));
    StripExtension(filtStem, sizeof(filtStem));
    return _stricmp(modStem, filtStem) == 0;
}

AobScanner& AobScanner::Instance() {
    static AobScanner inst;
    return inst;
}

bool AobScanner::ParsePattern(const char* pattern, std::vector<AobPatternByte>& out) {
    out.clear();
    if (!pattern) return false;
    std::string p(pattern);
    for (size_t i = 0; i < p.size();) {
        while (i < p.size() && isspace((unsigned char)p[i])) ++i;
        if (i >= p.size()) break;
        if (p[i] == '?') {
            out.push_back({ true, 0 });
            ++i;
            if (i < p.size() && p[i] == '?') ++i;
            continue;
        }
        if (i + 1 >= p.size()) return false;
        char hex[3] = { p[i], p[i + 1], 0 };
        out.push_back({ false, (unsigned char)strtoul(hex, nullptr, 16) });
        i += 2;
    }
    return !out.empty();
}

bool AobScanner::StartScan(const char* pattern, const char* moduleName) {
    if (running_.load()) return false;
    if (!ProcessManager::Instance().IsAttached()) {
        SetLastErrorMsg("Not attached to process");
        return false;
    }
    std::vector<AobPatternByte> pat;
    if (!ParsePattern(pattern, pat)) {
        SetLastErrorMsg("Invalid AOB pattern");
        return false;
    }
    moduleFilter_ = moduleName ? moduleName : "";
    pattern_ = std::move(pat);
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

void AobScanner::Cancel() { cancel_ = true; }

DWORD AobScanner::GetResultCount() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return static_cast<DWORD>(results_.size());
}

bool AobScanner::GetResult(DWORD index, GME_AobResult* out) const {
    if (!out) return false;
    std::lock_guard<std::mutex> lock(mutex_);
    if (index >= results_.size()) return false;
    *out = results_[index];
    return true;
}

void AobScanner::Reset() {
    Cancel();
    if (thread_.joinable()) thread_.join();
    std::lock_guard<std::mutex> lock(mutex_);
    results_.clear();
    running_ = false;
    progress_ = 0.f;
}

void AobScanner::ScanThread() {
    auto& pm = ProcessManager::Instance();
    regionCache_.Build(pm.GetHandle());
    const auto& blocks = regionCache_.Blocks();
    const size_t patLen = pattern_.size();
    if (patLen == 0) {
        running_ = false;
        progress_ = 1.f;
        return;
    }

    unsigned char firstByte = 0;
    bool useFirstByteSkip = false;
    if (!pattern_[0].wildcard) {
        firstByte = pattern_[0].value;
        useFirstByteSkip = true;
    }

    unsigned hw = std::thread::hardware_concurrency();
    if (hw == 0) hw = 4;
    unsigned threadCount = (std::min)((std::max)(1u, hw > 1 ? hw - 1 : 1u), 8u);
    threadCount = (std::min)(threadCount, static_cast<unsigned>(blocks.empty() ? 1u : blocks.size()));

    std::vector<std::vector<GME_AobResult>> threadResults(threadCount);
    std::atomic<size_t> nextBlock{ 0 };
    const size_t totalBlocks = blocks.size();

    std::vector<std::thread> threads;
    threads.reserve(threadCount);

    for (unsigned t = 0; t < threadCount; ++t) {
        threads.emplace_back([&, t]() {
            std::vector<unsigned char> buffer;
            auto& local = threadResults[t];
            local.reserve(256);

            while (!cancel_.load()) {
                const size_t bi = nextBlock.fetch_add(1);
                if (bi >= totalBlocks) break;

                progress_.store(static_cast<float>(bi) / static_cast<float>(totalBlocks));
                const auto& b = blocks[bi];
                buffer.resize(b.size);
                SIZE_T read = 0;
                if (!ReadProcessMemory(pm.GetHandle(), (LPCVOID)b.base, buffer.data(), b.size, &read))
                    continue;

                const SIZE_T limit = read >= patLen ? read - patLen + 1 : 0;
                for (SIZE_T i = 0; i < limit; ++i) {
                    if (local.size() >= 10000) break;
                    if (useFirstByteSkip && buffer[i] != firstByte) continue;
                    bool match = true;
                    for (size_t j = 0; j < patLen; ++j) {
                        if (!pattern_[j].wildcard && buffer[i + j] != pattern_[j].value) {
                            match = false;
                            break;
                        }
                    }
                    if (!match) continue;

                    GME_AobResult r{};
                    r.address = b.base + i;
                    pm.QueryModuleInfo(r.address, r.moduleName, GME_MAX_MODULE_NAME, &r.moduleOffset);
                    if (!moduleFilter_.empty() &&
                        !ModuleNameMatchesFilter(r.moduleName, moduleFilter_.c_str()))
                        continue;
                    local.push_back(r);
                }
            }
        });
    }

    for (auto& th : threads)
        if (th.joinable()) th.join();

    std::vector<GME_AobResult> merged;
    merged.reserve(1024);
    for (auto& part : threadResults) {
        for (auto& r : part) {
            if (merged.size() >= 10000) break;
            merged.push_back(std::move(r));
        }
        if (merged.size() >= 10000) break;
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        results_ = std::move(merged);
    }
    progress_ = 1.f;
    running_ = false;
}

} // namespace gme

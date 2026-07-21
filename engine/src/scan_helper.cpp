#include "scan_helper.h"
#include "internal.h"
#include <algorithm>
#include <climits>
#include <cmath>
#include <emmintrin.h>
#include <smmintrin.h>
#include <thread>
#include <string>
#include <psapi.h>

namespace gme {

namespace {

constexpr float kFloatEps = 0.0001f;
constexpr double kDoubleEps = 0.0000001;
const __m128 kSignMaskPs = _mm_castsi128_ps(_mm_set1_epi32(static_cast<int>(0x80000000u)));

inline bool floatExactMatch(float a, float b) {
    return std::fabs(a - b) < kFloatEps;
}

inline bool doubleExactMatch(double a, double b) {
    return std::fabs(a - b) < kDoubleEps;
}

} // namespace

bool ScanRegionCache::IsReadableRegion(const MEMORY_BASIC_INFORMATION& mbi, DWORD scanFlags) {
    if (mbi.State != MEM_COMMIT) return false;
    if (mbi.Protect & PAGE_GUARD) return false;
    if (mbi.Protect & PAGE_NOACCESS) return false;
    DWORD p = mbi.Protect & 0xFF;
    const bool readable =
        p == PAGE_READONLY || p == PAGE_READWRITE || p == PAGE_WRITECOPY ||
        p == PAGE_EXECUTE_READ || p == PAGE_EXECUTE_READWRITE || p == PAGE_EXECUTE_WRITECOPY;
    if (!readable) return false;

    if ((scanFlags & GME_SCAN_FLAG_WRITABLE) != 0) {
        const bool writable =
            p == PAGE_READWRITE || p == PAGE_WRITECOPY ||
            p == PAGE_EXECUTE_READWRITE || p == PAGE_EXECUTE_WRITECOPY;
        if (!writable) return false;
    }

    const bool wantPrivate = (scanFlags & GME_SCAN_FLAG_PRIVATE) != 0;
    const bool wantImage = (scanFlags & GME_SCAN_FLAG_IMAGE) != 0;
    if (wantPrivate || wantImage) {
        const bool isPrivate = mbi.Type == MEM_PRIVATE;
        const bool isImage = mbi.Type == MEM_IMAGE;
        if (wantPrivate && wantImage) {
            if (!isPrivate && !isImage) return false;
        } else if (wantPrivate) {
            if (!isPrivate) return false;
        } else if (wantImage) {
            if (!isImage) return false;
        }
    }

    return true;
}

bool ScanRegionCache::IsSystemModulePath(const char* path) {
    if (!path || !path[0]) return false;
    // Normalize to lowercase-ish compare for common Windows dirs
    std::string lower(path);
    for (auto& c : lower) {
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
        if (c == '/') c = '\\';
    }
    return lower.find("\\windows\\system32\\") != std::string::npos ||
           lower.find("\\windows\\syswow64\\") != std::string::npos ||
           lower.find("\\windows\\winsxs\\") != std::string::npos ||
           lower.find("\\windows\\systemapps\\") != std::string::npos;
}

void ScanRegionCache::CollectSystemModuleRanges(HANDLE process, std::vector<std::pair<GME_UINT64, GME_UINT64>>& ranges) {
    ranges.clear();
    HMODULE modules[1024];
    DWORD needed = 0;
    if (!EnumProcessModulesEx(process, modules, sizeof(modules), &needed, LIST_MODULES_ALL))
        return;
    DWORD count = needed / sizeof(HMODULE);
    for (DWORD i = 0; i < count; ++i) {
        char path[MAX_PATH]{};
        if (!GetModuleFileNameExA(process, modules[i], path, MAX_PATH))
            continue;
        if (!IsSystemModulePath(path))
            continue;
        MODULEINFO mi{};
        if (!GetModuleInformation(process, modules[i], &mi, sizeof(mi)))
            continue;
        GME_UINT64 base = reinterpret_cast<GME_UINT64>(mi.lpBaseOfDll);
        ranges.emplace_back(base, base + mi.SizeOfImage);
    }
}

bool ScanRegionCache::AddressInRanges(GME_UINT64 addr, SIZE_T size, const std::vector<std::pair<GME_UINT64, GME_UINT64>>& ranges) {
    if (ranges.empty() || size == 0) return false;
    const GME_UINT64 end = addr + size;
    for (const auto& r : ranges) {
        // Overlap of [addr, end) with [r.first, r.second)
        if (addr < r.second && end > r.first)
            return true;
    }
    return false;
}

void ScanRegionCache::Clear() {
    blocks_.clear();
    totalBytes_ = 0;
}

void ScanRegionCache::Build(HANDLE process, DWORD scanFlags) {
    blocks_.clear();
    totalBytes_ = 0;
    if (!process) return;

    std::vector<std::pair<GME_UINT64, GME_UINT64>> systemRanges;
    if ((scanFlags & GME_SCAN_FLAG_EXCLUDE_SYSTEM_MODULES) != 0)
        CollectSystemModuleRanges(process, systemRanges);

    SYSTEM_INFO si{};
    GetSystemInfo(&si);
    GME_UINT64 addr = reinterpret_cast<GME_UINT64>(si.lpMinimumApplicationAddress);
    GME_UINT64 maxAddr = reinterpret_cast<GME_UINT64>(si.lpMaximumApplicationAddress);

    ScanMemBlock pending{};
    bool hasPending = false;

    auto flushPending = [&]() {
        if (hasPending && pending.size > 0) {
            blocks_.push_back(pending);
            totalBytes_ += pending.size;
            pending = {};
            hasPending = false;
        }
    };

    while (addr < maxAddr) {
        MEMORY_BASIC_INFORMATION mbi{};
        if (VirtualQueryEx(process, reinterpret_cast<LPCVOID>(addr), &mbi, sizeof(mbi)) != sizeof(mbi))
            break;

        if (IsReadableRegion(mbi, scanFlags)) {
            GME_UINT64 regionBase = reinterpret_cast<GME_UINT64>(mbi.BaseAddress);
            SIZE_T regionSize = mbi.RegionSize;
            if (!systemRanges.empty() && AddressInRanges(regionBase, regionSize, systemRanges)) {
                // Skip entire region if it overlaps a system module image
                flushPending();
            } else {
                SIZE_T offset = 0;
                while (offset < regionSize) {
                    SIZE_T chunk = (std::min)(regionSize - offset, kMaxReadSize);
                    if (hasPending && pending.base + pending.size == regionBase + offset &&
                        pending.size + chunk <= kMaxReadSize) {
                        pending.size += chunk;
                    } else {
                        flushPending();
                        pending.base = regionBase + offset;
                        pending.size = chunk;
                        hasPending = true;
                    }
                    offset += chunk;
                }
            }
        } else {
            flushPending();
        }
        addr = reinterpret_cast<GME_UINT64>(mbi.BaseAddress) + mbi.RegionSize;
    }
    flushPending();
}

void ForEachReadableBlock(
    HANDLE process,
    ScanRegionCache& cache,
    std::vector<unsigned char>& buffer,
    const ScanBlockCallback& callback,
    std::atomic<bool>& cancel,
    std::atomic<float>& progress) {
    if (buffer.size() < ScanRegionCache::kMaxReadSize)
        buffer.resize(ScanRegionCache::kMaxReadSize);

    const GME_UINT64 total = cache.TotalBytes();
    GME_UINT64 scanned = 0;

    for (const auto& block : cache.Blocks()) {
        if (cancel.load()) break;

        SIZE_T offset = 0;
        while (offset < block.size && !cancel.load()) {
            const SIZE_T chunk = (std::min)(block.size - offset, static_cast<SIZE_T>(buffer.size()));
            SIZE_T read = 0;
            const GME_UINT64 readAddr = block.base + offset;
            if (!ReadProcessMemory(process, reinterpret_cast<LPCVOID>(readAddr), buffer.data(), chunk, &read) || read == 0)
                break;

            callback(readAddr, buffer.data(), read);
            offset += read;
        }

        scanned += block.size;
        if (total > 0)
            progress.store(static_cast<float>(scanned) / static_cast<float>(total));
    }
}

static void pushCandidate(
    std::vector<ScanCandidate>& out,
    size_t maxResults,
    GME_UINT64 address,
    GME_ValueType type,
    const unsigned char* raw,
    DWORD vsize,
    const char* note) {
    if (out.size() >= maxResults) return;
    ScanCandidate c{};
    c.address = address;
    c.valueType = type;
    memcpy(c.raw, raw, vsize);
    strncpy_s(c.note, note, _TRUNCATE);
    out.push_back(c);
}

void ScanExactInt32InBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    int target,
    std::vector<ScanCandidate>& out,
    size_t maxResults) {
    if (size < 4) return;

    const __m128i targetVec = _mm_set1_epi32(target);
    SIZE_T off = 0;

    for (; off + 16 <= size; off += 16) {
        const __m128i chunk = _mm_loadu_si128(reinterpret_cast<const __m128i*>(data + off));
        const __m128i cmp = _mm_cmpeq_epi32(chunk, targetVec);
        const int mask = _mm_movemask_ps(_mm_castsi128_ps(cmp));
        if (mask == 0) continue;

        for (SIZE_T i = 0; i < 16; i += 4) {
            if (off + i + 4 > size) break;
            if (*reinterpret_cast<const int*>(data + off + i) == target) {
                pushCandidate(out, maxResults, baseAddr + off + i, GME_TYPE_INT32,
                              data + off + i, 4, "exact");
                if (out.size() >= maxResults) return;
            }
        }
    }

    for (; off + 4 <= size; off += 4) {
        if (*reinterpret_cast<const int*>(data + off) == target) {
            pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_INT32, data + off, 4, "exact");
            if (out.size() >= maxResults) return;
        }
    }
}

void ScanExactFloatInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    float target,
    std::vector<ScanCandidate>& out,
    size_t maxResults) {
    if (size < 4) return;

    const __m128 targetVec = _mm_set1_ps(target);
    const __m128 epsVec = _mm_set1_ps(kFloatEps);
    SIZE_T off = 0;

    for (; off + 16 <= size; off += 16) {
        const __m128 v0 = _mm_loadu_ps(reinterpret_cast<const float*>(data + off));
        const __m128 v1 = _mm_loadu_ps(reinterpret_cast<const float*>(data + off + 4));
        const __m128 d0 = _mm_andnot_ps(kSignMaskPs, _mm_sub_ps(v0, targetVec));
        const __m128 d1 = _mm_andnot_ps(kSignMaskPs, _mm_sub_ps(v1, targetVec));
        const int mask = _mm_movemask_ps(_mm_cmplt_ps(d0, epsVec)) |
                         (_mm_movemask_ps(_mm_cmplt_ps(d1, epsVec)) << 4);
        if (mask == 0) continue;

        for (SIZE_T i = 0; i < 16; i += 4) {
            if (off + i + 4 > size) break;
            const float v = *reinterpret_cast<const float*>(data + off + i);
            if (floatExactMatch(v, target)) {
                pushCandidate(out, maxResults, baseAddr + off + i, GME_TYPE_FLOAT,
                              data + off + i, 4, "exact");
                if (out.size() >= maxResults) return;
            }
        }
    }

    for (; off + 4 <= size; off += 4) {
        const float v = *reinterpret_cast<const float*>(data + off);
        if (floatExactMatch(v, target)) {
            pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_FLOAT, data + off, 4, "exact");
            if (out.size() >= maxResults) return;
        }
    }
}

void ScanExactDoubleInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    double target,
    std::vector<ScanCandidate>& out,
    size_t maxResults) {
    if (size < 8) return;

    const __m128d targetVec = _mm_set1_pd(target);
    const __m128d epsVec = _mm_set1_pd(kDoubleEps);
    const __m128d signMaskPd = _mm_castsi128_pd(_mm_set1_epi64x(static_cast<long long>(0x8000000000000000ULL)));
    SIZE_T off = 0;

    for (; off + 16 <= size; off += 16) {
        const __m128d v0 = _mm_loadu_pd(reinterpret_cast<const double*>(data + off));
        const __m128d v1 = _mm_loadu_pd(reinterpret_cast<const double*>(data + off + 8));
        const __m128d d0 = _mm_andnot_pd(signMaskPd, _mm_sub_pd(v0, targetVec));
        const __m128d d1 = _mm_andnot_pd(signMaskPd, _mm_sub_pd(v1, targetVec));
        const int mask = _mm_movemask_pd(_mm_cmplt_pd(d0, epsVec)) |
                         (_mm_movemask_pd(_mm_cmplt_pd(d1, epsVec)) << 2);
        if (mask == 0) continue;

        for (SIZE_T i = 0; i < 16; i += 8) {
            if (off + i + 8 > size) break;
            const double v = *reinterpret_cast<const double*>(data + off + i);
            if (doubleExactMatch(v, target)) {
                pushCandidate(out, maxResults, baseAddr + off + i, GME_TYPE_DOUBLE,
                              data + off + i, 8, "exact");
                if (out.size() >= maxResults) return;
            }
        }
    }

    for (; off + 8 <= size; off += 8) {
        const double v = *reinterpret_cast<const double*>(data + off);
        if (doubleExactMatch(v, target)) {
            pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_DOUBLE, data + off, 8, "exact");
            if (out.size() >= maxResults) return;
        }
    }
}

void ScanExactFloatTruncInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    int targetInt,
    std::vector<ScanCandidate>& out,
    size_t maxResults) {
    if (size < 4) return;

    const __m128i targetVec = _mm_set1_epi32(targetInt);
    SIZE_T off = 0;

    for (; off + 16 <= size; off += 16) {
        const __m128 f0 = _mm_loadu_ps(reinterpret_cast<const float*>(data + off));
        const __m128 f1 = _mm_loadu_ps(reinterpret_cast<const float*>(data + off + 4));
        const __m128i ti0 = _mm_cvttps_epi32(f0);
        const __m128i ti1 = _mm_cvttps_epi32(f1);
        const int mask = _mm_movemask_ps(_mm_castsi128_ps(_mm_cmpeq_epi32(ti0, targetVec))) |
                         (_mm_movemask_ps(_mm_castsi128_ps(_mm_cmpeq_epi32(ti1, targetVec))) << 4);
        if (mask == 0) continue;

        for (SIZE_T i = 0; i < 16; i += 4) {
            if (off + i + 4 > size) break;
            const float v = *reinterpret_cast<const float*>(data + off + i);
            if (static_cast<int>(v) == targetInt) {
                pushCandidate(out, maxResults, baseAddr + off + i, GME_TYPE_FLOAT,
                              data + off + i, 4, "exact");
                if (out.size() >= maxResults) return;
            }
        }
    }

    for (; off + 4 <= size; off += 4) {
        const float v = *reinterpret_cast<const float*>(data + off);
        if (static_cast<int>(v) == targetInt) {
            pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_FLOAT, data + off, 4, "exact");
            if (out.size() >= maxResults) return;
        }
    }
}

void ScanExactDoubleTruncInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    int targetInt,
    std::vector<ScanCandidate>& out,
    size_t maxResults) {
    if (size < 8) return;

    const __m128i targetVec = _mm_set1_epi32(targetInt);
    SIZE_T off = 0;

    for (; off + 16 <= size; off += 16) {
        const __m128d d0 = _mm_loadu_pd(reinterpret_cast<const double*>(data + off));
        const __m128d d1 = _mm_loadu_pd(reinterpret_cast<const double*>(data + off + 8));
        const __m128i ti0 = _mm_cvttpd_epi32(d0);
        const __m128i ti1 = _mm_cvttpd_epi32(d1);
        const int mask = _mm_movemask_ps(_mm_castsi128_ps(_mm_cmpeq_epi32(ti0, targetVec))) |
                         (_mm_movemask_ps(_mm_castsi128_ps(_mm_cmpeq_epi32(ti1, targetVec))) << 2);
        if (mask == 0) continue;

        for (SIZE_T i = 0; i < 16; i += 8) {
            if (off + i + 8 > size) break;
            const double v = *reinterpret_cast<const double*>(data + off + i);
            if (static_cast<int>(v) == targetInt) {
                pushCandidate(out, maxResults, baseAddr + off + i, GME_TYPE_DOUBLE,
                              data + off + i, 8, "exact");
                if (out.size() >= maxResults) return;
            }
        }
    }

    for (; off + 8 <= size; off += 8) {
        const double v = *reinterpret_cast<const double*>(data + off);
        if (static_cast<int>(v) == targetInt) {
            pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_DOUBLE, data + off, 8, "exact");
            if (out.size() >= maxResults) return;
        }
    }
}

static bool valueMatchesType(GME_ValueType type, const unsigned char* mem, const void* value, DWORD scanFlags) {
    const bool truncated = (scanFlags & GME_SCAN_FLAG_TRUNCATED) != 0;
    switch (type) {
    case GME_TYPE_BYTE:
        return *mem == *static_cast<const unsigned char*>(value);
    case GME_TYPE_INT16:
        return *reinterpret_cast<const short*>(mem) == *static_cast<const short*>(value);
    case GME_TYPE_INT32:
        return *reinterpret_cast<const int*>(mem) == *static_cast<const int*>(value);
    case GME_TYPE_INT64:
        return *reinterpret_cast<const long long*>(mem) == *static_cast<const long long*>(value);
    case GME_TYPE_FLOAT: {
        const float a = *reinterpret_cast<const float*>(mem);
        if (truncated)
            return static_cast<int>(a) == static_cast<int>(*static_cast<const float*>(value));
        return floatExactMatch(a, *static_cast<const float*>(value));
    }
    case GME_TYPE_DOUBLE: {
        const double a = *reinterpret_cast<const double*>(mem);
        if (truncated)
            return static_cast<int>(a) == static_cast<int>(*static_cast<const double*>(value));
        return doubleExactMatch(a, *static_cast<const double*>(value));
    }
    default:
        return false;
    }
}

ScanAllTargets BuildScanAllTargets(int int32Value) {
    ScanAllTargets t{};
    t.int32Val = int32Value;
    t.int16Val = static_cast<short>(int32Value);
    t.int64Val = static_cast<long long>(int32Value);
    t.byteVal = static_cast<unsigned char>(int32Value & 0xFF);
    t.floatVal = static_cast<float>(int32Value);
    t.doubleVal = static_cast<double>(int32Value);
    const int absVal = int32Value >= 0 ? int32Value : (int32Value == INT_MIN ? INT_MAX : -int32Value);
    t.skipByte = absVal > 255;
    t.skipInt16 = absVal > 65535;
    return t;
}

static bool memEqualsType(GME_ValueType type, const unsigned char* mem, const ScanAllTargets& t, DWORD scanFlags) {
    const bool truncated = (scanFlags & GME_SCAN_FLAG_TRUNCATED) != 0;
    switch (type) {
    case GME_TYPE_BYTE:
        return *mem == t.byteVal;
    case GME_TYPE_INT16:
        return *reinterpret_cast<const short*>(mem) == t.int16Val;
    case GME_TYPE_INT32:
        return *reinterpret_cast<const int*>(mem) == t.int32Val;
    case GME_TYPE_INT64:
        return *reinterpret_cast<const long long*>(mem) == t.int64Val;
    case GME_TYPE_FLOAT: {
        const float a = *reinterpret_cast<const float*>(mem);
        if (truncated)
            return static_cast<int>(a) == t.int32Val;
        return floatExactMatch(a, t.floatVal);
    }
    case GME_TYPE_DOUBLE: {
        const double a = *reinterpret_cast<const double*>(mem);
        if (truncated)
            return static_cast<int>(a) == t.int32Val;
        return doubleExactMatch(a, t.doubleVal);
    }
    default:
        return false;
    }
}

void ScanExactAllTypesInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    const ScanAllTargets& targets,
    std::vector<ScanCandidate>& out,
    size_t maxResults,
    DWORD scanFlags) {
    struct TypeSpec { GME_ValueType type; DWORD size; DWORD align; bool skip; };
    const TypeSpec specs[] = {
        { GME_TYPE_BYTE, 1, 1, targets.skipByte },
        { GME_TYPE_INT16, 2, 2, targets.skipInt16 },
        { GME_TYPE_INT32, 4, 4, false },
        { GME_TYPE_INT64, 8, 8, false },
        { GME_TYPE_FLOAT, 4, 4, false },
        { GME_TYPE_DOUBLE, 8, 8, false },
    };

    for (const auto& spec : specs) {
        if (spec.skip || size < spec.size) continue;
        for (SIZE_T off = 0; off + spec.size <= size; off += spec.align) {
            if (memEqualsType(spec.type, data + off, targets, scanFlags)) {
                pushCandidate(out, maxResults, baseAddr + off, spec.type, data + off, spec.size, "exact");
                if (out.size() >= maxResults) return;
            }
        }
    }
}

void ScanExactStringInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    const unsigned char* pattern,
    SIZE_T patternLen,
    GME_ValueType stringType,
    std::vector<ScanCandidate>& out,
    size_t maxResults) {
    if (!pattern || patternLen == 0 || size < patternLen) return;

    for (SIZE_T off = 0; off + patternLen <= size; ++off) {
        if (memcmp(data + off, pattern, patternLen) != 0) continue;

        ScanCandidate c{};
        c.address = baseAddr + off;
        c.valueType = stringType;
        const SIZE_T copyLen = (std::min)(patternLen, static_cast<SIZE_T>(8));
        memcpy(c.raw, data + off, copyLen);
        if (stringType == GME_TYPE_UTF8)
            strncpy_s(c.note, reinterpret_cast<const char*>(pattern), _TRUNCATE);
        else
            strncpy_s(c.note, "UTF-16 match", _TRUNCATE);
        out.push_back(c);
        if (out.size() >= maxResults) return;
    }
}

void ScanFuzzyAllTypesInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    std::vector<ScanCandidate>& out,
    size_t maxResults) {
    for (SIZE_T off = 0; off < size; ++off) {
        pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_BYTE, data + off, 1, "fuzzy");
        if (out.size() >= maxResults) return;
    }
    for (SIZE_T off = 0; off + 2 <= size; off += 2) {
        pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_INT16, data + off, 2, "fuzzy");
        if (out.size() >= maxResults) return;
    }
    for (SIZE_T off = 0; off + 4 <= size; off += 4) {
        pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_INT32, data + off, 4, "fuzzy");
        if (out.size() >= maxResults) return;
        pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_FLOAT, data + off, 4, "fuzzy");
        if (out.size() >= maxResults) return;
    }
    for (SIZE_T off = 0; off + 8 <= size; off += 8) {
        pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_INT64, data + off, 8, "fuzzy");
        if (out.size() >= maxResults) return;
        pushCandidate(out, maxResults, baseAddr + off, GME_TYPE_DOUBLE, data + off, 8, "fuzzy");
        if (out.size() >= maxResults) return;
    }
}

void ScanReadableBlocksParallel(
    HANDLE process,
    const ScanRegionCache& cache,
    const ParallelBlockFn& blockFn,
    std::vector<ScanCandidate>& merged,
    size_t maxResults,
    std::atomic<bool>& cancel,
    std::atomic<float>& progress) {
    const auto& blocks = cache.Blocks();
    if (blocks.empty()) {
        progress.store(1.f);
        return;
    }

    unsigned hw = std::thread::hardware_concurrency();
    if (hw == 0) hw = 4;
    unsigned threadCount = (std::min)((std::max)(1u, hw > 1 ? hw - 1 : 1u), 8u);
    threadCount = (std::min)(threadCount, static_cast<unsigned>(blocks.size()));

    const size_t perThreadCap = maxResults / threadCount + 4096;

    std::atomic<GME_UINT64> scannedBytes{0};
    const GME_UINT64 totalBytes = cache.TotalBytes();

    std::vector<std::vector<ScanCandidate>> threadResults(threadCount);
    std::vector<std::thread> threads;
    threads.reserve(threadCount);

    for (unsigned t = 0; t < threadCount; ++t) {
        threads.emplace_back([&, t]() {
            std::vector<unsigned char> buffer(ScanRegionCache::kMaxReadSize);
            auto& local = threadResults[t];
            local.reserve(4096);

            for (size_t bi = t; bi < blocks.size(); bi += threadCount) {
                if (cancel.load() || local.size() >= perThreadCap) break;

                const auto& block = blocks[bi];
                SIZE_T offset = 0;
                while (offset < block.size && !cancel.load() && local.size() < perThreadCap) {
                    const SIZE_T chunk = (std::min)(block.size - offset, static_cast<SIZE_T>(buffer.size()));
                    SIZE_T read = 0;
                    const GME_UINT64 readAddr = block.base + offset;
                    if (!ReadProcessMemory(process, reinterpret_cast<LPCVOID>(readAddr), buffer.data(), chunk, &read) || read == 0)
                        break;

                    blockFn(readAddr, buffer.data(), read, local, perThreadCap);
                    offset += read;
                }

                scannedBytes.fetch_add(block.size, std::memory_order_relaxed);
                if (totalBytes > 0) {
                    const auto done = scannedBytes.load(std::memory_order_relaxed);
                    progress.store(static_cast<float>(done) / static_cast<float>(totalBytes));
                }
            }
        });
    }

    for (auto& th : threads)
        if (th.joinable()) th.join();

    merged.clear();
    merged.reserve((std::min)(maxResults, static_cast<size_t>(1024)));
    for (auto& part : threadResults) {
        for (auto& c : part) {
            if (merged.size() >= maxResults) break;
            merged.push_back(std::move(c));
        }
        if (merged.size() >= maxResults) break;
    }

    if (merged.size() >= maxResults && !merged.empty())
        strncpy_s(merged.back().note, "capped", _TRUNCATE);

    progress.store(1.f);
}

} // namespace gme

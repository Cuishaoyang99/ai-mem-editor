#pragma once

#include "../include/gme_api.h"
#include <vector>
#include <functional>
#include <atomic>

namespace gme {

struct ScanMemBlock {
    GME_UINT64 base = 0;
    SIZE_T size = 0;
};

class ScanRegionCache {
public:
    static constexpr SIZE_T kMaxReadSize = 16 * 1024 * 1024;

    void Build(HANDLE process, DWORD scanFlags = 0);
    void Clear();
    const std::vector<ScanMemBlock>& Blocks() const { return blocks_; }
    GME_UINT64 TotalBytes() const { return totalBytes_; }

private:
    static bool IsReadableRegion(const MEMORY_BASIC_INFORMATION& mbi, DWORD scanFlags);
    static bool IsSystemModulePath(const char* path);
    static void CollectSystemModuleRanges(HANDLE process, std::vector<std::pair<GME_UINT64, GME_UINT64>>& ranges);
    static bool AddressInRanges(GME_UINT64 addr, SIZE_T size, const std::vector<std::pair<GME_UINT64, GME_UINT64>>& ranges);

    std::vector<ScanMemBlock> blocks_;
    GME_UINT64 totalBytes_ = 0;
};

using ScanBlockCallback = std::function<void(GME_UINT64 blockBase, const unsigned char* data, SIZE_T size)>;

void ForEachReadableBlock(
    HANDLE process,
    ScanRegionCache& cache,
    std::vector<unsigned char>& buffer,
    const ScanBlockCallback& callback,
    std::atomic<bool>& cancel,
    std::atomic<float>& progress);

using ParallelBlockFn = std::function<void(
    GME_UINT64 blockBase,
    const unsigned char* data,
    SIZE_T size,
    std::vector<struct ScanCandidate>& threadLocal,
    size_t maxResults)>;

void ScanReadableBlocksParallel(
    HANDLE process,
    const ScanRegionCache& cache,
    const ParallelBlockFn& blockFn,
    std::vector<struct ScanCandidate>& merged,
    size_t maxResults,
    std::atomic<bool>& cancel,
    std::atomic<float>& progress);

void ScanExactInt32InBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    int target,
    std::vector<struct ScanCandidate>& out,
    size_t maxResults);

void ScanExactFloatInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    float target,
    std::vector<struct ScanCandidate>& out,
    size_t maxResults);

void ScanExactDoubleInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    double target,
    std::vector<struct ScanCandidate>& out,
    size_t maxResults);

void ScanExactFloatTruncInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    int targetInt,
    std::vector<struct ScanCandidate>& out,
    size_t maxResults);

void ScanExactDoubleTruncInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    int targetInt,
    std::vector<struct ScanCandidate>& out,
    size_t maxResults);

struct ScanAllTargets {
    unsigned char byteVal = 0;
    short int16Val = 0;
    int int32Val = 0;
    long long int64Val = 0;
    float floatVal = 0.f;
    double doubleVal = 0.f;
    bool skipByte = false;
    bool skipInt16 = false;
};

ScanAllTargets BuildScanAllTargets(int int32Value);

void ScanExactAllTypesInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    const ScanAllTargets& targets,
    std::vector<struct ScanCandidate>& out,
    size_t maxResults,
    DWORD scanFlags = 0);

void ScanExactStringInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    const unsigned char* pattern,
    SIZE_T patternLen,
    GME_ValueType stringType,
    std::vector<struct ScanCandidate>& out,
    size_t maxResults);

void ScanFuzzyAllTypesInBuffer(
    const unsigned char* data,
    SIZE_T size,
    GME_UINT64 baseAddr,
    std::vector<struct ScanCandidate>& out,
    size_t maxResults);

} // namespace gme

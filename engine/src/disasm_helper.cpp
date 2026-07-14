#include "internal.h"
#include "context_helper.h"
#include <dbghelp.h>

#ifdef GME_HAS_ZYDIS
#include <Zydis/Zydis.h>
#endif

namespace gme {

bool DisassembleAround(GME_UINT64 rip, GME_BpHitInfo* out, int lineCount) {
    if (!out) return false;

    auto& pm = ProcessManager::Instance();
    out->disasmLineCount = 0;

#ifdef GME_HAS_ZYDIS
    ZydisDecoder decoder;
    if (pm.IsTarget64Bit()) {
        ZydisDecoderInit(&decoder, ZYDIS_MACHINE_MODE_LONG_64, ZYDIS_STACK_WIDTH_64);
    } else {
        ZydisDecoderInit(&decoder, ZYDIS_MACHINE_MODE_LEGACY_32, ZYDIS_STACK_WIDTH_32);
    }
    ZydisFormatter formatter;
    ZydisFormatterInit(&formatter, ZYDIS_FORMATTER_STYLE_INTEL);

    const int backBytes = 128;
    unsigned char code[256]{};
    GME_UINT64 start = rip > backBytes ? rip - backBytes : rip;
    if (!pm.ReadMemory(start, code, sizeof(code)))
        return false;

    size_t offset = static_cast<size_t>(rip - start);
    int emitted = 0;

    // Backward scan to find instruction start near rip
    size_t scanStart = offset;
    while (scanStart > 0 && scanStart > offset - 15) --scanStart;

    size_t pos = scanStart;
    while (pos < sizeof(code) && emitted < lineCount) {
        ZydisDecodedInstruction instruction;
        ZydisDecodedOperand operands[ZYDIS_MAX_OPERAND_COUNT];
        if (!ZYAN_SUCCESS(ZydisDecoderDecodeFull(&decoder, code + pos, sizeof(code) - pos,
            &instruction, operands))) {
            ++pos;
            continue;
        }
        char buffer[256];
        ZydisFormatterFormatInstruction(&formatter, &instruction, operands,
            instruction.operand_count_visible, buffer, sizeof(buffer),
            start + pos, nullptr);
        GME_UINT64 instrAddr = start + pos;
        snprintf(out->disasm[emitted], GME_MAX_DISASM_LINE, "%016llX  %s",
            static_cast<unsigned long long>(instrAddr), buffer);
        if (instrAddr == rip)
            strncat_s(out->disasm[emitted], "  <-- HIT", _TRUNCATE);
        ++emitted;
        pos += instruction.length;
    }
    out->disasmLineCount = emitted;
#else
    unsigned char bytes[16]{};
    pm.ReadMemory(rip, bytes, sizeof(bytes));
    snprintf(out->disasm[0], GME_MAX_DISASM_LINE, "%016llX  %02X %02X %02X %02X %02X %02X %02X %02X  (raw bytes, Zydis disabled)",
        static_cast<unsigned long long>(rip),
        bytes[0], bytes[1], bytes[2], bytes[3], bytes[4], bytes[5], bytes[6], bytes[7]);
    out->disasmLineCount = 1;
    (void)lineCount;
#endif
    return true;
}

bool CaptureStackWalk(HANDLE hThread, const CONTEXT& ctx, GME_BpHitInfo* out) {
    if (!out) return false;
    out->stackFrameCount = 0;

    HANDLE hProcess = ProcessManager::Instance().GetHandle();
    if (!SymInitialize(hProcess, nullptr, TRUE))
        return false;

    STACKFRAME64 frame{};
    DWORD machineType;
    if (ProcessManager::Instance().IsTarget64Bit()) {
        machineType = IMAGE_FILE_MACHINE_AMD64;
    } else {
        machineType = IMAGE_FILE_MACHINE_I386;
    }
    frame.AddrPC.Offset = GmeCtxPc(ctx);
    frame.AddrFrame.Offset = GmeCtxBp(ctx);
    frame.AddrStack.Offset = GmeCtxSp(ctx);
    frame.AddrPC.Mode = AddrModeFlat;
    frame.AddrFrame.Mode = AddrModeFlat;
    frame.AddrStack.Mode = AddrModeFlat;

    CONTEXT walkCtx = ctx;
    for (int i = 0; i < GME_MAX_STACK_FRAMES; ++i) {
        if (!StackWalk64(machineType, hProcess, hThread, &frame, &walkCtx,
            nullptr, SymFunctionTableAccess64, SymGetModuleBase64, nullptr))
            break;

        if (frame.AddrPC.Offset == 0) break;

        char symbolBuffer[sizeof(SYMBOL_INFO) + MAX_SYM_NAME * sizeof(TCHAR)]{};
        PSYMBOL_INFO symbol = reinterpret_cast<PSYMBOL_INFO>(symbolBuffer);
        symbol->SizeOfStruct = sizeof(SYMBOL_INFO);
        symbol->MaxNameLen = MAX_SYM_NAME;

        DWORD64 displacement = 0;
        const char* symName = "??";
        if (SymFromAddr(hProcess, frame.AddrPC.Offset, &displacement, symbol))
            symName = symbol->Name;

        IMAGEHLP_MODULE64 moduleInfo{};
        moduleInfo.SizeOfStruct = sizeof(moduleInfo);
        const char* modName = "unknown";
        if (SymGetModuleInfo64(hProcess, frame.AddrPC.Offset, &moduleInfo))
            modName = moduleInfo.ModuleName;

        snprintf(out->stackTrace[i], GME_MAX_STACK_LINE, "%s!%s+0x%llX",
            modName, symName,
            static_cast<unsigned long long>(displacement));
        ++out->stackFrameCount;
    }

    return out->stackFrameCount > 0;
}

} // namespace gme

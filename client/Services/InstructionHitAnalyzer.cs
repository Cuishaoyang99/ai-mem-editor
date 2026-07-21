using System.Text.RegularExpressions;
using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class InstructionHitAnalysis
{
    public bool Ok { get; set; }
    public string Verdict { get; set; } = "";
    public ulong WatchAddress { get; set; }
    public ulong FieldOffset { get; set; }
    public ulong ParentPointer { get; set; }
    public string BaseRegister { get; set; } = "";
    public string Disasm { get; set; } = "";
    public bool IsStaticRoot { get; set; }
    public string? StaticModule { get; set; }
    public ulong StaticModuleOffset { get; set; }
    public ulong? CandidateSource { get; set; }
    public string CallChainSummary { get; set; } = "";
    public string Reason { get; set; } = "";
}

public static class InstructionHitAnalyzer
{
    // [reg], [reg+0xN], [reg-0xN], [reg+reg*scale+0xN]
    private static readonly Regex MemOperandRegex = new(
        @"\[(?<base>[a-zA-Z][a-zA-Z0-9]*)" +
        @"(?:\s*\+\s*(?<index>[a-zA-Z][a-zA-Z0-9]*)(?:\s*\*\s*(?<scale>[1248]))?)?" +
        @"(?:\s*(?<sign>[+\-])\s*(?<disp>0x[0-9A-Fa-f]+|\d+))?\]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex RipLineRegex = new(
        @"^(?<rip>[0-9A-Fa-f]{8,16})\s+(?<insn>.+)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static InstructionHitAnalysis AnalyzeAccess(GmeBpHitInfo hit, ulong watchAddress)
    {
        var result = new InstructionHitAnalysis { WatchAddress = watchAddress };
        result.CallChainSummary = BuildCallChainSummary(hit);

        var insnLine = FindRipLine(hit);
        if (string.IsNullOrWhiteSpace(insnLine))
        {
            result.Verdict = "parse_failed";
            result.Reason = "无法解析 RIP 处反汇编 | next=pointer_scan_dual_snapshot";
            return result;
        }

        result.Disasm = insnLine;
        var memMatches = MemOperandRegex.Matches(insnLine).Cast<Match>().ToList();
        if (memMatches.Count == 0)
        {
            result.Verdict = "parse_failed";
            result.Reason = "命中指令无内存操作数 | next=pointer_scan_dual_snapshot";
            return result;
        }

        InstructionHitAnalysis? stackHit = null;
        foreach (var m in memMatches)
        {
            if (!TryResolveMemOperand(hit, m, out var baseReg, out var baseVal, out var disp, out var memAddr))
                continue;
            if (!AddressMatchesWatch(memAddr, watchAddress, 8)) continue;

            result.BaseRegister = baseReg;
            result.FieldOffset = disp;
            result.ParentPointer = baseVal;

            if (StackPointerFilter.IsLikelyStackPointer(baseVal, hit))
            {
                stackHit = new InstructionHitAnalysis
                {
                    WatchAddress = watchAddress,
                    Disasm = insnLine,
                    BaseRegister = baseReg,
                    FieldOffset = disp,
                    ParentPointer = baseVal,
                    CallChainSummary = result.CallChainSummary,
                    Verdict = "stack_filtered",
                    Reason = $"上级指针 {baseReg}=0x{baseVal:X} 疑似栈地址，已丢弃 | next=trace_access_chain_step 或 pointer_scan_dual_snapshot"
                };
                continue;
            }

            if (TryGetStaticModule(baseVal, out var mod, out var modOff))
            {
                result.IsStaticRoot = true;
                result.StaticModule = mod;
                result.StaticModuleOffset = modOff;
                result.Ok = true;
                result.Verdict = "static_root";
                result.Reason = $"静态根基址 {mod}+0x{modOff:X}";
                return result;
            }

            result.Ok = true;
            result.Verdict = "level_recorded";
            result.Reason = $"末级偏移=0x{disp:X}，上级指针={baseReg}(0x{baseVal:X})";
            return result;
        }

        if (stackHit != null)
            return stackHit;

        result.Verdict = "parse_failed";
        result.Reason = "未找到与监控地址匹配的内存操作数 | next=pointer_scan_dual_snapshot";
        return result;
    }

    public static InstructionHitAnalysis AnalyzeWriteToDisplay(GmeBpHitInfo hit, ulong displayAddress)
    {
        var result = new InstructionHitAnalysis { WatchAddress = displayAddress };
        result.CallChainSummary = BuildCallChainSummary(hit);

        var insnLine = FindRipLine(hit);
        if (string.IsNullOrWhiteSpace(insnLine))
        {
            result.Verdict = "parse_failed";
            result.Reason = "无法解析 RIP 处反汇编 | next=pointer_scan_dual_snapshot";
            return result;
        }

        result.Disasm = insnLine;

        foreach (Match m in MemOperandRegex.Matches(insnLine))
        {
            if (!TryResolveMemOperand(hit, m, out _, out var baseVal, out var disp, out var memAddr))
                continue;
            if (!AddressMatchesWatch(memAddr, displayAddress, 8)) continue;

            var srcMatch = Regex.Match(insnLine, @",\s*(?<src>.+)$", RegexOptions.IgnoreCase);
            if (srcMatch.Success)
            {
                var src = srcMatch.Groups["src"].Value.Trim();
                var srcMem = MemOperandRegex.Match(src);
                if (srcMem.Success &&
                    TryResolveMemOperand(hit, srcMem, out _, out _, out _, out var srcAddr))
                    result.CandidateSource = srcAddr;
                else if (TryGetRegister(hit, StripSizePrefix(src), out var regVal))
                    result.CandidateSource = regVal;
            }

            if (result.CandidateSource == null || result.CandidateSource == 0)
                result.CandidateSource = baseVal;

            result.Ok = true;
            result.Verdict = "display_candidate";
            result.ParentPointer = result.CandidateSource.Value;
            result.FieldOffset = disp;
            result.Reason = $"显示写入指令：{insnLine.Trim()} → 候选源 0x{result.CandidateSource:X}";
            return result;
        }

        result.Verdict = "parse_failed";
        result.Reason = "未识别写入显示地址的 mov 指令 | next=pointer_scan_dual_snapshot";
        return result;
    }

    public static string FormatForAi(InstructionHitAnalysis a)
    {
        var lines = new List<string>
        {
            $"verdict={a.Verdict} | watch=0x{a.WatchAddress:X}",
            $"disasm={a.Disasm}"
        };
        if (a.FieldOffset != 0 || a.Verdict is "level_recorded" or "static_root")
            lines.Add($"field_offset=0x{a.FieldOffset:X}");
        if (a.ParentPointer != 0)
            lines.Add($"parent_pointer=0x{a.ParentPointer:X} | base_reg={a.BaseRegister}");
        if (a.CandidateSource.HasValue)
            lines.Add($"candidate_source=0x{a.CandidateSource.Value:X}");
        if (a.IsStaticRoot && !string.IsNullOrWhiteSpace(a.StaticModule))
            lines.Add($"static_root={a.StaticModule}+0x{a.StaticModuleOffset:X}");
        if (!string.IsNullOrWhiteSpace(a.CallChainSummary))
            lines.Add($"call_chain={a.CallChainSummary}");
        lines.Add($"reason={a.Reason}");
        return string.Join('\n', lines);
    }

    private static bool TryResolveMemOperand(
        GmeBpHitInfo hit, Match m,
        out string baseReg, out ulong baseVal, out ulong disp, out ulong memAddr)
    {
        baseReg = m.Groups["base"].Value;
        baseVal = 0;
        disp = 0;
        memAddr = 0;
        if (baseReg.Equals("rip", StringComparison.OrdinalIgnoreCase)) return false;
        if (!TryGetRegister(hit, baseReg, out baseVal)) return false;

        var signedDisp = ParseSignedDisp(m.Groups["sign"].Value, m.Groups["disp"].Value);
        disp = (ulong)signedDisp;
        // 负位移时 FieldOffset 存绝对值语义：用补码低位展示；父指针仍用 baseVal
        if (signedDisp < 0)
            disp = (ulong)(-signedDisp);

        memAddr = baseVal;
        if (m.Groups["index"].Success)
        {
            var indexReg = m.Groups["index"].Value;
            if (!TryGetRegister(hit, indexReg, out var indexVal)) return false;
            var scale = m.Groups["scale"].Success && int.TryParse(m.Groups["scale"].Value, out var sc) ? sc : 1;
            memAddr += indexVal * (ulong)scale;
            // 带 index 时父指针取 base，offset 用有效位移（含 scale 贡献难以单独表示）
        }

        if (signedDisp >= 0)
            memAddr += (ulong)signedDisp;
        else
            memAddr -= (ulong)(-signedDisp);

        // 无 index 时 Parent 为 base；有 index 时仍报 base 为上级结构指针（常见 [rbx+rcx*8+off]）
        return true;
    }

    private static long ParseSignedDisp(string sign, string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        long mag;
        if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (!ulong.TryParse(raw[2..], System.Globalization.NumberStyles.HexNumber, null, out var hv))
                return 0;
            mag = (long)hv;
        }
        else if (!long.TryParse(raw, out mag))
            return 0;
        return sign == "-" ? -mag : mag;
    }

    private static string FindRipLine(GmeBpHitInfo hit)
    {
        var ripHex = hit.Rip.ToString("X");
        var lines = hit.GetDisasmLines();
        foreach (var line in lines)
        {
            var m = RipLineRegex.Match(line.Trim());
            if (!m.Success) continue;
            if (m.Groups["rip"].Value.Equals(ripHex, StringComparison.OrdinalIgnoreCase) ||
                m.Groups["rip"].Value.EndsWith(ripHex, StringComparison.OrdinalIgnoreCase))
                return m.Groups["insn"].Value;
        }
        // 优先含内存操作数的行，避免误用无关首行
        foreach (var line in lines)
        {
            if (line.Contains('[') && MemOperandRegex.IsMatch(line))
            {
                var m = RipLineRegex.Match(line.Trim());
                return m.Success ? m.Groups["insn"].Value : line;
            }
        }
        return lines.Length > 0 ? lines[0] : "";
    }

    private static bool AddressMatchesWatch(ulong memAddr, ulong watch, int sizeBytes)
    {
        if (memAddr == watch) return true;
        if (sizeBytes >= 8 && memAddr <= watch && watch < memAddr + (ulong)sizeBytes) return true;
        if (sizeBytes >= 4 && memAddr <= watch && watch < memAddr + (ulong)sizeBytes) return true;
        return false;
    }

    private static string StripSizePrefix(string src)
    {
        src = src.Trim();
        foreach (var p in new[] { "qword ptr", "dword ptr", "word ptr", "byte ptr", "xmmword ptr" })
        {
            if (src.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                src = src[p.Length..].Trim();
        }
        return src.Split(',')[0].Trim();
    }

    private static bool TryGetRegister(GmeBpHitInfo hit, string name, out ulong value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(name)) return false;
        switch (name.ToLowerInvariant())
        {
            case "rax": value = hit.Rax; return true;
            case "rbx": value = hit.Rbx; return true;
            case "rcx": value = hit.Rcx; return true;
            case "rdx": value = hit.Rdx; return true;
            case "rsi": value = hit.Rsi; return true;
            case "rdi": value = hit.Rdi; return true;
            case "rsp": value = hit.Rsp; return true;
            case "rbp": value = hit.Rbp; return true;
            case "r8": value = hit.R8; return true;
            case "r9": value = hit.R9; return true;
            case "r10": value = hit.R10; return true;
            case "r11": value = hit.R11; return true;
            case "r12": value = hit.R12; return true;
            case "r13": value = hit.R13; return true;
            case "r14": value = hit.R14; return true;
            case "r15": value = hit.R15; return true;
            case "eax": value = hit.Rax & 0xFFFFFFFF; return true;
            case "ebx": value = hit.Rbx & 0xFFFFFFFF; return true;
            case "ecx": value = hit.Rcx & 0xFFFFFFFF; return true;
            case "edx": value = hit.Rdx & 0xFFFFFFFF; return true;
            case "esi": value = hit.Rsi & 0xFFFFFFFF; return true;
            case "edi": value = hit.Rdi & 0xFFFFFFFF; return true;
            default: return false;
        }
    }

    private static bool TryGetStaticModule(ulong address, out string module, out ulong offset)
    {
        module = "";
        offset = 0;
        var nameSb = new System.Text.StringBuilder(260);
        if (!GmeNative.GME_QueryModuleInfo(address, nameSb, 260, out offset)) return false;
        var file = ModuleNameHelper.ExtractFileName(nameSb.ToString());
        if (string.IsNullOrWhiteSpace(file)) return false;
        module = file;
        return offset > 0;
    }

    private static string BuildCallChainSummary(GmeBpHitInfo hit)
    {
        var frames = hit.GetStackLines();
        if (frames.Length == 0) return "";
        return string.Join(" → ", frames.Take(6));
    }
}
